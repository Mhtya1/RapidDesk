using System;
using System.Drawing;
using System.Windows.Forms;

namespace RapidDesk {
    public class SettingsForm : DpiForm {
        public Settings Value;
        private ComboBox provider, language;
        private HotkeyBox ocrKey, shotKey, toChineseKey, toForeignKey;
        private TextBox url, model, key;
        private CheckBox tray, autoStart;
        private TableLayoutPanel grid;
        private readonly TabControl tabs;
        private int row;
        public SettingsForm(Settings current) {
            Value = current.Copy(); Text = "设置 · RapidDesk"; Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleMode = AutoScaleMode.None; ClientSize = new Size(450, 326);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false; BackColor = Color.White;
            tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 6) };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8, 8, 8, 8), WrapContents = false };
            Controls.Add(tabs); Controls.Add(buttons);

            Tab("快捷键");
            Note("点击输入框，直接按新的组合键。\nDelete / Backspace 禁用；保存时检查冲突。", 44);
            ocrKey = new HotkeyBox(Value.OcrHotkey) { Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5) }; Add("截图识别", ocrKey);
            shotKey = new HotkeyBox(Value.ShotHotkey) { Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5) }; Add("仅截图", shotKey);
            toChineseKey = new HotkeyBox(Value.ToChineseHotkey) { Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5) }; Add("外语 → 中文", toChineseKey);
            toForeignKey = new HotkeyBox(Value.ToForeignHotkey) { Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5) }; Add("中文 → 外语", toForeignKey);
            Note("先复制文字，再按翻译快捷键。\n外语默认英语，可在 AI 翻译页切换。", 44);

            Tab("AI 翻译");
            provider = Choice(new string[] { "DeepSeek", "OpenAI", "自定义兼容接口" }, Value.Provider); Add("服务", provider);
            url = Input(Value.BaseUrl); Add("API 地址", url);
            model = Input(Value.Model); Add("模型", model);
            key = Input(""); key.UseSystemPasswordChar = true; try { key.Text = Value.GetKey(); } catch { }
            Add("API Key", key);
            language = Choice(Settings.ForeignLanguages, Value.ForeignLanguage); Add("配对外语", language);
            Note("简体中文 ⇄ 所选外语；译文浮窗并自动复制。\nKey 在本机加密保存。", 40);

            Tab("其他");
            autoStart = new CheckBox { Text = "开机自动启动", Checked = Value.StartWithWindows, AutoSize = true };
            Add("启动行为", autoStart);
            tray = new CheckBox { Text = "关闭窗口时驻留托盘", Checked = Value.CloseToTray, AutoSize = true };
            Add("窗口行为", tray);
            Note("登录 Windows 后静默启动，仅驻留托盘。\n移动程序目录后，请手动运行一次更新启动路径。", 48);
            Note("OCR 全程离线；翻译仅发送需要翻译的文字。", 34);
            tabs.SelectedIndex = 0;
            var save = new Button { Text = "保存设置", AutoSize = true, Padding = new Padding(8, 4, 8, 4) };
            var cancel = new Button { Text = "取消", AutoSize = true, DialogResult = DialogResult.Cancel, Padding = new Padding(8, 4, 8, 4) };
            buttons.Controls.Add(save); buttons.Controls.Add(cancel);
            CancelButton = cancel; AcceptButton = save;
            provider.SelectedIndexChanged += delegate {
                key.Clear();
                if (provider.Text == "OpenAI") { url.Text = "https://api.openai.com/v1"; model.Text = "gpt-4o-mini"; }
                else if (provider.Text == "DeepSeek") { url.Text = "https://api.deepseek.com"; model.Text = "deepseek-chat"; }
            };
            save.Click += delegate {
                try {
                    Translator.Endpoint(url.Text);
                    if (String.IsNullOrWhiteSpace(model.Text)) throw new Exception("模型名称不能为空。");
                    Hotkeys.CheckAvailable(ocrKey.Chord, shotKey.Chord, toChineseKey.Chord, toForeignKey.Chord);
                    Value.Provider = provider.Text; Value.BaseUrl = url.Text.Trim(); Value.Model = model.Text.Trim(); Value.SetKey(key.Text);
                    Value.ForeignLanguage = language.Text; Value.OcrHotkey = ocrKey.Chord; Value.ShotHotkey = shotKey.Chord;
                    Value.ToChineseHotkey = toChineseKey.Chord; Value.ToForeignHotkey = toForeignKey.Chord;
                    Value.AutoCopy = true; Value.CloseToTray = tray.Checked;
                    Value.StartWithWindows = autoStart.Checked;
                    StartupRegistration.Save(Value, Application.ExecutablePath); DialogResult = DialogResult.OK; Close();
                } catch (Exception ex) { MessageBox.Show(this, ex.Message, "设置未保存", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            };
            InitializeDpiLayout();
        }
        internal void SelectPage(int index) { tabs.SelectedIndex = index; }
        private void Tab(string title) {
            var page = new TabPage(title) { BackColor = Color.White };
            tabs.TabPages.Add(page); row = 0;
            grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(14, 10, 14, 8) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 84)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); page.Controls.Add(grid);
        }
        private void Note(string text, int height) {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            var label = new Label { Text = text, Dock = DockStyle.Fill, ForeColor = Color.DimGray, Margin = new Padding(0, 5, 0, 2) };
            grid.Controls.Add(label, 0, row++); grid.SetColumnSpan(label, 2);
        }
        private TextBox Input(string text) { return new TextBox { Text = text, Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5) }; }
        private ComboBox Choice(string[] items, string value) {
            var combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 5, 0, 5) };
            combo.Items.AddRange(items); combo.SelectedIndex = Math.Max(0, combo.Items.IndexOf(value)); return combo;
        }
        private void Add(string label, Control control) {
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 6, 4) }, 0, row);
            grid.Controls.Add(control, 1, row++);
        }
    }
}
