using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MechrevoKeyboardLighting;

internal sealed class AudioSpectrumMeter : IDisposable
{
	[StructLayout(LayoutKind.Sequential, Pack = 2)]
	private struct WAVEFORMATEX
	{
		public ushort FormatTag;

		public ushort Channels;

		public uint SamplesPerSecond;

		public uint AverageBytesPerSecond;

		public ushort BlockAlign;

		public ushort BitsPerSample;

		public ushort ExtraSize;
	}

	private struct AudioClientProcessLoopbackParams
	{
		public uint TargetProcessId;

		public int ProcessLoopbackMode;
	}

	private struct AudioClientActivationParams
	{
		public int ActivationType;

		public AudioClientProcessLoopbackParams ProcessLoopbackParams;
	}

	private struct Blob
	{
		public uint Size;

		public IntPtr Data;
	}

	[StructLayout(LayoutKind.Explicit)]
	private struct PropertyVariant
	{
		[FieldOffset(0)]
		public ushort VariantType;

		[FieldOffset(8)]
		public Blob Blob;
	}

	[ComImport]
	[Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioClient
	{
		[PreserveSig]
		int Initialize(int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, ref Guid audioSessionGuid);

		[PreserveSig]
		int GetBufferSize(out uint bufferFrames);

		[PreserveSig]
		int GetStreamLatency(out long latency);

		[PreserveSig]
		int GetCurrentPadding(out uint paddingFrames);

		[PreserveSig]
		int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);

		[PreserveSig]
		int GetMixFormat(out IntPtr deviceFormat);

		[PreserveSig]
		int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

		[PreserveSig]
		int Start();

		[PreserveSig]
		int Stop();

		[PreserveSig]
		int Reset();

		[PreserveSig]
		int SetEventHandle(IntPtr eventHandle);

		[PreserveSig]
		int GetService(ref Guid interfaceId, [MarshalAs(UnmanagedType.IUnknown)] out object service);
	}

	[ComImport]
	[Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	private interface IAudioCaptureClient
	{
		[PreserveSig]
		int GetBuffer(out IntPtr data, out uint framesToRead, out uint flags, out ulong devicePosition, out ulong qpcPosition);

		[PreserveSig]
		int ReleaseBuffer(uint framesRead);

		[PreserveSig]
		int GetNextPacketSize(out uint nextPacketFrames);
	}

	private sealed class AudioInterfaceCompletionHandler : IDisposable
	{
		[UnmanagedFunctionPointer(CallingConvention.StdCall)]
		private delegate int QueryInterfaceDelegate(IntPtr instance, IntPtr interfaceId, out IntPtr interfacePointer);

		[UnmanagedFunctionPointer(CallingConvention.StdCall)]
		private delegate uint ReferenceDelegate(IntPtr instance);

		[UnmanagedFunctionPointer(CallingConvention.StdCall)]
		private delegate int ActivateCompletedDelegate(IntPtr instance, IntPtr operation);

		[UnmanagedFunctionPointer(CallingConvention.StdCall)]
		private delegate int GetActivateResultDelegate(IntPtr operation, out int activateResult, out IntPtr activatedInterface);

		private static readonly Guid IUnknownId = new Guid("00000000-0000-0000-C000-000000000046");

		private static readonly Guid CompletionHandlerId = new Guid("41D949AB-9862-444A-80F6-C261334DA5EB");

		private static readonly Guid AgileObjectId = new Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90");

		private static readonly QueryInterfaceDelegate QueryInterfaceFunction = QueryInterface;

		private static readonly ReferenceDelegate AddReferenceFunction = AddReference;

		private static readonly ReferenceDelegate ReleaseReferenceFunction = ReleaseReference;

		private static readonly ActivateCompletedDelegate ActivateCompletedFunction = ActivateCompleted;

		private static readonly IntPtr VirtualTable = CreateVirtualTable();

		private readonly ManualResetEvent completed = new ManualResetEvent(initialState: false);

		private GCHandle selfHandle;

		private IntPtr instance;

		private int referenceCount = 1;

		private IntPtr activatedInterface;

		public int Result { get; private set; } = -2147418113;


		public IntPtr InterfacePointer => instance;

		public AudioInterfaceCompletionHandler()
		{
			selfHandle = GCHandle.Alloc(this);
			instance = Marshal.AllocHGlobal(IntPtr.Size * 2);
			Marshal.WriteIntPtr(instance, VirtualTable);
			Marshal.WriteIntPtr(instance, IntPtr.Size, GCHandle.ToIntPtr(selfHandle));
		}

		private static IntPtr CreateVirtualTable()
		{
			IntPtr intPtr = Marshal.AllocHGlobal(IntPtr.Size * 4);
			_ = IntPtr.Size;
			Marshal.WriteIntPtr(intPtr, 0, Marshal.GetFunctionPointerForDelegate(QueryInterfaceFunction));
			Marshal.WriteIntPtr(intPtr, IntPtr.Size, Marshal.GetFunctionPointerForDelegate(AddReferenceFunction));
			Marshal.WriteIntPtr(intPtr, 2 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(ReleaseReferenceFunction));
			Marshal.WriteIntPtr(intPtr, 3 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate(ActivateCompletedFunction));
			return intPtr;
		}

		private static AudioInterfaceCompletionHandler FromInstance(IntPtr instance)
		{
			return (AudioInterfaceCompletionHandler)GCHandle.FromIntPtr(Marshal.ReadIntPtr(instance, IntPtr.Size)).Target;
		}

		private static int QueryInterface(IntPtr instance, IntPtr interfaceId, out IntPtr interfacePointer)
		{
			Guid guid = (Guid)Marshal.PtrToStructure(interfaceId, typeof(Guid));
			if (guid == IUnknownId || guid == CompletionHandlerId || guid == AgileObjectId)
			{
				interfacePointer = instance;
				AddReference(instance);
				return 0;
			}
			interfacePointer = IntPtr.Zero;
			return -2147467262;
		}

		private static uint AddReference(IntPtr instance)
		{
			return (uint)Interlocked.Increment(ref FromInstance(instance).referenceCount);
		}

		private static uint ReleaseReference(IntPtr instance)
		{
			AudioInterfaceCompletionHandler audioInterfaceCompletionHandler = FromInstance(instance);
			int num = Interlocked.Decrement(ref audioInterfaceCompletionHandler.referenceCount);
			if (num == 0)
			{
				audioInterfaceCompletionHandler.instance = IntPtr.Zero;
				IntPtr intPtr = Interlocked.Exchange(ref audioInterfaceCompletionHandler.activatedInterface, IntPtr.Zero);
				if (intPtr != IntPtr.Zero)
				{
					Marshal.Release(intPtr);
				}
				audioInterfaceCompletionHandler.completed.Dispose();
				audioInterfaceCompletionHandler.selfHandle.Free();
				Marshal.FreeHGlobal(instance);
			}
			return (uint)num;
		}

		private static int ActivateCompleted(IntPtr instance, IntPtr operation)
		{
			AudioInterfaceCompletionHandler audioInterfaceCompletionHandler = FromInstance(instance);
			try
			{
				int activateResult;
				IntPtr intPtr;
				int num = ((GetActivateResultDelegate)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(operation), 3 * IntPtr.Size), typeof(GetActivateResultDelegate)))(operation, out activateResult, out intPtr);
				audioInterfaceCompletionHandler.Result = ((num < 0) ? num : activateResult);
				if (audioInterfaceCompletionHandler.Result >= 0 && intPtr != IntPtr.Zero)
				{
					IntPtr ppv = IntPtr.Zero;
					try
					{
						Guid iid = typeof(IAudioClient).GUID;
						audioInterfaceCompletionHandler.Result = Marshal.QueryInterface(intPtr, ref iid, out ppv);
						if (audioInterfaceCompletionHandler.Result >= 0)
						{
							audioInterfaceCompletionHandler.activatedInterface = ppv;
							ppv = IntPtr.Zero;
						}
					}
					finally
					{
						if (ppv != IntPtr.Zero)
						{
							Marshal.Release(ppv);
						}
						Marshal.Release(intPtr);
					}
				}
			}
			catch (Exception e)
			{
				audioInterfaceCompletionHandler.Result = Marshal.GetHRForException(e);
			}
			finally
			{
				audioInterfaceCompletionHandler.completed.Set();
			}
			return 0;
		}

		public bool Wait(int millisecondsTimeout)
		{
			return completed.WaitOne(millisecondsTimeout);
		}

		public IntPtr TakeActivatedInterface()
		{
			return Interlocked.Exchange(ref activatedInterface, IntPtr.Zero);
		}

		public void Dispose()
		{
			IntPtr intPtr = Interlocked.Exchange(ref instance, IntPtr.Zero);
			if (intPtr != IntPtr.Zero)
			{
				instance = intPtr;
				ReleaseReference(intPtr);
			}
		}
	}

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int AudioClientInitializeDelegate(IntPtr instance, int shareMode, uint streamFlags, long bufferDuration, long periodicity, IntPtr format, ref Guid audioSessionGuid);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int AudioClientSimpleDelegate(IntPtr instance);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int AudioClientGetServiceDelegate(IntPtr instance, ref Guid interfaceId, out IntPtr service);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CaptureGetBufferDelegate(IntPtr instance, out IntPtr data, out uint framesToRead, out uint flags, out ulong devicePosition, out ulong qpcPosition);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CaptureReleaseBufferDelegate(IntPtr instance, uint framesRead);

	[UnmanagedFunctionPointer(CallingConvention.StdCall)]
	private delegate int CaptureGetNextPacketSizeDelegate(IntPtr instance, out uint nextPacketFrames);

	private const int FftSize = 2048;

	private const double SpectrumDistributionExponent = 0.94;

	private const uint AudioClientStreamFlagsLoopback = 131072u;

	private const uint AudioClientStreamFlagsAutoConvertPcm = 2147483648u;

	private const uint AudioClientBufferFlagsSilent = 2u;

	private const int ReconnectIntervalMilliseconds = 1000;

	private const ushort VariantTypeBlob = 65;

	private const int AudioClientActivationTypeProcessLoopback = 1;

	private const int ProcessLoopbackModeExcludeTargetProcessTree = 1;

	private const string VirtualAudioDeviceProcessLoopback = "VAD\\Process_Loopback";

	private IntPtr audioClient;

	private IntPtr captureClient;

	private AudioClientSimpleDelegate audioClientStop;

	private CaptureGetBufferDelegate captureGetBuffer;

	private CaptureReleaseBufferDelegate captureReleaseBuffer;

	private CaptureGetNextPacketSizeDelegate captureGetNextPacketSize;

	private int reconnectAfterTick;

	// 2048 点 FFT 只需要最近 2048 个样本；环就取 2048，比原来的 8192 省 48 KB。
	private readonly double[] sampleRing = new double[2048];

	// 音频分析热路径复用缓冲区，避免每帧分配 2×2048 double 和多个波段数组。
	private readonly double[] fftReal = new double[2048];

	private readonly double[] fftImag = new double[2048];

	private readonly double[] bandBuffer = new double[64];

	private byte[] packetBuffer = new byte[0];

	private static readonly double[] Window = CreateWindow();

	private int ringWrite;

	private int sampleCount;

	private int channels;

	private int sampleRate;

	private int blockAlign;

	private int bitsPerSample;

	private bool floatingPoint;

	private bool disposed;

	public AudioSpectrumMeter()
	{
		TryOpen();
	}

	public double[] ReadSpectrum(int bandCount)
	{
		if (bandCount <= 0)
		{
			throw new ArgumentOutOfRangeException("bandCount");
		}
		int num = Math.Min(64, bandCount);
		if (disposed)
		{
			Array.Clear(bandBuffer, 0, num);
			return bandBuffer;
		}
		try
		{
			EnsureOpen();
			if (captureClient == IntPtr.Zero)
			{
				Array.Clear(bandBuffer, 0, num);
				return bandBuffer;
			}
			DrainPackets();
			return Analyze(num);
		}
		catch
		{
			Close();
			ScheduleReconnect();
			Array.Clear(bandBuffer, 0, num);
			return bandBuffer;
		}
	}

	private void EnsureOpen()
	{
		if (!disposed && captureClient == IntPtr.Zero && HasTickElapsed(reconnectAfterTick))
		{
			TryOpen();
		}
	}

	private void TryOpen()
	{
		try
		{
			Open();
		}
		catch
		{
			Close();
			ScheduleReconnect();
		}
	}

	private void ScheduleReconnect()
	{
		reconnectAfterTick = Environment.TickCount + 1000;
	}

	private static bool HasTickElapsed(int deadline)
	{
		return Environment.TickCount - deadline >= 0;
	}

	private void Open()
	{
		IntPtr intPtr = IntPtr.Zero;
		IntPtr intPtr2 = IntPtr.Zero;
		IntPtr activationOperation = IntPtr.Zero;
		AudioInterfaceCompletionHandler audioInterfaceCompletionHandler = null;
		try
		{
			AudioClientActivationParams audioClientActivationParams = default(AudioClientActivationParams);
			audioClientActivationParams.ActivationType = 1;
			audioClientActivationParams.ProcessLoopbackParams = new AudioClientProcessLoopbackParams
			{
				TargetProcessId = GetCurrentProcessId(),
				ProcessLoopbackMode = 1
			};
			AudioClientActivationParams structure = audioClientActivationParams;
			intPtr = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(AudioClientActivationParams)));
			Marshal.StructureToPtr(structure, intPtr, fDeleteOld: false);
			PropertyVariant propertyVariant = default(PropertyVariant);
			propertyVariant.VariantType = 65;
			propertyVariant.Blob = new Blob
			{
				Size = (uint)Marshal.SizeOf(typeof(AudioClientActivationParams)),
				Data = intPtr
			};
			PropertyVariant activationParams = propertyVariant;
			audioInterfaceCompletionHandler = new AudioInterfaceCompletionHandler();
			Guid interfaceId = typeof(IAudioClient).GUID;
			Check(ActivateAudioInterfaceAsync("VAD\\Process_Loopback", ref interfaceId, ref activationParams, audioInterfaceCompletionHandler.InterfacePointer, out activationOperation), "系统进程回环激活");
			if (!audioInterfaceCompletionHandler.Wait(5000))
			{
				throw new TimeoutException("系统进程回环激活超时");
			}
			Check(audioInterfaceCompletionHandler.Result, "系统进程回环激活结果");
			audioClient = audioInterfaceCompletionHandler.TakeActivatedInterface();
			if (audioClient == IntPtr.Zero)
			{
				throw new InvalidOperationException("系统进程回环没有返回音频客户端");
			}
			AudioClientInitializeDelegate comFunction = GetComFunction<AudioClientInitializeDelegate>(audioClient, 3);
			AudioClientSimpleDelegate comFunction2 = GetComFunction<AudioClientSimpleDelegate>(audioClient, 10);
			audioClientStop = GetComFunction<AudioClientSimpleDelegate>(audioClient, 11);
			AudioClientGetServiceDelegate comFunction3 = GetComFunction<AudioClientGetServiceDelegate>(audioClient, 14);
			WAVEFORMATEX structure2 = new WAVEFORMATEX
			{
				FormatTag = 1,
				Channels = 2,
				SamplesPerSecond = 44100u,
				AverageBytesPerSecond = 176400u,
				BlockAlign = 4,
				BitsPerSample = 16,
				ExtraSize = 0
			};
			intPtr2 = Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(WAVEFORMATEX)));
			Marshal.StructureToPtr(structure2, intPtr2, fDeleteOld: false);
			channels = 2;
			sampleRate = 44100;
			blockAlign = 4;
			bitsPerSample = 16;
			floatingPoint = false;
			Guid audioSessionGuid = Guid.Empty;
			Check(comFunction(audioClient, 0, 2147614720u, 0L, 0L, intPtr2, ref audioSessionGuid), "系统进程回环初始化");
			Guid interfaceId2 = typeof(IAudioCaptureClient).GUID;
			Check(comFunction3(audioClient, ref interfaceId2, out captureClient), "IAudioCaptureClient 激活");
			captureGetBuffer = GetComFunction<CaptureGetBufferDelegate>(captureClient, 3);
			captureReleaseBuffer = GetComFunction<CaptureReleaseBufferDelegate>(captureClient, 4);
			captureGetNextPacketSize = GetComFunction<CaptureGetNextPacketSizeDelegate>(captureClient, 5);
			Check(comFunction2(audioClient), "IAudioClient.Start");
			reconnectAfterTick = 0;
		}
		catch (Exception ex)
		{
			Close();
			throw new InvalidOperationException("无法读取 Windows 当前播放音频：" + ex.Message, ex);
		}
		finally
		{
			if (activationOperation != IntPtr.Zero)
			{
				Marshal.Release(activationOperation);
			}
			audioInterfaceCompletionHandler?.Dispose();
			if (intPtr != IntPtr.Zero)
			{
				Marshal.FreeCoTaskMem(intPtr);
			}
			if (intPtr2 != IntPtr.Zero)
			{
				Marshal.FreeCoTaskMem(intPtr2);
			}
		}
	}

	private void DrainPackets()
	{
		while (true)
		{
			Check(captureGetNextPacketSize(captureClient, out var nextPacketFrames), "GetNextPacketSize");
			if (nextPacketFrames == 0)
			{
				break;
			}
			Check(captureGetBuffer(captureClient, out var data, out var framesToRead, out var flags, out var _, out var _), "GetBuffer");
			try
			{
				if ((flags & 2u) != 0 || data == IntPtr.Zero)
				{
					for (uint num = 0u; num < framesToRead; num++)
					{
						AppendSample(0.0);
					}
					continue;
				}
				int num2 = checked((int)framesToRead * blockAlign);
				if (packetBuffer.Length < num2)
				{
					packetBuffer = new byte[num2];
				}
				byte[] array = packetBuffer;
				Marshal.Copy(data, array, 0, num2);
				int num3 = Math.Max(1, blockAlign / channels);
				for (int i = 0; i < framesToRead; i++)
				{
					double num4 = 0.0;
					for (int j = 0; j < channels; j++)
					{
						int offset = i * blockAlign + j * num3;
						num4 += DecodeSample(array, offset, num3);
					}
					AppendSample(num4 / (double)channels);
				}
			}
			finally
			{
				Check(captureReleaseBuffer(captureClient, framesToRead), "ReleaseBuffer");
			}
		}
	}

	private double DecodeSample(byte[] buffer, int offset, int bytesPerSample)
	{
		double num;
		if (floatingPoint && bytesPerSample >= 8)
		{
			num = BitConverter.ToDouble(buffer, offset);
		}
		else if (floatingPoint && bytesPerSample >= 4)
		{
			num = BitConverter.ToSingle(buffer, offset);
		}
		else if (bitsPerSample <= 8)
		{
			num = (double)(buffer[offset] - 128) / 128.0;
		}
		else if (bitsPerSample <= 16)
		{
			num = (double)BitConverter.ToInt16(buffer, offset) / 32768.0;
		}
		else if (bitsPerSample <= 24 || bytesPerSample == 3)
		{
			int num2 = buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16);
			if (((uint)num2 & 0x800000u) != 0)
			{
				num2 |= -16777216;
			}
			num = (double)num2 / 8388608.0;
		}
		else
		{
			num = (double)BitConverter.ToInt32(buffer, offset) / 2147483648.0;
		}
		if (double.IsNaN(num) || double.IsInfinity(num))
		{
			return 0.0;
		}
		return Math.Max(-1.0, Math.Min(1.0, num));
	}

	private void AppendSample(double value)
	{
		sampleRing[ringWrite] = value;
		ringWrite = (ringWrite + 1) % sampleRing.Length;
		if (sampleCount < sampleRing.Length)
		{
			sampleCount++;
		}
	}

	private static double[] CreateWindow()
	{
		double[] array = new double[2048];
		for (int i = 0; i < array.Length; i++)
		{
			array[i] = 0.5 - 0.5 * Math.Cos(Math.PI * 2.0 * (double)i / 2047.0);
		}
		return array;
	}

	private double[] Analyze(int bandCount)
	{
		double[] array = bandBuffer;
		Array.Clear(array, 0, bandCount);
		if (sampleCount < 256)
		{
			return array;
		}
		int num = Math.Min(sampleCount, 2048);
		int num2 = ringWrite - num;
		if (num2 < 0)
		{
			num2 += sampleRing.Length;
		}
		int num3 = 2048 - num;
		// fftReal 的尾部保持为零，fftImag 每次都要清零；省去每帧重新分配两个 2048 数组。
		Array.Clear(fftReal, 0, num3);
		Array.Clear(fftImag, 0, 2048);
		for (int i = 0; i < num; i++)
		{
			fftReal[num3 + i] = sampleRing[(num2 + i) % sampleRing.Length] * Window[num3 + i];
		}
		ForwardFft(fftReal, fftImag);
		double num5 = 55.0;
		double num6 = Math.Min(8000.0, (double)sampleRate * 0.46);
		for (int j = 0; j < bandCount; j++)
		{
			double y = Math.Pow((double)j / (double)bandCount, 0.94);
			double y2 = Math.Pow((double)(j + 1) / (double)bandCount, 0.94);
			double num7 = num5 * Math.Pow(num6 / num5, y);
			double num8 = num5 * Math.Pow(num6 / num5, y2);
			int num9 = Math.Max(1, (int)Math.Floor(num7 * 2048.0 / (double)sampleRate));
			int num10 = Math.Min(1023, (int)Math.Ceiling(num8 * 2048.0 / (double)sampleRate));
			double num11 = 0.0;
			for (int k = num9; k <= num10; k++)
			{
				double num12 = Math.Sqrt(fftReal[k] * fftReal[k] + fftImag[k] * fftImag[k]) / 1024.0;
				if (num12 > num11)
				{
					num11 = num12;
				}
			}
			double num13 = 20.0 * Math.Log10(num11 + 1E-09);
			double x = (double)j / (double)Math.Max(1, bandCount - 1);
			double val = (num13 + 10.0 * Math.Pow(x, 1.15) + 52.0) / 46.0;
			val = Math.Max(0.0, Math.Min(1.0, val));
			array[j] = Math.Pow(val, 1.12);
		}
		return array;
	}

	private static void ForwardFft(double[] real, double[] imaginary)
	{
		int num = real.Length;
		int num2 = 0;
		for (int i = 1; i < num; i++)
		{
			int num3 = num >> 1;
			while ((num2 & num3) != 0)
			{
				num2 ^= num3;
				num3 >>= 1;
			}
			num2 ^= num3;
			if (i < num2)
			{
				double num4 = real[i];
				real[i] = real[num2];
				real[num2] = num4;
				num4 = imaginary[i];
				imaginary[i] = imaginary[num2];
				imaginary[num2] = num4;
			}
		}
		for (int num5 = 2; num5 <= num; num5 <<= 1)
		{
			double num6 = Math.PI * -2.0 / (double)num5;
			double num7 = Math.Cos(num6);
			double num8 = Math.Sin(num6);
			for (int j = 0; j < num; j += num5)
			{
				double num9 = 1.0;
				double num10 = 0.0;
				int num11 = num5 >> 1;
				for (int k = 0; k < num11; k++)
				{
					int num12 = j + k;
					int num13 = num12 + num11;
					double num14 = real[num13] * num9 - imaginary[num13] * num10;
					double num15 = real[num13] * num10 + imaginary[num13] * num9;
					real[num13] = real[num12] - num14;
					imaginary[num13] = imaginary[num12] - num15;
					real[num12] += num14;
					imaginary[num12] += num15;
					double num16 = num9 * num7 - num10 * num8;
					num10 = num9 * num8 + num10 * num7;
					num9 = num16;
				}
			}
		}
	}

	private static void Check(int result, string operation)
	{
		if (result < 0)
		{
			throw new COMException(operation + " 返回 0x" + result.ToString("X8"), result);
		}
	}

	private void Close()
	{
		if (audioClient != IntPtr.Zero && audioClientStop != null)
		{
			try
			{
				audioClientStop(audioClient);
			}
			catch
			{
			}
		}
		if (captureClient != IntPtr.Zero)
		{
			Marshal.Release(captureClient);
		}
		if (audioClient != IntPtr.Zero)
		{
			Marshal.Release(audioClient);
		}
		captureClient = IntPtr.Zero;
		audioClient = IntPtr.Zero;
		audioClientStop = null;
		captureGetBuffer = null;
		captureReleaseBuffer = null;
		captureGetNextPacketSize = null;
		ringWrite = 0;
		sampleCount = 0;
		Array.Clear(sampleRing, 0, sampleRing.Length);
	}

	private static T GetComFunction<T>(IntPtr instance, int methodIndex) where T : class
	{
		return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), methodIndex * IntPtr.Size), typeof(T));
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;
		Close();
		GC.SuppressFinalize(this);
	}

	[DllImport("Mmdevapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
	private static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath, ref Guid interfaceId, ref PropertyVariant activationParams, IntPtr completionHandler, out IntPtr activationOperation);

	[DllImport("kernel32.dll", ExactSpelling = true)]
	private static extern uint GetCurrentProcessId();
}
