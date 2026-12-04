using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace KbSkin
{
    internal static class Theme
    {
        public static float S = 1f;

        public static readonly Color Bg = Color.FromArgb(238, 240, 243);
        public static readonly Color Divider = Color.FromArgb(229, 232, 236);
        public static readonly Color TextDark = Color.FromArgb(36, 39, 44);
        public static readonly Color TextLabel = Color.FromArgb(58, 62, 68);
        public static readonly Color TextMid = Color.FromArgb(99, 104, 112);
        public static readonly Color TextMuted = Color.FromArgb(160, 166, 175);
        public static readonly Color Accent = Color.FromArgb(10, 124, 255);
        public static readonly Color Dark = Color.FromArgb(34, 34, 39);
        public static readonly Color Tick = Color.FromArgb(214, 218, 224);
        public static readonly Color Chevron = Color.FromArgb(104, 109, 117);
        public static readonly Color Hover = Color.FromArgb(247, 248, 250);
        public static readonly Color Pressed = Color.FromArgb(240, 242, 245);

        public const float DesignWidth = 620f;
        public const float DesignHeight = 828f;

        public static float F(float design) { return design * S; }
        public static int R(float design) { return (int)Math.Round(design * S); }

        private static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();

        public static Font Font(float designPx, FontStyle style)
        {
            string key = designPx.ToString("0.0") + "|" + (int)style;
            Font f;
            if (Fonts.TryGetValue(key, out f)) return f;
            f = new Font("Microsoft YaHei UI", designPx * S, style, GraphicsUnit.Pixel);
            Fonts[key] = f;
            return f;
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
            if (d <= 0.2f)
            {
                p.AddRectangle(r);
                return p;
            }
            p.AddArc(r.X, r.Y, d, d, 180f, 90f);
            p.AddArc(r.Right - d, r.Y, d, d, 270f, 90f);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0f, 90f);
            p.AddArc(r.X, r.Bottom - d, d, d, 90f, 90f);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color c)
        {
            using (GraphicsPath p = Round(r, radius))
            using (SolidBrush b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        public static void StrokeRound(Graphics g, RectangleF r, float radius, Color c, float width)
        {
            using (GraphicsPath p = Round(r, radius))
            using (Pen pen = new Pen(c, width))
                g.DrawPath(pen, p);
        }

        private static readonly Dictionary<string, Bitmap> Shadows = new Dictionary<string, Bitmap>();

        public static void Shadow(Graphics g, RectangleF r, float radius, int blur, int alpha, int dy)
        {
            if (blur <= 0 || alpha <= 0) return;
            int w = (int)Math.Ceiling(r.Width);
            int h = (int)Math.Ceiling(r.Height);
            if (w < 2 || h < 2) return;
            string key = w + "x" + h + "|" + (int)radius + "|" + blur + "|" + alpha;
            Bitmap bmp;
            if (!Shadows.TryGetValue(key, out bmp))
            {
                bmp = BuildShadow(w, h, radius, blur, alpha);
                Shadows[key] = bmp;
            }
            g.DrawImage(bmp, r.X - blur, r.Y - blur + dy, bmp.Width, bmp.Height);
        }

        private static Bitmap BuildShadow(int w, int h, float radius, int blur, int alpha)
        {
            int W = w + blur * 2;
            int H = h + blur * 2;
            Bitmap bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = Round(new RectangleF(blur, blur, w, h), radius))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, 0, 0, 0)))
                    g.FillPath(b, p);
            }
            BlurAlpha(bmp, Math.Max(1, blur / 2), 3);
            return bmp;
        }

        private static void BlurAlpha(Bitmap bmp, int radius, int passes)
        {
            int W = bmp.Width;
            int H = bmp.Height;
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                int stride = bd.Stride;
                byte[] buf = new byte[stride * H];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                int[] a = new int[W * H];
                for (int y = 0; y < H; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < W; x++)
                        a[y * W + x] = buf[row + x * 4 + 3];
                }
                int[] tmp = new int[W * H];
                int[] pre = new int[Math.Max(W, H) + 1];
                for (int pass = 0; pass < passes; pass++)
                {
                    for (int y = 0; y < H; y++)
                    {
                        int row = y * W;
                        pre[0] = 0;
                        for (int x = 0; x < W; x++) pre[x + 1] = pre[x] + a[row + x];
                        for (int x = 0; x < W; x++)
                        {
                            int lo = x - radius; if (lo < 0) lo = 0;
                            int hi = x + radius; if (hi > W - 1) hi = W - 1;
                            tmp[row + x] = (pre[hi + 1] - pre[lo]) / (hi - lo + 1);
                        }
                    }
                    for (int x = 0; x < W; x++)
                    {
                        pre[0] = 0;
                        for (int y = 0; y < H; y++) pre[y + 1] = pre[y] + tmp[y * W + x];
                        for (int y = 0; y < H; y++)
                        {
                            int lo = y - radius; if (lo < 0) lo = 0;
                            int hi = y + radius; if (hi > H - 1) hi = H - 1;
                            a[y * W + x] = (pre[hi + 1] - pre[lo]) / (hi - lo + 1);
                        }
                    }
                }
                for (int y = 0; y < H; y++)
                {
                    int row = y * stride;
                    for (int x = 0; x < W; x++)
                    {
                        buf[row + x * 4 + 3] = (byte)a[y * W + x];
                        buf[row + x * 4 + 0] = 0;
                        buf[row + x * 4 + 1] = 0;
                        buf[row + x * 4 + 2] = 0;
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
        }

        public const TextFormatFlags Base =
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis;

        public static void DrawText(Graphics g, string text, Font f, RectangleF r, Color c, TextFormatFlags extra)
        {
            TextRenderer.DrawText(g, text, f, Rectangle.Round(r), c, Base | extra);
        }

        public static void DrawTextLeft(Graphics g, string text, Font f, RectangleF r, Color c)
        {
            DrawText(g, text, f, r, c, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        public static void DrawTextRight(Graphics g, string text, Font f, RectangleF r, Color c)
        {
            DrawText(g, text, f, r, c, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        public static void DrawTextCenter(Graphics g, string text, Font f, RectangleF r, Color c)
        {
            DrawText(g, text, f, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        public static void ChevronDown(Graphics g, float cx, float cy, float size, Color c)
        {
            using (Pen pen = new Pen(c, Math.Max(1.3f, F(2f))))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float h = size * 0.55f;
                g.DrawLines(pen, new PointF[]
                {
                    new PointF(cx - size / 2f, cy - h / 2f),
                    new PointF(cx, cy + h / 2f),
                    new PointF(cx + size / 2f, cy - h / 2f)
                });
            }
        }
    }
}
