using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MechrevoKeyboardLighting;

/// <summary>
/// 判断"上一次 Windows 会话结束"是重启还是关机。
/// Windows 不会通过 SessionEnding / WM_QUERYENDSESSION 告诉应用这一点；
/// 这里读系统日志 1074（User32）里的 Shutdown Type：
///   restart    -> 重启，下一次启动优先续接重启前画面
///   power off  -> 关机，按冷启动回固件初始 7 色
/// 没有 1074（例如按住电源键强制断电、蓝屏）时按冷启动处理。
/// </summary>
internal static class SessionEndReason
{
	private const int Unknown = 0;
	private const int Shutdown = 1;
	private const int Restart = 2;

	private static int cached = Unknown;

	[DllImport("kernel32.dll")]
	private static extern ulong GetTickCount64();

	/// <summary>上一次正常结束是不是"重启"。只缓存一次，避免重连时重复读日志。</summary>
	public static bool WasRestart()
	{
		if (cached != Unknown)
		{
			return cached == Restart;
		}
		cached = Shutdown;
		if (Environment.OSVersion.Platform != PlatformID.Win32NT)
		{
			return false;
		}
		try
		{
			double uptimeMs;
			try
			{
				uptimeMs = (double)GetTickCount64();
			}
			catch
			{
				uptimeMs = (double)Environment.TickCount;
			}
			DateTime bootTime = DateTime.Now - TimeSpan.FromMilliseconds(uptimeMs);
			using (EventLog log = new EventLog("System", "."))
			{
				EventLogEntryCollection entries = log.Entries;
				int count = entries.Count;
				int scanned = 0;
				for (int i = count - 1; i >= 0 && scanned < 5000; i--, scanned++)
				{
					EventLogEntry entry = entries[i];
					if (!string.Equals(entry.Source, "User32", StringComparison.OrdinalIgnoreCase) || entry.EventID != 1074)
					{
						continue;
					}
					// 只认当前这次启动之前、且离启动时间不远的 1074；
					// 太老的 1074 可能是上一次重启，不能拿来判断这一次。
					if (entry.TimeGenerated > bootTime.AddSeconds(2))
					{
						continue;
					}
					if (entry.TimeGenerated < bootTime.AddMinutes(-20))
					{
						break;
					}
					string[] data = entry.ReplacementStrings;
					string type = (data != null && data.Length >= 5) ? (data[4] ?? string.Empty) : string.Empty;
					if (type.IndexOf("restart", StringComparison.OrdinalIgnoreCase) >= 0
						|| type.IndexOf("重新启动", StringComparison.Ordinal) >= 0
						|| type.IndexOf("重启", StringComparison.Ordinal) >= 0)
					{
						cached = Restart;
						return true;
					}
					if (type.Length > 0)
					{
						cached = Shutdown;
						return false;
					}
					// 数据字段不可用时再看消息文本；仍无法识别就保守按关机处理。
					string message = entry.Message ?? string.Empty;
					if (message.IndexOf("restart", StringComparison.OrdinalIgnoreCase) >= 0
						|| message.IndexOf("重新启动", StringComparison.Ordinal) >= 0
						|| message.IndexOf("重启", StringComparison.Ordinal) >= 0)
					{
						cached = Restart;
						return true;
					}
					break;
				}
			}
		}
		catch
		{
			// 读不到系统日志时按冷启动处理，避免把正常关机误续接。
		}
		return false;
	}
}
