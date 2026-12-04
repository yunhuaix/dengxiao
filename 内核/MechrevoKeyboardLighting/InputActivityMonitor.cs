using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MechrevoKeyboardLighting;

internal static class InputActivityMonitor
{
	private struct LastInputInfo
	{
		public uint Size;

		public uint Tick;
	}

	private struct RawInputDevice
	{
		public ushort UsagePage;

		public ushort Usage;

		public uint Flags;

		public IntPtr Target;
	}

	private struct RawInputHeader
	{
		public uint Type;

		public uint Size;

		public IntPtr Device;

		public IntPtr WParam;
	}

	private struct RawInputDeviceListItem
	{
		public IntPtr Device;

		public uint Type;
	}

	private struct RawKeyboard
	{
		public ushort MakeCode;

		public ushort Flags;

		public ushort Reserved;

		public ushort VirtualKey;

		public uint Message;

		public uint ExtraInformation;
	}

	public const int RawInputMessage = 255;

	public const int NumpadEnterVirtualKey = 232;

	public const int CopilotVirtualKey = 233;

	private const uint InputSink = 256u;

	private const uint InputDataCommand = 268435459u;

	private const uint KeyboardInputType = 1u;

	private const uint DeviceNameCommand = 536870919u;

	private const ushort KeyBreak = 1;

	private const ushort KeyE0 = 2;

	private const uint MapVirtualKeyScanCodeToVirtualKeyEx = 3u;

	private static readonly object keyStateLock = new object();

	private static readonly object deviceFilterLock = new object();

	private static readonly bool[] keysDown = new bool[256];

	private static readonly long[] pressSequences = new long[256];

	private static readonly long[] suppressedPressSequences = new long[256];

	private static readonly Dictionary<IntPtr, bool> acceptedKeyboardDevices = new Dictionary<IntPtr, bool>();

	private static long nextPressSequence;

	private static int lastRawInputTick;

	private static bool deviceFilterInitialized;

	public static bool Register(IntPtr targetWindow)
	{
		RefreshKeyboardDeviceFilter();
		RawInputDevice[] obj = new RawInputDevice[2]
		{
			new RawInputDevice
			{
				UsagePage = 1,
				Usage = 2,
				Flags = 256u,
				Target = targetWindow
			},
			new RawInputDevice
			{
				UsagePage = 1,
				Usage = 6,
				Flags = 256u,
				Target = targetWindow
			}
		};
		return RegisterRawInputDevices(obj, (uint)obj.Length, (uint)Marshal.SizeOf(typeof(RawInputDevice)));
	}

	public static void ProcessRawInput(IntPtr rawInputHandle)
	{
		Interlocked.Exchange(ref lastRawInputTick, Environment.TickCount);
		if (rawInputHandle == IntPtr.Zero)
		{
			return;
		}
		uint size = 0u;
		uint num = (uint)Marshal.SizeOf(typeof(RawInputHeader));
		GetRawInputData(rawInputHandle, 268435459u, IntPtr.Zero, ref size, num);
		if (size < num)
		{
			return;
		}
		IntPtr intPtr = Marshal.AllocHGlobal((int)size);
		try
		{
			uint rawInputData = GetRawInputData(rawInputHandle, 268435459u, intPtr, ref size, num);
			if (rawInputData == uint.MaxValue || rawInputData < num)
			{
				return;
			}
			RawInputHeader rawInputHeader = (RawInputHeader)Marshal.PtrToStructure(intPtr, typeof(RawInputHeader));
			if (rawInputHeader.Type != 1 || rawInputData < (uint)((int)num + Marshal.SizeOf(typeof(RawKeyboard))) || !IsBuiltInKeyboardDevice(rawInputHeader.Device))
			{
				return;
			}
			RawKeyboard rawKeyboard = (RawKeyboard)Marshal.PtrToStructure(IntPtr.Add(intPtr, (int)num), typeof(RawKeyboard));
			int num2 = NormalizeVirtualKey(rawKeyboard.VirtualKey, rawKeyboard.MakeCode, rawKeyboard.Flags);
			if (num2 <= 0 || num2 >= keysDown.Length)
			{
				return;
			}
			bool flag = (rawKeyboard.Flags & 1) != 0;
			lock (keyStateLock)
			{
				if (!flag && num2 == 233)
				{
					SuppressCopilotCompanionKey(160);
					SuppressCopilotCompanionKey(91);
				}
				if (flag)
				{
					keysDown[num2] = false;
				}
				else if (!keysDown[num2])
				{
					keysDown[num2] = true;
					pressSequences[num2] = ++nextPressSequence;
				}
			}
		}
		finally
		{
			Marshal.FreeHGlobal(intPtr);
		}
	}

	public static bool IsKeyDown(int virtualKey)
	{
		if (virtualKey <= 0 || virtualKey >= keysDown.Length)
		{
			return false;
		}
		lock (keyStateLock)
		{
			return keysDown[virtualKey];
		}
	}

	public static long GetPressSequence(int virtualKey)
	{
		if (virtualKey <= 0 || virtualKey >= pressSequences.Length)
		{
			return 0L;
		}
		lock (keyStateLock)
		{
			return pressSequences[virtualKey];
		}
	}

	public static bool IsSuppressedPressSequence(int virtualKey, long pressSequence)
	{
		if (virtualKey <= 0 || virtualKey >= suppressedPressSequences.Length || pressSequence == 0L)
		{
			return false;
		}
		lock (keyStateLock)
		{
			return suppressedPressSequences[virtualKey] == pressSequence;
		}
	}

	public static uint GetLastRawInputTick()
	{
		return (uint)Interlocked.CompareExchange(ref lastRawInputTick, 0, 0);
	}

	public static bool TryGetLastInputTick(out uint tick)
	{
		LastInputInfo lastInputInfo = default(LastInputInfo);
		lastInputInfo.Size = (uint)Marshal.SizeOf(typeof(LastInputInfo));
		LastInputInfo info = lastInputInfo;
		bool lastInputInfo2 = GetLastInputInfo(ref info);
		uint num = GetLastRawInputTick();
		if (!lastInputInfo2 && num == 0)
		{
			tick = 0u;
			return false;
		}
		if (!lastInputInfo2)
		{
			tick = num;
			return true;
		}
		tick = info.Tick;
		if (num != 0 && (int)(num - tick) > 0)
		{
			tick = num;
		}
		return true;
	}

	private static int NormalizeVirtualKey(ushort virtualKey, ushort makeCode, ushort flags)
	{
		switch (virtualKey)
		{
		case 134:
			return 233;
		case 13:
			if ((flags & 2u) != 0)
			{
				return 232;
			}
			break;
		}
		switch (virtualKey)
		{
		case 16:
		{
			uint num = MapVirtualKey(makeCode, 3u);
			if (num != 160 && num != 161)
			{
				return 160;
			}
			return (int)num;
		}
		case 17:
			if ((flags & 2) == 0)
			{
				return 162;
			}
			return 163;
		case 18:
			if ((flags & 2) == 0)
			{
				return 164;
			}
			return 165;
		default:
			return virtualKey;
		case 255:
			return 0;
		}
	}

	private static void SuppressCopilotCompanionKey(int virtualKey)
	{
		if (keysDown[virtualKey])
		{
			suppressedPressSequences[virtualKey] = pressSequences[virtualKey];
			keysDown[virtualKey] = false;
		}
	}

	private static bool IsBuiltInKeyboardDevice(IntPtr device)
	{
		if (device == IntPtr.Zero)
		{
			return false;
		}
		lock (deviceFilterLock)
		{
			if (acceptedKeyboardDevices.TryGetValue(device, out var value))
			{
				return value;
			}
		}
		RefreshKeyboardDeviceFilter();
		lock (deviceFilterLock)
		{
			if (acceptedKeyboardDevices.TryGetValue(device, out var value2))
			{
				return value2;
			}
			return !deviceFilterInitialized;
		}
	}

	private static void RefreshKeyboardDeviceFilter()
	{
		Dictionary<IntPtr, string> dictionary = new Dictionary<IntPtr, string>();
		bool flag = false;
		uint deviceCount = 0u;
		uint structureSize = (uint)Marshal.SizeOf(typeof(RawInputDeviceListItem));
		if (GetRawInputDeviceList(null, ref deviceCount, structureSize) != uint.MaxValue)
		{
			flag = true;
			if (deviceCount != 0)
			{
				RawInputDeviceListItem[] array = new RawInputDeviceListItem[deviceCount];
				if (GetRawInputDeviceList(array, ref deviceCount, structureSize) == uint.MaxValue)
				{
					flag = false;
				}
				else
				{
					for (int i = 0; i < deviceCount; i++)
					{
						if (array[i].Type == 1)
						{
							dictionary[array[i].Device] = ReadRawInputDeviceName(array[i].Device);
						}
					}
				}
			}
		}
		bool flag2 = false;
		foreach (string value in dictionary.Values)
		{
			if (IsAcpiKeyboardName(value))
			{
				flag2 = true;
				break;
			}
		}
		lock (deviceFilterLock)
		{
			acceptedKeyboardDevices.Clear();
			foreach (KeyValuePair<IntPtr, string> item in dictionary)
			{
				acceptedKeyboardDevices[item.Key] = !flag2 || IsAcpiKeyboardName(item.Value);
			}
			deviceFilterInitialized = flag;
		}
	}

	private static string ReadRawInputDeviceName(IntPtr device)
	{
		uint size = 1024u;
		StringBuilder stringBuilder = new StringBuilder((int)size);
		if (GetRawInputDeviceInfo(device, 536870919u, stringBuilder, ref size) != uint.MaxValue)
		{
			return stringBuilder.ToString();
		}
		return string.Empty;
	}

	private static bool IsAcpiKeyboardName(string name)
	{
		if (!string.IsNullOrEmpty(name))
		{
			return name.StartsWith("\\\\?\\ACPI#", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool RegisterRawInputDevices(RawInputDevice[] devices, uint deviceCount, uint structureSize);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint GetRawInputData(IntPtr rawInputHandle, uint command, IntPtr data, ref uint size, uint headerSize);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint GetRawInputDeviceList([Out] RawInputDeviceListItem[] devices, ref uint deviceCount, uint structureSize);

	[DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetRawInputDeviceInfo(IntPtr device, uint command, StringBuilder data, ref uint size);

	[DllImport("user32.dll")]
	private static extern uint MapVirtualKey(uint code, uint mapType);

	[DllImport("user32.dll")]
	private static extern bool GetLastInputInfo(ref LastInputInfo info);
}
