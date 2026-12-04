using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KbSkin
{
    internal sealed class SkinView : Control
    {
        private enum El
        {
            None, Min, Hide, Close, Mode, Dir, Bright, Fps, Speed,
            Color, Sleep, Takeover, Isolate, Restore, Toggle, Delay, Repair,
            SmoothStartup, LastFrame, Start, Stop, Diag
        }

        private readonly BaseForm b;
        private El hover = El.None;
        private El pressed = El.None;
        private bool draggingSlider;
        private El activeSlider = El.None;
        private PopupForm popup;

        private RectangleF rLogo, rTitle, rHeading, rStatusDot, rStatusText;
        private RectangleF rMode, rDir;
        private RectangleF rBrightRail, rFpsRail, rSpeedRail;
        private RectangleF rColor, rColorHex;
        private RectangleF rSleep, rTake, rIsolate, rRestore;
        private RectangleF rToggle, rDelayPill, rRepair, rSmoothRow, rLastFrameRow, rOptionsCard, rStart, rStop, rDiag, rHint, rToast;
        private readonly RectangleF[] rDots = new RectangleF[3];
        private bool dirRow;
        private float rowShift;

        private readonly Timer toastTimer;
        private string toastText;
        private DateTime toastUntil;

        private const float TitleH = 41f;
        private const float CtrlX = 120f;
        private const float RightX = 598f;

        public SkinView(BaseForm bridge)
        {
            b = bridge;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            TabStop = false;
            dirRow = bridge.Direction.Items.Count > 0;
            try
            {
                b.SmoothStartupItem.Text = "柔和启动";
                b.LastFrameItem.Text = "续接上次";
            }
            catch { }

            toastTimer = new Timer();
            toastTimer.Interval = 100;
            toastTimer.Tick += delegate
            {
                if (DateTime.Now >= toastUntil)
                {
                    toastTimer.Stop();
                    toastText = null;
                }
                Invalidate();
            };
        }

        public int DesiredHeight
        {
            get { return Theme.R(Theme.DesignHeight - (b.Direction.Items.Count > 0 ? 0f : 53f)); }
        }

        // ---------------------------------------------------------------- layout

        private void ComputeLayout()
        {
            float s = Theme.S;
            dirRow = b.Direction.Items.Count > 0;
            rowShift = dirRow ? 0f : 53f;

            rLogo = new RectangleF(20 * s, 10 * s, 21 * s, 21 * s);
            rTitle = new RectangleF(50 * s, 9 * s, 320 * s, 23 * s);
            rHeading = new RectangleF(22 * s, 58 * s, 430 * s, 34 * s);

            rStatusDot = new RectangleF(120.5f * s, 109.5f * s, 8 * s, 8 * s);
            rStatusText = new RectangleF(137 * s, 100 * s, 455 * s, 28 * s);

            rMode = new RectangleF(CtrlX * s, 138 * s, (RightX - CtrlX) * s, 36 * s);
            rDir = new RectangleF(CtrlX * s, 190 * s, 180 * s, 36 * s);

            float brightY = (260f - rowShift) * s;
            float fpsY = (313f - rowShift) * s;
            float speedY = (366f - rowShift) * s;

            rBrightRail = new RectangleF(CtrlX * s, brightY - 3 * s, 390 * s, 6 * s);
            rFpsRail = new RectangleF(CtrlX * s, fpsY - 3 * s, 390 * s, 6 * s);
            rSpeedRail = new RectangleF(CtrlX * s, speedY - 3 * s, 390 * s, 6 * s);

            float colorY = (401f - rowShift) * s;
            rColor = new RectangleF(CtrlX * s, colorY, 126 * s, 36 * s);
            rColorHex = new RectangleF(248 * s, colorY, 130 * s, 36 * s);

            rSleep = new RectangleF(CtrlX * s, (453f - rowShift) * s, (RightX - CtrlX) * s, 36 * s);
            rTake = new RectangleF(CtrlX * s, (506f - rowShift) * s, 296 * s, 36 * s);
            rIsolate = new RectangleF(420 * s, (506f - rowShift) * s, 88 * s, 36 * s);
            rRestore = new RectangleF(512 * s, (506f - rowShift) * s, 86 * s, 36 * s);

            rToggle = new RectangleF(CtrlX * s, (564f - rowShift) * s, 34 * s, 24 * s);
            rDelayPill = new RectangleF(198 * s, (560f - rowShift) * s, 60 * s, 32 * s);
            rRepair = new RectangleF(450 * s, (560f - rowShift) * s, 140 * s, 32 * s);

            rOptionsCard = new RectangleF(CtrlX * s, (628f - rowShift) * s, (RightX - CtrlX) * s, 88 * s);
            rSmoothRow = new RectangleF(CtrlX * s, (628f - rowShift) * s, (RightX - CtrlX) * s, 44 * s);
            rLastFrameRow = new RectangleF(CtrlX * s, (672f - rowShift) * s, (RightX - CtrlX) * s, 44 * s);

            rHint = new RectangleF(22 * s, (728f - rowShift) * s, 560 * s, 18 * s);
            rToast = new RectangleF(180 * s, (722f - rowShift) * s, 260 * s, 30 * s);

            float btnY = (756f - rowShift) * s;
            rStart = new RectangleF(22 * s, btnY, 185 * s, 37 * s);
            rStop = new RectangleF(217 * s, btnY, 185 * s, 37 * s);
            rDiag = new RectangleF(412 * s, btnY, 185 * s, 37 * s);

            float dotY = 20.5f * s;
            float dotR = 6.6f * s;
            for (int i = 0; i < 3; i++)
            {
                float cx = (594 - i * 24) * s;
                rDots[i] = new RectangleF(cx - dotR, dotY - dotR, dotR * 2, dotR * 2);
            }
        }

        private El HitTest(Point p)
        {
            if (rDots[0].Contains(p)) return El.Close;
            if (rDots[1].Contains(p)) return El.Hide;
            if (rDots[2].Contains(p)) return El.Min;

            if (rMode.Contains(p)) return El.Mode;
            if (dirRow && rDir.Contains(p)) return El.Dir;
            if (SliderHit(rBrightRail, p)) return El.Bright;
            if (SliderHit(rFpsRail, p)) return El.Fps;
            if (SliderHit(rSpeedRail, p)) return El.Speed;
            if (rColor.Contains(p)) return El.Color;
            if (rSleep.Contains(p)) return El.Sleep;
            if (rTake.Contains(p)) return El.Takeover;
            if (rIsolate.Contains(p)) return El.Isolate;
            if (rRestore.Contains(p)) return El.Restore;
            if (Expand(rToggle, 6, 8).Contains(p)) return El.Toggle;
            if (rRepair.Contains(p)) return El.Repair;
            if (rSmoothRow.Contains(p)) return El.SmoothStartup;
            if (rLastFrameRow.Contains(p)) return El.LastFrame;
            if (rStart.Contains(p)) return El.Start;
            if (rStop.Contains(p)) return El.Stop;
            if (rDiag.Contains(p)) return El.Diag;
            return El.None;
        }

        private static RectangleF Expand(RectangleF r, float x, float y)
        {
            return new RectangleF(r.X - x, r.Y - y, r.Width + x * 2, r.Height + y * 2);
        }

        private bool SliderHit(RectangleF rail, Point p)
        {
            float pad = Theme.F(12);
            return p.X >= rail.X - pad && p.X <= rail.Right + pad &&
                   p.Y >= rail.Y - pad && p.Y <= rail.Bottom + pad;
        }

        // ---------------------------------------------------------------- painting

        protected override void OnPaint(PaintEventArgs e)
        {
            ComputeLayout();
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (SolidBrush bg = new SolidBrush(Theme.Bg)) g.FillRectangle(bg, ClientRectangle);
            DrawChrome(g);
            DrawHeading(g);

            RowLabel(g, "设备", 113.5f);
            DrawStatus(g);

            RowLabel(g, "灯效", 156f);
            DrawCombo(g, rMode, SelectedText(b.Mode), El.Mode, b.Mode.Enabled);

            if (dirRow)
            {
                RowLabel(g, "灯效选项", 208f - rowShift);
                DrawCombo(g, rDir, SelectedText(b.Direction), El.Dir, b.Direction.Enabled);
            }

            float s = Theme.S;
            DrawSliderRow(g, "亮度", rBrightRail, b.Bright, El.Bright, b.BrightText.Text, (260f - rowShift) * s);
            DrawSliderRow(g, "帧率", rFpsRail, b.Fps, El.Fps, b.FpsText.Text, (313f - rowShift) * s);
            DrawSliderRow(g, SpeedCaption(), rSpeedRail, b.Speed, El.Speed, b.SpeedText.Text, (366f - rowShift) * s);

            RowLabel(g, "颜色", 419f - rowShift);
            DrawColor(g);

            RowLabel(g, "键盘休眠", 471.5f - rowShift);
            DrawCombo(g, rSleep, SelectedText(b.Sleep), El.Sleep, b.Sleep.Enabled);

            RowLabel(g, "接管方式", 524f - rowShift);
            DrawCombo(g, rTake, SelectedText(b.Takeover), El.Takeover, b.Takeover.Enabled);
            DrawButton(g, rIsolate, "接管官方键盘", El.Isolate, b.IsolateButton.Enabled, false);
            DrawButton(g, rRestore, "恢复官方键盘", El.Restore, b.RestoreButton.Enabled, false);

            RowLabel(g, "启动", 574.5f - rowShift);
            DrawStartup(g);

            RowLabel(g, "启动选项", 614f - rowShift);
            DrawOptionsCard(g);

            DrawText(g, "提示：开机默认 30 秒；开关显示“已开启 / 已关闭”，绿色为开启",
                     Theme.Font(9.5f, FontStyle.Regular), rHint, Theme.TextMuted,
                     TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            DrawButton(g, rStart, "开启灯效", El.Start, b.StartButton.Enabled, true);
            DrawButton(g, rStop, "停止灯效", El.Stop, b.StopButton.Enabled, false);
            DrawButton(g, rDiag, "复制诊断", El.Diag, true, false);

            DrawToast(g);
        }

        private void RowLabel(Graphics g, string text, float centerY)
        {
            float s = Theme.S;
            DrawText(g, text, Theme.Font(11, FontStyle.Regular),
                     new RectangleF(22 * s, centerY * s - 13 * s, 94 * s, 26 * s),
                     Theme.TextLabel, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        private string SpeedCaption()
        {
            string t = b.SpeedCaption.Text;
            return string.IsNullOrEmpty(t) ? "速度" : t;
        }

        private static string SelectedText(ComboBox box)
        {
            object item = box.SelectedItem;
            return item == null ? string.Empty : item.ToString();
        }

        private void DrawChrome(Graphics g)
        {
            float s = Theme.S;
            using (SolidBrush tb = new SolidBrush(Color.White))
                g.FillRectangle(tb, 0, 0, Width, s * TitleH);
            using (Pen pen = new Pen(Theme.Divider, Math.Max(1f, s)))
                g.DrawLine(pen, 0, s * TitleH - 0.5f, Width, s * TitleH - 0.5f);

            using (GraphicsPath path = Theme.Round(rLogo, 6 * s))
            {
                using (LinearGradientBrush lg = new LinearGradientBrush(
                    new RectangleF(rLogo.X - 2, rLogo.Y - 2, rLogo.Width + 4, rLogo.Height + 4),
                    Color.FromArgb(126, 90, 246), Color.FromArgb(0, 200, 186), 45f))
                    g.FillPath(lg, path);
                RectangleF gl = new RectangleF(rLogo.X + 2 * s, rLogo.Y + 1.5f * s, rLogo.Width - 4 * s, rLogo.Height * 0.42f);
                using (GraphicsPath gp = Theme.Round(gl, 4 * s))
                using (SolidBrush gloss = new SolidBrush(Color.FromArgb(50, 255, 255, 255)))
                    g.FillPath(gloss, gp);
            }

            DrawText(g, "键盘灯效控制 1.0.2.5", Theme.Font(10.5f, FontStyle.Regular), rTitle,
                     Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            for (int i = 0; i < 3; i++)
            {
                El id = i == 0 ? El.Close : (i == 1 ? El.Hide : El.Min);
                bool hot = hover == id;
                RectangleF r = rDots[i];
                Theme.Shadow(g, r, r.Height / 2f, Theme.R(7), 40, Theme.R(2));
                using (SolidBrush br = new SolidBrush(hot ? Theme.Pressed : Color.White))
                    g.FillEllipse(br, r);
                using (Pen edge = new Pen(Color.FromArgb(233, 236, 241), Math.Max(1f, s)))
                    g.DrawEllipse(edge, r);

                float cx = r.X + r.Width / 2f;
                float cy = r.Y + r.Height / 2f;
                Color glyph = hot ? Theme.TextDark : Color.FromArgb(122, 128, 136);
                using (Pen pen = new Pen(glyph, Math.Max(1.2f, Theme.F(1.5f))))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    float k = Theme.F(2.6f);
                    if (i == 0)
                    {
                        g.DrawLine(pen, cx - k, cy - k, cx + k, cy + k);
                        g.DrawLine(pen, cx + k, cy - k, cx - k, cy + k);
                    }
                    else if (i == 1)
                    {
                        float top = cy - Theme.F(3.2f);
                        float bottom = cy + Theme.F(1.6f);
                        g.DrawLine(pen, cx, top, cx, bottom);
                        g.DrawLine(pen, cx - Theme.F(1.9f), bottom - Theme.F(1.7f), cx, bottom);
                        g.DrawLine(pen, cx + Theme.F(1.9f), bottom - Theme.F(1.7f), cx, bottom);
                        g.DrawLine(pen, cx - Theme.F(3.4f), cy + Theme.F(3.8f), cx + Theme.F(3.4f), cy + Theme.F(3.8f));
                    }
                    else
                    {
                        g.DrawLine(pen, cx - k, cy, cx + k, cy);
                    }
                }
            }
        }

        private void DrawHeading(Graphics g)
        {
            DrawText(g, "键盘灯效控制 1.0.2.5（HID 控制）", Theme.Font(19.5f, FontStyle.Regular), rHeading,
                     Theme.TextDark, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        private void DrawStatus(Graphics g)
        {
            string text = b.Status.Text ?? string.Empty;
            string main = text;
            string suffix = string.Empty;
            int cut = text.IndexOf(" · ", StringComparison.Ordinal);
            if (cut > 0)
            {
                main = text.Substring(0, cut);
                suffix = text.Substring(cut);
            }

            Color dot = Color.FromArgb(150, 156, 165);
            Color mainColor = Theme.TextDark;
            Color baseColor = b.Status.ForeColor;
            if (baseColor.R > 195 && baseColor.G < 165 && baseColor.B < 165)
            {
                dot = Color.FromArgb(226, 92, 92);
                mainColor = baseColor;
            }
            else if (baseColor.R > 195 && baseColor.G > 165 && baseColor.B < 140)
            {
                dot = Color.FromArgb(228, 176, 74);
            }
            else if (baseColor.G > 170 && baseColor.R < 130)
            {
                dot = Color.FromArgb(70, 200, 128);
            }

            using (SolidBrush bd = new SolidBrush(dot))
                g.FillEllipse(bd, rStatusDot);

            Font f = Theme.Font(11, FontStyle.Regular);
            DrawText(g, main, f, rStatusText, mainColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (suffix.Length > 0)
            {
                Size sz = TextRenderer.MeasureText(g, main, f, new Size(int.MaxValue, int.MaxValue),
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
                RectangleF r = rStatusText;
                r.X += sz.Width;
                r.Width -= sz.Width;
                DrawText(g, suffix, f, r, Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawPill(Graphics g, RectangleF r, bool hot, bool down)
        {
            float rad = r.Height / 2f;
            Theme.Shadow(g, r, rad, Theme.R(16), 12, Theme.R(4));
            Theme.FillRound(g, r, rad, down ? Theme.Pressed : (hot ? Theme.Hover : Color.White));
        }

        private void DrawCombo(Graphics g, RectangleF r, string text, El id, bool enabled)
        {
            bool hot = enabled && hover == id;
            DrawPill(g, r, hot, pressed == id);
            float pad = Theme.F(17);
            RectangleF tr = new RectangleF(r.X + pad, r.Y, r.Width - pad - Theme.F(36), r.Height);
            DrawText(g, text, Theme.Font(11, FontStyle.Regular), tr,
                     enabled ? Theme.TextDark : Theme.TextMuted,
                     TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            Theme.ChevronDown(g, r.Right - Theme.F(20), r.Y + r.Height / 2f, Theme.F(10),
                              enabled ? Theme.Chevron : Theme.TextMuted);
        }

        private void DrawSliderRow(Graphics g, string label, RectangleF rail, TrackBar bar, El id,
                                   string valueText, float centerY)
        {
            float s = Theme.S;

            DrawText(g, label, Theme.Font(11, FontStyle.Regular),
                     new RectangleF(22 * s, centerY - 13 * s, 94 * s, 26 * s),
                     Theme.TextLabel, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            Theme.Shadow(g, rail, rail.Height / 2f, Theme.R(7), 12, Theme.R(2));
            Theme.FillRound(g, rail, rail.Height / 2f, Color.White);

            int ticks = 11;
            float ty = rail.Bottom + Theme.F(14);
            float tw = Math.Max(1f, Theme.F(2f));
            float th = Theme.F(7);
            for (int i = 0; i < ticks; i++)
            {
                float tx = rail.X + rail.Width * i / (ticks - 1f);
                Theme.FillRound(g, new RectangleF(tx - tw / 2f, ty, tw, th), tw / 2f, Theme.Tick);
            }

            int min = bar.Minimum, max = bar.Maximum, val = bar.Value;
            float t = max > min ? (val - min) / (float)(max - min) : 0f;
            float cx = rail.X + t * rail.Width;
            float tr = Theme.F(10);
            RectangleF thumb = new RectangleF(cx - tr, centerY - tr, tr * 2, tr * 2);
            Theme.Shadow(g, thumb, tr, Theme.R(8), 60, Theme.R(2));
            using (SolidBrush wb = new SolidBrush(Color.White)) g.FillEllipse(wb, thumb);
            using (Pen ring = new Pen(Color.FromArgb(16, 30, 45, 70), Math.Max(1f, s))) g.DrawEllipse(ring, thumb);

            DrawText(g, valueText ?? string.Empty, Theme.Font(11, FontStyle.Regular),
                     new RectangleF(470 * s, centerY - 13 * s, 128 * s, 26 * s),
                     Theme.TextMid, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        private void DrawColor(Graphics g)
        {
            bool enabled = b.ColorButton.Enabled;
            bool hot = enabled && hover == El.Color;
            DrawPill(g, rColor, hot, pressed == El.Color);

            Color c = b.ColorButton.BackColor;
            float s = Theme.S;
            float dr = Theme.F(7.5f);
            RectangleF dot = new RectangleF(rColor.X + Theme.F(16) - dr, rColor.Y + rColor.Height / 2f - dr, dr * 2, dr * 2);
            Theme.Shadow(g, dot, dr, Theme.R(5), 40, Theme.R(1));
            using (SolidBrush br = new SolidBrush(c)) g.FillEllipse(br, dot);
            using (Pen ring = new Pen(Color.FromArgb(22, 0, 0, 0), Math.Max(1f, s))) g.DrawEllipse(ring, dot);

            string text = b.ColorButton.Text ?? string.Empty;
            DrawText(g, text, Theme.Font(11, FontStyle.Regular),
                     new RectangleF(rColor.X + Theme.F(32), rColor.Y, rColor.Width - Theme.F(40), rColor.Height),
                     enabled ? Theme.TextDark : Theme.TextMuted,
                     TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            if (text == "选择颜色")
            {
                string hex = string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
                DrawText(g, hex, Theme.Font(10.5f, FontStyle.Regular), rColorHex,
                         Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            }
        }

        private void DrawButton(Graphics g, RectangleF r, string text, El id, bool enabled, bool dark)
        {
            bool hot = enabled && hover == id;
            bool down = pressed == id;
            float rad = r.Height / 2f;
            Theme.Shadow(g, r, rad, Theme.R(14), dark ? 24 : 12, Theme.R(4));

            Color fill;
            if (dark) fill = down ? Color.FromArgb(18, 18, 22) : (hot ? Color.FromArgb(44, 44, 50) : Theme.Dark);
            else fill = down ? Theme.Pressed : (hot ? Theme.Hover : Color.White);
            if (!enabled) fill = Color.FromArgb(243, 244, 247);
            Theme.FillRound(g, r, rad, fill);

            Color fg = dark ? Color.White : (enabled ? Theme.TextDark : Theme.TextMuted);
            if (dark && !enabled) fg = Color.FromArgb(150, 153, 160);
            DrawText(g, text, Theme.Font(11, FontStyle.Regular), r, fg,
                     TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawStartup(Graphics g)
        {
            float s = Theme.S;
            bool on = b.AutoStart.Checked;
            RectangleF r = rToggle;
            float rad = r.Height / 2f;

            Theme.Shadow(g, r, rad, Theme.R(6), 22, Theme.R(2));
            Theme.FillRound(g, r, rad, on ? Theme.Dark : Color.White);

            float kr = r.Height / 2f - Theme.F(2.5f);
            float kx = on ? r.Right - r.Height / 2f : r.X + r.Height / 2f;
            RectangleF knob = new RectangleF(kx - kr, r.Y + r.Height / 2f - kr, kr * 2, kr * 2);
            Theme.Shadow(g, knob, kr, Theme.R(3), 28, Theme.R(1));
            using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, knob);

            DrawText(g, "开机", Theme.Font(11, FontStyle.Regular),
                     new RectangleF(160 * s, r.Y - 2 * s, 60 * s, r.Height + 4 * s),
                     Theme.TextLabel, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            DrawPill(g, rDelayPill, hover == El.Delay, false);
            DrawText(g, b.DelayBox.Text ?? string.Empty, Theme.Font(11, FontStyle.Regular),
                     new RectangleF(rDelayPill.X, rDelayPill.Y, rDelayPill.Width, rDelayPill.Height),
                     Theme.TextDark, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            DrawText(g, "秒后自动启动", Theme.Font(11, FontStyle.Regular),
                     new RectangleF(266 * s, r.Y - 2 * s, 170 * s, r.Height + 4 * s),
                     Theme.TextLabel, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            DrawButton(g, rRepair, "修复开机自启", El.Repair, true, false);
        }

        private void DrawOptionsCard(Graphics g)
        {
            float s = Theme.S;
            Theme.Shadow(g, rOptionsCard, 10 * s, Theme.R(14), 20, Theme.R(3));
            Theme.FillRound(g, rOptionsCard, 10 * s, Color.White);
            Theme.StrokeRound(g, rOptionsCard, 10 * s, Theme.Divider, Math.Max(1f, s));

            DrawOptionRow(g, rSmoothRow, "柔和启动", "接管时淡入，不黑闪",
                b.SmoothStartupItem.Checked, El.SmoothStartup);

            using (Pen pen = new Pen(Theme.Divider, Math.Max(1f, s)))
                g.DrawLine(pen, rOptionsCard.X + 12 * s, rLastFrameRow.Y,
                    rOptionsCard.Right - 12 * s, rLastFrameRow.Y);

            DrawOptionRow(g, rLastFrameRow, "续接上次", "重启后接回上次画面",
                b.LastFrameItem.Checked, El.LastFrame);
        }

        private void DrawOptionRow(Graphics g, RectangleF r, string title, string desc,
            bool on, El id)
        {
            float s = Theme.S;
            if (hover == id)
            {
                RectangleF hot = new RectangleF(r.X + 4 * s, r.Y + 2 * s,
                    r.Width - 8 * s, r.Height - 4 * s);
                Theme.FillRound(g, hot, 8 * s, Color.FromArgb(247, 248, 250));
            }

            DrawText(g, title, Theme.Font(10.5f, FontStyle.Bold),
                new RectangleF(r.X + 14 * s, r.Y + 3 * s, 108 * s, 18 * s),
                Theme.TextDark, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            DrawText(g, desc, Theme.Font(9.5f, FontStyle.Regular),
                new RectangleF(r.X + 14 * s, r.Y + 21 * s, 250 * s, 16 * s),
                Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            float switchW = 44 * s;
            float switchH = 22 * s;
            RectangleF track = new RectangleF(r.Right - 16 * s - switchW,
                r.Y + (r.Height - switchH) / 2f, switchW, switchH);

            DrawText(g, on ? "已开启" : "已关闭", Theme.Font(9.5f, FontStyle.Regular),
                new RectangleF(track.X - 64 * s, r.Y, 58 * s, r.Height),
                on ? Color.FromArgb(40, 170, 105) : Theme.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

            DrawSwitch(g, track, on);
        }

        private void DrawSwitch(Graphics g, RectangleF r, bool on)
        {
            float s = Theme.S;
            float rad = r.Height / 2f;
            Color track = on ? Color.FromArgb(45, 190, 122) : Color.FromArgb(228, 231, 236);
            Color border = on ? Color.FromArgb(38, 168, 106) : Color.FromArgb(215, 219, 226);
            Theme.FillRound(g, r, rad, track);
            Theme.StrokeRound(g, r, rad, border, Math.Max(1f, s));

            float kr = r.Height / 2f - Theme.F(3);
            float kx = on ? r.Right - r.Height / 2f : r.X + r.Height / 2f;
            RectangleF knob = new RectangleF(kx - kr, r.Y + r.Height / 2f - kr, kr * 2, kr * 2);
            Theme.Shadow(g, knob, kr, Theme.R(4), 26, Theme.R(1));
            using (SolidBrush kb = new SolidBrush(Color.White)) g.FillEllipse(kb, knob);
        }

        private void ShowToast(string text)
        {
            toastText = text;
            toastUntil = DateTime.Now.AddSeconds(1.8);
            toastTimer.Stop();
            toastTimer.Start();
            Invalidate();
        }

        private void DrawToast(Graphics g)
        {
            if (string.IsNullOrEmpty(toastText) || DateTime.Now >= toastUntil) return;

            float s = Theme.S;
            Theme.Shadow(g, rToast, rToast.Height / 2f, Theme.R(12), 28, Theme.R(3));
            Theme.FillRound(g, rToast, rToast.Height / 2f, Color.White);
            Theme.StrokeRound(g, rToast, rToast.Height / 2f,
                Color.FromArgb(205, 233, 218), Math.Max(1f, s));

            float d = 18 * s;
            RectangleF circle = new RectangleF(rToast.X + 6 * s,
                rToast.Y + (rToast.Height - d) / 2f, d, d);
            Theme.FillRound(g, circle, d / 2f, Color.FromArgb(45, 190, 122));

            using (Pen pen = new Pen(Color.White, Math.Max(1.2f, Theme.F(1.6f))))
            using (GraphicsPath path = new GraphicsPath())
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                float cx = circle.X + circle.Width / 2f;
                float cy = circle.Y + circle.Height / 2f;
                path.AddLine(cx - circle.Width * 0.24f, cy,
                    cx - circle.Width * 0.04f, cy + circle.Height * 0.18f);
                path.AddLine(cx - circle.Width * 0.04f, cy + circle.Height * 0.18f,
                    cx + circle.Width * 0.26f, cy - circle.Height * 0.18f);
                g.DrawPath(pen, path);
            }

            DrawText(g, toastText, Theme.Font(10.5f, FontStyle.Regular),
                new RectangleF(circle.Right + 6 * s, rToast.Y,
                    rToast.Width - circle.Width - 18 * s, rToast.Height),
                Theme.TextDark, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        private static void DrawText(Graphics g, string text, Font f, RectangleF r, Color c, TextFormatFlags flags)
        {
            Theme.DrawText(g, text, f, r, c, flags);
        }

        // ---------------------------------------------------------------- interaction

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (draggingSlider)
            {
                SetSliderFromPoint(activeSlider, e.X);
                return;
            }
            El el = HitTest(e.Location);
            if (el != hover)
            {
                hover = el;
                Cursor = el != El.None ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            ComputeLayout();
            El el = HitTest(e.Location);

            if (el == El.None)
            {
                if (e.Y < Theme.F(TitleH) && e.X < Width - Theme.F(96))
                {
                    Native.DragWindow(FindForm());
                    return;
                }
                b.Call("CommitAutoStartDelayInput");
                return;
            }

            pressed = el;
            if (el == El.Bright || el == El.Fps || el == El.Speed)
            {
                draggingSlider = true;
                activeSlider = el;
                Capture = true;
                SetSliderFromPoint(el, e.X);
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            bool wasSlider = draggingSlider;
            draggingSlider = false;
            activeSlider = El.None;
            Capture = false;

            El el = HitTest(e.Location);
            El down = pressed;
            pressed = El.None;
            Invalidate();

            if (wasSlider || down == El.None) return;
            if (el != down) return;
            Activate(down);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!draggingSlider && hover != El.None)
            {
                hover = El.None;
                Invalidate();
            }
        }

        private void RepairAutoStart()
        {
            int delay = 30;
            try
            {
                int parsed;
                if (int.TryParse((b.DelayBox.Text ?? string.Empty).Trim(), out parsed)) delay = parsed;
            }
            catch { }

            Cursor = Cursors.WaitCursor;
            string error = string.Empty;
            bool ok = false;
            try
            {
                ok = Program.RepairAutoStart(delay, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
            finally
            {
                Cursor = Cursors.Default;
            }

            if (ok)
            {
                if (!b.AutoStart.Checked) b.AutoStart.Checked = true;
                MessageBox.Show("开机自启已重新注册到当前程序，延迟 " + delay + " 秒。",
                    "键盘灯效", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            else
            {
                MessageBox.Show("修复开机自启失败：" +
                    (string.IsNullOrEmpty(error) ? "未知错误" : error),
                    "键盘灯效", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void Activate(El el)
        {
            if (IsDisposed || Disposing) return;
            Form form = FindForm();
            switch (el)
            {
                case El.Min:
                    if (form != null) form.WindowState = FormWindowState.Minimized;
                    break;
                case El.Hide:
                    if (form != null) { form.Hide(); b.Call("BeginTrayIconRecovery"); }
                    break;
                case El.Close:
                    if (form != null) form.Close();
                    break;
                case El.Mode:
                    OpenPopup(b.Mode, rMode);
                    break;
                case El.Dir:
                    OpenPopup(b.Direction, rDir);
                    break;
                case El.Color:
                    if (b.ColorButton.Enabled) b.ChooseColor();
                    break;
                case El.Sleep:
                    OpenPopup(b.Sleep, rSleep);
                    break;
                case El.Takeover:
                    OpenPopup(b.Takeover, rTake);
                    break;
                case El.Isolate:
                    if (b.IsolateButton.Enabled) b.Call("ConnectDevice", true);
                    break;
                case El.Restore:
                    if (b.RestoreButton.Enabled) b.Call("RestoreOfficialKeyboard");
                    break;
                case El.Toggle:
                    b.AutoStart.Checked = !b.AutoStart.Checked;
                    break;
                case El.Repair:
                    RepairAutoStart();
                    break;
                case El.SmoothStartup:
                {
                    bool wasOn = b.SmoothStartupItem.Checked;
                    b.SmoothStartupItem.Checked = !wasOn;
                    bool nowOn = b.SmoothStartupItem.Checked;
                    Invalidate();
                    if (!wasOn && nowOn) ShowToast("柔和启动 开启成功");
                    break;
                }
                case El.LastFrame:
                {
                    bool wasOn = b.LastFrameItem.Checked;
                    b.LastFrameItem.Checked = !wasOn;
                    bool nowOn = b.LastFrameItem.Checked;
                    Invalidate();
                    if (!wasOn && nowOn) ShowToast("续接上次 开启成功");
                    break;
                }
                case El.Start:
                    if (b.StartButton.Enabled) b.Call("StartEffect");
                    break;
                case El.Stop:
                    if (b.StopButton.Enabled) b.Call("StopEffect");
                    break;
                case El.Diag:
                    b.Call("CopyDiagnostics");
                    break;
            }
        }

        private void OpenPopup(ComboBox box, RectangleF anchor)
        {
            if (box.Items.Count == 0 || !box.Enabled) return;
            if (popup != null && !popup.IsDisposed) { popup.Close(); popup = null; }

            string[] items = b.Items(box);
            int width = Theme.R(anchor.Width);
            PopupForm p = new PopupForm(items, box.SelectedIndex, width);
            p.Picked += delegate(int index)
            {
                if (index >= 0 && index < box.Items.Count) box.SelectedIndex = index;
            };
            Point pt = PointToScreen(new Point((int)anchor.X, (int)(anchor.Bottom + Theme.F(6))));
            popup = p;
            p.ShowAt(this, pt);
            p.FormClosed += delegate { if (popup == p) popup = null; };
        }

        private void SetSliderFromPoint(El el, int x)
        {
            RectangleF rail;
            TrackBar bar;
            if (el == El.Bright) { rail = rBrightRail; bar = b.Bright; }
            else if (el == El.Fps) { rail = rFpsRail; bar = b.Fps; }
            else { rail = rSpeedRail; bar = b.Speed; }

            float t = (x - rail.X) / Math.Max(1f, rail.Width);
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            int val = bar.Minimum + (int)Math.Round(t * (bar.Maximum - bar.Minimum));
            if (val != bar.Value) bar.Value = val;
        }

        public void RefreshFromBase()
        {
            if (IsDisposed || Disposing) return;
            Form form = FindForm();
            if (form != null && !form.IsDisposed && !form.Disposing)
            {
                int want = DesiredHeight;
                if (form.ClientSize.Height != want)
                    form.ClientSize = new Size(form.ClientSize.Width, want);
            }
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && toastTimer != null)
            {
                toastTimer.Stop();
                toastTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            LayoutDelayBox();
            Invalidate();
        }

        public void LayoutDelayBox()
        {
            TextBox box = b.DelayBox;
            if (box.Parent != this) return;
            ComputeLayout();
            int bh = Math.Max(Theme.R(18), box.PreferredHeight);
            int y = (int)Math.Round(rDelayPill.Y + (rDelayPill.Height - bh) / 2f);
            box.Bounds = new Rectangle((int)Math.Round(rDelayPill.X + Theme.F(10)), y,
                                       (int)Math.Round(rDelayPill.Width - Theme.F(20)), bh);
        }
    }
}
