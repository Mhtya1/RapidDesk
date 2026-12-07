using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RapidDesk {
    // Code-drawn Luo Xiaohei cat-form run cycle; no GIF decoder, webview or assets.
    // Layered alpha window is click-through and never activates or takes focus.
    internal sealed class RunningCat : Form {
        [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; public NativePoint(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] private struct NativeSize { public int Width, Height; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Blend { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll", SetLastError = true)] private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dst, ref NativePoint pos, ref NativeSize size, IntPtr src, ref NativePoint origin, int color, ref Blend blend, int flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
        private readonly IntPtr[] frames = new IntPtr[24];
        private readonly Timer timer;
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Rectangle track;
        private readonly float scale;
        private IntPtr memory;
        private bool released;
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000; return p; }
        }
        internal RunningCat(Rectangle area, float dpiScale) {
            track = area; scale = Math.Max(1F, Math.Min(2.5F, dpiScale));
            FormBorderStyle = FormBorderStyle.None; AutoScaleMode = AutoScaleMode.None;
            StartPosition = FormStartPosition.Manual; ShowInTaskbar = false; TopMost = true; Text = "RapidDesk · 罗小黑识别动画";
            ClientSize = new Size((int)(160 * scale), (int)(148 * scale));
            memory = CreateCompatibleDC(IntPtr.Zero);
            if (memory == IntPtr.Zero) throw new InvalidOperationException("无法创建动画绘图上下文。");
            try {
                for (int i = 0; i < frames.Length; i++) using (Bitmap bitmap = RenderFrame(i % 12, i >= 12, scale)) frames[i] = bitmap.GetHbitmap(Color.FromArgb(0));
            } catch { Dispose(); throw; }
            timer = new Timer { Interval = 8 }; timer.Tick += delegate { try { Present(); } catch { Dispose(); } };
        }
        internal void StartRunning() { clock.Restart(); Present(); Show(); timer.Start(); }
        private void Present() {
            if (released) return;
            double seconds = clock.Elapsed.TotalSeconds;
            int span = Math.Max(0, track.Width - Width - (int)(48 * scale));
            double distance = seconds * 155 * scale;
            double position = span == 0 ? 0 : distance % (span * 2);
            bool left = span > 0 && position > span;
            if (left) position = span * 2 - position;
            var target = new NativePoint(track.Left + (int)(24 * scale + position), track.Bottom - Height - (int)(18 * scale));
            var size = new NativeSize { Width = Width, Height = Height }; var origin = new NativePoint(0, 0);
            var blend = new Blend { Alpha = 255, Format = 1 };
            int frame = (int)(seconds * 24) % 12 + (left ? 12 : 0);
            IntPtr old = SelectObject(memory, frames[frame]);
            try { if (!UpdateLayeredWindow(Handle, IntPtr.Zero, ref target, ref size, memory, ref origin, 0, ref blend, 2)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); }
            finally { SelectObject(memory, old); }
        }
        internal static Bitmap RenderFrame(int index, bool left, float factor) {
            var bitmap = new Bitmap((int)(160 * factor), (int)(148 * factor), PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bitmap)) {
                g.ScaleTransform(factor, factor); g.SmoothingMode = SmoothingMode.AntiAlias;
                double phase = index * Math.PI * 2 / 12; float bounce = (float)(Math.Cos(phase * 2) * 2.5);
                using (var shadow = new SolidBrush(Color.FromArgb(38, 20, 25, 30))) g.FillEllipse(shadow, 34, 112, 98, 8);
                if (left) { g.TranslateTransform(160, 0); g.ScaleTransform(-1, 1); }
                g.TranslateTransform(0, bounce);
                Color black = Color.FromArgb(25, 28, 34), edge = Color.FromArgb(7, 10, 14);
                // Tail curls upward behind the running body.
                using (var tail = new Pen(black, 12) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                    g.DrawBezier(tail, 51, 88, 12, 88, 15, 45 + (float)Math.Sin(phase) * 6, 33, 59);
                }
                // Alternating pairs of feet give the run cycle visible extension.
                for (int leg = 0; leg < 4; leg++) {
                    float root = leg < 2 ? 56 : 96; double swing = phase + (leg % 2 == 0 ? 0 : Math.PI) + (leg < 2 ? 0 : Math.PI);
                    float tip = root + (float)Math.Sin(swing) * 20, y = 110 - Math.Max(0, (float)Math.Cos(swing)) * 12;
                    using (var foot = new Pen(leg % 2 == 0 ? Color.FromArgb(55, 59, 65) : black, 12) { StartCap = LineCap.Round, EndCap = LineCap.Round }) {
                        g.DrawBezier(foot, root, 86, root - 5, 96, tip - 6, y, tip, y);
                    }
                }
                using (var body = new SolidBrush(black)) using (var outline = new Pen(edge, 1.5F)) {
                    g.FillEllipse(body, 40, 65, 72, 39); g.DrawArc(outline, 40, 65, 72, 39, 185, 165);
                    using (var head = new GraphicsPath()) {
                        head.AddBezier(63, 47, 57, 36, 60, 17, 63, 12);
                        head.AddLine(63, 12, 87, 29);
                        head.AddBezier(87, 29, 100, 25, 110, 27, 116, 29);
                        head.AddLine(116, 29, 135, 13);
                        head.AddBezier(135, 13, 139, 30, 138, 41, 135, 48);
                        head.AddBezier(135, 48, 148, 89, 112, 98, 87, 87);
                        head.AddBezier(87, 87, 66, 85, 58, 70, 63, 47); head.CloseFigure();
                        g.FillPath(body, head); g.DrawPath(outline, head);
                    }
                    using (var ear = new SolidBrush(Color.FromArgb(74, 81, 85))) {
                        g.FillPolygon(ear, new PointF[] { new PointF(66, 24), new PointF(68, 42), new PointF(80, 34) });
                        g.FillPolygon(ear, new PointF[] { new PointF(131, 24), new PointF(120, 35), new PointF(132, 42) });
                    }
                }
                // Oversized pale green eyes, tiny nose and cheek tufts.
                using (var eye = new SolidBrush(Color.FromArgb(212, 239, 191))) {
                    g.FillEllipse(eye, 74, 47, 25, 29); g.FillEllipse(eye, 108, 46, 25, 29);
                }
                using (var iris = new SolidBrush(Color.FromArgb(75, 157, 92))) { g.FillEllipse(iris, 85, 51, 12, 21); g.FillEllipse(iris, 119, 50, 12, 21); }
                using (var pupil = new SolidBrush(edge)) { g.FillEllipse(pupil, 90, 53, 5, 17); g.FillEllipse(pupil, 124, 52, 5, 17); }
                g.FillEllipse(Brushes.White, 88, 51, 4, 5); g.FillEllipse(Brushes.White, 122, 50, 4, 5);
                using (var face = new Pen(Color.FromArgb(191, 204, 211), 1.4F)) {
                    g.DrawLine(face, 103, 76, 106, 77); g.DrawArc(face, 99, 77, 6, 5, 5, 165); g.DrawArc(face, 105, 77, 6, 5, 10, 165);
                }
                g.ResetTransform(); g.ScaleTransform(factor, factor);
                using (var pill = new SolidBrush(Color.FromArgb(225, 245, 247, 249))) g.FillRectangle(pill, 29, 126, 108, 20);
                using (var font = new Font("Microsoft YaHei UI", 11, FontStyle.Regular, GraphicsUnit.Pixel)) using (var ink = new SolidBrush(Color.FromArgb(45, 55, 66))) {
                    g.DrawString("识别 · 自动复制", font, ink, 36, 128);
                }
            }
            return bitmap;
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x84) { m.Result = new IntPtr(-1); return; }
            if (m.Msg == 0x21) { m.Result = new IntPtr(3); return; }
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing) {
            if (!released) {
                released = true; if (timer != null) timer.Dispose();
                foreach (IntPtr frame in frames) if (frame != IntPtr.Zero) DeleteObject(frame);
                if (memory != IntPtr.Zero) { DeleteDC(memory); memory = IntPtr.Zero; }
            }
            base.Dispose(disposing);
        }
    }
}
