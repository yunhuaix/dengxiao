using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;

namespace MechrevoKeyboardLighting;

/// <summary>
/// 键盘固件初始 7 色布局：按官方“自定义键盘背光”预览图逐键展开。
/// 每个键只取一个纯色，没有中间过渡色；宽键整键同色。
/// </summary>
internal static class StartupLayout
{
	public const int FrameSize = 512;

	private static readonly Color Red = Color.FromArgb(255, 0, 0);

	private static readonly Color Orange = Color.FromArgb(255, 165, 0);

	private static readonly Color Yellow = Color.FromArgb(255, 255, 0);

	private static readonly Color Green = Color.FromArgb(0, 255, 0);

	private static readonly Color Cyan = Color.FromArgb(0, 255, 255);

	private static readonly Color Blue = Color.FromArgb(0, 0, 255);

	private static readonly Color Purple = Color.FromArgb(136, 0, 255);

	private static readonly Dictionary<string, Color> Colors = CreateColors();

	/// <summary>可选的逐键覆盖文件；不存在时完全使用内置布局。</summary>
	public static string DefaultOverridePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MechrevoKeyboardLighting", "startuplayout.ini");

	public static int ColorCount => Colors.Count;

	public static bool TryGetColor(string keyName, out Color color)
	{
		if (keyName != null && Colors.TryGetValue(keyName, out color))
		{
			return true;
		}
		color = Color.Black;
		return false;
	}

	/// <summary>
	/// 读取可选的 startuplayout.ini。格式为“键名=RRGGBB”，每行一个键；
	/// 未知键名和非法行会被忽略，不阻断内置布局。
	/// </summary>
	public static Dictionary<string, Color> LoadOverrides(out string report)
	{
		Dictionary<string, Color> dictionary = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
		report = string.Empty;
		string path = DefaultOverridePath;
		try
		{
			FileInfo fileInfo = new FileInfo(path);
			if (!fileInfo.Exists)
			{
				return dictionary;
			}
			// 防止误读超大文件；正常文件只有几 KB。
			if (fileInfo.Length > 65536)
			{
				report = "startuplayout.ini 超过 64 KB，已忽略";
				return dictionary;
			}
			string[] array = File.ReadAllLines(path, Encoding.UTF8);
			int num = 0;
			int num2 = 0;
			int num3 = 0;
			for (int i = 0; i < array.Length; i++)
			{
				string text = array[i].Trim();
				if (text.Length == 0 || text[0] == '#' || text[0] == ';')
				{
					continue;
				}
				int num4 = text.IndexOf('=');
				if (num4 <= 0)
				{
					num3++;
					continue;
				}
				string text2 = text.Substring(0, num4).Trim();
				string text3 = text.Substring(num4 + 1).Trim();
				if (text3.StartsWith("#", StringComparison.Ordinal))
				{
					text3 = text3.Substring(1);
				}
				if (text3.Length != 6)
				{
					num3++;
					continue;
				}
				int result;
				if (!int.TryParse(text3, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result))
				{
					num3++;
					continue;
				}
				Color color;
				if (!TryGetColor(text2, out color))
				{
					num2++;
					continue;
				}
				dictionary[text2] = Color.FromArgb((result >> 16) & 0xFF, (result >> 8) & 0xFF, result & 0xFF);
				num++;
			}
			if (num > 0 || num2 > 0 || num3 > 0)
			{
				StringBuilder stringBuilder = new StringBuilder();
				stringBuilder.Append("启动初始色覆盖：已应用 ");
				stringBuilder.Append(num);
				stringBuilder.Append(" 个键");
				if (num2 > 0)
				{
					stringBuilder.Append("；忽略未知键名 ");
					stringBuilder.Append(num2);
					stringBuilder.Append(" 行");
				}
				if (num3 > 0)
				{
					stringBuilder.Append("；忽略非法行 ");
					stringBuilder.Append(num3);
					stringBuilder.Append(" 行");
				}
				report = stringBuilder.ToString();
			}
		}
		catch (Exception ex)
		{
			report = "读取 startuplayout.ini 失败：" + ex.Message;
		}
		return dictionary;
	}

	private static Dictionary<string, Color> CreateColors()
	{
		Dictionary<string, Color> dictionary = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
		Add(dictionary, Red, "Esc", "F1", "Grave", "1", "Tab", "CapsLock", "ShiftL", "CtrlL");
		Add(dictionary, Orange, "F2", "F3", "F4", "2", "3", "4", "Q", "W", "E", "A", "S", "D", "ISO_Backslash", "Z", "X", "Fn", "Windows", "AltL");
		Add(dictionary, Yellow, "F5", "F6", "F7", "5", "6", "7", "R", "T", "Y", "F", "G", "H", "C", "V", "B", "Space");
		Add(dictionary, Green, "F8", "F9", "F10", "8", "9", "0", "U", "I", "O", "J", "K", "L", "N", "M", "Comma", "AltGr");
		Add(dictionary, Cyan, "F11", "F12", "FnLockCam", "Minus", "Equals", "P", "BracketL", "BracketR", "Semicolon", "Quote", "Period", "Slash", "CopilotKey", "ArrowLeft");
		Add(dictionary, Blue, "PrtSc", "Del", "Backspace", "NumLock", "Backslash", "Numpad7", "Enter", "Numpad4", "ShiftR", "Numpad1", "ArrowUp", "ArrowDown", "ArrowRight");
		Add(dictionary, Purple, "Home", "PgUp", "PgDn", "End", "NumpadDiv", "NumpadMul", "NumpadMinus", "Numpad8", "Numpad9", "NumpadPlus", "Numpad5", "Numpad6", "Numpad2", "Numpad3", "NumpadEnter", "Numpad0", "NumpadDecimal");
		return dictionary;
	}

	private static void Add(Dictionary<string, Color> map, Color color, params string[] names)
	{
		foreach (string text in names)
		{
			map[text] = color;
		}
	}
}
