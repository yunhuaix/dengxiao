using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace KbSkin
{
    internal sealed class Host
    {
        public readonly Form Form;
        public readonly BaseForm Base;
        public readonly SkinView View;
        private bool adjusting;
        private readonly bool startHidden;

        public Host(bool startHidden)
        {
            Base = new BaseForm(startHidden);
            Form = Base.Form;
            Theme.S = ComputeScale();

            Form.SuspendLayout();
            Form.AutoScaleMode = AutoScaleMode.None;
            Form.MinimumSize = Size.Empty;
            Form.FormBorderStyle = FormBorderStyle.None;
            Form.MaximizeBox = false;
            Form.MinimizeBox = false;
            Form.ShowIcon = false;
            Form.StartPosition = FormStartPosition.CenterScreen;
            Form.BackColor = Theme.Bg;
            Form.Text = "键盘灯效控制 1.0.2.5";
            this.startHidden = startHidden;
            if (startHidden)
            {
                // 开机自启：把窗口放到屏幕外，既不闪窗也不会透明；托盘唤起时再挪回来
                Form.StartPosition = FormStartPosition.Manual;
                Form.Location = new Point(-20000, -20000);
                Form.ShowInTaskbar = false;
            }

            View = new SkinView(Base);
            Form.Controls.Add(View);
            View.Dock = DockStyle.Fill;

            foreach (Control c in Form.Controls)
            {
                if (c != View) c.Visible = false;
            }

            View.Controls.Add(Base.DelayBox);
            StyleDelayBox();

            Hook();
            Form.ClientSize = new Size(Theme.R(Theme.DesignWidth), View.DesiredHeight);
            Form.ResumeLayout(true);
            View.LayoutDelayBox();
            Native.RoundCorners(Form);
            Form.Shown += delegate
            {
                Native.RoundCorners(Form);
                View.LayoutDelayBox();
                // 开机自启时窗口在屏幕外，内核会把它收进托盘；这里不需要额外处理
            };

            try
            {
                NotifyIcon tr = Base.Tray;
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kbskin-tray.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " tray=" + (tr == null ? "null" : "ok") + "\r\n");
                if (tr != null) tr.Text = "键盘灯效控制 1.0.2.5";
            }
            catch (Exception ex)
            {
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kbskin-tray.log"),
                    DateTime.Now.ToString("HH:mm:ss.fff") + " tray-error=" + ex.Message + "\r\n");
            }

            // 托盘单击/双击都强制把窗口叫出来（不依赖内核内部状态）
            try
            {
                Base.Tray.MouseClick += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) ShowFromTray();
                };
                Base.Tray.DoubleClick += delegate { ShowFromTray(); };
            }
            catch { }
        }

        /// <summary>Bring the already running instance back to the foreground.</summary>
        public void ShowFromTray()
        {
            if (Form == null || Form.IsDisposed) return;
            try { System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kbskin-tray.log"),
                DateTime.Now.ToString("HH:mm:ss.fff") + " show requested\r\n"); } catch { }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Form.StartPosition = FormStartPosition.Manual;
            Form.Location = new Point(wa.Left + (wa.Width - Form.Width) / 2, wa.Top + (wa.Height - Form.Height) / 2);
            Form.ShowInTaskbar = true;
            try { Base.Call("ShowFromTray"); } catch { }
            if (!Form.Visible)
            {
                try { Form.Show(); } catch { }
            }
            if (Form.WindowState == FormWindowState.Minimized) Form.WindowState = FormWindowState.Normal;
            try { Form.Activate(); Form.BringToFront(); } catch { }
        }

        private void StyleDelayBox()
        {
            TextBox box = Base.DelayBox;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Color.White;
            box.ForeColor = Theme.TextDark;
            box.Font = Theme.Font(11, FontStyle.Regular);
            box.TextAlign = HorizontalAlignment.Center;
            box.TabStop = false;
        }

        private void Hook()
        {
            HookControl(Base.Status);
            HookControl(Base.Mode);
            HookControl(Base.Direction);
            HookControl(Base.Bright);
            HookControl(Base.Fps);
            HookControl(Base.Speed);
            HookControl(Base.SpeedCaption);
            HookControl(Base.BrightText);
            HookControl(Base.FpsText);
            HookControl(Base.SpeedText);
            HookControl(Base.ColorButton);
            HookControl(Base.StartButton);
            HookControl(Base.StopButton);
            HookControl(Base.IsolateButton);
            HookControl(Base.RestoreButton);
            HookControl(Base.Sleep);
            HookControl(Base.Takeover);
            HookControl(Base.AutoStart);
            HookControl(Base.DelayBox);

            Base.Mode.SelectedIndexChanged += OnChange;
            Base.Direction.SelectedIndexChanged += OnChange;
            Base.Sleep.SelectedIndexChanged += OnChange;
            Base.Takeover.SelectedIndexChanged += OnChange;
            Base.Bright.ValueChanged += OnChange;
            Base.Fps.ValueChanged += OnChange;
            Base.Speed.ValueChanged += OnChange;
            Base.AutoStart.CheckedChanged += OnChange;

            Form.Resize += delegate { View.LayoutDelayBox(); Native.RoundCorners(Form); };
        }

        private void HookControl(Control c)
        {
            c.TextChanged += OnChange;
            c.EnabledChanged += OnChange;
            c.VisibleChanged += OnChange;
            c.BackColorChanged += OnChange;
            c.ForeColorChanged += OnChange;
        }

        private void OnChange(object sender, EventArgs e)
        {
            if (adjusting || View.IsDisposed) return;
            View.RefreshFromBase();
        }

        private static float ComputeScale()
        {
            float s;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) s = g.DpiX / 96f;
            if (s < 0.6f || s > 4f) s = 1f;
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            if (Theme.DesignHeight * s > wa.Height - 16)
                s = (wa.Height - 16) / Theme.DesignHeight;
            if (Theme.DesignWidth * s > wa.Width - 16)
                s = Math.Min(s, (wa.Width - 16) / Theme.DesignWidth);
            return s;
        }

        public void SaveShot(string path)
        {
            adjusting = true;
            try
            {
                IntPtr h = Form.Handle;
                Form.PerformLayout();
                View.CreateControl();
                View.PerformLayout();
                View.LayoutDelayBox();
                using (Bitmap bmp = new Bitmap(View.Width, View.Height))
                {
                    View.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                    bmp.Save(path, ImageFormat.Png);
                }
            }
            finally
            {
                adjusting = false;
            }
        }
    }
}
