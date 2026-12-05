using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace KeyLoop.Core
{
    public enum ActionKind { Single, Direction, Drive, MouseLock, FixedMouse, Context }
    public enum MatchConfidence { None, Guess, Sure }

    /// <summary>
    /// PUBG Mobile kontrolü. GameLoop dosyasındaki girdiyle eşleştirme önce GameLoop'un oyun
    /// uyarlamasından gelen bağlam adlarıyla (SwitchOperation EnableSwitch: Squat, Fall, Sideways,
    /// Reload, Backpage ...), sonra açıklama metniyle (EN/TR/ZH), en son varsayılan tuşla (tahmini) yapılır.
    /// </summary>
    public sealed class GameAction
    {
        public string Id, Name, Category, Hint;
        public ActionKind Kind;
        public int DefaultCode;             // Single / MouseLock
        public int[] DefaultCodes;          // Direction / Drive: ileri, geri, sol, sağ
        internal Func<MapEntry, bool> Rule; // kesin eşleşme
        internal Func<List<MapEntry>, List<MapEntry>> Pick; // birden çok aday varsa seçim
        internal Regex ContextDesc;         // Context türü için SwitchOperation açıklaması
        internal string[] ContextSwitch;
        public override string ToString() { return Name; }
    }

    public sealed class ActionMatch
    {
        public GameAction Action;
        public List<MapEntry> Entries = new List<MapEntry>();
        public MatchConfidence Confidence;
        public MapEntry Primary { get { return Entries.FirstOrDefault(e => !e.IsEx) ?? Entries.FirstOrDefault(); } }

        /// <summary>Single türü için asıl tuş kodu.</summary>
        public int? Code
        {
            get
            {
                var p = Primary;
                if (p == null) return null;
                if (Action.Kind == ActionKind.Single)
                {
                    var s = p.KeySlots.FirstOrDefault(k => k.Attr == "AsciiCode");
                    return s == null ? (int?)null : s.Code;
                }
                return null;
            }
        }

        /// <summary>Aynı işlevi gören, farklı tuşlu ek girdiler (ör. Çanta: Tab ve I).</summary>
        public IEnumerable<int> AlternateCodes
        {
            get
            {
                var main = Code;
                return Entries.SelectMany(e => e.KeySlots.Where(s => s.Attr == "AsciiCode").Select(s => s.Code))
                              .Where(c => c.HasValue && c != main).Select(c => c.Value).Distinct();
            }
        }

        /// <summary>Direction / Drive: sırasıyla ileri, geri, sol, sağ yuvaları.</summary>
        public List<KeySlot> DirectionSlots
        {
            get
            {
                var p = Primary;
                if (p == null) return new List<KeySlot>();
                if (Action.Kind == ActionKind.Direction)
                {
                    var sl = p.KeySlots;
                    return new[] { "UP_AsciiCode", "DOWN_AsciiCode", "LEFT_AsciiCode", "RIGHT_AsciiCode" }
                        .Select(a => sl.FirstOrDefault(s => s.Attr == a)).Where(s => s != null).ToList();
                }
                if (Action.Kind == ActionKind.Drive)
                {
                    var sl = p.KeySlots.Where(s => s.DriveIndex >= 0).ToList();
                    // ileri, geri, sol, sağ sırasına diz (varsayılan W S A D kodlarına göre; bilinmiyorsa dosya sırası)
                    var ordered = new List<KeySlot>();
                    foreach (int want in new[] { 87, 83, 65, 68 })
                    {
                        var s = sl.FirstOrDefault(x => x.Code == want && !ordered.Contains(x));
                        if (s != null) ordered.Add(s);
                    }
                    if (ordered.Count == sl.Count) return ordered;
                    return sl;
                }
                return new List<KeySlot>();
            }
        }

        public string KeyText
        {
            get
            {
                switch (Action.Kind)
                {
                    case ActionKind.Single:
                        {
                            var c = Code;
                            if (!c.HasValue) return "—";
                            var alts = AlternateCodes.ToList();
                            return KeyCodes.Name(c.Value) + (alts.Count > 0 ? "  (+ " + string.Join(", ", alts.Select(KeyCodes.Name)) + ")" : "");
                        }
                    case ActionKind.Direction:
                    case ActionKind.Drive:
                        return string.Join(" ", DirectionSlots.Select(s => s.Code.HasValue ? KeyCodes.Name(s.Code.Value) : "?"));
                    case ActionKind.MouseLock:
                        {
                            var codes = Entries.SelectMany(e => e.KeySlots).Where(s => s.IsLockSlot).Select(s => s.Code).Where(c => c.HasValue).Select(c => c.Value).Distinct().ToList();
                            return codes.Count == 0 ? "—" : string.Join(" / ", codes.Select(KeyCodes.Name));
                        }
                    case ActionKind.FixedMouse:
                        return Entries.Count > 0 ? "Fare (sabit)" : "—";
                }
                return "—";
            }
        }
    }

    public sealed class ModeMatch
    {
        public KeyMapMode Mode;
        public Dictionary<string, ActionMatch> Actions = new Dictionary<string, ActionMatch>();
        public List<MapEntry> Unclaimed = new List<MapEntry>();
        public Dictionary<MapEntry, GameAction> Owner = new Dictionary<MapEntry, GameAction>();

        public ActionMatch Get(string id)
        {
            ActionMatch m;
            return Actions.TryGetValue(id, out m) ? m : null;
        }
    }

    public static class Catalog
    {
        public static readonly List<GameAction> Actions = new List<GameAction>();
        public static readonly string[] Categories = { "Hareket", "Kamera", "Silah ve Savaş", "Fırlatılabilir", "Sağlık", "Etkileşim", "Araç", "Arayüz ve İletişim" };

        static Regex R(string p) { return new Regex(p, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant); }
        static bool Sw(MapEntry e, params string[] n) { return n.Any(x => e.Switches.Contains(x)); }
        static bool D(MapEntry e, Regex r) { return r.IsMatch(e.Description ?? "") || r.IsMatch(e.Get("Remark") ?? ""); }
        static bool T(MapEntry e, string type) { return e.Type == type; }

        static GameAction A(string cat, string id, string name, ActionKind kind, int def, Func<MapEntry, bool> rule, string hint = null)
        {
            var a = new GameAction { Category = cat, Id = id, Name = name, Kind = kind, DefaultCode = def, Rule = rule, Hint = hint };
            Actions.Add(a);
            return a;
        }

        static GameAction Ctx(string cat, string id, string name, string descRx, params string[] sw)
        {
            var a = new GameAction { Category = cat, Id = id, Name = name, Kind = ActionKind.Context, ContextDesc = descRx == null ? null : R(descRx), ContextSwitch = sw };
            Actions.Add(a);
            return a;
        }

        static Regex rxGun = R(@"^\s*(gun|weapon|silah|武器|主武器)\s*([123])\b|^\s*(gun|weapon|silah)\s*([123])\s*$");

        static Catalog()
        {
            // ---------------- Hareket
            var move = A("Hareket", "move", "Yürüme / Hareket (WASD)", ActionKind.Direction, 0, e => T(e, "CrossKey"),
                "Ekrandaki sanal joystick. Dört yön tuşu ayrı ayrı atanabilir.");
            move.DefaultCodes = new[] { 87, 83, 65, 68 };
            A("Hareket", "sprint", "Koşma / Araç hızlandırma", ActionKind.Single, 16,
                e => (Sw(e, "DriveSpeed", "DriveSpeedPress") && !Sw(e, "Run", "CancelRun", "Jump", "ByCar", "GetIntoCar", "Squat", "Sideways")) || D(e, R(@"^\s*(sprint|koş|奔跑)")));
            A("Hareket", "autorun", "Otomatik koşu", ActionKind.Single, 187, e => Sw(e, "Run", "CancelRun") || D(e, R(@"auto\s*run|otomatik koş|自动跑")));
            A("Hareket", "jump", "Zıplama / Tırmanma", ActionKind.Single, 32,
                e => (Sw(e, "Jump") && !Sw(e, "GetOutCar") && !T(e, "FoldClick2")) || D(e, R(@"^\s*(jump|zıpla|跳)")));
            A("Hareket", "crouch", "Eğilme (çömelme)", ActionKind.Single, 67, e => Sw(e, "Squat", "CancelSquat") || D(e, R(@"crouch|squat|eğil|çömel|蹲")));
            A("Hareket", "prone", "Yatma", ActionKind.Single, 90, e => Sw(e, "Fall", "CancelFall") || D(e, R(@"prone|lie down|yat|趴")));
            var peekL = A("Hareket", "peekL", "Sola eğilip bakma (Q)", ActionKind.Single, 81, e => Sw(e, "Sideways", "SidewaysCancel") || D(e, R(@"peek|lean|eğilip bak|探头")));
            peekL.Pick = l => l.OrderBy(x => x.X).Take(1).ToList();
            var peekR = A("Hareket", "peekR", "Sağa eğilip bakma (E)", ActionKind.Single, 69, e => Sw(e, "Sideways", "SidewaysCancel") || D(e, R(@"peek|lean|eğilip bak|探头")));
            peekR.Pick = l => l.OrderByDescending(x => x.X).Take(1).ToList();
            A("Hareket", "walk", "Yürüme modu (yavaş yürüme)", ActionKind.Single, 0, e => D(e, R(@"\bwalk\b|yürü|慢走|静步")),
                "PUBG Mobile'ın varsayılan GameLoop düzeninde ayrı bir yürüme tuşu yoktur; dosyanızda yoksa Görsel Editör'den ekleyebilirsiniz.");
            Ctx("Hareket", "swim", "Yüzme (yukarı/aşağı)", @"^\s*swim (up|down)|yüz", "SwimUp", "SwimDown", "SwimmingUp", "SwimmingDown");

            // ---------------- Kamera
            A("Kamera", "view", "Fare ile bakış (kamera)", ActionKind.FixedMouse, 0, e => T(e, "RClick"),
                "Kamerayı fare hareketiyle döndürür. Fare imleci kilitliyken çalışır.");
            A("Kamera", "freelook", "Serbest bakış (göz)", ActionKind.Single, 18, e => T(e, "KeyMove") || Sw(e, "Eye", "OpenEye") || D(e, R(@"free\s*view|free\s*look|serbest bak|小眼睛")));
            A("Kamera", "mouselock", "Fare imlecini göster/gizle (kilit)", ActionKind.MouseLock, 192, e => false,
                "Ateş ve bakış girdilerindeki LOCK_AsciiCode değeri. Varsayılan ~ tuşudur.");
            A("Kamera", "perspective", "1. / 3. şahıs görünüm", ActionKind.Single, 86, e => Sw(e, "Sw1to3") || D(e, R(@"1st|3rd|person|şahıs|视角")));

            // ---------------- Silah ve Savaş
            A("Silah ve Savaş", "fire", "Ateş etme", ActionKind.FixedMouse, 0, e => T(e, "LClick"), "GameLoop'ta sol fare tuşuna sabittir.");
            A("Silah ve Savaş", "scope", "Nişan alma / Dürbün aç-kapat", ActionKind.Single, KeyCodes.MouseRight,
                e => Sw(e, "Sniper", "Sniper2") || D(e, R(@"scope|\bads\b|\baim\b|dürbün|nişan|开镜")));
            A("Silah ve Savaş", "reload", "Şarjör değiştirme", ActionKind.Single, 82,
                e => (Sw(e, "Reload", "Reload1") && !Sw(e, "Sniper", "Sniper2") && !T(e, "MultiPoint")) || (D(e, R(@"^\s*(reload|şarjör|换弹)")) && !T(e, "MultiPoint")));
            A("Silah ve Savaş", "firemode", "Atış modu (tekli/seri)", ActionKind.Single, 66,
                e => (T(e, "MultiPoint") && Sw(e, "Reload", "SelectFireMode", "FireMode1", "FireMode2")) || D(e, R(@"single|burst|auto\b|atış modu|射击模式|单发|连发")));
            var g1 = A("Silah ve Savaş", "gun1", "Silah yuvası 1", ActionKind.Single, 49, e => GunRule(e, 1));
            var g2 = A("Silah ve Savaş", "gun2", "Silah yuvası 2", ActionKind.Single, 50, e => GunRule(e, 2));
            var g3 = A("Silah ve Savaş", "gun3", "Silah yuvası 3 (tabanca)", ActionKind.Single, 51, e => GunRule(e, 3));
            A("Silah ve Savaş", "melee", "Yakın dövüş silahı", ActionKind.Single, 88, e => Sw(e, "MeleeWeapon1", "MeleeWeapon2", "MeleeWeapon3") || D(e, R(@"melee|yakın dövüş|近战")));
            A("Silah ve Savaş", "holster", "Silahı indir / kaldır", ActionKind.Single, 0, e => D(e, R(@"holster|unarm|silahı indir|收枪")));
            A("Silah ve Savaş", "weaponwheel", "Fare tekerleğiyle silah değiştirme", ActionKind.FixedMouse, 0, e => T(e, "WheelClick"));
            A("Silah ve Savaş", "scopezoom", "Dürbün yakınlaştırma (tekerlek)", ActionKind.FixedMouse, 0, e => T(e, "WheelPointZoom"));

            // ---------------- Fırlatılabilir
            A("Fırlatılabilir", "grenade", "El bombası", ActionKind.Single, 52, e => Sw(e, "Grenade") || D(e, R(@"gr[ae]nade|frag|el bombası|手雷")));
            A("Fırlatılabilir", "smoke", "Sis bombası", ActionKind.Single, 53, e => Sw(e, "Grenade1") || D(e, R(@"smoke|sis|烟雾")));
            A("Fırlatılabilir", "molotov", "Molotof / Şok bombası", ActionKind.Single, 54, e => Sw(e, "Grenade2", "Grenade3") || D(e, R(@"molotov|stun|flash|燃烧|震爆")));

            // ---------------- Sağlık
            A("Sağlık", "medkit", "Sağlık çantası (Medkit)", ActionKind.Single, 55, e => D(e, R(@"med\s*kit|sağlık çantası|医疗箱|急救箱")));
            A("Sağlık", "firstaid", "İlk yardım çantası", ActionKind.Single, 56, e => D(e, R(@"first\s*aid|ilk yardım|急救包")));
            A("Sağlık", "bandage", "Bandaj", ActionKind.Single, 57, e => D(e, R(@"bandage|bandaj|绷带")));
            A("Sağlık", "energy", "Enerji içeceği", ActionKind.Single, 48, e => D(e, R(@"energy|enerji|饮料|^\s*药\s*$")));
            A("Sağlık", "painkiller", "Ağrı kesici", ActionKind.Single, 189, e => D(e, R(@"pain\s*killer|ağrı kesici|止痛")));
            A("Sağlık", "adrenaline", "Adrenalin şırıngası", ActionKind.Single, 0, e => D(e, R(@"^\s*adrenalin|肾上腺")));

            // ---------------- Etkileşim
            A("Etkileşim", "interact", "Kapı aç-kapat / Etkileşim / Canlandırma", ActionKind.Single, 70,
                e => (Sw(e, "DoorOpen", "DoorClose") && Sw(e, "Help", "GetOutCar", "CancelFireTheHole")) || D(e, R(@"^\s*(door|interact|kapı|revive|开门)")));
            A("Etkileşim", "getincar", "Araca binme", ActionKind.Single, 71, e => Sw(e, "ByCar", "GetIntoCar") || D(e, R(@"get in|araca bin|上车")));
            A("Etkileşim", "pickup", "Eşya toplama", ActionKind.Single, 72,
                e => (Sw(e, "Pickup", "ClickPickup") && !Sw(e, "Help", "ByCar", "GetIntoCar", "SetUp") && e.Type != "WheelSlip") || D(e, R(@"^\s*(pick\s*up|topla|拾取)")));
            Ctx("Etkileşim", "door", "Kapı aç / kapat", @"^\s*(door|kapı)", "DoorOpen", "DoorClose");
            Ctx("Etkileşim", "revive", "Takım arkadaşını kaldırma", @"^\s*(revive|canlandır|救援)", "Help");

            // ---------------- Araç
            var drive = A("Araç", "drive", "Araç sürme (yön tuşları)", ActionKind.Drive, 0, e => T(e, "Drive"),
                "Araç içindeyken kullanılan direksiyon / gaz / fren dokunma noktaları.");
            drive.DefaultCodes = new[] { 87, 83, 65, 68 };
            Ctx("Araç", "exitcar", "Araçtan inme", @"exit vehicle|get out|araçtan in|下车", "GetOutCar");
            Ctx("Araç", "seat", "Koltuk değiştirme", @"seat|koltuk|换座");
            Ctx("Araç", "brake", "Fren / Geri", @"^\s*(brake|fren|刹车)");
            Ctx("Araç", "horn", "Korna", @"horn|korna|喇叭");
            Ctx("Araç", "boost", "Nitro / Hızlanma", @"^\s*(boost|accelerate|nitro|hızlan|加速)");

            // ---------------- Arayüz ve İletişim
            A("Arayüz ve İletişim", "bag", "Çanta (envanter)", ActionKind.Single, 9,
                e => (Sw(e, "Backpage", "Backpage1", "Backpage2", "Backpage3") && !T(e, "WheelClick")) || D(e, R(@"^\s*(bag|backpack|çanta|背包)\s*$")));
            A("Arayüz ve İletişim", "map", "Harita", ActionKind.Single, 77, e => D(e, R(@"^\s*(map|harita|地图)\s*$")) ||
                (Sw(e, "MapOpenFlag") && e.Switches.All(s => s == "SetUp" || s == "MapOpenFlag") && e.Switches.Count == 2 && D(e, R(@"map|harita|地图"))));
            A("Arayüz ve İletişim", "esc", "Kapat / Ayarlar (Esc)", ActionKind.Single, 27, e => D(e, R(@"^\s*(close|settings|esc|kapat|ayarlar|设置)\s*$")));
            A("Arayüz ve İletişim", "dropitem", "Çantadan eşya çıkar", ActionKind.Single, 20, e => D(e, R(@"bag remove|drop|eşya çıkar|丢弃")));
            A("Arayüz ve İletişim", "chatsend", "Mesaj gönder", ActionKind.Single, 13, e => D(e, R(@"send message|mesaj gönder|发送")));
            A("Arayüz ve İletişim", "chatopen", "Sohbeti aç", ActionKind.Single, 191, e => D(e, R(@"open chat|sohbet|聊天")));
            A("Arayüz ve İletişim", "quickchat", "Hızlı mesaj", ActionKind.Single, 113, e => D(e, R(@"quick chat|hızlı mesaj|快捷|快速说话")));
            A("Arayüz ve İletişim", "mark", "İşaretleme / Çok amaçlı", ActionKind.Single, 114, e => D(e, R(@"mark|işaret|标记|multi purpose")));
            A("Arayüz ve İletişim", "speaker", "Hoparlör aç/kapat", ActionKind.Single, 84, e => D(e, R(@"speaker|hoparlör|扬声器|广播")));
            A("Arayüz ve İletişim", "mic", "Mikrofon aç/kapat", ActionKind.Single, 89, e => D(e, R(@"\bmic|mikrofon|麦克风|语音")));
            A("Arayüz ve İletişim", "emote", "Hareketler (emote)", ActionKind.Single, 115, e => D(e, R(@"emote|hareketler|动作")));
            A("Arayüz ve İletişim", "pickupscroll", "Toplama listesini kaydırma (tekerlek)", ActionKind.FixedMouse, 0, e => T(e, "WheelSlip"));
            A("Arayüz ve İletişim", "mapzoom", "Harita yakınlaştırma (tekerlek)", ActionKind.FixedMouse, 0, e => T(e, "WheelZoom"));
        }

        static bool GunRule(MapEntry e, int n)
        {
            var m = rxGun.Match(e.Description ?? "");
            if (m.Success)
            {
                string num = m.Groups[2].Success && m.Groups[2].Value.Length > 0 ? m.Groups[2].Value : m.Groups[4].Value;
                return num == n.ToString();
            }
            return false;
        }

        public static GameAction Get(string id) { return Actions.FirstOrDefault(a => a.Id == id); }

        /// <summary>Kurallarla birebir eşleşen İngilizce açıklama (GameLoop'un kendi adlandırmasıyla uyumlu).
        /// Tahmini eşleşen, açıklamasız girdilere tuş değişirken yazılır; böylece eşleşme kalıcı olur.</summary>
        static readonly Dictionary<string, string> canon = new Dictionary<string, string> {
            {"sprint","Sprint"},{"autorun","Auto Run"},{"jump","Jump"},{"crouch","Crouch"},{"prone","Prone"},{"peekL","Peek Left"},{"peekR","Peek Right"},
            {"walk","Walk"},{"freelook","Free Look"},{"perspective","1st/3rd Person"},{"scope","Scope"},{"reload","Reload"},{"firemode","Single/Burst/Auto"},
            {"gun1","Gun1"},{"gun2","Gun2"},{"gun3","Gun3"},{"melee","Melee"},{"holster","Holster"},{"grenade","Grenade"},{"smoke","Smoke"},{"molotov","Molotov"},
            {"medkit","Medkit"},{"firstaid","First Aid"},{"bandage","Bandage"},{"energy","Energy Drink"},{"painkiller","Painkiller"},{"adrenaline","Adrenaline"},
            {"interact","Door / Interact"},{"getincar","Get in vehicle"},{"pickup","Pickup"},{"bag","Bag"},{"map","Map"},{"esc","Close"},{"dropitem","Bag Remove"},
            {"chatsend","Send Message"},{"chatopen","Open Chat"},{"quickchat","Quick Chat"},{"mark","Mark"},{"speaker","Speaker"},{"mic","Mic"},{"emote","Emote"}
        };
        public static string Canonical(string id) { string v; return canon.TryGetValue(id, out v) ? v : null; }

        /// <summary>Bir moddaki girdileri PUBG kontrollerine eşleştirir.</summary>
        public static ModeMatch Match(KeyMapMode mode)
        {
            var mm = new ModeMatch { Mode = mode };
            var free = new List<MapEntry>(mode.Entries);

            // 1) kesin kurallar (sırayla; bir girdi tek bir kontrole ait olur)
            foreach (var a in Actions)
            {
                if (a.Kind == ActionKind.Context || a.Kind == ActionKind.MouseLock || a.Rule == null) continue;
                var cands = free.Where(e => (a.Kind != ActionKind.Single || !IsMouseOnlyType(e)) && SafeRule(a, e)).ToList();
                if (cands.Count == 0) continue;
                if (a.Pick != null) cands = a.Pick(cands);
                var am = new ActionMatch { Action = a, Confidence = MatchConfidence.Sure };
                am.Entries.AddRange(cands);
                mm.Actions[a.Id] = am;
                foreach (var e in cands) { free.Remove(e); mm.Owner[e] = a; }
            }

            // Silah yuvaları: açıklamasında numara olmayan dosyalarda "Jump+Climb+GetOutCar" bağlamlı
            // üç girdi soldan sağa 1-2-3 olarak sıralanır.
            if (!mm.Actions.ContainsKey("gun1") || !mm.Actions.ContainsKey("gun2"))
            {
                var guns = free.Where(e => e.Switches.Contains("GetOutCar") && e.Switches.Contains("Jump") && !e.IsEx).OrderBy(e => e.X).ToList();
                string[] ids = { "gun1", "gun2", "gun3" };
                for (int i = 0; i < guns.Count && i < 3; i++)
                {
                    if (mm.Actions.ContainsKey(ids[i])) continue;
                    var am = new ActionMatch { Action = Get(ids[i]), Confidence = MatchConfidence.Sure };
                    am.Entries.Add(guns[i]);
                    mm.Actions[ids[i]] = am;
                    free.Remove(guns[i]); mm.Owner[guns[i]] = am.Action;
                }
            }

            // 2) Aynı tuşu paylaşan ikinci görünümler (ör. "7 Medkit" hem tuş hem açılır menü girdisi):
            //    eşleşmiş bir kontrolle aynı tuş + aynı açıklamaya sahip boştaki girdiler ona eklenir.
            foreach (var am in mm.Actions.Values.ToList())
            {
                if (am.Action.Kind != ActionKind.Single) continue;
                var code = am.Code;
                if (!code.HasValue) continue;
                var desc = (am.Primary.Description ?? "").Trim();
                var twins = free.Where(e => e.KeySlots.Any(s => s.Attr == "AsciiCode" && s.Code == code) &&
                                            desc.Length > 0 && string.Equals((e.Description ?? "").Trim(), desc, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var t in twins) { am.Entries.Add(t); free.Remove(t); mm.Owner[t] = am.Action; }
            }

            // 3) Fare kilidi: moddaki tüm LOCK_AsciiCode / ShowOnLockAsciiCode taşıyan girdiler
            var lockEntries = mode.Entries.Where(e => e.KeySlots.Any(s => s.IsLockSlot)).ToList();
            if (lockEntries.Count > 0)
                mm.Actions["mouselock"] = new ActionMatch { Action = Get("mouselock"), Confidence = MatchConfidence.Sure, Entries = lockEntries };

            // 4) tahmini eşleşme: açıklaması boş girdilerde varsayılan tuş
            foreach (var a in Actions)
            {
                if (a.Kind != ActionKind.Single || a.DefaultCode == 0 || mm.Actions.ContainsKey(a.Id)) continue;
                var c = free.FirstOrDefault(e => !e.IsEx && e.Switches.Count == 0 &&
                                                 e.KeySlots.Any(s => s.Attr == "AsciiCode" && s.Code == a.DefaultCode));
                if (c == null) continue;
                var am = new ActionMatch { Action = a, Confidence = MatchConfidence.Guess };
                am.Entries.Add(c);
                mm.Actions[a.Id] = am;
                free.Remove(c); mm.Owner[c] = a;
            }

            mm.Unclaimed = free;
            return mm;
        }

        static readonly HashSet<string> mouseOnlyTypes = new HashSet<string> { "LClick", "RClick", "CrossKey", "Drive", "WheelSlip", "WheelClick", "WheelZoom", "WheelPointZoom" };
        public static bool IsMouseOnlyType(MapEntry e) { return mouseOnlyTypes.Contains(e.Type); }

        static bool SafeRule(GameAction a, MapEntry e)
        {
            try { return a.Rule(e); } catch { return false; }
        }

        /// <summary>Bağlamsal (başka bir tuşun içinde çalışan) işlevin hangi girdilerde olduğunu bulur.</summary>
        public static List<MapEntry> FindContextHosts(GameAction a, KeyMapMode mode)
        {
            var r = new List<MapEntry>();
            foreach (var e in mode.Entries)
            {
                bool hit = false;
                foreach (var c in e.Children)
                {
                    if (c.Name != "SwitchOperation") continue;
                    string en = c.Get("EnableSwitch") ?? "";
                    string d = c.Get("Description") ?? "";
                    bool hasSw = a.ContextSwitch != null && a.ContextSwitch.Length > 0;
                    bool swHit = hasSw && a.ContextSwitch.Any(s => en.Split('|').Any(p => p.Trim() == s));
                    bool dHit = a.ContextDesc != null && a.ContextDesc.IsMatch(d);
                    if ((!hasSw || swHit) && (a.ContextDesc == null || dHit)) { hit = true; break; }
                }
                if (hit) r.Add(e);
            }
            return r;
        }
    }
}
