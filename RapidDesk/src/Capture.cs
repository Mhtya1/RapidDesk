using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RapidDesk {
    internal static class Native {
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr handle);
        [DllImport("user32.dll")] internal static extern bool BringWindowToTop(IntPtr handle);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr handle, int command);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(IntPtr handle, int index);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] internal static extern IntPtr GetAncestor(IntPtr handle, uint flags);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr handle, int attribute, out int value, int size);
        internal static bool IsCloaked(IntPtr handle) {
            try { int value; return DwmGetWindowAttribute(handle, 14, out value, sizeof(int)) == 0 && value != 0; }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
        }
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern uint GetClipboardSequenceNumber();
        [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput { internal ushort Key, Scan; internal uint Flags, Time; internal UIntPtr Extra; }
        [StructLayout(LayoutKind.Explicit, Size = 32)] private struct InputData { [FieldOffset(0)] internal KeyboardInput Keyboard; }
        [StructLayout(LayoutKind.Sequential)] private struct Input { internal uint Type; internal InputData Data; }
        [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
        internal static bool ModifiersReleased() {
            foreach (int key in new int[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }) if ((GetAsyncKeyState(key) & 0x8000) != 0) return false;
            return true;
        }
        internal static bool CopySelection() {
            var inputs = new Input[4];
            ushort[] keys = { 0x11, 0x43, 0x43, 0x11 };
            for (int i = 0; i < inputs.Length; i++) inputs[i] = new Input { Type = 1, Data = new InputData { Keyboard = new KeyboardInput { Key = keys[i], Flags = i < 2 ? 0u : 2u } } };
            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Input)));
            if (sent != inputs.Length) {
                var release = new Input[] { inputs[2], inputs[3] };
                SendInput((uint)release.Length, release, Marshal.SizeOf(typeof(Input)));
                return false;
            }
            return true;
        }
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
        [DllImport("shcore.dll")] private static extern int SetProcessDpiAwareness(int value);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        internal static void Dpi() {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch { }
            try { if (SetProcessDpiAwareness(2) == 0) return; } catch { }
            try { SetProcessDPIAware(); } catch { }
        }
        internal static bool Register(IntPtr handle, int id, string chord) {
            uint modifiers; Keys key;
            if (!Hotkeys.TryParse(chord, out modifiers, out key)) return false;
            if (key == Keys.None) return true;
            return RegisterHotKey(handle, id, modifiers | 0x4000, (uint)key);
        }
    }
    public class CaptureForm : Form {
        private readonly Bitmap desktop;
        private readonly Bitmap dimmed;
        private readonly Timer frameTimer;
        private Point anchor;
        private Point pointer;
        private Rectangle selection;
        private Rectangle paintedSelection, paintedHint;
        private bool paintedDragging;
        private bool pendingFrame;
        private bool dragging;
        public Bitmap Result;
        public CaptureForm(Bitmap bitmap, Rectangle bounds) {
            desktop = bitmap; FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; Bounds = bounds; TopMost = true; ShowInTaskbar = false;
            DoubleBuffered = true; Cursor = Cursors.Cross; KeyPreview = true; Text = "RapidDesk · 框选截图";
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);
            dimmed = desktop.Clone(new Rectangle(Point.Empty, desktop.Size), PixelFormat.Format32bppPArgb);
            using (var graphics = Graphics.FromImage(dimmed)) using (var shade = new SolidBrush(Color.FromArgb(45, 12, 20, 31))) graphics.FillRectangle(shade, new Rectangle(Point.Empty, dimmed.Size));
            pointer = PointToClient(Cursor.Position);
            CommitFrame();
            // Sub-16ms request avoids a 16ms timer rounding up to two 15.6ms
            // system ticks. No global timeBeginPeriod/power setting changes.
            frameTimer = new Timer { Interval = 8 };
            frameTimer.Tick += delegate { FlushFrame(); };
            Shown += delegate { frameTimer.Start(); };
            KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
        }
        protected override void OnPaint(PaintEventArgs e) {
            PaintFrame(e.Graphics, e.ClipRectangle);
        }
        internal void PaintFrame(Graphics graphics, Rectangle clip) {
            Rectangle damage = Rectangle.Intersect(ClientRectangle, clip);
            if (damage.Width <= 0 || damage.Height <= 0) return;
            graphics.DrawImage(dimmed, damage, damage, GraphicsUnit.Pixel);
            if (paintedSelection.Width > 0 && paintedSelection.Height > 0) {
                Rectangle visible = Rectangle.Intersect(paintedSelection, damage);
                if (visible.Width > 0 && visible.Height > 0) graphics.DrawImage(desktop, visible, visible, GraphicsUnit.Pixel);
                using (var under = new Pen(Color.Black, 1)) graphics.DrawRectangle(under, paintedSelection);
                using (var dash = new Pen(Color.White, 1) { DashPattern = new float[] { 5, 5 } }) graphics.DrawRectangle(dash, paintedSelection);
            }
            Rectangle hint = paintedHint;
            using (var brush = new SolidBrush(Color.FromArgb(245, 20, 29, 43))) graphics.FillRectangle(brush, hint);
            string hintText = paintedDragging ? paintedSelection.Width + " × " + paintedSelection.Height + "   松开鼠标完成 · Esc 取消" : "拖动框选区域 · 右键 / Esc 取消";
            TextRenderer.DrawText(graphics, hintText, SystemFonts.MessageBoxFont, Rectangle.Inflate(hint, -10, -4), Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
        }
        // Commit only when scheduling damage. Mouse events may arrive between
        // Invalidate and WM_PAINT; partial paints must not advance this snapshot.
        internal void CommitFrame() { paintedSelection = selection; paintedHint = HintBounds(); paintedDragging = dragging; }
        private Rectangle HintBounds() {
            Size size = TextRenderer.MeasureText("99999 × 99999   松开鼠标完成 · Esc 取消", SystemFonts.MessageBoxFont);
            int width = Math.Min(ClientSize.Width, size.Width + 24), height = size.Height + 16;
            return new Rectangle(Math.Max(0, Math.Min(ClientSize.Width - width, pointer.X + 18)), Math.Max(0, Math.Min(ClientSize.Height - height, pointer.Y + 24)), width, height);
        }
        internal static Region Damage(Rectangle before, Rectangle after, Rectangle oldHint, Rectangle newHint) {
            var region = new Region(before); region.Xor(after);
            AddEdges(region, before); AddEdges(region, after);
            region.Union(oldHint); region.Union(newHint); return region;
        }
        private static void AddEdges(Region region, Rectangle rect) {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            region.Union(new Rectangle(rect.Left - 2, rect.Top - 2, rect.Width + 5, 5));
            region.Union(new Rectangle(rect.Left - 2, rect.Bottom - 2, rect.Width + 5, 5));
            region.Union(new Rectangle(rect.Left - 2, rect.Top, 5, rect.Height));
            region.Union(new Rectangle(rect.Right - 2, rect.Top, 5, rect.Height));
        }
        private void FlushFrame() {
            if (!pendingFrame || IsDisposed) return;
            pendingFrame = false;
            using (var region = PendingDamage()) { CommitFrame(); Invalidate(region, false); }
        }
        internal Region PendingDamage() { return Damage(paintedSelection, selection, paintedHint, HintBounds()); }
        protected override void OnMouseDown(MouseEventArgs e) {
            if (e.Button == MouseButtons.Right) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (e.Button != MouseButtons.Left) return;
            anchor = pointer = e.Location; selection = Rectangle.Empty; dragging = true; Capture = true; pendingFrame = true;
        }
        protected override void OnMouseMove(MouseEventArgs e) {
            if (dragging) selection = Rectangle.Intersect(ClientRectangle, Rectangle.FromLTRB(Math.Min(anchor.X, e.X), Math.Min(anchor.Y, e.Y), Math.Max(anchor.X, e.X), Math.Max(anchor.Y, e.Y)));
            pointer = e.Location; pendingFrame = true;
        }
        protected override void OnMouseUp(MouseEventArgs e) {
            if (!dragging || e.Button != MouseButtons.Left) return;
            selection = Rectangle.Intersect(ClientRectangle, Rectangle.FromLTRB(Math.Min(anchor.X, e.X), Math.Min(anchor.Y, e.Y), Math.Max(anchor.X, e.X), Math.Max(anchor.Y, e.Y)));
            dragging = false; Capture = false;
            if (selection.Width < 3 || selection.Height < 3) { Invalidate(); return; }
            Result = desktop.Clone(selection, PixelFormat.Format24bppRgb);
            DialogResult = DialogResult.OK; Close();
        }
        protected override void Dispose(bool disposing) {
            if (disposing) { if (frameTimer != null) frameTimer.Dispose(); if (dimmed != null) dimmed.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
