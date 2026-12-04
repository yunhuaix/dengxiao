// 说明：本文件源自对官方内核的反编译重建，不是官方原始工程文件。
// 已移除反编译工具生成的 IL_... 警告注释与一个无行为意义的 lambda 缓存类；
// 变量名和 (Control) 等强制转换仍保留反编译形态，后续可按功能逐步重构。
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;
using System.Windows.Forms.Layout;
using Microsoft.Win32;

namespace MechrevoKeyboardLighting;

internal sealed class MainForm : Form
{
	private sealed class AudioColorEditorDialog : Form
	{
		private Color[] colors;

		private readonly Button[] swatches;

		public Color[] ColumnColors => (Color[])colors.Clone();

		public AudioColorEditorDialog(Color[] currentColors)
		{
			colors = ((currentColors != null && currentColors.Length == KeyboardRgbController.AudioColumnCount) ? ((Color[])currentColors.Clone()) : KeyboardRgbController.CreateDefaultAudioColumnColors());
			swatches = (Button[])(object)new Button[colors.Length];
			((Control)this).Text = "音频律动 · " + colors.Length + "列颜色";
			((Form)this).ClientSize = new Size(1040, 205);
			((Form)this).FormBorderStyle = (FormBorderStyle)3;
			((Form)this).StartPosition = (FormStartPosition)4;
			((Form)this).MaximizeBox = false;
			((Form)this).MinimizeBox = false;
			((Form)this).ShowInTaskbar = false;
			((Control)this).BackColor = Color.FromArgb(30, 30, 30);
			((Control)this).ForeColor = Color.White;
			((Control)this).Font = new Font("Microsoft YaHei UI", 9f);
			TableLayoutPanel val = new TableLayoutPanel
			{
				Dock = (DockStyle)5,
				Padding = new Padding(16, 14, 16, 12),
				ColumnCount = 1,
				RowCount = 3
			};
			val.RowStyles.Add(new RowStyle((SizeType)0));
			val.RowStyles.Add(new RowStyle((SizeType)2, 100f));
			val.RowStyles.Add(new RowStyle((SizeType)0));
			TableLayoutPanel val2 = val;
			((Control)this).Controls.Add((Control)(object)val2);
			Label val3 = new Label
			{
				Text = "从左到右对应键盘的第 1–" + colors.Length + " 列；右侧功能区已合并，点击色块可单独选择颜色。",
				AutoSize = true,
				ForeColor = Color.FromArgb(210, 210, 210),
				Margin = new Padding(0, 0, 0, 12)
			};
			val2.Controls.Add((Control)(object)val3, 0, 0);
			TableLayoutPanel val4 = new TableLayoutPanel
			{
				Dock = (DockStyle)5,
				ColumnCount = colors.Length,
				RowCount = 1,
				Margin = Padding.Empty
			};
			val4.RowStyles.Add(new RowStyle((SizeType)2, 100f));
			TableLayoutPanel val5 = val4;
			for (int i = 0; i < colors.Length; i++)
			{
				val5.ColumnStyles.Add(new ColumnStyle((SizeType)2, 100f / (float)colors.Length));
				Button val6 = new Button();
				((Control)val6).Text = (i + 1).ToString(CultureInfo.InvariantCulture);
				((Control)val6).Dock = (DockStyle)5;
				((Control)val6).Margin = new Padding(1);
				((ButtonBase)val6).FlatStyle = (FlatStyle)0;
				((ButtonBase)val6).FlatAppearance.BorderColor = Color.FromArgb(85, 85, 85);
				((Control)val6).Cursor = Cursors.Hand;
				int column = i;
				((Control)val6).Click += delegate
				{
					ColorDialog val11 = new ColorDialog();
					try
					{
						val11.Color = colors[column];
						val11.FullOpen = true;
						if ((int)((CommonDialog)val11).ShowDialog((IWin32Window)(object)this) == 1)
						{
							ref Color reference = ref colors[column];
							reference = val11.Color;
							UpdateSwatch(column);
						}
					}
					finally
					{
						((IDisposable)val11)?.Dispose();
					}
				};
				swatches[i] = val6;
				val5.Controls.Add((Control)(object)val6, i, 0);
				UpdateSwatch(i);
			}
			val2.Controls.Add((Control)(object)val5, 0, 1);
			FlowLayoutPanel val7 = new FlowLayoutPanel
			{
				AutoSize = true,
				Dock = (DockStyle)5,
				FlowDirection = (FlowDirection)2,
				WrapContents = false,
				Margin = new Padding(0, 12, 0, 0)
			};
			Button val8 = MakeButton("确定");
			val8.DialogResult = (DialogResult)1;
			Button val9 = MakeButton("取消");
			val9.DialogResult = (DialogResult)2;
			Button val10 = MakeButton("恢复彩虹");
			((Control)val10).Click += delegate
			{
				colors = KeyboardRgbController.CreateDefaultAudioColumnColors();
				for (int j = 0; j < swatches.Length; j++)
				{
					UpdateSwatch(j);
				}
			};
			((Control)val7).Controls.Add((Control)(object)val8);
			((Control)val7).Controls.Add((Control)(object)val9);
			((Control)val7).Controls.Add((Control)(object)val10);
			val2.Controls.Add((Control)(object)val7, 0, 2);
			((Form)this).AcceptButton = (IButtonControl)(object)val8;
			((Form)this).CancelButton = (IButtonControl)(object)val9;
		}

		private void UpdateSwatch(int index)
		{
			((Control)swatches[index]).BackColor = colors[index];
			((Control)swatches[index]).ForeColor = ((colors[index].GetBrightness() > 0.55f) ? Color.Black : Color.White);
		}
	}

	private sealed class ModeItem
	{
		public readonly string Text;

		public readonly LightingMode Mode;

		public ModeItem(string text, LightingMode mode)
		{
			Text = text;
			Mode = mode;
		}

		public override string ToString()
		{
			return Text;
		}
	}

	private sealed class SleepTimeItem
	{
		public readonly string Text;

		public readonly int Seconds;

		public SleepTimeItem(string text, int seconds)
		{
			Text = text;
			Seconds = seconds;
		}

		public override string ToString()
		{
			return Text;
		}
	}

	private sealed class EffectSettings
	{
		public int BrightnessPercent = 100;

		public int FrameRate = 30;

		public int AnimationSpeed = 4;

		public int AudioStrengthPercent = 100;

		public int ColorArgb = Color.FromArgb(0, 120, 255).ToArgb();
	}

	private const int WmPowerBroadcast = 536;

	private const int PbtApmSuspend = 4;

	private const int PbtApmResumeSuspend = 7;

	private const int PbtApmResumeAutomatic = 18;

	private readonly KeyboardRgbController controller;

	private int systemShutdownFrameSaved;

	private readonly Label statusLabel;

	private readonly ComboBox modeBox;

	private readonly ComboBox directionBox;

	private readonly TrackBar brightnessBar;

	private readonly TrackBar speedBar;

	private readonly TrackBar animationSpeedBar;

	private readonly Label animationSpeedCaptionLabel;

	private readonly Label brightnessValueLabel;

	private readonly Label speedValueLabel;

	private readonly Label animationSpeedValueLabel;

	private readonly Button colorButton;

	private readonly Button startButton;

	private readonly Button stopButton;

	private readonly Button isolateButton;

	private readonly Button restoreButton;

	private readonly ComboBox sleepBox;

	private readonly ComboBox takeoverModeBox;

	private readonly CheckBox autoStartBox;

	private readonly TextBox autoStartDelayBox;

	private readonly System.Windows.Forms.Timer autoStartDelayApplyTimer;

	private readonly NotifyIcon trayIcon;

	private readonly System.Windows.Forms.Timer trayRecoveryTimer;

	private readonly int taskbarCreatedMessage;

	private readonly Icon appIcon;

	private readonly ToolStripMenuItem trayAutoStartItem;

	private ToolStripMenuItem traySmoothStartupItem;

	private bool updatingSmoothStartup;

	private ToolStripMenuItem trayLastFrameItem;

	private bool updatingLastFrameItem;

	private readonly ToolStripMenuItem trayEffectsItem;

	private readonly bool startHidden;

	private readonly string configPath;

	private readonly Dictionary<LightingMode, EffectSettings> effectSettings;

	private bool uiReady;

	private bool connecting;

	private bool pendingStart;

	private bool updatingEffectOptions;

	private bool updatingAnimationControl;

	private bool updatingAutoStart;

	private bool applyingEffectSettings;

	private bool autoStartDelayPending;

	private int animationSpeedValue = 4;

	private int audioStrengthPercent = 100;

	private LightingMode activeSettingsMode = LightingMode.SmoothRainbow;

	private bool takeoverNoticeShown;

	private bool seamlessWarningShown;

	private volatile bool allowExit;

	private bool trayTipShown;

	private int trayRecoveryPollsRemaining;

	private int trayRecoveryRefreshesRemaining;

	private bool trayIconDisposed;

	private volatile bool systemSuspended;

	private bool resumeEffectAfterSystemSleep;

	private bool resumeIsolationAfterSystemSleep;

	private int systemSuspendState;

	private static readonly ModeItem[] Modes = new ModeItem[12]
	{
		new ModeItem("流畅彩虹", LightingMode.SmoothRainbow),
		new ModeItem("静态", LightingMode.Static),
		new ModeItem("呼吸", LightingMode.Breathing),
		new ModeItem("闪烁", LightingMode.Flash),
		new ModeItem("按键反应", LightingMode.Reactive),
		new ModeItem("彩虹轮", LightingMode.RainbowWheel),
		new ModeItem("闪电", LightingMode.Lightning),
		new ModeItem("火焰", LightingMode.Fire),
		new ModeItem("雨滴", LightingMode.Raindrop),
		new ModeItem("矩阵", LightingMode.Matrix),
		new ModeItem("炫彩涟漪", LightingMode.ColorfulRipple),
		new ModeItem("音频律动", LightingMode.AudioReactive)
	};

	private static readonly SleepTimeItem[] SleepTimes = new SleepTimeItem[8]
	{
		new SleepTimeItem("永不休眠", 0),
		new SleepTimeItem("10 秒", 10),
		new SleepTimeItem("30 秒", 30),
		new SleepTimeItem("1 分钟", 60),
		new SleepTimeItem("5 分钟", 300),
		new SleepTimeItem("10 分钟", 600),
		new SleepTimeItem("30 分钟", 1800),
		new SleepTimeItem("1 小时", 3600)
	};

	public MainForm(bool startHidden)
	{
		this.startHidden = startHidden;
		effectSettings = CreateDefaultEffectSettings();
		controller = new KeyboardRgbController();
		controller.StatusChanged += OnControllerStatus;
		SystemEvents.PowerModeChanged += new PowerModeChangedEventHandler(OnPowerModeChanged);
		SystemEvents.SessionEnding += new SessionEndingEventHandler(OnSessionEnding);
		configPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MechrevoKeyboardLighting", "settings.ini");
		((Control)this).Text = "键盘灯效 1.0.2.5";
		appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		if (appIcon != null)
		{
			((Form)this).Icon = appIcon;
		}
		((Form)this).ClientSize = new Size(620, 660);
		((Control)this).MinimumSize = new Size(636, 699);
		((Form)this).StartPosition = (FormStartPosition)1;
		((Control)this).BackColor = Color.FromArgb(30, 30, 30);
		((Control)this).ForeColor = Color.White;
		((Control)this).Font = new Font("Microsoft YaHei UI", 9f);
		TableLayoutPanel val = new TableLayoutPanel
		{
			Dock = (DockStyle)5,
			Padding = new Padding(20, 16, 20, 16),
			ColumnCount = 2,
			RowCount = 12
		};
		val.ColumnStyles.Add(new ColumnStyle((SizeType)1, 92f));
		val.ColumnStyles.Add(new ColumnStyle((SizeType)2, 100f));
		TableLayoutPanel val2 = val;
		for (int i = 0; i < 12; i++)
		{
			val2.RowStyles.Add(new RowStyle((SizeType)0));
		}
		((Control)this).Controls.Add((Control)(object)val2);
		Label val3 = new Label
		{
			Text = "键盘灯效 3.0（HID 控制）",
			Font = new Font(((Control)this).Font.FontFamily, 14f, (FontStyle)1),
			ForeColor = Color.White,
			AutoSize = true,
			Margin = new Padding(0, 0, 0, 16)
		};
		val2.Controls.Add((Control)(object)val3, 0, 0);
		val2.SetColumnSpan((Control)(object)val3, 2);
		statusLabel = new Label();
		((Control)statusLabel).Text = "尚未连接";
		((Control)statusLabel).AutoSize = false;
		((Control)statusLabel).Dock = (DockStyle)5;
		((Control)statusLabel).ForeColor = Color.FromArgb(170, 170, 170);
		statusLabel.TextAlign = (ContentAlignment)16;
		AddRow(val2, 1, "设备", (Control)(object)statusLabel);
		modeBox = new ComboBox();
		modeBox.DropDownStyle = (ComboBoxStyle)2;
		((Control)modeBox).Dock = (DockStyle)5;
		ComboBox.ObjectCollection items = modeBox.Items;
		object[] modes = Modes;
		items.AddRange(modes);
		((ListControl)modeBox).SelectedIndex = 0;
		modeBox.SelectedIndexChanged += delegate
		{
			if (modeBox.SelectedItem is ModeItem modeItem2)
			{
				if (uiReady)
				{
					CaptureCurrentEffectSettings();
				}
				activeSettingsMode = modeItem2.Mode;
				ApplyEffectSettings(activeSettingsMode);
			}
			UpdateColorAvailability();
			UpdateEffectOptions();
			UpdateTrayEffectSelection();
			if (uiReady)
			{
				SaveSettings();
				StartEffect();
			}
		};
		AddRow(val2, 2, "灯效", (Control)(object)modeBox);
		FlowLayoutPanel val4 = new FlowLayoutPanel
		{
			AutoSize = true,
			Dock = (DockStyle)5,
			FlowDirection = (FlowDirection)0,
			WrapContents = true,
			Margin = Padding.Empty
		};
		directionBox = new ComboBox();
		directionBox.DropDownStyle = (ComboBoxStyle)2;
		((Control)directionBox).Width = 150;
		directionBox.SelectedIndexChanged += delegate
		{
			if (!updatingEffectOptions && ((ListControl)directionBox).SelectedIndex >= 0)
			{
				ModeItem modeItem = modeBox.SelectedItem as ModeItem;
				if (modeItem != null && modeItem.Mode == LightingMode.SmoothRainbow)
				{
					controller.SmoothRainbowDirection = ((ListControl)directionBox).SelectedIndex;
				}
				else if (modeItem != null && modeItem.Mode == LightingMode.RainbowWheel)
				{
					controller.RainbowWheelReverse = ((ListControl)directionBox).SelectedIndex == 1;
				}
				if (uiReady)
				{
					SaveSettings();
					StartEffect();
				}
			}
		};
		((Control)val4).Controls.Add((Control)(object)directionBox);
		AddRow(val2, 3, "灯效选项", (Control)(object)val4);
		brightnessBar = new TrackBar();
		brightnessBar.Minimum = 0;
		brightnessBar.Maximum = 10;
		brightnessBar.TickFrequency = 1;
		brightnessBar.SmallChange = 1;
		brightnessBar.LargeChange = 1;
		brightnessBar.Value = 10;
		((Control)brightnessBar).Dock = (DockStyle)5;
		brightnessValueLabel = MakeValueLabel("100%");
		brightnessBar.ValueChanged += delegate
		{
			controller.Brightness = brightnessBar.Value * 10;
			((Control)brightnessValueLabel).Text = brightnessBar.Value * 10 + "%";
			if (uiReady && !applyingEffectSettings)
			{
				SaveSettings();
			}
		};
		AddRow(val2, 4, "亮度", MakeSliderPanel(brightnessBar, brightnessValueLabel));
		speedBar = new TrackBar();
		speedBar.Minimum = 1;
		speedBar.Maximum = 4;
		speedBar.TickFrequency = 1;
		speedBar.SmallChange = 1;
		speedBar.LargeChange = 1;
		speedBar.Value = 2;
		((Control)speedBar).Dock = (DockStyle)5;
		speedValueLabel = MakeValueLabel("30 FPS");
		speedBar.ValueChanged += delegate
		{
			controller.Speed = speedBar.Value;
			((Control)speedValueLabel).Text = speedBar.Value * 15 + " FPS";
			if (uiReady && !applyingEffectSettings)
			{
				SaveSettings();
			}
		};
		AddRow(val2, 5, "帧率", MakeSliderPanel(speedBar, speedValueLabel));
		animationSpeedBar = new TrackBar();
		animationSpeedBar.Minimum = 1;
		animationSpeedBar.Maximum = 20;
		animationSpeedBar.TickFrequency = 1;
		animationSpeedBar.SmallChange = 1;
		animationSpeedBar.LargeChange = 2;
		animationSpeedBar.Value = 4;
		((Control)animationSpeedBar).Dock = (DockStyle)5;
		animationSpeedValueLabel = MakeValueLabel("4 / 20");
		animationSpeedBar.ValueChanged += delegate
		{
			if (!updatingAnimationControl)
			{
				if (IsAudioReactiveSelected())
				{
					audioStrengthPercent = animationSpeedBar.Value * 10;
					controller.AudioStrengthPercent = audioStrengthPercent;
				}
				else
				{
					animationSpeedValue = animationSpeedBar.Value;
					controller.AnimationSpeed = animationSpeedValue;
				}
				UpdateAnimationControl();
				if (uiReady)
				{
					SaveSettings();
				}
			}
		};
		animationSpeedCaptionLabel = AddRow(val2, 6, "速度", MakeSliderPanel(animationSpeedBar, animationSpeedValueLabel));
		colorButton = MakeButton("选择颜色");
		((Control)colorButton).BackColor = Color.FromArgb(0, 120, 255);
		((Control)colorButton).Click += ChooseColor;
		AddRow(val2, 7, "颜色", (Control)(object)colorButton);
		sleepBox = new ComboBox();
		sleepBox.DropDownStyle = (ComboBoxStyle)2;
		((Control)sleepBox).Dock = (DockStyle)5;
		ComboBox.ObjectCollection items2 = sleepBox.Items;
		modes = SleepTimes;
		items2.AddRange(modes);
		sleepBox.SelectedItem = SleepTimes[5];
		sleepBox.SelectedIndexChanged += delegate
		{
			if (sleepBox.SelectedItem is SleepTimeItem sleepTimeItem)
			{
				controller.KeyboardSleepSeconds = sleepTimeItem.Seconds;
				if (uiReady)
				{
					SaveSettings();
				}
			}
		};
		AddRow(val2, 8, "键盘休眠", (Control)(object)sleepBox);
		FlowLayoutPanel val5 = new FlowLayoutPanel
		{
			AutoSize = true,
			Dock = (DockStyle)5,
			FlowDirection = (FlowDirection)0,
			WrapContents = false,
			Margin = Padding.Empty
		};
		takeoverModeBox = new ComboBox();
		takeoverModeBox.DropDownStyle = (ComboBoxStyle)2;
		((Control)takeoverModeBox).Width = 236;
		takeoverModeBox.Items.AddRange(new object[2] { "无感模式（仅共享，极低概率短暂爆闪）", "独占模式（可能重启其他灯光）" });
		((ListControl)takeoverModeBox).SelectedIndex = 0;
		takeoverModeBox.SelectedIndexChanged += delegate
		{
			if (uiReady)
			{
				bool num = controller.IsConnected || controller.IsOfficialKeyboardIsolated || controller.RequiresOfficialRefresh;
				bool isEffectRunning = controller.IsEffectRunning;
				SaveSettings();
				ShowSeamlessModeWarning();
				if (num)
				{
					ConnectDevice(isEffectRunning);
				}
			}
		};
		isolateButton = MakeButton("接管官方键盘");
		((Control)isolateButton).Click += delegate
		{
			ConnectDevice(autoStart: true);
		};
		restoreButton = MakeButton("恢复官方键盘");
		((Control)restoreButton).Click += delegate
		{
			RestoreOfficialKeyboard();
		};
		((Control)val5).Controls.Add((Control)(object)takeoverModeBox);
		((Control)val5).Controls.Add((Control)(object)isolateButton);
		((Control)val5).Controls.Add((Control)(object)restoreButton);
		AddRow(val2, 9, "接管方式", (Control)(object)val5);
		FlowLayoutPanel val6 = new FlowLayoutPanel
		{
			AutoSize = true,
			Dock = (DockStyle)5,
			FlowDirection = (FlowDirection)0,
			WrapContents = true,
			Margin = Padding.Empty
		};
		autoStartBox = new CheckBox();
		((Control)autoStartBox).Text = "开机";
		((Control)autoStartBox).AutoSize = true;
		((Control)autoStartBox).ForeColor = Color.White;
		((Control)autoStartBox).Margin = new Padding(0, 5, 6, 0);
		autoStartDelayBox = new TextBox
		{
			Text = 30.ToString(CultureInfo.InvariantCulture),
			Width = 62,
			TextAlign = (HorizontalAlignment)2,
			Margin = new Padding(0, 2, 5, 0)
		};
		Label val7 = new Label
		{
			Text = "秒后自动启动",
			AutoSize = true,
			ForeColor = Color.White,
			Margin = new Padding(0, 6, 10, 0)
		};
		Label val8 = new Label
		{
			Text = "提示：默认 30 秒；启动过快可能导致官方控制台键盘背光页面消失",
			AutoSize = true,
			ForeColor = Color.FromArgb(135, 135, 135),
			Font = new Font(((Control)this).Font.FontFamily, 8f),
			Margin = new Padding(0, 7, 0, 0)
		};
		autoStartDelayApplyTimer = new Timer
		{
			Interval = 1000
		};
		autoStartDelayApplyTimer.Tick += delegate
		{
			ApplyPendingAutoStartDelay();
		};
		autoStartBox.Checked = IsAutoStartEnabled();
		autoStartBox.CheckedChanged += delegate
		{
			if (!updatingAutoStart)
			{
				autoStartDelayApplyTimer.Stop();
				autoStartDelayPending = false;
				bool @checked = autoStartBox.Checked;
				bool flag = SetAutoStart(@checked);
				updatingAutoStart = true;
				try
				{
					autoStartBox.Checked = (flag ? @checked : IsAutoStartEnabled());
					if (trayAutoStartItem != null)
					{
						trayAutoStartItem.Checked = autoStartBox.Checked;
					}
				}
				finally
				{
					updatingAutoStart = false;
				}
			}
		};
		((Control)autoStartDelayBox).KeyPress += delegate(object sender, KeyPressEventArgs e)
		{
			if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
			{
				e.Handled = true;
			}
		};
		((Control)autoStartDelayBox).KeyDown += (KeyEventHandler)delegate(object sender, KeyEventArgs e)
		{
			if ((int)e.KeyCode == 13)
			{
				e.Handled = true;
				e.SuppressKeyPress = true;
				CommitAutoStartDelayInput();
			}
		};
		((Control)autoStartDelayBox).TextChanged += delegate
		{
			if (uiReady && !updatingAutoStart)
			{
				autoStartDelayPending = true;
				if (int.TryParse(((Control)autoStartDelayBox).Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var _))
				{
					SaveSettings();
					if (autoStartBox.Checked)
					{
						autoStartDelayApplyTimer.Stop();
						autoStartDelayApplyTimer.Start();
					}
				}
			}
		};
		((Control)autoStartDelayBox).Validated += delegate
		{
			ApplyPendingAutoStartDelay();
		};
		((Control)val6).Controls.Add((Control)(object)autoStartBox);
		((Control)val6).Controls.Add((Control)(object)autoStartDelayBox);
		((Control)val6).Controls.Add((Control)(object)val7);
		((Control)val6).Controls.Add((Control)(object)val8);
		AddRow(val2, 10, "启动", (Control)(object)val6);
		FlowLayoutPanel val10 = new FlowLayoutPanel
		{
			AutoSize = true,
			Dock = (DockStyle)5,
			FlowDirection = (FlowDirection)0,
			WrapContents = false,
			Margin = new Padding(0, 14, 0, 10)
		};
		startButton = MakeButton("开启灯效");
		((Control)startButton).Click += delegate
		{
			StartEffect();
		};
		stopButton = MakeButton("停止灯效");
		((Control)stopButton).Click += delegate
		{
			StopEffect();
		};
		Button val11 = MakeButton("复制诊断");
		((Control)val11).Click += delegate
		{
			CopyDiagnostics();
		};
		((Control)val10).Controls.Add((Control)(object)startButton);
		((Control)val10).Controls.Add((Control)(object)stopButton);
		((Control)val10).Controls.Add((Control)(object)val11);
		val2.Controls.Add((Control)(object)val10, 0, 11);
		val2.SetColumnSpan((Control)(object)val10, 2);
		ContextMenuStrip val12 = new ContextMenuStrip();
		((ToolStrip)val12).Items.Add("显示窗口", (Image)null, (EventHandler)delegate
		{
			ShowFromTray();
		});
		((ToolStrip)val12).Items.Add("开启当前灯效", (Image)null, (EventHandler)delegate
		{
			StartEffect();
		});
		((ToolStrip)val12).Items.Add("停止并熄灭", (Image)null, (EventHandler)delegate
		{
			StopEffect();
		});
		((ToolStrip)val12).Items.Add((ToolStripItem)new ToolStripSeparator());
		ContextMenuStrip val13 = val12;
		trayEffectsItem = new ToolStripMenuItem("灯效");
		for (int j = 0; j < Modes.Length; j++)
		{
			int modeIndex = j;
			ToolStripMenuItem val14 = new ToolStripMenuItem(Modes[j].Text)
			{
				Tag = Modes[j].Mode
			};
			((ToolStripItem)val14).Click += delegate
			{
				if (((ListControl)modeBox).SelectedIndex == modeIndex)
				{
					StartEffect();
				}
				else
				{
					((ListControl)modeBox).SelectedIndex = modeIndex;
				}
				UpdateTrayEffectSelection();
			};
			((ToolStripDropDownItem)trayEffectsItem).DropDownItems.Add((ToolStripItem)(object)val14);
		}
		((ToolStripDropDownItem)trayEffectsItem).DropDownOpening += delegate
		{
			UpdateTrayEffectSelection();
		};
		((ToolStrip)val13).Items.Insert(1, (ToolStripItem)(object)trayEffectsItem);
		trayAutoStartItem = new ToolStripMenuItem("管理员权限开机启动");
		trayAutoStartItem.CheckOnClick = true;
		trayAutoStartItem.Checked = autoStartBox.Checked;
		trayAutoStartItem.CheckedChanged += delegate
		{
			if (autoStartBox.Checked != trayAutoStartItem.Checked)
			{
				autoStartBox.Checked = trayAutoStartItem.Checked;
			}
		};
		((ToolStrip)val13).Items.Add((ToolStripItem)(object)trayAutoStartItem);
		traySmoothStartupItem = new ToolStripMenuItem("柔和启动");
		traySmoothStartupItem.CheckOnClick = true;
		traySmoothStartupItem.Checked = controller.SmoothStartup;
		traySmoothStartupItem.CheckedChanged += delegate
		{
			if (!updatingSmoothStartup)
			{
				controller.SmoothStartup = traySmoothStartupItem.Checked;
				SaveSettings();
			}
		};
		((ToolStrip)val13).Items.Add((ToolStripItem)(object)traySmoothStartupItem);
		trayLastFrameItem = new ToolStripMenuItem("续接上次");
		trayLastFrameItem.CheckOnClick = true;
		trayLastFrameItem.Checked = controller.LastFramePersistence;
		trayLastFrameItem.CheckedChanged += delegate
		{
			if (updatingLastFrameItem)
			{
				return;
			}
			bool requested = trayLastFrameItem.Checked;
			if (!ConfirmLastFramePersistence(requested))
			{
				updatingLastFrameItem = true;
				try
				{
					trayLastFrameItem.Checked = !requested;
				}
				finally
				{
					updatingLastFrameItem = false;
				}
				return;
			}
			controller.SetLastFramePersistence(requested);
			SaveSettings();
		};
		((ToolStrip)val13).Items.Add((ToolStripItem)(object)trayLastFrameItem);
		((ToolStrip)val13).Items.Add((ToolStripItem)new ToolStripSeparator());
		((ToolStrip)val13).Items.Add("恢复官方键盘控制", (Image)null, (EventHandler)delegate
		{
			RestoreOfficialKeyboard();
		});
		((ToolStrip)val13).Items.Add((ToolStripItem)new ToolStripSeparator());
		((ToolStrip)val13).Items.Add("退出并恢复官方键盘", (Image)null, (EventHandler)delegate
		{
			ExitApplication();
		});
		trayIcon = new NotifyIcon();
		trayIcon.Icon = appIcon ?? SystemIcons.Application;
		trayIcon.Text = "键盘灯效 1.0.2.5";
		trayIcon.ContextMenuStrip = val13;
		trayIcon.Visible = false;
		trayIcon.DoubleClick += delegate
		{
			ShowFromTray();
		};
		taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
		trayRecoveryTimer = new Timer
		{
			Interval = 2000
		};
		trayRecoveryTimer.Tick += delegate
		{
			ContinueTrayIconRecovery();
		};
		((Control)this).MouseDown += (MouseEventHandler)delegate
		{
			CommitAutoStartDelayInput();
		};
		AttachAutoStartDelayCommitHandlers((Control)(object)this);
		LoadSettings();
		UpdateColorAvailability();
		UpdateEffectOptions();
		((Form)this).Shown += delegate
		{
			uiReady = true;
			((Control)this).BeginInvoke((Delegate)(MethodInvoker)delegate
			{
				if (this.startHidden)
				{
					((Control)this).Hide();
				}
				else
				{
					ShowFirstRunNotice();
					ShowSeamlessModeWarning();
				}
				BeginTrayIconRecovery();
				ConnectDevice(autoStart: true);
			});
		};
		((Form)this).FormClosing += new FormClosingEventHandler(OnFormClosing);
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		InputActivityMonitor.Register(((Control)this).Handle);
	}

	protected override void WndProc(ref Message message)
	{
		if (taskbarCreatedMessage != 0 && message.Msg == taskbarCreatedMessage)
		{
			BeginTrayIconRecovery();
		}
		else if (message.Msg == 255)
		{
			InputActivityMonitor.ProcessRawInput(message.LParam);
		}
		else if (message.Msg == 17)
		{
			// WM_QUERYENDSESSION：先保存关闭时配色，关机被取消也不会提前释放设备。
			SaveFrameForSystemShutdownOnce();
		}
		else if (message.Msg == 536)
		{
			switch (message.WParam.ToInt32())
			{
			case 4:
				HandleSystemSuspend();
				break;
			case 7:
			case 18:
				HandleSystemResume();
				break;
			}
		}
		base.WndProc(ref message);
	}

	private static Label AddRow(TableLayoutPanel root, int row, string caption, Control control)
	{
		Label val = new Label();
		((Control)val).Text = caption;
		((Control)val).Dock = (DockStyle)5;
		val.TextAlign = (ContentAlignment)16;
		((Control)val).ForeColor = Color.White;
		((Control)val).Margin = new Padding(0, 7, 8, 7);
		control.Margin = new Padding(0, 5, 0, 5);
		root.Controls.Add((Control)(object)val, 0, row);
		root.Controls.Add(control, 1, row);
		return val;
	}

	private static Control MakeSliderPanel(TrackBar slider, Label valueLabel)
	{
		TableLayoutPanel val = new TableLayoutPanel
		{
			Dock = (DockStyle)5,
			AutoSize = true,
			ColumnCount = 2,
			RowCount = 1,
			Margin = Padding.Empty
		};
		val.ColumnStyles.Add(new ColumnStyle((SizeType)2, 100f));
		val.ColumnStyles.Add(new ColumnStyle((SizeType)1, 68f));
		((Control)slider).Margin = Padding.Empty;
		((Control)valueLabel).Margin = Padding.Empty;
		val.Controls.Add((Control)(object)slider, 0, 0);
		val.Controls.Add((Control)(object)valueLabel, 1, 0);
		return (Control)val;
	}

	private static Label MakeValueLabel(string text)
	{
		return new Label
		{
			Text = text,
			Dock = (DockStyle)5,
			TextAlign = (ContentAlignment)64,
			ForeColor = Color.FromArgb(205, 205, 205)
		};
	}

	private static Button MakeButton(string text)
	{
		Button val = new Button
		{
			Text = text,
			AutoSize = true,
			MinimumSize = new Size(98, 34),
			FlatStyle = (FlatStyle)0
		};
		((ButtonBase)val).FlatAppearance.BorderColor = Color.FromArgb(78, 78, 78);
		((Control)val).BackColor = Color.FromArgb(45, 45, 45);
		((Control)val).ForeColor = Color.White;
		((Control)val).Cursor = Cursors.Hand;
		((Control)val).Margin = new Padding(0, 0, 8, 0);
		return val;
	}

	private void ShowFromTray()
	{
		((Control)this).Show();
		((Form)this).WindowState = (FormWindowState)0;
		((Form)this).Activate();
		((Control)this).BringToFront();
		ShowFirstRunNotice();
		ShowSeamlessModeWarning();
	}

	private void UpdateTrayEffectSelection()
	{
		if (trayEffectsItem == null)
		{
			return;
		}
		LightingMode? lightingMode = (modeBox.SelectedItem as ModeItem)?.Mode;
		foreach (ToolStripItem item in (ArrangedElementCollection)((ToolStripDropDownItem)trayEffectsItem).DropDownItems)
		{
			object obj = (object)item;
			ToolStripMenuItem val = (ToolStripMenuItem)((obj is ToolStripMenuItem) ? obj : null);
			if (val != null && ((ToolStripItem)val).Tag is LightingMode lightingMode2)
			{
				val.Checked = lightingMode.HasValue && lightingMode.Value == lightingMode2;
			}
		}
	}

	private void BeginTrayIconRecovery()
	{
		if (!trayIconDisposed && !allowExit && trayRecoveryTimer != null)
		{
			trayRecoveryPollsRemaining = 30;
			trayRecoveryRefreshesRemaining = 3;
			ContinueTrayIconRecovery();
			if (trayRecoveryRefreshesRemaining > 0 && trayRecoveryPollsRemaining > 0)
			{
				trayRecoveryTimer.Start();
			}
		}
	}

	private void ContinueTrayIconRecovery()
	{
		if (trayIconDisposed || allowExit || trayRecoveryPollsRemaining-- <= 0)
		{
			Timer obj = trayRecoveryTimer;
			if (obj != null)
			{
				obj.Stop();
			}
		}
		else if (!(FindWindow("Shell_TrayWnd", null) == IntPtr.Zero))
		{
			trayIcon.Visible = false;
			trayIcon.Visible = true;
			trayRecoveryRefreshesRemaining--;
			if (trayRecoveryRefreshesRemaining <= 0)
			{
				trayRecoveryTimer.Stop();
			}
		}
	}

	private void ExitApplication()
	{
		allowExit = true;
		SaveSettings();
		trayIcon.Visible = false;
		((Form)this).Close();
	}

	private static bool IsAutoStartEnabled()
	{
		return AutoStartManager.IsEnabled();
	}

	private bool SetAutoStart(bool enabled)
	{
		if (AutoStartManager.SetEnabled(enabled, GetAutoStartDelaySeconds(), out var error))
		{
			return true;
		}
		if (!string.IsNullOrEmpty(error))
		{
			MessageBox.Show("更新管理员开机启动失败：" + error, "键盘灯效", (MessageBoxButtons)0, (MessageBoxIcon)48);
		}
		return false;
	}

	private void ApplyPendingAutoStartDelay()
	{
		autoStartDelayApplyTimer.Stop();
		if (!autoStartDelayPending || !uiReady || updatingAutoStart)
		{
			return;
		}
		autoStartDelayPending = false;
		NormalizeAutoStartDelayText();
		if (autoStartBox.Checked && !SetAutoStart(enabled: true))
		{
			updatingAutoStart = true;
			try
			{
				((Control)autoStartDelayBox).Text = AutoStartManager.GetRegisteredDelaySeconds().ToString(CultureInfo.InvariantCulture);
			}
			finally
			{
				updatingAutoStart = false;
			}
		}
		SaveSettings();
	}

	private void CommitAutoStartDelayInput()
	{
		if (((ContainerControl)this).ActiveControl == autoStartDelayBox || ((Control)autoStartDelayBox).Focused)
		{
			((ContainerControl)this).ActiveControl = null;
			ApplyPendingAutoStartDelay();
		}
	}

	private void AttachAutoStartDelayCommitHandlers(Control root)
	{
		foreach (Control item in (ArrangedElementCollection)root.Controls)
		{
			Control val = item;
			if (val != autoStartDelayBox && (val is Label || val is Panel))
			{
				val.MouseDown += (MouseEventHandler)delegate
				{
					CommitAutoStartDelayInput();
				};
			}
			if (val.HasChildren)
			{
				AttachAutoStartDelayCommitHandlers(val);
			}
		}
	}

	private int GetAutoStartDelaySeconds()
	{
		if (int.TryParse(((Control)autoStartDelayBox).Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
		{
			return AutoStartManager.NormalizeDelaySeconds(result);
		}
		return 30;
	}

	private void NormalizeAutoStartDelayText()
	{
		string text = GetAutoStartDelaySeconds().ToString(CultureInfo.InvariantCulture);
		if (!string.Equals(((Control)autoStartDelayBox).Text, text, StringComparison.Ordinal))
		{
			updatingAutoStart = true;
			try
			{
				((Control)autoStartDelayBox).Text = text;
				((TextBoxBase)autoStartDelayBox).SelectionStart = text.Length;
			}
			finally
			{
				updatingAutoStart = false;
			}
		}
	}

	private void ChooseColor(object sender, EventArgs e)
	{
		if (modeBox.SelectedItem is ModeItem { Mode: LightingMode.Reactive })
		{
			return;
		}
		if (modeBox.SelectedItem is ModeItem { Mode: LightingMode.AudioReactive })
		{
			AudioColorEditorDialog audioColorEditorDialog = new AudioColorEditorDialog(controller.AudioColumnColors);
			try
			{
				if ((int)((Form)audioColorEditorDialog).ShowDialog((IWin32Window)(object)this) == 1)
				{
					controller.AudioColumnColors = audioColorEditorDialog.ColumnColors;
					SaveSettings();
				}
				return;
			}
			finally
			{
				((IDisposable)(object)audioColorEditorDialog)?.Dispose();
			}
		}
		ColorDialog val = new ColorDialog();
		try
		{
			val.Color = ((Control)colorButton).BackColor;
			val.FullOpen = true;
			if ((int)((CommonDialog)val).ShowDialog((IWin32Window)(object)this) == 1)
			{
				((Control)colorButton).BackColor = val.Color;
				controller.SelectedColor = val.Color;
				((Control)colorButton).ForeColor = ((val.Color.GetBrightness() > 0.55f) ? Color.Black : Color.White);
				SaveSettings();
				if (uiReady && controller.IsConnected)
				{
					StartEffect();
				}
			}
		}
		finally
		{
			((IDisposable)val)?.Dispose();
		}
	}

	private void ConnectDevice(bool autoStart)
	{
		if (systemSuspended || allowExit)
		{
			return;
		}
		pendingStart |= autoStart;
		if (connecting)
		{
			return;
		}
		connecting = true;
		SetBusy(busy: true);
		if (modeBox.SelectedItem is ModeItem startupModeItem)
		{
			controller.StartupMode = startupModeItem.Mode;
		}
		controller.StartupColor = ((Control)colorButton).BackColor;
		controller.Brightness = brightnessBar.Value * 10;
		controller.Speed = speedBar.Value;
		controller.AnimationSpeed = animationSpeedValue;
		controller.AudioStrengthPercent = audioStrengthPercent;
		controller.TakeoverMode = ((((ListControl)takeoverModeBox).SelectedIndex == 1) ? KeyboardTakeoverMode.Exclusive : KeyboardTakeoverMode.Seamless);
		bool flag = controller.TakeoverMode == KeyboardTakeoverMode.Seamless && controller.RequiresOfficialRefresh;
		((Control)statusLabel).Text = (flag ? "正在归还独占控制并让官方重新发现键盘；其他灯光可能短暂重连…" : ((controller.TakeoverMode == KeyboardTakeoverMode.Seamless) ? "正在以纯共享无感模式连接键盘 RGB…" : "正在以独占模式连接键盘 RGB；必要时会重启其他灯光组件…"));
		((Control)statusLabel).ForeColor = Color.FromArgb(220, 190, 80);
		ThreadPool.QueueUserWorkItem(delegate
		{
			bool ok = controller.Connect();
			if (allowExit)
			{
				controller.Dispose();
			}
			else
			{
				((Control)this).BeginInvoke((Delegate)(MethodInvoker)delegate
				{
					connecting = false;
					SetBusy(busy: false);
					if (ok)
					{
						((Control)statusLabel).Text = (controller.IsExclusiveControl ? "已独占键盘：" : "已无感接管（其他灯光保持运行）：") + controller.DeviceInfo;
						((Control)statusLabel).ForeColor = Color.FromArgb(80, 210, 120);
						bool num = pendingStart;
						pendingStart = false;
						if (num)
						{
							StartEffect();
						}
					}
					else
					{
						pendingStart = false;
						((Control)statusLabel).Text = controller.LastError;
						((Control)statusLabel).ForeColor = Color.FromArgb(230, 100, 100);
					}
				});
			}
		});
	}

	private void StartEffect()
	{
		if (!connecting && !systemSuspended && !allowExit && modeBox.SelectedItem is ModeItem modeItem)
		{
			controller.Brightness = brightnessBar.Value * 10;
			controller.Speed = speedBar.Value;
			controller.AnimationSpeed = animationSpeedValue;
			controller.AudioStrengthPercent = audioStrengthPercent;
			controller.SelectedColor = ((Control)colorButton).BackColor;
			SleepTimeItem sleepTimeItem = sleepBox.SelectedItem as SleepTimeItem;
			controller.KeyboardSleepSeconds = sleepTimeItem?.Seconds ?? 600;
			if (!controller.IsConnected)
			{
				ConnectDevice(autoStart: true);
				return;
			}
			if (!controller.Start(modeItem.Mode))
			{
				string error = string.IsNullOrEmpty(controller.LastError) ? "上一个渲染线程尚未退出" : controller.LastError;
				((Control)statusLabel).Text = "启动失败：" + error;
				((Control)statusLabel).ForeColor = Color.FromArgb(220, 90, 90);
				return;
			}
			((Control)statusLabel).Text = "运行中：" + modeItem.Text + (controller.IsExclusiveControl ? " · 键盘独占模式" : " · 无感共享模式") + (controller.SmoothStartup ? " · 柔和启动" : "");
			((Control)statusLabel).ForeColor = Color.FromArgb(80, 210, 120);
		}
	}

	private void StopEffect()
	{
		if (!connecting && !systemSuspended && !allowExit)
		{
			if (!controller.Stop(clear: true))
			{
				string error = string.IsNullOrEmpty(controller.LastError) ? "上一个渲染线程尚未退出" : controller.LastError;
				((Control)statusLabel).Text = "停止失败：" + error;
				((Control)statusLabel).ForeColor = Color.FromArgb(220, 90, 90);
				return;
			}
			((Control)statusLabel).Text = (controller.IsConnected ? ("灯效已停止 · " + controller.DeviceInfo) : "尚未连接");
			((Control)statusLabel).ForeColor = Color.FromArgb(170, 170, 170);
		}
	}

	private void RestoreOfficialKeyboard()
	{
		if (connecting || allowExit)
		{
			return;
		}
		bool flag = controller.RequiresOfficialRefresh;
		if (!flag)
		{
			DialogResult val = MessageBox.Show((IWin32Window)(object)this, "如果官方控制台的键盘灯光页面已经消失，请选择“是”，软件会执行一次完整重新发现；这可能让其他灯光设备短暂重新初始化。\r\n\r\n如果官方页面正常，只想停止本软件并归还共享控制，请选择“否”，其他设备不会受影响。", "恢复官方键盘", (MessageBoxButtons)3, (MessageBoxIcon)32, (MessageBoxDefaultButton)256);
			if ((int)val == 2)
			{
				return;
			}
			flag = (int)val == 6;
		}
		connecting = true;
		pendingStart = false;
		SetBusy(busy: true);
		((Control)statusLabel).Text = (flag ? "正在归还键盘并让官方控制台重新发现；其他灯光可能短暂重连…" : "正在归还共享键盘控制；不会重启其他灯光设备…");
		((Control)statusLabel).ForeColor = Color.FromArgb(220, 190, 80);
		bool forceOfficialRefresh = flag;
		ThreadPool.QueueUserWorkItem(delegate
		{
			bool ok = controller.RestoreOfficialKeyboard(forceOfficialRefresh);
			if (((Control)this).IsDisposed || !((Control)this).IsHandleCreated)
			{
				return;
			}
			try
			{
				((Control)this).BeginInvoke((Delegate)(MethodInvoker)delegate
				{
					connecting = false;
					SetBusy(busy: false);
					if (ok)
					{
						((Control)statusLabel).Text = (forceOfficialRefresh ? "已归还键盘并触发官方重新发现；页面可能需要稍等片刻出现" : "已归还共享键盘控制；其他灯光设备保持运行");
						((Control)statusLabel).ForeColor = Color.FromArgb(80, 210, 120);
					}
					else
					{
						((Control)statusLabel).Text = controller.LastError;
						((Control)statusLabel).ForeColor = Color.FromArgb(230, 100, 100);
					}
				});
			}
			catch (InvalidOperationException)
			{
			}
		});
	}

	private void OnSessionEnding(object sender, SessionEndingEventArgs e)
	{
		// Windows 注销/关机/重启时，SessionEnding 比 FormClosing 更早、更可靠；
		// 这里只落盘，不释放设备；真正释放留给 FormClosing，关机被取消时不会提前停灯。
		SaveFrameForSystemShutdownOnce();
	}

	private void SaveFrameForSystemShutdownOnce()
	{
		if (Interlocked.Exchange(ref systemShutdownFrameSaved, 1) == 0)
		{
			try
			{
				controller.SaveCurrentFrameForShutdown();
			}
			catch
			{
			}
		}
	}

	private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
	{
		if ((int)e.Mode == 3)
		{
			HandleSystemSuspend();
		}
		else if ((int)e.Mode == 1)
		{
			HandleSystemResume();
		}
	}

	private void HandleSystemSuspend()
	{
		if (Interlocked.Exchange(ref systemSuspendState, 1) == 0)
		{
			systemSuspended = true;
			resumeIsolationAfterSystemSleep = controller.IsOfficialKeyboardIsolated;
			resumeEffectAfterSystemSleep = controller.SuspendForSystemSleep();
			if (controller.RendererStopTimedOut)
			{
				SetStatusSafely("睡眠暂停失败：" + controller.LastError, error: true);
			}
			else
			{
				SetStatusSafely("Windows 正在睡眠，已释放失效的键盘句柄", error: false);
			}
		}
	}

	private void HandleSystemResume()
	{
		if (Interlocked.Exchange(ref systemSuspendState, 0) == 0)
		{
			return;
		}
		systemSuspended = false;
		if (!resumeIsolationAfterSystemSleep || allowExit)
		{
			return;
		}
		bool restartEffect = resumeEffectAfterSystemSleep;
		SetStatusSafely("Windows 已唤醒，正在按所选方式重新连接键盘 RGB…", error: false);
		ThreadPool.QueueUserWorkItem(delegate
		{
			Thread.Sleep(1000);
			if (allowExit || ((Control)this).IsDisposed || !((Control)this).IsHandleCreated)
			{
				return;
			}
			try
			{
				((Control)this).BeginInvoke((Delegate)(MethodInvoker)delegate
				{
					ConnectDevice(restartEffect);
				});
			}
			catch (InvalidOperationException)
			{
			}
		});
	}

	private void SetStatusSafely(string text, bool error)
	{
		if (((Control)this).IsDisposed || !((Control)this).IsHandleCreated)
		{
			return;
		}
		try
		{
			((Control)this).BeginInvoke((Delegate)(MethodInvoker)delegate
			{
				((Control)statusLabel).Text = text;
				((Control)statusLabel).ForeColor = (error ? Color.FromArgb(230, 100, 100) : Color.FromArgb(170, 170, 170));
			});
		}
		catch (InvalidOperationException)
		{
		}
	}

	private void SetBusy(bool busy)
	{
		((Control)startButton).Enabled = !busy;
		((Control)stopButton).Enabled = !busy;
		((Control)isolateButton).Enabled = !busy;
		((Control)restoreButton).Enabled = !busy;
		((Control)takeoverModeBox).Enabled = !busy;
		((Control)sleepBox).Enabled = !busy;
		((Control)directionBox).Enabled = !busy;
	}

	private void UpdateEffectOptions()
	{
		ModeItem modeItem = modeBox.SelectedItem as ModeItem;
		updatingEffectOptions = true;
		try
		{
			directionBox.Items.Clear();
			((Control)directionBox).Visible = false;
			if (modeItem != null)
			{
				if (modeItem.Mode == LightingMode.SmoothRainbow)
				{
					directionBox.Items.AddRange(new object[4] { "向右", "向左", "向上", "向下" });
					((ListControl)directionBox).SelectedIndex = Math.Max(0, Math.Min(3, controller.SmoothRainbowDirection));
					((Control)directionBox).Visible = true;
				}
				else if (modeItem.Mode == LightingMode.RainbowWheel)
				{
					directionBox.Items.AddRange(new object[2] { "正常旋转", "反转" });
					((ListControl)directionBox).SelectedIndex = (controller.RainbowWheelReverse ? 1 : 0);
					((Control)directionBox).Visible = true;
				}
			}
		}
		finally
		{
			updatingEffectOptions = false;
		}
	}

	private void UpdateColorAvailability()
	{
		ModeItem modeItem = modeBox.SelectedItem as ModeItem;
		bool flag = modeItem != null && modeItem.Mode == LightingMode.AudioReactive;
		bool flag2 = modeItem != null && modeItem.Mode == LightingMode.Reactive;
		bool enabled = modeItem != null && (modeItem.Mode == LightingMode.Static || modeItem.Mode == LightingMode.Breathing || modeItem.Mode == LightingMode.Flash || flag);
		((Control)colorButton).Enabled = enabled;
		((Control)colorButton).Text = (flag ? ("设置" + KeyboardRgbController.AudioColumnCount + "列颜色") : (flag2 ? "每次按键随机颜色" : "选择颜色"));
		UpdateAnimationControl();
	}

	private bool IsAudioReactiveSelected()
	{
		if (modeBox.SelectedItem is ModeItem modeItem)
		{
			return modeItem.Mode == LightingMode.AudioReactive;
		}
		return false;
	}

	private void UpdateAnimationControl()
	{
		bool flag = IsAudioReactiveSelected();
		updatingAnimationControl = true;
		try
		{
			animationSpeedBar.Value = (flag ? Math.Max(1, Math.Min(20, audioStrengthPercent / 10)) : Math.Max(1, Math.Min(20, animationSpeedValue)));
			((Control)animationSpeedCaptionLabel).Text = (flag ? "律动强度" : "速度");
			((Control)animationSpeedValueLabel).Text = (flag ? (animationSpeedBar.Value * 10 + "%") : (animationSpeedBar.Value + " / 20"));
		}
		finally
		{
			updatingAnimationControl = false;
		}
	}

	private bool ConfirmLastFramePersistence(bool enable)
	{
		string text;
		if (enable)
		{
			text = "用途：lastframe.bin 是约 535 字节的记录文件，用来保存键盘最后一次实际显示的画面。\r\n\r\n开启后：\r\n- 正常退出软件时保存一次当前配色，运行中不再每 30 秒备份；\r\n- 同一次开机内再次启动，可续接上次退出时保存的画面；\r\n- 正常重启后，下一次启动优先续接重启前的配色；\r\n- 正常关机属于冷启动，下次启动按固件初始 7 色，不使用关机前配色。\r\n\r\n缺点/代价：\r\n- 异常退出或断电时，只能续接上一次保存的画面，可能不是崩溃瞬间画面；\r\n- 正常关机不续接关闭配色；如果系统日志无法判断关机/重启，也按关机冷启动处理；\r\n- 每次退出/关机写盘约 535 字节。\r\n\r\n开启时会删除旧记录并尽量立即保存当前画面。确定开启吗？";
		}
		else
		{
			text = "用途：lastframe.bin 是约 535 字节的记录文件，开启时用于启动续接和黑场记忆。\r\n\r\n关闭后的影响：\r\n- 程序不再读取、也不再写入 lastframe.bin；\r\n- 每次启动都按冷启动策略处理（默认从固件初始 7 色开始）；\r\n- 异常退出后无法续接上次画面，正常停止也不再记录黑场。\r\n\r\n缺点/代价：\r\n- 失去续接和黑场记忆；\r\n- 已有 lastframe.bin 不会自动删除，但程序不会再使用它。\r\n\r\n确定关闭吗？";
		}
		return MessageBox.Show((IWin32Window)(object)this, text, "续接上次", (MessageBoxButtons)4, (MessageBoxIcon)32) == (DialogResult)6;
	}

	private void ShowFirstRunNotice()
	{
		if (!takeoverNoticeShown)
		{
			takeoverNoticeShown = true;
			seamlessWarningShown = ((ListControl)takeoverModeBox).SelectedIndex == 0;
			SaveSettings();
			MessageBox.Show((IWin32Window)(object)this, "可以在“接管方式”中选择：\r\n\r\n无感模式：只使用共享句柄，不会抢先独占键盘，也不会重启海岸灯带、水冷机等其他设备；官方控制台同时写入键盘灯光时，有极低概率发生短暂爆闪。\r\n\r\n独占模式：避免双方抢控制权，但接管和归还时可能导致其他灯光设备重新初始化。", "接管方式提示", (MessageBoxButtons)0, (MessageBoxIcon)64);
		}
	}

	private void ShowSeamlessModeWarning()
	{
		if (((ListControl)takeoverModeBox).SelectedIndex == 0 && !seamlessWarningShown)
		{
			seamlessWarningShown = true;
			SaveSettings();
			MessageBox.Show((IWin32Window)(object)this, "无感模式只使用共享句柄，不会抢先独占键盘，也不会重启其他灯光设备；但在官方控制台同时写入键盘灯光时，有极低概率发生短暂爆闪。\r\n\r\n如果更看重绝对稳定，可选择独占模式。", "无感模式提示", (MessageBoxButtons)0, (MessageBoxIcon)64);
		}
	}

	private void ShowSponsorDialog()
	{
	}

	private void CopyDiagnostics()
	{
		string diagnosticReport = controller.DiagnosticReport;
		if (string.IsNullOrWhiteSpace(diagnosticReport))
		{
			MessageBox.Show((IWin32Window)(object)this, "尚未生成接管诊断。请先点击“接管官方键盘”，待成功或失败后再复制。", "接管诊断", (MessageBoxButtons)0, (MessageBoxIcon)64);
			return;
		}
		try
		{
			Clipboard.SetText(diagnosticReport);
			string diagnosticFilePath = controller.DiagnosticFilePath;
			string text = (string.IsNullOrEmpty(diagnosticFilePath) ? string.Empty : ("\r\n\r\n本机日志：" + diagnosticFilePath));
			MessageBox.Show((IWin32Window)(object)this, "诊断信息已复制到剪贴板，可以直接发给开发者。" + text, "接管诊断", (MessageBoxButtons)0, (MessageBoxIcon)64);
		}
		catch (Exception ex)
		{
			MessageBox.Show((IWin32Window)(object)this, "复制诊断信息失败：" + ex.Message, "接管诊断", (MessageBoxButtons)0, (MessageBoxIcon)48);
		}
	}

	private void OnControllerStatus(string text, bool error)
	{
		if (((Control)this).IsDisposed || !((Control)this).IsHandleCreated)
		{
			return;
		}
		try
		{
			((Control)this).BeginInvoke((Delegate)(MethodInvoker)delegate
			{
				((Control)statusLabel).Text = text;
				((Control)statusLabel).ForeColor = (error ? Color.FromArgb(230, 100, 100) : Color.FromArgb(170, 170, 170));
			});
		}
		catch (InvalidOperationException)
		{
		}
	}

	private static Dictionary<LightingMode, EffectSettings> CreateDefaultEffectSettings()
	{
		Dictionary<LightingMode, EffectSettings> dictionary = new Dictionary<LightingMode, EffectSettings>();
		ModeItem[] modes = Modes;
		foreach (ModeItem modeItem in modes)
		{
			dictionary[modeItem.Mode] = new EffectSettings();
		}
		return dictionary;
	}

	private EffectSettings GetEffectSettings(LightingMode mode)
	{
		if (!effectSettings.TryGetValue(mode, out var value))
		{
			value = new EffectSettings();
			effectSettings[mode] = value;
		}
		return value;
	}

	private void CaptureCurrentEffectSettings()
	{
		EffectSettings effectSettings = GetEffectSettings(activeSettingsMode);
		effectSettings.BrightnessPercent = brightnessBar.Value * 10;
		effectSettings.FrameRate = speedBar.Value * 15;
		if (activeSettingsMode == LightingMode.AudioReactive)
		{
			effectSettings.AudioStrengthPercent = audioStrengthPercent;
		}
		else
		{
			effectSettings.AnimationSpeed = animationSpeedValue;
		}
		effectSettings.ColorArgb = ((Control)colorButton).BackColor.ToArgb();
	}

	private void ApplyEffectSettings(LightingMode mode)
	{
		EffectSettings effectSettings = GetEffectSettings(mode);
		applyingEffectSettings = true;
		try
		{
			brightnessBar.Value = Math.Max(brightnessBar.Minimum, Math.Min(brightnessBar.Maximum, effectSettings.BrightnessPercent / 10));
			speedBar.Value = Math.Max(speedBar.Minimum, Math.Min(speedBar.Maximum, effectSettings.FrameRate / 15));
			if (mode == LightingMode.AudioReactive)
			{
				audioStrengthPercent = Math.Max(10, Math.Min(200, effectSettings.AudioStrengthPercent));
			}
			else
			{
				animationSpeedValue = Math.Max(1, Math.Min(20, effectSettings.AnimationSpeed));
			}
			((Control)colorButton).BackColor = Color.FromArgb(effectSettings.ColorArgb);
			((Control)colorButton).ForeColor = ((((Control)colorButton).BackColor.GetBrightness() > 0.55f) ? Color.Black : Color.White);
			controller.Brightness = brightnessBar.Value * 10;
			controller.Speed = speedBar.Value;
			controller.AnimationSpeed = animationSpeedValue;
			controller.AudioStrengthPercent = audioStrengthPercent;
			controller.SelectedColor = ((Control)colorButton).BackColor;
			UpdateAnimationControl();
		}
		finally
		{
			applyingEffectSettings = false;
		}
	}

	private void InitializeEffectSettingsFromLegacyValues()
	{
		ModeItem[] modes = Modes;
		foreach (ModeItem modeItem in modes)
		{
			EffectSettings obj = GetEffectSettings(modeItem.Mode);
			obj.BrightnessPercent = brightnessBar.Value * 10;
			obj.FrameRate = speedBar.Value * 15;
			obj.AnimationSpeed = animationSpeedValue;
			obj.AudioStrengthPercent = audioStrengthPercent;
			obj.ColorArgb = ((Control)colorButton).BackColor.ToArgb();
		}
	}

	private void LoadPerEffectSettings(Dictionary<string, string> values)
	{
		ModeItem[] modes = Modes;
		foreach (ModeItem modeItem in modes)
		{
			EffectSettings effectSettings = GetEffectSettings(modeItem.Mode);
			int mode = (int)modeItem.Mode;
			string text = "effect." + mode.ToString(CultureInfo.InvariantCulture) + ".";
			if (values.TryGetValue(text + "brightness", out var value) && int.TryParse(value, out var result))
			{
				effectSettings.BrightnessPercent = Math.Max(0, Math.Min(100, (int)Math.Round((double)result / 10.0) * 10));
			}
			if (values.TryGetValue(text + "speedFps", out value) && int.TryParse(value, out result))
			{
				effectSettings.FrameRate = Math.Max(15, Math.Min(60, (int)Math.Round((double)result / 15.0) * 15));
			}
			if (values.TryGetValue(text + "animationSpeed", out value) && int.TryParse(value, out result))
			{
				effectSettings.AnimationSpeed = Math.Max(1, Math.Min(20, result));
			}
			if (values.TryGetValue(text + "audioStrength", out value) && int.TryParse(value, out result))
			{
				effectSettings.AudioStrengthPercent = Math.Max(10, Math.Min(200, (int)Math.Round((double)result / 10.0) * 10));
			}
			if (values.TryGetValue(text + "color", out value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result))
			{
				effectSettings.ColorArgb = result;
			}
		}
	}

	private void LoadSettings()
	{
		try
		{
			if (!File.Exists(configPath))
			{
				ApplyEffectSettings(activeSettingsMode);
				return;
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			string[] array = File.ReadAllLines(configPath);
			foreach (string text in array)
			{
				int num = text.IndexOf('=');
				if (num > 0)
				{
					dictionary[text.Substring(0, num).Trim()] = text.Substring(num + 1).Trim();
				}
			}
			if (dictionary.ContainsKey("mode") && int.TryParse(dictionary["mode"], out var parsed))
			{
				int num2 = Array.FindIndex(Modes, (ModeItem x) => x.Mode == (LightingMode)parsed);
				if (num2 >= 0)
				{
					((ListControl)modeBox).SelectedIndex = num2;
				}
			}
			if (dictionary.ContainsKey("brightness") && int.TryParse(dictionary["brightness"], out parsed))
			{
				brightnessBar.Value = Math.Max(brightnessBar.Minimum, Math.Min(brightnessBar.Maximum, (int)Math.Round((double)parsed / 10.0)));
			}
			if (dictionary.ContainsKey("speedFps") && int.TryParse(dictionary["speedFps"], out parsed))
			{
				speedBar.Value = Math.Max(speedBar.Minimum, Math.Min(speedBar.Maximum, (int)Math.Round((double)parsed / 15.0)));
			}
			else if (dictionary.ContainsKey("speed") && int.TryParse(dictionary["speed"], out parsed))
			{
				speedBar.Value = Math.Max(speedBar.Minimum, Math.Min(speedBar.Maximum, (parsed + 2) / 3));
			}
			if (dictionary.ContainsKey("animationSpeed") && int.TryParse(dictionary["animationSpeed"], out parsed))
			{
				animationSpeedValue = Math.Max(animationSpeedBar.Minimum, Math.Min(animationSpeedBar.Maximum, parsed));
			}
			if (dictionary.ContainsKey("audioStrength") && int.TryParse(dictionary["audioStrength"], out parsed))
			{
				audioStrengthPercent = Math.Max(10, Math.Min(200, (int)Math.Round((double)parsed / 10.0) * 10));
			}
			if (dictionary.ContainsKey("autoStartDelaySeconds") && int.TryParse(dictionary["autoStartDelaySeconds"], out parsed))
			{
				((Control)autoStartDelayBox).Text = AutoStartManager.NormalizeDelaySeconds(parsed).ToString(CultureInfo.InvariantCulture);
			}
			if (dictionary.ContainsKey("takeoverNoticeShown") && bool.TryParse(dictionary["takeoverNoticeShown"], out var result))
			{
				takeoverNoticeShown = result;
			}
			if (dictionary.ContainsKey("seamlessWarningShown") && bool.TryParse(dictionary["seamlessWarningShown"], out var result2))
			{
				seamlessWarningShown = result2;
			}
			if (dictionary.TryGetValue("takeoverMode", out var value))
			{
				((ListControl)takeoverModeBox).SelectedIndex = (string.Equals(value, "exclusive", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
			}
			if (dictionary.ContainsKey("color") && int.TryParse(dictionary["color"], NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
			{
				((Control)colorButton).BackColor = Color.FromArgb(parsed);
			}
			if (dictionary.ContainsKey("audioColors"))
			{
				string[] array2 = dictionary["audioColors"].Split(new char[1] { ',' });
				if (array2.Length == KeyboardRgbController.AudioColumnCount || array2.Length == KeyboardRgbController.AudioColumnCount - 1)
				{
					Color[] array3 = new Color[KeyboardRgbController.AudioColumnCount];
					bool flag = true;
					for (int j = 0; j < array2.Length; j++)
					{
						if (!int.TryParse(array2[j], NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
						{
							flag = false;
							break;
						}
						ref Color reference = ref array3[j];
						reference = Color.FromArgb(parsed);
					}
					if (flag && array2.Length < array3.Length)
					{
						array3[array3.Length - 1] = array3[array2.Length - 1];
					}
					if (flag)
					{
						controller.AudioColumnColors = array3;
					}
				}
			}
			if (dictionary.ContainsKey("keyboardSleepSeconds") && int.TryParse(dictionary["keyboardSleepSeconds"], out parsed))
			{
				int num3 = Array.FindIndex(SleepTimes, (SleepTimeItem x) => x.Seconds == parsed);
				if (num3 >= 0)
				{
					((ListControl)sleepBox).SelectedIndex = num3;
				}
			}
			if (dictionary.ContainsKey("smoothRainbowDirection") && int.TryParse(dictionary["smoothRainbowDirection"], out parsed))
			{
				controller.SmoothRainbowDirection = Math.Max(0, Math.Min(3, parsed));
			}
			if (dictionary.ContainsKey("rainbowWheelReverse") && bool.TryParse(dictionary["rainbowWheelReverse"], out var result3))
			{
				controller.RainbowWheelReverse = result3;
			}
			if (dictionary.ContainsKey("smoothStartup") && bool.TryParse(dictionary["smoothStartup"], out var result4))
			{
				controller.SmoothStartup = result4;
			}
			if (dictionary.ContainsKey("smoothStartupMs") && int.TryParse(dictionary["smoothStartupMs"], out parsed))
			{
				controller.SmoothStartupMs = Math.Max(0, Math.Min(2000, parsed));
			}
			if (dictionary.ContainsKey("lastFramePersistence") && bool.TryParse(dictionary["lastFramePersistence"], out var result5))
			{
				controller.LastFramePersistence = result5;
			}
			InitializeEffectSettingsFromLegacyValues();
			LoadPerEffectSettings(dictionary);
			if (modeBox.SelectedItem is ModeItem modeItem)
			{
				activeSettingsMode = modeItem.Mode;
			}
			ApplyEffectSettings(activeSettingsMode);
			controller.Brightness = brightnessBar.Value * 10;
			controller.Speed = speedBar.Value;
			controller.AnimationSpeed = animationSpeedValue;
			controller.AudioStrengthPercent = audioStrengthPercent;
			controller.SelectedColor = ((Control)colorButton).BackColor;
			SleepTimeItem sleepTimeItem = sleepBox.SelectedItem as SleepTimeItem;
			controller.KeyboardSleepSeconds = sleepTimeItem?.Seconds ?? 600;
			UpdateAnimationControl();
			if (traySmoothStartupItem != null && traySmoothStartupItem.Checked != controller.SmoothStartup)
			{
				updatingSmoothStartup = true;
				try
				{
					traySmoothStartupItem.Checked = controller.SmoothStartup;
				}
				finally
				{
					updatingSmoothStartup = false;
				}
			}
			if (trayLastFrameItem != null && trayLastFrameItem.Checked != controller.LastFramePersistence)
			{
				updatingLastFrameItem = true;
				try
				{
					trayLastFrameItem.Checked = controller.LastFramePersistence;
				}
				finally
				{
					updatingLastFrameItem = false;
				}
			}
		}
		catch
		{
		}
	}

	private void SaveSettings()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(configPath));
			CaptureCurrentEffectSettings();
			ModeItem modeItem = modeBox.SelectedItem as ModeItem;
			Color[] source = controller.AudioColumnColors ?? KeyboardRgbController.CreateDefaultAudioColumnColors();
			string text = string.Join(",", source.Select((Color color) => color.ToArgb().ToString(CultureInfo.InvariantCulture)).ToArray());
			SleepTimeItem sleepTimeItem = sleepBox.SelectedItem as SleepTimeItem;
			List<string> list = new List<string>();
			string text2;
			if (modeItem != null)
			{
				int mode = (int)modeItem.Mode;
				text2 = mode.ToString(CultureInfo.InvariantCulture);
			}
			else
			{
				text2 = 1.ToString(CultureInfo.InvariantCulture);
			}
			list.Add("mode=" + text2);
			list.Add("brightness=" + brightnessBar.Value * 10);
			list.Add("speedFps=" + speedBar.Value * 15);
			list.Add("animationSpeed=" + animationSpeedValue);
			list.Add("audioStrength=" + audioStrengthPercent);
			list.Add("takeoverNoticeShown=" + takeoverNoticeShown);
			list.Add("seamlessWarningShown=" + seamlessWarningShown);
			list.Add("takeoverMode=" + ((((ListControl)takeoverModeBox).SelectedIndex == 1) ? "exclusive" : "seamless"));
			list.Add("autoStartDelaySeconds=" + GetAutoStartDelaySeconds().ToString(CultureInfo.InvariantCulture));
			list.Add("color=" + ((Control)colorButton).BackColor.ToArgb().ToString(CultureInfo.InvariantCulture));
			list.Add("audioColors=" + text);
			list.Add("keyboardSleepSeconds=" + (sleepTimeItem?.Seconds ?? 600));
			list.Add("smoothRainbowDirection=" + controller.SmoothRainbowDirection);
			list.Add("rainbowWheelReverse=" + controller.RainbowWheelReverse);
			list.Add("smoothStartup=" + controller.SmoothStartup);
			list.Add("smoothStartupMs=" + controller.SmoothStartupMs);
			list.Add("lastFramePersistence=" + controller.LastFramePersistence);
			List<string> list2 = list;
			ModeItem[] modes = Modes;
			foreach (ModeItem modeItem2 in modes)
			{
				EffectSettings effectSettings = GetEffectSettings(modeItem2.Mode);
				int mode2 = (int)modeItem2.Mode;
				string text3 = "effect." + mode2.ToString(CultureInfo.InvariantCulture) + ".";
				list2.Add(text3 + "brightness=" + effectSettings.BrightnessPercent.ToString(CultureInfo.InvariantCulture));
				list2.Add(text3 + "speedFps=" + effectSettings.FrameRate.ToString(CultureInfo.InvariantCulture));
				list2.Add(text3 + "animationSpeed=" + effectSettings.AnimationSpeed.ToString(CultureInfo.InvariantCulture));
				list2.Add(text3 + "audioStrength=" + effectSettings.AudioStrengthPercent.ToString(CultureInfo.InvariantCulture));
				list2.Add(text3 + "color=" + effectSettings.ColorArgb.ToString(CultureInfo.InvariantCulture));
			}
			File.WriteAllLines(configPath, list2.ToArray());
		}
		catch
		{
		}
	}

	private void OnFormClosing(object sender, FormClosingEventArgs e)
	{
		CommitAutoStartDelayInput();
		SaveSettings();
		if (!allowExit && (int)e.CloseReason == 3)
		{
			((CancelEventArgs)(object)e).Cancel = true;
			((Control)this).Hide();
			BeginTrayIconRecovery();
			if (!trayTipShown)
			{
				trayTipShown = true;
				trayIcon.ShowBalloonTip(2500, "键盘灯效仍在运行", "双击托盘图标可恢复窗口；右键可以停止灯效或退出。", (ToolTipIcon)1);
			}
			return;
		}
		allowExit = true;
		SystemEvents.SessionEnding -= new SessionEndingEventHandler(OnSessionEnding);
		SystemEvents.PowerModeChanged -= new PowerModeChangedEventHandler(OnPowerModeChanged);
		autoStartDelayApplyTimer.Stop();
		((Component)(object)autoStartDelayApplyTimer).Dispose();
		trayRecoveryTimer.Stop();
		((Component)(object)trayRecoveryTimer).Dispose();
		trayIconDisposed = true;
		trayIcon.Visible = false;
		((Component)(object)trayIcon).Dispose();
		if ((int)e.CloseReason == 1)
		{
			controller.ReleaseForSystemShutdown();
		}
		else
		{
			controller.Dispose();
		}
		if (appIcon != null)
		{
			appIcon.Dispose();
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int RegisterWindowMessage(string messageName);

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern IntPtr FindWindow(string className, string windowName);
}
