using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KeyLoop.Core
{
    /// <summary>
    /// GameLoop'un %APPDATA%\AndroidTbox\TVM_&lt;id&gt;.xml dosyası.
    ///
    /// Dosya yapısı (gerçek dosyalardan doğrulandı):
    ///   &lt;Item ApkName="com.tencent.ig" ...&gt;
    ///     &lt;StartInfo/&gt; &lt;LastMode ModeID=".."/&gt; &lt;VersionInfo/&gt; &lt;Switch Name=".." TextureId=".."/&gt;...
    ///     &lt;KeyMapMode ModeID="1" Name="Normal 720"&gt;
    ///        &lt;KeyMapping ItemName="C" Point_X="0.89" Point_Y="0.96" Description="Crouch" AsciiCode="67"&gt;
    ///           &lt;SwitchOperation EnableSwitch="Squat" .../&gt;
    ///        &lt;/KeyMapping&gt;
    ///        &lt;KeyMappingEx Type="CrossKey" UP_AsciiCode="87" .../&gt;
    ///     &lt;/KeyMapMode&gt;
    ///   &lt;/Item&gt;
    ///
    /// Dosya tek kök öğeli geçerli bir XML değildir ve Çince metinler içerir. Bu nedenle bir XML
    /// kütüphanesiyle yeniden yazılmaz: yalnızca değişen karakter aralıkları "cerrahi" olarak
    /// değiştirilir; geri kalan her bayt korunur.
    /// </summary>
    public sealed class TvmDocument
    {
        public string Path { get; private set; }
        public string Text { get; private set; }
        public bool HasBom { get; private set; }
        public string NewLine { get; private set; }
        public List<GameItem> Items { get; private set; }
        public int VmId { get; private set; }
        /// <summary>GameLoop 7 veritabanından geldiyse Gl7Source.</summary>
        public object Source { get; set; }
        public bool IsGl7 { get { return Source is Gl7Source; } }

        /// <summary>TVM_*.xml, GameLoop 7 Configs.db veya GameLoop 7 yedeği (gl7_keymaps.json).</summary>
        public static TvmDocument LoadAny(string path)
        {
            if (Gl7Store.IsGl7Path(path)) return Gl7Store.Load(path);
            return Load(path);
        }

        TvmDocument() { }

        public static TvmDocument Load(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            var doc = FromBytes(bytes);
            doc.Path = path;
            var m = System.Text.RegularExpressions.Regex.Match(System.IO.Path.GetFileName(path) ?? "", @"^TVM_(\d+)\.xml$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            doc.VmId = m.Success ? int.Parse(m.Groups[1].Value) : 0;
            return doc;
        }

        public static TvmDocument FromBytes(byte[] bytes)
        {
            bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var strict = new UTF8Encoding(false, true);
            string text;
            try { text = strict.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)); }
            catch (DecoderFallbackException)
            {
                throw new TvmFormatException("Dosya UTF-8 olarak okunamadı. GameLoop dosyayı farklı bir kodlamayla yazmış olabilir; " +
                                             "veri kaybını önlemek için düzenleme yapılmadı.");
            }
            var d = new TvmDocument();
            d.HasBom = bom;
            d.SetText(text);
            return d;
        }

        public static TvmDocument FromText(string text, string path = null)
        {
            var d = new TvmDocument();
            d.Path = path;
            d.SetText(text);
            return d;
        }

        public TvmDocument Clone()
        {
            var d = new TvmDocument();
            d.Path = Path; d.HasBom = HasBom; d.VmId = VmId; d.Source = Source;
            d.SetText(Text);
            return d;
        }

        public byte[] ToBytes()
        {
            var enc = new UTF8Encoding(false);
            byte[] body = enc.GetBytes(Text);
            if (!HasBom) return body;
            var r = new byte[body.Length + 3];
            r[0] = 0xEF; r[1] = 0xBB; r[2] = 0xBF;
            Buffer.BlockCopy(body, 0, r, 3, body.Length);
            return r;
        }

        void SetText(string text)
        {
            Text = text;
            NewLine = text.Contains("\r\n") ? "\r\n" : "\n";
            Items = Parser.ParseItems(text);
        }

        public GameItem FindItem(string apk)
        {
            return Items.FirstOrDefault(i => i.ApkName == apk);
        }

        /// <summary>Düzenlemeleri uygular (sondan başa) ve modeli yeniden oluşturur.</summary>
        public void Apply(IEnumerable<TextEdit> edits)
        {
            var list = edits.OrderByDescending(e => e.Start).ThenByDescending(e => e.Length).ToList();
            for (int i = 1; i < list.Count; i++)
            {
                if (list[i].Start + list[i].Length > list[i - 1].Start)
                    throw new InvalidOperationException("Çakışan düzenleme aralıkları");
            }
            var sb = new StringBuilder(Text);
            foreach (var e in list)
            {
                sb.Remove(e.Start, e.Length);
                sb.Insert(e.Start, e.Replacement);
            }
            SetText(sb.ToString());
        }

        public void Apply(TextEdit e) { Apply(new[] { e }); }
    }

    public class TvmFormatException : Exception
    {
        public TvmFormatException(string m) : base(m) { }
    }

    public struct TextEdit
    {
        public int Start; public int Length; public string Replacement;
        public TextEdit(int start, int length, string repl) { Start = start; Length = length; Replacement = repl; }
    }

    public sealed class XAttr
    {
        public string Name;
        public string RawValue;     // dosyadaki haliyle (entity'ler çözülmemiş)
        public int ValueStart;      // RawValue'nun belgedeki başlangıcı
        public int Start;           // öznitelik adının başlangıcı
        public int End;             // kapanış tırnağından sonrası
        public string Value { get { return Parser.Unescape(RawValue); } }
    }

    /// <summary>Bir başlangıç etiketi (&lt;Tag a="b" ... &gt; veya /&gt;).</summary>
    public class XTag
    {
        public string Name;
        public int Start;           // '<'
        public int StartTagEnd;     // '>' sonrası
        public bool SelfClosing;
        public int InsertPos;       // yeni öznitelik eklenecek konum ('/>' ya da '>' öncesi, boşluklar atlanarak)
        public List<XAttr> Attrs = new List<XAttr>();

        public XAttr Attr(string name)
        {
            for (int i = 0; i < Attrs.Count; i++) if (Attrs[i].Name == name) return Attrs[i];
            return null;
        }
        public string Get(string name) { var a = Attr(name); return a == null ? null : a.Value; }
        public bool Has(string name) { return Attr(name) != null; }

        public int? GetInt(string name)
        {
            var s = Get(name);
            int v;
            if (s != null && int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
            return null;
        }
        public double? GetDouble(string name)
        {
            var s = Get(name);
            double v;
            if (s != null && double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return null;
        }

        /// <summary>Özniteliği değiştiren (yoksa ekleyen) düzenleme.</summary>
        public TextEdit SetEdit(string name, string value)
        {
            var a = Attr(name);
            string raw = Parser.Escape(value);
            if (a != null) return new TextEdit(a.ValueStart, a.RawValue.Length, raw);
            return new TextEdit(InsertPos, 0, " " + name + "=\"" + raw + "\"");
        }
    }

    public sealed class MapEntry : XTag
    {
        public int Index;            // mod içindeki sıra
        public int End;              // öğenin bitişi (kapanış etiketi dahil)
        public List<XTag> Children = new List<XTag>();
        public KeyMapMode Mode;

        public bool IsEx { get { return Name == "KeyMappingEx"; } }
        public string Type { get { return Get("Type") ?? ""; } }
        public string ItemName { get { return Get("ItemName") ?? ""; } }
        public string Description { get { return Get("Description") ?? ""; } }
        public double X { get { return GetDouble("Point_X") ?? -1; } }
        public double Y { get { return GetDouble("Point_Y") ?? -1; } }

        HashSet<string> switches;
        /// <summary>SwitchOperation'larda geçen tüm EnableSwitch adları (bağlam parmak izi).</summary>
        public HashSet<string> Switches
        {
            get
            {
                if (switches == null)
                {
                    switches = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var c in Children)
                    {
                        if (c.Name != "SwitchOperation") continue;
                        var v = c.Get("EnableSwitch");
                        if (v == null) continue;
                        foreach (var p in v.Split('|'))
                        {
                            var n = p.Trim();
                            int colon = n.IndexOf(':');
                            if (colon >= 0) n = n.Substring(0, colon);
                            if (n.Length > 0) switches.Add(n);
                        }
                    }
                }
                return switches;
            }
        }

        public IEnumerable<string> SwitchDescriptions
        {
            get
            {
                foreach (var c in Children)
                    if (c.Name == "SwitchOperation")
                    {
                        var d = c.Get("Description");
                        if (!string.IsNullOrWhiteSpace(d)) yield return d;
                    }
            }
        }

        /// <summary>Bu girdideki tüm tuş yuvaları (AsciiCode, UP_AsciiCode, DriveKey...).</summary>
        public List<KeySlot> KeySlots
        {
            get
            {
                var r = new List<KeySlot>();
                foreach (var name in KeySlot.EntryAttrNames)
                {
                    if (!Has(name)) continue;
                    r.Add(new KeySlot(this, this, name));
                }
                int d = 0;
                foreach (var c in Children)
                {
                    if (c.Name == "DriveKey" && c.Has("AsciiCode")) r.Add(new KeySlot(this, c, "AsciiCode") { DriveIndex = d++ });
                }
                return r;
            }
        }

        public string DisplayName
        {
            get
            {
                var d = Description;
                if (!string.IsNullOrWhiteSpace(d)) return d;
                var sd = SwitchDescriptions.FirstOrDefault();
                if (sd != null) return sd;
                return ItemName;
            }
        }

        public string Key
        {
            get { return Mode.Item.ApkName + "|" + Mode.ModeId + "|" + Index; }
        }

        public override string ToString() { return Name + " " + ItemName + " (" + Description + ")"; }
    }

    /// <summary>Bir girdideki tek bir tuş özniteliği.</summary>
    public sealed class KeySlot
    {
        public static readonly string[] EntryAttrNames = {
            "AsciiCode", "UP_AsciiCode", "DOWN_AsciiCode", "LEFT_AsciiCode", "RIGHT_AsciiCode",
            "LOCK_AsciiCode", "ShowOnLockAsciiCode"
        };

        public MapEntry Entry; public XTag Tag; public string Attr; public int DriveIndex = -1;
        public KeySlot(MapEntry e, XTag t, string a) { Entry = e; Tag = t; Attr = a; }

        public int? Code
        {
            get
            {
                var s = Tag.Get(Attr);
                int v;
                if (s != null && int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) return v;
                return null;
            }
        }
        public string RawValue { get { return Tag.Get(Attr); } }

        public bool IsLockSlot { get { return Attr == "LOCK_AsciiCode" || Attr == "ShowOnLockAsciiCode"; } }

        public string Label
        {
            get
            {
                switch (Attr)
                {
                    case "UP_AsciiCode": return "İleri";
                    case "DOWN_AsciiCode": return "Geri";
                    case "LEFT_AsciiCode": return "Sol";
                    case "RIGHT_AsciiCode": return "Sağ";
                    case "LOCK_AsciiCode": return "Fare kilidi";
                    case "ShowOnLockAsciiCode": return "Kilitliyken göster";
                }
                if (DriveIndex >= 0)
                {
                    int? c = Code;
                    if (c == 87) return "Araç ileri"; if (c == 83) return "Araç geri";
                    if (c == 65) return "Araç sol"; if (c == 68) return "Araç sağ";
                    return "Araç tuşu " + (DriveIndex + 1);
                }
                return "Tuş";
            }
        }

        /// <summary>Yuvanın kimliği (yeniden ayrıştırma sonrası bulmak için).</summary>
        public string Id { get { return Attr + (DriveIndex >= 0 ? "#" + DriveIndex : ""); } }
    }

    public sealed class KeyMapMode
    {
        public GameItem Item;
        public int ModeId;
        public string Name;
        public int Start, End;
        public int BodyStart, BodyEnd;      // kapanış etiketinden önceki konum = BodyEnd
        public bool SelfClosing;
        public XTag Tag;
        public List<MapEntry> Entries = new List<MapEntry>();

        public string DisplayName
        {
            get { return string.IsNullOrWhiteSpace(Name) ? "Mod " + ModeId : Name + " (Mod " + ModeId + ")"; }
        }
        public override string ToString() { return DisplayName; }
    }

    public sealed class GameItem
    {
        public string ApkName;
        public string Note;
        public int Start, End, BodyStart, BodyEnd;
        public XTag Tag;
        public XTag LastModeTag;
        public int? LastModeId;
        public string VersionInfo;
        public List<string> SwitchNames = new List<string>();
        public List<KeyMapMode> Modes = new List<KeyMapMode>();

        public KeyMapMode FindMode(int id) { return Modes.FirstOrDefault(m => m.ModeId == id); }

        public KeyMapMode ActiveMode
        {
            get
            {
                if (LastModeId.HasValue)
                {
                    var m = FindMode(LastModeId.Value);
                    if (m != null) return m;
                }
                return Modes.FirstOrDefault();
            }
        }

        public bool IsPubg { get { return Games.IsPubg(ApkName); } }
        public string DisplayName { get { return Games.Name(ApkName); } }
        public override string ToString() { return DisplayName; }
    }

    public static class Games
    {
        static readonly Dictionary<string, string> known = new Dictionary<string, string> {
            { "com.tencent.ig", "PUBG Mobile (Global)" },
            { "com.tencent.igfit", "PUBG Mobile (Flash / Lite yapı)" },
            { "com.pubg.krmobile", "PUBG Mobile (Kore)" },
            { "com.vng.pubgmobile", "PUBG Mobile (Vietnam)" },
            { "com.rekoo.pubgm", "PUBG Mobile (Tayvan)" },
            { "com.pubg.imobile", "BGMI (Hindistan)" },
            { "com.tencent.tmgp.pubgmhd", "Peace Elite / PUBG (Çin)" },
            { "com.tencent.iglite", "PUBG Mobile Lite" },
        };
        static string Pkg(string apk) { if (apk == null) return null; int at = apk.IndexOf('@'); return at > 0 ? apk.Substring(0, at) : apk; }
        public static bool IsPubg(string apk) { return apk != null && known.ContainsKey(Pkg(apk)); }
        public static string Name(string apk)
        {
            string n;
            if (apk != null && known.TryGetValue(Pkg(apk), out n)) return n + "  ·  " + apk;
            return apk;
        }
        public static IEnumerable<string> PubgPackages { get { return known.Keys; } }
    }

    static class Parser
    {
        public static string Unescape(string s)
        {
            if (s == null || s.IndexOf('&') < 0) return s;
            return s.Replace("&quot;", "\"").Replace("&apos;", "'").Replace("&lt;", "<").Replace("&gt;", ">")
                    .Replace("&#10;", "\n").Replace("&#13;", "\r").Replace("&amp;", "&");
        }

        public static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        static bool IsNameChar(char c)
        {
            return !(char.IsWhiteSpace(c) || c == '=' || c == '/' || c == '>' || c == '<' || c == '"' || c == '\'');
        }

        /// <summary>pos konumundaki '&lt;' ile başlayan başlangıç etiketini okur.</summary>
        public static XTag ReadTag<T>(string t, int pos) where T : XTag, new()
        {
            int i = pos + 1;
            int ns = i;
            while (i < t.Length && IsNameChar(t[i])) i++;
            var tag = new T();
            tag.Name = t.Substring(ns, i - ns);
            tag.Start = pos;
            while (i < t.Length)
            {
                while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
                if (i >= t.Length) break;
                char c = t[i];
                if (c == '>')
                {
                    tag.SelfClosing = false; tag.StartTagEnd = i + 1;
                    tag.InsertPos = TrimBack(t, i, pos);
                    return tag;
                }
                if (c == '/' && i + 1 < t.Length && t[i + 1] == '>')
                {
                    tag.SelfClosing = true; tag.StartTagEnd = i + 2;
                    tag.InsertPos = TrimBack(t, i, pos);
                    return tag;
                }
                int an = i;
                while (i < t.Length && IsNameChar(t[i])) i++;
                if (i == an) { i++; continue; } // tanınmayan karakter: atla
                string name = t.Substring(an, i - an);
                while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
                if (i < t.Length && t[i] == '=')
                {
                    i++;
                    while (i < t.Length && char.IsWhiteSpace(t[i])) i++;
                    if (i < t.Length && (t[i] == '"' || t[i] == '\''))
                    {
                        char q = t[i];
                        int vs = i + 1;
                        int ve = t.IndexOf(q, vs);
                        if (ve < 0) ve = t.Length;
                        tag.Attrs.Add(new XAttr { Name = name, RawValue = t.Substring(vs, ve - vs), ValueStart = vs, Start = an, End = Math.Min(ve + 1, t.Length) });
                        i = ve + 1;
                    }
                }
            }
            tag.StartTagEnd = t.Length;
            tag.InsertPos = t.Length;
            return tag;
        }

        static int TrimBack(string t, int i, int min)
        {
            while (i - 1 > min && char.IsWhiteSpace(t[i - 1])) i--;
            return i;
        }

        /// <summary>[from, to) aralığında adı verilen etiketin açılışlarını bulur ('&lt;Name' + ayırıcı).</summary>
        static int FindOpen(string t, string name, int from, int to)
        {
            int i = from;
            while (true)
            {
                i = t.IndexOf("<" + name, i, StringComparison.Ordinal);
                if (i < 0 || i >= to) return -1;
                int after = i + 1 + name.Length;
                if (after < t.Length && !IsNameChar(t[after])) return i;
                i = after;
            }
        }

        public static List<GameItem> ParseItems(string t)
        {
            var items = new List<GameItem>();
            int pos = 0;
            while (true)
            {
                int s = FindOpen(t, "Item", pos, t.Length);
                if (s < 0) break;
                var tag = ReadTag<XTag>(t, s);
                var gi = new GameItem { Tag = tag, Start = s, ApkName = tag.Get("ApkName") ?? "", BodyStart = tag.StartTagEnd };
                gi.Note = tag.Attrs.Where(a => a.Name != "ApkName" && a.Name != "VersionCode").Select(a => a.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                if (tag.SelfClosing)
                {
                    gi.End = gi.BodyEnd = tag.StartTagEnd;
                    pos = tag.StartTagEnd;
                    items.Add(gi);
                    continue;
                }
                int close = t.IndexOf("</Item>", tag.StartTagEnd, StringComparison.Ordinal);
                if (close < 0) { close = t.Length; gi.End = t.Length; }
                else gi.End = close + "</Item>".Length;
                gi.BodyEnd = close;
                ParseItemBody(t, gi);
                items.Add(gi);
                pos = gi.End;
            }
            return items;
        }

        static void ParseItemBody(string t, GameItem gi)
        {
            int lm = FindOpen(t, "LastMode", gi.BodyStart, gi.BodyEnd);
            if (lm >= 0)
            {
                gi.LastModeTag = ReadTag<XTag>(t, lm);
                gi.LastModeId = gi.LastModeTag.GetInt("ModeID");
            }
            int vi = FindOpen(t, "VersionInfo", gi.BodyStart, gi.BodyEnd);
            if (vi >= 0)
            {
                var vt = ReadTag<XTag>(t, vi);
                gi.VersionInfo = vt.Get("Version");
            }
            int p = gi.BodyStart;
            while (true)
            {
                int sw = FindOpen(t, "Switch", p, gi.BodyEnd);
                if (sw < 0) break;
                var st = ReadTag<XTag>(t, sw);
                var n = st.Get("Name");
                if (n != null) gi.SwitchNames.Add(n);
                p = st.StartTagEnd;
            }
            p = gi.BodyStart;
            while (true)
            {
                int ms = FindOpen(t, "KeyMapMode", p, gi.BodyEnd);
                if (ms < 0) break;
                var mt = ReadTag<XTag>(t, ms);
                var mode = new KeyMapMode { Item = gi, Tag = mt, Start = ms, ModeId = mt.GetInt("ModeID") ?? 0, Name = mt.Get("Name") ?? "" };
                if (mt.SelfClosing)
                {
                    mode.SelfClosing = true;
                    mode.End = mode.BodyStart = mode.BodyEnd = mt.StartTagEnd;
                }
                else
                {
                    int close = t.IndexOf("</KeyMapMode>", mt.StartTagEnd, StringComparison.Ordinal);
                    if (close < 0 || close > gi.BodyEnd) close = gi.BodyEnd;
                    mode.BodyStart = mt.StartTagEnd;
                    mode.BodyEnd = close;
                    mode.End = Math.Min(close + "</KeyMapMode>".Length, t.Length);
                    ParseEntries(t, mode);
                }
                gi.Modes.Add(mode);
                p = mode.End;
            }
        }

        static void ParseEntries(string t, KeyMapMode mode)
        {
            int p = mode.BodyStart;
            int idx = 0;
            while (p < mode.BodyEnd)
            {
                int a = FindOpen(t, "KeyMapping", p, mode.BodyEnd);
                int b = FindOpen(t, "KeyMappingEx", p, mode.BodyEnd);
                int s;
                if (a < 0) s = b; else if (b < 0) s = a; else s = Math.Min(a, b);
                if (s < 0) break;
                var e = (MapEntry)ReadTag<MapEntry>(t, s);
                e.Mode = mode;
                e.Index = idx++;
                if (e.SelfClosing) e.End = e.StartTagEnd;
                else
                {
                    string closeTag = "</" + e.Name + ">";
                    int close = t.IndexOf(closeTag, e.StartTagEnd, StringComparison.Ordinal);
                    if (close < 0 || close > mode.BodyEnd) close = mode.BodyEnd;
                    e.End = Math.Min(close + closeTag.Length, mode.BodyEnd);
                    // alt öğeler
                    int c = e.StartTagEnd;
                    while (true)
                    {
                        int lt = t.IndexOf('<', c);
                        if (lt < 0 || lt >= close) break;
                        if (lt + 1 < t.Length && (t[lt + 1] == '/' || t[lt + 1] == '!' || t[lt + 1] == '?')) { c = lt + 1; continue; }
                        var ct = ReadTag<XTag>(t, lt);
                        e.Children.Add(ct);
                        c = Math.Max(ct.StartTagEnd, lt + 1);
                    }
                }
                mode.Entries.Add(e);
                p = e.End;
            }
        }
    }

    public static class Fmt
    {
        public static string Coord(double v)
        {
            if (v < 0) v = 0; if (v > 1) v = 1;
            return v.ToString("0.000000", CultureInfo.InvariantCulture);
        }
        public static string Num(double v)
        {
            return v.ToString("0.000000", CultureInfo.InvariantCulture);
        }
    }
}
