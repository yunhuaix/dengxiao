using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace MechrevoKeyboardLighting;

internal sealed class KeyboardRgbController : IDisposable
{
	private sealed class RippleState
	{
		public readonly double X;

		public readonly double Y;

		public readonly double Hue;

		public double Radius;

		public double Opacity;

		public RippleState(double x, double y, double hue)
		{
			X = x;
			Y = y;
			Hue = hue;
			Radius = 0.0;
			Opacity = 1.0;
		}
	}

	private sealed class KeyEntry
	{
		public readonly string Name;

		public readonly int Offset;

		public readonly int Row;

		public readonly int Col;

		public KeyEntry(string name, int offset, int row, int col)
		{
			Name = name;
			Offset = offset;
			Row = row;
			Col = col;
		}
	}

	private const int FrameSize = 512;

	private const int HidRetryCount = 3;

	private const int HidRetryDelayMilliseconds = 2;

	/// <summary>停止渲染时等待旧线程退出的上限；超时不会启动第二个渲染线程。</summary>
	private const int RendererStopTimeoutMilliseconds = 3000;

	/// <summary>先给正常帧一个收尾窗口，超过后才取消 HID I/O，避免每次切换灯效都打断正常写入。</summary>
	private const int RendererStopGraceMilliseconds = 300;

	/// <summary>渲染线程默认只取 AboveNormal；需要与 Normal 做 A/B 对照时只改这一处。</summary>
	private const ThreadPriority RendererThreadPriority = ThreadPriority.AboveNormal;

	private const int VendorId = 1165;

	private const int ProductId = 24587;

	private const string LogitechLampArrayService = "logi_lamparray_service";

	private const double RippleHalfWidth = 2.2;

	private const double RippleFullBrightnessRadius = 20.0;

	private const double RippleFadeDistance = 6.0;

	private const double RippleBrightnessGamma = 0.65;

	private const double RainbowWheelCenterX = 7.5;

	private const double RainbowWheelCenterY = 3.0;

	private const double SmoothRainbowHorizontalHueStep = 10.0;

	private const double SmoothRainbowVerticalHueStep = 15.0;

	private const int FrameProgressWindowSize = 8;

	private static readonly byte[] InitFeature = new byte[9] { 0, 18, 0, 3, 0, 0, 0, 0, 0 };

	private static readonly byte[] EnableFeature = new byte[9] { 0, 8, 2, 51, 0, 50, 0, 0, 0 };

	private static readonly byte[] FrameFeature = new byte[9] { 0, 18, 0, 0, 8, 0, 0, 0, 0 };

	private static readonly KeyEntry[] Keys = CreateKeyMap();

	private static readonly double[] AudioColumns = CreateAudioColumns();

	private readonly object deviceLock = new object();

	private readonly object lifecycleLock = new object();

	private readonly ManualResetEvent rendererStopEvent = new ManualResetEvent(false);

	private readonly ConnectionDiagnostics diagnostics = new ConnectionDiagnostics();

	private readonly Dictionary<string, int> candidateOpenErrors = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

	private readonly Random random = new Random();

	private volatile HidDevice device;

	private volatile Thread worker;

	private volatile bool stopRequested;

	private volatile bool rendererStopTimedOut;

	private int workerGeneration;

	private long nextFrameTimestamp;

	private long animationTimestamp;

	private readonly double[] frameProgressSamples = new double[8];

	private int frameProgressSampleIndex;

	private double frameProgressSampleSum;

	private bool explicitlyStopped;

	private volatile bool keyboardSleeping;

	private volatile bool isolationActive;

	private volatile bool exclusiveControl;

	private volatile bool officialRefreshRequired;

	private int exclusiveScanCount;

	private volatile bool smoothStartupActive;

	private long smoothStartupTicks;

	private byte[] smoothStartupEntry;

	private volatile bool smoothStartupArmed;

	private byte[] smoothStartupPendingEntry;

	private byte[] lastShownFrame;

	private int smoothStartupTargetAnimationSpeed;

	private string lastFramePath;

	// 渲染热路径复用缓冲区，避免每帧产生 512/65 字节的短命数组。
	private readonly byte[] renderFrameBuffer = new byte[512];

	private readonly byte[] outgoingFrameBuffer = new byte[512];

	private readonly byte[] blendFrameBuffer = new byte[512];

	private readonly byte[] reportBuffer = new byte[65];

	private readonly byte[] blackFrame = new byte[512];

	/// <summary>柔和启动总开关：接管瞬间不熄灭、不硬切，而是从当前画面柔和过渡到灯效。</summary>
	public bool SmoothStartup = true;

	/// <summary>
	/// lastframe.bin 持久化总开关。关闭后不读也不写这个文件：
	/// 启动不读文件时使用固件初始 7 色；异常退出后不再续接上次画面。
	/// </summary>
	public volatile bool LastFramePersistence = true;

	/// <summary>柔和启动过渡时长（毫秒）。0 表示只去掉启动熄灯，不做颜色过渡。</summary>
	public int SmoothStartupMs = 600;

	/// <summary>连接时用于生成"静态定妆帧"的灯效模式（由界面在接管前设置）。</summary>
	public LightingMode StartupMode = LightingMode.SmoothRainbow;

	/// <summary>生成"静态定妆帧"时使用的颜色（由界面在接管前设置）。</summary>
	public Color StartupColor = Color.FromArgb(0, 120, 255);

	public int Brightness = 100;

	public int Speed = 2;

	public int AnimationSpeed = 4;

	public int AudioStrengthPercent = 100;

	public int SmoothRainbowDirection;

	public bool RainbowWheelReverse;

	public int KeyboardSleepSeconds = 600;

	public KeyboardTakeoverMode TakeoverMode;

	public Color SelectedColor = Color.FromArgb(0, 120, 255);

	public Color[] AudioColumnColors = CreateDefaultAudioColumnColors();

	public static int AudioColumnCount => AudioColumns.Length;

	public string DeviceInfo { get; private set; }

	public string LastError { get; private set; }

	public string DiagnosticReport => diagnostics.GetText();

	public string DiagnosticFilePath => diagnostics.FilePath;

	public bool IsConnected => device != null;

	public bool IsOfficialKeyboardIsolated => isolationActive;

	public bool IsExclusiveControl => exclusiveControl;

	public bool RequiresOfficialRefresh => officialRefreshRequired;

	public bool IsEffectRunning
	{
		get
		{
			Thread thread = worker;
			if (thread != null && thread.IsAlive)
			{
				return !stopRequested;
			}
			return false;
		}
	}

	/// <summary>最近一次停止渲染是否因旧线程未退出而超时；此时不会启动第二个渲染线程。</summary>
	public bool RendererStopTimedOut => rendererStopTimedOut;

	public event Action<string, bool> StatusChanged;

	/// <summary>
	/// 切换 lastframe.bin 持久化。关闭时不读不写；重新开启时删除旧记录并立即保存当前画面，
	/// 避免重新开启后先续接到关闭期间的旧数据。
	/// </summary>
	public void SetLastFramePersistence(bool enabled)
	{
		LastFramePersistence = enabled;
		if (!enabled)
		{
			return;
		}
		try
		{
			string path = GetLastFramePath();
			if (System.IO.File.Exists(path))
			{
				System.IO.File.Delete(path);
			}
		}
		catch
		{
		}
		SaveShownFrameForContinuity();
	}

	public KeyboardRgbController()
	{
		DeviceInfo = "未连接";
		LastError = string.Empty;
	}

	public bool Connect()
	{
		lock (lifecycleLock)
		{
			return ConnectCore();
		}
	}

	private bool ConnectCore()
	{
		if (!StopCore(clear: false))
		{
			return false;
		}
		keyboardSleeping = false;
		isolationActive = false;
		exclusiveScanCount = 0;
		candidateOpenErrors.Clear();
		diagnostics.Begin();
		diagnostics.Add("开始接管；用户选择=" + ((TakeoverMode == KeyboardTakeoverMode.Seamless) ? "无感模式" : "独占模式"));
		lock (deviceLock)
		{
			ReleaseDeviceToOfficialMode();
		}
		if (TakeoverMode == KeyboardTakeoverMode.Seamless && officialRefreshRequired)
		{
			diagnostics.Add("检测到此前持有过独占句柄，先触发官方控制台重新发现键盘，再进入共享模式");
			if (OfficialKeyboardIsolation.RefreshOfficialKeyboardDiscovery(out var error))
			{
				officialRefreshRequired = false;
				diagnostics.Add("官方键盘重新发现已触发");
				Thread.Sleep(350);
			}
			else
			{
				diagnostics.Add("触发官方键盘重新发现失败，将继续尝试共享连接：" + error);
			}
		}
		try
		{
			bool flag = false;
			if (TakeoverMode == KeyboardTakeoverMode.Seamless)
			{
				diagnostics.Add("无感模式仅尝试共享 HID，不会申请独占句柄");
				int tickCount = Environment.TickCount;
				do
				{
					lock (deviceLock)
					{
						flag = TryClaimSharedDevice();
					}
					if (!flag)
					{
						Thread.Sleep(50);
					}
				}
				while (!flag && (uint)(Environment.TickCount - tickCount) < 1500u);
				if (flag)
				{
					diagnostics.Add("共享 HID 无感接管成功；官方桥接与 LampArray 服务均保持运行");
				}
			}
			else
			{
				lock (deviceLock)
				{
					flag = TryClaimExclusiveDevice();
				}
			}
			bool flag2 = flag;
			string error2 = string.Empty;
			if (!flag && TakeoverMode == KeyboardTakeoverMode.Exclusive)
			{
				diagnostics.Add("独占直连失败，进入完整独占流程（可能重启其他灯光设备）");
				using (TemporaryServicePause.StopIfRunning("logi_lamparray_service", diagnostics))
				{
					flag2 = OfficialKeyboardIsolation.RunWhileOfficialServiceStopped(delegate
					{
						lock (deviceLock)
						{
							return TryClaimExclusiveDevice();
						}
					}, out error2);
				}
			}
			if (!flag2)
			{
				diagnostics.Add("接管失败：" + (string.IsNullOrEmpty(error2) ? "未返回详细错误" : error2));
				if (TakeoverMode == KeyboardTakeoverMode.Seamless)
				{
					LastError = "无感模式无法连接键盘 RGB 接口；可改用独占模式，或点击“复制诊断”";
				}
				else
				{
					LastError = (string.IsNullOrEmpty(error2) ? "无法独占键盘 RGB 接口" : ("键盘独占接管失败：" + error2)) + "；可点击“复制诊断”";
				}
				isolationActive = false;
				return FinishConnect(success: false);
			}
			isolationActive = true;
			LastError = string.Empty;
			diagnostics.Add((exclusiveControl ? "接管成功并持续持有独占句柄：" : "接管成功并使用共享 HID 无感模式：") + DeviceInfo);
			return FinishConnect(success: true);
		}
		catch (Exception ex)
		{
			lock (deviceLock)
			{
				ReleaseDeviceToOfficialMode();
			}
			LastError = "连接异常：" + ex.Message;
			isolationActive = false;
			diagnostics.Add(LastError);
			return FinishConnect(success: false);
		}
	}

	private bool FinishConnect(bool success)
	{
		diagnostics.Add("最终结果=" + (success ? "成功" : "失败"));
		diagnostics.Save();
		return success;
	}

	public bool Start(LightingMode mode)
	{
		lock (lifecycleLock)
		{
			return StartCore(mode);
		}
	}

	private bool StartCore(LightingMode mode)
	{
		// 启动时不再先发一帧全黑（那正是"闪一下"的来源）：
		// 只在确实有旧灯效在跑时才停渲染线程，并且不清空键盘。
		// 开启柔和启动时不清屏；关闭时保持 v1.0.1.2 的原有行为（启动前清一次黑）。
		bool hadRenderer = worker != null;
		if (!StopRenderer(clear: hadRenderer && !SmoothStartup && !explicitlyStopped))
		{
			// 旧线程没有退出时绝不启动第二个渲染线程，否则两个线程会同时碰 HID 和共享帧。
			return false;
		}
		explicitlyStopped = false;
		if (!IsConnected)
		{
			LastError = "设备未连接";
			RaiseStatus(LastError, error: true);
			return false;
		}
		stopRequested = false;
		nextFrameTimestamp = 0L;
		animationTimestamp = 0L;
		ResetFrameProgressFilter();
		BeginSmoothStartup(mode);
		int generation = Interlocked.Increment(ref workerGeneration);
		Thread thread = new Thread((ThreadStart)delegate
		{
			RenderLoop(mode, generation);
		});
		thread.IsBackground = true;
		thread.Name = "ITE8291 RGB renderer";
		thread.Priority = RendererThreadPriority;
		rendererStopEvent.Reset();
		worker = thread;
		try
		{
			thread.Start();
		}
		catch (Exception ex)
		{
			worker = null;
			stopRequested = true;
			LastError = "启动渲染线程失败：" + ex.Message;
			RaiseStatus(LastError, error: true);
			return false;
		}
		return true;
	}

	private void BeginSmoothStartup(LightingMode mode)
	{
		smoothStartupActive = false;
		smoothStartupEntry = null;
		// 只有"刚接管 / 刚停止后重新开启"才做入场过渡，运行中切换灯效保持原样。
		bool armed = SmoothStartup && smoothStartupArmed;
		smoothStartupArmed = false;
		if (!armed)
		{
			smoothStartupPendingEntry = null;
			return;
		}
		byte[] entry = smoothStartupPendingEntry ?? lastShownFrame;
		if (entry != null)
		{
			// 输出帧缓冲区会被后续帧复用，入场帧必须先复制一份，避免过渡起点被覆盖。
			entry = (byte[])entry.Clone();
		}
		else
		{
			entry = ApplyBrightness(BuildPosterFrame(mode, StartupColor), Brightness);
		}
		smoothStartupEntry = entry;
		Interlocked.Exchange(ref smoothStartupTicks, Stopwatch.GetTimestamp());
		smoothStartupActive = SmoothStartupMs > 0;
		smoothStartupPendingEntry = null;
		if (smoothStartupActive)
		{
			smoothStartupTargetAnimationSpeed = Math.Max(1, Math.Min(20, AnimationSpeed));
			AnimationSpeed = Math.Max(1, smoothStartupTargetAnimationSpeed / 4);
		}
	}

	public bool Stop(bool clear)
	{
		lock (lifecycleLock)
		{
			return StopCore(clear);
		}
	}

	private bool StopCore(bool clear)
	{
		if (!StopRenderer(clear))
		{
			return false;
		}
		if (clear)
		{
			explicitlyStopped = true;
			// 熄灭后再次开启时，从"黑"柔和亮起。
			smoothStartupArmed = true;
			smoothStartupPendingEntry = null;
			MarkLastFrameOff();
		}
		return true;
	}

	/// <summary>
	/// 请求旧渲染线程停止并等待它真正退出。
	/// 等待超时只记录错误并保留 worker 引用，绝不把 worker 置空后启动第二个渲染线程；
	/// 下一次 Start 会再次等待，仍活着就直接拒绝启动。
	/// </summary>
	private bool StopRenderer(bool clear)
	{
		stopRequested = true;
		rendererStopEvent.Set();
		rendererStopTimedOut = false;
		Interlocked.Increment(ref workerGeneration);
		HidDevice hid = device;
		Thread thread = worker;
		if (thread != null)
		{
			if (thread == Thread.CurrentThread)
			{
				LastError = "不能在渲染线程内部停止自身";
				RaiseStatus(LastError, error: true);
				return false;
			}
			try
			{
				// 先给当前正常帧一个收尾窗口；只有确实卡住时才取消 HID I/O。
				bool exited = thread.Join(RendererStopGraceMilliseconds);
				if (!exited)
				{
					if (hid != null)
					{
						hid.CancelPendingIo();
					}
					exited = thread.Join(RendererStopTimeoutMilliseconds - RendererStopGraceMilliseconds);
				}
				if (!exited)
				{
					rendererStopTimedOut = true;
					LastError = "旧渲染线程在 " + RendererStopTimeoutMilliseconds + "ms 内未退出，"
						+ "已拒绝启动新的渲染线程；请稍后重试或重启程序";
					RaiseStatus(LastError, error: true);
					return false;
				}
			}
			catch (Exception ex)
			{
				rendererStopTimedOut = true;
				LastError = "等待旧渲染线程退出失败：" + ex.Message;
				RaiseStatus(LastError, error: true);
				return false;
			}
		}
		worker = null;
		rendererStopTimedOut = false;
		rendererStopEvent.Reset();
		// 已经确认旧线程退出，允许后续 Connect/Stop(clear) 正常发送帧。
		stopRequested = false;
		smoothStartupActive = false;
		smoothStartupEntry = null;
		if (smoothStartupTargetAnimationSpeed > 0)
		{
			AnimationSpeed = smoothStartupTargetAnimationSpeed;
			smoothStartupTargetAnimationSpeed = 0;
		}
		if (clear)
		{
			if (IsConnected)
			{
				SendFrame(blackFrame);
			}
			// 清屏后内存里也记成黑场，避免之后关机保存时又把清屏前的颜色写回去。
			lastShownFrame = blackFrame;
		}
		return true;
	}

	public void Disconnect(bool clear)
	{
		lock (lifecycleLock)
		{
			if (!StopCore(clear))
			{
				return;
			}
			lock (deviceLock)
			{
				ReleaseDeviceToOfficialMode();
			}
		}
	}

	public bool SuspendForSystemSleep()
	{
		lock (lifecycleLock)
		{
			bool isEffectRunning = IsEffectRunning;
			if (!StopRenderer(clear: false))
			{
				return false;
			}
			lock (deviceLock)
			{
				ReleaseDeviceToOfficialMode();
			}
			return isEffectRunning;
		}
	}

	public bool RestoreOfficialKeyboard()
	{
		return RestoreOfficialKeyboard(forceOfficialRefresh: false);
	}

	public bool RestoreOfficialKeyboard(bool forceOfficialRefresh)
	{
		lock (lifecycleLock)
		{
			return RestoreOfficialKeyboardCore(forceOfficialRefresh);
		}
	}

	private bool RestoreOfficialKeyboardCore(bool forceOfficialRefresh = false)
	{
		if (!StopRenderer(clear: false))
		{
			return false;
		}
		bool flag = forceOfficialRefresh || officialRefreshRequired;
		try
		{
			lock (deviceLock)
			{
				ReleaseDeviceToOfficialMode();
			}
			if (flag)
			{
				if (!OfficialKeyboardIsolation.RefreshOfficialKeyboardDiscovery(out var error))
				{
					LastError = "已归还键盘句柄，但官方控制台重新发现键盘失败：" + error;
					isolationActive = false;
					exclusiveControl = false;
					keyboardSleeping = false;
					DeviceInfo = "未连接";
					return false;
				}
				officialRefreshRequired = false;
			}
		}
		catch (Exception ex)
		{
			LastError = "官方键盘灯恢复失败：" + ex.Message;
			isolationActive = false;
			exclusiveControl = false;
			return false;
		}
		isolationActive = false;
		exclusiveControl = false;
		keyboardSleeping = false;
		DeviceInfo = "未连接";
		LastError = string.Empty;
		return true;
	}

	/// <summary>
	/// Windows 会话结束（关机/重启/注销）时先把当前画面落盘一次。
	/// 只保存、不停渲染也不归还设备，避免和随后的 FormClosing 抢时序。
	/// </summary>
	public void SaveForSystemShutdown()
	{
		lock (lifecycleLock)
		{
			SaveShownFrameForContinuity(cleanShutdown: true);
		}
	}

	/// <summary>
	/// Windows 发出 WM_QUERYENDSESSION 时先落盘当前画面，但不释放设备；
	/// 以免关机被其他程序取消后，灯效被提前停掉。
	/// </summary>
	public void SaveCurrentFrameForShutdown()
	{
		lock (lifecycleLock)
		{
			SaveShownFrameForContinuity(true);
		}
	}

	public void ReleaseForSystemShutdown()
	{
		lock (lifecycleLock)
		{
			if (!StopRenderer(clear: false))
			{
				return;
			}
			lock (deviceLock)
			{
				// 正常关机/重启落盘时标记 cleanShutdown；下次启动由 SessionEndReason
				// 区分：关机回 7 色，重启优先续接重启前画面。
				ReleaseDeviceToOfficialMode(cleanShutdown: true);
			}
			isolationActive = false;
		}
	}

	private bool InitializeRgbMode()
	{
		if (device != null && device.SetFeature(InitFeature) && device.Write(new byte[65]))
		{
			return device.SetFeature(EnableFeature);
		}
		return false;
	}

	private bool WriteInitialFrame(byte[] frame)
	{
		if (device == null || frame == null || frame.Length != 512 || !SetFeatureWithRetry(FrameFeature))
		{
			return false;
		}
		byte[] array = new byte[65];
		for (int i = 0; i < 8; i++)
		{
			Buffer.BlockCopy(frame, i * 64, array, 1, 64);
			if (!WriteReportWithRetry(array))
			{
				return false;
			}
		}
		device.SetFeature(EnableFeature);
		return true;
	}

	private static int DevicePreference(HidDevice candidate)
	{
		int num = ((candidate.OutputReportLength >= 65 && candidate.FeatureReportLength >= 9) ? 10 : 0);
		if (candidate.UsagePage == 65283)
		{
			return num + 3;
		}
		return num + ((candidate.InterfaceNumber != 1) ? 1 : 2);
	}

	private bool TryClaimExclusiveDevice(byte[] initialFrame = null)
	{
		return TryClaimDevice(exclusive: true, initialFrame);
	}

	private bool TryClaimSharedDevice(byte[] initialFrame = null)
	{
		return TryClaimDevice(exclusive: false, initialFrame);
	}

	private static bool IsSupportedProductId(ushort productId)
	{
		return productId == ProductId;
	}

	private bool TryClaimDevice(bool exclusive, byte[] initialFrame)
	{
		if (stopRequested)
		{
			return false;
		}
		int num = ++exclusiveScanCount;
		List<HidDevice> list = new List<HidDevice>();
		foreach (HidDevice item in HidDevice.Enumerate(VendorId, ProductId))
		{
			if (IsSupportedProductId(item.ProductID))
			{
				list.Add(item);
			}
			else
			{
				item.Dispose();
			}
		}
		list = list.OrderByDescending(DevicePreference).ThenBy((HidDevice candidate) => candidate.InterfaceNumber).ThenBy<HidDevice, string>((HidDevice candidate) => candidate.Path, StringComparer.OrdinalIgnoreCase)
			.ToList();
		if (!string.IsNullOrEmpty(HidDevice.LastEnumerationError))
		{
			diagnostics.Add("HID 枚举失败：" + HidDevice.LastEnumerationError);
		}
		if (num == 1 || list.Count == 0)
		{
			diagnostics.Add("第 " + num + " 次枚举：发现 " + list.Count + " 个 VID=048D PID=600B 候选接口");
		}
		HidDevice hidDevice = null;
		try
		{
			for (int i = 0; i < list.Count; i++)
			{
				if (stopRequested)
				{
					return false;
				}
				HidDevice hidDevice2 = list[i];
				bool flag = hidDevice2.OutputReportLength >= 65 && hidDevice2.FeatureReportLength >= 9;
				if (num == 1)
				{
					diagnostics.Add("候选 " + (i + 1) + "：" + hidDevice2.DiagnosticInfo + "；报文能力=" + (flag ? "匹配" : "不匹配"));
				}
				if (!flag)
				{
					continue;
				}
				if (!(exclusive ? hidDevice2.OpenExclusive(out var error) : hidDevice2.OpenShared(out error)))
				{
					string key = (exclusive ? "exclusive:" : "shared:") + hidDevice2.Path;
					int value;
					bool flag2 = !candidateOpenErrors.TryGetValue(key, out value) || value != error;
					candidateOpenErrors[key] = error;
					if (num == 1 || flag2)
					{
						diagnostics.Add("候选 " + (i + 1) + (exclusive ? " 独占" : " 共享") + "打开失败：Win32Error=" + HidDevice.DescribeWin32Error(error));
					}
					continue;
				}
				device = hidDevice2;
				DeviceInfo = hidDevice2.DeviceInfo;
				if (exclusive)
				{
					officialRefreshRequired = true;
				}
				Thread.Sleep(20);
				diagnostics.Add("候选 " + (i + 1) + (exclusive ? " 独占" : " 共享") + "打开成功，开始 HID 通信验证");
				bool flag4 = initialFrame != null;
				byte[] takeoverFrame = initialFrame ?? (SmoothStartup ? BuildStartupFrame() : new byte[512]);
				if (!flag4 && SmoothStartup && IsAllZero(takeoverFrame))
				{
					// 上次正常停止后，BuildStartupFrame 会返回黑场；直接写黑场会让
					// 柔和过渡的前 600ms 看起来像键盘断了一下。改用低亮度定妆帧，
					// 从“暗”过渡到目标帧，不再先纯黑再亮。
					int dim = Math.Max(6, Brightness * 10 / 100);
					takeoverFrame = ApplyBrightness(BuildPosterFrame(StartupMode, StartupColor), dim);
					diagnostics.Add("柔和启动：黑场改为 " + dim + "% 低亮度定妆帧，避免纯黑闪断");
				}
				bool flag3 = InitializeRgbMode();
				diagnostics.Add("InitializeRgbMode=" + (flag3 ? "成功" : "失败"));
				bool flag5 = flag3 && WriteInitialFrame(takeoverFrame);
				diagnostics.Add((flag4 ? "WriteRecoveryFrame=" : "WriteTakeoverFrame=") + (flag5 ? "成功" : "失败"));
				if (flag3 && flag5)
				{
					exclusiveControl = exclusive;
					hidDevice = hidDevice2;
					lastShownFrame = takeoverFrame;
					if (!flag4)
					{
						// 接管第一帧直接就是"定妆帧"，不再写全黑；随后的渲染帧会在 SmoothStartupMs 内柔和过渡。
						smoothStartupPendingEntry = takeoverFrame;
						smoothStartupArmed = SmoothStartup;
						diagnostics.Add("柔和启动：" + (SmoothStartup ? ("已写入定妆帧，将以 " + SmoothStartupMs + "ms 过渡") : "已关闭过渡，直接接管") + "；未发送全黑帧");
					}
					return true;
				}
				device.Dispose();
				device = null;
			}
			return false;
		}
		finally
		{
			foreach (HidDevice item2 in list)
			{
				if (item2 != hidDevice)
				{
					item2.Dispose();
				}
			}
		}
	}

	private void ReleaseDeviceToOfficialMode(bool cleanShutdown = false)
	{
		SaveShownFrameForContinuity(cleanShutdown);
		if (device != null)
		{
			try
			{
				device.SetFeature(EnableFeature);
			}
			catch
			{
			}
			device.Dispose();
			device = null;
		}
		exclusiveControl = false;
	}

	/// <summary>归还键盘前把"当前仍亮着的画面"记下来，下次启动可以原样接上；正常关机时额外标记 cleanShutdown。</summary>
	private void SaveShownFrameForContinuity(bool cleanShutdown = false)
	{
		if (!LastFramePersistence)
		{
			return;
		}
		byte[] shown;
		lock (deviceLock)
		{
			byte[] current = lastShownFrame;
			if (current == null || current.Length != 512)
			{
				shown = null;
			}
			else
			{
				// lastShownFrame 直接引用渲染线程复用的输出缓冲；先锁住 deviceLock
				// 再复制，避免系统关机保存时拿到正在混合的半帧。
				shown = (byte[])current.Clone();
			}
		}
		if (shown == null)
		{
			if (cleanShutdown)
			{
				// 画面未知也要留下"正常关机"标记；没有有效画面时启动回退到固件初始布局。
				try
				{
					LastFrameStore.Save(GetLastFramePath(), new byte[512], 0, false, true);
				}
				catch
				{
				}
			}
			return;
		}
		if (IsAllZero(shown) && !cleanShutdown)
		{
			return;
		}
		try
		{
			LastFrameStore.Save(GetLastFramePath(), shown, 100, true, cleanShutdown);
		}
		catch
		{
		}
	}

	private bool Reconnect(byte[] recoveryFrame)
	{
		if (stopRequested)
		{
			return false;
		}
		lock (deviceLock)
		{
			if (device != null)
			{
				device.Dispose();
				device = null;
			}
			Thread.Sleep(100);
			if (stopRequested)
			{
				return false;
			}
			return exclusiveControl ? TryClaimExclusiveDevice(recoveryFrame) : TryClaimSharedDevice(recoveryFrame);
		}
	}

	private bool SendFrame(byte[] frame)
	{
		lock (deviceLock)
		{
			if (device == null || frame == null || frame.Length != 512)
			{
				return false;
			}
			if (IsKeyboardSleepDue())
			{
				if (!keyboardSleeping)
				{
					if (!WriteFrameLocked(new byte[512]))
					{
						return false;
					}
					keyboardSleeping = true;
					RaiseStatus("键盘已达到独立休眠时间并熄灭；其他灯仍由官方控制", error: false);
				}
				return true;
			}
			if (keyboardSleeping)
			{
				keyboardSleeping = false;
				RaiseStatus("检测到输入，键盘灯效已自行唤醒", error: false);
			}
			return WriteFrameLocked(frame);
		}
	}

	private bool WriteFrameLocked(byte[] frame)
	{
		if (stopRequested)
		{
			return false;
		}
		byte[] array = BuildOutgoingFrame(frame);
		if (device == null)
		{
			return false;
		}
		if (!SetFeatureWithRetry(FrameFeature))
		{
			int error = (device != null) ? device.LastWin32Error : 0;
			if (stopRequested)
			{
				return false;
			}
			if (Reconnect(array))
			{
				return true;
			}
			LastError = "RGB 设备通信失败" + HidErrorSuffix(error);
			RaiseStatus(LastError, error: true);
			return false;
		}
		byte[] array2 = reportBuffer;
		array2[0] = 0;
		for (int i = 0; i < 8; i++)
		{
			Buffer.BlockCopy(array, i * 64, array2, 1, 64);
			if (!WriteReportWithRetry(array2))
			{
				int error = (device != null) ? device.LastWin32Error : 0;
				if (stopRequested)
				{
					return false;
				}
				if (Reconnect(array))
				{
					return true;
				}
				LastError = "发送灯光数据失败且重连失败（第 " + (i + 1) + " 段）" + HidErrorSuffix(error);
				RaiseStatus(LastError, error: true);
				return false;
			}
		}
		if (!stopRequested)
		{
			device.SetFeature(EnableFeature);
		}
		// 运行中不备份，避免每 30 秒写盘；只在正常关闭/退出/关机时保存一次当前配色。
		return true;
	}

	/// <summary>
	/// 把渲染器算出的目标帧变成真正要下发的帧：
	/// 启动后的前 SmoothStartupMs 内，从"定妆帧"逐键混合到目标帧，避免硬切排列。
	/// </summary>
	private byte[] BuildOutgoingFrame(byte[] frame)
	{
		byte[] shown = outgoingFrameBuffer;
		ApplyBrightnessInto(frame, Brightness, shown);
		if (smoothStartupActive)
		{
			double t = 1.0;
			int duration = SmoothStartupMs;
			if (duration > 0)
			{
				long now = Stopwatch.GetTimestamp();
				long startTicks = Interlocked.Read(ref smoothStartupTicks);
				t = (double)(now - startTicks) / ((double)Stopwatch.Frequency * (double)duration / 1000.0);
			}
			if (t >= 1.0)
			{
				smoothStartupActive = false;
				smoothStartupEntry = null;
				if (smoothStartupTargetAnimationSpeed > 0)
				{
					AnimationSpeed = smoothStartupTargetAnimationSpeed;
					smoothStartupTargetAnimationSpeed = 0;
				}
			}
			else
			{
				byte[] entry = smoothStartupEntry;
				if (entry != null && entry.Length == 512)
				{
					double k = t * t * (3.0 - 2.0 * t);
					shown = BlendInto(entry, shown, k, blendFrameBuffer);
					if (smoothStartupTargetAnimationSpeed > 0)
					{
						AnimationSpeed = Math.Max(1, Math.Min(20, (int)Math.Round((double)smoothStartupTargetAnimationSpeed * (0.25 + 0.75 * k))));
					}
				}
			}
		}
		lastShownFrame = shown;
		return shown;
	}

	private static void ApplyBrightnessInto(byte[] frame, int brightnessPercent, byte[] destination)
	{
		int num = Math.Max(0, Math.Min(100, brightnessPercent));
		if (num == 100)
		{
			Buffer.BlockCopy(frame, 0, destination, 0, 512);
			return;
		}
		for (int i = 0; i < 512; i++)
		{
			destination[i] = (byte)(frame[i] * num / 100);
		}
	}

	private static byte[] BlendInto(byte[] from, byte[] to, double k, byte[] destination)
	{
		for (int i = 0; i < 512; i++)
		{
			destination[i] = (byte)Math.Max(0.0, Math.Min(255.0, (double)from[i] * (1.0 - k) + (double)to[i] * k));
		}
		return destination;
	}

	private static bool IsAllZero(byte[] frame)
	{
		if (frame == null)
		{
			return true;
		}
		for (int i = 0; i < frame.Length; i++)
		{
			if (frame[i] != 0)
			{
				return false;
			}
		}
		return true;
	}

	/// <summary>
	/// 生成接管用的"定妆帧"：冷启动优先使用固件初始 7 色逐键布局；
	/// 同一次开机内异常退出则续接最后真实画面；正常停止则从黑场亮起。
	/// </summary>
	private byte[] BuildStartupFrame()
	{
		return BuildStartupFrameCore(null);
	}

	private byte[] BuildStartupFrameCore(bool? restartOverride)
	{
		if (!LastFramePersistence)
		{
			byte[] factoryOnly = BuildFactoryStartupFrame();
			if (factoryOnly != null)
			{
				diagnostics.Add("启动初始帧：lastframe 记录已关闭，使用固件初始 7 色逐键布局");
				return factoryOnly;
			}
			diagnostics.Add("启动初始帧：lastframe 记录已关闭，内置 7 色布局不可用，回退到当前灯效定妆帧");
			return ApplyBrightness(BuildPosterFrame(StartupMode, StartupColor), Brightness);
		}
		byte[] stored;
		int storedBrightness;
		bool lit;
		bool sameBoot;
		bool cleanShutdown;
		if (LastFrameStore.TryLoad(GetLastFramePath(), out stored, out storedBrightness, out lit, out sameBoot, out cleanShutdown))
		{
			// Windows 不会直接告诉应用"关机还是重启"：正常关机按冷启动 7 色，
			// 正常重启则优先续接重启前画面。读系统 1074 事件区分；读不到按关机处理。
			bool previousRestart = restartOverride.GetValueOrDefault();
			if (!restartOverride.HasValue && (cleanShutdown || !sameBoot))
			{
				try
				{
					previousRestart = SessionEndReason.WasRestart();
				}
				catch
				{
					previousRestart = false;
				}
			}
			if (previousRestart)
			{
				if (lit && stored != null && stored.Length == 512 && !IsAllZero(stored))
				{
					diagnostics.Add("启动初始帧：上次为正常重启，续接重启前保存的画面");
					return ApplyBrightness(stored, storedBrightness);
				}
				if (lit)
				{
					// 重启前已经停止灯效，文件里是黑场：仍从黑场开始。
					diagnostics.Add("启动初始帧：上次为正常重启，重启前为黑场，从黑场开始");
					return new byte[512];
				}
				diagnostics.Add("启动初始帧：上次为正常重启但没有有效画面，使用固件初始 7 色");
			}
			else if (cleanShutdown)
			{
				// 正常关机属于冷启动：不续接关机前的配色，回到固件初始 7 色。
				byte[] factoryFrame = BuildFactoryStartupFrame();
				if (factoryFrame != null)
				{
					diagnostics.Add("启动初始帧：上次为正常关机，按冷启动使用固件初始 7 色");
					return factoryFrame;
				}
			}
			else if (sameBoot)
			{
				if (!lit)
				{
					// 上次是正常停止/退出，键盘已熄灭：从黑场柔和亮起。
					diagnostics.Add("启动初始帧：上次为正常停止，从黑场开始");
					return new byte[512];
				}
				if (stored != null && stored.Length == 512 && !IsAllZero(stored))
				{
					// 上次异常退出/归还共享控制时灯还停留在这一帧：原样接上，真正无缝。
					diagnostics.Add("启动初始帧：续接上次仍在显示的画面");
					return ApplyBrightness(stored, storedBrightness);
				}
			}
		}
		byte[] factoryFrame2 = BuildFactoryStartupFrame();
		if (factoryFrame2 != null)
		{
			diagnostics.Add("启动初始帧：使用固件初始 7 色逐键布局");
			return factoryFrame2;
		}
		// 只有内置布局不可用（例如键表与色表不同步）时才退回当前灯效的静态定妆帧。
		diagnostics.Add("启动初始帧：内置 7 色布局不可用，回退到当前灯效定妆帧");
		return ApplyBrightness(BuildPosterFrame(StartupMode, StartupColor), Brightness);
	}

	/// <summary>
	/// 按官方预览图逐键生成固件初始 7 色帧。每个键只写一个纯色，level=100%，不加渐变。
	/// 可选的 startuplayout.ini 会逐键覆盖，便于实机校色而不必重编译。
	/// </summary>
	private byte[] BuildFactoryStartupFrame()
	{
		Dictionary<string, Color> overrides = StartupLayout.LoadOverrides(out string overrideReport);
		byte[] frame = new byte[512];
		foreach (KeyEntry key in Keys)
		{
			Color color;
			if (overrides.TryGetValue(key.Name, out Color overrideColor))
			{
				color = overrideColor;
			}
			else if (!StartupLayout.TryGetColor(key.Name, out color))
			{
				diagnostics.Add("启动初始帧缺少键色：" + key.Name);
				return null;
			}
			SetKey(frame, key.Offset, color, 1.0);
		}
		diagnostics.Add("启动初始帧：内置 7 色逐键布局，共 " + Keys.Length + " 键" + ((overrides.Count > 0) ? ("，覆盖 " + overrides.Count + " 键") : ""));
		if (!string.IsNullOrEmpty(overrideReport))
		{
			diagnostics.Add(overrideReport);
		}
		return frame;
	}

	/// <summary>
	/// 按灯效自身的初始状态生成一张"静态定妆帧"。对彩虹类灯效它就是动画第 0 帧，
	/// 因此接管后颜色不会重新排列，只是从这一帧开始流动；深色起始的灯效给一点底光再柔和收暗。
	/// </summary>
	private byte[] BuildPosterFrame(LightingMode mode, Color color)
	{
		byte[] frame = new byte[512];
		switch (mode)
		{
		case LightingMode.Static:
		case LightingMode.Flash:
		case LightingMode.Breathing:
			PaintAll(frame, color, 1.0);
			break;
		case LightingMode.SmoothRainbow:
		{
			KeyEntry[] keys = Keys;
			foreach (KeyEntry keyEntry in keys)
			{
				double hueBase = ((SmoothRainbowDirection < 2) ? (SmoothRainbowX(keyEntry) * 10.0) : ((double)keyEntry.Row * 15.0));
				SetKey(frame, keyEntry.Offset, HueToColor(hueBase), 1.0);
			}
			break;
		}
		case LightingMode.RainbowWheel:
		{
			KeyEntry[] keys2 = Keys;
			foreach (KeyEntry keyEntry2 in keys2)
			{
				SetKey(frame, keyEntry2.Offset, HueToColor(Math.Atan2((double)keyEntry2.Row - 3.0, KeyX(keyEntry2) - 7.5) * 180.0 / Math.PI), 1.0);
			}
			break;
		}
		case LightingMode.Fire:
		{
			KeyEntry[] keys3 = Keys;
			foreach (KeyEntry keyEntry3 in keys3)
			{
				double num = (Math.Sin((double)keyEntry3.Col * 1.73) + Math.Sin((double)keyEntry3.Col * 0.41) + 2.0) / 4.0;
				double num2 = Math.Max(0.0, Math.Min(1.0, (6.5 - (double)keyEntry3.Row) / 6.5 * 0.55 + num * 0.7));
				Color color2 = Color.FromArgb((int)Math.Min(255.0, 110.0 + num2 * 170.0), (int)Math.Min(220.0, num2 * num2 * 210.0), (int)(num2 * 18.0));
				SetKey(frame, keyEntry3.Offset, color2, 0.45 + num2 * 0.55);
			}
			break;
		}
		default:
			// 雨滴/矩阵/闪电/按键反应/涟漪/音频：动画本身从暗开始，给一点同色底光再柔和收暗。
			PaintAll(frame, color, 0.12);
			break;
		}
		return frame;
	}

	private void MarkLastFrameOff()
	{
		if (!LastFramePersistence)
		{
			return;
		}
		// 停止灯效时同步落盘，确保进程结束前"已熄灭"状态写到文件里。
		try
		{
			LastFrameStore.Save(GetLastFramePath(), new byte[512], 0, false);
		}
		catch
		{
		}
	}

	private string GetLastFramePath()
	{
		if (lastFramePath == null)
		{
			lastFramePath = LastFrameStore.DefaultPath;
		}
		return lastFramePath;
	}

	private string HidErrorSuffix(int error)
	{
		if (error == 0)
		{
			return string.Empty;
		}
		return "，Win32Error=" + HidDevice.DescribeWin32Error(error);
	}

	private bool SetFeatureWithRetry(byte[] report)
	{
		for (int i = 0; i < HidRetryCount; i++)
		{
			if (stopRequested)
			{
				return false;
			}
			if (device != null && device.SetFeature(report))
			{
				return true;
			}
			int error = (device != null) ? device.LastWin32Error : 0;
			if ((stopRequested) || !IsRetryableHidError(error) || i == HidRetryCount - 1)
			{
				return false;
			}
			Thread.Sleep(HidRetryDelayMilliseconds * (i + 1));
		}
		return false;
	}

	private bool WriteReportWithRetry(byte[] report)
	{
		for (int i = 0; i < HidRetryCount; i++)
		{
			if (stopRequested)
			{
				return false;
			}
			if (device != null && device.Write(report))
			{
				return true;
			}
			int error = (device != null) ? device.LastWin32Error : 0;
			if ((stopRequested) || !IsRetryableHidError(error) || i == HidRetryCount - 1)
			{
				return false;
			}
			Thread.Sleep(HidRetryDelayMilliseconds * (i + 1));
		}
		return false;
	}

	/// <summary>
	/// 句柄无效、权限不足、路径/设备不存在、参数错误、操作被取消这类错误重试没有意义；
	/// 设备忙、未就绪、已断开、通用失败等才短暂退避重试。
	/// </summary>
	private static bool IsRetryableHidError(int error)
	{
		switch (error)
		{
		case 2:
		case 3:
		case 5:
		case 6:
		case 50:
		case 87:
		case 995:
		case 1168:
		case 1235:
			return false;
		default:
			return true;
		}
	}

	private bool IsKeyboardSleepDue()
	{
		int keyboardSleepSeconds = KeyboardSleepSeconds;
		if (keyboardSleepSeconds <= 0)
		{
			return false;
		}
		if (!InputActivityMonitor.TryGetLastInputTick(out var tick))
		{
			return false;
		}
		uint num = (uint)Math.Min(4294967295L, (long)keyboardSleepSeconds * 1000L);
		return (uint)(Environment.TickCount - (int)tick) >= num;
	}

	private static byte[] ApplyBrightness(byte[] frame, int brightnessPercent)
	{
		int num = Math.Max(0, Math.Min(100, brightnessPercent));
		if (num == 100)
		{
			return frame;
		}
		byte[] array = new byte[512];
		for (int i = 0; i < 512; i++)
		{
			array[i] = (byte)(frame[i] * num / 100);
		}
		return array;
	}

	/// <summary>取渲染线程复用的目标帧，并清零；只在渲染循环内使用。</summary>
	private byte[] BeginRenderFrame()
	{
		Array.Clear(renderFrameBuffer, 0, renderFrameBuffer.Length);
		return renderFrameBuffer;
	}

	private void RenderLoop(LightingMode mode, int generation)
	{
		try
		{
			switch (mode)
			{
			case LightingMode.Static:
				RenderStatic(generation);
				break;
			case LightingMode.Breathing:
				RenderBreathing(generation);
				break;
			case LightingMode.Flash:
				RenderFlash(generation);
				break;
			case LightingMode.Reactive:
				RenderReactive(generation);
				break;
			case LightingMode.RainbowWheel:
				RenderRainbowWheel(generation);
				break;
			case LightingMode.Lightning:
				RenderLightning(generation);
				break;
			case LightingMode.Fire:
				RenderFire(generation);
				break;
			case LightingMode.Raindrop:
				RenderRain(generation, matrix: false);
				break;
			case LightingMode.Matrix:
				RenderRain(generation, matrix: true);
				break;
			case LightingMode.ColorfulRipple:
				RenderColorfulRipple(generation);
				break;
			case LightingMode.AudioReactive:
				RenderAudioReactive(generation);
				break;
			default:
				RenderSmoothRainbow(generation);
				break;
			}
		}
		catch (Exception ex3)
		{
			LastError = "灯效运行异常：" + ex3.Message;
			RaiseStatus(LastError, error: true);
		}
	}

	private bool ShouldRun(int generation)
	{
		if (!stopRequested && generation == workerGeneration)
		{
			return IsConnected;
		}
		return false;
	}

	private void PaceFrame()
	{
		int num = Math.Max(1, Math.Min(4, Speed)) * 15;
		long num2 = Stopwatch.Frequency / num;
		long timestamp = Stopwatch.GetTimestamp();
		if (nextFrameTimestamp == 0L || timestamp > nextFrameTimestamp + num2)
		{
			nextFrameTimestamp = timestamp;
		}
		nextFrameTimestamp += num2;
		// 用停止事件一次性等到帧时间点：不再每 1ms 唤醒一次，也不在帧尾忙等。
		// 等待粒度是 1ms，单帧误差 <1ms；nextFrameTimestamp 固定步进，长跑节奏不累计漂移。
		while (!stopRequested)
		{
			long num3 = nextFrameTimestamp - Stopwatch.GetTimestamp();
			if (num3 <= 0)
			{
				break;
			}
			int num4 = (int)Math.Ceiling((double)num3 * 1000.0 / (double)Stopwatch.Frequency);
			if (num4 < 1)
			{
				num4 = 1;
			}
			rendererStopEvent.WaitOne(num4);
		}
	}

	private double GetFrameProgress()
	{
		long timestamp = Stopwatch.GetTimestamp();
		if (animationTimestamp == 0L)
		{
			animationTimestamp = timestamp;
			return 1.0;
		}
		double num = (double)(timestamp - animationTimestamp) / (double)Stopwatch.Frequency;
		animationTimestamp = timestamp;
		int num2 = Math.Max(1, Math.Min(4, Speed)) * 15;
		double num3 = Math.Max(0.25, Math.Min(2.0, num * (double)num2));
		frameProgressSampleSum -= frameProgressSamples[frameProgressSampleIndex];
		frameProgressSamples[frameProgressSampleIndex] = num3;
		frameProgressSampleSum += num3;
		frameProgressSampleIndex = (frameProgressSampleIndex + 1) % 8;
		return Math.Max(0.5, Math.Min(2.0, frameProgressSampleSum / 8.0));
	}

	private void ResetFrameProgressFilter()
	{
		frameProgressSampleIndex = 0;
		frameProgressSampleSum = 8.0;
		for (int i = 0; i < 8; i++)
		{
			frameProgressSamples[i] = 1.0;
		}
	}

	private void RenderStatic(int generation)
	{
		byte[] frame = BeginRenderFrame();
		PaintAll(frame, SelectedColor, 1.0);
		while (ShouldRun(generation))
		{
			SendFrame(frame);
			Thread.Sleep(100);
		}
	}

	private void RenderBreathing(int generation)
	{
		// 柔和启动时从最亮处开始往回收，避免启动先黑一下；关闭时保持原版从 0 开始的相位。
		double num = ((SmoothStartup && smoothStartupEntry != null) ? Math.PI : 0.0);
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			double level = (Math.Sin(num - Math.PI / 2.0) + 1.0) / 2.0;
			byte[] frame = BeginRenderFrame();
			PaintAll(frame, SelectedColor, level);
			SendFrame(frame);
			num += 0.03 * (double)Math.Max(1, Math.Min(20, AnimationSpeed)) * frameProgress;
			PaceFrame();
		}
	}

	private void RenderFlash(int generation)
	{
		bool flag = false;
		while (ShouldRun(generation))
		{
			flag = !flag;
			byte[] frame = BeginRenderFrame();
			if (flag)
			{
				PaintAll(frame, SelectedColor, 1.0);
			}
			SendFrame(frame);
			int num = Math.Max(1, Math.Min(20, AnimationSpeed));
			Thread.Sleep(Math.Max(35, 1000 / num));
		}
	}

	private void RenderSmoothRainbow(int generation)
	{
		double num = 0.0;
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			byte[] frame = BeginRenderFrame();
			int num2 = Math.Max(0, Math.Min(3, SmoothRainbowDirection));
			KeyEntry[] keys = Keys;
			foreach (KeyEntry keyEntry in keys)
			{
				double num3 = ((num2 < 2) ? (SmoothRainbowX(keyEntry) * 10.0) : ((double)keyEntry.Row * 15.0));
				double num4 = ((num2 == 0 || num2 == 3) ? (0.0 - num) : num);
				Color color = HueToColor(num3 + num4);
				SetKey(frame, keyEntry.Offset, color, 1.0);
			}
			SendFrame(frame);
			num += (double)Math.Max(1, Math.Min(20, AnimationSpeed)) * frameProgress;
			PaceFrame();
		}
	}

	private void RenderRainbowWheel(int generation)
	{
		double num = 0.0;
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			byte[] frame = BeginRenderFrame();
			KeyEntry[] keys = Keys;
			foreach (KeyEntry keyEntry in keys)
			{
				double x = KeyX(keyEntry) - 7.5;
				Color color = HueToColor(Math.Atan2((double)keyEntry.Row - 3.0, x) * 180.0 / Math.PI + num);
				SetKey(frame, keyEntry.Offset, color, 1.0);
			}
			SendFrame(frame);
			double num2 = (double)Math.Max(1, Math.Min(20, AnimationSpeed)) * frameProgress;
			num += (RainbowWheelReverse ? (0.0 - num2) : num2);
			PaceFrame();
		}
	}

	private void RenderReactive(int generation)
	{
		double[] array = new double[Keys.Length];
		long[] array2 = new long[Keys.Length];
		Color[] array3 = new Color[Keys.Length];
		for (int i = 0; i < Keys.Length; i++)
		{
			array2[i] = InputActivityMonitor.GetPressSequence(VirtualKeyFor(Keys[i].Name));
		}
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			byte[] frame = BeginRenderFrame();
			for (int j = 0; j < Keys.Length; j++)
			{
				int virtualKey = VirtualKeyFor(Keys[j].Name);
				long pressSequence = InputActivityMonitor.GetPressSequence(virtualKey);
				if (InputActivityMonitor.IsSuppressedPressSequence(virtualKey, pressSequence))
				{
					array[j] = 0.0;
					array2[j] = pressSequence;
					array3[j] = Color.Empty;
					continue;
				}
				if (pressSequence != 0L && pressSequence != array2[j])
				{
					array3[j] = HueToColor(random.NextDouble() * 360.0);
					array[j] = 1.0;
					array2[j] = pressSequence;
				}
				else if (InputActivityMonitor.IsKeyDown(virtualKey))
				{
					if (array3[j].IsEmpty)
					{
						array3[j] = HueToColor(random.NextDouble() * 360.0);
					}
					array[j] = 1.0;
				}
				else
				{
					double num = 0.0125 * (double)Math.Max(1, Math.Min(20, AnimationSpeed));
					array[j] = Math.Max(0.0, array[j] - num * frameProgress);
				}
				if (array[j] > 0.02)
				{
					SetKey(frame, Keys[j].Offset, array3[j], array[j]);
				}
			}
			SendFrame(frame);
			PaceFrame();
		}
	}

	private void RenderColorfulRipple(int generation)
	{
		long[] array = new long[Keys.Length];
		for (int i = 0; i < Keys.Length; i++)
		{
			array[i] = InputActivityMonitor.GetPressSequence(VirtualKeyFor(Keys[i].Name));
		}
		List<RippleState> list = new List<RippleState>();
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			for (int j = 0; j < Keys.Length; j++)
			{
				int virtualKey = VirtualKeyFor(Keys[j].Name);
				long pressSequence = InputActivityMonitor.GetPressSequence(virtualKey);
				if (pressSequence != 0L && pressSequence != array[j] && !InputActivityMonitor.IsSuppressedPressSequence(virtualKey, pressSequence))
				{
					list.Add(new RippleState(KeyX(Keys[j]), Keys[j].Row, random.Next(360)));
					if (list.Count > 8)
					{
						list.RemoveAt(0);
					}
				}
				array[j] = pressSequence;
			}
			byte[] frame = BeginRenderFrame();
			KeyEntry[] keys = Keys;
			foreach (KeyEntry keyEntry in keys)
			{
				double num = KeyX(keyEntry);
				double num2 = 0.0;
				Color color = Color.Black;
				foreach (RippleState item in list)
				{
					double num3 = num - item.X;
					double num4 = ((double)keyEntry.Row - item.Y) * 2.1;
					double num5 = Math.Sqrt(num3 * num3 + num4 * num4);
					double num6 = Math.Abs(num5 - item.Radius);
					double num7 = Math.Max(0.0, 1.0 - num6 / 2.2) * item.Opacity;
					double num8 = ((num7 > 0.0) ? Math.Pow(num7, 0.65) : 0.0);
					if (num8 > num2)
					{
						num2 = num8;
						color = HueToColor(item.Hue + num5 * 18.0 + item.Radius * 7.0);
					}
				}
				if (num2 > 0.01)
				{
					SetKey(frame, keyEntry.Offset, color, num2);
				}
			}
			SendFrame(frame);
			double num9 = RippleExpansion(frameProgress, AnimationSpeed);
			for (int num10 = list.Count - 1; num10 >= 0; num10--)
			{
				list[num10].Radius += num9;
				list[num10].Opacity = RippleOpacity(list[num10].Radius);
				if (list[num10].Opacity <= 0.01)
				{
					list.RemoveAt(num10);
				}
			}
			PaceFrame();
		}
	}

	private static double RippleExpansion(double frameProgress, int animationSpeed)
	{
		int num = Math.Max(1, Math.Min(20, animationSpeed));
		return (0.09 + (double)num * 0.045) * frameProgress;
	}

	private static double RippleOpacity(double radius)
	{
		if (radius <= 20.0)
		{
			return 1.0;
		}
		return Math.Max(0.0, 1.0 - (radius - 20.0) / 6.0);
	}

	private void RenderAudioReactive(int generation)
	{
		int num = AudioColumns.Length;
		using AudioSpectrumMeter audioSpectrumMeter = new AudioSpectrumMeter();
		double[] array = new double[num];
		double[] array2 = new double[num];
		double[] array4 = new double[num];
		double num2 = 0.0;
		double num3 = 0.0;
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			double[] array3 = audioSpectrumMeter.ReadSpectrum(num);
			double num4 = (double)Math.Max(10, Math.Min(200, AudioStrengthPercent)) / 100.0;
			double y = 0.75 + num4 * 0.25;
			for (int i = 0; i < num; i++)
			{
				double num5 = array3[i] * 0.68;
				double num6 = 0.68;
				if (i > 0)
				{
					num5 += array3[i - 1] * 0.16;
					num6 += 0.16;
				}
				if (i + 1 < num)
				{
					num5 += array3[i + 1] * 0.16;
					num6 += 0.16;
				}
				double num7 = (double)i / (double)Math.Max(1, num - 1);
				double num8 = 0.92 + num7 * 0.08;
				double num9 = (num7 - 0.52) / 0.24;
				double num10 = 1.0 + 0.07 * Math.Exp(0.0 - num9 * num9);
				double num11 = ((i >= num - 2) ? 1.08 : 1.0);
				double num12 = Math.Max(0.0, Math.Min(1.0, num5 / num6 * num8 * num10 * num11));
				if (num12 > 0.0 && num12 < 1.0)
				{
					double num13 = Math.Pow(num12, y);
					double num14 = Math.Pow(1.0 - num12, y);
					num12 = num13 / (num13 + num14);
				}
				array4[i] = num12;
			}
			double num15 = 0.0;
			double num16 = 0.0;
			for (int j = 0; j < num; j++)
			{
				num15 += array4[j];
				num16 += Math.Max(0.0, array4[j] - array2[j]);
				array2[j] = array4[j];
			}
			num15 /= (double)Math.Max(1, num);
			num16 /= (double)Math.Max(1, num);
			double num17 = Math.Max(0.0, Math.Min(1.0, num16 * 5.0 + Math.Abs(num15 - num3) * 3.0));
			num3 = num15;
			double x = ((num17 > num2) ? 0.72 : 0.94);
			double num18 = 1.0 - Math.Pow(x, frameProgress);
			num2 += (num17 - num2) * num18;
			double num19 = num4 * 1.35;
			double num20 = (0.075 + num2 * 0.12) * frameProgress * num19;
			double num21 = (0.025 + num2 * 0.065) * frameProgress * num19;
			for (int k = 0; k < num; k++)
			{
				if (array4[k] > array[k])
				{
					array[k] = Math.Min(array4[k], array[k] + num20);
				}
				else
				{
					array[k] = Math.Max(array4[k], array[k] - num21);
				}
			}
			Color[] audioColumnColors = AudioColumnColors;
			byte[] frame = BeginRenderFrame();
			KeyEntry[] keys = Keys;
			foreach (KeyEntry keyEntry in keys)
			{
				int num22 = AudioBandForKey(keyEntry);
				double num23 = 6.0 - (double)keyEntry.Row;
				double num24 = array[num22] * 8.6;
				double num25 = Math.Max(0.0, Math.Min(1.0, num24 - num23));
				if (num25 > 0.01)
				{
					Color color = ((audioColumnColors != null && num22 < audioColumnColors.Length) ? audioColumnColors[num22] : Color.White);
					SetKey(frame, keyEntry.Offset, color, Math.Pow(num25, 0.82));
				}
			}
			SendFrame(frame);
			PaceFrame();
		}
	}

	private void RenderLightning(int generation)
	{
		double[] array = new double[Keys.Length];
		Color color = Color.FromArgb(185, 215, 255);
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			double num = (double)Math.Max(1, Math.Min(20, AnimationSpeed)) / 4.0;
			double num2 = 1.0 - Math.Pow(0.93, frameProgress * num);
			if (random.NextDouble() < num2)
			{
				int num3 = random.Next(Keys.Length);
				array[num3] = 1.0;
				for (int i = 0; i < Keys.Length; i++)
				{
					if (Math.Abs(Keys[i].Col - Keys[num3].Col) <= 1 && Math.Abs(Keys[i].Row - Keys[num3].Row) <= 2)
					{
						array[i] = Math.Max(array[i], 0.45 + random.NextDouble() * 0.45);
					}
				}
			}
			byte[] frame = BeginRenderFrame();
			for (int j = 0; j < Keys.Length; j++)
			{
				if (array[j] > 0.01)
				{
					SetKey(frame, Keys[j].Offset, color, array[j]);
				}
				array[j] *= Math.Pow(0.72, frameProgress * num);
			}
			SendFrame(frame);
			PaceFrame();
		}
	}

	private void RenderFire(int generation)
	{
		double num = 0.0;
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			byte[] frame = BeginRenderFrame();
			KeyEntry[] keys = Keys;
			foreach (KeyEntry keyEntry in keys)
			{
				double num2 = (Math.Sin((double)keyEntry.Col * 1.73 + num) + Math.Sin((double)keyEntry.Col * 0.41 - num * 1.9) + 2.0) / 4.0;
				double num3 = Math.Max(0.0, Math.Min(1.0, (6.5 - (double)keyEntry.Row) / 6.5 * 0.55 + num2 * 0.7));
				int red = (int)Math.Min(255.0, 110.0 + num3 * 170.0);
				int green = (int)Math.Min(220.0, num3 * num3 * 210.0);
				Color color = Color.FromArgb(red, green, (int)(num3 * 18.0));
				SetKey(frame, keyEntry.Offset, color, 0.45 + num3 * 0.55);
			}
			SendFrame(frame);
			num += 0.0375 * (double)Math.Max(1, Math.Min(20, AnimationSpeed)) * frameProgress;
			PaceFrame();
		}
	}

	private void RenderRain(int generation, bool matrix)
	{
		double[] array = new double[20];
		double[] array2 = new double[20];
		for (int i = 0; i < 20; i++)
		{
			array[i] = (0.0 - random.NextDouble()) * 8.0;
			array2[i] = 0.05 + random.NextDouble() * 0.09;
		}
		double num = 190.0;
		while (ShouldRun(generation))
		{
			double frameProgress = GetFrameProgress();
			double num2 = (double)Math.Max(1, Math.Min(20, AnimationSpeed)) / 4.0;
			byte[] frame = BeginRenderFrame();
			for (int j = 0; j < 20; j++)
			{
				array[j] += array2[j] * frameProgress * num2;
				if (array[j] > 10.0)
				{
					array[j] = (0.0 - random.NextDouble()) * 7.0;
					array2[j] = 0.05 + random.NextDouble() * 0.09;
				}
			}
			KeyEntry[] keys = Keys;
			foreach (KeyEntry keyEntry in keys)
			{
				int num3 = Math.Max(0, Math.Min(19, (int)Math.Round(KeyX(keyEntry))));
				double num4 = array[num3] - (double)keyEntry.Row;
				if (num4 >= 0.0 && num4 < (matrix ? 5.5 : 2.5))
				{
					double num5 = 1.0 - num4 / (matrix ? 5.5 : 2.5);
					Color color = (matrix ? Color.FromArgb(40, 255, 90) : HueToColor(num + (double)(num3 * 9)));
					SetKey(frame, keyEntry.Offset, color, 0.2 + num5 * 0.8);
				}
			}
			SendFrame(frame);
			num += 0.1 * (double)Math.Max(1, Math.Min(20, AnimationSpeed)) * frameProgress;
			PaceFrame();
		}
	}

	private static void PaintAll(byte[] frame, Color color, double level)
	{
		KeyEntry[] keys = Keys;
		foreach (KeyEntry keyEntry in keys)
		{
			SetKey(frame, keyEntry.Offset, color, level);
		}
	}

	private static void SetKey(byte[] frame, int offset, Color color, double level)
	{
		if (offset >= 0 && offset + 2 < 512)
		{
			level = Math.Max(0.0, Math.Min(1.0, level));
			byte b = (byte)((double)(int)color.R * level);
			byte b2 = (byte)((double)(int)color.G * level);
			byte b3 = (byte)((double)(int)color.B * level);
			frame[offset] = b;
			frame[offset + 1] = b2;
			frame[offset + 2] = b3;
			int num = offset switch
			{
				5 => 29, 
				321 => 345, 
				_ => -1, 
			};
			if (num >= 0)
			{
				frame[num] = b;
				frame[num + 1] = b2;
				frame[num + 2] = b3;
			}
		}
	}

	private static Color HueToColor(double hue)
	{
		hue %= 360.0;
		if (hue < 0.0)
		{
			hue += 360.0;
		}
		double num = 1.0 - Math.Abs(hue / 60.0 % 2.0 - 1.0);
		double num2;
		double num3;
		double num4;
		if (hue < 60.0)
		{
			num2 = 1.0;
			num3 = num;
			num4 = 0.0;
		}
		else if (hue < 120.0)
		{
			num2 = num;
			num3 = 1.0;
			num4 = 0.0;
		}
		else if (hue < 180.0)
		{
			num2 = 0.0;
			num3 = 1.0;
			num4 = num;
		}
		else if (hue < 240.0)
		{
			num2 = 0.0;
			num3 = num;
			num4 = 1.0;
		}
		else if (hue < 300.0)
		{
			num2 = num;
			num3 = 0.0;
			num4 = 1.0;
		}
		else
		{
			num2 = 1.0;
			num3 = 0.0;
			num4 = num;
		}
		return Color.FromArgb((int)(num2 * 255.0), (int)(num3 * 255.0), (int)(num4 * 255.0));
	}

	private static double KeyX(KeyEntry key)
	{
		if (key.Name == "AltGr")
		{
			return 10.5;
		}
		if (key.Name == "CopilotKey")
		{
			return 11.5;
		}
		if (key.Name == "ArrowLeft")
		{
			return 12.0;
		}
		if (key.Name == "ArrowUp" || key.Name == "ArrowDown")
		{
			return 13.0;
		}
		if (key.Name == "ArrowRight")
		{
			return 14.0;
		}
		if (key.Name == "Numpad0")
		{
			return 15.0;
		}
		if (key.Name == "NumpadDecimal")
		{
			return 16.0;
		}
		if (key.Name.StartsWith("Numpad") || key.Name == "NumLock")
		{
			return (double)key.Col + 1.5;
		}
		return key.Col;
	}

	private static double[] CreateAudioColumns()
	{
		return (from value in Keys.Select((KeyEntry key) => AudioX(key)).Distinct()
			orderby value
			select value).ToArray();
	}

	private static double AudioX(KeyEntry key)
	{
		string name;
		if (key.Name == "NumLock" || key.Name.StartsWith("Numpad", StringComparison.Ordinal))
		{
			name = key.Name;
			if (name != null)
			{
				int length = name.Length;
				if (length != 7)
				{
					if (length == 9 && name == "NumpadDiv")
					{
						goto IL_0112;
					}
				}
				else
				{
					switch (name[6])
					{
					case 'k':
						break;
					case '7':
						goto IL_009c;
					case '8':
						goto IL_00ab;
					case '4':
						goto IL_00ba;
					case '5':
						goto IL_00c9;
					case '1':
						goto IL_00d8;
					case '2':
						goto IL_00e7;
					case '0':
						goto IL_00f6;
					default:
						goto IL_011c;
					}
					if (name == "NumLock")
					{
						goto IL_0112;
					}
				}
			}
			goto IL_011c;
		}
		double val = Math.Floor(SmoothRainbowX(key));
		return Math.Max(0.0, Math.Min(13.0, val));
		IL_009c:
		if (name == "Numpad7")
		{
			goto IL_0112;
		}
		goto IL_011c;
		IL_00ab:
		if (name == "Numpad8")
		{
			goto IL_0112;
		}
		goto IL_011c;
		IL_00c9:
		if (name == "Numpad5")
		{
			goto IL_0112;
		}
		goto IL_011c;
		IL_011c:
		return 15.0;
		IL_0112:
		return 14.0;
		IL_00f6:
		if (name == "Numpad0")
		{
			goto IL_0112;
		}
		goto IL_011c;
		IL_00d8:
		if (name == "Numpad1")
		{
			goto IL_0112;
		}
		goto IL_011c;
		IL_00e7:
		if (name == "Numpad2")
		{
			goto IL_0112;
		}
		goto IL_011c;
		IL_00ba:
		if (name == "Numpad4")
		{
			goto IL_0112;
		}
		goto IL_011c;
	}

	private static int AudioBandForKey(KeyEntry key)
	{
		double num = AudioX(key);
		int num2 = Array.BinarySearch(AudioColumns, num);
		if (num2 >= 0)
		{
			return num2;
		}
		num2 = ~num2;
		if (num2 <= 0)
		{
			return 0;
		}
		if (num2 >= AudioColumns.Length)
		{
			return AudioColumns.Length - 1;
		}
		if (!(Math.Abs(AudioColumns[num2] - num) < Math.Abs(num - AudioColumns[num2 - 1])))
		{
			return num2 - 1;
		}
		return num2;
	}

	private static double SmoothRainbowX(KeyEntry key)
	{
		switch (key.Name)
		{
		case "NumLock":
		case "Numpad7":
		case "Numpad4":
		case "Numpad1":
			return 15.0;
		case "Numpad8":
		case "Numpad5":
		case "Numpad2":
		case "NumpadDiv":
			return 16.0;
		case "Numpad9":
		case "Numpad6":
		case "Numpad3":
		case "NumpadMul":
		case "NumpadDecimal":
			return 17.0;
		case "NumpadEnter":
		case "NumpadMinus":
		case "NumpadPlus":
			return 18.0;
		case "Numpad0":
			return 15.5;
		case "Backspace":
			return 13.5;
		case "Tab":
			return 0.25;
		case "Enter":
			return 13.75;
		case "CapsLock":
			return 0.375;
		case "ShiftL":
			return 0.625;
		case "ISO_Backslash":
			return 1.75;
		case "ShiftR":
			return 13.25;
		case "CtrlL":
			return 0.125;
		case "Fn":
			return 1.5;
		case "Windows":
			return 2.5;
		case "AltL":
			return 3.5;
		case "Space":
			return 7.0;
		case "AltGr":
			return 10.5;
		case "CopilotKey":
			return 12.0;
		case "ArrowLeft":
			return 13.0;
		case "ArrowUp":
		case "ArrowDown":
			return 14.0;
		case "ArrowRight":
			return 15.0;
		default:
			if (key.Row == 2)
			{
				return (double)key.Col + 0.5;
			}
			if (key.Row == 3)
			{
				return (double)key.Col + 0.75;
			}
			if (key.Row == 4)
			{
				return (double)key.Col + 0.25;
			}
			return key.Col;
		}
	}

	public static Color[] CreateDefaultAudioColumnColors()
	{
		Color[] array = new Color[AudioColumns.Length];
		for (int i = 0; i < array.Length; i++)
		{
			ref Color reference = ref array[i];
			reference = HueToColor(205.0 + (double)i * (560.0 / (double)Math.Max(1, array.Length - 1)));
		}
		return array;
	}

	private static int VirtualKeyFor(string name)
	{
		if (name.Length == 1)
		{
			char c = name[0];
			if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
			{
				return c;
			}
		}
		if (name.StartsWith("F") && name.Length <= 3 && int.TryParse(name.Substring(1), out var result) && result >= 1 && result <= 12)
		{
			return 111 + result;
		}
		return name switch
		{
			"Esc" => 27, 
			"Tab" => 9, 
			"CapsLock" => 20, 
			"ShiftL" => 160, 
			"ShiftR" => 161, 
			"CtrlL" => 162, 
			"AltL" => 164, 
			"AltGr" => 165, 
			"Windows" => 91, 
			"Space" => 32, 
			"Enter" => 13, 
			"Backspace" => 8, 
			"Del" => 46, 
			"Home" => 36, 
			"End" => 35, 
			"PgUp" => 33, 
			"PgDn" => 34, 
			"PrtSc" => 44, 
			"ArrowLeft" => 37, 
			"ArrowUp" => 38, 
			"ArrowRight" => 39, 
			"ArrowDown" => 40, 
			"Grave" => 192, 
			"Minus" => 189, 
			"Equals" => 187, 
			"BracketL" => 219, 
			"BracketR" => 221, 
			"Backslash" => 220, 
			"ISO_Backslash" => 226, 
			"Semicolon" => 186, 
			"Quote" => 222, 
			"Comma" => 188, 
			"Period" => 190, 
			"Slash" => 191, 
			"NumLock" => 144, 
			"Numpad0" => 96, 
			"Numpad1" => 97, 
			"Numpad2" => 98, 
			"Numpad3" => 99, 
			"Numpad4" => 100, 
			"Numpad5" => 101, 
			"Numpad6" => 102, 
			"Numpad7" => 103, 
			"Numpad8" => 104, 
			"Numpad9" => 105, 
			"NumpadMul" => 106, 
			"NumpadPlus" => 107, 
			"NumpadMinus" => 109, 
			"NumpadDecimal" => 110, 
			"NumpadDiv" => 111, 
			"NumpadEnter" => 232, 
			"CopilotKey" => 233, 
			_ => 0, 
		};
	}

	private void RaiseStatus(string text, bool error)
	{
		this.StatusChanged?.Invoke(text, error);
	}

	public void Dispose()
	{
		lock (lifecycleLock)
		{
			// 退出软件前先停渲染线程，保存当前仍在显示的颜色，再清屏归还官方控制。
			// 这里不调用 MarkLastFrameOff，否则黑帧会把刚保存的配色覆盖掉。
			if (!StopRenderer(clear: false))
			{
				return;
			}
			// 正常退出保存画面，用于同一次开机内续接；之后若是正常重启，
			// SessionEndReason 判定为重启时仍可续接这份退出画面；正常关机则回 7 色。
			SaveShownFrameForContinuity();
			lastShownFrame = null;
			if (!StopRenderer(clear: true))
			{
				return;
			}
			if (isolationActive || officialRefreshRequired)
			{
				RestoreOfficialKeyboardCore();
				return;
			}
			lock (deviceLock)
			{
				ReleaseDeviceToOfficialMode();
			}
			isolationActive = false;
		}
	}

	private static KeyEntry[] CreateKeyMap()
	{
		return new KeyEntry[102]
		{
			K("Esc", 21, 0, 0),
			K("F1", 45, 0, 1),
			K("F2", 69, 0, 2),
			K("F3", 93, 0, 3),
			K("F4", 117, 0, 4),
			K("F5", 141, 0, 5),
			K("F6", 165, 0, 6),
			K("F7", 189, 0, 7),
			K("F8", 213, 0, 8),
			K("F9", 237, 0, 9),
			K("F10", 261, 0, 10),
			K("F11", 285, 0, 11),
			K("F12", 309, 0, 12),
			K("FnLockCam", 333, 0, 13),
			K("PrtSc", 357, 0, 14),
			K("Del", 381, 0, 15),
			K("Home", 405, 0, 16),
			K("PgUp", 429, 0, 17),
			K("PgDn", 453, 0, 18),
			K("End", 477, 0, 19),
			K("Grave", 17, 1, 0),
			K("1", 41, 1, 1),
			K("2", 65, 1, 2),
			K("3", 89, 1, 3),
			K("4", 113, 1, 4),
			K("5", 137, 1, 5),
			K("6", 161, 1, 6),
			K("7", 185, 1, 7),
			K("8", 209, 1, 8),
			K("9", 233, 1, 9),
			K("0", 257, 1, 10),
			K("Minus", 281, 1, 11),
			K("Equals", 305, 1, 12),
			K("Backspace", 353, 1, 13),
			K("NumLock", 377, 1, 14),
			K("NumpadDiv", 401, 1, 15),
			K("NumpadMul", 425, 1, 16),
			K("NumpadMinus", 449, 1, 17),
			K("Tab", 13, 2, 0),
			K("Q", 61, 2, 1),
			K("W", 85, 2, 2),
			K("E", 109, 2, 3),
			K("R", 133, 2, 4),
			K("T", 157, 2, 5),
			K("Y", 181, 2, 6),
			K("U", 205, 2, 7),
			K("I", 229, 2, 8),
			K("O", 253, 2, 9),
			K("P", 277, 2, 10),
			K("BracketL", 301, 2, 11),
			K("BracketR", 325, 2, 12),
			K("Backslash", 349, 2, 13),
			K("Numpad7", 373, 2, 14),
			K("Numpad8", 397, 2, 15),
			K("Numpad9", 421, 2, 16),
			K("NumpadPlus", 445, 2, 17),
			K("CapsLock", 9, 3, 0),
			K("A", 57, 3, 1),
			K("S", 81, 3, 2),
			K("D", 105, 3, 3),
			K("F", 129, 3, 4),
			K("G", 153, 3, 5),
			K("H", 177, 3, 6),
			K("J", 201, 3, 7),
			K("K", 225, 3, 8),
			K("L", 249, 3, 9),
			K("Semicolon", 273, 3, 10),
			K("Quote", 297, 3, 11),
			K("Enter", 321, 3, 12),
			K("Numpad4", 369, 3, 13),
			K("Numpad5", 393, 3, 14),
			K("Numpad6", 417, 3, 15),
			K("ShiftL", 5, 4, 0),
			K("ISO_Backslash", 53, 4, 1),
			K("Z", 77, 4, 2),
			K("X", 101, 4, 3),
			K("C", 125, 4, 4),
			K("V", 149, 4, 5),
			K("B", 173, 4, 6),
			K("N", 197, 4, 7),
			K("M", 221, 4, 8),
			K("Comma", 245, 4, 9),
			K("Period", 269, 4, 10),
			K("Slash", 293, 4, 11),
			K("ShiftR", 341, 4, 12),
			K("Numpad1", 365, 4, 13),
			K("Numpad2", 389, 4, 14),
			K("Numpad3", 413, 4, 15),
			K("NumpadEnter", 437, 4, 16),
			K("CtrlL", 1, 5, 0),
			K("Fn", 49, 5, 1),
			K("Windows", 73, 5, 2),
			K("AltL", 97, 5, 3),
			K("Space", 169, 5, 4),
			K("AltGr", 241, 5, 5),
			K("CopilotKey", 289, 5, 6),
			K("ArrowUp", 337, 5, 7),
			K("Numpad0", 385, 5, 8),
			K("NumpadDecimal", 409, 5, 9),
			K("ArrowLeft", 313, 6, 6),
			K("ArrowDown", 433, 6, 7),
			K("ArrowRight", 361, 6, 8)
		};
	}

	private static KeyEntry K(string name, int offset, int row, int col)
	{
		return new KeyEntry(name, offset, row, col);
	}

}
