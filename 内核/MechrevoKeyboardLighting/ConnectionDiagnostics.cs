using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace MechrevoKeyboardLighting;

internal sealed class ConnectionDiagnostics
{
	private readonly object sync = new object();

	private readonly StringBuilder text = new StringBuilder();

	public string FilePath { get; private set; } = string.Empty;


	public void Begin()
	{
		lock (sync)
		{
			text.Clear();
			FilePath = string.Empty;
			AppendLineLocked("键盘灯效接管诊断");
			AppendLineLocked("时间=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
			AppendLineLocked("程序版本=" + Assembly.GetExecutingAssembly().GetName().Version);
			AppendLineLocked("系统=" + Environment.OSVersion);
			AppendLineLocked("64位系统=" + Environment.Is64BitOperatingSystem + "，64位进程=" + Environment.Is64BitProcess);
			AppendLineLocked("管理员=" + IsAdministrator());
			AppendLineLocked("控制中心版本=" + GetControlCenterVersion());
			AppendLineLocked("相关进程=" + ProcessSummary());
			AppendLineLocked(string.Empty);
		}
	}

	public void Add(string message)
	{
		lock (sync)
		{
			AppendLineLocked("[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + message);
		}
	}

	public string GetText()
	{
		lock (sync)
		{
			return text.ToString();
		}
	}

	public void Save()
	{
		lock (sync)
		{
			try
			{
				string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MechrevoKeyboardLighting", "Diagnostics");
				Directory.CreateDirectory(text);
				FilePath = Path.Combine(text, "键盘接管诊断-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
				File.WriteAllText(FilePath, this.text.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
			}
			catch
			{
				FilePath = string.Empty;
			}
		}
	}

	private void AppendLineLocked(string value)
	{
		text.AppendLine(value ?? string.Empty);
	}

	private static bool IsAdministrator()
	{
		try
		{
			using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
			return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
		}
		catch
		{
			return false;
		}
	}

	private static string GetControlCenterVersion()
	{
		string[] array = new string[2] { "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall" };
		foreach (string name in array)
		{
			try
			{
				using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey(name);
				if (registryKey == null)
				{
					continue;
				}
				string[] subKeyNames = registryKey.GetSubKeyNames();
				foreach (string name2 in subKeyNames)
				{
					using RegistryKey registryKey2 = registryKey.OpenSubKey(name2);
					string text = Convert.ToString(registryKey2?.GetValue("DisplayName")) ?? string.Empty;
					if (text.IndexOf("键盘灯效控制中心", StringComparison.OrdinalIgnoreCase) >= 0)
					{
						return text + " " + (Convert.ToString(registryKey2.GetValue("DisplayVersion")) ?? "未知版本");
					}
				}
			}
			catch
			{
			}
		}
		return "未读取到";
	}

	private static string ProcessSummary()
	{
		string[] obj = new string[6] { "GCUBridge", "GCUService", "ControlCenterU", "GamingCenterU", "LightingService", "logi_lamparray_service" };
		StringBuilder stringBuilder = new StringBuilder();
		string[] array = obj;
		foreach (string text in array)
		{
			try
			{
				Process[] processesByName = Process.GetProcessesByName(text);
				if (processesByName.Length != 0)
				{
					if (stringBuilder.Length > 0)
					{
						stringBuilder.Append("；");
					}
					stringBuilder.Append(text).Append(" x").Append(processesByName.Length);
				}
				Process[] array2 = processesByName;
				for (int j = 0; j < array2.Length; j++)
				{
					array2[j].Dispose();
				}
			}
			catch
			{
			}
		}
		if (stringBuilder.Length != 0)
		{
			return stringBuilder.ToString();
		}
		return "未发现已知组件";
	}
}
