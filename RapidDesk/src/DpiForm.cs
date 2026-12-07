using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RapidDesk {
    // Framework 4-compatible per-monitor layout. Every transition starts from
    // immutable 96-DPI metrics, never from a previously rounded/scaled layout.
    public class DpiForm : Form {
        [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr handle);
        private sealed class Metrics {
            internal Control Control;
            internal Rectangle Bounds;
            internal Padding Padding, Margin;
            internal Size Minimum, Maximum, ScrollMinimum;
            internal string Family;
            internal float Points;
            internal FontStyle Style;
            internal List<float> Rows = new List<float>(), Columns = new List<float>();
            internal Point TabPadding;
        }
        private readonly List<Metrics> metrics = new List<Metrics>();
        private readonly Dictionary<string, Font> ownedFonts = new Dictionary<string, Font>();
        private Size logicalClient;
        private bool ready, applying;
        internal int LayoutDpi { get; private set; }
        protected virtual bool PreserveUserSize { get { return false; } }
        internal int ActualWindowDpi {
            get { try { uint value = GetDpiForWindow(Handle); if (value != 0) return (int)value; } catch (EntryPointNotFoundException) { }
                using (var graphics = CreateGraphics()) return (int)Math.Round(graphics.DpiX); }
        }
        protected void InitializeDpiLayout() {
            AutoScaleMode = AutoScaleMode.None;
            logicalClient = ClientSize; CaptureMetrics(this); ready = true;
            ApplyDpi(ActualWindowDpi, null, null);
        }
        private void CaptureMetrics(Control control) {
            var item = new Metrics { Control = control, Bounds = control.Bounds, Padding = control.Padding,
                Margin = control.Margin, Minimum = control.MinimumSize, Maximum = control.MaximumSize,
                Family = control.Font.FontFamily.Name, Points = control.Font.SizeInPoints, Style = control.Font.Style };
            var scrolling = control as ScrollableControl;
            if (scrolling != null) item.ScrollMinimum = scrolling.AutoScrollMinSize;
            var table = control as TableLayoutPanel;
            if (table != null) {
                foreach (RowStyle row in table.RowStyles) item.Rows.Add(row.SizeType == SizeType.Absolute ? row.Height : -1);
                foreach (ColumnStyle column in table.ColumnStyles) item.Columns.Add(column.SizeType == SizeType.Absolute ? column.Width : -1);
            }
            var tabs = control as TabControl; if (tabs != null) item.TabPadding = tabs.Padding;
            metrics.Add(item);
            foreach (Control child in control.Controls) CaptureMetrics(child);
        }
        private static int Pixels(float value, float scale) { return (int)Math.Round(value * scale, MidpointRounding.AwayFromZero); }
        private static Size Scaled(Size size, float scale) { return new Size(Pixels(size.Width, scale), Pixels(size.Height, scale)); }
        private static Padding Scaled(Padding padding, float scale) { return new Padding(Pixels(padding.Left, scale), Pixels(padding.Top, scale), Pixels(padding.Right, scale), Pixels(padding.Bottom, scale)); }
        internal void ApplyDpi(int dpi, Point? suggestedLocation, Rectangle? testWorkArea) {
            if (!ready || applying || IsDisposed) return;
            dpi = Math.Max(96, Math.Min(768, dpi));
            applying = true; float scale = dpi / 96F;
            foreach (Metrics item in metrics) item.Control.SuspendLayout();
            try {
                foreach (Metrics item in metrics) {
                    Control control = item.Control;
                    // Pixel fonts avoid the system-DPI HFONT cached by old WinForms.
                    string fontKey = item.Family + "|" + item.Points + "|" + item.Style + "|" + dpi;
                    Font font;
                    if (!ownedFonts.TryGetValue(fontKey, out font)) {
                        font = new Font(item.Family, item.Points * dpi / 72F, item.Style, GraphicsUnit.Pixel);
                        ownedFonts.Add(fontKey, font);
                    }
                    control.Font = font;
                    control.Margin = Scaled(item.Margin, scale); control.Padding = Scaled(item.Padding, scale);
                    control.MinimumSize = Scaled(item.Minimum, scale); control.MaximumSize = Scaled(item.Maximum, scale);
                    var scrolling = control as ScrollableControl;
                    if (scrolling != null) { scrolling.AutoScrollPosition = Point.Empty; scrolling.AutoScrollMinSize = Scaled(item.ScrollMinimum, scale); }
                    var table = control as TableLayoutPanel;
                    if (table != null) {
                        for (int i = 0; i < item.Rows.Count; i++) if (item.Rows[i] >= 0) table.RowStyles[i].Height = Pixels(item.Rows[i], scale);
                        for (int i = 0; i < item.Columns.Count; i++) if (item.Columns[i] >= 0) table.ColumnStyles[i].Width = Pixels(item.Columns[i], scale);
                    }
                    var tabs = control as TabControl;
                    if (tabs != null) tabs.Padding = new Point(Pixels(item.TabPadding.X, scale), Pixels(item.TabPadding.Y, scale));
                    if (control != this) control.Bounds = new Rectangle(Pixels(item.Bounds.X, scale), Pixels(item.Bounds.Y, scale), Pixels(item.Bounds.Width, scale), Pixels(item.Bounds.Height, scale));
                    var button = control as Button;
                    if (button != null) {
                        button.AutoSize = false;
                        button.Size = new Size(Math.Max(Pixels(70, scale), TextRenderer.MeasureText(button.Text, font).Width + Pixels(24, scale)), Pixels(34, scale));
                    }
                }
                ClientSize = Scaled(logicalClient, scale); LayoutDpi = dpi;
                if (suggestedLocation.HasValue) Location = suggestedLocation.Value;
                Rectangle area = testWorkArea ?? Screen.FromRectangle(Bounds).WorkingArea;
                int inset = Pixels(8, scale);
                // Restrict to the destination monitor, not PrimaryScreen. The
                // content containers scroll when this cap is actually needed.
                Size = new Size(Math.Min(Width, Math.Max(120, area.Width - inset * 2)), Math.Min(Height, Math.Max(120, area.Height - inset * 2)));
                Location = new Point(Math.Max(area.Left, Math.Min(Left, area.Right - Width)), Math.Max(area.Top, Math.Min(Top, area.Bottom - Height)));
            } finally {
                for (int i = metrics.Count - 1; i >= 0; i--) metrics[i].Control.ResumeLayout(true);
                PerformLayout(); Invalidate(true);
                applying = false;
            }
        }
        protected override void WndProc(ref Message message) {
            if (message.Msg == 0x02E0 && ready && !applying) { // WM_DPICHANGED
                int dpi = (int)(message.WParam.ToInt64() & 0xffff);
                Rect rectangle = (Rect)Marshal.PtrToStructure(message.LParam, typeof(Rect));
                ApplyDpi(dpi, new Point(rectangle.Left, rectangle.Top), null);
                // Child HWNDs receive their DPI notifications after the parent.
                // Reapply absolute metrics once they have finished; no double-scale.
                BeginInvoke((Action)delegate { if (!IsDisposed && LayoutDpi == dpi) ApplyDpi(dpi, null, null); });
                message.Result = IntPtr.Zero; return;
            }
            base.WndProc(ref message);
        }
        protected override void OnShown(EventArgs e) {
            if (ready) ApplyDpi(ActualWindowDpi, null, null);
            base.OnShown(e);
        }
        protected override void OnClientSizeChanged(EventArgs e) {
            base.OnClientSizeChanged(e);
            if (ready && !applying && PreserveUserSize && LayoutDpi > 0 && WindowState == FormWindowState.Normal)
                logicalClient = new Size((int)Math.Round(ClientSize.Width * 96F / LayoutDpi), (int)Math.Round(ClientSize.Height * 96F / LayoutDpi));
        }
        protected override void Dispose(bool disposing) {
            base.Dispose(disposing);
            if (disposing) { foreach (Font font in ownedFonts.Values) font.Dispose(); ownedFonts.Clear(); }
        }
    }
}
