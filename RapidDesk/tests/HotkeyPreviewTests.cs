using System;
using RapidDesk;

internal static class HotkeyPreviewTests {
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    public static int Main() {
        try {
            int shown = 0, reads = 0;
            var session = new HotkeyPreviewSession();
            Check(!session.Continue(delegate { reads++; }), "Cannot take selection before preview");
            session.Render(delegate { shown++; });
            Check(shown == 1 && reads == 0, "Preview appears independently of key release/clipboard/API");
            session.Render(delegate { shown++; });
            Check(shown == 1, "Repeated dispatch cannot create duplicate preview");
            Check(session.Continue(delegate { reads++; }), "Key release starts selection once");
            Check(!session.Continue(delegate { reads++; }) && reads == 1, "Repeated key-up cannot submit twice");
            var closed = new HotkeyPreviewSession(); closed.Cancel();
            closed.Render(delegate { shown++; });
            Check(!closed.Continue(delegate { reads++; }) && shown == 1 && reads == 1, "Late callbacks after close cannot reopen or translate");
            var toggle = new HotkeyPreviewSession();
            toggle.Render(delegate { toggle.Cancel(); });
            Check(!toggle.Continue(delegate { reads++; }), "Closing an existing card does not start new work on release");
            var escape = new HotkeyPreviewSession(); escape.Render(delegate { shown++; }); escape.Cancel();
            Check(!escape.Continue(delegate { reads++; }) && reads == 1, "Escape while holding hotkey cancels pending read");
            Console.WriteLine("PASS: preview before key-up, one selection continuation, close/cancel/toggle suppression. No windows or keyboard input.");
            return 0;
        } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
