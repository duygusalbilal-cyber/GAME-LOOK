using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    public class DarkForm : Form
    {
        public DarkForm()
        {
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
            StartPosition = FormStartPosition.CenterParent; ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            KeyPreview = true;
        }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(this); }
    }

    public enum DialogIcon { Info, Success, Warning, Error, Question }

    /// <summary>Koyu temalı mesaj kutusu. Dönen değer tıklanan düğmenin sırasıdır (-1: kapatıldı).</summary>
    public class MessageDialog : DarkForm
    {
        int result = -1;

        MessageDialog(string title, string message, DialogIcon icon, string[] buttons, int primary, string details)
        {
            Text = title;
            Width = 560;
            Color ic = icon == DialogIcon.Error ? Theme.Danger : icon == DialogIcon.Warning ? Theme.Warn : icon == DialogIcon.Success ? Theme.Ok : Theme.Accent;
            string glyph = icon == DialogIcon.Error ? Theme.Icon('', "✕") : icon == DialogIcon.Warning ? Theme.Icon('', "!") : icon == DialogIcon.Success ? Theme.Icon('', "✓") : icon == DialogIcon.Question ? Theme.Icon('', "?") : Theme.Icon('', "i");

            var iconLbl = new Label { Text = glyph, Font = Theme.IconFont(22f), ForeColor = ic, AutoSize = false, Size = new Size(44, 44), Location = new Point(22, 22), TextAlign = ContentAlignment.MiddleCenter };
            var titleLbl = new Label { Text = title, Font = Theme.H2, ForeColor = Theme.Text, AutoSize = false, Location = new Point(78, 20), Size = new Size(Width - 110, 26), UseMnemonic = false };
            var msg = new Label { Text = message, Font = Theme.Body, ForeColor = Theme.Muted, AutoSize = false, Location = new Point(78, 52), UseMnemonic = false };
            using (var g = CreateGraphics())
            {
                var sz = TextRenderer.MeasureText(g, message, Theme.Body, new Size(Width - 110, 2000), TextFormatFlags.WordBreak);
                msg.Size = new Size(Width - 110, Math.Min(360, sz.Height + 6));
            }
            Controls.Add(iconLbl); Controls.Add(titleLbl); Controls.Add(msg);
            int y = msg.Bottom + 12;
            if (!string.IsNullOrEmpty(details))
            {
                var tb = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Text = details.Replace("\r\n", "\n").Replace("\n", "\r\n"), Location = new Point(78, y), Size = new Size(Width - 110, 140), Font = Theme.Mono };
                Theme.StyleInput(tb);
                Controls.Add(tb);
                y = tb.Bottom + 12;
            }
            int x = Width - 30;
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                int idx = i;
                var b = new FlatButton(buttons[i], i == primary ? ButtonKind.Primary : ButtonKind.Secondary);
                b.Top = y + 6; x -= b.Width; b.Left = x; x -= 10;
                b.Click += (s, e) => { result = idx; Close(); };
                Controls.Add(b);
            }
            ClientSize = new Size(Width - 16, y + 58);
        }

        public static int Show(IWin32Window owner, string title, string message, DialogIcon icon, string[] buttons, int primary = 0, string details = null)
        {
            using (var d = new MessageDialog(title, message, icon, buttons, primary, details))
            {
                if (owner == null) d.StartPosition = FormStartPosition.CenterScreen;
                d.ShowDialog(owner);
                return d.result;
            }
        }

        public static void Info(IWin32Window o, string title, string msg, string details = null) { Show(o, title, msg, DialogIcon.Info, new[] { "Tamam" }, 0, details); }
        public static void Success(IWin32Window o, string title, string msg, string details = null) { Show(o, title, msg, DialogIcon.Success, new[] { "Tamam" }, 0, details); }
        public static void Error(IWin32Window o, string title, string msg, string details = null) { Show(o, title, msg, DialogIcon.Error, new[] { "Tamam" }, 0, details); }
        public static bool Confirm(IWin32Window o, string title, string msg, string yes = "Evet", string no = "Vazgeç", DialogIcon icon = DialogIcon.Question, string details = null)
        {
            return Show(o, title, msg, icon, new[] { no, yes }, 1, details) == 1;
        }
    }

    /// <summary>Tuş yakalama: klavye tuşu, sağ/orta/yan fare tuşu, tekerlek, isteğe bağlı kombinasyon.</summary>
    public class KeyCaptureDialog : DarkForm
    {
        public int Code { get; private set; }
        public Mods Modifiers { get; private set; }
        readonly bool allowCombos, allowAnyMouse, keyboardOnly;
        readonly Label big, info;
        readonly FlatButton okBtn;
        readonly ComboBox list;
        Control pad;

        public KeyCaptureDialog(string title, string what, bool allowCombos = false, bool allowAnyMouse = true, bool keyboardOnly = false)
        {
            this.allowCombos = allowCombos; this.allowAnyMouse = allowAnyMouse; this.keyboardOnly = keyboardOnly;
            Text = title;
            ClientSize = new Size(500, 330);
            var head = Theme.Label(what, Theme.H2); head.Location = new Point(24, 18); head.MaximumSize = new Size(450, 0);
            var sub = Theme.Label(keyboardOnly ? "Bir klavye tuşuna basın." : (allowCombos ? "Bir tuşa, fare tuşuna veya Ctrl/Shift/Alt ile bir kombinasyona basın." : "Bir klavye tuşuna ya da fare tuşuna (sağ, orta, yan) basın."), Theme.Body, Theme.Muted);
            sub.Location = new Point(24, 50);
            pad = new Panel { Location = new Point(24, 80), Size = new Size(452, 120), BackColor = Theme.Panel2, Cursor = Cursors.Hand };
            big = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = Theme.F(22f, FontStyle.Bold), ForeColor = Theme.Accent2, Text = "Bekleniyor…", UseMnemonic = false };
            pad.Controls.Add(big);
            info = Theme.Label("", Theme.Small, Theme.Muted); info.Location = new Point(24, 206); info.MaximumSize = new Size(452, 0);
            var or = Theme.Label("veya listeden seçin:", Theme.Small, Theme.Muted); or.Location = new Point(24, 246);
            list = new ComboBox { Location = new Point(150, 242), Width = 200 };
            Theme.StyleCombo(list);
            var codes = new List<int>();
            for (int c = 1; c < 255; c++) if (KeyCodes.IsWritableToGameLoop(c) && KeyCodes.NameOrNull(c) != null && !(c >= 160 && c <= 165)) codes.Add(c);
            if (!keyboardOnly) codes.Insert(0, KeyCodes.MouseRight);
            if (allowAnyMouse && !keyboardOnly) codes.AddRange(new[] { KeyCodes.MouseMiddleInternal, KeyCodes.MouseX1Internal, KeyCodes.MouseX2Internal, KeyCodes.WheelUpInternal, KeyCodes.WheelDownInternal });
            foreach (var c in codes) list.Items.Add(new KeyItem(c));
            list.SelectedIndexChanged += (s, e) => { var k = list.SelectedItem as KeyItem; if (k != null) SetCode(k.Code, Mods.None); };
            okBtn = new FlatButton("Tamam", ButtonKind.Primary) { Enabled = false };
            okBtn.Location = new Point(ClientSize.Width - okBtn.Width - 24, ClientSize.Height - 52);
            okBtn.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            var cancel = new FlatButton("İptal");
            cancel.Location = new Point(okBtn.Left - cancel.Width - 10, okBtn.Top);
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.AddRange(new Control[] { head, sub, pad, info, or, list, okBtn, cancel });

            MouseEventHandler md = (s, e) => OnMouseCapture(e.Button);
            pad.MouseDown += md; big.MouseDown += md;
            pad.MouseWheel += (s, e) => OnWheel(e.Delta);
            big.MouseWheel += (s, e) => OnWheel(e.Delta);
            Shown += (s, e) => pad.Focus();
        }

        class KeyItem
        {
            public int Code; public KeyItem(int c) { Code = c; }
            public override string ToString() { return KeyCodes.Name(Code); }
        }

        void OnWheel(int delta)
        {
            if (keyboardOnly || !allowAnyMouse) { info.Text = "Tekerlek bu alan için kullanılamaz."; info.ForeColor = Theme.Warn; return; }
            SetCode(delta > 0 ? KeyCodes.WheelUpInternal : KeyCodes.WheelDownInternal, CurrentMods());
        }

        void OnMouseCapture(MouseButtons b)
        {
            if (keyboardOnly) { info.Text = "Bu alan için bir klavye tuşu gerekli."; info.ForeColor = Theme.Warn; return; }
            int code = 0;
            switch (b)
            {
                case MouseButtons.Right: code = KeyCodes.MouseRight; break;
                case MouseButtons.Middle: code = KeyCodes.MouseMiddleInternal; break;
                case MouseButtons.XButton1: code = KeyCodes.MouseX1Internal; break;
                case MouseButtons.XButton2: code = KeyCodes.MouseX2Internal; break;
                case MouseButtons.Left:
                    info.Text = "Sol tık GameLoop'ta ateş etmeye sabittir ve atanamaz. Başka bir tuş seçin.";
                    info.ForeColor = Theme.Warn;
                    return;
            }
            if (code == 0) return;
            if (KeyCodes.IsInternalMouse(code) && !allowAnyMouse) { info.Text = KeyCodes.Name(code) + " burada kullanılamaz."; info.ForeColor = Theme.Warn; return; }
            SetCode(code, CurrentMods());
        }

        static Mods CurrentMods()
        {
            Mods m = Mods.None;
            if ((Control.ModifierKeys & Keys.Control) != 0) m |= Mods.Ctrl;
            if ((Control.ModifierKeys & Keys.Shift) != 0) m |= Mods.Shift;
            if ((Control.ModifierKeys & Keys.Alt) != 0) m |= Mods.Alt;
            return m;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            const int WM_KEYDOWN = 0x100, WM_SYSKEYDOWN = 0x104;
            if (msg.Msg == WM_KEYDOWN || msg.Msg == WM_SYSKEYDOWN)
            {
                if (list.Focused && (keyData == Keys.Up || keyData == Keys.Down)) return base.ProcessCmdKey(ref msg, keyData);
                int vk = (int)(keyData & Keys.KeyCode);
                Mods m = Mods.None;
                if ((keyData & Keys.Control) != 0 && vk != 17) m |= Mods.Ctrl;
                if ((keyData & Keys.Shift) != 0 && vk != 16) m |= Mods.Shift;
                if ((keyData & Keys.Alt) != 0 && vk != 18) m |= Mods.Alt;
                vk = KeyCodes.NormalizeForGameLoop(vk);
                if (vk == 91 || vk == 92 || vk == 93) { info.Text = "Windows / menü tuşları sistem tarafından kullanılır, atanamaz."; info.ForeColor = Theme.Warn; return true; }
                if (KeyCodes.NameOrNull(vk) == null) { info.Text = "Bu tuş (kod " + vk + ") GameLoop tarafından tanınmıyor."; info.ForeColor = Theme.Warn; return true; }
                SetCode(vk, allowCombos ? m : Mods.None);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void SetCode(int code, Mods mods)
        {
            Code = code; Modifiers = allowCombos ? mods : Mods.None;
            string prefix = "";
            if ((Modifiers & Mods.Ctrl) != 0) prefix += "Ctrl + ";
            if ((Modifiers & Mods.Shift) != 0) prefix += "Shift + ";
            if ((Modifiers & Mods.Alt) != 0) prefix += "Alt + ";
            big.Text = prefix + KeyCodes.Name(code);
            if (KeyCodes.IsInternalMouse(code))
            {
                info.Text = "Bu fare girişi için GameLoop dosyasında doğrulanmış bir kod yok. Tuş Yönlendirici ile bir klavye tuşuna çevrilerek kullanılır.";
                info.ForeColor = Theme.Warn;
            }
            else { info.Text = "Seçildi. Onaylamak için Tamam'a basın."; info.ForeColor = Theme.Ok; }
            okBtn.Enabled = true;
        }
    }

    public class InputDialog : DarkForm
    {
        readonly TextBox tb;
        public string Value { get { return tb.Text; } }
        public InputDialog(string title, string prompt, string initial, bool multiline = false)
        {
            Text = title;
            ClientSize = new Size(480, multiline ? 260 : 170);
            var l = Theme.Label(prompt, Theme.Body, Theme.Muted); l.Location = new Point(22, 18); l.MaximumSize = new Size(436, 0);
            tb = new TextBox { Text = initial ?? "", Location = new Point(22, 48), Width = 436, Multiline = multiline, Height = multiline ? 120 : 26, ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None };
            Theme.StyleInput(tb);
            var ok = new FlatButton("Tamam", ButtonKind.Primary); ok.Location = new Point(ClientSize.Width - ok.Width - 22, ClientSize.Height - 52);
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            var c = new FlatButton("İptal"); c.Location = new Point(ok.Left - c.Width - 10, ok.Top);
            c.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.AddRange(new Control[] { l, tb, ok, c });
            if (!multiline) AcceptButton = null;
            tb.KeyDown += (s, e) => { if (!multiline && e.KeyCode == Keys.Enter) { DialogResult = DialogResult.OK; Close(); } };
        }

        public static string Ask(IWin32Window o, string title, string prompt, string initial, bool multiline = false)
        {
            using (var d = new InputDialog(title, prompt, initial, multiline))
                return d.ShowDialog(o) == DialogResult.OK ? d.Value : null;
        }
    }

    /// <summary>Uzun işlemler için küçük bekleme penceresi.</summary>
    public class BusyDialog : DarkForm
    {
        public BusyDialog(string text)
        {
            ControlBox = false; Text = "Lütfen bekleyin";
            ClientSize = new Size(380, 110);
            var l = Theme.Label(text, Theme.Body); l.Location = new Point(24, 28); l.MaximumSize = new Size(330, 0);
            var bar = new ProgressBar { Style = ProgressBarStyle.Marquee, Location = new Point(24, 70), Width = 332, Height = 8 };
            Controls.Add(l); Controls.Add(bar);
        }

        public static T Run<T>(IWin32Window owner, string text, Func<T> work)
        {
            T result = default(T); Exception err = null;
            using (var d = new BusyDialog(text))
            {
                d.Shown += (s, e) =>
                {
                    var t = new System.Threading.Thread(() =>
                    {
                        try { result = work(); } catch (Exception ex) { err = ex; }
                        try { d.BeginInvoke(new Action(d.Close)); } catch { }
                    }) { IsBackground = true };
                    t.Start();
                };
                d.ShowDialog(owner);
            }
            if (err != null) throw err;
            return result;
        }
    }
}
