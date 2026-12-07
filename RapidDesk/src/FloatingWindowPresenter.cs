using System.Drawing;

namespace RapidDesk {
    internal interface IFloatingWindowSurface {
        bool Visible { get; }
        bool Minimized { get; }
        bool Cloaked { get; }
        bool Topmost { get; }
        bool OnScreen { get; }
        bool Covered { get; }
        void FitToScreen();
        void RevealTopmost();
    }

    // All visibility repairs use the same surface operation, never activation.
    // Stop is terminal for timer/posted callbacks until another explicit Present.
    internal sealed class FloatingWindowPresenter {
        private readonly IFloatingWindowSurface surface;
        private bool requested;
        internal FloatingWindowPresenter(IFloatingWindowSurface surface) { this.surface = surface; }
        internal bool NeedsRecovery {
            get { return !surface.Visible || surface.Minimized || surface.Cloaked || !surface.Topmost || !surface.OnScreen || surface.Covered; }
        }
        internal void Present() {
            bool first = !requested;
            requested = true;
            if (first || !surface.OnScreen || surface.Minimized) surface.FitToScreen();
            surface.RevealTopmost();
        }
        internal void Maintain() {
            // Do not pull a card out of another Windows virtual desktop.
            if (!requested || surface.Cloaked) return;
            if (NeedsRecovery) {
                if (!surface.OnScreen) surface.FitToScreen();
                surface.RevealTopmost();
            }
        }
        internal void Stop() { requested = false; }
        internal static Rectangle Fit(Rectangle window, Rectangle area) {
            int width = System.Math.Min(window.Width, area.Width), height = System.Math.Min(window.Height, area.Height);
            return new Rectangle(System.Math.Max(area.Left, System.Math.Min(window.Left, area.Right - width)),
                System.Math.Max(area.Top, System.Math.Min(window.Top, area.Bottom - height)), width, height);
        }
        internal static Rectangle NearPointer(Size size, Point pointer, Rectangle area, int gap) {
            int width = System.Math.Min(size.Width, area.Width), height = System.Math.Min(size.Height, area.Height);
            int x = pointer.X + gap, y = pointer.Y + gap;
            if (x + width > area.Right) x = pointer.X - gap - width;
            if (y + height > area.Bottom) y = pointer.Y - gap - height;
            return Fit(new Rectangle(x, y, width, height), area);
        }
    }
}
