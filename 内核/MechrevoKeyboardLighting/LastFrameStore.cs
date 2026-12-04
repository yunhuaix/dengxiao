using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MechrevoKeyboardLighting;

/// <summary>
/// 记录"键盘上最后一次真实显示的画面"。只为启动续接服务：
/// 同一次开机内再次接管时，若灯还停留在这一帧，就原样接上；若已正常熄灭，则从黑场柔和亮起。
/// 正常关机属于冷启动，启动回固件初始 7 色；正常重启优先续接重启前画面。
///
/// 文件很小（约 0.5 KB），只在正常关闭/退出/关机时落盘，运行中不周期备份。
/// v3 同时记录 Windows BootId 和开机时刻：BootId 能可靠区分同一次开机与重启，
/// 避免旧版"分钟级开机时间 + 2 分钟容差"在快速重启时误判为同一次开机。
/// </summary>
internal static class LastFrameStore
{
	private const string MagicV1 = "KBFR1";

	private const string MagicV3 = "KBFR3";

	private const int VersionV1 = 1;

	private const int VersionV3 = 3;

	private const int HeaderSizeV1 = 19;

	private const int HeaderSizeV3 = 23;

	private const int FrameSize = 512;

	private const int MaxFileSize = HeaderSizeV3 + FrameSize + 64;

	private const uint BootIdUnavailable = uint.MaxValue;

	private const long SameBootToleranceTicks = TimeSpan.TicksPerSecond * 5L;

	private const string BootIdRegistryPath = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management\PrefetchParameters";

	private static readonly uint CachedBootId = ReadBootId();

	private static readonly long CachedBootTimeTicks = ReadBootTimeUtcTicks();

	private const string FileName = "lastframe.bin";

	private const uint MoveFileReplaceExisting = 1u;

	private const uint MoveFileWriteThrough = 8u;

	private static readonly object SaveLock = new object();

	public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MechrevoKeyboardLighting", FileName);

	/// <summary>保存最后一帧。cleanShutdown 用于区分正常关机/重启与异常退出。</summary>
	public static void Save(string path, byte[] frame, int brightness, bool lit, bool cleanShutdown = false)
	{
		if (path == null || frame == null || frame.Length != FrameSize)
		{
			return;
		}
		lock (SaveLock)
		{
			string directory = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(directory))
			{
				Directory.CreateDirectory(directory);
			}
			string text = path + ".tmp";
			using (FileStream fileStream = new FileStream(text, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
			{
				using (BinaryWriter binaryWriter = new BinaryWriter(fileStream))
				{
					binaryWriter.Write(new byte[5] { (byte)'K', (byte)'B', (byte)'F', (byte)'R', (byte)'3' });
					binaryWriter.Write(VersionV3);
					binaryWriter.Write(CachedBootId);
					binaryWriter.Write(CachedBootTimeTicks);
					byte b = (byte)((lit ? 1 : 0) | (cleanShutdown ? 2 : 0));
					binaryWriter.Write(b);
					binaryWriter.Write((byte)Math.Max(0, Math.Min(100, brightness)));
					binaryWriter.Write(frame, 0, FrameSize);
					binaryWriter.Flush();
					fileStream.Flush(true);
				}
			}
			if (File.Exists(path))
			{
				if (!ReplaceAtomically(text, path))
				{
					// 替换失败时保留旧文件，删掉临时文件；绝不用非原子的 Copy 覆盖，
					// 避免掉电/结束进程时留下半帧文件导致下次无法续接。
					try
					{
						File.Delete(text);
					}
					catch
					{
					}
				}
				return;
			}
			File.Move(text, path);
		}
	}

	/// <summary>优先用 File.Replace；Windows 回退到 MoveFileEx(REPLACE_EXISTING|WRITE_THROUGH)。</summary>
	private static bool ReplaceAtomically(string source, string destination)
	{
		try
		{
			File.Replace(source, destination, null, true);
			return true;
		}
		catch
		{
		}
		try
		{
			if (Environment.OSVersion.Platform == PlatformID.Win32NT)
			{
				return MoveFileEx(source, destination, MoveFileReplaceExisting | MoveFileWriteThrough);
			}
		}
		catch
		{
		}
		return false;
	}

	/// <summary>
	/// 读取最后一帧。cleanShutdown=true 表示上次是正常关机/重启落盘，
	/// 下次启动会结合 SessionEndReason 判断：关机回固件初始布局，重启优先续接。
	/// </summary>
	public static bool TryLoad(string path, out byte[] frame, out int brightness, out bool lit, out bool sameBoot, out bool cleanShutdown)
	{
		frame = null;
		brightness = 0;
		lit = false;
		sameBoot = false;
		cleanShutdown = false;
		try
		{
			if (path == null || !File.Exists(path))
			{
				return false;
			}
			FileInfo fileInfo = new FileInfo(path);
			if (fileInfo.Length < HeaderSizeV1 + FrameSize || fileInfo.Length > MaxFileSize)
			{
				return false;
			}
			byte[] array = File.ReadAllBytes(path);
			if (array.Length < HeaderSizeV1 + FrameSize)
			{
				return false;
			}
			int num;
			if (array[0] == (byte)'K' && array[1] == (byte)'B' && array[2] == (byte)'F' && array[3] == (byte)'R' && array[4] == (byte)'1')
			{
				if (BitConverter.ToInt32(array, 5) != VersionV1)
				{
					return false;
				}
				long num2 = BitConverter.ToInt64(array, 9);
				lit = array[17] != 0;
				brightness = array[18];
				num = HeaderSizeV1;
				// v1 只有分钟级开机时间，保留旧版兼容逻辑。
				long num3 = CurrentBootMinutes();
				long num4 = ((num3 >= num2) ? (num3 - num2) : (num2 - num3));
				sameBoot = num4 <= 2;
			}
			else if (array[0] == (byte)'K' && array[1] == (byte)'B' && array[2] == (byte)'F' && array[3] == (byte)'R' && array[4] == (byte)'3')
			{
				if (array.Length < HeaderSizeV3 + FrameSize || BitConverter.ToInt32(array, 5) != VersionV3)
				{
					return false;
				}
				uint num5 = BitConverter.ToUInt32(array, 9);
				long num6 = BitConverter.ToInt64(array, 13);
				byte b = array[21];
				lit = (b & 1) != 0;
				cleanShutdown = (b & 2) != 0;
				brightness = array[22];
				num = HeaderSizeV3;
				uint num7 = CachedBootId;
				if (num5 != BootIdUnavailable && num7 != BootIdUnavailable)
				{
					// BootId 每次成功启动递增，比时间戳可靠。
					sameBoot = num5 == num7;
				}
				else
				{
					long num8 = CachedBootTimeTicks;
					long num9 = ((num8 >= num6) ? (num8 - num6) : (num6 - num8));
					sameBoot = num9 <= SameBootToleranceTicks;
				}
			}
			else
			{
				return false;
			}
			byte[] array2 = new byte[FrameSize];
			Buffer.BlockCopy(array, num, array2, 0, FrameSize);
			frame = array2;
			return true;
		}
		catch
		{
			return false;
		}
	}

	/// <summary>以 UTC 分钟为单位的开机时刻，仅供 v1 旧文件兼容使用。</summary>
	private static long CurrentBootMinutes()
	{
		return CachedBootTimeTicks / TimeSpan.TicksPerMinute;
	}

	/// <summary>以 UTC 100ns 为单位的开机时刻；用于 BootId 不可用时的时间兜底。</summary>
	private static long ReadBootTimeUtcTicks()
	{
		ulong num;
		try
		{
			num = GetTickCount64();
		}
		catch
		{
			num = (uint)Environment.TickCount;
		}
		long num2 = (long)num * TimeSpan.TicksPerMillisecond;
		return DateTime.UtcNow.Ticks - num2;
	}

	/// <summary>
	/// 读取 Windows BootId。正常系统上该值每次成功启动递增；
	/// 读不到时返回 uint.MaxValue，改用开机时刻比较。
	/// </summary>
	private static uint ReadBootId()
	{
		try
		{
			using (RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
			{
				using (RegistryKey registryKey2 = registryKey.OpenSubKey(BootIdRegistryPath))
				{
					if (registryKey2 != null)
					{
						uint? num = ConvertRegistryValue(registryKey2.GetValue("BootId", null));
						if (num.HasValue)
						{
							return num.Value;
						}
					}
				}
			}
		}
		catch
		{
		}
		try
		{
			uint? num2 = ConvertRegistryValue(Registry.GetValue("HKEY_LOCAL_MACHINE\\" + BootIdRegistryPath, "BootId", null));
			if (num2.HasValue)
			{
				return num2.Value;
			}
		}
		catch
		{
		}
		return BootIdUnavailable;
	}

	private static uint? ConvertRegistryValue(object value)
	{
		if (value is int)
		{
			return (uint)(int)value;
		}
		if (value is long)
		{
			return (uint)(long)value;
		}
		if (value is uint)
		{
			return (uint)value;
		}
		if (value is string)
		{
			uint result;
			if (uint.TryParse((string)value, out result))
			{
				return result;
			}
		}
		return null;
	}

	[DllImport("kernel32.dll")]
	private static extern ulong GetTickCount64();

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool MoveFileEx(string existingFileName, string newFileName, uint flags);
}
