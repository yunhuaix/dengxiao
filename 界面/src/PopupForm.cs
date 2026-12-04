using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace KbSkin
{
    internal sealed class PopupForm : Form
    {
        private readonly string[] items;
        private readonly int selected;
        private readonly float itemH;
        private readonly float pad;
        private readonly float radius;
        private int hover = -1;

        public event Action<int> Picked;

        public PopupForm(string[] items, int selectedIndex, int width)
        {
            this.items = items;
            this.selected = selectedIndex;
            itemH = Theme.F(31);
            pad = Theme.F(8);
            radius = Theme.F(12);

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            KeyPreview = true;
            BackColor = Color.White;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            int h = (int)Math.Round(pad * 2 + itemH * items.Length);
            ClientSize = new Size(width, h);
            using (GraphicsPath p = Theme.Round(new RectangleF(0, 0, width, h), radius))
                Region = new Region(p);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        public void ShowAt(IWin32Window owner, Point screen)
        {
            Screen sc = Screen.FromPoint(screen);
            Rectangle wa = sc.WorkingArea;
            int x = screen.X;
            int y = screen.Y;
            if (x + Width > wa.Right) x = wa.Right - Width;
            if (x < wa.Left) x = wa.Left;
            if (y + Height > wa.Bottom)
                y = screen.Y - Height - Theme.R(52);
            if (y < wa.Top) y = wa.Top;
            Location = new Point(x, y);
            Show(owner);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.White);
            Theme.StrokeRound(g, new RectangleF(0.5f, 0.5f, ClientSize.Width - 1f, ClientSize.Height - 1f),
                              radius, Theme.Divider, 1f);

            for (int i = 0; i < items.Length; i++)
            {
                RectangleF r = new RectangleF(pad, pad + itemH * i, ClientSize.Width - pad * 2, itemH);
                if (i == hover)
                {
                    Theme.FillRound(g, r, Theme.F(9), Color.FromArgb(243, 245, 248));
                }
                Color fg = i == selected ? Theme.TextDark : Theme.TextMid;
                Theme.DrawText(g, items[i], Theme.Font(11, FontStyle.Regular),
                    new RectangleF(r.X + Theme.F(14), r.Y, r.Width - Theme.F(40), r.Height),
                    fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

                if (i == selected)
                {
                    float dr = Theme.F(3.2f);
                    using (SolidBrush br = new SolidBrush(Theme.Accent))
                        g.FillEllipse(br, r.Right - Theme.F(18) - dr, r.Y + r.Height / 2f - dr, dr * 2, dr * 2);
                }
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexAt(e.Y);
            if (idx != hover)
            {
                hover = idx;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = IndexAt(e.Y);
            if (idx >= 0) Pick(idx);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            if (e.KeyCode == Keys.Down) { hover = Math.Min(items.Length - 1, hover + 1); Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { hover = Math.Max(0, hover - 1); Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter && hover >= 0) { Pick(hover); e.Handled = true; }
        }

        private int IndexAt(int y)
        {
            int idx = (int)((y - pad) / itemH);
            if (idx < 0 || idx >= items.Length) return -1;
            return idx;
        }

        private void Pick(int index)
        {
            try
            {
                if (Picked != null) Picked(index);
            }
            finally
            {
                if (!IsDisposed) Close();
            }
        }
    }
}
