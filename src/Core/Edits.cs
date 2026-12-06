using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KeyLoop.Core
{
    /// <summary>
    /// TVM belgesi üzerindeki tüm değişiklik işlemleri. Her işlem yalnızca ilgili özniteliğin
    /// değerini (veya eklenen/silinen öğeyi) değiştirir; dosyanın geri kalanı bayt bayt korunur.
    /// </summary>
    public static class Editor
    {
        /// <summary>Girdiyi yeniden ayrıştırılmış belgede bulur.</summary>
        public static MapEntry Find(TvmDocument doc, string apk, int modeId, int index)
        {
            var it = doc.FindItem(apk);
            if (it == null) return null;
            var m = it.FindMode(modeId);
            if (m == null || index < 0 || index >= m.Entries.Count) return null;
            return m.Entries[index];
        }

        public static MapEntry Refind(TvmDocument doc, MapEntry stale)
        {
            return Find(doc, stale.Mode.Item.ApkName, stale.Mode.ModeId, stale.Index);
        }

        public static KeySlot FindSlot(MapEntry e, string slotId)
        {
            return e.KeySlots.FirstOrDefault(s => s.Id == slotId);
        }

        /// <summary>Bir tuş yuvasının kodunu değiştirir. Gerekirse görünen etiketi (ItemName) de günceller.</summary>
        public static void SetKey(TvmDocument doc, MapEntry e, string slotId, int code)
        {
            var slot = FindSlot(e, slotId);
            if (slot == null) throw new InvalidOperationException("Tuş yuvası bulunamadı: " + slotId);
            if (!KeyCodes.IsWritableToGameLoop(code))
                throw new InvalidOperationException(KeyCodes.Name(code) + " GameLoop dosyasına yazılabilen doğrulanmış bir tuş değil.");
            var edits = new List<TextEdit>();
            int? old = slot.Code;
            edits.Add(slot.Tag.SetEdit(slot.Attr, code.ToString(CultureInfo.InvariantCulture)));

            // Etiket: eski tuşun adıyla aynıysa yeni tuşun adına çevir (ör. "C" -> "Z").
            if (slot.Attr == "AsciiCode" && slot.DriveIndex < 0 && old.HasValue && e.Has("ItemName"))
            {
                string item = e.ItemName.Trim();
                if (LabelMatches(item, old.Value))
                    edits.Add(e.SetEdit("ItemName", KeyCodes.ItemLabel(code)));
            }
            else if (e.Type == "CrossKey" && slot.Attr.EndsWith("_AsciiCode") && !slot.IsLockSlot && e.Has("ItemName"))
            {
                // "WASD" etiketini yeni yön tuşlarına göre yeniden oluştur (yalnızca tek karakterli tuşlarda).
                var codes = new Dictionary<string, int?>();
                foreach (var s in e.KeySlots) codes[s.Attr] = s.Attr == slot.Attr ? code : s.Code;
                string[] order = { "UP_AsciiCode", "LEFT_AsciiCode", "DOWN_AsciiCode", "RIGHT_AsciiCode" };
                var sb = new StringBuilder();
                bool ok = true;
                foreach (var o in order)
                {
                    int? c; codes.TryGetValue(o, out c);
                    string n = c.HasValue ? KeyCodes.NameOrNull(c.Value) : null;
                    if (n == null || n.Length != 1) { ok = false; break; }
                    sb.Append(n);
                }
                string cur = e.ItemName;
                bool curIsLetters = cur.Length == 4 && cur.All(ch => char.IsLetterOrDigit(ch));
                if (ok && curIsLetters) edits.Add(e.SetEdit("ItemName", sb.ToString()));
            }
            doc.Apply(edits);
        }

        static bool LabelMatches(string label, int code)
        {
            if (string.IsNullOrEmpty(label)) return false;
            if (string.Equals(label, KeyCodes.ItemLabel(code), StringComparison.OrdinalIgnoreCase)) return true;
            string n = KeyCodes.NameOrNull(code);
            if (n != null && string.Equals(label, n, StringComparison.OrdinalIgnoreCase)) return true;
            if (code == 32 && label.Equals("Spacebar", StringComparison.OrdinalIgnoreCase)) return true;
            if (code == 27 && label.Equals("Escape", StringComparison.OrdinalIgnoreCase)) return true;
            if (code == 20 && label.Equals("Caps", StringComparison.OrdinalIgnoreCase)) return true;
            if (code == 17 && label.Equals("Control", StringComparison.OrdinalIgnoreCase)) return true;
            if (code == KeyCodes.MouseRight && label.Equals("Right Mouse Button", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>Kontrolün ekrandaki konumunu değiştirir (0..1 oranları; çözünürlükten bağımsız).
        /// Aynı noktada duran bağlam (SwitchOperation) noktaları ve kaydırma yolu da birlikte taşınır.</summary>
        public static void Move(TvmDocument doc, MapEntry e, double x, double y)
        {
            x = Clamp01(x); y = Clamp01(y);
            double ox = e.X, oy = e.Y;
            double dx = x - ox, dy = y - oy;
            var edits = new List<TextEdit>();
            edits.Add(e.SetEdit("Point_X", Fmt.Coord(x)));
            edits.Add(e.SetEdit("Point_Y", Fmt.Coord(y)));
            if (ox >= 0 && oy >= 0)
            {
                foreach (var c in e.Children)
                {
                    var cx = c.GetDouble("Point_X"); var cy = c.GetDouble("Point_Y");
                    if (cx.HasValue && cy.HasValue && Math.Abs(cx.Value - ox) < 0.0006 && Math.Abs(cy.Value - oy) < 0.0006)
                    {
                        edits.Add(c.SetEdit("Point_X", Fmt.Coord(x)));
                        edits.Add(c.SetEdit("Point_Y", Fmt.Coord(y)));
                    }
                }
                var clx = e.GetDouble("Click_X"); var cly = e.GetDouble("Click_Y");
                if (clx.HasValue && cly.HasValue && Math.Abs(clx.Value - ox) < 0.0006 && Math.Abs(cly.Value - oy) < 0.0006)
                {
                    edits.Add(e.SetEdit("Click_X", Fmt.Coord(x)));
                    edits.Add(e.SetEdit("Click_Y", Fmt.Coord(y)));
                }
                var slide = e.Get("KeyMouseSlidePoints");
                if (!string.IsNullOrEmpty(slide))
                {
                    string moved = Regex.Replace(slide, @"\(\s*([-0-9.]+)\s*,\s*([-0-9.]+)\s*,", m =>
                    {
                        double px, py;
                        if (!double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out px) ||
                            !double.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out py)) return m.Value;
                        return "(" + Fmt.Coord(px + dx) + "," + Fmt.Coord(py + dy) + ",";
                    });
                    edits.Add(e.SetEdit("KeyMouseSlidePoints", moved));
                }
            }
            doc.Apply(edits);
        }

        public static void SetAttr(TvmDocument doc, MapEntry e, string name, string value)
        {
            doc.Apply(e.SetEdit(name, value));
        }

        public static void SetDescription(TvmDocument doc, MapEntry e, string desc)
        {
            doc.Apply(e.SetEdit("Description", desc ?? ""));
        }

        /// <summary>Joystick (CrossKey) / serbest bakış (KeyMove) gibi alanlı kontrollerin boyutu: Offset.</summary>
        public static bool HasSize(MapEntry e)
        {
            return (e.Type == "CrossKey" || e.Type == "KeyMove") && (e.GetDouble("Offset").HasValue || e.GetDouble("MoveRange").HasValue);
        }

        public static void SetSize(TvmDocument doc, MapEntry e, double offset)
        {
            if (!HasSize(e)) throw new InvalidOperationException("Bu kontrol türünün GameLoop'ta ayarlanabilir bir boyutu yok.");
            if (!e.Has("Offset") && e.Has("MoveRange"))
            {
                // GameLoop 7 biçimi: hareket mesafesi piksel benzeri birimle (MoveRange)
                doc.Apply(e.SetEdit("MoveRange", Fmt.Num(Math.Max(5, Math.Min(300, offset)))));
                return;
            }
            offset = Math.Max(0.005, Math.Min(0.5, offset));
            doc.Apply(e.SetEdit("Offset", Fmt.Num(offset)));
        }

        /// <summary>Moda yeni bir dokunma tuşu ekler (GameLoop'un kendi "tıklama" girdisiyle aynı biçimde).</summary>
        public static int AddTap(TvmDocument doc, KeyMapMode mode, int code, double x, double y, string description)
        {
            if (!KeyCodes.IsWritableToGameLoop(code))
                throw new InvalidOperationException(KeyCodes.Name(code) + " GameLoop dosyasına yazılabilen doğrulanmış bir tuş değil.");
            string nl = doc.NewLine;
            string indent = "";
            if (mode.Entries.Count > 0) indent = LineIndent(doc.Text, mode.Entries[mode.Entries.Count - 1].Start);
            string el = "<KeyMapping ItemName=\"" + Parser.Escape(KeyCodes.ItemLabel(code)) + "\" Point_X=\"" + Fmt.Coord(x) +
                        "\" Point_Y=\"" + Fmt.Coord(y) + "\" Description=\"" + Parser.Escape(description ?? "") +
                        "\" MiniVisiable=\"true\" MiniDisable=\"false\" AsciiCode=\"" + code.ToString(CultureInfo.InvariantCulture) + "\"/>";
            // GameLoop 7: mevcut basit bir tuşun öznitelik yapısını birebir kopyala (PreviewId benzersiz)
            var tpl = mode.Entries.LastOrDefault(q => !q.IsEx && q.Has("PreviewId") && q.SelfClosing);
            if (tpl != null)
            {
                var used = new HashSet<string>(mode.Item.Modes.SelectMany(mm => mm.Entries).Select(q => q.Get("PreviewId")).Where(v => v != null));
                long pid = 0;
                foreach (var v in used) { long t; if (long.TryParse(v, out t) && t > pid) pid = t; }
                pid = pid > 0 ? pid + 1 : 90000000 + new Random().Next(1000000);
                while (used.Contains(pid.ToString())) pid++;
                var sbt = new StringBuilder("<KeyMapping");
                foreach (var at in tpl.Attrs)
                {
                    string v = at.Value;
                    switch (at.Name)
                    {
                        case "ItemName": v = KeyCodes.ItemLabel(code); break;
                        case "Point_X": v = Fmt.Coord(x); break;
                        case "Point_Y": v = Fmt.Coord(y); break;
                        case "Remark": v = description ?? ""; break;
                        case "PreviewId": v = pid.ToString(); break;
                        case "AsciiCode": v = code.ToString(CultureInfo.InvariantCulture); break;
                    }
                    sbt.Append(' ').Append(at.Name).Append("=\"").Append(Parser.Escape(v)).Append('"');
                }
                if (!tpl.Has("Remark")) sbt.Append(" Remark=\"").Append(Parser.Escape(description ?? "")).Append('"');
                sbt.Append("/>");
                el = sbt.ToString();
            }
            if (mode.SelfClosing)
            {
                // <KeyMapMode .../>  ->  <KeyMapMode ...>\n<KeyMapping/>\n</KeyMapMode>
                var t = mode.Tag;
                int slash = doc.Text.LastIndexOf("/>", t.StartTagEnd - 1, StringComparison.Ordinal);
                doc.Apply(new TextEdit(slash, 2, ">" + nl + el + nl + "</KeyMapMode>"));
                return 0;
            }
            int pos = mode.BodyEnd;
            // kapanış etiketinin bulunduğu satırın başına ekle
            int lineStart = pos;
            while (lineStart > mode.BodyStart && (doc.Text[lineStart - 1] == ' ' || doc.Text[lineStart - 1] == '\t')) lineStart--;
            bool atLineStart = lineStart == 0 || doc.Text[lineStart - 1] == '\n';
            string ins = atLineStart ? indent + el + nl : nl + indent + el + nl;
            doc.Apply(new TextEdit(atLineStart ? lineStart : pos, 0, ins));
            return mode.Entries.Count; // yeni girdinin sırası (sona eklendi)
        }

        static string LineIndent(string t, int pos)
        {
            int s = pos;
            while (s > 0 && (t[s - 1] == ' ' || t[s - 1] == '\t')) s--;
            return t.Substring(s, pos - s);
        }

        /// <summary>Girdiyi (satırıyla birlikte) siler.</summary>
        public static void Delete(TvmDocument doc, MapEntry e)
        {
            string t = doc.Text;
            int s = e.Start, end = e.End;
            int ls = s;
            while (ls > 0 && (t[ls - 1] == ' ' || t[ls - 1] == '\t')) ls--;
            bool ownLine = ls == 0 || t[ls - 1] == '\n';
            int le = end;
            while (le < t.Length && (t[le] == ' ' || t[le] == '\t')) le++;
            if (ownLine && le < t.Length && (t[le] == '\r' || t[le] == '\n'))
            {
                if (t[le] == '\r' && le + 1 < t.Length && t[le + 1] == '\n') le += 2; else le += 1;
                doc.Apply(new TextEdit(ls, le - ls, ""));
            }
            else doc.Apply(new TextEdit(s, end - s, ""));
        }

        static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }

        /// <summary>İki belge arasında farklı olan karakter aralığını döndürür (doğrulama için).</summary>
        public static void DiffRange(string a, string b, out int prefix, out int suffix)
        {
            int n = Math.Min(a.Length, b.Length);
            prefix = 0;
            while (prefix < n && a[prefix] == b[prefix]) prefix++;
            suffix = 0;
            while (suffix < n - prefix && a[a.Length - 1 - suffix] == b[b.Length - 1 - suffix]) suffix++;
        }
    }
}
