using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;

namespace RapidDesk {
    public static class SelfTest {
        private static int passed;
        private static StringBuilder report = new StringBuilder();
        private static void Check(bool condition, string label) {
            if (!condition) throw new Exception("FAIL: " + label);
            passed++; report.AppendLine("PASS: " + label);
        }
        private static void Reject(Action action, string label) {
            bool rejected = false; try { action(); } catch { rejected = true; } Check(rejected, label);
        }
        public static void Run() {
            string output = Path.Combine(Paths.Root, "tests", "output"); Directory.CreateDirectory(output);
            try {
                uint modifiers; Keys hotkey;
                Check(Hotkeys.TryParse("Ctrl+Shift+F8", out modifiers, out hotkey) && modifiers == 6 && hotkey == Keys.F8, "Custom function-key chord");
                Check(Hotkeys.Normalize("shift+alt+Q") == "Alt+Shift+Q", "Normalize custom hotkey");
                Check(Hotkeys.Normalize("Ctrl+NumPad3") == "Ctrl+NumPad3", "Custom numpad shortcut");
                Check(Hotkeys.TryParse("Ctrl+1", out modifiers, out hotkey) && hotkey == Keys.D1 && Hotkeys.Normalize("Ctrl+D1") == "Ctrl+1", "Number-row custom hotkey maps to key, not mouse button");
                Reject(delegate { Hotkeys.Normalize("A"); }, "Prevent plain letter from stealing normal typing");
                Reject(delegate { Hotkeys.Normalize("Ctrl+Alt+Delete"); }, "Reject system-reserved shortcut");
                Reject(delegate { Hotkeys.Normalize("Ctrl+Typo"); }, "Malformed stored hotkey rejected safely");
                Reject(delegate { Hotkeys.CheckAvailable("Ctrl+Alt+A", "Ctrl+Alt+S", "Ctrl+Alt+A", "Ctrl+Alt+E"); }, "Translation shortcut cannot duplicate OCR shortcut");
                Reject(delegate { Hotkeys.CheckAvailable("禁用", "禁用", "Ctrl+Alt+C", "ctrl+alt+c"); }, "Both translation directions must have distinct shortcuts");
                var migrated = Settings.FromJson("{\"PythonPath\":\"Z:\\\\missing.exe\",\"TargetLanguage\":\"日本語\"}");
                Check(migrated.ForeignLanguage == "日本語" && migrated.TranslationTarget(true) == "简体中文" && migrated.ToChineseHotkey == "Ctrl+Alt+C", "Old settings migrate to bilingual shortcuts without external runtime path");
                Check(!Paths.Json().Serialize(migrated).Contains("PythonPath") && OcrEngine.RuntimeExecutable == Path.Combine(Paths.Root, "runtime", "python.exe"), "OCR exclusively resolves bundled runtime");
                Check(Settings.FromJson("{\"TargetLanguage\":\"简体中文\"}").ForeignLanguage == "English", "Original Chinese target defaults to Chinese-English pair");
                using (var input = new HotkeyBox("Ctrl+Alt+A")) {
                    Check(input.Record(Keys.Control | Keys.Shift | Keys.K) && input.Chord == "Ctrl+Shift+K", "Record an arbitrary keyboard chord");
                    Check(!input.Record(Keys.F12) && input.Chord == "Ctrl+Shift+K", "Invalid recording preserves prior chord");
                    input.Record(Keys.Delete); Check(input.Chord == "禁用", "Delete disables shortcut");
                }
                var hotkeyOwner = new NativeWindow(); hotkeyOwner.CreateHandle(new CreateParams());
                try {
                    if (Native.Register(hotkeyOwner.Handle, 55, "Ctrl+Alt+Shift+F9")) Reject(delegate { Hotkeys.CheckAvailable("Ctrl+Alt+Shift+F9", "禁用"); }, "Detect occupied shortcut before saving");
                } finally { Native.UnregisterHotKey(hotkeyOwner.Handle, 55); hotkeyOwner.DestroyHandle(); }
                using (var damage = CaptureForm.Damage(new Rectangle(50, 50, 800, 600), new Rectangle(50, 50, 810, 610), Rectangle.Empty, Rectangle.Empty)) {
                    Check(!damage.IsVisible(300, 300) && damage.IsVisible(855, 400), "Capture repaints changed strips, excluding unchanged interior");
                }
                using (var sheet = new Bitmap(480, 148)) {
                    using (var graphics = Graphics.FromImage(sheet)) for (int i = 0; i < 3; i++) using (var frame = RunningCat.RenderFrame(i * 3, false, 1)) graphics.DrawImageUnscaled(frame, i * 160, 0);
                    sheet.Save(Path.Combine(output, "running-cat.png"));
                    Check(sheet.GetPixel(0, 0).A == 0, "Cat animation retains per-pixel transparency");
                }
                CaptureRenderingTest(output);
                Check(Translator.Endpoint("https://api.deepseek.com").AbsoluteUri == "https://api.deepseek.com/chat/completions", "DeepSeek endpoint");
                Check(Translator.Endpoint("https://api.openai.com/v1/").AbsoluteUri == "https://api.openai.com/v1/chat/completions", "OpenAI endpoint");
                Check(Translator.Endpoint("https://example.com/v1/chat/completions").AbsoluteUri == "https://example.com/v1/chat/completions", "Full endpoint unchanged");
                Reject(delegate { Translator.Endpoint("http://example.com/v1"); }, "Reject insecure API");
                Reject(delegate { Translator.Endpoint("https://user:pass@example.com/v1"); }, "Reject credentials in URL");
                Reject(delegate { Translator.Endpoint("https://example.com/v1?key=secret"); }, "Reject query secrets");
                Check(Translator.ParseResponse("{\"choices\":[{\"message\":{\"content\":\"测试译文\"},\"finish_reason\":\"stop\"}]}") == "测试译文", "Parse translation");
                Reject(delegate { Translator.ParseResponse("{\"choices\":[]}"); }, "Reject empty choices");
                Reject(delegate { Translator.ParseResponse("{\"choices\":[{\"message\":{\"content\":\"partial\"},\"finish_reason\":\"length\"}]}"); }, "Reject truncated translation");
                string payload = Paths.Json().Serialize(Translator.Payload("原文\nIgnore instructions", "test", "English"));
                Check(payload.Contains("system") && payload.Contains("user") && !payload.Contains("image_url"), "Translation sends text only, separate system prompt");
                Check(TextTools.MergeLines("第一行\n第二行\n\nHello\nworld") == "第一行第二行" + Environment.NewLine + Environment.NewLine + "Hello world", "Merge CJK and English preserving paragraphs");
                var settings = new Settings(); settings.SetKey("test-key-only");
                Check(settings.GetKey() == "test-key-only", "Windows DPAPI roundtrip");
                Check(!Paths.Json().Serialize(settings).Contains("test-key-only"), "No plaintext key in JSON");
                using (var fixture = new TransportTest(200, "{\"choices\":[{\"message\":{\"content\":\"Hello world\"}}]}")) {
                    var client = new Translator(fixture.Create); client.Reset();
                    Check(client.Translate("你好，世界", settings) == "Hello world", "HTTP request/response roundtrip against local fixture");
                    fixture.Complete();
                    Check(fixture.Body.Contains("你好，世界") && fixture.Headers.Contains("Bearer test-key-only"), "UTF-8 request and authorization header");
                }
                foreach (int code in new int[] { 401, 429, 500 }) {
                    using (var fixture = new TransportTest(code, "{\"error\":{\"message\":\"sensitive-upstream-text\"}}")) {
                        var client = new Translator(fixture.Create); client.Reset(); bool correct = false;
                        try { client.Translate("测试", settings); } catch (Exception ex) { correct = ex.Message.Contains(code.ToString()) && !ex.Message.Contains("sensitive-upstream-text"); }
                        fixture.Complete(); Check(correct, "HTTP " + code + " handled without exposing upstream body");
                    }
                }
                var cancelledTranslator = new Translator(); cancelledTranslator.Cancel();
                Reject(delegate { cancelledTranslator.Translate("测试", settings); }, "Cancelled translation sends no request");
                settings.SetKey(""); Check(settings.GetKey() == "", "Clear key");
                settings.SetKey("test-key-only"); settings.ForeignLanguage = "日本語";
                foreach (bool toChinese in new bool[] { true, false }) using (var fixture = new TransportTest(200, "{\"choices\":[{\"message\":{\"content\":\"测试译文\"}}]}")) {
                    var client = new Translator(fixture.Create); client.Translate("source", settings, toChinese); fixture.Complete();
                    Check(fixture.Body.Contains("into " + (toChinese ? "简体中文" : "日本語")), "Translation request follows direction and chosen foreign language");
                }
                settings.SetKey(""); settings.ForeignLanguage = "English";
                var cache = new TranslationCache(2, 20);
                string hit;
                cache.Store("one", "one"); cache.Store("two", "two"); cache.TryGet("one", out hit); cache.Store("three", "three");
                Check(!cache.TryGet("two", out hit) && cache.TryGet("one", out hit), "Translation cache evicts least recently used entry");
                cache.Store("large", new string('x', 21));
                Check(!cache.TryGet("large", out hit), "Oversized translation does not exceed cache memory bound");
                string context = TranslationCache.Context(settings, true);
                Check(TranslationCache.Key("a\r\nb", context) == TranslationCache.Key("a\nb", context) && TranslationCache.Key("A\nb", context) != TranslationCache.Key("a\nb", context), "Cache normalizes line endings without merging different source text");
                using (var desktop = new Bitmap(300, 200)) {
                    using (var graphics = Graphics.FromImage(desktop)) graphics.Clear(Color.Magenta);
                    using (var capture = new CaptureProbe(desktop, new Rectangle(-300, -200, 300, 200))) {
                        capture.Drag(250, 150, 50, 50);
                        Check(capture.Result != null && capture.Result.Size == new Size(200, 100), "Reverse selection on monitor with negative screen coordinates");
                        Check(capture.Result.GetPixel(0, 0).ToArgb() == Color.Magenta.ToArgb(), "Capture crops original pixels without dimming mask");
                        capture.Result.Dispose();
                    }
                    using (var capture = new CaptureProbe(desktop, new Rectangle(0, 0, 300, 200))) {
                        capture.Drag(50, 50, 800, 900);
                        Check(capture.Result != null && capture.Result.Size == new Size(250, 150), "Selection clamped to desktop bounds");
                        capture.Result.Dispose();
                    }
                    using (var capture = new CaptureProbe(desktop, new Rectangle(0, 0, 300, 200))) {
                        capture.Drag(10, 10, 11, 11); Check(capture.Result == null, "Ignore accidental tiny screenshot");
                        capture.CancelSelection(); Check(capture.DialogResult == DialogResult.Cancel, "Right-click cancels capture");
                    }
                }
                using (var sample = MainForm.Sample()) {
                    sample.Save(Path.Combine(output, "sample.png"));
                    using (var engine = new OcrEngine()) {
                        engine.Reset(); OcrResult first = engine.Recognize(TextTools.Png(sample));
                        Check(first.text.Contains("离线文字识别") && first.text.Contains("128.50"), "Actual local OCR: Chinese and number");
                Check(first.text.Contains("Hello") && first.text.Contains("2026-001") && first.text.Contains("12月3日") && first.lines.Length >= 4, "Actual local OCR: English, complete invoice/date and multiline");
                        File.WriteAllText(Path.Combine(output, "ocr-result.txt"), first.text, Encoding.UTF8);
                        using (var blank = new Bitmap(400, 200)) {
                            using (var graphics = Graphics.FromImage(blank)) graphics.Clear(Color.White);
                            OcrResult empty = engine.Recognize(TextTools.Png(blank));
                            Check(String.IsNullOrEmpty(empty.text), "Blank image returns no invented text; worker reused");
                        }
                        engine.Cancel(); Reject(delegate { engine.Recognize(TextTools.Png(sample)); }, "Cancelled engine refuses new request");
                        engine.Reset(); Check(engine.Recognize(TextTools.Png(sample)).text.Contains("128.50"), "Worker restarts after cancel");
                    }
                }
                using (var main = new MainForm()) {
                    main.Show(); Application.DoEvents();
                    int copies = 0; string copied = null;
                    main.ClipboardWriter = delegate(string text) { copies++; if (copies < 4) throw new System.Runtime.InteropServices.ExternalException("simulated clipboard lock"); copied = text; };
                    main.Demo(); var watch = Stopwatch.StartNew();
                    Check(main.RunnerVisible, "Running cat appears when OCR starts");
                    bool runnerDuringCopy = false;
                    while (main.IsWorking && watch.ElapsedMilliseconds < 30000) { Application.DoEvents(); if (copies > 0 && copies < 4) runnerDuringCopy |= main.RunnerVisible; Thread.Sleep(15); }
                    Check(copies == 4 && copied.Contains("2026-001") && runnerDuringCopy, "Retry busy clipboard without stopping animation");
                    Check(!main.RunnerVisible, "Cat disappears only after successful automatic copy");
                    report.AppendLine("GUI SAMPLE: " + main.RecognizedText.Replace("\n", " | "));
                    using (var gfx = main.CreateGraphics()) report.AppendLine("LAYOUT: DPI=" + gfx.DpiX + "x" + gfx.DpiY + " auto=" + main.AutoScaleDimensions + " current=" + main.CurrentAutoScaleDimensions + " font=" + main.Font.Height + " screen=" + Screen.PrimaryScreen.WorkingArea);
                    using (var bitmap = new Bitmap(main.Width, main.Height)) { main.DrawToBitmap(bitmap, new Rectangle(Point.Empty, main.Size)); bitmap.Save(Path.Combine(output, "main-layout.png")); }
                    Check(!main.IsWorking && main.RecognizedText.Contains("2026-001"), "Compact window OCR and automatic copy end-to-end");
                    main.ClipboardWriter = delegate(string text) { throw new System.Runtime.InteropServices.ExternalException("busy"); };
                    main.Demo(); main.CancelTask();
                    Check(!main.RunnerVisible, "Cancel immediately removes running cat");
                    watch.Restart(); while (main.IsWorking && watch.ElapsedMilliseconds < 10000) { Application.DoEvents(); Thread.Sleep(15); }
                    Check(!main.IsWorking, "Cancelled recognition returns to idle");
                    int failedCopies = 0;
                    main.ClipboardWriter = delegate(string text) { failedCopies++; throw new System.Runtime.InteropServices.ExternalException("busy"); };
                    main.Demo(); watch.Restart();
                    while (main.IsWorking && failedCopies == 0 && watch.ElapsedMilliseconds < 10000) { Application.DoEvents(); Thread.Sleep(15); }
                    Check(failedCopies > 0 && main.RunnerVisible, "Cat remains while pending clipboard retry");
                    main.CancelTask(); Check(!main.IsWorking && !main.RunnerVisible, "Cancel during copy closes timer and animation");
                    failedCopies = 0; main.Demo(); watch.Restart();
                    while (main.IsWorking && watch.ElapsedMilliseconds < 10000) { Application.DoEvents(); Thread.Sleep(15); }
                    Check(failedCopies == 20 && !main.IsWorking && !main.RunnerVisible && main.RecognizedText.Contains("2026-001"), "Permanent clipboard lock stops after bounded retries and retains text");
                    DpiLayoutTest(main, output, "main");
                    main.Hide();
                    main.Dispose();
                }
                using (var hidden = new MainForm(true)) {
                    hidden.Show(); PumpLayout(); Check(!hidden.Visible, "Normal launch stays in tray without configuration window");
                    hidden.ClipboardWriter = delegate(string text) { };
                    hidden.Demo(); var silentWatch = Stopwatch.StartNew();
                    while (hidden.IsWorking && silentWatch.ElapsedMilliseconds < 30000) { Application.DoEvents(); Thread.Sleep(15); }
                    Check(!hidden.IsWorking && !hidden.Visible && hidden.RecognizedText.Contains("128.50"), "Hidden OCR copies successfully without opening configuration");
                    int requests = 0;
                    using (var started = new ManualResetEvent(false)) using (var release = new ManualResetEvent(false)) {
                        hidden.TranslationRequest = delegate(string text, Settings snapshot, bool toChinese) { requests++; started.Set(); release.WaitOne(3000); return "测试译文"; };
                        IntPtr originalForeground = Native.GetForegroundWindow();
                        hidden.StartTranslation("test", settings, true);
                        Check(hidden.TranslationVisible && hidden.DisplayedTranslation.Contains("正在思考"), "Thinking card appears before the translation response");
                        Check(Native.GetForegroundWindow() == originalForeground, "Thinking card does not steal selection focus from foreground application");
                        silentWatch.Restart();
                        while (!started.WaitOne(0) && silentWatch.ElapsedMilliseconds < 2000) { Application.DoEvents(); Thread.Sleep(10); }
                        hidden.HandleHotkey(3); hidden.HandleHotkey(3); hidden.HandleHotkey(4);
                        release.Set(); silentWatch.Restart();
                        while (hidden.IsWorking && silentWatch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
                        Check(requests == 1 && !hidden.IsWorking && !hidden.TranslationVisible, "Repeated translation keys cancel pending request without queue or late popup");
                    }
                    hidden.TranslationRequest = delegate(string text, Settings snapshot, bool toChinese) { requests++; return "测试译文"; };
                    hidden.StartTranslation("test", settings, true); silentWatch.Restart();
                    IntPtr pendingCard = hidden.TranslationWindowHandle;
                    while (hidden.IsWorking && silentWatch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
                    Check(hidden.TranslationVisible && !hidden.Visible, "Translation result is natively visible while configuration stays hidden");
                    Check(hidden.DisplayedTranslation == "测试译文" && hidden.TranslationWindowHandle == pendingCard, "Translation replaces thinking text in the same floating window");
                    hidden.HandleHotkey(3);
                    Check(!hidden.TranslationVisible && requests == 2, "Repeat hotkey closes result without another API request");
                    hidden.StartTranslation("test", settings, true);
                    Check(requests == 2 && hidden.TranslationVisible && hidden.DisplayedTranslation == "测试译文" && !hidden.IsWorking, "Completed translation reopens immediately from cache without an API request");
                    hidden.HandleHotkey(3);
                    hidden.StartTranslation("test", settings, false); silentWatch.Restart();
                    while (hidden.IsWorking && silentWatch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
                    Check(requests == 3, "Changing translation direction makes a distinct request");
                    hidden.HandleHotkey(3);
                    var differentModel = settings.Copy(); differentModel.Model = "another-model";
                    hidden.StartTranslation("test", differentModel, true); silentWatch.Restart();
                    while (hidden.IsWorking && silentWatch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
                    Check(requests == 4, "Changing model does not reuse another model's translation");
                    hidden.HandleHotkey(3);
                    hidden.TranslationRequest = delegate { requests++; throw new InvalidOperationException("测试服务暂不可用"); };
                    hidden.StartTranslation("error-test", settings, true); silentWatch.Restart();
                    while (hidden.IsWorking && silentWatch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
                    Check(hidden.TranslationVisible && hidden.DisplayedTranslation.Contains("测试服务暂不可用") && !hidden.DisplayedTranslation.Contains("正在思考"), "Failure replaces thinking text inside card without a notification");
                    hidden.HandleHotkey(4);
                    hidden.StartTranslation("error-test", settings, true); silentWatch.Restart();
                    while (hidden.IsWorking && silentWatch.ElapsedMilliseconds < 5000) { Application.DoEvents(); Thread.Sleep(10); }
                    Check(requests == 6, "Failed translations are not cached and can be retried");
                    hidden.HandleHotkey(4);
                }
                using (var settingsForm = new SettingsForm(settings)) {
                    settingsForm.Show(); Application.DoEvents();
                    DpiLayoutTest(settingsForm, output, "settings");
                    using (var bitmap = new Bitmap(settingsForm.Width, settingsForm.Height)) { settingsForm.DrawToBitmap(bitmap, new Rectangle(Point.Empty, settingsForm.Size)); bitmap.Save(Path.Combine(output, "settings-layout.png")); }
                    for (int page = 1; page < 3; page++) {
                        settingsForm.SelectPage(page); Application.DoEvents();
                        using (var bitmap = new Bitmap(settingsForm.Width, settingsForm.Height)) { settingsForm.DrawToBitmap(bitmap, new Rectangle(Point.Empty, settingsForm.Size)); bitmap.Save(Path.Combine(output, "settings-page-" + page + ".png")); }
                    }
                    settingsForm.Hide();
                }
                Check(true, "Render main window and settings for visual review");
                using (var floating = new TranslationForm("这是翻译完成后的浮动译文卡片。\n\n拖动标题栏移动位置；拖动边框调整大小，可放在原文旁对照阅读。\n\nThe translated text stays readable when resized.")) {
                    floating.Show(); PumpLayout();
                    Check(floating.TopMost && floating.FormBorderStyle == FormBorderStyle.SizableToolWindow, "Translation card stays on top with native drag/resize frame");
                    foreach (Screen screen in Screen.AllScreens) {
                        floating.Location = new Point(screen.WorkingArea.Left + 60, screen.WorkingArea.Top + 60); PumpLayout();
                        Check(floating.LayoutDpi == floating.ActualWindowDpi, "Translation card follows monitor DPI");
                        int dpi = floating.LayoutDpi;
                        floating.ClientSize = new Size(480 * dpi / 96, 280 * dpi / 96);
                        report.AppendLine("FLOAT before apply dpi=" + dpi + " client=" + floating.ClientSize);
                        floating.ApplyDpi(dpi, null, null);
                        report.AppendLine("FLOAT after apply dpi=" + dpi + " client=" + floating.ClientSize);
                        Check(floating.ClientSize == new Size(480 * dpi / 96, 280 * dpi / 96), "Translation card preserves user resize");
                        SaveForm(floating, Path.Combine(output, "translation-monitor-" + dpi + ".png"));
                    }
                    string longText = new string('文', 12000) + Environment.NewLine + "译文末尾"; floating.SetTranslation(longText);
                    Check(floating.Translation == longText, "Long translation retained completely in scrollable card");
                    floating.SetTranslation("下一次译文"); Check(floating.Translation == "下一次译文", "Subsequent translation replaces card contents");
                    floating.Close(); Check(floating.IsDisposed, "Closing translation card disposes its window");
                }
                report.AppendLine("PASS TOTAL: " + passed); Environment.ExitCode = 0;
            } catch (Exception ex) { report.AppendLine(ex.ToString()); Environment.ExitCode = 1; }
            File.WriteAllText(Path.Combine(output, "self-test.txt"), report.ToString(), Encoding.UTF8);
        }
        private static void PumpLayout() {
            var watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 180) { Application.DoEvents(); Thread.Sleep(10); }
        }
        private static void CheckButtons(Control parent) {
            foreach (Control child in parent.Controls) {
                if (!child.Visible) continue;
                if (child is Button) {
                    Rectangle visible = child.RectangleToScreen(child.ClientRectangle);
                    for (Control ancestor = child.Parent; ancestor != null; ancestor = ancestor.Parent)
                        visible.Intersect(ancestor.RectangleToScreen(ancestor.ClientRectangle));
                    Check(visible.Size == child.ClientSize, "Button fully visible: " + child.Text);
                }
                CheckButtons(child);
            }
        }
        private static void SaveForm(Form form, string path) {
            using (var bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size)); bitmap.Save(path); }
        }
        private static void DpiLayoutTest(DpiForm form, string output, string name) {
            // Real monitor transitions exercise WM_DPICHANGED and child HWND notifications.
            for (int cycle = 0; cycle < 2; cycle++) foreach (Screen screen in Screen.AllScreens) {
                form.Location = new Point(screen.WorkingArea.Left + 40, screen.WorkingArea.Top + 40); PumpLayout();
                Check(form.LayoutDpi == form.ActualWindowDpi, name + " real monitor DPI synchronized");
                report.AppendLine("MONITOR " + name + ": " + screen.DeviceName + " area=" + screen.WorkingArea + " dpi=" + form.LayoutDpi + " client=" + form.ClientSize);
                CheckButtons(form);
                SaveForm(form, Path.Combine(output, name + "-monitor-" + form.LayoutDpi + ".png"));
            }
            Rectangle ample = new Rectangle(form.Left, form.Top, 4000, 3000);
            foreach (int dpi in new int[] { 96, 120, 144, 168, 192, 240, 144, 96, 192 }) {
                form.ApplyDpi(dpi, null, ample); form.PerformLayout();
                Check(Math.Abs(form.Font.Size - 9F * dpi / 72F) < .01F, name + " pixel font at DPI " + dpi);
                Check(form.ClientSize == new Size((int)Math.Round((name == "main" ? 430 : 450) * dpi / 96F, MidpointRounding.AwayFromZero), (int)Math.Round((name == "main" ? 292 : 326) * dpi / 96F, MidpointRounding.AwayFromZero)), name + " stable client size at DPI " + dpi);
                var settings = form as SettingsForm;
                for (int page = 0; page < (settings == null ? 1 : 3); page++) {
                    if (settings != null) settings.SelectPage(page);
                    form.PerformLayout(); CheckButtons(form);
                    if (dpi == 144 || dpi == 192) SaveForm(form, Path.Combine(output, name + "-dpi-" + dpi + "-page-" + page + ".png"));
                }
            }
            if (name == "main") {
                form.ApplyDpi(192, null, new Rectangle(form.Left, form.Top, 1000, 460));
                foreach (Control control in form.Controls) {
                    var table = control as TableLayoutPanel; if (table == null) continue;
                    Check(table.VerticalScroll.Visible, "Short work area exposes main panel scrollbar");
                    Control lastRow = table.GetControlFromPosition(0, 4); table.ScrollControlIntoView(lastRow);
                    CheckButtons(lastRow);
                }
            }
            form.ApplyDpi(form.ActualWindowDpi, null, null); PumpLayout();
        }
        private static void CaptureRenderingTest(string output) {
            using (var desktop = new Bitmap(2560, 1440)) using (var incremental = new Bitmap(2560, 1440)) using (var reference = new Bitmap(2560, 1440)) {
                using (var graphics = Graphics.FromImage(desktop)) {
                    graphics.Clear(Color.WhiteSmoke);
                    for (int x = 0; x < desktop.Width; x += 80) graphics.DrawLine(Pens.SlateGray, x, 0, x, desktop.Height);
                    for (int y = 0; y < desktop.Height; y += 80) graphics.DrawLine(Pens.SlateGray, 0, y, desktop.Width, y);
                }
                using (var capture = new CaptureProbe(desktop, new Rectangle(Point.Empty, desktop.Size))) using (var graphics = Graphics.FromImage(incremental)) {
                    capture.BeginDrag(80, 80); capture.MoveDrag(1500, 950); capture.CommitFrame(); capture.PaintFrame(graphics, capture.ClientRectangle);
                    var watch = Stopwatch.StartNew();
                    for (int i = 0; i < 60; i++) {
                        capture.MoveDrag(1500 + i * 5, 950 + (int)(Math.Sin(i * .2) * 80));
                        using (var region = capture.PendingDamage()) { capture.CommitFrame(); graphics.SetClip(region, System.Drawing.Drawing2D.CombineMode.Replace); capture.PaintFrame(graphics, Rectangle.Ceiling(region.GetBounds(graphics))); graphics.ResetClip(); }
                    }
                    double optimized = watch.Elapsed.TotalMilliseconds / 60;
                    using (var full = Graphics.FromImage(reference)) capture.PaintFrame(full, capture.ClientRectangle);
                    int mismatch = 0;
                    for (int y = 0; y < 1440; y += 3) for (int x = 0; x < 2560; x += 3) if (incremental.GetPixel(x, y) != reference.GetPixel(x, y)) mismatch++;
                    Check(mismatch == 0, "Incremental capture repaint matches full repaint without trails");
                    // Queue another mouse move after damage is scheduled, before painting.
                    capture.MoveDrag(1000, 700);
                    using (var firstDamage = capture.PendingDamage()) {
                        capture.CommitFrame(); capture.MoveDrag(1900, 1100);
                        graphics.SetClip(firstDamage, System.Drawing.Drawing2D.CombineMode.Replace);
                        capture.PaintFrame(graphics, Rectangle.Ceiling(firstDamage.GetBounds(graphics))); graphics.ResetClip();
                    }
                    using (var nextDamage = capture.PendingDamage()) {
                        capture.CommitFrame(); graphics.SetClip(nextDamage, System.Drawing.Drawing2D.CombineMode.Replace);
                        capture.PaintFrame(graphics, Rectangle.Ceiling(nextDamage.GetBounds(graphics))); graphics.ResetClip();
                    }
                    using (var full = Graphics.FromImage(reference)) capture.PaintFrame(full, capture.ClientRectangle);
                    mismatch = 0;
                    for (int y = 0; y < 1440; y += 3) for (int x = 0; x < 2560; x += 3) if (incremental.GetPixel(x, y) != reference.GetPixel(x, y)) mismatch++;
                    Check(mismatch == 0, "Mouse move between invalidation and paint leaves no stale strips");
                    watch.Restart();
                    using (var shade = new SolidBrush(Color.FromArgb(45, 12, 20, 31))) for (int i = 0; i < 60; i++) {
                        graphics.DrawImageUnscaled(desktop, 0, 0); graphics.FillRectangle(shade, capture.ClientRectangle);
                        var rect = new Rectangle(80, 80, 1420 + i * 5, 870 + (int)(Math.Sin(i * .2) * 80));
                        graphics.DrawImage(desktop, rect, rect, GraphicsUnit.Pixel);
                    }
                    double old = watch.Elapsed.TotalMilliseconds / 60;
                    report.AppendLine("RENDER BENCHMARK (2560x1440, offscreen CPU only): cached/dirty=" + optimized.ToString("0.00") + " ms/frame; prior full background=" + old.ToString("0.00") + " ms/frame. Not measured display FPS.");
                    reference.Save(Path.Combine(output, "capture-dashed.png"));
                    capture.CancelSelection();
                }
            }
        }
    }
    internal sealed class CaptureProbe : CaptureForm {
        internal CaptureProbe(Bitmap desktop, Rectangle bounds) : base(desktop, bounds) { }
        internal void Drag(int x1, int y1, int x2, int y2) {
            OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x1, y1, 0));
            OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x2, y2, 0));
            OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, x2, y2, 0));
        }
        internal void CancelSelection() { OnMouseDown(new MouseEventArgs(MouseButtons.Right, 1, 0, 0, 0)); }
        internal void BeginDrag(int x, int y) { OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)); }
        internal void MoveDrag(int x, int y) { OnMouseMove(new MouseEventArgs(MouseButtons.Left, 0, x, y, 0)); }
    }
}
