using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KbSkin
{
    internal static class Native
    {
        [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        public static extern uint TimeBeginPeriod(uint period);

        [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        public static extern uint TimeEndPeriod(uint period);

        [DllImport("user32.dll")]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        private const int WM_NCLBUTTONDOWN = 0xA1;
        private const int HTCAPTION = 2;

        public static void DragWindow(Form form)
        {
            if (form == null || !form.IsHandleCreated) return;
            ReleaseCapture();
            SendMessage(form.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }

        private static Size lastSize;
        private static bool applying;

        public static void RoundCorners(Form form)
        {
            if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
            if (applying) return;
            if (form.Size == lastSize && form.Region != null) return;

            applying = true;
            try
            {
                lastSize = form.Size;
                float radius = Theme.F(14);
                using (GraphicsPath path = Theme.Round(new RectangleF(0, 0, form.Width, form.Height), radius))
                    form.Region = new Region(path);

                try
                {
                    int pref = 2; // DWMWCP_ROUND
                    DwmSetWindowAttribute(form.Handle, 33, ref pref, 4);
                }
                catch { }
            }
            finally
            {
                applying = false;
            }
        }
    }
}
