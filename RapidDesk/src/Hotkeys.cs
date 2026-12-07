using System;
using System.Windows.Forms;

namespace RapidDesk {
    internal static class Hotkeys {
        internal static bool TryParse(string chord, out uint modifiers, out Keys key) {
            modifiers = 0; key = Keys.None;
            if (String.IsNullOrWhiteSpace(chord) || chord == "禁用") return true;
            foreach (string raw in chord.Split('+')) {
                string part = raw.Trim();
                if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) modifiers |= 2;
                else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) modifiers |= 1;
                else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) modifiers |= 4;
                else {
                    Keys parsed;
                    if (key != Keys.None) return false;
                    if (part.Length == 1 && part[0] >= '0' && part[0] <= '9') parsed = Keys.D0 + (part[0] - '0');
                    else if (!Enum.TryParse<Keys>(part, true, out parsed) || !Enum.IsDefined(typeof(Keys), parsed)) return false;
                    key = parsed;
                }
            }
            bool function = key >= Keys.F1 && key <= Keys.F24;
            if (key == Keys.None || key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu || key == Keys.LWin || key == Keys.RWin || key == Keys.F12) return false;
            if (!function && (modifiers & 3) == 0) return false;
            if ((modifiers & 1) != 0 && (key == Keys.Tab || key == Keys.F4)) return false;
            if (key == Keys.Delete && (modifiers & 3) == 3 || key == Keys.Escape && (modifiers & 2) != 0) return false;
            return (int)key > 6 && (int)key <= 254;
        }
        internal static string Format(uint modifiers, Keys key) {
            if (key == Keys.None) return "禁用";
            string name = key >= Keys.D0 && key <= Keys.D9 ? ((int)key - (int)Keys.D0).ToString() : key.ToString();
            return ((modifiers & 2) != 0 ? "Ctrl+" : "") + ((modifiers & 1) != 0 ? "Alt+" : "") + ((modifiers & 4) != 0 ? "Shift+" : "") + name;
        }
        internal static string Normalize(string chord) {
            uint modifiers; Keys key;
            if (!TryParse(chord, out modifiers, out key)) throw new ArgumentException("请录入 Ctrl / Alt 组合键或功能键。F12、Alt+Tab、Alt+F4 等系统保留键不可使用。");
            return Format(modifiers, key);
        }
        internal static void CheckAvailable(params string[] chords) {
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < chords.Length; i++) {
                chords[i] = Normalize(chords[i]);
                if (chords[i] != "禁用" && !seen.Add(chords[i])) throw new ArgumentException("各功能的快捷键不能相同。");
            }
            var window = new NativeWindow(); window.CreateHandle(new CreateParams());
            try {
                for (int i = 0; i < chords.Length; i++)
                    if (!Native.Register(window.Handle, 31 + i, chords[i])) throw new ArgumentException(chords[i] + " 已被其他程序占用，请换一个组合键。");
            } finally { for (int i = 0; i < chords.Length; i++) Native.UnregisterHotKey(window.Handle, 31 + i); window.DestroyHandle(); }
        }
    }
    public class HotkeyBox : TextBox {
        public string Chord { get; private set; }
        public HotkeyBox(string chord) {
            ReadOnly = true; ShortcutsEnabled = false; BackColor = System.Drawing.Color.White;
            try { Chord = Hotkeys.Normalize(chord); } catch { Chord = "禁用"; }
            Text = Chord; AccessibleDescription = "按组合键录入；Delete 或 Backspace 禁用；Tab 跳到下一项。";
            Leave += delegate { Text = Chord; };
        }
        internal bool Record(Keys data) {
            Keys key = data & Keys.KeyCode;
            if (key == Keys.ControlKey || key == Keys.ShiftKey || key == Keys.Menu) { Text = "请继续按主键…"; return true; }
            if ((data & Keys.Modifiers) == Keys.None && (key == Keys.Delete || key == Keys.Back)) { Chord = Text = "禁用"; return true; }
            uint modifiers = ((data & Keys.Control) != 0 ? 2u : 0u) | ((data & Keys.Alt) != 0 ? 1u : 0u) | ((data & Keys.Shift) != 0 ? 4u : 0u);
            string candidate = Hotkeys.Format(modifiers, key); uint parsed; Keys parsedKey;
            if (!Hotkeys.TryParse(candidate, out parsed, out parsedKey)) { Text = "此组合不可用，请重新录入"; return false; }
            Chord = Text = candidate; return true;
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys data) {
            if (data == Keys.Tab || data == (Keys.Shift | Keys.Tab)) return base.ProcessCmdKey(ref msg, data);
            if (data == Keys.Escape) { Text = Chord; return true; }
            Record(data); return true;
        }
        protected override void OnKeyDown(KeyEventArgs e) { Record(e.KeyData); e.SuppressKeyPress = true; e.Handled = true; }
    }
}
