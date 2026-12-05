using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace KeyLoop.Core
{
    public sealed class BackupInfo
    {
        public string Folder;
        public string FilePath;
        public string SourcePath;
        public DateTime Time;
        public string Reason;
        public long Size;
        public string Sha;
        public override string ToString() { return Time.ToString("dd.MM.yyyy HH:mm:ss") + " — " + Reason; }
    }

    /// <summary>Her yazmadan önce GameLoop dosyasının birebir kopyası alınır.</summary>
    public sealed class BackupStore
    {
        public string Root { get; private set; }
        public int Keep = 80;

        public BackupStore(string root)
        {
            Root = root;
            Directory.CreateDirectory(root);
        }

        public static string Sha(byte[] b)
        {
            using (var s = SHA256.Create())
                return BitConverter.ToString(s.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
        }

        public BackupInfo Create(string sourcePath, string reason)
        {
            byte[] bytes = File.ReadAllBytes(sourcePath);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string folder = Path.Combine(Root, stamp);
            Directory.CreateDirectory(folder);
            string dest = Path.Combine(folder, Path.GetFileName(sourcePath));
            File.WriteAllBytes(dest, bytes);
            // kopya doğrulama
            byte[] check = File.ReadAllBytes(dest);
            if (!check.SequenceEqual(bytes)) throw new IOException("Yedek doğrulanamadı: " + dest);
            var info = new BackupInfo { Folder = folder, FilePath = dest, SourcePath = sourcePath, Time = DateTime.Now, Reason = reason, Size = bytes.Length, Sha = Sha(bytes) };
            var meta = new Dictionary<string, object> {
                { "source", sourcePath }, { "time", info.Time.ToString("o") }, { "reason", reason }, { "size", (double)info.Size }, { "sha256", info.Sha }
            };
            File.WriteAllText(Path.Combine(folder, "yedek.json"), Json.Write(meta), new UTF8Encoding(false));
            Prune();
            return info;
        }

        public BackupInfo CreateGl7(string dbPath, string reason)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string folder = Path.Combine(Root, stamp);
            Directory.CreateDirectory(folder);
            Gl7Store.Backup(dbPath, folder);
            string json = Path.Combine(folder, "gl7_keymaps.json");
            byte[] bytes = File.ReadAllBytes(json);
            var info = new BackupInfo { Folder = folder, FilePath = json, SourcePath = dbPath, Time = DateTime.Now, Reason = reason, Size = bytes.Length, Sha = Sha(bytes) };
            var meta = new Dictionary<string, object> {
                { "source", dbPath }, { "time", info.Time.ToString("o") }, { "reason", reason }, { "size", (double)info.Size }, { "sha256", info.Sha }
            };
            File.WriteAllText(Path.Combine(folder, "yedek.json"), Json.Write(meta), new UTF8Encoding(false));
            Prune();
            return info;
        }

        public List<BackupInfo> List()
        {
            var r = new List<BackupInfo>();
            if (!Directory.Exists(Root)) return r;
            foreach (var dir in Directory.GetDirectories(Root))
            {
                try
                {
                    var metaFile = Path.Combine(dir, "yedek.json");
                    var files = Directory.GetFiles(dir, "*.xml");
                    if (files.Length == 0) files = Directory.GetFiles(dir, "gl7_keymaps.json");
                    if (files.Length == 0) continue;
                    var info = new BackupInfo { Folder = dir, FilePath = files[0], Size = new FileInfo(files[0]).Length, Time = Directory.GetCreationTime(dir), Reason = "Yedek" };
                    if (File.Exists(metaFile))
                    {
                        var d = (IDictionary<string, object>)Json.Parse(File.ReadAllText(metaFile, Encoding.UTF8));
                        info.SourcePath = Json.Str(d, "source");
                        info.Reason = Json.Str(d, "reason", "Yedek");
                        info.Sha = Json.Str(d, "sha256");
                        DateTime t;
                        if (DateTime.TryParse(Json.Str(d, "time", ""), null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) info.Time = t;
                    }
                    r.Add(info);
                }
                catch { }
            }
            return r.OrderByDescending(b => b.Time).ToList();
        }

        public void Delete(BackupInfo b)
        {
            if (Directory.Exists(b.Folder)) Directory.Delete(b.Folder, true);
        }

        void Prune()
        {
            var all = List();
            foreach (var b in all.Skip(Keep)) { try { Delete(b); } catch { } }
        }
    }
}
