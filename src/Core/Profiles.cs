using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KeyLoop.Core
{
    public sealed class Profile
    {
        public string Id;
        public string Name;
        public string Description;
        public bool Builtin;
        public DateTime Modified = DateTime.Now;
        public Dictionary<string, int[]> Bindings = new Dictionary<string, int[]>();

        public Profile Clone(string newName)
        {
            var p = new Profile { Id = Guid.NewGuid().ToString("N"), Name = newName, Description = Description, Builtin = false };
            foreach (var kv in Bindings) p.Bindings[kv.Key] = (int[])kv.Value.Clone();
            return p;
        }

        public IDictionary<string, object> ToJson()
        {
            var b = new Dictionary<string, object>();
            foreach (var kv in Bindings) b[kv.Key] = kv.Value.Select(c => (object)(double)c).ToList();
            return new Dictionary<string, object> {
                { "format", "keyloop-profile" }, { "version", 1.0 },
                { "name", Name }, { "description", Description ?? "" },
                { "modified", Modified.ToString("o") }, { "bindings", b }
            };
        }

        public static Profile FromJson(IDictionary<string, object> d)
        {
            if (Json.Str(d, "format") != "keyloop-profile") throw new FormatException("Bu dosya bir KeyLoop profili değil.");
            var p = new Profile { Id = Guid.NewGuid().ToString("N"), Name = Json.Str(d, "name", "Adsız profil"), Description = Json.Str(d, "description", "") };
            DateTime m;
            if (DateTime.TryParse(Json.Str(d, "modified", ""), out m)) p.Modified = m;
            var b = Json.Obj(d, "bindings");
            if (b != null)
                foreach (var kv in b)
                {
                    var arr = kv.Value as List<object>;
                    if (arr == null || Catalog.Get(kv.Key) == null) continue;
                    p.Bindings[kv.Key] = arr.OfType<double>().Select(x => (int)x).ToArray();
                }
            return p;
        }
    }

    public sealed class ProfileStore
    {
        public string Folder { get; private set; }
        public List<Profile> Profiles { get; private set; }

        public ProfileStore(string folder)
        {
            Folder = folder;
            Directory.CreateDirectory(folder);
            Reload();
        }

        public void Reload()
        {
            Profiles = new List<Profile>(Builtins());
            foreach (var f in Directory.GetFiles(Folder, "*.json").OrderBy(x => x))
            {
                try
                {
                    var p = Profile.FromJson((IDictionary<string, object>)Json.Parse(File.ReadAllText(f, Encoding.UTF8)));
                    p.Id = Path.GetFileNameWithoutExtension(f);
                    Profiles.Add(p);
                }
                catch { /* bozuk profil atlanır */ }
            }
        }

        public void Save(Profile p)
        {
            if (p.Builtin) throw new InvalidOperationException("Hazır profiller doğrudan değiştirilemez; önce kopyalayın.");
            if (string.IsNullOrEmpty(p.Id)) p.Id = Guid.NewGuid().ToString("N");
            p.Modified = DateTime.Now;
            File.WriteAllText(Path.Combine(Folder, p.Id + ".json"), Json.Write(p.ToJson()), new UTF8Encoding(false));
            if (!Profiles.Contains(p)) Profiles.Add(p);
        }

        public void Delete(Profile p)
        {
            if (p.Builtin) throw new InvalidOperationException("Hazır profiller silinemez.");
            var f = Path.Combine(Folder, p.Id + ".json");
            if (File.Exists(f)) File.Delete(f);
            Profiles.Remove(p);
        }

        public static void Export(Profile p, string file)
        {
            File.WriteAllText(file, Json.Write(p.ToJson()), new UTF8Encoding(false));
        }

        public Profile Import(string file)
        {
            var p = Profile.FromJson((IDictionary<string, object>)Json.Parse(File.ReadAllText(file, Encoding.UTF8)));
            p.Builtin = false;
            if (Profiles.Any(x => x.Name == p.Name)) p.Name += " (içe aktarıldı)";
            Save(p);
            return p;
        }

        // -------------------------------------------------------------- hazır profiller
        static Dictionary<string, int[]> Defaults()
        {
            var d = new Dictionary<string, int[]>();
            foreach (var a in Catalog.Actions)
            {
                if ((a.Kind == ActionKind.Single || a.Kind == ActionKind.MouseLock) && a.DefaultCode != 0) d[a.Id] = new[] { a.DefaultCode };
                else if ((a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive) && a.DefaultCodes != null) d[a.Id] = (int[])a.DefaultCodes.Clone();
            }
            return d;
        }

        static Profile Make(string id, string name, string desc, params object[] pairs)
        {
            var p = new Profile { Id = "builtin-" + id, Name = name, Description = desc, Builtin = true, Bindings = Defaults() };
            for (int i = 0; i + 1 < pairs.Length; i += 2)
            {
                string k = (string)pairs[i];
                var v = pairs[i + 1];
                if (v is int) p.Bindings[k] = new[] { (int)v };
                else if (v is int[]) p.Bindings[k] = (int[])v;
            }
            return p;
        }

        const int F7 = 118, F8 = 119, F9 = 120, Caps = 20;

        public static IEnumerable<Profile> Builtins()
        {
            yield return Make("standart", "Standart PUBG",
                "GameLoop'un PUBG Mobile için kullandığı varsayılan tuşlar. Bozulmuş bir düzeni bilinen bir başlangıç noktasına döndürmek için idealdir.");
            yield return Make("rekabetci", "Rekabetçi PUBG",
                "Sık kullanılan iyileştirmeler sol elin hemen yanında: Bandaj T, Enerji içeceği Caps Lock. Ses tuşları F7/F8'e alınarak T/Y boşaltılır; eşya çıkarma F9'a taşınır.",
                "bandage", (int)'T', "energy", Caps, "speaker", F7, "mic", F8, "dropitem", F9);
            yield return Make("pro", "Profesyonel oyuncu düzeni",
                "Rekabetçi düzene ek olarak yatma X'e (C'nin yanında, hızlı eğil-yat geçişi), yakın dövüş N'ye, ilk yardım çantası Y'ye alınır.",
                "prone", (int)'X', "melee", (int)'N', "bandage", (int)'T', "firstaid", (int)'Y', "energy", Caps,
                "speaker", F7, "mic", F8, "dropitem", F9);
            yield return Make("sniper", "Keskin nişancı düzeni",
                "Uzun süre yatarak oynayanlar için yatma Caps Lock'ta; görünüm değiştirme V, serbest bakış Alt. Bandaj T, ses tuşları F7/F8.",
                "prone", Caps, "dropitem", F9, "bandage", (int)'T', "speaker", F7, "mic", F8);
            yield return Make("arac", "Araç kullanma düzeni",
                "Araç içi akış için: binme G, inme/etkileşim F, nitro Shift, fren Space, koltuk değiştirme C. Ses tuşları F7/F8, otomatik koşu '=' korunur.",
                "getincar", (int)'G', "interact", (int)'F', "sprint", 16, "jump", 32, "crouch", (int)'C', "speaker", F7, "mic", F8);
        }
    }
}
