using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    // =====================================================================  SORUN TESPİTİ
    public class DiagnosticsPage : Page
    {
        public override string Title { get { return "Sorun Tespiti"; } }
        public override string Subtitle { get { return "Çakışmalar, atanmamış kontroller, geçersiz değerler, koordinat ve çözünürlük sorunları"; } }

        readonly ScrollPanel list;
        readonly Label summary;
        readonly FlatButton fixAll;
        List<Issue> issues = new List<Issue>();

        public DiagnosticsPage(MainForm m) : base(m)
        {
            var bar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Theme.Bg };
            summary = Theme.Label("", Theme.H3); summary.Location = new Point(0, 16);
            fixAll = new FlatButton("Güvenli olanların hepsini düzelt", ButtonKind.Primary, Theme.Icon('', "✓"));
            var rerun = new FlatButton("Yeniden analiz et", ButtonKind.Secondary, Theme.Icon('', "⟳"));
            bar.Controls.Add(summary); bar.Controls.Add(fixAll); bar.Controls.Add(rerun);
            bar.Resize += (s, e) => { fixAll.Location = new Point(bar.Width - fixAll.Width, 8); rerun.Location = new Point(fixAll.Left - rerun.Width - 10, 8); };
            list = new ScrollPanel { Dock = DockStyle.Fill };
            Controls.Add(list); Controls.Add(bar);
            rerun.Click += (s, e) => RefreshView();
            fixAll.Click += (s, e) => FixAll();
            list.Resize += (s, e) => Build();
        }

        public override void RefreshView()
        {
            issues = (Ws.Doc != null && Ws.Apk != null) ? Diagnostics.Analyze(Ws.Doc, Ws.Apk, Main.MakeDiagContext()) : new List<Issue>();
            int er = issues.Count(i => i.Severity == Severity.Error), wa = issues.Count(i => i.Severity == Severity.Warning), inf = issues.Count(i => i.Severity == Severity.Info);
            if (Ws.Doc == null) { summary.Text = "Tuş dosyası yüklenmedi"; summary.ForeColor = Theme.Danger; }
            else { summary.Text = er + " hata  ·  " + wa + " uyarı  ·  " + inf + " bilgi"; summary.ForeColor = er > 0 ? Theme.Danger : wa > 0 ? Theme.Warn : Theme.Ok; }
            fixAll.Enabled = issues.Any(i => i.AutoFixSafe && i.Fix != null);
            Build();
            Main.UpdateBadges();
        }

        void Build()
        {
            list.SuspendLayout();
            foreach (Control c in list.Controls.Cast<Control>().ToList()) { list.Controls.Remove(c); c.Dispose(); }
            int w = list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
            if (w < 300) { list.ResumeLayout(); return; }
            int y = 0;
            if (Ws.Doc != null && issues.Count == 0)
            {
                var ok = new Card(null) { Location = new Point(0, 0), Width = w, Height = 80, Stripe = Theme.Ok };
                var l = Theme.Label("✓ Hiç sorun bulunamadı. Tuş atamalarınız tutarlı görünüyor.", Theme.H3, Theme.Ok); l.Location = new Point(20, 28);
                ok.Controls.Add(l); list.Controls.Add(ok);
            }
            foreach (var iss in issues)
            {
                var issue = iss;
                Color col = iss.Severity == Severity.Error ? Theme.Danger : iss.Severity == Severity.Warning ? Theme.Warn : Theme.Accent;
                var card = new Card(null) { Location = new Point(0, y), Width = w, Stripe = col };
                var badge = new Badge((iss.Severity == Severity.Error ? "HATA" : iss.Severity == Severity.Warning ? "UYARI" : "BİLGİ") + " · " + iss.Category, col) { Location = new Point(18, 14) };
                card.Controls.Add(badge);
                if (!string.IsNullOrEmpty(iss.ModeName)) { var mb = new Badge(iss.ModeName, Theme.Muted) { Location = new Point(badge.Right + 6, 14) }; card.Controls.Add(mb); }
                int textW = w - (iss.Fix != null ? 260 : 40);
                var t = Theme.Label(iss.Title, Theme.Bold); Theme.Wrap(t, textW); t.Location = new Point(18, 44); card.Controls.Add(t);
                var d = Theme.Label(iss.Detail ?? "", Theme.Body, Theme.Muted); Theme.Wrap(d, textW); d.Location = new Point(18, t.Bottom + 4); card.Controls.Add(d);
                int bottom = d.Bottom;
                if (!string.IsNullOrEmpty(iss.Suggestion))
                {
                    var s = Theme.Label("Öneri: " + iss.Suggestion, Theme.Small, Theme.Accent2); Theme.Wrap(s, textW); s.Location = new Point(18, d.Bottom + 6); card.Controls.Add(s); bottom = s.Bottom;
                }
                if (iss.Fix != null)
                {
                    var fb = new FlatButton(iss.FixLabel ?? "Düzelt", iss.AutoFixSafe ? ButtonKind.Accent2 : ButtonKind.Secondary, Theme.Icon('', "✓"));
                    if (fb.Width > 230) fb.Width = 230;
                    fb.Location = new Point(w - fb.Width - 18, 40);
                    fb.Click += (s, e) => ApplyFix(issue);
                    card.Controls.Add(fb);
                }
                card.Height = bottom + 16;
                list.Controls.Add(card);
                y = card.Bottom + 10;
            }
            list.ResumeLayout();
        }

        void ApplyFix(Issue iss)
        {
            try { Ws.Mutate("Sorun düzeltildi: " + iss.Title, d => iss.Fix(d)); }
            catch (Exception ex) { MessageDialog.Error(Main, "Düzeltilemedi", ex.Message); }
        }

        void FixAll()
        {
            var fixes = issues.Where(i => i.AutoFixSafe && i.Fix != null).ToList();
            if (fixes.Count == 0) return;
            if (!MessageDialog.Confirm(Main, "Otomatik düzelt", fixes.Count + " sorun otomatik düzeltilecek. Çakışma gibi tercih gerektiren sorunlar dahil değildir. Değişiklikler önce çalışma kopyasına yapılır; geri alabilirsiniz.", "Düzelt", "Vazgeç", DialogIcon.Question,
                string.Join("\n", fixes.Select(f => "• " + f.Title + (f.FixLabel != null ? "  →  " + f.FixLabel : ""))))) return;
            var failed = new List<string>();
            Ws.Mutate(fixes.Count + " sorun otomatik düzeltildi", d =>
            {
                foreach (var f in fixes) { try { f.Fix(d); } catch (Exception ex) { failed.Add(f.Title + ": " + ex.Message); } }
            });
            if (failed.Count > 0) MessageDialog.Show(Main, "Bazıları düzeltilemedi", "Aşağıdaki sorunlar otomatik düzeltilemedi; önerileri elle uygulayın.", DialogIcon.Warning, new[] { "Tamam" }, 0, string.Join("\n", failed));
        }
    }

    // =====================================================================  YEDEKLER
    public class BackupsPage : Page
    {
        public override string Title { get { return "Yedekler"; } }
        public override string Subtitle { get { return "Her yazmadan önce GameLoop tuş dosyasının birebir kopyası alınır — istediğiniz ana geri dönün"; } }

        readonly DataGridView grid;
        List<BackupInfo> items = new List<BackupInfo>();

        public BackupsPage(MainForm m) : base(m)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.Bg, WrapContents = false };
            Action<string, ButtonKind, string, Action> add = (t, k, gl, a) =>
            {
                var b = new FlatButton(t, k, gl) { Margin = new Padding(0, 4, 8, 0) };
                b.Click += (s, e) => { try { a(); } catch (Exception ex) { MessageDialog.Error(Main, "Hata", ex.Message); } };
                bar.Controls.Add(b);
            };
            add("Şimdi yedek al", ButtonKind.Accent2, Theme.Icon('', "⎘"), () =>
            {
                if (Ws.Disk == null) throw new InvalidOperationException("Yüklü tuş dosyası yok.");
                Ws.Backups.Create(Ws.Disk.Path, "Elle alınan yedek");
                Ws.Write(LogLevel.Success, "Elle yedek alındı");
                RefreshView();
            });
            add("Seçileni geri yükle", ButtonKind.Primary, Theme.Icon('', "↺"), Restore);
            add("Mevcutla karşılaştır", ButtonKind.Secondary, Theme.Icon('', "≠"), Compare);
            add("Klasörde göster", ButtonKind.Secondary, Theme.Icon('', "📁"), () =>
            {
                var b = Sel(); string target = b != null ? b.FilePath : Ws.Backups.Root;
                if (b != null) Process.Start("explorer.exe", "/select,\"" + target + "\""); else Process.Start("explorer.exe", "\"" + target + "\"");
            });
            add("Sil", ButtonKind.Danger, Theme.Icon('', "✕"), () =>
            {
                var b = Sel(); if (b == null) return;
                if (!MessageDialog.Confirm(Main, "Yedeği sil", b + " silinsin mi?", "Sil", "Vazgeç", DialogIcon.Warning)) return;
                Ws.Backups.Delete(b); RefreshView();
            });
            grid = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(grid);
            grid.Columns.Add("t", "Tarih"); grid.Columns.Add("r", "Neden"); grid.Columns.Add("s", "Boyut"); grid.Columns.Add("h", "SHA-256"); grid.Columns.Add("p", "Kaynak dosya");
            grid.Columns[0].FillWeight = 18; grid.Columns[1].FillWeight = 30; grid.Columns[2].FillWeight = 10; grid.Columns[3].FillWeight = 14; grid.Columns[4].FillWeight = 40;
            grid.CellDoubleClick += (s, e) => Compare();
            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(8) };
            card.Controls.Add(grid);
            Controls.Add(card); Controls.Add(bar);
        }

        BackupInfo Sel()
        {
            if (grid.SelectedRows.Count == 0) return null;
            int i = grid.SelectedRows[0].Index;
            return i >= 0 && i < items.Count ? items[i] : null;
        }

        public override void RefreshView()
        {
            items = Ws.Backups.List();
            grid.Rows.Clear();
            foreach (var b in items)
                grid.Rows.Add(b.Time.ToString("dd.MM.yyyy HH:mm:ss"), b.Reason, (b.Size / 1024.0).ToString("0.0") + " KB", b.Sha != null ? b.Sha.Substring(0, 12) : "", b.SourcePath ?? "");
        }

        void Restore()
        {
            var b = Sel(); if (b == null) { MessageDialog.Info(Main, "Seçim yok", "Listeden bir yedek seçin."); return; }
            if (!MessageDialog.Confirm(Main, "Yedeği geri yükle", b + "\n\nGameLoop tuş dosyası bu yedekle değiştirilecek. Mevcut hali de önce yedeklenir." + (Ws.Dirty ? "\n\nUygulanmamış değişiklikleriniz atılacak." : ""), "Geri yükle", "Vazgeç", DialogIcon.Warning)) return;
            if (GameLoopEnv.GameLoopProcesses(false).Count > 0)
            {
                if (!MessageDialog.Confirm(Main, "GameLoop açık", "Geri yükleme için GameLoop kapatılmalı (aksi halde kapanışta üzerine yazar). Şimdi kapatılsın mı?", "Kapat ve geri yükle", "Vazgeç", DialogIcon.Warning)) return;
                Ws.Write(LogLevel.Info, BusyDialog.Run(Main, "GameLoop kapatılıyor…", () => GameLoopEnv.CloseGameLoop()));
            }
            try
            {
                Ws.RestoreBackup(b);
                MessageDialog.Success(Main, "Geri yüklendi", "Yedek GameLoop tuş dosyasına yazıldı ve bayt bayt doğrulandı. GameLoop'u açtığınızda bu tuşlar geçerli olur.");
            }
            catch (Exception ex) { MessageDialog.Error(Main, "Geri yüklenemedi", ex.Message); }
            RefreshView();
        }

        void Compare()
        {
            var b = Sel(); if (b == null || Ws.Doc == null) return;
            try
            {
                var old = b.FilePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? Gl7Store.LoadBackup(b.FilePath, b.SourcePath) : TvmDocument.Load(b.FilePath);
                var diffs = new List<string>();
                foreach (var it in Ws.Doc.Items)
                {
                    var oi = old.FindItem(it.ApkName);
                    if (oi == null) { diffs.Add(it.ApkName + ": yedekte yok"); continue; }
                    foreach (var md in it.Modes)
                    {
                        var om = oi.FindMode(md.ModeId);
                        if (om == null) { diffs.Add(md.DisplayName + ": yedekte yok"); continue; }
                        var a = Catalog.Match(md); var o = Catalog.Match(om);
                        foreach (var act in Catalog.Actions)
                        {
                            var x = a.Get(act.Id); var y = o.Get(act.Id);
                            string kx = x == null ? "yok" : x.KeyText, ky = y == null ? "yok" : y.KeyText;
                            if (kx != ky) diffs.Add(md.Name + " · " + act.Name + ": yedek=" + ky + "  →  şimdi=" + kx);
                        }
                        if (md.Entries.Count != om.Entries.Count) diffs.Add(md.Name + ": girdi sayısı yedek=" + om.Entries.Count + ", şimdi=" + md.Entries.Count);
                    }
                }
                MessageDialog.Show(Main, "Karşılaştırma", diffs.Count == 0 ? "Tuşlar açısından yedek ile şu anki çalışma kopyası aynı." : diffs.Count + " fark bulundu (konum farkları dahil değil).",
                    DialogIcon.Info, new[] { "Tamam" }, 0, diffs.Count > 0 ? string.Join("\n", diffs) : null);
            }
            catch (Exception ex) { MessageDialog.Error(Main, "Karşılaştırılamadı", ex.Message); }
        }
    }

    // =====================================================================  TUŞ YÖNLENDİRİCİ
    public class RemapPage : Page
    {
        public override string Title { get { return "Tuş Yönlendirici"; } }
        public override string Subtitle { get { return "Fare yan tuşları, orta tık, tekerlek ve kombinasyonlar → GameLoop'un tanıdığı tek bir tuşa (1'e 1)"; } }

        readonly ToggleSwitch enable, onlyGl;
        readonly DataGridView grid;
        readonly ListBox events;
        readonly Label state;

        public RemapPage(MainForm m) : base(m)
        {
            var top = new Card("Nasıl çalışır") { Dock = DockStyle.Top, Height = 176 };
            var txt = Theme.Label("GameLoop'un tuş dosyası yalnızca klavye tuşlarını ve sağ tıkı kabul eder. Fare yan tuşları, orta tık, tekerlek ve Ctrl+Q gibi kombinasyonlar için bu yönlendirici, GameLoop penceresi öndeyken basışı yakalar ve yerine GameLoop'un bildiği tek bir tuşa basar.\n" +
                "• Makro yoktur: her basış tek basışa, her bırakış tek bırakışa çevrilir (otomatik ateş, tekrar, sekme kontrolü bilerek yoktur).\n" +
                "• Bu uygulama açıkken çalışır. Oyunda denemeden önce aşağıdaki test alanında olayların geldiğini görün.\n" +
                "• Önemli: PUBG Mobile'ın emülatör kuralları üçüncü taraf giriş yazılımları konusunda katıdır. Birebir yönlendirme makro değildir, ancak kullanım sorumluluğu size aittir; yalnızca GameLoop dosyasıyla yapılan atamalar risksizdir.", Theme.Body, Theme.Muted);
            txt.Location = new Point(16, 44); top.Controls.Add(txt);
            top.Resize += (s, e) => { Theme.Wrap(txt, top.Width - 32); top.Height = txt.Bottom + 16; };

            var ctl = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Theme.Bg };
            enable = new ToggleSwitch("Yönlendirici etkin") { Location = new Point(0, 16), BackColor = Theme.Bg };
            onlyGl = new ToggleSwitch("Yalnızca GameLoop penceresi öndeyken") { Location = new Point(200, 16), BackColor = Theme.Bg };
            state = Theme.Label("", Theme.Bold, Theme.Muted); state.Location = new Point(onlyGl.Right + 20, 20);
            var addB = new FlatButton("Kural ekle", ButtonKind.Accent2, Theme.Icon('', "+"));
            var delB = new FlatButton("Seçili kuralı sil", ButtonKind.Danger);
            var togB = new FlatButton("Aç / kapat", ButtonKind.Secondary);
            ctl.Controls.AddRange(new Control[] { enable, onlyGl, state, addB, delB, togB });
            ctl.Resize += (s, e) => { addB.Location = new Point(ctl.Width - addB.Width, 10); delB.Location = new Point(addB.Left - delB.Width - 8, 10); togB.Location = new Point(delB.Left - togB.Width - 8, 10); };

            var split = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg };
            var right = new Card("Test alanı (canlı olaylar)") { Dock = DockStyle.Right, Width = 360, Padding = new Padding(10, 44, 10, 10) };
            events = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Panel, ForeColor = Theme.Accent2, BorderStyle = BorderStyle.None, Font = Theme.Mono, IntegralHeight = false };
            right.Controls.Add(events);
            var gcard = new Card { Dock = DockStyle.Fill, Padding = new Padding(8) };
            grid = new DataGridView { Dock = DockStyle.Fill };
            Theme.StyleGrid(grid);
            grid.Columns.Add("f", "Basılan"); grid.Columns.Add("t", "GameLoop'a giden tuş"); grid.Columns.Add("n", "Not"); grid.Columns.Add("e", "Durum");
            gcard.Controls.Add(grid);
            var spacer = new Panel { Dock = DockStyle.Right, Width = 12, BackColor = Theme.Bg };
            split.Controls.Add(gcard); split.Controls.Add(spacer); split.Controls.Add(right);
            Controls.Add(split); Controls.Add(ctl); Controls.Add(top);

            enable.CheckedChanged += (s, e) => SetActive(enable.Checked);
            onlyGl.CheckedChanged += (s, e) => { Ws.Settings.RemapOnlyInGameLoop = onlyGl.Checked; Ws.Settings.Save(); Main.Remap.OnlyInGameLoop = onlyGl.Checked; };
            addB.Click += (s, e) => NewRule();
            delB.Click += (s, e) =>
            {
                if (grid.SelectedRows.Count == 0) return;
                int i = grid.SelectedRows[0].Index;
                if (i < 0 || i >= Ws.Settings.RemapRules.Count) return;
                Ws.Settings.RemapRules.RemoveAt(i); Save();
            };
            togB.Click += (s, e) =>
            {
                if (grid.SelectedRows.Count == 0) return;
                int i = grid.SelectedRows[0].Index;
                if (i < 0 || i >= Ws.Settings.RemapRules.Count) return;
                Ws.Settings.RemapRules[i].Enabled = !Ws.Settings.RemapRules[i].Enabled; Save();
            };
        }

        void SetActive(bool on)
        {
            try
            {
                Main.Remap.OnlyInGameLoop = Ws.Settings.RemapOnlyInGameLoop;
                Main.Remap.SetRules(Ws.Settings.RemapRules);
                if (on) { Main.Remap.Start(); Ws.Write(LogLevel.Success, "Tuş Yönlendirici başlatıldı (" + Ws.Settings.RemapRules.Count(r => r.Enabled) + " kural)"); }
                else { Main.Remap.Stop(); Ws.Write(LogLevel.Info, "Tuş Yönlendirici durduruldu"); }
            }
            catch (Exception ex)
            {
                MessageDialog.Error(Main, "Yönlendirici başlatılamadı", ex.Message);
                enable.Checked = false;
            }
            UpdateState();
        }

        void UpdateState()
        {
            state.Text = Main.Remap.Active ? "● Çalışıyor" : "○ Kapalı";
            state.ForeColor = Main.Remap.Active ? Theme.Ok : Theme.Muted;
        }

        public void AddRule(RemapRule r)
        {
            Ws.Settings.RemapRules.RemoveAll(x => x.From == r.From && x.Mods == r.Mods);
            Ws.Settings.RemapRules.Add(r);
            Save();
            Ws.Write(LogLevel.Info, "Yönlendirme kuralı eklendi: " + r.FromText + " → " + r.ToText);
        }

        void NewRule()
        {
            int from, to; Mods mods;
            using (var d = new KeyCaptureDialog("Yönlendirme: kaynak", "Basacağınız tuş / fare tuşu / kombinasyon", true, true))
            {
                if (d.ShowDialog(Main) != DialogResult.OK) return;
                from = d.Code; mods = d.Modifiers;
            }
            if (from == KeyCodes.MouseRight) { MessageDialog.Info(Main, "Sağ tık", "Sağ tık GameLoop'ta zaten doğrudan atanabilir; Tuş Atamaları sayfasını kullanın."); return; }
            using (var d = new KeyCaptureDialog("Yönlendirme: hedef", "GameLoop'a gönderilecek klavye tuşu", false, false, true))
            {
                if (d.ShowDialog(Main) != DialogResult.OK) return;
                to = d.Code;
            }
            if (from == to && mods == Mods.None) return;
            string note = null;
            if (Ws.Item != null && Ws.Item.ActiveMode != null)
            {
                var mm = Catalog.Match(Ws.Item.ActiveMode);
                var owner = mm.Actions.Values.FirstOrDefault(a => a.Code == to);
                if (owner != null) note = owner.Action.Name;
            }
            AddRule(new RemapRule { From = from, Mods = (int)mods, To = to, Enabled = true, Note = note ?? "" });
        }

        void Save()
        {
            Ws.Settings.Save();
            Main.Remap.SetRules(Ws.Settings.RemapRules);
            RefreshView();
        }

        public void OnRemapEvent(string s)
        {
            events.Items.Insert(0, DateTime.Now.ToString("HH:mm:ss.fff") + "  " + s);
            while (events.Items.Count > 200) events.Items.RemoveAt(events.Items.Count - 1);
        }

        public override void RefreshView()
        {
            grid.Rows.Clear();
            foreach (var r in Ws.Settings.RemapRules)
            {
                int i = grid.Rows.Add(r.FromText, r.ToText, r.Note ?? "", r.Enabled ? "Etkin" : "Kapalı");
                if (!r.Enabled) grid.Rows[i].DefaultCellStyle.ForeColor = Theme.Dim;
            }
            onlyGl.Checked = Ws.Settings.RemapOnlyInGameLoop;
            enable.Checked = Main.Remap.Active;
            UpdateState();
        }
    }

    // =====================================================================  GÜNLÜK VE YARDIM
    public class LogPage : Page
    {
        public override string Title { get { return "Günlük ve Yardım"; } }
        public override string Subtitle { get { return "Yapılan her işlemin kaydı ve uygulamanın GameLoop ile nasıl çalıştığı"; } }

        readonly ListBox log;

        public LogPage(MainForm m) : base(m)
        {
            var help = new Card("GameLoop entegrasyonu nasıl çalışır?") { Dock = DockStyle.Right, Width = 430, Padding = new Padding(16, 44, 16, 12) };
            var tb = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Muted, Font = Theme.Body, ScrollBars = RichTextBoxScrollBars.Vertical };
            tb.Text =
"1) Tuşların saklandığı yer\n" +
"GameLoop, her sanal makine için tuş atamalarını %APPDATA%\\AndroidTbox\\TVM_<id>.xml dosyasında tutar (ana makine: TVM_100.xml). Her oyun bir <Item>, her çözünürlük için bir <KeyMapMode> içerir. Tuşlar Windows tuş kodlarıyla (W=87), konumlar ekranın 0–1 oranıyla saklanır.\n\n" +
"2) Neden GameLoop kapalıyken yazılır?\n" +
"GameLoop emülatörü kapanırken bu dosyayı bellekteki haliyle yeniden yazar. Açıkken yapılan değişiklik bu yüzden kaybolur. Uygulama, emülatör açıksa yazmayı reddeder ve kapatmayı önerir.\n\n" +
"3) Güvenlik\n" +
"• Her yazmadan önce birebir yedek alınır.\n" +
"• Yalnızca değişen değerler değiştirilir; dosyanın geri kalanı bayt bayt aynı kalır.\n" +
"• Yazdıktan sonra dosya geri okunur ve her tuş/konum değeri doğrulanır; uyuşmazlıkta yedek geri yüklenir.\n\n" +
"4) Kalıcılık testi\n" +
"Uygulamadan sonra GameLoop'u açıp kapattığınızda dosya yeniden okunur. GameLoop ayarlarınızı koruduysa \"Doğrulandı\", üzerine yazdıysa hangi değerlerin değiştiği bildirilir. Sunucudan gelen akıllı tuş güncellemeleri buna yol açabilir; \"dosyayı kilitle\" seçeneği bunu engeller.\n\n" +
"5) Çözünürlük modları\n" +
"GameLoop motor çözünürlüğüne göre farklı bir mod kullanır. Tuş atamaları varsayılan olarak tüm modlara uygulanır; Sorun Tespiti modlar arası farkları bulup eşitler.\n\n" +
"6) Desteklenmeyenler (açıkça)\n" +
"• Sol tık GameLoop'ta ateşe sabittir.\n" +
"• Orta tık / fare yan tuşları / tekerlek için GameLoop dosyasında doğrulanmış kod yoktur; bunlar Tuş Yönlendirici ile çalışır.\n" +
"• Dokunma tuşlarının boyutu yoktur; yalnızca joystick gibi alanlı kontrollerin yarıçapı ayarlanır.\n" +
"• GameLoop'un yeni \"Tenstore Android Connect\" tabanlı sürümleri farklı bir dosya kullanıyorsa uygulama dosyayı bulamaz ve bunu bildirir; hiçbir şeyi başarılı gibi göstermez.\n\n" +
"Dosyalar: ayarlar, profiller, yedekler ve günlük %APPDATA%\\KeyLoopStudio klasöründedir.";
            help.Controls.Add(tb);
            var card = new Card("İşlem günlüğü") { Dock = DockStyle.Fill, Padding = new Padding(10, 44, 10, 10) };
            log = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Panel, BorderStyle = BorderStyle.None, Font = Theme.Mono, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 22, IntegralHeight = false, HorizontalScrollbar = true };
            log.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                var le = (LogEntry)log.Items[e.Index];
                using (var b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Theme.Panel3 : Theme.Panel)) e.Graphics.FillRectangle(b, e.Bounds);
                Color c = le.Level == LogLevel.Error ? Theme.Danger : le.Level == LogLevel.Warning ? Theme.Warn : le.Level == LogLevel.Success ? Theme.Ok : Theme.Text;
                TextRenderer.DrawText(e.Graphics, le.ToString(), log.Font, new Rectangle(e.Bounds.X + 6, e.Bounds.Y, 4000, e.Bounds.Height), c, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
            card.Controls.Add(log);
            var spacer = new Panel { Dock = DockStyle.Right, Width = 12, BackColor = Theme.Bg };
            Controls.Add(card); Controls.Add(spacer); Controls.Add(help);
        }

        public void Append(LogEntry e)
        {
            log.Items.Insert(0, e);
            while (log.Items.Count > 1000) log.Items.RemoveAt(log.Items.Count - 1);
        }

        public override void RefreshView() { }
    }
}
