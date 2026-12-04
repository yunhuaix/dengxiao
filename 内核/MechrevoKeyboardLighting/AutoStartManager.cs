using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MechrevoKeyboardLighting;

internal static class AutoStartManager
{
	private const string TaskName = "Mechrevo Keyboard Lighting";

	private const string LegacyValueName = "MechrevoKeyboardLighting";

	private const string LegacyRunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

	private const int TaskTriggerLogon = 9;

	private const int TaskActionExecute = 0;

	private const int TaskCreateOrUpdate = 6;

	private const int TaskLogonInteractiveToken = 3;

	private const int TaskRunLevelHighest = 1;

	public const int DefaultDelaySeconds = 30;

	public const int MinimumDelaySeconds = 0;

	public const int MaximumDelaySeconds = 3600;

	public static bool IsEnabled()
	{
		return IsTaskRegistered();
	}

	public static bool NeedsLegacyMigration()
	{
		if (HasLegacyRegistration())
		{
			return !IsTaskRegistered();
		}
		return false;
	}

	public static void RefreshEnabledRegistration()
	{
		if (IsProcessElevated() && IsTaskRegistered())
		{
			ConfigureElevated(enabled: true, GetRegisteredDelaySeconds(), out var _);
		}
	}

	public static bool SetEnabled(bool enabled, int delaySeconds, out string error)
	{
		error = string.Empty;
		if (!enabled && !IsTaskRegistered())
		{
			DeleteLegacyRegistration();
			return true;
		}
		if (IsProcessElevated())
		{
			return ConfigureElevated(enabled, delaySeconds, out error);
		}
		try
		{
			using Process process = Process.Start(new ProcessStartInfo
			{
				FileName = Application.ExecutablePath,
				Arguments = (enabled ? ("--configure-autostart=enable --autostart-delay=" + NormalizeDelaySeconds(delaySeconds).ToString(CultureInfo.InvariantCulture)) : "--configure-autostart=disable"),
				UseShellExecute = true,
				Verb = "runas",
				WindowStyle = ProcessWindowStyle.Hidden
			});
			process.WaitForExit();
			if (process.ExitCode == 0)
			{
				return true;
			}
			error = "Windows 没有完成管理员开机启动配置";
			return false;
		}
		catch (Win32Exception ex)
		{
			error = ((ex.NativeErrorCode == 1223) ? "已取消管理员授权" : ex.Message);
			return false;
		}
		catch (Exception ex2)
		{
			error = ex2.Message;
			return false;
		}
	}

	public static bool ConfigureElevated(bool enabled, int delaySeconds, out string error)
	{
		error = string.Empty;
		delaySeconds = NormalizeDelaySeconds(delaySeconds);
		object obj = null;
		object obj2 = null;
		object obj3 = null;
		object obj4 = null;
		object obj5 = null;
		object value = null;
		try
		{
			Type? typeFromProgID = Type.GetTypeFromProgID("Schedule.Service");
			if (typeFromProgID == null)
			{
				throw new InvalidOperationException("当前 Windows 没有提供任务计划服务");
			}
			obj = Activator.CreateInstance(typeFromProgID);
			dynamic val = obj;
			val.Connect();
			obj2 = val.GetFolder("\\");
			dynamic val2 = obj2;
			if (!enabled)
			{
				try
				{
					val2.DeleteTask("Mechrevo Keyboard Lighting", 0);
				}
				catch (COMException ex) when (ex.ErrorCode == -2147024894)
				{
				}
				DeleteLegacyRegistration();
				return true;
			}
			obj3 = val.NewTask(0u);
			dynamic val3 = obj3;
			val3.RegistrationInfo.Description = "登录 Windows " + delaySeconds.ToString(CultureInfo.InvariantCulture) + " 秒后以最高可用权限启动键盘灯效    ";
			val3.RegistrationInfo.Author = "";
			val3.Settings.Enabled = true;
			val3.Settings.AllowDemandStart = true;
			val3.Settings.StartWhenAvailable = true;
			val3.Settings.DisallowStartIfOnBatteries = false;
			val3.Settings.StopIfGoingOnBatteries = false;
			val3.Settings.MultipleInstances = 2;
			val3.Settings.ExecutionTimeLimit = "PT0S";
			string name = WindowsIdentity.GetCurrent().Name;
			val3.Principal.UserId = name;
			val3.Principal.LogonType = 3;
			val3.Principal.RunLevel = 1;
			obj4 = val3.Triggers.Create(9);
			dynamic val4 = obj4;
			val4.UserId = name;
			val4.Enabled = true;
			val4.Delay = "PT" + delaySeconds.ToString(CultureInfo.InvariantCulture) + "S";
			obj5 = val3.Actions.Create(0);
			dynamic val5 = obj5;
			val5.Path = Application.ExecutablePath;
			val5.Arguments = "--minimized";
			val5.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);
			value = val2.RegisterTaskDefinition("Mechrevo Keyboard Lighting", val3, 6, name, null, 3, null);
			DeleteLegacyRegistration();
			return true;
		}
		catch (Exception ex2)
		{
			error = ex2.Message;
			return false;
		}
		finally
		{
			ReleaseComObject(value);
			ReleaseComObject(obj5);
			ReleaseComObject(obj4);
			ReleaseComObject(obj3);
			ReleaseComObject(obj2);
			ReleaseComObject(obj);
		}
	}

	public static int GetRegisteredDelaySeconds()
	{
		object obj = null;
		object obj2 = null;
		object obj3 = null;
		object obj4 = null;
		object obj5 = null;
		object obj6 = null;
		try
		{
			Type typeFromProgID = Type.GetTypeFromProgID("Schedule.Service");
			if (typeFromProgID == null)
			{
				return 30;
			}
			obj = Activator.CreateInstance(typeFromProgID);
			dynamic val = obj;
			val.Connect();
			obj2 = val.GetFolder("\\");
			dynamic val2 = obj2;
			obj3 = val2.GetTask("Mechrevo Keyboard Lighting");
			dynamic val3 = obj3;
			obj4 = val3.Definition;
			dynamic val4 = obj4;
			obj5 = val4.Triggers;
			dynamic val5 = obj5;
			if (val5.Count < 1)
			{
				return 30;
			}
			obj6 = val5.Item(1);
			dynamic val6 = obj6;
			return ParseTaskDelay(val6.Delay as string);
		}
		catch
		{
			return 30;
		}
		finally
		{
			ReleaseComObject(obj6);
			ReleaseComObject(obj5);
			ReleaseComObject(obj4);
			ReleaseComObject(obj3);
			ReleaseComObject(obj2);
			ReleaseComObject(obj);
		}
	}

	public static int NormalizeDelaySeconds(int delaySeconds)
	{
		return Math.Max(0, Math.Min(3600, delaySeconds));
	}

	private static int ParseTaskDelay(string value)
	{
		if (!string.IsNullOrEmpty(value) && value.StartsWith("PT", StringComparison.OrdinalIgnoreCase) && value.EndsWith("S", StringComparison.OrdinalIgnoreCase) && double.TryParse(value.Substring(2, value.Length - 3), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
		{
			return NormalizeDelaySeconds((int)Math.Round(result));
		}
		return 30;
	}

	private static bool IsTaskRegistered()
	{
		object obj = null;
		object obj2 = null;
		object obj3 = null;
		try
		{
			Type typeFromProgID = Type.GetTypeFromProgID("Schedule.Service");
			if (typeFromProgID == null)
			{
				return false;
			}
			obj = Activator.CreateInstance(typeFromProgID);
			dynamic val = obj;
			val.Connect();
			obj2 = val.GetFolder("\\");
			dynamic val2 = obj2;
			obj3 = val2.GetTask("Mechrevo Keyboard Lighting");
			dynamic val3 = obj3;
			return val3 != null && val3.Enabled;
		}
		catch
		{
			return false;
		}
		finally
		{
			ReleaseComObject(obj3);
			ReleaseComObject(obj2);
			ReleaseComObject(obj);
		}
	}

	private static bool IsProcessElevated()
	{
		using WindowsIdentity ntIdentity = WindowsIdentity.GetCurrent();
		return new WindowsPrincipal(ntIdentity).IsInRole(WindowsBuiltInRole.Administrator);
	}

	private static bool HasLegacyRegistration()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: false);
			return registryKey != null && registryKey.GetValue("MechrevoKeyboardLighting") != null;
		}
		catch
		{
			return false;
		}
	}

	private static void DeleteLegacyRegistration()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true);
			registryKey?.DeleteValue("MechrevoKeyboardLighting", throwOnMissingValue: false);
		}
		catch
		{
		}
	}

	private static void ReleaseComObject(object value)
	{
		if (value != null && Marshal.IsComObject(value))
		{
			Marshal.FinalReleaseComObject(value);
		}
	}
}
