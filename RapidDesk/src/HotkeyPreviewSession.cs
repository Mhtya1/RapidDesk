using System;

namespace RapidDesk {
    // UI-thread ordering: preview precedes key-release work; closing cancels both.
    internal sealed class HotkeyPreviewSession {
        private bool rendered, stopped;
        internal void Render(Action show) {
            if (stopped || rendered) return;
            show();
            if (!stopped) rendered = true;
        }
        internal bool Continue(Action readSelection) {
            if (stopped || !rendered) return false;
            stopped = true; readSelection(); return true;
        }
        internal void Cancel() { stopped = true; }
    }
}
