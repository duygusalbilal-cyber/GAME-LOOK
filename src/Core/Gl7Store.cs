using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KeyLoop.Core
{
    /// <summary>
    /// GameLoop 7.x tuş deposu: %APPDATA%\Tencent\GameLoop\db\Configs.db (SQLite).
    ///   key_map_configs_cache_official.key = "keymap_data.&lt;hesap&gt;.&lt;paket&gt;.&lt;mod&gt;.&lt;düzen&gt;"
    ///   value0 = &lt;KeyMapSolution SolutionName=".."&gt; &lt;KeyMapping .../&gt; ... &lt;/KeyMapSolution&gt;
    ///   "keymap_mode.&lt;hesap&gt;.&lt;paket&gt;.&lt;mod&gt;" value0 = JSON (lastSolutionId, solutions)
    ///   key_map_screenshot(pkg_name, mode_id, solution_id, pic=base64 JPEG)
    /// Her düzen (solution), uygulamanın ortak modelinde bir "mod" olarak gösterilir; böylece tüm
    /// editörler, eşleştirme ve sorun tespiti aynen çalışır. Kaydederken yalnızca değişen düzenin
    /// value0 alanı, eski değeri hâlâ aynıysa güncellenir (iyimser kilit).
    /// </summary>
    public sealed class Gl7Source
    {
        public string DbPath;
        public Dictionary<string, Gl7Sol> Solutions = new Dictionary<string, Gl7Sol>(); // "apk|modeId"
        public Gl7Sol Get(string apk, int modeId) { Gl7Sol s; return Solutions.TryGetValue(apk + "|" + modeId, out s) ? s : null; }
        /// <summary>"paket|oyunModu" → GameLoop'un sunucudan indirdiği resmi düzenin gövdesi.</summary>
        public Dictionary<string, string> Official = new Dictionary<string, string>();
        public string OfficialFor(string apk, int modeId) { var s = Get(apk, modeId); if (s == null) return null; string b; return Official.TryGetValue(s.Pkg + "|" + s.GameMode, out b) ? b : null; }
    }

    public sealed class Gl7Sol
    {
        public string RowKey, Account, Pkg, GameMode, SolutionId, Name;
        public string Original, Prefix, Suffix;
        public bool IsLast;
    }

    public static class Gl7Store
    {
        public const string Table = "key_map_configs_cache_official";
        static readonly Regex rxKey = new Regex(@"^keymap_data\.([^.]+)\.(.+)\.(\d+)\.(\d+)$");

        public static string DefaultPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tencent", "GameLoop", "db", "Configs.db"); }
        }

        public static bool IsGl7Path(string p) { return p != null && p.EndsWith(".db", StringComparison.OrdinalIgnoreCase); }

        /// <summary>Veritabanında en az bir kullanıcı tuş düzeni var mı?</summary>
        public static bool HasKeymaps(string dbPath)
        {
            try
            {
                using (var db = new SqliteDb(dbPath, false))
                    return db.Query("SELECT count(*) FROM " + Table + " WHERE key LIKE 'keymap_data.%'", 1)[0][0] != "0";
            }
            catch { return false; }
        }

        public static Dictionary<string, string> ReadRows(string dbPath)
        {
            var rows = new Dictionary<string, string>();
            using (var db = new SqliteDb(dbPath, false))
                foreach (var r in db.Query("SELECT key, value0 FROM " + Table + " WHERE key LIKE 'keymap_data.%' OR key LIKE 'keymap_mode.%' OR key LIKE 'lastmodeid.%' OR key LIKE 'offcial_config2.%' OR key LIKE 'offcial_keymap_data2.%'", 2))
                    if (r[0] != null) rows[r[0]] = r[1];
            return rows;
        }

        public static TvmDocument Load(string dbPath)
        {
            var doc = FromRows(ReadRows(dbPath), dbPath);
            return doc;
        }

        /// <summary>Satırlardan ortak modele (sanal TVM belgesi) dönüştürür.</summary>
        public static TvmDocument FromRows(Dictionary<string, string> rows, string dbPath)
        {
            var src = new Gl7Source { DbPath = dbPath };
            var groups = new List<KeyValuePair<string, List<Gl7Sol>>>();
            var byGroup = new Dictionary<string, List<Gl7Sol>>();
            foreach (var kv in rows.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                var m = rxKey.Match(kv.Key);
                if (!m.Success || kv.Value == null) continue;
                var s = new Gl7Sol { RowKey = kv.Key, Account = m.Groups[1].Value, Pkg = m.Groups[2].Value, GameMode = m.Groups[3].Value, SolutionId = m.Groups[4].Value, Original = kv.Value };
                int open = kv.Value.IndexOf("<KeyMapSolution", StringComparison.Ordinal);
                if (open < 0) continue;
                var tag = Parser.ReadTag<XTag>(kv.Value, open);
                if (tag.SelfClosing) continue;
                int close = kv.Value.LastIndexOf("</KeyMapSolution>", StringComparison.Ordinal);
                if (close < tag.StartTagEnd) continue;
                s.Prefix = kv.Value.Substring(0, tag.StartTagEnd);
                s.Suffix = kv.Value.Substring(close);
                s.Name = tag.Get("SolutionName") ?? ("Düzen " + s.SolutionId);
                string gk = s.Account + "|" + s.Pkg;
                List<Gl7Sol> l;
                if (!byGroup.TryGetValue(gk, out l)) { byGroup[gk] = l = new List<Gl7Sol>(); groups.Add(new KeyValuePair<string, List<Gl7Sol>>(gk, l)); }
                l.Add(s);
            }

            // resmi düzenler: offcial_keymap_data2.<paket>.<oyunModu>.<resmiDüzen> (en kapsamlısı seçilir)
            var rxOff = new Regex(@"^offcial_keymap_data2\.(.+)\.(\d+)\.(\d+)$");
            foreach (var kv in rows)
            {
                var m = rxOff.Match(kv.Key);
                if (!m.Success || kv.Value == null || kv.Value.IndexOf("<KeyMapping", StringComparison.Ordinal) < 0) continue;
                string k = m.Groups[1].Value + "|" + m.Groups[2].Value;
                string cur;
                if (!src.Official.TryGetValue(k, out cur) || kv.Value.Length > cur.Length) src.Official[k] = kv.Value;
            }

            var sb = new StringBuilder();
            var usedApk = new HashSet<string>();
            // giriş yapılmış hesap varsa önce o gelsin
            foreach (var g in groups.OrderBy(x => x.Key.StartsWith("unlogin|") ? 1 : 0))
            {
                var first = g.Value[0];
                string apk = usedApk.Add(first.Pkg) ? first.Pkg : first.Pkg + "@" + first.Account;
                string last = null, lastMode = null;
                rows.TryGetValue("lastmodeid." + first.Account + "." + first.Pkg, out lastMode);
                foreach (var gm in g.Value.Select(x => x.GameMode).Distinct())
                {
                    string js;
                    if ((lastMode == null || lastMode.Trim() == gm) && rows.TryGetValue("keymap_mode." + first.Account + "." + first.Pkg + "." + gm, out js) && js != null)
                    {
                        try { last = Json.Str((IDictionary<string, object>)Json.Parse(js), "lastSolutionId"); } catch { }
                    }
                }
                bool multiMode = g.Value.Select(x => x.GameMode).Distinct().Count() > 1;
                var ordered = g.Value.OrderBy(x => x.GameMode).ThenBy(x => x.SolutionId).ToList();
                int lastId = 0;
                for (int i = 0; i < ordered.Count; i++) if (ordered[i].SolutionId == last) { lastId = i + 1; ordered[i].IsLast = true; }
                sb.Append("<Item ApkName=\"").Append(Parser.Escape(apk)).Append("\">\r\n");
                if (lastId > 0) sb.Append("<LastMode ModeID=\"").Append(lastId).Append("\"/>\r\n");
                string cfg;
                if (rows.TryGetValue("offcial_config2." + first.Pkg, out cfg) && cfg != null)
                    foreach (Match sw in Regex.Matches(cfg, "<Switch\\s+Name=\"([^\"]+)\""))
                        sb.Append("<Switch Name=\"").Append(sw.Groups[1].Value).Append("\"/>\r\n");
                for (int i = 0; i < ordered.Count; i++)
                {
                    var s = ordered[i];
                    string body = s.Original.Substring(s.Prefix.Length, s.Original.Length - s.Prefix.Length - s.Suffix.Length);
                    string name = s.Name + (multiMode ? " · oyun modu " + s.GameMode : "");
                    sb.Append("<KeyMapMode ModeID=\"").Append(i + 1).Append("\" Name=\"").Append(Parser.Escape(name)).Append("\">");
                    sb.Append(body);
                    sb.Append("</KeyMapMode>\r\n");
                    src.Solutions[apk + "|" + (i + 1)] = s;
                }
                sb.Append("</Item>\r\n");
            }
            var doc = TvmDocument.FromText(sb.ToString(), dbPath);
            doc.Source = src;
            return doc;
        }

        /// <summary>Çalışma belgesindeki her düzenin yeni XML'ini üretir (değişmeyenler dahil).</summary>
        public static Dictionary<string, string> BuildRows(TvmDocument doc)
        {
            var src = doc.Source as Gl7Source;
            if (src == null) throw new InvalidOperationException("Bu belge GameLoop 7 veritabanından yüklenmedi.");
            var r = new Dictionary<string, string>();
            foreach (var it in doc.Items)
                foreach (var m in it.Modes)
                {
                    var s = src.Get(it.ApkName, m.ModeId);
                    if (s == null) continue;
                    r[s.RowKey] = s.Prefix + doc.Text.Substring(m.BodyStart, m.BodyEnd - m.BodyStart) + s.Suffix;
                }
            return r;
        }

        /// <summary>Değişen düzenleri tek işlemde yazar. Satır bu arada değiştiyse hiçbir şey yazılmaz.</summary>
        public static int Save(TvmDocument original, TvmDocument edited)
        {
            var src = (Gl7Source)original.Source;
            var before = BuildRows(original);
            var after = BuildRows(edited);
            var changes = after.Where(kv => before.ContainsKey(kv.Key) && before[kv.Key] != kv.Value).ToList();
            if (changes.Count == 0) return 0;
            using (var db = new SqliteDb(src.DbPath, true))
            {
                db.Exec("BEGIN IMMEDIATE");
                try
                {
                    foreach (var c in changes)
                    {
                        int n = db.Exec("UPDATE " + Table + " SET value0 = ? WHERE key = ? AND value0 = ?", c.Value, c.Key, before[c.Key]);
                        if (n != 1) throw new InvalidOperationException("\"" + c.Key + "\" satırı siz düzenlerken değişmiş (GameLoop yazmış olabilir). Hiçbir şey yazılmadı.");
                    }
                    db.Exec("COMMIT");
                }
                catch { try { db.Exec("ROLLBACK"); } catch { } throw; }
            }
            return changes.Count;
        }

        /// <summary>Tuş düzenlerinin mantıksal yedeği (birebir satır değerleri) + veritabanı dosyalarının kopyası.</summary>
        public static void Backup(string dbPath, string folder)
        {
            var rows = ReadRows(dbPath).Where(k => k.Key.StartsWith("keymap_data.") || k.Key.StartsWith("keymap_mode.")).ToDictionary(k => k.Key, k => (object)k.Value);
            var d = new Dictionary<string, object> { { "format", "keyloop-gl7-backup" }, { "db", dbPath }, { "rows", rows } };
            File.WriteAllText(Path.Combine(folder, "gl7_keymaps.json"), Json.Write(d), new UTF8Encoding(false));
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                var f = dbPath + suffix;
                if (!File.Exists(f)) continue;
                try
                {
                    using (var i = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var o = File.Create(Path.Combine(folder, Path.GetFileName(f) + ".kopya")))
                        i.CopyTo(o);
                }
                catch { /* ham kopya isteğe bağlı; mantıksal yedek esastır */ }
            }
        }

        public static Dictionary<string, string> ReadBackupRows(string jsonFile)
        {
            var d = (IDictionary<string, object>)Json.Parse(File.ReadAllText(jsonFile, Encoding.UTF8));
            if (Json.Str(d, "format") != "keyloop-gl7-backup") throw new FormatException("GameLoop 7 yedeği değil.");
            var rows = Json.Obj(d, "rows");
            return rows.ToDictionary(k => k.Key, k => k.Value as string);
        }

        public static TvmDocument LoadBackup(string jsonFile, string dbPath)
        {
            return FromRows(ReadBackupRows(jsonFile), dbPath);
        }

        /// <summary>Yedekteki tuş satırlarını canlı veritabanına geri yazar (tek işlem).</summary>
        public static int Restore(string jsonFile, string dbPath)
        {
            var rows = ReadBackupRows(jsonFile);
            int n = 0;
            using (var db = new SqliteDb(dbPath, true))
            {
                db.Exec("BEGIN IMMEDIATE");
                try
                {
                    foreach (var kv in rows)
                    {
                        if (kv.Value == null) continue;
                        int c = db.Exec("UPDATE " + Table + " SET value0 = ? WHERE key = ?", kv.Value, kv.Key);
                        if (c == 0) c = db.Exec("INSERT INTO " + Table + " (key, value0) VALUES (?, ?)", kv.Key, kv.Value);
                        n += c;
                    }
                    db.Exec("COMMIT");
                }
                catch { try { db.Exec("ROLLBACK"); } catch { } throw; }
            }
            return n;
        }

        /// <summary>GameLoop'un düzen için kaydettiği oyun ekran görüntüsü (base64 JPEG).</summary>
        public static byte[] Screenshot(TvmDocument doc, string apk, int modeId)
        {
            var src = doc.Source as Gl7Source;
            if (src == null) return null;
            var s = src.Get(apk, modeId);
            if (s == null) return null;
            try
            {
                using (var db = new SqliteDb(src.DbPath, false))
                {
                    var r = db.Query("SELECT pic FROM key_map_screenshot WHERE pkg_name = ? AND mode_id = ? AND solution_id = ?", 1, s.Pkg, s.GameMode, s.SolutionId);
                    if (r.Count == 0 || string.IsNullOrEmpty(r[0][0])) return null;
                    string b64 = r[0][0];
                    int comma = b64.IndexOf(',');
                    if (b64.StartsWith("data:") && comma > 0) b64 = b64.Substring(comma + 1);
                    return Convert.FromBase64String(b64);
                }
            }
            catch { return null; }
        }
    }
}
