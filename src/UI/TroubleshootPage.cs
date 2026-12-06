using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    /// <summary>Belirtiye göre sorun giderici: kontrol et → otomatik düzelt → GameLoop'a uygula → oyunda dene.</summary>
    public class TroubleshootPage : Page
    {
        public override string Title { get { return "Sorun Giderici"; } }
        public override string Subtitle { get { return "Ne oluyor? Seçin — program nedenlerini düzeninizde kontrol edip düzeltsin"; } }

        class Check
        {
            public bool Ok; public string Text; public string FixLabel; public Action<TvmDocument> Fix; public Action Action; public string ActionLabel;
        }
        class Symptom
        {
            public string Id, Title, Sub, Glyph;
            public Func<KeyMapMode, List<Check>> Run;
            public string Guide;     // otomatik çözülemeyen adımlar
        }

        readonly List<Symptom> symptoms = new List<Symptom>();
        readonly FlowLayoutPanel list;
        readonly ScrollPanel detail;
        Symptom current;

        public TroubleshootPage(MainForm m) : base(m)
        {
            var left = new Panel { Dock = DockStyle.Left, Width = 330, BackColor = Theme.Bg, Padding = new Padding(0, 0, 14, 0) };
            var quick = new FlatButton("Tek tıkla onar", ButtonKind.Primary, Theme.Icon('', "✓")) { Dock = DockStyle.Top, Height = 46 };
            quick.Click += (s, e) => QuickRepair();
            var note = Theme.Label("Bilinen tüm düzen hatalarını (eksik/bozuk düzen, fare ayarı, boş tuş) düzeltip GameLoop'a uygular. Önce yedek alınır.", Theme.Small, Theme.Muted);
            note.Dock = DockStyle.Top; note.AutoSize = false; note.Height = 46; note.Padding = new Padding(2, 6, 2, 0);
            list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(0, 8, 0, 0) };
            left.Controls.Add(list); left.Controls.Add(note); left.Controls.Add(quick);
            detail = new ScrollPanel { Dock = DockStyle.Fill };
            Controls.Add(detail); Controls.Add(left);
            detail.Resize += (s, e) => Build();
            Define();
            foreach (var sy in symptoms)
            {
                var b = new NavButton(sy.Title, sy.Glyph) { Width = 312, Height = 50, BackColor = Theme.Bg, Margin = new Padding(0, 0, 0, 4) };
                var sym = sy;
                b.Click += (s, e) => { current = sym; foreach (NavButton x in list.Controls) { x.Selected = x == b; x.Invalidate(); } Build(); };
                list.Controls.Add(b);
            }
        }

        // ------------------------------------------------------------------ kontroller
        Issue Find(KeyMapMode mode, Func<Issue, bool> pred)
        {
            return Diagnostics.Analyze(Ws.Doc, Ws.Apk, Main.MakeDiagContext()).FirstOrDefault(i => i.ModeName == mode.DisplayName && pred(i));
        }

        Check FromIssue(KeyMapMode mode, Func<Issue, bool> pred, string okText)
        {
            var i = Find(mode, pred);
            if (i == null) return new Check { Ok = true, Text = okText };
            return new Check { Ok = false, Text = i.Title + " — " + i.Detail.Split('\n')[0], FixLabel = i.FixLabel, Fix = i.Fix };
        }

        Check Layout(KeyMapMode mode) { return FromIssue(mode, i => i.Category == "Bozuk düzen", "Düzen eksiksiz: tuşlar oyundaki duruma göre çalışacak bağlam bilgilerine sahip."); }
        Check AutoActive(KeyMapMode mode) { return FromIssue(mode, i => i.Category == "Fare" && i.Title.StartsWith("Fare bakışı"), "Fare bakışı / ateş ayarları resmi düzenle uyumlu."); }
        /// <summary>Ham fare girişi: iki yönlü. Açık (1) = fare kilitliyken bakış çalışır (önerilen, resmi değer).</summary>
        Check RawInput(KeyMapMode mode)
        {
            var e = mode.Entries.FirstOrDefault(x => x.Type == "RClick");
            if (e == null) return new Check { Ok = true, Text = "Fare bakış girdisi yok." };
            bool on = e.Get("Raw") != "0";
            string apk = mode.Item.ApkName; int mid = mode.ModeId, idx = e.Index;
            if (on) return new Check { Ok = true, Text = "Ham fare girişi açık (resmi değer). Fare kilitliyken kamerayı bu ayar çevirir; kapatmayın." };
            return new Check { Ok = false, Text = "Ham fare girişi KAPALI: fare kilitliyken kamera sağa sola dönmez. Resmi değere (açık) döndürün.",
                FixLabel = "Ham girişi aç", Fix = d => { var x = Editor.Find(d, apk, mid, idx); if (x != null) Editor.SetAttr(d, x, "Raw", "1"); } };
        }
        Check ZeroKey(KeyMapMode mode) { return FromIssue(mode, i => i.Title.StartsWith("Tuşu olmayan"), "Tuşu boş dokunma noktası yok."); }

        Check Action(KeyMapMode mode, string id, string label)
        {
            var mm = Catalog.Match(mode); var am = mm.Get(id);
            if (am == null) return new Check { Ok = false, Text = label + " için düzende bir tuş yok." };
            bool ctx = am.Entries.Any(e => e.Switches.Count > 0);
            return new Check { Ok = ctx || am.Action.Kind != ActionKind.Single, Text = label + ": " + am.KeyText + (ctx ? " (bağlamlı — doğru düğmeye basar)" : " (bağlam bilgisi yok — oyunda yanlış düğmeye basabilir)") };
        }

        Check Hud()
        {
            return new Check
            {
                Ok = true, Text = "PUBG'nin kendi kontrol düzeni (oyun içi HUD) varsayılan olmalı — bunu program göremez, aşağıdaki adımla kontrol edin.",
                ActionLabel = "Görsel Editör'de karşılaştır", Action = () => Main.Show(Main.Visual)
            };
        }

        Check Lock(KeyMapMode mode)
        {
            var am = Catalog.Match(mode).Get("mouselock");
            string k = am == null ? "—" : am.KeyText;
            return new Check
            {
                Ok = am != null, Text = "Fare kilidi tuşu: " + k + (k.Contains("~") ? "  (Türkçe Q klavyede 1'in solundaki \" é tuşu)" : ""),
                ActionLabel = "Kilit tuşunu değiştir", Action = () => Main.AssignAction(Catalog.Get("mouselock"), 0, mode, true)
            };
        }

        /// <summary>Fare bakış (RClick) girdisinde denenebilir bir ayar: mevcut değeri gösterir, "Dene" ile değiştirir.</summary>
        Check ViewAttr(KeyMapMode mode, string attr, string val, string label, string why)
        {
            var e = mode.Entries.FirstOrDefault(x => x.Type == "RClick");
            if (e == null) return new Check { Ok = true, Text = label + ": fare bakış girdisi yok." };
            string cur = e.Get(attr) ?? "(yok)";
            if (cur == val) return new Check { Ok = true, Text = label + " = " + cur + " (denendi)" };
            string apk = mode.Item.ApkName; int mid = mode.ModeId, idx = e.Index;
            return new Check { Ok = false, Text = label + " = " + cur + ". Deneme: " + why + " İşe yaramazsa Geri al / Yedekler.",
                FixLabel = "Dene: " + val, Fix = d => { var x = Editor.Find(d, apk, mid, idx); if (x != null) Editor.SetAttr(d, x, attr, val); } };
        }

        Check Persist()
        {
            var c = Ws.Check;
            if (c == null) return new Check { Ok = true, Text = "Henüz bu programdan uygulama yapılmadı." };
            return new Check { Ok = c.Status != "GameLoop değiştirdi", Text = "Kalıcılık: " + c.Status + " — " + c.Detail.Split('\n')[0] };
        }

        void Define()
        {
            const string hud =
                "PUBG'de Ayarlar → Kontroller → Özelleştir → Sıfırla (ya da varsayılan Düzen 1). GameLoop'un akıllı tuşları PUBG'nin varsayılan düğme yerlerine dokunur; " +
                "düğmeleri oyunda yer değiştirdiyseniz tuş başka düğmeye basar (ör. C → yatma). Düzeninizi korumak istiyorsanız: maçtayken Görsel Editör → Ekranı yakala → tuş balonunu oyundaki doğru düğmenin üstüne sürükleyin → GameLoop'a Uygula.";
            symptoms.Add(new Symptom { Id = "wrongbtn", Title = "Tuş yanlış hareketi yapıyor", Glyph = Theme.Icon('', "!"),
                Sub = "Ör. C'ye basınca eğilmek yerine yatıyor, F başka bir şey yapıyor.",
                Run = md => new List<Check> { Layout(md), Action(md, "crouch", "Eğilme"), Action(md, "prone", "Yatma"), ZeroKey(md), Hud() }, Guide = hud });
            symptoms.Add(new Symptom { Id = "scope", Title = "Nişan / dürbün çalışmıyor", Glyph = Theme.Icon('', "◎"),
                Sub = "Sağ tıkla dürbün açılmıyor ya da sağ tık kamerayı çeviriyor.",
                Run = md => new List<Check> {
                    Layout(md),
                    md.Entries.Any(e => e.KeySlots.Any(s => s.Code == KeyCodes.MouseRight))
                        ? new Check { Ok = true, Text = "Sağ tık dürbün girdisi var." }
                        : new Check { Ok = false, Text = "Sağ tıkla dürbün açan girdi bu düzende YOK. Sağ tık bu yüzden yalnızca kamerayı sürükler." },
                    Lock(md), Hud() },
                Guide = "Dürbün, fare kilitliyken çalışır: önce oyuna tıklayın, sonra fare kilidi tuşuna basın (imleç kaybolmalı). " + hud });
            symptoms.Add(new Symptom { Id = "mousewalk", Title = "Fareyi oynatınca karakter kendi kendine hareket ediyor", Glyph = Theme.Icon('', "⇄"),
                Sub = "Fare hareketiyle karakter yürüyor, kamera kayıyor.",
                Run = md => new List<Check> { RawInput(md), FromIssue(md, i => i.Title.StartsWith("WASD joystick"), "WASD joystick resmi konumda."), AutoActive(md), ZeroKey(md), Layout(md), Lock(md),
                    ViewAttr(md, "MouseResetTime", "3000", "Sanal parmak sıfırlama süresi", "Her sıfırlamada kamera sıçrayabilir; süreyi 3 sn'ye uzatır (az sıçrama)."),
                    ViewAttr(md, "RawInputOffset", "0.300000", "Sürükleme mesafesi", "Parmağın kenara çarpıp sıfırlanmasını azaltır (0.15 → 0.30)."),
                    },
                Guide = "Fare kilitliyken kameranın dönmesi normaldir. Karakterin yürümesi normal değildir: yukarıdaki düzeltmelerden sonra GameLoop'u tam ekran yapıp oyuna bir kez tıklayın ve fare kilidi tuşuna basın. Ekran kayıt programları (Bandicam vb.) oyunun önünde açık kalmasın." });
            symptoms.Add(new Symptom { Id = "sprint", Title = "Koşmuyor / zıplamıyor / eğilmiyor", Glyph = Theme.Icon('', "»"),
                Sub = "Shift, Space veya C oyunda hiçbir şey yapmıyor.",
                Run = md => new List<Check> { Layout(md), Action(md, "sprint", "Koşma"), Action(md, "jump", "Zıplama"), Action(md, "crouch", "Eğilme"), Hud() }, Guide = hud });
            symptoms.Add(new Symptom { Id = "cursor", Title = "İmleç gitmiyor / fare kilitlenmiyor", Glyph = Theme.Icon('\uE8B0', "⌖"),
                Sub = "Fare imleci ekranda kalıyor, kamera fareyle dönmüyor.",
                Run = md => new List<Check> { Lock(md),
                    md.Entries.Any(e => e.Get("LOCK_AsciiCode2") == "17") ? new Check { Ok = true, Text = "İkinci kilit tuşu: Ctrl (resmi düzende vardır)." } : new Check { Ok = true, Text = "Bu düzende ikinci kilit tuşu (Ctrl) yok." },
                    AutoActive(md) },
                Guide = "1) Oyun ekranına bir kez sol tıklayın (klavye oyuna geçsin).  2) Fare kilidi tuşuna bir kez basıp bırakın — imleç kaybolur; tekrar basınca geri gelir.  " +
                        "Kilit tuşu \"~\" (kod 192) Türkçe Q klavyede 1'in solundaki \" é tuşudur; klavye düzeniniz farklıysa bu tuş başka yerde olabilir. En kolayı: yukarıdan \"Kilit tuşunu değiştir\" ile F8 gibi kesin bildiğiniz bir tuş seçip GameLoop'a uygulayın." });
            symptoms.Add(new Symptom { Id = "web", Title = "Hâlâ olmuyor: bilinen GameLoop çözümleri", Glyph = Theme.Icon('\uE721', "?"),
                Sub = "İnternette bu sorunlar için önerilen, GameLoop'un kendi ayarlarıyla yapılan çözümler (sırayla deneyin).",
                Run = md => new List<Check> { Layout(md), RawInput(md), FromIssue(md, i => i.Title.StartsWith("WASD joystick"), "WASD joystick resmi konumda."), Persist() },
                Guide =
                    "1) FAREYİ PENCEREYE KİLİTLE: GameLoop Ayarlar → Klavye → \"Oyun çalışırken fareyi pencerede kilitle\" seçeneğini açın. Fare pencereden kaçarsa kilit bozulur, fare parmak gibi davranıp joystick'i oynatır.\n\n" +
                    "2) JOYSTICK'İ YENİDEN KOY VE KALİBRE ET: Kamera kendi kendine kayıyorsa joystick'in merkezi kaymıştır. GameLoop tuş editöründe WASD kontrolünü silin, yenisini oyundaki joystick'in tam ortasına koyun; kalibrasyon seçeneği varsa nötr merkezi ayarlayın; Kaydet.\n\n" +
                    "3) GAMELOOP DÜZENİNİ SIFIRLA: GameLoop tuş panelinde PUBG için Varsayılan / Sıfırla seçeneğini seçin, kaydedin ve oyunu yeniden başlatın. Bozuk veya uyumsuz akıllı düzen, kameranın fareyi doğru yakalamasını engelleyebilir.\n\n" +
                    "4) AKILLI DÜZEN ÜZERİNE YAZIYORSA: Tuş atama modunu Akıllı (Smart) yerine Özel (Custom) yapın; GameLoop düzeninizi otomatik değiştirmeyi bırakır.\n\n" +
                    "Her adımdan sonra Eğitim Alanı'nda deneyin: fareyle tam dönüş, sağ tık dürbün, W A S D, C, Z, R." });
            symptoms.Add(new Symptom { Id = "wasd", Title = "WASD ile yürümüyor", Glyph = Theme.Icon('', "⌨"),
                Sub = "Karakter W A S D'ye tepki vermiyor.",
                Run = md => new List<Check> { RawInput(md), FromIssue(md, i => i.Title.StartsWith("WASD joystick"), "WASD joystick resmi konumda."), Action(md, "move", "Hareket (WASD)"), Layout(md) },
                Guide = "Klavye büyük olasılıkla başka bir pencereye yazıyor: oyun ekranına bir kez tıklayın. GameLoop'u tam ekran kullanın; önünde başka pencere (kayıt programı, tarayıcı) olmasın." });
            symptoms.Add(new Symptom { Id = "lost", Title = "Ayarlarım kayboluyor / eski haline dönüyor", Glyph = Theme.Icon('', "↺"),
                Sub = "GameLoop'u açıp kapatınca değişiklikler gidiyor.",
                Run = md => new List<Check> { Persist(),
                    new Check { Ok = !(Ws.IsGl7 && md.Name.StartsWith("Smart")), Text = Ws.IsGl7 && md.Name.StartsWith("Smart") ? "Düzenlediğiniz \"Smart key layout\" sunucudaki resmi düzenden türetilir; GameLoop güncellemesi onu yeniden yazabilir." : "Kendi düzeninizi düzenliyorsunuz." } },
                Guide = "Değişikliklerin kalıcı olması için GameLoop'ta kendi düzeninizi (ör. \"Özelleştirilmiş Dizilim\") seçin ve onu düzenleyin; ya da GameLoop değiştirdiğinde Yedekler'den son yedeği geri yükleyin." });
        }

        // ------------------------------------------------------------------ arayüz
        KeyMapMode ActiveMode { get { var it = Ws.Item; return it == null ? null : it.ActiveMode; } }

        public override void RefreshView()
        {
            if (current == null && symptoms.Count > 0)
            {
                current = symptoms[0];
                var nb = list.Controls.OfType<NavButton>().FirstOrDefault(); if (nb != null) { nb.Selected = true; nb.Invalidate(); }
            }
            Build();
        }

        void Build()
        {
            detail.SuspendLayout();
            foreach (Control c in detail.Controls.Cast<Control>().ToList()) { detail.Controls.Remove(c); c.Dispose(); }
            int w = detail.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
            var mode = ActiveMode;
            if (w < 300 || current == null) { detail.ResumeLayout(); return; }
            if (mode == null) { detail.Controls.Add(NoFileLabel()); detail.ResumeLayout(); return; }

            var head = new Card(null) { Location = new Point(0, 0), Width = w };
            var t = Theme.Label(current.Title, Theme.H2); t.Location = new Point(18, 14); head.Controls.Add(t);
            var s = Theme.Label(current.Sub + "   ·   Kontrol edilen düzen: " + mode.DisplayName + " (GameLoop'ta seçili olan)", Theme.Body, Theme.Muted);
            Theme.Wrap(s, w - 36); s.Location = new Point(18, 44); head.Controls.Add(s);
            head.Height = s.Bottom + 14;
            detail.Controls.Add(head);
            int y = head.Bottom + 12;

            List<Check> checks;
            try { checks = current.Run(mode); }
            catch (Exception ex) { checks = new List<Check> { new Check { Ok = false, Text = "Kontrol yapılamadı: " + ex.Message } }; }

            var fixable = checks.Where(c => !c.Ok && c.Fix != null).ToList();
            foreach (var c in checks)
            {
                var chk = c;
                var card = new Card(null) { Location = new Point(0, y), Width = w, Stripe = c.Ok ? Theme.Ok : Theme.Danger };
                var ic = new Label { Text = c.Ok ? "✓" : "✗", Font = Theme.F(16f, FontStyle.Bold), ForeColor = c.Ok ? Theme.Ok : Theme.Danger, Location = new Point(18, 12), AutoSize = true };
                card.Controls.Add(ic);
                int tw = w - 90 - ((c.Fix != null && !c.Ok) || c.Action != null ? 240 : 0);
                var l = Theme.Label(c.Text, Theme.Body); Theme.Wrap(l, tw); l.Location = new Point(52, 16); card.Controls.Add(l);
                int bottom = l.Bottom;
                if (!c.Ok && c.Fix != null)
                {
                    var fb = new FlatButton(c.FixLabel ?? "Düzelt", ButtonKind.Accent2, Theme.Icon('', "✓"));
                    if (fb.Width > 228) fb.Width = 228;
                    fb.Location = new Point(w - fb.Width - 16, 10);
                    fb.Click += (o, e) => ApplyFixes(new List<Check> { chk });
                    card.Controls.Add(fb); bottom = Math.Max(bottom, fb.Bottom);
                }
                else if (c.Action != null)
                {
                    var ab = new FlatButton(c.ActionLabel, ButtonKind.Secondary);
                    if (ab.Width > 228) ab.Width = 228;
                    ab.Location = new Point(w - ab.Width - 16, 10);
                    ab.Click += (o, e) => chk.Action();
                    card.Controls.Add(ab); bottom = Math.Max(bottom, ab.Bottom);
                }
                card.Height = bottom + 14;
                detail.Controls.Add(card);
                y = card.Bottom + 8;
            }

            if (fixable.Count > 0)
            {
                var all = new FlatButton("Bulunan " + fixable.Count + " sorunu düzelt ve GameLoop'a uygula", ButtonKind.Primary, Theme.Icon('', "✓")) { Location = new Point(0, y + 4), Height = 42 };
                all.Click += (o, e) => ApplyFixes(fixable);
                detail.Controls.Add(all);
                y = all.Bottom + 12;
            }

            if (!string.IsNullOrEmpty(current.Guide))
            {
                var g = new Card("Oyunda yapmanız gerekenler") { Location = new Point(0, y), Width = w, Stripe = Theme.Accent };
                var gl = Theme.Label(current.Guide, Theme.Body, Theme.Muted); Theme.Wrap(gl, w - 36); gl.Location = new Point(18, 44); g.Controls.Add(gl);
                g.Height = gl.Bottom + 16;
                detail.Controls.Add(g);
                y = g.Bottom + 12;
            }

            var test = new Card("Sonra test edin") { Location = new Point(0, y), Width = w };
            var tl = Theme.Label("1) GameLoop'u açın, PUBG'ye girin, tam ekran yapın.  2) Oyun ekranına bir kez tıklayın.  3) Fare kilidi tuşuna basın (imleç kaybolmalı).  4) Sorunu yeniden deneyin. Düzelmediyse buraya dönüp başka bir belirti seçin; istediğiniz an Yedekler'den eski hale dönebilirsiniz.", Theme.Body, Theme.Muted);
            Theme.Wrap(tl, w - 36); tl.Location = new Point(18, 44); test.Controls.Add(tl);
            test.Height = tl.Bottom + 16;
            detail.Controls.Add(test);
            detail.ResumeLayout();
        }

        void ApplyFixes(List<Check> fixes)
        {
            var list2 = fixes.Where(f => f.Fix != null).ToList();
            if (list2.Count == 0) return;
            try
            {
                Ws.Mutate("Sorun Giderici: " + string.Join(", ", list2.Select(f => f.FixLabel ?? "düzeltme")), d => { foreach (var f in list2) f.Fix(d); });
            }
            catch (Exception ex) { MessageDialog.Error(Main, "Düzeltilemedi", ex.Message); return; }
            Main.ApplyChanges();
            Build();
        }

        /// <summary>Etkin düzen için bilinen tüm güvenli/önerilen düzeltmeler + uygula.</summary>
        void QuickRepair()
        {
            var mode = ActiveMode;
            if (mode == null) { MessageDialog.Error(Main, "Dosya yok", "Önce GameLoop tuşları yüklenmeli."); return; }
            var iss = Diagnostics.Analyze(Ws.Doc, Ws.Apk, Main.MakeDiagContext()).Where(i => i.ModeName == mode.DisplayName && i.Fix != null &&
                (i.Category == "Bozuk düzen" || i.Category == "Fare" || i.Category == "Hareket" || i.Title.StartsWith("Tuşu olmayan") || i.Category == "Koordinat" || (i.AutoFixSafe && i.Category != "Çözünürlük"))).ToList();
            // düzen sıfırlanacaksa diğer düzeltmeler gereksiz (sıfırlama sonrası yeniden analiz edilir)
            var reset = iss.FirstOrDefault(i => i.Category == "Bozuk düzen");
            bool rawOff = mode.Entries.Any(x => x.Type == "RClick" && x.Get("Raw") == "0");
            if (iss.Count == 0 && !rawOff)
            {
                MessageDialog.Info(Main, "Onarılacak bir şey yok", "\"" + mode.DisplayName + "\" düzeninde otomatik düzeltilebilecek bir sorun bulunmadı.\n\nSorun sürüyorsa soldan belirtiyi seçin; özellikle PUBG'nin kendi kontrol düzeninin varsayılan olup olmadığını kontrol edin.");
                return;
            }
            string what = string.Join("\n", (reset != null ? new[] { reset } : iss.ToArray()).Select(i => "• " + i.Title + (i.FixLabel != null ? "  →  " + i.FixLabel : ""))) + (rawOff ? "\n• Ham fare girişi kapalı  →  aç (fareyle bakış için gerekli)" : "");
            if (!MessageDialog.Confirm(Main, "Tek tıkla onar", "\"" + mode.DisplayName + "\" düzeninde şu düzeltmeler yapılıp GameLoop'a uygulanacak (önce yedek alınır):", "Onar ve uygula", "Vazgeç", DialogIcon.Question, what +
                (reset != null ? "\n\nNot: Düzen resmi düzene sıfırlanacağı için bu düzende yaptığınız tuş değişiklikleri de varsayılana döner." : ""))) return;
            string apk = Ws.Apk; int mid = mode.ModeId;
            try
            {
                Ws.Mutate("Tek tıkla onarım: " + mode.DisplayName, d =>
                {
                    if (reset != null) reset.Fix(d);
                    var rc = d.FindItem(apk).FindMode(mid).Entries.FirstOrDefault(x => x.Type == "RClick" && x.Get("Raw") == "0");
                    if (rc != null) Editor.SetAttr(d, rc, "Raw", "1");
                    // sıfırlamadan sonra kalan fare / boş tuş sorunlarını yeniden hesaplayıp düzelt
                    foreach (var i in Diagnostics.Analyze(d, apk, new DiagContext()).Where(i => i.ModeName == d.FindItem(apk).FindMode(mid).DisplayName && i.Fix != null &&
                             (i.Category == "Fare" || i.Category == "Hareket" || i.Title.StartsWith("Tuşu olmayan") || i.Category == "Koordinat")).ToList())
                    { try { i.Fix(d); } catch { } }
                });
            }
            catch (Exception ex) { MessageDialog.Error(Main, "Onarılamadı", ex.Message); return; }
            Main.ApplyChanges();
            Build();
        }
    }
}
