using System;
using System.Collections.Generic;
using System.Linq;

namespace KeyLoop.Core
{
    public enum Severity { Info, Warning, Error }

    public sealed class Issue
    {
        public Severity Severity;
        public string Category;
        public string Title;
        public string Detail;
        public string Suggestion;
        public string FixLabel;
        public bool AutoFixSafe;               // "Tümünü düzelt" kapsamına girer mi
        public Action<TvmDocument> Fix;        // null ise otomatik düzeltme yok
        public string ModeName;
    }

    public sealed class DiagContext
    {
        public bool GameLoopRunning;
        public bool Dirty;
        public bool FileReadOnly;
        public int ScreenWidth, ScreenHeight;
    }

    public static class Diagnostics
    {
        static readonly string[] Essentials = { "move", "jump", "crouch", "prone", "reload", "scope", "bag", "map", "gun1", "gun2", "interact", "pickup", "peekL", "peekR" };

        public static List<Issue> Analyze(TvmDocument doc, string apk, DiagContext ctx)
        {
            var issues = new List<Issue>();
            if (ctx != null)
            {
                if (ctx.Dirty)
                    issues.Add(new Issue { Severity = Severity.Warning, Category = "Kayıt", Title = "Kaydedilmemiş değişiklikler var",
                        Detail = "Yaptığınız değişiklikler henüz GameLoop dosyasına yazılmadı.", Suggestion = "Üst çubuktaki \"GameLoop'a Uygula\" düğmesini kullanın." });
                if (ctx.Dirty && ctx.GameLoopRunning)
                    issues.Add(new Issue { Severity = Severity.Warning, Category = "GameLoop", Title = "GameLoop açıkken değişiklik bekliyor",
                        Detail = "GameLoop emülatörü kapanırken tuş dosyasını yeniden yazar; açıkken yazılan değişiklikler bu yüzden kaybolur.",
                        Suggestion = "Uygularken uygulama GameLoop'u kapatmayı önerecek. Kapandıktan sonra yazılır ve doğrulanır." });
                if (ctx.FileReadOnly && !doc.IsGl7)
                    issues.Add(new Issue { Severity = Severity.Info, Category = "GameLoop", Title = "Tuş dosyası kilitli (salt okunur)",
                        Detail = "GameLoop bu dosyanın üzerine yazamaz; kendi editöründe yaptığınız değişiklikler kaydedilmez.",
                        Suggestion = "İstemiyorsanız Kontrol Paneli'nden kilidi kaldırın." });
                if (ctx.ScreenWidth > 0 && ctx.ScreenHeight > 0)
                {
                    double ar = (double)ctx.ScreenWidth / ctx.ScreenHeight;
                    if (Math.Abs(ar - 16.0 / 9) > 0.02 && Math.Abs(ar - 16.0 / 10) > 0.02)
                        issues.Add(new Issue { Severity = Severity.Warning, Category = "Çözünürlük", Title = "Ekran oranı 16:9 veya 16:10 değil (" + ctx.ScreenWidth + "×" + ctx.ScreenHeight + ")",
                            Detail = "GameLoop'a göre PUBG Mobile akıllı tuş ataması yalnızca 16:9 ve 16:10 oranlarını destekler; farklı oranlarda tuş noktaları kayabilir.",
                            Suggestion = "GameLoop Ayarlar → Motor bölümünden en yakın 16:9 / 16:10 çözünürlüğü seçin." });
                }
            }

            var item = doc.FindItem(apk);
            if (item == null)
            {
                issues.Add(new Issue { Severity = Severity.Error, Category = "Dosya", Title = "Oyun dosyada bulunamadı",
                    Detail = apk + " paketi GameLoop'un tuş dosyasında yok.", Suggestion = "Oyunu GameLoop'ta en az bir kez açıp kapatın; GameLoop kaydı o zaman oluşturur." });
                return issues;
            }
            if (item.Modes.Count == 0)
            {
                issues.Add(new Issue { Severity = Severity.Error, Category = "Dosya", Title = "Hiç tuş atama modu yok",
                    Detail = "Bu oyun için GameLoop henüz tuş düzeni indirmemiş veya oluşturmamış.",
                    Suggestion = "GameLoop'ta oyunu açıp lobide yaklaşık 30 saniye bekleyin, sonra kapatın (GameLoop SSS önerisi)." });
                return issues;
            }

            if (item.LastModeId.HasValue && item.FindMode(item.LastModeId.Value) == null)
            {
                int first = item.Modes[0].ModeId;
                issues.Add(new Issue { Severity = Severity.Error, Category = "Dosya", Title = "Etkin mod geçersiz (ModeID " + item.LastModeId + ")",
                    Detail = "LastMode, dosyada olmayan bir moda işaret ediyor.", Suggestion = "Etkin modu \"" + item.Modes[0].DisplayName + "\" olarak ayarla.",
                    FixLabel = "Etkin modu düzelt", AutoFixSafe = true,
                    Fix = d => { var it = d.FindItem(apk); d.Apply(it.LastModeTag.SetEdit("ModeID", first.ToString())); } });
            }

            var switchSet = new HashSet<string>(item.SwitchNames);
            var matches = item.Modes.ToDictionary(m => m.ModeId, m => Catalog.Match(m));

            foreach (var mode in item.Modes)
            {
                var mm = matches[mode.ModeId];
                int modeId = mode.ModeId;
                string mname = mode.DisplayName;

                foreach (var e in mode.Entries)
                {
                    int idx = e.Index;
                    // koordinatlar
                    var px = e.GetDouble("Point_X"); var py = e.GetDouble("Point_Y");
                    if (!px.HasValue || !py.HasValue || px < 0 || px > 1 || py < 0 || py > 1)
                    {
                        double nx = px.HasValue ? Math.Max(0, Math.Min(1, px.Value)) : 0.5;
                        double ny = py.HasValue ? Math.Max(0, Math.Min(1, py.Value)) : 0.5;
                        issues.Add(new Issue { Severity = Severity.Error, Category = "Koordinat", ModeName = mname,
                            Title = "Yanlış koordinat: " + e.DisplayName,
                            Detail = "Point_X=\"" + (e.Get("Point_X") ?? "yok") + "\", Point_Y=\"" + (e.Get("Point_Y") ?? "yok") + "\". GameLoop konumları ekranın 0–1 arası oranı olarak saklar.",
                            Suggestion = "Konumu ekran içine al.", FixLabel = "Ekran içine taşı", AutoFixSafe = true,
                            Fix = d => { var x = Editor.Find(d, apk, modeId, idx); if (x != null) Editor.Move(d, x, nx, ny); } });
                    }
                    // tuş kodları
                    foreach (var s in e.KeySlots)
                    {
                        string raw = s.RawValue;
                        var code = s.Code;
                        string slotId = s.Id;
                        GameAction owner; mm.Owner.TryGetValue(e, out owner);
                        int def = owner != null && owner.Kind == ActionKind.Single && owner.DefaultCode != 0 ? owner.DefaultCode : 0;
                        if (string.IsNullOrWhiteSpace(raw) || code == 0)
                        {
                            if (raw != null && raw.StartsWith("$")) continue;
                            int sug = def != 0 && ActionOps.FindConflicts(mode, mm, def, owner, e).Count == 0 ? def : ActionOps.SuggestFreeKey(mode);
                            issues.Add(new Issue { Severity = Severity.Error, Category = "Atanmamış", ModeName = mname,
                                Title = "Atanmamış kontrol: " + (owner != null ? owner.Name : e.DisplayName) + " [" + s.Label + "]",
                                Detail = "Bu kontrolün tuşu boş; oyunda hiçbir tuş bu düğmeye basmaz.",
                                Suggestion = sug != 0 ? KeyCodes.Name(sug) + " tuşunu ata." : "Tuş Atamaları sayfasından bir tuş seçin.",
                                FixLabel = sug != 0 ? KeyCodes.Name(sug) + " ata" : null, AutoFixSafe = sug != 0,
                                Fix = sug == 0 ? (Action<TvmDocument>)null : d => { var x = Editor.Find(d, apk, modeId, idx); if (x != null) Editor.SetKey(d, x, slotId, sug); } });
                        }
                        else if (!code.HasValue || !KeyCodes.IsWritableToGameLoop(code.Value))
                        {
                            int sug = def != 0 ? def : ActionOps.SuggestFreeKey(mode);
                            issues.Add(new Issue { Severity = Severity.Error, Category = "Geçersiz atama", ModeName = mname,
                                Title = "Geçersiz tuş kodu: " + (owner != null ? owner.Name : e.DisplayName) + " [" + s.Label + "] = \"" + raw + "\"",
                                Detail = "Bu değer GameLoop'un tanıdığı bir klavye tuşu ya da doğrulanmış fare kodu değil.",
                                Suggestion = sug != 0 ? KeyCodes.Name(sug) + " tuşunu ata." : "Tuş Atamaları sayfasından geçerli bir tuş seçin.",
                                FixLabel = sug != 0 ? KeyCodes.Name(sug) + " ata" : null, AutoFixSafe = false,
                                Fix = sug == 0 ? (Action<TvmDocument>)null : d => { var x = Editor.Find(d, apk, modeId, idx); if (x != null) Editor.SetKey(d, x, slotId, sug); } });
                        }
                    }
                    // bağlam anahtarları (feature switch) — oyunun listesinde yoksa GameLoop bunları yok sayar
                    if (switchSet.Count > 0)
                    {
                        var missing = e.Switches.Where(n => !switchSet.Contains(n) && n != "SetUp" && n != "XBtn").ToList();
                        if (missing.Count > 0)
                            issues.Add(new Issue { Severity = Severity.Info, Category = "GameLoop uyumu", ModeName = mname,
                                Title = "GameLoop'un tanımadığı bağlam: " + e.DisplayName,
                                Detail = "Şu bağlam adları oyunun özellik listesinde yok: " + string.Join(", ", missing) + ". GameLoop bu durumlarda ilgili işlevi çalıştırmaz (tuşun ana işlevi etkilenmez).",
                                Suggestion = "Genellikle başka bir oyun sürümünden kopyalanmış düzenlerde görülür. Sorun yaşıyorsanız Standart profili uygulayın." });
                    }
                }

                // çakışmalar
                var officialDup = new HashSet<int>();
                if (doc.IsGl7)
                {
                    var offTxt = ((Gl7Source)doc.Source).OfficialFor(apk, modeId);
                    if (offTxt != null)
                    {
                        var od = TvmDocument.FromText("<Item ApkName=\"x\"><KeyMapMode ModeID=\"1\" Name=\"r\">" + offTxt + "</KeyMapMode></Item>").Items[0].Modes[0];
                        foreach (var g in od.Entries.SelectMany(x => x.KeySlots.Where(k => !k.IsLockSlot && k.DriveIndex < 0 && k.Code.HasValue)).GroupBy(k => k.Code.Value))
                            if (g.Count() > 1) officialDup.Add(g.Key);
                    }
                }
                var byCode = new Dictionary<int, List<Tuple<MapEntry, KeySlot>>>();
                foreach (var e in mode.Entries)
                    foreach (var s in e.KeySlots)
                    {
                        if (s.IsLockSlot || s.DriveIndex >= 0 || !s.Code.HasValue || s.Code == 0) continue;
                        if (e.Type == "RClick" && s.Attr == "AsciiCode") continue;
                        List<Tuple<MapEntry, KeySlot>> l;
                        if (!byCode.TryGetValue(s.Code.Value, out l)) byCode[s.Code.Value] = l = new List<Tuple<MapEntry, KeySlot>>();
                        l.Add(Tuple.Create(e, s));
                    }
                foreach (var kv in byCode)
                {
                    // aynı kontrole ait (ikiz) girdileri tek say
                    var groups = kv.Value.GroupBy(t => OwnerKey(mm, t.Item1)).ToList();
                    if (groups.Count < 2) continue;
                    // GameLoop'un resmi düzenlerinde aynı tuş farklı oyun durumlarında farklı düğmeye basar
                    // (ör. 4: el bombası menüsü / ifade). Bağlamsız girdi en fazla birse bu bilinçlidir.
                    // açılır menü (FoldClick2) öğeleri bağlamsaldır
                    if (groups.Count(g => !g.All(t => t.Item1.Type == "FoldClick2")) <= 1) continue;
                    // GameLoop 7: resmi düzende de bu tuş birden çok girdide kullanılıyorsa bilinçlidir
                    if (officialDup.Contains(kv.Key)) continue;
                    int code = kv.Key;
                    var names = groups.Select(g => OwnerName(mm, g.First().Item1)).ToList();
                    var victim = groups.Last().First();
                    int vIdx = victim.Item1.Index; string vSlot = victim.Item2.Id;
                    int free = ActionOps.SuggestFreeKey(mode);
                    string vName = OwnerName(mm, victim.Item1);
                    issues.Add(new Issue { Severity = Severity.Warning, Category = "Çakışma", ModeName = mname,
                        Title = "Tuş çakışması: " + KeyCodes.Name(code) + " → " + string.Join(" + ", names),
                        Detail = "Aynı tuşa birden fazla farklı kontrol atanmış. Oyunda bu tuşa basıldığında birden çok düğmeye aynı anda dokunulur.",
                        Suggestion = free != 0 ? "\"" + vName + "\" kontrolünü boştaki " + KeyCodes.Name(free) + " tuşuna taşı." : "Tuş Atamaları sayfasından birini değiştirin.",
                        FixLabel = free != 0 ? vName + " → " + KeyCodes.Name(free) : null, AutoFixSafe = false,
                        Fix = free == 0 ? (Action<TvmDocument>)null : d => { var x = Editor.Find(d, apk, modeId, vIdx); if (x != null) Editor.SetKey(d, x, vSlot, free); } });
                }

                // üst üste binen farklı kontroller
                var list = mode.Entries.Where(e => e.X >= 0 && e.Y >= 0 && e.KeySlots.Count > 0 && !Catalog.IsMouseOnlyType(e)).ToList();
                var reported = new HashSet<string>();
                for (int i = 0; i < list.Count; i++)
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        var a = list[i]; var b = list[j];
                        if (Math.Abs(a.X - b.X) > 0.004 || Math.Abs(a.Y - b.Y) > 0.004) continue;
                        if (OwnerKey(mm, a) == OwnerKey(mm, b)) continue;
                        var ka = a.KeySlots.Select(s => s.Code).FirstOrDefault(); var kb = b.KeySlots.Select(s => s.Code).FirstOrDefault();
                        if (ka == kb) continue;
                        string key = OwnerName(mm, a) + "|" + OwnerName(mm, b);
                        if (!reported.Add(key)) continue;
                        if (a.Type == "FoldClick2" || b.Type == "FoldClick2") continue; // açılır menü öğeleri bilerek aynı noktada durur
                        issues.Add(new Issue { Severity = Severity.Info, Category = "Koordinat", ModeName = mname,
                            Title = "Üst üste binen kontroller: " + OwnerName(mm, a) + " ve " + OwnerName(mm, b),
                            Detail = "İki farklı tuş ekranda aynı noktaya dokunuyor. Oyunda aynı düğme ise sorun değildir (ör. bağlama göre değişen düğme).",
                            Suggestion = "Bilinçli değilse Görsel Editör'den birini doğru düğmenin üzerine taşıyın." });
                    }

                // eksik temel kontroller
                foreach (var id in Essentials)
                {
                    if (mm.Get(id) != null) continue;
                    if (id == "scope" && mode.Entries.Any(x => x.Type == "RClick" && x.KeySlots.Count > 0)) continue;   // sağ tıkla nişan
                    if (id == "pickup" && mode.Entries.Any(x => x.Type == "WheelSlip")) continue;                         // tekerlekle toplama
                    var a = Catalog.Get(id);
                    issues.Add(new Issue { Severity = Severity.Warning, Category = "Atanmamış", ModeName = mname,
                        Title = "Bu modda bulunamayan kontrol: " + a.Name,
                        Detail = "Dosyada bu kontrolle eşleşen bir girdi bulunamadı. Girdi farklı adlandırılmış olabilir (\"Diğer girdiler\" listesine bakın) ya da hiç yok.",
                        Suggestion = "Yoksa Görsel Editör'de oyundaki düğmenin üzerine yeni bir tuş ekleyin veya Standart profili uygulayın." });
                }

                // GameLoop 7: fare bakışı / ateş girdisinde resmi düzendeki AutoActive="1" eksikse
                if (doc.IsGl7)
                {
                    var off = ((Gl7Source)doc.Source).OfficialFor(apk, modeId);
                    if (off != null)
                    {
                        var offDoc = TvmDocument.FromText("<Item ApkName=\"x\"><KeyMapMode ModeID=\"1\" Name=\"r\">" + off + "</KeyMapMode></Item>");
                        var om = offDoc.Items[0].Modes[0];
                        // WASD joystick: resmi konum / boyut (PUBG varsayılan düğme düzeniyle eşleşir)
                        var oc = om.Entries.FirstOrDefault(x => x.Type == "CrossKey");
                        var mc = mode.Entries.FirstOrDefault(x => x.Type == "CrossKey");
                        if (oc != null && mc != null && (Math.Abs(oc.X - mc.X) > 0.01 || Math.Abs(oc.Y - mc.Y) > 0.01 || (oc.Has("Offset") && !mc.Has("Offset"))))
                        {
                            string ocText = offDoc.Text.Substring(oc.Start, oc.End - oc.Start);
                            int mcIdx = mc.Index;
                            issues.Add(new Issue { Severity = Severity.Warning, Category = "Hareket", ModeName = mname,
                                Title = "WASD joystick resmi konumda değil (" + mc.X.ToString("0.000") + ", " + mc.Y.ToString("0.000") + " → " + oc.X.ToString("0.000") + ", " + oc.Y.ToString("0.000") + ")",
                                Detail = "W'ye basınca GameLoop bu noktadan sanal parmak sürükler. Nokta oyundaki joystick'in dışına düşerse W karakteri yürütmek yerine kamerayı çevirir. PUBG'nin varsayılan düğme düzeninde joystick resmi konumdadır.",
                                Suggestion = "WASD'yi GameLoop'un resmi konum ve boyutuna getir (PUBG Ayarlar → Kontroller → Sıfırla ile birlikte).",
                                FixLabel = "WASD'yi resmi yere al", AutoFixSafe = true,
                                Fix = d => { var x = Editor.Find(d, apk, modeId, mcIdx); if (x != null && x.Type == "CrossKey") d.Apply(new TextEdit(x.Start, x.End - x.Start, ocText)); } });
                        }
                        int offCtx = om.Entries.Count(x => x.Switches.Count > 0), myCtx = mode.Entries.Count(x => x.Switches.Count > 0);
                        bool noScope = !mode.Entries.Any(x => x.KeySlots.Any(s => s.Attr == "AsciiCode" && s.Code == KeyCodes.MouseRight));
                        if (om.Entries.Count >= 20 && (myCtx * 2 < offCtx || (noScope && om.Entries.Any(x => x.KeySlots.Any(s => s.Code == KeyCodes.MouseRight)))))
                        {
                            string offBody = off;
                            issues.Add(new Issue { Severity = Severity.Error, Category = "Bozuk düzen", ModeName = mname,
                                Title = "Düzen eksik / bozuk: resmi düzende " + om.Entries.Count + " girdi (" + offCtx + " bağlamlı), bu düzende " + mode.Entries.Count + " girdi (" + myCtx + " bağlamlı)" + (noScope ? ", sağ tık dürbün yok" : ""),
                                Detail = "GameLoop'un resmi PUBG düzeninde tuşlar oyundaki duruma göre farklı çalışır (koşma, eğilme, dürbün, araç, kapı…). Bu düzende bu bağlam bilgileri eksik; nişan almama, koşmama, sağ tıkın kamerayı çevirmesi ve karakterin istemsiz hareketi bu yüzden olabilir.",
                                Suggestion = "Bu düzeni GameLoop'un indirdiği resmi düzene sıfırla. (Önce yedek alınır; sonra kendi tuş tercihlerinizi Tuş Atamaları'ndan yeniden yapabilir ya da bir profil uygulayabilirsiniz.)",
                                FixLabel = "Resmi düzene sıfırla", AutoFixSafe = false,
                                Fix = d =>
                                {
                                    var mm2 = d.FindItem(apk).FindMode(modeId);
                                    string body = offBody;
                                    if (!body.EndsWith("\n")) body += d.NewLine;
                                    d.Apply(new TextEdit(mm2.BodyStart, mm2.BodyEnd - mm2.BodyStart, (body.StartsWith("\r\n") || body.StartsWith("\n") ? "" : d.NewLine) + body));
                                } });
                        }
                    }
                    var mouseIdx = mode.Entries.Where(x => (x.Type == "RClick" || x.Type == "LClick") && x.Get("AutoActive") != "1").Select(x => x.Index).ToList();
                    if (mouseIdx.Count > 0)
                        issues.Add(new Issue { Severity = Severity.Warning, Category = "Fare", ModeName = mname,
                            Title = "Fare bakışı / ateş ayarı resmi düzenden farklı (AutoActive eksik)",
                            Detail = "GameLoop'un resmi PUBG düzeninde fareyle bakış (RClick) ve ateş (LClick) girdilerinde AutoActive=\"1\" bulunur; bu düzende yok. Fareyi hareket ettirince karakterin kendi kendine yürümesi veya kameranın kayması bu farktan kaynaklanabilir.",
                            Suggestion = "AutoActive=\"1\" ekleyerek resmi değere döndür. İşe yaramazsa Yedekler'den geri alabilirsiniz.",
                            FixLabel = "Resmi değere döndür", AutoFixSafe = false,
                            Fix = d => { foreach (var ix in mouseIdx) { var x = Editor.Find(d, apk, modeId, ix); if (x != null) Editor.SetAttr(d, x, "AutoActive", "1"); } } });
                    var rawIdx = mode.Entries.Where(x => x.Type == "RClick" && x.Get("Raw") == "1").Select(x => x.Index).ToList();
                    if (false && rawIdx.Count > 0) // devre dışı: Raw=0 fare kilitliyken bakışı bozuyor (gerçek kurulumda doğrulandı)
                        issues.Add(new Issue { Severity = Severity.Warning, Category = "Fare", ModeName = mname,
                            Title = "Ham fare girişi (Raw input) açık",
                            Detail = "Fare kilitliyken GameLoop kamera için ekranda sürekli bir sanal parmak tutar; ham giriş açıkken bu parmak hareket joystick'iyle çakışabilir: W'ye basınca karakter yürümek yerine kamera döner, karakter kendi kendine hareket eder. Kapatmak bu sorunu gerçek bir kurulumda çözdü.",
                            Suggestion = "Ham girişi kapat (Raw=0). Fareyle bakış normal çalışmaya devam eder.",
                            FixLabel = "Ham girişi kapat", AutoFixSafe = false,
                            Fix = d => { foreach (var ix in rawIdx) { var x = Editor.Find(d, apk, modeId, ix); if (x != null) Editor.SetAttr(d, x, "Raw", "0"); } } });
                    var zero = mode.Entries.Where(x => !x.IsEx && x.KeySlots.Count == 1 && x.KeySlots[0].Code == 0).Select(x => x.Index).ToList();
                    if (zero.Count > 0)
                        issues.Add(new Issue { Severity = Severity.Warning, Category = "Atanmamış", ModeName = mname,
                            Title = "Tuşu olmayan dokunma noktası (kod 0) — " + zero.Count + " adet",
                            Detail = "Tuş kodu 0 olan bir dokunma noktası hiçbir gerçek tuşa bağlı değildir; GameLoop tanımsız giriş olaylarında ekrana istemsiz dokunabilir.",
                            Suggestion = "Bu noktayı sil.", FixLabel = "Sil", AutoFixSafe = false,
                            Fix = d => { foreach (var ix in zero.OrderByDescending(v => v)) { var x = Editor.Find(d, apk, modeId, ix); if (x != null) Editor.Delete(d, x); } } });
                }

                // WASD hız ayarları (topluluk tarafından belgelenmiş)
                var cross = mode.Entries.FirstOrDefault(e => e.Type == "CrossKey");
                if (cross != null)
                {
                    int cIdx = cross.Index;
                    string flash = cross.Get("FlashArrive");
                    if (flash == "1")
                        issues.Add(new Issue { Severity = Severity.Warning, Category = "Hareket", ModeName = mname,
                            Title = "WASD: FlashArrive=1 açık",
                            Detail = "Bu ayar sanal parmağın joystick dışında ekrana değmesine yol açabilir: eğilip bakma düğmesine yanlış dokunma, kendi kendine kayan kamera, karakterin rastgele yöne yürümesi.",
                            Suggestion = "FlashArrive'ı kapat (0).", FixLabel = "FlashArrive'ı kapat", AutoFixSafe = true,
                            Fix = d => { var x = Editor.Find(d, apk, modeId, cIdx); if (x != null) Editor.SetAttr(d, x, "FlashArrive", "0"); } });
                    string spAttr = cross.Has("speed") ? "speed" : (cross.Has("Speed") ? "Speed" : null);
                    double? sp = spAttr == null ? null : cross.GetDouble(spAttr);
                    if (sp.HasValue && sp.Value < 1)
                    {
                        string attr = spAttr;
                        string val = attr == "Speed" ? "100.000000" : "100";
                        issues.Add(new Issue { Severity = Severity.Info, Category = "Hareket", ModeName = mname,
                            Title = "WASD yön değiştirme yavaş (" + attr + "=" + cross.Get(attr) + ")",
                            Detail = "GameLoop WASD'yi sanal joystick sürüklemesi olarak taklit eder; bu değer 0 olduğunda yön değişimleri gecikmeli hissedilir.",
                            Suggestion = "İsteğe bağlı: " + attr + "=" + val + " yaparak yön değişimini anlık hale getir. (Topluluk düzeltmesi; beğenmezseniz yedekten dönebilirsiniz.)",
                            FixLabel = "Anlık yön değişimi", AutoFixSafe = false,
                            Fix = d => { var x = Editor.Find(d, apk, modeId, cIdx); if (x != null) Editor.SetAttr(d, x, attr, val); } });
                    }
                }
            }

            // modlar arası uyumsuzluk (en sık "tuşlarım bozuldu" nedeni: bir modda düzenleyip diğerinde oynamak)
            var reference = item.ActiveMode;
            if (reference != null && item.Modes.Count > 1 && !doc.IsGl7)
            {
                var refMm = matches[reference.ModeId];
                foreach (var mode in item.Modes)
                {
                    if (mode == reference) continue;
                    var mm = matches[mode.ModeId];
                    var diffs = new List<string>();
                    foreach (var a in Catalog.Actions)
                    {
                        if (a.Kind != ActionKind.Single && a.Kind != ActionKind.Direction) continue;
                        var r = refMm.Get(a.Id); var o = mm.Get(a.Id);
                        if (r == null || o == null) continue;
                        if (r.Confidence != MatchConfidence.Sure || o.Confidence != MatchConfidence.Sure) continue;
                        if (MainKeys(r) != MainKeys(o)) diffs.Add(a.Name + ": " + reference.Name + "=" + MainKeysText(r) + ", " + mode.Name + "=" + MainKeysText(o));
                    }
                    if (diffs.Count == 0) continue;
                    int src = reference.ModeId, dst = mode.ModeId;
                    issues.Add(new Issue { Severity = Severity.Warning, Category = "Çözünürlük", ModeName = mode.DisplayName,
                        Title = "Çözünürlük modları arasında farklı tuşlar (" + diffs.Count + " kontrol)",
                        Detail = "GameLoop, motor çözünürlüğüne göre farklı bir modu kullanır. Bir modda yapılan değişiklik diğerine geçmez:\n• " + string.Join("\n• ", diffs.Take(12)) + (diffs.Count > 12 ? "\n• …" : ""),
                        Suggestion = "Etkin moddaki (" + reference.DisplayName + ") tuşları bu moda kopyala.",
                        FixLabel = "Etkin moddan kopyala", AutoFixSafe = true,
                        Fix = d => CopyKeys(d, apk, src, dst) });
                }
            }
            return issues.OrderByDescending(i => i.Severity).ToList();
        }

        static string MainKeys(ActionMatch m)
        {
            if (m.Action.Kind == ActionKind.Single) return m.Code.HasValue ? m.Code.Value.ToString() : "";
            return string.Join(",", m.DirectionSlots.Select(s => s.Code.HasValue ? s.Code.Value.ToString() : "?"));
        }

        static string MainKeysText(ActionMatch m)
        {
            if (m.Action.Kind == ActionKind.Single) return m.Code.HasValue ? KeyCodes.Name(m.Code.Value) : "—";
            return string.Join(" ", m.DirectionSlots.Select(s => s.Code.HasValue ? KeyCodes.Name(s.Code.Value) : "?"));
        }

        static string OwnerKey(ModeMatch mm, MapEntry e)
        {
            GameAction a;
            if (mm.Owner.TryGetValue(e, out a)) return "a:" + a.Id;
            return "e:" + e.Index;
        }

        static string OwnerName(ModeMatch mm, MapEntry e)
        {
            GameAction a;
            if (mm.Owner.TryGetValue(e, out a)) return a.Name;
            return e.DisplayName;
        }

        /// <summary>Bir moddaki eşleşen kontrollerin tuşlarını başka bir moda kopyalar.</summary>
        public static int CopyKeys(TvmDocument d, string apk, int srcModeId, int dstModeId)
        {
            var it = d.FindItem(apk);
            var src = it.FindMode(srcModeId); var dst = it.FindMode(dstModeId);
            if (src == null || dst == null) return 0;
            var smm = Catalog.Match(src);
            var dmm = Catalog.Match(dst);
            var bindings = ActionOps.Capture(smm);
            var plan = new List<SlotChange>();
            foreach (var kv in bindings)
            {
                var a = Catalog.Get(kv.Key);
                var sa = smm.Get(kv.Key); var da = dmm.Get(kv.Key);
                if (sa == null || da == null || sa.Confidence != MatchConfidence.Sure || da.Confidence != MatchConfidence.Sure) continue;
                if (a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive)
                    for (int i = 0; i < kv.Value.Length; i++) plan.AddRange(ActionOps.Plan(dst, dmm, a, i, kv.Value[i], null));
                else plan.AddRange(ActionOps.Plan(dst, dmm, a, 0, kv.Value[0], null));
            }
            ActionOps.Apply(d, plan);
            return plan.Count;
        }
    }
}
