using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    /// <summary>Bir kontrol satırı: ad + ipucu + tuş çipleri + durum.</summary>
    class ActionRow : Panel
    {
        public ActionRow(int width)
        {
            Height = 58; Width = width; BackColor = Theme.Panel;
            DoubleBuffered = true;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, 12, Height - 1, Width - 12, Height - 1);
        }
    }

    public class KeysPage : Page
    {
        public override string Title { get { return "Tuş Atamaları"; } }
        public override string Subtitle { get { return "PUBG Mobile kontrollerini istediğiniz tuşa atayın — değişiklikler GameLoop'un kendi dosyasına yazılır"; } }

        readonly ComboBox modeCombo, catCombo;
        readonly TextBox search;
        readonly ToggleSwitch allModes;
        readonly ScrollPanel list;
        readonly Label modeInfo;
        bool suppress;
        int scrollPos;

        public KeysPage(MainForm m) : base(m)
        {
            var bar = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = Theme.Bg };
            var l1 = Theme.Label("Mod / düzen", Theme.Small, Theme.Muted); l1.Location = new Point(0, 4);
            modeCombo = new ComboBox { Location = new Point(0, 22), Width = 260 }; Theme.StyleCombo(modeCombo);
            var l2 = Theme.Label("Kategori", Theme.Small, Theme.Muted); l2.Location = new Point(276, 4);
            catCombo = new ComboBox { Location = new Point(276, 22), Width = 190 }; Theme.StyleCombo(catCombo);
            catCombo.Items.Add("Tümü"); foreach (var c in Catalog.Categories) catCombo.Items.Add(c); catCombo.Items.Add("Diğer girdiler");
            catCombo.SelectedIndex = 0;
            var l3 = Theme.Label("Ara", Theme.Small, Theme.Muted); l3.Location = new Point(482, 4);
            search = new TextBox { Location = new Point(482, 22), Width = 200 }; Theme.StyleInput(search);
            allModes = new ToggleSwitch("Tüm çözünürlük modlarına uygula") { Location = new Point(700, 20), BackColor = Theme.Bg };
            modeInfo = Theme.Label("", Theme.Small, Theme.Muted); modeInfo.Location = new Point(0, 60); modeInfo.AutoSize = true;
            bar.Controls.AddRange(new Control[] { l1, modeCombo, l2, catCombo, l3, search, allModes, modeInfo });
            list = new ScrollPanel { Dock = DockStyle.Fill, BackColor = Theme.Panel };
            var frame = new Card { Dock = DockStyle.Fill, Padding = new Padding(2, 8, 2, 8) };
            frame.Controls.Add(list);
            Controls.Add(frame);
            Controls.Add(bar);

            modeCombo.SelectedIndexChanged += (s, e) => { if (!suppress) Rebuild(); };
            catCombo.SelectedIndexChanged += (s, e) => { if (!suppress) Rebuild(); };
            search.TextChanged += (s, e) => Rebuild();
            allModes.CheckedChanged += (s, e) => { if (suppress) return; Ws.ApplyToAll = allModes.Checked; };
            list.Resize += (s, e) => { foreach (Control c in list.Controls) c.Width = list.ClientSize.Width; list.HorizontalScroll.Visible = false; };
        }

        public KeyMapMode SelectedMode
        {
            get
            {
                var it = Ws.Item;
                var sel = modeCombo.SelectedItem as KeyMapMode;
                if (it == null) return null;
                if (sel != null) { var f = it.FindMode(sel.ModeId); if (f != null) return f; }
                return it.ActiveMode;
            }
        }

        public override void RefreshView()
        {
            suppress = true;
            int keep = SelectedMode != null ? SelectedMode.ModeId : -1;
            modeCombo.Items.Clear();
            var it = Ws.Item;
            if (it != null)
            {
                foreach (var md in it.Modes) modeCombo.Items.Add(md);
                var pick = it.Modes.FirstOrDefault(x => x.ModeId == keep) ?? it.ActiveMode;
                if (pick != null) modeCombo.SelectedItem = pick;
            }
            allModes.Checked = Ws.ApplyToAll;
            allModes.Text = Ws.IsGl7 ? "Tüm düzenlere uygula" : "Tüm çözünürlük modlarına uygula";
            allModes.Invalidate();
            suppress = false;
            scrollPos = -list.AutoScrollPosition.Y;
            Rebuild();
        }

        void Rebuild()
        {
            list.SuspendLayout();
            foreach (Control c in list.Controls.Cast<Control>().ToList()) { list.Controls.Remove(c); c.Dispose(); }
            var mode = SelectedMode;
            if (mode == null)
            {
                list.Controls.Add(NoFileLabel());
                modeInfo.Text = "";
                list.ResumeLayout();
                return;
            }
            var item = mode.Item;
            modeInfo.Text = (item.LastModeId == mode.ModeId ? (Ws.IsGl7 ? "▶ GameLoop 7'de seçili düzen. " : "▶ GameLoop'un son kullandığı mod. ") : "Not: GameLoop'ta seçili olan \"" + (item.ActiveMode != null ? item.ActiveMode.DisplayName : "?") + "\". ") +
                            "Tuşa tıklayıp yeni tuşa basın. Fare yan tuşları otomatik olarak Tuş Yönlendirici'ye yönlendirilir.";
            var mm = Catalog.Match(mode);
            string q = (search.Text ?? "").Trim().ToLowerInvariant();
            string cat = catCombo.SelectedItem as string ?? "Tümü";
            int w = list.ClientSize.Width - (list.VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth);
            int y = 0;
            var lockedCodes = new HashSet<int>();

            // çakışmalı kodlar (görsel uyarı için)
            var codeOwners = new Dictionary<int, HashSet<string>>();
            foreach (var e in mode.Entries)
            {
                GameAction ow; mm.Owner.TryGetValue(e, out ow);
                string key = ow != null ? ow.Id : "e" + e.Index;
                foreach (var s in e.KeySlots)
                {
                    if (s.IsLockSlot || s.DriveIndex >= 0 || !s.Code.HasValue || (e.Type == "RClick" && s.Attr == "AsciiCode")) continue;
                    HashSet<string> set; if (!codeOwners.TryGetValue(s.Code.Value, out set)) codeOwners[s.Code.Value] = set = new HashSet<string>();
                    set.Add(key);
                }
            }
            Func<int?, bool> isConflict = c => c.HasValue && codeOwners.ContainsKey(c.Value) && codeOwners[c.Value].Count > 1;

            foreach (var category in Catalog.Categories)
            {
                if (cat != "Tümü" && cat != category) continue;
                var acts = Catalog.Actions.Where(a => a.Category == category && (q.Length == 0 || a.Name.ToLowerInvariant().Contains(q))).ToList();
                if (acts.Count == 0) continue;
                y = AddHeader(category, y, w);
                foreach (var a in acts) y = AddActionRow(a, mm, mode, y, w, isConflict);
            }

            if (cat == "Tümü" || cat == "Diğer girdiler")
            {
                var others = mm.Unclaimed.Where(e => e.KeySlots.Count > 0 && (q.Length == 0 || e.DisplayName.ToLowerInvariant().Contains(q))).ToList();
                if (others.Count > 0)
                {
                    y = AddHeader("Diğer girdiler (PUBG kataloğuyla eşleşmeyen, dosyadaki özel tuşlar)", y, w);
                    foreach (var e in others) y = AddEntryRow(e, y, w, isConflict);
                }
            }
            list.ResumeLayout();
            if (scrollPos > 0) { list.AutoScrollPosition = new Point(0, scrollPos); scrollPos = 0; }
        }

        int AddHeader(string text, int y, int w)
        {
            var h = new Label { Text = text.ToUpperInvariant(), Font = Theme.F(8f, FontStyle.Bold), ForeColor = Theme.Accent2, BackColor = Theme.Panel, Location = new Point(0, y), Size = new Size(w, 34), Padding = new Padding(18, 12, 0, 0), UseMnemonic = false };
            list.Controls.Add(h);
            return y + 34;
        }

        int AddActionRow(GameAction a, ModeMatch mm, KeyMapMode mode, int y, int w, Func<int?, bool> isConflict)
        {
            var row = new ActionRow(w) { Location = new Point(0, y) };
            var name = Theme.Label(a.Name, Theme.Bold); name.Location = new Point(18, 10);
            row.Controls.Add(name);
            var am = mm.Get(a.Id);
            string sub = a.Hint;
            Color subColor = Theme.Muted;
            int x = 330;
            var tip = new ToolTip();

            if (a.Kind == ActionKind.Context)
            {
                var hosts = Catalog.FindContextHosts(a, mode);
                if (hosts.Count == 0) { sub = "Bu modda bulunamadı."; subColor = Theme.Dim; }
                else
                {
                    sub = "Bağlamsal işlev: aşağıdaki tuş(lar)ın içinde çalışır; o tuşu değiştirirseniz bu işlev de değişir.";
                    foreach (var h in hosts.Take(4))
                    {
                        string t = h.Type == "LClick" ? "Sol Tık" : (h.KeySlots.Where(s => s.Attr == "AsciiCode").Select(s => s.Code).Where(c => c.HasValue).Select(c => KeyCodes.Name(c.Value)).FirstOrDefault() ?? h.ItemName);
                        var chip = new KeyChip(t) { Clickable = false, Muted = true, Location = new Point(x, 13) };
                        GameAction ow; mm.Owner.TryGetValue(h, out ow);
                        tip.SetToolTip(chip, ow != null ? ow.Name : h.DisplayName);
                        row.Controls.Add(chip); x += chip.Width + 8;
                    }
                }
            }
            else if (am == null)
            {
                var b = new Badge("Dosyada yok", Theme.Warn) { Location = new Point(x, 18) };
                row.Controls.Add(b); x += b.Width + 10;
                if (a.Kind == ActionKind.Single)
                {
                    var add = new FlatButton("Görsel Editör'de ekle", ButtonKind.Secondary, Theme.Icon('', "+")) { Height = 30, Location = new Point(x, 14) };
                    add.Click += (s, e) => Main.Visual.BeginAdd(a);
                    row.Controls.Add(add);
                }
                sub = "GameLoop dosyasının bu modunda bu kontrol için bir girdi yok." + (a.Hint != null ? " " + a.Hint : "");
                subColor = Theme.Dim;
            }
            else
            {
                switch (a.Kind)
                {
                    case ActionKind.Single:
                        {
                            var c = am.Code;
                            var chip = new KeyChip(c.HasValue ? KeyCodes.Name(c.Value) : "Atanmadı") { Location = new Point(x, 13), Warning = !c.HasValue || isConflict(c) };
                            chip.Click += (s, e) => Main.AssignAction(a, 0, mode, Ws.ApplyToAll);
                            if (chip.Warning) tip.SetToolTip(chip, c.HasValue ? "Bu tuş başka bir kontrolde de kullanılıyor" : "Atanmamış");
                            row.Controls.Add(chip); x += chip.Width + 8;
                            foreach (var alt in am.AlternateCodes)
                            {
                                var ac = new KeyChip(KeyCodes.Name(alt)) { Clickable = false, Muted = true, Location = new Point(x, 13) };
                                tip.SetToolTip(ac, "Aynı işlev için ek tuş (dosyada ayrı girdi). Diğer girdiler bölümünden değil, Görsel Editör'den düzenlenebilir.");
                                row.Controls.Add(ac); x += ac.Width + 8;
                            }
                            break;
                        }
                    case ActionKind.Direction:
                    case ActionKind.Drive:
                        {
                            var slots = am.DirectionSlots;
                            string[] caps = { "İleri", "Geri", "Sol", "Sağ" };
                            for (int i = 0; i < slots.Count && i < 4; i++)
                            {
                                int idx = i;
                                var c = slots[i].Code;
                                var chip = new KeyChip(c.HasValue ? KeyCodes.Name(c.Value) : "—", caps[i]) { Location = new Point(x, 7), Warning = !c.HasValue || (a.Kind == ActionKind.Direction && isConflict(c)) };
                                chip.Click += (s, e) => Main.AssignAction(a, idx, mode, Ws.ApplyToAll);
                                row.Controls.Add(chip); x += chip.Width + 6;
                            }
                            break;
                        }
                    case ActionKind.MouseLock:
                        {
                            var chip = new KeyChip(am.KeyText) { Location = new Point(x, 13) };
                            chip.Click += (s, e) => Main.AssignAction(a, 0, mode, Ws.ApplyToAll);
                            row.Controls.Add(chip); x += chip.Width + 8;
                            break;
                        }
                    case ActionKind.FixedMouse:
                        {
                            string t = a.Id == "fire" ? "Sol Tık" : a.Id == "view" ? (am.Primary != null && System.Text.RegularExpressions.Regex.IsMatch(am.Primary.Description ?? "", "nişan|aim|瞄准", System.Text.RegularExpressions.RegexOptions.IgnoreCase) ? "Sağ Tık (nişan)" : "Fare hareketi") : "Fare tekerleği";
                            var chip = new KeyChip(t) { Clickable = false, Muted = true, Location = new Point(x, 13) };
                            tip.SetToolTip(chip, "GameLoop bu kontrolü fareye sabitler; dosyada değiştirilebilir bir tuş kodu yoktur.");
                            row.Controls.Add(chip); x += chip.Width + 8;
                            break;
                        }
                }
                if (am.Confidence == MatchConfidence.Guess)
                {
                    var b = new Badge("tahmini eşleşme", Theme.Warn) { Location = new Point(x + 4, 18) };
                    tip.SetToolTip(b, "Bu moddaki girdide açıklama veya bağlam bilgisi yok; varsayılan tuşuna göre eşleştirildi.");
                    row.Controls.Add(b); x += b.Width + 8;
                }
                if (am.Entries.Count > 1 && a.Kind == ActionKind.Single)
                    sub = (sub != null ? sub + "  ·  " : "") + am.Entries.Count + " girdi birlikte güncellenir";
            }
            if (sub != null)
            {
                var sl = Theme.Label(sub, Theme.Small, subColor); sl.Location = new Point(18, 32); sl.AutoSize = false; sl.Size = new Size(300, 20); sl.AutoEllipsis = true;
                tip.SetToolTip(sl, sub);
                row.Controls.Add(sl);
            }
            list.Controls.Add(row);
            return y + row.Height;
        }

        int AddEntryRow(MapEntry e, int y, int w, Func<int?, bool> isConflict)
        {
            var row = new ActionRow(w) { Location = new Point(0, y) };
            var name = Theme.Label(string.IsNullOrWhiteSpace(e.DisplayName) ? "(adsız girdi)" : e.DisplayName, Theme.Bold); name.Location = new Point(18, 10);
            name.AutoSize = false; name.Size = new Size(300, 20); name.AutoEllipsis = true;
            var sub = Theme.Label((e.Type.Length > 0 ? "Tür: " + e.Type + "  ·  " : "") + "konum " + Fmt.Coord(Math.Max(0, e.X)).Substring(0, 5) + ", " + Fmt.Coord(Math.Max(0, e.Y)).Substring(0, 5), Theme.Small, Theme.Muted);
            sub.Location = new Point(18, 32);
            row.Controls.Add(name); row.Controls.Add(sub);
            int x = 330;
            foreach (var s in e.KeySlots)
            {
                var slot = s;
                var chip = new KeyChip(s.Code.HasValue ? KeyCodes.Name(s.Code.Value) : (s.RawValue ?? "—"), e.KeySlots.Count > 1 ? s.Label : null)
                { Location = new Point(x, e.KeySlots.Count > 1 ? 7 : 13), Warning = !s.Code.HasValue || (!s.IsLockSlot && s.DriveIndex < 0 && isConflict(s.Code)) };
                chip.Click += (o, ev) => Main.AssignSlot(e, slot);
                row.Controls.Add(chip); x += chip.Width + 6;
            }
            list.Controls.Add(row);
            return y + row.Height;
        }
    }
}
