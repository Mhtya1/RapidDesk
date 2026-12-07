using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace RapidDesk {
    public class MainForm : DpiForm {
        private Settings settings;
        private readonly OcrEngine engine = new OcrEngine();
        private readonly TranslationSessions translationSessions;
        private readonly List<TranslationForm> translationCards = new List<TranslationForm>();
        private readonly Dictionary<TranslationForm, IDisposable> translationSubscriptions = new Dictionary<TranslationForm, IDisposable>();
        private int translationCopyVersion;
        private readonly StaWorkQueue clipboardWorker = new StaWorkQueue();
        private int clipboardReadVersion, clipboardWriteVersion;
        private System.Windows.Forms.Timer hotkeyReleaseTimer;
        private HotkeyPreviewSession hotkeyPreview;
        private bool clipboardWriteRunning;
        private readonly List<Control> taskControls = new List<Control>();
        private string sourceText = "", translationText = "", lastResult = "";
        private Label status, service, ocrShortcut, shotShortcut;
        private Button cancel;
        private NotifyIcon tray;
        private bool busy, cancelled, quitting, capturing;
        private bool released;
        private bool startInTray;
        private readonly bool hotkeyProbe;
        private string hotkeyState = "", lastHotkey = "尚未收到快捷键";
        private Bitmap currentImage;
        private System.Windows.Forms.Timer captureTimer;
        private CaptureForm captureOverlay;
        private RunningCat runner;
        private TranslationForm translationWindow;
        private System.Windows.Forms.Timer copyTimer;
        private bool copyPending, editingSettings;
        private readonly TranslationCache translationCache = new TranslationCache();
        private System.Windows.Forms.Timer selectionTimer;
        internal bool RunnerVisible { get { return runner != null && !runner.IsDisposed && runner.Visible; } }
        internal Action<string> ClipboardWriter = delegate(string text) { Clipboard.SetText(text); };
        internal Func<string, Settings, bool, string> TranslationRequest = null;
        internal bool TranslationVisible { get { return translationWindow != null && !translationWindow.IsDisposed && Native.IsWindowVisible(translationWindow.Handle); } }
        internal string DisplayedTranslation { get { return translationWindow == null || translationWindow.IsDisposed ? "" : translationWindow.Translation; } }
        internal IntPtr TranslationWindowHandle { get { return translationWindow == null || translationWindow.IsDisposed ? IntPtr.Zero : translationWindow.Handle; } }
        private string shortcutNotice = "";
        internal bool IsWorking { get { return busy; } }
        internal string RecognizedText { get { return sourceText; } }
        private readonly Color ink = Color.FromArgb(29, 43, 55);
        private readonly Color green = Color.FromArgb(27, 112, 85);

        public MainForm(bool hidden = false, bool probe = false) {
            startInTray = hidden;
            hotkeyProbe = probe;
            translationSessions = new TranslationSessions(OnUi);
            settings = Settings.Load(); Text = "RapidDesk · 设置与快捷操作";
            Font = new Font("Microsoft YaHei UI", 9F); AutoScaleMode = AutoScaleMode.None;
            ClientSize = new Size(430, 292); FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen; BackColor = Color.FromArgb(244, 246, 248); ForeColor = ink;
            Icon = SystemIcons.Application; KeyPreview = true;
            BuildUi(); BuildTray();
            Shown += delegate { BindHotkeys(); if (!String.IsNullOrEmpty(Settings.LoadWarning)) SetStatus(Settings.LoadWarning); };
            FormClosing += OnClosing;
            Resize += delegate { if (WindowState == FormWindowState.Minimized && settings.CloseToTray) Hide(); };
            KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Control && e.KeyCode == Keys.Enter) { Translate(!e.Shift); e.SuppressKeyPress = true; }
                if (e.Control && e.KeyCode == Keys.O) { OpenImage(); e.SuppressKeyPress = true; }
                if (e.KeyCode == Keys.Escape && busy) { CancelTask(); e.SuppressKeyPress = true; }
            };
            AllowDrop = true;
            DragEnter += delegate(object sender, DragEventArgs e) { if (!busy && e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += delegate(object sender, DragEventArgs e) {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && !busy) Safe(delegate { SetImage(TextTools.LoadImage(files[0])); Recognize(); });
            };
            InitializeDpiLayout();
            System.Threading.Tasks.Task.Factory.StartNew(delegate { try { engine.WarmUp(); } catch { /* A real request reports recoverable startup errors. */ } });
        }
        protected override void SetVisibleCore(bool value) {
            if (value && startInTray) { BindHotkeys(); base.SetVisibleCore(false); return; }
            base.SetVisibleCore(value);
        }
        protected override void OnHandleCreated(EventArgs e) {
            base.OnHandleCreated(e);
            if (tray != null && !released) BeginInvoke((Action)delegate {
                if (!IsDisposed && !released && !editingSettings) BindHotkeys();
            });
        }
        private void BuildUi() {
            var header = new Panel { Dock = DockStyle.Top, Height = 62, BackColor = Color.White };
            header.Controls.Add(new Label { Text = "RapidDesk", Font = new Font("Segoe UI", 17F, FontStyle.Bold), ForeColor = green, AutoSize = true, Location = new Point(18, 7) });
            header.Controls.Add(new Label { Text = "本地识别 · 自动复制", AutoSize = true, ForeColor = Color.DimGray, Location = new Point(20, 39) });
            var configure = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 150, Padding = new Padding(0, 14, 10, 0), FlowDirection = FlowDirection.RightToLeft, WrapContents = false };
            configure.Controls.Add(Button("快捷键与 AI 设置", delegate { EditSettings(); }, false)); header.Controls.Add(configure);
            var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18, 7, 12, 0), AutoScroll = true, AutoScrollMinSize = new Size(0, 179) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (int height in new int[] { 29, 29, 30, 42, 42 }) body.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            ocrShortcut = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            shotShortcut = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
            service = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.DimGray, AutoEllipsis = true };
            body.Controls.Add(ocrShortcut, 0, 0); body.Controls.Add(shotShortcut, 0, 1); body.Controls.Add(service, 0, 2); UpdateService();
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            var capture = Button("截图识别", delegate { CaptureScreen(true); }, true); capture.BackColor = green; capture.ForeColor = Color.White;
            actions.Controls.Add(capture); actions.Controls.Add(Button("仅截图", delegate { CaptureScreen(false); }, true));
            var translateMenu = new ContextMenuStrip();
            translateMenu.Items.Add("外语 → 简体中文", null, delegate { Safe(delegate { Translate(true); }); });
            translateMenu.Items.Add("简体中文 → 配对外语", null, delegate { Safe(delegate { Translate(false); }); });
            var translateButton = Button("翻译剪贴板", delegate { }, true);
            translateButton.ContextMenuStrip = translateMenu;
            translateButton.Click += delegate { translateMenu.Show(translateButton, new Point(0, translateButton.Height)); };
            actions.Controls.Add(translateButton); body.Controls.Add(actions, 0, 3);
            var utilities = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0) };
            utilities.Controls.Add(Button("试用样例", delegate { Demo(); }, true));
            cancel = Button("取消任务", delegate { CancelTask(); }, false); cancel.Enabled = false; utilities.Controls.Add(cancel);
            utilities.Controls.Add(Button("收起到托盘", delegate { Hide(); }, false)); body.Controls.Add(utilities, 0, 4);
            status = new Label { Dock = DockStyle.Bottom, Height = 40, BackColor = Color.FromArgb(229, 238, 233), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(18, 0, 14, 0), AutoEllipsis = true };
            Controls.Add(body); Controls.Add(header); Controls.Add(status);
            SetStatus("识别与翻译完成后自动复制，直接粘贴即可使用。");
        }
        private Button Button(string text, Action action, bool task) {
            var button = new Button { Text = text, AutoSize = true, Height = 34, MinimumSize = new Size(70, 34), FlatStyle = FlatStyle.Flat, BackColor = Color.White, ForeColor = ink, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 8, 0), Cursor = Cursors.Hand };
            button.FlatAppearance.BorderColor = Color.FromArgb(213, 222, 226); button.Click += delegate { Safe(action); };
            if (task) taskControls.Add(button); return button;
        }
        private void BuildTray() {
            var menu = new ContextMenuStrip();
            menu.Items.Add("打开设置窗口", null, delegate { Restore(); });
            menu.Items.Add("截图识别", null, delegate { Safe(delegate { CaptureScreen(true); }); });
            menu.Items.Add("仅截图", null, delegate { Safe(delegate { CaptureScreen(false); }); });
            menu.Items.Add("外语 → 简体中文", null, delegate { Safe(delegate { Translate(true); }); });
            menu.Items.Add("简体中文 → 配对外语", null, delegate { Safe(delegate { Translate(false); }); });
            menu.Items.Add("取消当前任务", null, delegate { CancelTask(); });
            menu.Items.Add("检查快捷键", null, delegate {
                BindHotkeys(); MessageBox.Show(hotkeyState + "\n\n" + lastHotkey + "\n\n单独 Alt 组合可能与菜单重叠，可在设置中改用 Ctrl+Alt 组合。", "快捷键状态", MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            menu.Items.Add("查看运行状态", null, delegate { MessageBox.Show(status.Text + (String.IsNullOrEmpty(StartupRegistration.LastError) ? "" : "\n" + StartupRegistration.LastError), "RapidDesk 状态", MessageBoxButtons.OK, MessageBoxIcon.None); });
            var extras = new ToolStripMenuItem("更多操作");
            extras.DropDownItems.Add("打开图片识别", null, delegate { Safe(delegate { OpenImage(); }); });
            extras.DropDownItems.Add("粘贴图片识别", null, delegate { Safe(delegate { PasteImage(); }); });
            extras.DropDownItems.Add("复制上次结果", null, delegate { Safe(delegate { CopyText(lastResult); }); });
            extras.DropDownItems.Add("保存上次文字", null, delegate { Safe(delegate { SaveText(lastResult); }); });
            extras.DropDownItems.Add("复制上次图片", null, delegate { Safe(delegate { CopyImage(); }); });
            extras.DropDownItems.Add("保存上次图片", null, delegate { Safe(delegate { SaveImage(); }); });
            menu.Items.Add(extras);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("退出 RapidDesk", null, delegate { quitting = true; Close(); });
            tray = new NotifyIcon { Icon = SystemIcons.Application, Text = "RapidDesk · 离线识别与截图", Visible = true, ContextMenuStrip = menu };
            tray.DoubleClick += delegate { Restore(); };
        }
        private void UpdateService() { if (service != null) service.Text = "翻译：简体中文 ⇄ " + settings.ForeignLanguage + " · " + settings.Provider; }
        private void Restore() { startInTray = false; Show(); WindowState = FormWindowState.Normal; Activate(); }
        internal void SetStatus(string text) { status.Text = text; }
        internal void ConfigureAutoStart() {
            // Do not overwrite startup preferences when a settings file cannot be read.
            if (!String.IsNullOrEmpty(Settings.LoadWarning)) return;
            try { StartupRegistration.Apply(settings.StartWithWindows, Application.ExecutablePath); }
            catch (Exception ex) { StartupRegistration.LastError = "开机自动启动设置未生效：" + ex.Message; }
        }
        private void Safe(Action action) { try { action(); } catch (Exception ex) { SetStatus(ex.Message); } }
        private void BindHotkeys() {
            UnbindHotkeys();
            bool ocr = Native.Register(Handle, 1, settings.OcrHotkey); bool shot = Native.Register(Handle, 2, settings.ShotHotkey);
            bool chinese = Native.Register(Handle, 3, settings.ToChineseHotkey), foreign = Native.Register(Handle, 4, settings.ToForeignHotkey);
            RuntimeTrace.Stage("hotkey-registration chinese=" + chinese + " foreign=" + foreign);
            shortcutNotice = (ocr ? "识别 " + settings.OcrHotkey : "识别快捷键被占用") + "  ·  " + (shot ? "截图 " + settings.ShotHotkey : "截图快捷键被占用");
            ocrShortcut.Text = "截图识别    " + settings.OcrHotkey + (ocr ? "" : "（被占用）");
            shotShortcut.Text = "仅截图        " + settings.ShotHotkey + (shot ? "" : "（被占用）");
            var conflicts = new List<string>();
            if (!ocr) conflicts.Add("识别"); if (!shot) conflicts.Add("截图");
            if (!chinese) conflicts.Add("译中文"); if (!foreign) conflicts.Add("译外语");
            string[] names = { "截图识别", "仅截图", "外语译中文", "中文译外语" };
            string[] chords = { settings.OcrHotkey, settings.ShotHotkey, settings.ToChineseHotkey, settings.ToForeignHotkey };
            bool[] registered = { ocr, shot, chinese, foreign };
            var lines = new List<string>();
            for (int i = 0; i < names.Length; i++) lines.Add(names[i] + "  " + chords[i] + "：" + (!registered[i] ? "注册失败（被占用或组合无效）" : String.IsNullOrWhiteSpace(chords[i]) || chords[i] == "禁用" ? "已禁用" : "注册成功"));
            hotkeyState = String.Join(Environment.NewLine, lines.ToArray());
            if (hotkeyProbe) {
                Directory.CreateDirectory(Path.Combine(Paths.Root, "tests", "output"));
                File.WriteAllText(Path.Combine(Paths.Root, "tests", "output", "hotkey-probe.txt"), hotkeyState + Environment.NewLine);
            }
            SetStatus(conflicts.Count == 0 ? "识别与翻译完成后自动复制，直接粘贴即可使用。" : String.Join("、", conflicts.ToArray()) + "快捷键被占用，请在设置更换。");
        }
        private void UnbindHotkeys() { for (int id = 1; id <= 4; id++) Native.UnregisterHotKey(Handle, id); }
        internal void HandleHotkey(int id) {
            lastHotkey = DateTime.Now.ToString("HH:mm:ss") + " 收到快捷键，功能编号 " + id;
            if (hotkeyProbe) {
                File.AppendAllText(Path.Combine(Paths.Root, "tests", "output", "hotkey-probe.txt"), lastHotkey + Environment.NewLine);
                if (id == 3 || id == 4) {
                    if (translationWindow != null && !translationWindow.IsDisposed) { translationWindow.Close(); translationWindow = null; }
                    else ShowTranslation("快捷键与浮窗诊断：已收到按键。此测试没有读取剪贴板或调用翻译接口。");
                }
                return;
            }
            if (id == 3 || id == 4) { Safe(delegate { TranslateSelection(id == 3); }); return; }
            if (busy || capturing || editingSettings) return;
            Safe(delegate {
                if (id == 1 || id == 2) CaptureScreen(id == 1);
            });
        }
        protected override void WndProc(ref Message m) {
            if (m.Msg == 0x0312) {
                int id = m.WParam.ToInt32();
                if (id == 3 || id == 4) QueueTranslationHotkey(id, (int)((m.LParam.ToInt64() >> 16) & 0xffff));
                else BeginInvoke((Action)delegate { if (!quitting && !IsDisposed) HandleHotkey(id); });
                return;
            }
            base.WndProc(ref m);
        }
        private void QueueTranslationHotkey(int id, int triggerKey) {
            RuntimeTrace.Stage("hotkey-received " + id);
            if (hotkeyReleaseTimer != null) return;
            IntPtr source = Native.GetForegroundWindow();
            Point pointer = Cursor.Position;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var preview = new HotkeyPreviewSession(); hotkeyPreview = preview;
            bool cachedPreview = false;
            // Render on the next UI dispatch, not after key-up or clipboard work.
            OnUi(delegate {
                try {
                    preview.Render(delegate {
                        if (ToggleExistingTranslation()) { StopHotkeyRelease(); return; }
                        if (busy || capturing || editingSettings) { StopHotkeyRelease(); SetStatus("当前任务尚未结束，请稍后再翻译。"); return; }
                        Interlocked.Increment(ref translationCopyVersion);
                        cachedPreview = TryShowCachedClipboard(id == 3, pointer);
                        if (!cachedPreview) ShowTranslation("正在读取选中文字…", pointer);
                        if (translationWindow != null) translationWindow.PreviewForUser(source);
                        RuntimeTrace.Stage("hotkey-preview elapsedMs=" + watch.ElapsedMilliseconds);
                    });
                } catch (Exception ex) { StopHotkeyRelease(); TranslationStatus(ex.Message); }
            });
            hotkeyReleaseTimer = new System.Windows.Forms.Timer { Interval = 20 };
            hotkeyReleaseTimer.Tick += delegate {
                if (quitting || IsDisposed) { StopHotkeyRelease(); return; }
                if (!Native.ModifiersReleased() || (Native.GetAsyncKeyState(triggerKey) & 0x8000) != 0) {
                    if (watch.ElapsedMilliseconds >= 2000) { StopHotkeyRelease(); if (cachedPreview) SetStatus("已显示缓存译文"); else TranslationStatus("请松开快捷键后重试。"); }
                    return;
                }
                preview.Continue(delegate {
                    StopHotkeyRelease();
                    RuntimeTrace.Stage("hotkey-released " + id);
                    lastHotkey = DateTime.Now.ToString("HH:mm:ss") + " 收到快捷键，功能编号 " + id;
                    Safe(delegate { TranslateSelection(id == 3, source, pointer, true, cachedPreview); });
                });
            };
            hotkeyReleaseTimer.Start();
        }
        private void StopHotkeyRelease() {
            if (hotkeyPreview != null) { hotkeyPreview.Cancel(); hotkeyPreview = null; }
            if (hotkeyReleaseTimer != null) { hotkeyReleaseTimer.Stop(); hotkeyReleaseTimer.Dispose(); hotkeyReleaseTimer = null; }
        }
        private void OnUi(Action action) {
            if (quitting || IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((Action)delegate { if (!quitting && !IsDisposed) action(); }); }
            catch (InvalidOperationException) { }
        }
        private void SetImage(Bitmap bitmap) {
            if (currentImage != null) currentImage.Dispose(); currentImage = bitmap;
        }
        private void OpenImage() {
            if (busy || capturing) return;
            using (var dialog = new OpenFileDialog { Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif|所有文件|*.*" })
                if (dialog.ShowDialog(this) == DialogResult.OK) Safe(delegate { SetImage(TextTools.LoadImage(dialog.FileName)); Recognize(); });
        }
        private void PasteImage() {
            if (busy || capturing) return;
            if (!Clipboard.ContainsImage()) { SetStatus("剪贴板没有图片。翻译文字请点击“翻译剪贴板”。"); return; }
            using (Image image = Clipboard.GetImage()) {
                if (image == null) return;
                if ((long)image.Width * image.Height > 40000000) throw new Exception("图片过大，请缩小后再试。");
                SetImage(new Bitmap(image));
            }
            Recognize();
        }
        private void CaptureScreen(bool recognize) {
            if (busy || capturing) return;
            Interlocked.Increment(ref translationCopyVersion);
            StopSelectionRead();
            int delay = Visible ? 180 : 40;
            capturing = true; Hide();
            var timer = new System.Windows.Forms.Timer { Interval = delay }; captureTimer = timer;
            timer.Tick += delegate {
                timer.Stop(); timer.Dispose(); captureTimer = null;
                Bitmap selected = null;
                try {
                    Rectangle bounds = SystemInformation.VirtualScreen;
                    if ((long)bounds.Width * bounds.Height > 60000000) throw new Exception("桌面过大，请降低分辨率或减少显示器后截图。");
                    using (var desktop = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb)) {
                        using (var graphics = Graphics.FromImage(desktop)) graphics.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
                        using (var capture = new CaptureForm(desktop, bounds)) { captureOverlay = capture; if (capture.ShowDialog() == DialogResult.OK) selected = capture.Result; captureOverlay = null; }
                    }
                } catch (Exception ex) { SetStatus("截图失败：" + ex.Message); }
                finally { capturing = false; }
                if (quitting || IsDisposed) { if (selected != null) selected.Dispose(); return; }
                if (selected != null) {
                    SetImage(selected);
                    if (recognize) Recognize(); else { Safe(delegate { Clipboard.SetImage(currentImage); SetStatus("截图完成，图片已复制。托盘“更多操作”可保存图片。"); }); }
                }
            };
            timer.Start();
        }
        private void RunTask(string label, Func<object> work, Action<object> complete, bool animate = false) {
            if (busy) return; busy = true; cancelled = false;
            foreach (Control control in taskControls) control.Enabled = false;
            cancel.Enabled = true; SetStatus(label);
            if (animate) StartRunner();
            var worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e) { if (!cancelled) e.Result = work(); };
            Action<RunWorkerCompletedEventArgs> finish = delegate(RunWorkerCompletedEventArgs e) {
                worker.Dispose();
                if (quitting || IsDisposed) return;
                if (cancelled) { FinishTask(); SetStatus("已取消，保留原有文字。"); return; }
                if (e.Error != null) {
                    FinishTask(); SetStatus(e.Error.Message); return;
                }
                try { complete(e.Result); }
                catch (Exception ex) { SetStatus(ex.Message); }
                finally { if (!copyPending) FinishTask(); }
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e) {
                if (quitting || IsDisposed) { worker.Dispose(); return; }
                if (InvokeRequired) { try { BeginInvoke((Action)delegate { finish(e); }); } catch (InvalidOperationException) { worker.Dispose(); } }
                else finish(e);
            };
            worker.RunWorkerAsync();
        }
        private void StartRunner() {
            StopRunner();
            try {
                float scale; using (var graphics = CreateGraphics()) scale = graphics.DpiX / 96F;
                runner = new RunningCat(Screen.FromPoint(Cursor.Position).WorkingArea, scale); runner.StartRunning();
            } catch { StopRunner(); /* Animation failure must never prevent OCR. */ }
        }
        private void StopRunner() { if (runner != null) { runner.Dispose(); runner = null; } }
        private void FinishTask() {
            StopRunner(); busy = false;
            foreach (Control control in taskControls) control.Enabled = true;
            cancel.Enabled = false;
        }
        private void StopCopyTimer() {
            Interlocked.Increment(ref clipboardWriteVersion); clipboardWriteRunning = false;
            if (copyTimer != null) { copyTimer.Stop(); copyTimer.Dispose(); copyTimer = null; }
            copyPending = false;
        }
        private void CopyRecognized(string text, string summary, string operation = "识别") {
            copyPending = true; int attempts = 0;
            int version = Interlocked.Increment(ref clipboardWriteVersion);
            Action attempt = delegate {
                if (quitting || IsDisposed || cancelled) { StopCopyTimer(); StopRunner(); return; }
                if (clipboardWriteRunning) return;
                clipboardWriteRunning = true;
                clipboardWorker.Run(delegate { ClipboardWriter(text); return Native.GetClipboardSequenceNumber(); }, 1500,
                    delegate { return Interlocked.CompareExchange(ref clipboardWriteVersion, 0, 0) == version; }).ContinueWith(task => {
                    Exception error = task.IsFaulted ? task.Exception.GetBaseException() : null;
                    OnUi(delegate {
                        if (version != clipboardWriteVersion) return;
                        clipboardWriteRunning = false;
                        if (task.IsCanceled) { StopCopyTimer(); FinishTask(); return; }
                        if (error == null) {
                            if (operation == "翻译") translationCache.MarkClipboardCopied(task.Result);
                            StopCopyTimer(); SetStatus(summary + " · 已自动复制"); FinishTask();
                        } else if (error is System.Runtime.InteropServices.ExternalException && ++attempts < 20) {
                            SetStatus(operation + "完成，正在等待剪贴板… 可取消任务。");
                        } else { StopCopyTimer(); SetStatus(operation + "完成，复制失败：" + error.Message); FinishTask(); }
                    });
                });
            };
            copyTimer = new System.Windows.Forms.Timer { Interval = 100 };
            copyTimer.Tick += delegate { attempt(); }; copyTimer.Start(); attempt();
        }
        private void Recognize() {
            if (busy) return;
            Interlocked.Increment(ref translationCopyVersion);
            if (currentImage == null) { SetStatus("请先截图、打开或粘贴图片。"); return; }
            byte[] png = TextTools.Png(currentImage);
            engine.Reset();
            RunTask("正在本地识别… 首次需要加载模型，Esc 可取消。", delegate { return engine.Recognize(png); }, delegate(object value) {
                var result = (OcrResult)value;
                if (String.IsNullOrWhiteSpace(result.text)) { SetStatus("未检测到文字，原有文字已保留。可尝试放大截图区域。"); return; }
                sourceText = result.text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine); translationText = ""; lastResult = sourceText;
                CopyRecognized(sourceText, "本地识别完成 · " + result.seconds.ToString("0.00") + " 秒 · " + (result.lines == null ? 0 : result.lines.Length) + " 行");
            }, true);
        }
        private void Translate(bool toChinese) {
            // Closing the card is allowed even while its clipboard copy retries.
            // Return before reading the clipboard or creating another API request.
            if (ToggleExistingTranslation()) return;
            if (busy || capturing || editingSettings) { SetStatus("当前任务或设置操作尚未结束，请稍后再翻译。"); return; }
            Interlocked.Increment(ref translationCopyVersion);
            TranslateClipboard(toChinese);
        }
        private void TranslationStatus(string text) {
            SetStatus(text);
            if (translationWindow != null && !translationWindow.IsDisposed) { ShowTranslation(text); translationWindow.CanPin = true; }
        }
        private void TranslateClipboard(bool toChinese) {
            ReadClipboardTranslation(toChinese, TryShowCachedClipboard(toChinese));
        }
        private sealed class ClipboardText { internal string Text; internal uint Sequence; }
        private void ReadClipboardTranslation(bool toChinese, bool cachedPreview) {
            RuntimeTrace.Stage("clipboard-read-start");
            StopSelectionRead();
            int version = Interlocked.Increment(ref clipboardReadVersion);
            if (!cachedPreview) ShowTranslation("正在读取选中文字…");
            clipboardWorker.Run(delegate {
                return new ClipboardText { Text = Clipboard.GetText(TextDataFormat.UnicodeText), Sequence = Native.GetClipboardSequenceNumber() };
            }, 1500, delegate { return Interlocked.CompareExchange(ref clipboardReadVersion, 0, 0) == version; }).ContinueWith(task => {
                Exception error = task.IsFaulted ? task.Exception.GetBaseException() : null;
                OnUi(delegate {
                    if (version != clipboardReadVersion || task.IsCanceled) return;
                    RuntimeTrace.Stage(error == null ? "clipboard-read-complete" : "clipboard-read-failed");
                    if (translationWindow != null) translationWindow.CanPin = true;
                    if (error != null) { if (cachedPreview) SetStatus("已保留缓存译文"); else TranslationStatus(error.Message); RevealTranslationForUser(); return; }
                    try {
                        if (String.IsNullOrWhiteSpace(task.Result.Text)) {
                            if (cachedPreview) SetStatus("已显示缓存译文"); else TranslationStatus("没有可翻译的文字，请先选中或复制文字。");
                            RevealTranslationForUser();
                            return;
                        }
                        string text = translationCache.ResolveClipboardInput(task.Result.Text, task.Result.Sequence, TranslationCache.Context(settings, toChinese));
                        TranslateText(text, toChinese);
                        RevealTranslationForUser();
                    } catch (Exception ex) { if (cachedPreview) SetStatus("已保留缓存译文"); else TranslationStatus(ex.Message); RevealTranslationForUser(); }
                });
            });
        }
        private bool TryShowCachedClipboard(bool toChinese, Point? pointer = null) {
            try {
                string cached;
                if (!translationCache.TryGetOwnedClipboard(Native.GetClipboardSequenceNumber(),
                    TranslationCache.Context(settings, toChinese), out cached)) return false;
                translationText = lastResult = cached;
                RuntimeTrace.Stage("cached-preview");
                ShowTranslation(cached, pointer); SetStatus("已显示缓存译文"); return true;
            } catch { return false; }
        }
        private void FinishSelectionFallback(bool toChinese, bool cachedPreview) {
            StopSelectionRead();
            if (cachedPreview) { SetStatus("已显示缓存译文"); if (translationWindow != null) translationWindow.CanPin = true; RevealTranslationForUser(); return; }
            try { TranslateClipboard(toChinese); }
            catch (System.Runtime.InteropServices.ExternalException) { TranslationStatus("剪贴板暂时不可用，请稍后重试。"); }
        }
        private void TranslateText(string text, bool toChinese) {
            if (String.IsNullOrWhiteSpace(text)) { TranslationStatus("没有可翻译的文字，请先选中或复制文字。"); return; }
            if (String.IsNullOrEmpty(settings.ProtectedKey)) { TranslationStatus("请从托盘打开设置，填写翻译 API Key。"); return; }
            StartTranslation(text, settings.Copy(), toChinese);
        }
        private void StopSelectionRead() {
            Interlocked.Increment(ref clipboardReadVersion);
            if (selectionTimer != null) { selectionTimer.Stop(); selectionTimer.Dispose(); selectionTimer = null; }
        }
        private bool ToggleExistingTranslation() {
            if (translationWindow == null || translationWindow.IsDisposed) return false;
            // WS_VISIBLE alone does not mean the user can see the card. A hotkey
            // restores an obscured/minimized/offscreen card without another API call.
            if (translationWindow.NeedsVisibilityRecovery) translationWindow.RevealForUser(true);
            else { translationWindow.Close(); translationWindow = null; }
            return true;
        }
        private void TranslateSelection(bool toChinese, IntPtr? sourceWindow = null, Point? pointer = null, bool alreadyShown = false, bool cachedPreview = false) {
            if (!alreadyShown && ToggleExistingTranslation()) return;
            if (selectionTimer != null) { StopSelectionRead(); if (TranslationVisible) translationWindow.Close(); SetStatus("已取消读取选中文字。"); return; }
            if ((!alreadyShown && TranslationVisible) || busy || capturing || editingSettings) { Translate(toChinese); return; }
            IntPtr foreground = sourceWindow ?? Native.GetForegroundWindow();
            // Show a successful cached result immediately. A silent selection
            // probe still detects newly selected text even if the clipboard has
            // not changed yet; interruptions must leave this result intact.
            if (!alreadyShown) cachedPreview = TryShowCachedClipboard(toChinese, pointer);
            if (foreground == IntPtr.Zero || foreground == Handle) { if (!cachedPreview) TranslateClipboard(toChinese); else { if (translationWindow != null) translationWindow.CanPin = true; RevealTranslationForUser(); } return; }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            uint sequence = 0; bool copied = false;
            selectionTimer = new System.Windows.Forms.Timer { Interval = 20 };
            selectionTimer.Tick += delegate {
                try {
                    if (quitting || IsDisposed || busy || capturing || editingSettings) {
                        StopSelectionRead();
                        if (!cachedPreview && translationWindow != null && !translationWindow.IsDisposed) translationWindow.Close();
                        return;
                    }
                    if (!copied) {
                        if (Native.GetForegroundWindow() != foreground) { FinishSelectionFallback(toChinese, cachedPreview); return; }
                        if (!Native.ModifiersReleased()) { if (watch.ElapsedMilliseconds > 1500) FinishSelectionFallback(toChinese, cachedPreview); return; }
                        sequence = Native.GetClipboardSequenceNumber();
                        if (!Native.CopySelection()) { FinishSelectionFallback(toChinese, cachedPreview); return; }
                        copied = true; watch.Restart(); return;
                    }
                    if (Native.GetClipboardSequenceNumber() != sequence) {
                        ReadClipboardTranslation(toChinese, cachedPreview); return;
                    }
                    if (watch.ElapsedMilliseconds >= 700) FinishSelectionFallback(toChinese, cachedPreview);
                } catch (System.Runtime.InteropServices.ExternalException) {
                    if (watch.ElapsedMilliseconds >= 1500) FinishSelectionFallback(toChinese, cachedPreview);
                } catch (Exception ex) { StopSelectionRead(); if (cachedPreview) SetStatus("已保留缓存译文"); else TranslationStatus(ex.Message); }
            };
            selectionTimer.Start();
            if (!cachedPreview) ShowTranslation("正在读取选中文字…", pointer);
        }
        internal void StartTranslation(string text, Settings snapshot, bool toChinese) {
            if (busy) return;
            string context, key;
            try { context = TranslationCache.Context(snapshot, toChinese); key = TranslationCache.Key(text, context); }
            catch (Exception ex) { TranslationStatus(ex.Message); return; }
            if (translationWindow == null || translationWindow.IsDisposed) ShowTranslation("正在准备翻译…");
            TranslationForm card = translationWindow;
            card.CanPin = true;
            int copyVersion = Interlocked.Increment(ref translationCopyVersion);
            card.ClipboardGeneration = copyVersion;
            string cached;
            if (translationCache.TryGet(key, out cached)) {
                translationText = lastResult = cached;
                card.SetTranslation(cached);
                CopyTranslation(card, text, cached, context, copyVersion); return;
            }
            card.SetTranslation(snapshot.Provider + " 正在思考…");
            translationSubscriptions[card] = translationSessions.Subscribe(key, delegate {
                var client = new Translator();
                var request = TranslationRequest;
                RuntimeTrace.Stage("translation-request-start");
                return new TranslationSessions.Work {
                    Execute = delegate { return request == null ? client.Translate(text, snapshot, toChinese) : request(text, snapshot, toChinese); },
                    Cancel = client.Cancel
                };
            }, delegate(string result, Exception error) {
                translationSubscriptions.Remove(card);
                if (card.IsDisposed || quitting) return;
                if (error != null || String.IsNullOrWhiteSpace(result)) {
                    RuntimeTrace.Stage("translation-request-failed");
                    card.SetTranslation("翻译未完成\r\n" + (error == null ? "服务未返回译文。" : error.Message)); return;
                }
                RuntimeTrace.Stage("translation-response-complete");
                translationCache.Store(key, result);
                card.SetTranslation(result);
                CopyTranslation(card, text, result, context, copyVersion);
            });
        }
        private void CopyTranslation(TranslationForm card, string input, string result, string context, int version) {
            if (version != translationCopyVersion || card.IsDisposed) return;
            translationText = lastResult = result;
            clipboardWorker.Run(delegate {
                for (int attempt = 0; ; attempt++) {
                    if (Interlocked.CompareExchange(ref translationCopyVersion, 0, 0) != version) throw new OperationCanceledException();
                    try { ClipboardWriter(result); return Native.GetClipboardSequenceNumber(); }
                    catch (System.Runtime.InteropServices.ExternalException) { if (attempt >= 19) throw; Thread.Sleep(100); }
                }
            }, 2500, delegate { return Interlocked.CompareExchange(ref translationCopyVersion, 0, 0) == version; }).ContinueWith(task => {
                Exception error = task.IsFaulted ? task.Exception.GetBaseException() : null;
                OnUi(delegate {
                    if (version != translationCopyVersion || card.IsDisposed || task.IsCanceled) return;
                    if (error != null) { SetStatus("翻译完成，复制失败：" + error.Message); return; }
                    translationCache.RememberClipboardResult(input, result, context);
                    translationCache.MarkClipboardCopied(task.Result);
                    SetStatus("翻译完成 · 已自动复制");
                });
            });
        }
        internal void ShowTranslation(string text, Point? pointer = null) {
            if (translationWindow == null || translationWindow.IsDisposed) {
                translationWindow = new TranslationForm(text, pointer);
                TranslationForm card = translationWindow;
                translationCards.Add(card);
                card.Pinned += delegate { if (translationWindow == card) translationWindow = null; };
                card.FormClosed += delegate {
                    RuntimeTrace.Stage("translation-card-closed");
                    translationCards.Remove(card);
                    if (card.ClipboardGeneration == translationCopyVersion) Interlocked.Increment(ref translationCopyVersion);
                    IDisposable subscription;
                    if (translationSubscriptions.TryGetValue(card, out subscription)) { translationSubscriptions.Remove(card); subscription.Dispose(); }
                    if (translationWindow == card) {
                        translationWindow = null;
                        StopHotkeyRelease(); StopSelectionRead();
                    }
                };
            } else translationWindow.SetTranslation(text);
            translationWindow.Present();
            RuntimeTrace.Stage("translation-card-present visible=" + Native.IsWindowVisible(translationWindow.Handle));
            if (hotkeyProbe) File.AppendAllText(Path.Combine(Paths.Root, "tests", "output", "hotkey-probe.txt"), "Popup visible after Show=" + translationWindow.NativeVisibleAfterShow + "; after Present=" + Native.IsWindowVisible(translationWindow.Handle) + " bounds=" + translationWindow.Bounds + Environment.NewLine);
        }
        private void RevealTranslationForUser() {
            if (translationWindow != null && !translationWindow.IsDisposed) translationWindow.RevealForUser();
        }
        internal void CancelTask() {
            if (selectionTimer != null) { StopSelectionRead(); if (TranslationVisible) translationWindow.Close(); SetStatus("已取消读取选中文字。"); return; }
            if (translationWindow != null && translationSubscriptions.ContainsKey(translationWindow)) { translationWindow.Close(); return; }
            if (!busy) return; cancelled = true; cancel.Enabled = false; StopRunner();
            if (copyPending) { StopCopyTimer(); FinishTask(); SetStatus("已取消复制，识别文字已保留。"); return; }
            engine.Cancel(); SetStatus("正在取消…");
        }
        private void EditSettings() {
            if (busy) { SetStatus("请等待当前任务完成或先取消，再修改设置。"); return; }
            StopSelectionRead();
            editingSettings = true; UnbindHotkeys();
            try { using (var dialog = new SettingsForm(settings)) if (dialog.ShowDialog(this) == DialogResult.OK) { settings = dialog.Value; engine.Stop(); UpdateService(); } }
            finally { editingSettings = false; BindHotkeys(); }
        }
        private void CopyText(string text) { if (String.IsNullOrEmpty(text)) { SetStatus("没有可复制的文字。"); return; } Clipboard.SetText(text); SetStatus("文字已复制。"); }
        private void CopyImage() { if (currentImage == null) { SetStatus("请先截图或打开图片。"); return; } Clipboard.SetImage(currentImage); SetStatus("图片已复制。"); }
        private void SaveImage() {
            if (currentImage == null) { SetStatus("请先截图或打开图片。"); return; }
            using (var dialog = new SaveFileDialog { Filter = "PNG 图片|*.png", FileName = "截图-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png" })
                if (dialog.ShowDialog(this) == DialogResult.OK) { currentImage.Save(dialog.FileName, ImageFormat.Png); SetStatus("图片已保存。"); }
        }
        private void SaveText(string text) {
            if (String.IsNullOrEmpty(text)) { SetStatus("没有可保存的文字。"); return; }
            using (var dialog = new SaveFileDialog { Filter = "UTF-8 文本|*.txt", FileName = "识别文字-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt" })
                if (dialog.ShowDialog(this) == DialogResult.OK) { File.WriteAllText(dialog.FileName, text, new System.Text.UTF8Encoding(true)); SetStatus("文本已保存。"); }
        }
        public static Bitmap Sample() {
            var bitmap = new Bitmap(1000, 350);
            using (Graphics graphics = Graphics.FromImage(bitmap)) using (var font = new Font("Microsoft YaHei", 38F, FontStyle.Regular, GraphicsUnit.Pixel)) {
                graphics.Clear(Color.White);
                graphics.DrawString("RapidOCR 离线文字识别", font, Brushes.Black, 35, 35);
                graphics.DrawString("截图、识别、复制，让工作更简单。", font, Brushes.Black, 35, 105);
                graphics.DrawString("Hello Windows! Invoice: 2026-001", font, Brushes.Black, 35, 175);
                graphics.DrawString("Total: 128.50    日期：2026年12月3日", font, Brushes.Black, 35, 245);
            }
            return bitmap;
        }
        public void Demo() { if (busy) return; SetImage(Sample()); Recognize(); }
        private void OnClosing(object sender, FormClosingEventArgs e) {
            if (!quitting && e.CloseReason == CloseReason.UserClosing && settings.CloseToTray) { e.Cancel = true; Hide(); return; }
            quitting = true; translationSessions.Dispose(); engine.Cancel(); engine.Dispose();
        }
        protected override void Dispose(bool disposing) {
            if (disposing && !released) {
                released = true; quitting = true; translationSessions.Dispose(); engine.Dispose();
                Interlocked.Increment(ref translationCopyVersion);
                StopHotkeyRelease(); clipboardWorker.Dispose();
                StopCopyTimer(); StopRunner();
                StopSelectionRead();
                foreach (TranslationForm card in translationCards.ToArray()) card.Dispose();
                translationCards.Clear(); translationSubscriptions.Clear(); translationWindow = null;
                if (captureTimer != null) { captureTimer.Stop(); captureTimer.Dispose(); captureTimer = null; }
                if (captureOverlay != null && !captureOverlay.IsDisposed) captureOverlay.Close();
                if (IsHandleCreated) UnbindHotkeys();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (currentImage != null) currentImage.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    public static class Program {
        [STAThread] public static void Main(string[] args) {
            Native.Dpi(); ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            bool probe = false;
#if RAPIDDESK_UI_TESTS
            if (args.Length > 0 && args[0] == "--self-test") { SelfTest.Run(); return; }
            probe = args.Length > 0 && args[0] == "--hotkey-probe";
#endif
            bool created;
            using (var mutex = new Mutex(true, "Local\\RapidDeskTrial", out created)) {
                if (!created) return;
                var form = new MainForm(!(args.Length > 0 && args[0] == "--demo"), probe);
                if (!probe) form.ConfigureAutoStart();
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e) { if (!form.IsDisposed) form.SetStatus(e.Exception.Message); };
                if (args.Length > 0 && args[0] == "--demo") form.Shown += delegate { form.BeginInvoke((Action)form.Demo); };
                Application.Run(form);
            }
        }
    }
}
