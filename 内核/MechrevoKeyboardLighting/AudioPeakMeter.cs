using System;
using System.Runtime.InteropServices;

namespace MechrevoKeyboardLighting;

internal sealed class AudioPeakMeter : IDisposable
{
	[ComImport]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	[Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
	public interface IMMDeviceEnumerator
	{
		[PreserveSig]
		int EnumAudioEndpoints(int dataFlow, uint stateMask, out object devices);

		[PreserveSig]
		int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);

		[PreserveSig]
		int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice endpoint);

		[PreserveSig]
		int RegisterEndpointNotificationCallback(IntPtr client);

		[PreserveSig]
		int UnregisterEndpointNotificationCallback(IntPtr client);
	}

	[ComImport]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	[Guid("D666063F-1587-4E43-81F1-B948E807363F")]
	public interface IMMDevice
	{
		[PreserveSig]
		int Activate(ref Guid interfaceId, uint classContext, IntPtr activationParameters, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);

		[PreserveSig]
		int OpenPropertyStore(uint access, out IntPtr properties);

		[PreserveSig]
		int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);

		[PreserveSig]
		int GetState(out uint state);
	}

	[ComImport]
	[Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
	[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
	public interface IAudioMeterInformation
	{
		[PreserveSig]
		int GetPeakValue(out float peak);

		[PreserveSig]
		int GetMeteringChannelCount(out int channelCount);

		[PreserveSig]
		int GetChannelsPeakValues(int channelCount, [Out][MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 0)] float[] peakValues);

		[PreserveSig]
		int QueryHardwareSupport(out int hardwareSupportMask);
	}

	private IMMDeviceEnumerator enumerator;

	private IMMDevice device;

	private IAudioMeterInformation meter;

	public AudioPeakMeter()
	{
		Open();
	}

	public float ReadPeak()
	{
		try
		{
			return ReadPeakCore();
		}
		catch
		{
			Close();
			Open();
			return ReadPeakCore();
		}
	}

	private float ReadPeakCore()
	{
		float peak;
		int peakValue = meter.GetPeakValue(out peak);
		if (peakValue < 0)
		{
			Marshal.ThrowExceptionForHR(peakValue);
		}
		return Math.Max(0f, Math.Min(1f, peak));
	}

	private void Open()
	{
		try
		{
			Type typeFromCLSID = Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"), throwOnError: true);
			enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(typeFromCLSID);
			int defaultAudioEndpoint = enumerator.GetDefaultAudioEndpoint(0, 1, out device);
			if (defaultAudioEndpoint < 0)
			{
				throw new COMException("GetDefaultAudioEndpoint 返回 0x" + defaultAudioEndpoint.ToString("X8"), defaultAudioEndpoint);
			}
			Guid interfaceId = typeof(IAudioMeterInformation).GUID;
			defaultAudioEndpoint = device.Activate(ref interfaceId, 23u, IntPtr.Zero, out var activatedInterface);
			if (defaultAudioEndpoint < 0)
			{
				throw new COMException("IAudioMeterInformation 激活返回 0x" + defaultAudioEndpoint.ToString("X8"), defaultAudioEndpoint);
			}
			meter = (IAudioMeterInformation)activatedInterface;
		}
		catch (Exception ex)
		{
			Close();
			throw new InvalidOperationException("无法读取 Windows 当前播放音频，请确认存在可用的默认输出设备：" + ex.Message, ex);
		}
	}

	private void Close()
	{
		Release(meter);
		Release(device);
		Release(enumerator);
		meter = null;
		device = null;
		enumerator = null;
	}

	private static void Release(object value)
	{
		if (value != null && Marshal.IsComObject(value))
		{
			try
			{
				Marshal.ReleaseComObject(value);
			}
			catch
			{
			}
		}
	}

	public void Dispose()
	{
		Close();
	}
}
