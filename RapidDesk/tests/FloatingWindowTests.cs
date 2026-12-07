using System;
using System.Drawing;
using RapidDesk;

// Pure state/geometry checks: no HWNDs, desktop input, Forms or API calls.
internal static class FloatingWindowTests {
    private sealed class Surface : IFloatingWindowSurface {
        public bool Visible { get; set; }
        public bool Minimized { get; set; }
        public bool Cloaked { get; set; }
        public bool Topmost { get; set; }
        public bool OnScreen { get; set; }
        public bool Covered { get; set; }
        internal int Reveals, Fits;
        public void FitToScreen() { Fits++; OnScreen = true; }
        public void RevealTopmost() { Reveals++; Visible = Topmost = true; Minimized = Covered = false; }
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    public static int Main() {
        try {
            var surface = new Surface();
            var presenter = new FloatingWindowPresenter(surface);
            presenter.Maintain(); Check(surface.Reveals == 0, "No popup before explicit request");
            presenter.Present(); Check(!presenter.NeedsRecovery && surface.Reveals == 1 && surface.Fits == 1, "Reveal and place on first request");
            for (int i = 0; i < 100; i++) presenter.Maintain();
            Check(surface.Reveals == 1, "No idle repeated raises/repaints");
            surface.Covered = true; Check(presenter.NeedsRecovery, "Obscured visible card must recover instead of toggle-close");
            presenter.Maintain(); Check(!surface.Covered && surface.Reveals == 2, "Recover from covering window");
            surface.Topmost = false; presenter.Maintain(); Check(surface.Topmost, "Restore lost topmost flag");
            surface.Minimized = true; presenter.Maintain(); Check(!surface.Minimized, "Restore minimized card");
            surface.Visible = false; presenter.Maintain(); Check(surface.Visible, "Repair native hidden state");
            surface.OnScreen = false; presenter.Maintain(); Check(surface.OnScreen && surface.Fits == 2, "Recover disconnected/offscreen monitor");
            int previous = surface.Reveals;
            surface.Cloaked = true; surface.Covered = true; presenter.Maintain();
            Check(surface.Reveals == previous, "Do not chase other virtual desktops");
            surface.Cloaked = false; presenter.Stop();
            for (int i = 0; i < 100; i++) presenter.Maintain();
            Check(surface.Reveals == previous, "Queued callbacks never reopen after close/dispose");
            presenter.Present(); Check(surface.Reveals == previous + 1, "Explicit reopen still works");
            Rectangle leftMonitor = new Rectangle(-1920, -200, 1920, 1080);
            Rectangle fitted = FloatingWindowPresenter.Fit(new Rectangle(-50, 800, 600, 400), leftMonitor);
            Check(leftMonitor.Contains(fitted) && fitted.Size == new Size(600, 400), "Clamp negative-coordinate monitor preserving size");
            fitted = FloatingWindowPresenter.Fit(new Rectangle(-5000, -5000, 3000, 2000), new Rectangle(0, 0, 1280, 720));
            Check(fitted == new Rectangle(0, 0, 1280, 720), "Recover oversized window after monitor removal");
            Rectangle rightMonitor = new Rectangle(1920, 0, 2560, 1400);
            fitted = FloatingWindowPresenter.NearPointer(new Size(760, 480), new Point(2000, 100), rightMonitor, 32);
            Check(fitted.Location == new Point(2032, 132), "Place beside mouse on its monitor with DPI-scaled gap");
            fitted = FloatingWindowPresenter.NearPointer(new Size(600, 400), new Point(-20, 850), leftMonitor, 16);
            Check(leftMonitor.Contains(fitted) && fitted.Right == -36 && fitted.Bottom == 834, "Use left/up near screen edges on negative-coordinate monitor");
            fitted = FloatingWindowPresenter.NearPointer(new Size(600, 400), new Point(-1910, -190), leftMonitor, 16);
            Check(fitted.Location == new Point(-1894, -174), "Upper-left corner remains near cursor");
            var stationary = new Surface(); var stable = new FloatingWindowPresenter(stationary);
            stable.Present();
            for (int i = 0; i < 10; i++) { stable.Present(); stationary.Covered = true; stable.Maintain(); }
            Check(stationary.Fits == 1, "Content updates and topmost repairs preserve dragged window position");
            Console.WriteLine("PASS: explicit show, idle stability, occlusion/topmost/minimize/hidden/offscreen recovery, virtual desktop guard, no resurrection after close, multi-monitor bounds. No GUI opened.");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
