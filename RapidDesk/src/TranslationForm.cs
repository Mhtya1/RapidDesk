using System;
using System.Drawing;
using System.Windows.Forms;

namespace RapidDesk {
    // Native floating text card: stays crisp on resize and scrolls long results.
    public sealed class TranslationForm : DpiForm {
        private readonly TextBox content;
        private readonly Timer keepOnTop;
        private readonly FloatingWindowPresenter presenter;
        private readonly Point openingPointer;
        private readonly CaptionIcon pinButton;
        private readonly ToolTip captionTips = new ToolTip();
        internal event EventHandler Pinned;
        internal bool IsPinned { get; private set; }
        internal int ClipboardGeneration;
        internal bool CanPin { set { pinButton.Enabled = value && !IsPinned; } }
        private bool closing, moving;
        private bool foregroundRequested;
        protected override bool PreserveUserSize { get { return true; } }
        protected override bool ShowWithoutActivation { get { return true; } }
        internal string Translation { get { return content.Text; } }
        internal bool NativeVisibleAfterShow { get; private set; }
        internal bool NeedsVisibilityRecovery { get { return !closing && presenter.NeedsRecovery; } }
        public TranslationForm(string text, Point? pointer = null) {
            Text = "译文";
            Font = new Font("Microsoft YaHei UI", 11F);
            ClientSize = new Size(380, 240); MinimumSize = new Size(240, 160);
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            MaximizeBox = false; MinimizeBox = false; TopMost = true; ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            openingPointer = pointer ?? Cursor.Position;
            Bounds = FloatingWindowPresenter.NearPointer(Size, openingPointer, Screen.FromPoint(openingPointer).WorkingArea, 16);
            BackColor = Color.FromArgb(255, 253, 244); Padding = Padding.Empty;
            content = new TextBox { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true, BorderStyle = BorderStyle.None,
                BackColor = BackColor, ForeColor = Color.FromArgb(29, 43, 55),
                ScrollBars = ScrollBars.Vertical, WordWrap = true, Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine) };
            var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 8, 12, 12) };
            body.Controls.Add(content); Controls.Add(body);
            var header = new Panel { Dock = DockStyle.Top, Height = 30, BackColor = Color.FromArgb(249, 247, 240) };
            var title = new Label { Text = "译文", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 0, 0, 0), Font = new Font("Microsoft YaHei UI", 9F), ForeColor = Color.FromArgb(80, 84, 90) };
            var closeButton = new CaptionIcon(false) { Dock = DockStyle.Right, Width = 32, AccessibleName = "关闭此译文窗口" };
            pinButton = new CaptionIcon(true) { Dock = DockStyle.Right, Width = 32, Enabled = false, AccessibleName = "固定此译文窗口" };
            pinButton.Click += delegate {
                if (IsPinned) return;
                IsPinned = true; pinButton.Filled = true; pinButton.Enabled = false;
                Text = "固定译文"; pinButton.Invalidate();
                captionTips.SetToolTip(pinButton, "已固定 · 点击右侧 × 关闭");
                if (Pinned != null) Pinned(this, EventArgs.Empty);
            };
            closeButton.Click += delegate { Close(); };
            MouseEventHandler drag = delegate(object sender, MouseEventArgs e) {
                if (e.Button != MouseButtons.Left) return;
                ReleaseCapture(); SendMessage(Handle, 0x00A1, new IntPtr(2), IntPtr.Zero);
            };
            title.MouseDown += drag; header.MouseDown += drag;
            captionTips.SetToolTip(pinButton, "固定此窗口，继续翻译时打开新窗口");
            captionTips.SetToolTip(closeButton, "关闭");
            header.Controls.Add(title); header.Controls.Add(pinButton); header.Controls.Add(closeButton);
            Controls.Add(header);
            presenter = new FloatingWindowPresenter(new WindowSurface(this));
            keepOnTop = new Timer { Interval = 250 };
            keepOnTop.Tick += delegate { if (!closing && !IsDisposed && !moving) presenter.Maintain(); };
            ResizeBegin += delegate { moving = true; };
            ResizeEnd += delegate { moving = false; if (!closing) presenter.Maintain(); };
            Shown += delegate { content.SelectionStart = 0; content.SelectionLength = 0; content.ScrollToCaret(); };
            KeyPreview = true; KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; if (!IsPinned) Close(); } };
            InitializeDpiLayout();
        }
        // Keep the native sizing frame, with two compact controls in our caption.
        // Uses only Win7-era USER32 APIs; no extra UI runtime or icon font.
        protected override CreateParams CreateParams {
            get { CreateParams value = base.CreateParams; value.Style &= ~0x00C00000; return value; }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        private sealed class CaptionIcon : Control {
            private readonly bool pin;
            private bool hover;
            internal bool Filled;
            internal CaptionIcon(bool pin) {
                this.pin = pin; TabStop = true; Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.PushButton;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            }
            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
            protected override void OnKeyDown(KeyEventArgs e) {
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; OnClick(EventArgs.Empty); }
                base.OnKeyDown(e);
            }
            protected override void OnPaint(PaintEventArgs e) {
                var g = e.Graphics;
                g.Clear(hover && Enabled ? (pin ? Color.FromArgb(248, 227, 226) : Color.FromArgb(219, 61, 64)) : Parent.BackColor);
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float scale = Height / 30F;
                var state = g.Save(); g.TranslateTransform(Width / 2F, Height / 2F); g.ScaleTransform(scale, scale);
                Color color = pin ? (Enabled || Filled ? Color.FromArgb(209, 49, 59) : Color.FromArgb(205, 166, 167)) : (hover ? Color.White : Color.FromArgb(82, 84, 88));
                using (var pen = new Pen(color, 1.5F)) {
                    pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                    if (pin) {
                        g.RotateTransform(35);
                        PointF[] outline = { new PointF(-4,-7), new PointF(4,-7), new PointF(3,-5), new PointF(3,0), new PointF(5,3), new PointF(-5,3), new PointF(-3,0), new PointF(-3,-5) };
                        if (Filled) using (var brush = new SolidBrush(color)) g.FillPolygon(brush, outline);
                        g.DrawPolygon(pen, outline); g.DrawLine(pen, 0, 3, 0, 9);
                    } else { g.DrawLine(pen, -4,-4,4,4); g.DrawLine(pen, -4,4,4,-4); }
                }
                g.Restore(state);
                if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, new Rectangle(3,3,Width-6,Height-6));
            }
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) {
            if (IsPinned && (keyData == Keys.Escape || keyData == (Keys.Alt | Keys.F4))) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
        protected override void OnShown(EventArgs e) {
            base.OnShown(e);
            // Resolve final DPI-scaled size once, on the monitor under the mouse.
            // Content updates and topmost repairs never re-anchor this window.
            Bounds = FloatingWindowPresenter.NearPointer(Size, openingPointer,
                Screen.FromPoint(openingPointer).WorkingArea, Math.Max(12, LayoutDpi / 6));
        }
        internal void SetTranslation(string text) {
            content.Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine); content.SelectionStart = 0; content.SelectionLength = 0; content.ScrollToCaret();
        }
        internal void Present() {
            if (closing || IsDisposed) return;
            Show();
            NativeVisibleAfterShow = Native.IsWindowVisible(Handle);
            presenter.Present();
            keepOnTop.Start();
            // Recheck after Show/DPI/browser message processing has settled.
            BeginInvoke((Action)delegate { if (!closing && !IsDisposed) presenter.Maintain(); });
        }
        internal void RevealForUser(bool force = false) {
            if (closing || IsDisposed || (foregroundRequested && !force)) return;
            foregroundRequested = true;
            Present();
            // Only explicit hotkey work calls this, after source selection has
            // already been copied. Response updates and timers never activate.
            Native.ShowWindow(Handle, 9);
            Activate();
            Native.BringWindowToTop(Handle);
            bool accepted = Native.SetForegroundWindow(Handle);
            presenter.Present();
            Invalidate(true); Update(); content.Update();
            RuntimeTrace.Stage("card-foreground accepted=" + accepted + " foreground=" + (Native.GetForegroundWindow() == Handle) +
                " visible=" + Native.IsWindowVisible(Handle) + " cloaked=" + Native.IsCloaked(Handle) + " bounds=" + Bounds);
        }
        internal void PreviewForUser(IntPtr sourceWindow) {
            // Draw immediately using the proven foreground path, then return
            // keyboard focus to the source before Ctrl+C. The card stays topmost.
            // Do not redirect focus if the user has already switched applications.
            if (sourceWindow == IntPtr.Zero || Native.GetForegroundWindow() != sourceWindow) { Present(); return; }
            RevealForUser();
            if (Native.GetForegroundWindow() == Handle && sourceWindow != Handle) {
                bool restored = Native.SetForegroundWindow(sourceWindow);
                presenter.Present();
                RuntimeTrace.Stage("preview-source-focus restored=" + restored);
            }
        }
        protected override void OnFormClosing(FormClosingEventArgs e) {
            base.OnFormClosing(e);
            if (!e.Cancel) { closing = true; keepOnTop.Stop(); presenter.Stop(); }
        }
        protected override void Dispose(bool disposing) {
            if (disposing) {
                closing = true;
                if (keepOnTop != null) keepOnTop.Dispose();
                if (captionTips != null) captionTips.Dispose();
                if (presenter != null) presenter.Stop();
            }
            base.Dispose(disposing);
        }
        private sealed class WindowSurface : IFloatingWindowSurface {
            private readonly TranslationForm form;
            internal WindowSurface(TranslationForm form) { this.form = form; }
            public bool Visible { get { return Native.IsWindowVisible(form.Handle); } }
            public bool Minimized { get { return Native.IsIconic(form.Handle); } }
            public bool Cloaked { get { return Native.IsCloaked(form.Handle); } }
            public bool Topmost { get { return (Native.GetWindowLong(form.Handle, -20) & 0x0008) != 0; } }
            public bool OnScreen {
                get {
                    // Keep the title bar reachable without fighting a user's drag.
                    Point title = new Point(form.Left + form.Width / 2, form.Top + 12);
                    foreach (Screen screen in Screen.AllScreens) if (screen.WorkingArea.Contains(title)) return true;
                    return false;
                }
            }
            public bool Covered {
                get {
                    Rectangle bounds = form.Bounds;
                    int x1 = bounds.Left + bounds.Width / 4, x2 = bounds.Right - bounds.Width / 4;
                    int y1 = bounds.Top + bounds.Height / 4, y2 = bounds.Bottom - bounds.Height / 4;
                    foreach (Point point in new Point[] { new Point(bounds.Left + bounds.Width / 2, bounds.Top + 12),
                        new Point(x1, y1), new Point(x2, y1), new Point(x1, y2), new Point(x2, y2) }) {
                        IntPtr window = Native.WindowFromPoint(point);
                        IntPtr root = Native.GetAncestor(window, 2);
                        // Our cards may overlap. Do not let their maintenance timers
                        // repeatedly raise them above one another.
                        if (window != IntPtr.Zero && root != form.Handle && !(Control.FromHandle(root) is TranslationForm)) return true;
                    }
                    return false;
                }
            }
            public void FitToScreen() {
                Rectangle bounds = Minimized ? form.RestoreBounds : form.Bounds;
                bool intersects = false;
                foreach (Screen screen in Screen.AllScreens) if (screen.WorkingArea.IntersectsWith(bounds)) { intersects = true; break; }
                Rectangle area = (intersects ? Screen.FromRectangle(bounds) : Screen.FromPoint(Cursor.Position)).WorkingArea;
                form.Bounds = FloatingWindowPresenter.Fit(bounds, area);
            }
            public void RevealTopmost() {
                // SW_SHOWNOACTIVATE restores hidden/minimized cards. HWND_TOPMOST
                // plus SWP_SHOWWINDOW explicitly reveals them even after a hidden
                // process startup. Neither call takes focus from the source app.
                if (!Visible || Minimized) Native.ShowWindow(form.Handle, 4);
                Native.SetWindowPos(form.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0053);
            }
        }
    }
}
