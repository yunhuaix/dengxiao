using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace MechrevoKeyboardLighting;

internal sealed class HidDevice : IDisposable
{
	private static class UnsafeHidGuid
	{
		public static Guid Value = HidGuid;
	}

	private struct SP_DEVICE_INTERFACE_DATA
	{
		public uint cbSize;

		public Guid InterfaceClassGuid;

		public uint Flags;

		public IntPtr Reserved;
	}

	private struct HIDP_CAPS
	{
		public ushort Usage;

		public ushort UsagePage;

		public ushort InputReportByteLength;

		public ushort OutputReportByteLength;

		public ushort FeatureReportByteLength;

		[MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
		public ushort[] Reserved;

		public ushort NumberLinkCollectionNodes;

		public ushort NumberInputButtonCaps;

		public ushort NumberInputValueCaps;

		public ushort NumberInputDataIndices;

		public ushort NumberOutputButtonCaps;

		public ushort NumberOutputValueCaps;

		public ushort NumberOutputDataIndices;

		public ushort NumberFeatureButtonCaps;

		public ushort NumberFeatureValueCaps;

		public ushort NumberFeatureDataIndices;
	}

	private static readonly Guid HidGuid = new Guid(1293833650u, 61807, 4559, 136, 203, 0, 17, 17, 0, 0, 48);

	private const int IoTimeoutMilliseconds = 2000;

	private const int ErrorOperationAborted = 995;

	private SafeFileHandle handle;

	private Timer ioWatchdog;

	private long ioStartedAt;

	private volatile bool ioActive;

	private int ioCancelRequested;

	private volatile bool disposed;

	public string Path { get; private set; }

	public ushort UsagePage { get; private set; }

	public ushort Usage { get; private set; }

	public ushort VendorID { get; private set; }

	public ushort ProductID { get; private set; }

	public int InterfaceNumber { get; private set; }

	public ushort OutputReportLength { get; private set; }

	public ushort FeatureReportLength { get; private set; }

	public string DeviceInfo => $"VID={VendorID:X4} PID={ProductID:X4} usage_page=0x{UsagePage:X4} usage=0x{Usage:X4} iface={InterfaceNumber} feature={FeatureReportLength} output={OutputReportLength}";

	public string DiagnosticInfo => DeviceInfo + " path=" + Path + (string.IsNullOrEmpty(InspectError) ? string.Empty : " inspect=" + InspectError);

	public static string LastEnumerationError { get; private set; }

	public string InspectError { get; private set; }

	public int LastWin32Error { get; private set; }

	private HidDevice(string path)
	{
		Path = path;
	}

	public static List<HidDevice> Enumerate(int vendorFilter, int productFilter = 0)
	{
		List<HidDevice> list = new List<HidDevice>();
		LastEnumerationError = string.Empty;
		IntPtr intPtr = SetupDiGetClassDevs(ref UnsafeHidGuid.Value, null, IntPtr.Zero, 18u);
		if (intPtr == new IntPtr(-1) || intPtr == IntPtr.Zero)
		{
			LastEnumerationError = "SetupDiGetClassDevs: " + DescribeWin32Error(Marshal.GetLastWin32Error());
			return list;
		}
		try
		{
			uint num = 0u;
			while (true)
			{
				SP_DEVICE_INTERFACE_DATA sP_DEVICE_INTERFACE_DATA = default(SP_DEVICE_INTERFACE_DATA);
				sP_DEVICE_INTERFACE_DATA.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
				SP_DEVICE_INTERFACE_DATA deviceInterfaceData = sP_DEVICE_INTERFACE_DATA;
				if (!SetupDiEnumDeviceInterfaces(intPtr, IntPtr.Zero, ref UnsafeHidGuid.Value, num, ref deviceInterfaceData))
				{
					// ERROR_NO_MORE_ITEMS(259) 是正常枚举结束；其他错误才需要暴露。
					int error = Marshal.GetLastWin32Error();
					if (error != 259 && num == 0)
					{
						LastEnumerationError = "SetupDiEnumDeviceInterfaces: " + DescribeWin32Error(error);
					}
					break;
				}
				SetupDiGetDeviceInterfaceDetail(intPtr, ref deviceInterfaceData, IntPtr.Zero, 0u, out var requiredSize, IntPtr.Zero);
				if (requiredSize != 0)
				{
					IntPtr intPtr2 = Marshal.AllocHGlobal((int)requiredSize);
					try
					{
						Marshal.WriteInt32(intPtr2, (IntPtr.Size == 8) ? 8 : 5);
						if (SetupDiGetDeviceInterfaceDetail(intPtr, ref deviceInterfaceData, intPtr2, requiredSize, out var _, IntPtr.Zero))
						{
							HidDevice hidDevice = new HidDevice(Marshal.PtrToStringUni(IntPtr.Add(intPtr2, 4)) ?? string.Empty);
							if (hidDevice.Inspect(vendorFilter, productFilter))
							{
								list.Add(hidDevice);
							}
							else
							{
								hidDevice.Dispose();
							}
						}
					}
					finally
					{
						Marshal.FreeHGlobal(intPtr2);
					}
				}
				num++;
			}
			return list;
		}
		finally
		{
			SetupDiDestroyDeviceInfoList(intPtr);
		}
	}

	private bool Inspect(int vendorFilter, int productFilter)
	{
		InspectError = string.Empty;
		string[] array = (Path.Split(new char[1] { '#' }).ElementAtOrDefault(1) ?? string.Empty).Split(new char[1] { '&' });
		foreach (string text in array)
		{
			int result2;
			if (text.StartsWith("VID_", StringComparison.OrdinalIgnoreCase) && ushort.TryParse(text.Substring(4), NumberStyles.HexNumber, null, out var result))
			{
				VendorID = result;
			}
			else if (text.StartsWith("PID_", StringComparison.OrdinalIgnoreCase) && ushort.TryParse(text.Substring(4), NumberStyles.HexNumber, null, out result))
			{
				ProductID = result;
			}
			else if (text.StartsWith("MI_", StringComparison.OrdinalIgnoreCase) && int.TryParse(text.Substring(3), out result2))
			{
				InterfaceNumber = result2;
			}
		}
		if (vendorFilter != 0 && VendorID != vendorFilter)
		{
			return false;
		}
		if (productFilter != 0 && ProductID != productFilter)
		{
			// 不打开不属于键盘的 HID 集合（尤其海岸灯带），避免一次无意义的
			// CreateFile/HidD_GetPreparsedData 让灯带复位闪一下。
			return false;
		}
		handle = CreateFile(Path, 3221225472u, 3u, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (handle == null || handle.IsInvalid)
		{
			InspectError = "CreateFile: " + DescribeWin32Error(Marshal.GetLastWin32Error());
			if (handle != null)
			{
				handle.Dispose();
			}
			handle = null;
			return false;
		}
		IntPtr preparsedData;
		bool num = HidD_GetPreparsedData(handle, out preparsedData);
		if (num)
		{
			if (!HidP_GetCaps(preparsedData, out var capabilities))
			{
				InspectError = "HidP_GetCaps: " + DescribeWin32Error(Marshal.GetLastWin32Error());
			}
			else
			{
				Usage = capabilities.Usage;
				UsagePage = capabilities.UsagePage;
				OutputReportLength = capabilities.OutputReportByteLength;
				FeatureReportLength = capabilities.FeatureReportByteLength;
			}
			HidD_FreePreparsedData(preparsedData);
		}
		else
		{
			InspectError = "HidD_GetPreparsedData: " + DescribeWin32Error(Marshal.GetLastWin32Error());
		}
		handle.Dispose();
		handle = null;
		return num;
	}

	public bool OpenExclusive()
	{
		int error;
		return OpenExclusive(out error);
	}

	public bool OpenExclusive(out int error)
	{
		return OpenHandle(0u, out error);
	}

	public bool OpenShared(out int error)
	{
		return OpenHandle(3u, out error);
	}

	private bool OpenHandle(uint shareMode, out int error)
	{
		error = 0;
		if (disposed)
		{
			error = 6;
			return false;
		}
		if (handle != null)
		{
			CancelPendingIo();
			handle.Dispose();
			handle = null;
		}
		handle = CreateFile(Path, 3221225472u, shareMode, IntPtr.Zero, 3u, 0u, IntPtr.Zero);
		if (handle != null && !handle.IsInvalid)
		{
			EnsureIoWatchdog();
			return true;
		}
		error = Marshal.GetLastWin32Error();
		return false;
	}

	public static string DescribeWin32Error(int error)
	{
		if (error == 0)
		{
			return "0";
		}
		try
		{
			return error + " (" + new Win32Exception(error).Message + ")";
		}
		catch
		{
			return error.ToString(CultureInfo.InvariantCulture);
		}
	}

	public bool SetFeature(byte[] report)
	{
		if (handle != null && !handle.IsInvalid && !disposed)
		{
			BeginIo();
			try
			{
				bool num = HidD_SetFeature(handle, report, report.Length);
				LastWin32Error = num ? 0 : GetIoError();
				return num;
			}
			finally
			{
				EndIo();
			}
		}
		LastWin32Error = 6;
		return false;
	}

	public bool GetFeature(byte[] report)
	{
		if (handle != null && !handle.IsInvalid && !disposed)
		{
			BeginIo();
			try
			{
				bool num = HidD_GetFeature(handle, report, report.Length);
				LastWin32Error = num ? 0 : GetIoError();
				return num;
			}
			finally
			{
				EndIo();
			}
		}
		LastWin32Error = 6;
		return false;
	}

	public bool Write(byte[] report)
	{
		if (handle == null || handle.IsInvalid || disposed)
		{
			LastWin32Error = 6;
			return false;
		}
		BeginIo();
		try
		{
			if (WriteFile(handle, report, (uint)report.Length, out var bytesWritten, IntPtr.Zero))
			{
				LastWin32Error = 0;
				return bytesWritten == report.Length;
			}
			LastWin32Error = GetIoError();
			return false;
		}
		finally
		{
			EndIo();
		}
	}

	private int GetIoError()
	{
		int error = Marshal.GetLastWin32Error();
		// 超时取消时驱动有时不设置 Win32 错误，统一归为 ERROR_OPERATION_ABORTED，便于诊断与不重试。
		if (error == 0 && ioCancelRequested != 0)
		{
			return ErrorOperationAborted;
		}
		return error;
	}

	/// <summary>
	/// 取消该句柄上尚未完成的 HID 读写。StopRenderer 在等待渲染线程退出前调用，
	/// 避免设备卡住时只能干等 Join 超时。CancelIoEx 不受理时静默返回，由 Join 超时兜底。
	/// </summary>
	public void CancelPendingIo()
	{
		SafeFileHandle h = handle;
		if (h == null || h.IsInvalid || disposed)
		{
			return;
		}
		try
		{
			CancelIoEx(h, IntPtr.Zero);
		}
		catch (ObjectDisposedException)
		{
		}
		catch (Exception)
		{
		}
	}

	private void EnsureIoWatchdog()
	{
		if (ioWatchdog == null && !disposed)
		{
			ioWatchdog = new Timer(CheckIoTimeout, null, 100, 100);
		}
	}

	private void BeginIo()
	{
		Interlocked.Exchange(ref ioStartedAt, Stopwatch.GetTimestamp());
		Interlocked.Exchange(ref ioCancelRequested, 0);
		ioActive = true;
	}

	private void EndIo()
	{
		ioActive = false;
	}

	private void CheckIoTimeout(object state)
	{
		if (disposed || !ioActive)
		{
			return;
		}
		long elapsedMs = (Stopwatch.GetTimestamp() - Interlocked.Read(ref ioStartedAt)) * 1000L / Stopwatch.Frequency;
		if (elapsedMs < IoTimeoutMilliseconds)
		{
			return;
		}
		if (Interlocked.Exchange(ref ioCancelRequested, 1) == 0)
		{
			CancelPendingIo();
		}
	}

	public void Dispose()
	{
		if (disposed)
		{
			return;
		}
		disposed = true;
		Timer timer = ioWatchdog;
		ioWatchdog = null;
		if (timer != null)
		{
			timer.Dispose();
		}
		if (handle != null)
		{
			handle.Dispose();
			handle = null;
		}
	}

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string enumerator, IntPtr hwndParent, uint flags);

	[DllImport("setupapi.dll", SetLastError = true)]
	private static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

	[DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

	[DllImport("setupapi.dll")]
	private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

	[DllImport("hid.dll", SetLastError = true)]
	private static extern bool HidD_GetPreparsedData(SafeFileHandle hidDeviceObject, out IntPtr preparsedData);

	[DllImport("hid.dll", SetLastError = true)]
	private static extern bool HidD_FreePreparsedData(IntPtr preparsedData);

	[DllImport("hid.dll", SetLastError = true)]
	private static extern bool HidP_GetCaps(IntPtr preparsedData, out HIDP_CAPS capabilities);

	[DllImport("hid.dll", SetLastError = true)]
	private static extern bool HidD_SetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

	[DllImport("hid.dll", SetLastError = true)]
	private static extern bool HidD_GetFeature(SafeFileHandle hidDeviceObject, byte[] reportBuffer, int reportBufferLength);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CancelIoEx(SafeFileHandle file, IntPtr overlapped);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool WriteFile(SafeFileHandle file, byte[] buffer, uint bytesToWrite, out uint bytesWritten, IntPtr overlapped);
}
