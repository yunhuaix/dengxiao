using System;
using System.ComponentModel;
using System.ServiceProcess;

namespace MechrevoKeyboardLighting;

internal sealed class TemporaryServicePause : IDisposable
{
	private readonly ServiceController service;

	private readonly ConnectionDiagnostics diagnostics;

	private bool restartRequired;

	private TemporaryServicePause(ServiceController service, ConnectionDiagnostics diagnostics)
	{
		this.service = service;
		this.diagnostics = diagnostics;
	}

	public static TemporaryServicePause StopIfRunning(string serviceName, ConnectionDiagnostics diagnostics)
	{
		ServiceController val = null;
		TemporaryServicePause temporaryServicePause = null;
		try
		{
			val = new ServiceController(serviceName);
			val.Refresh();
			temporaryServicePause = new TemporaryServicePause(val, diagnostics);
			ServiceControllerStatus status = val.Status;
			diagnostics.Add("冲突服务 " + serviceName + " 当前状态=" + status.ToString());
			if ((int)val.Status != 4)
			{
				return temporaryServicePause;
			}
			if (!val.CanStop)
			{
				diagnostics.Add("冲突服务 " + serviceName + " 不允许停止，跳过临时暂停");
				return temporaryServicePause;
			}
			val.Stop();
			temporaryServicePause.restartRequired = true;
			val.WaitForStatus((ServiceControllerStatus)1, TimeSpan.FromSeconds(10.0));
			val.Refresh();
			diagnostics.Add("冲突服务 " + serviceName + " 已临时停止；接管结束后会自动恢复");
			return temporaryServicePause;
		}
		catch (InvalidOperationException ex)
		{
			diagnostics.Add("未能查询或停止冲突服务 " + serviceName + "：" + ex.Message);
			if (temporaryServicePause != null)
			{
				return temporaryServicePause;
			}
			((Component)(object)val)?.Dispose();
			return new TemporaryServicePause(null, diagnostics);
		}
		catch (Win32Exception ex2)
		{
			diagnostics.Add("停止冲突服务 " + serviceName + " 失败：Win32Error=" + ex2.NativeErrorCode + " (" + ex2.Message + ")");
			if (temporaryServicePause != null)
			{
				return temporaryServicePause;
			}
			((Component)(object)val)?.Dispose();
			return new TemporaryServicePause(null, diagnostics);
		}
		catch (System.TimeoutException)
		{
			diagnostics.Add("停止冲突服务 " + serviceName + " 超时");
			if (temporaryServicePause != null)
			{
				return temporaryServicePause;
			}
			return new TemporaryServicePause(val, diagnostics);
		}
	}

	public void Dispose()
	{
		if (service == null)
		{
			return;
		}
		try
		{
			service.Refresh();
			if (restartRequired && (int)service.Status != 4 && (int)service.Status != 2)
			{
				service.Start();
			}
			if (restartRequired)
			{
				service.WaitForStatus((ServiceControllerStatus)4, TimeSpan.FromSeconds(15.0));
				service.Refresh();
				ConnectionDiagnostics connectionDiagnostics = diagnostics;
				string serviceName = service.ServiceName;
				ServiceControllerStatus status = service.Status;
				connectionDiagnostics.Add("冲突服务 " + serviceName + " 已恢复，状态=" + status.ToString());
			}
		}
		catch (Exception ex)
		{
			diagnostics.Add("恢复冲突服务失败：" + ex.Message);
		}
		finally
		{
			((Component)(object)service).Dispose();
		}
	}
}
