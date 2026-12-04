using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace MechrevoKeyboardLighting;

internal static class Program
{
	[STAThread]
	private static void Main(string[] args)
	{
		string text = args.FirstOrDefault((string arg) => arg.StartsWith("--configure-autostart=", StringComparison.OrdinalIgnoreCase));
		int num;
		if (text != null)
		{
			bool flag = text.EndsWith("=enable", StringComparison.OrdinalIgnoreCase);
			bool flag2 = text.EndsWith("=disable", StringComparison.OrdinalIgnoreCase);
			int delaySeconds = 30;
			string text2 = args.FirstOrDefault((string arg) => arg.StartsWith("--autostart-delay=", StringComparison.OrdinalIgnoreCase));
			if (text2 != null && int.TryParse(text2.Substring("--autostart-delay=".Length), out var result))
			{
				delaySeconds = AutoStartManager.NormalizeDelaySeconds(result);
			}
			string error = string.Empty;
			if (flag || flag2)
			{
				num = (AutoStartManager.ConfigureElevated(flag, delaySeconds, out error) ? 1 : 0);
				if (num != 0)
				{
					goto IL_00dc;
				}
			}
			else
			{
				num = 0;
			}
			if (!string.IsNullOrEmpty(error))
			{
				Application.EnableVisualStyles();
				MessageBox.Show("更新管理员开机启动失败：" + error, "键盘灯效", (MessageBoxButtons)0, (MessageBoxIcon)48);
			}
			goto IL_00dc;
		}
		AutoStartManager.RefreshEnabledRegistration();
		bool createdNew;
		using (new Mutex(initiallyOwned: true, "MechrevoKeyboardLighting.ITE8291", out createdNew))
		{
			if (!createdNew)
			{
				MessageBox.Show("键盘灯效工具已经在运行。", "键盘灯效", (MessageBoxButtons)0, (MessageBoxIcon)64);
				return;
			}
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(false);
			bool startHidden = args.Any((string arg) => string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase));
			using (new TimerResolutionScope(1u))
			{
				Application.Run((Form)(object)new MainForm(startHidden));
				return;
			}
		}
		IL_00dc:
		Environment.ExitCode = ((num == 0) ? 1 : 0);
	}
}
