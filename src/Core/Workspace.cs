using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KeyLoop.Core
{
    public enum LogLevel { Info, Success, Warning, Error }

    public sealed class LogEntry
    {
        public DateTime Time; public LogLevel Level; public string Message;
        public override string ToString() { return Time.ToString("HH:mm:ss") + "  " + Message; }
    }

    public sealed class AppSettings
    {
        public string LastFile;
        public string LastApk;
        public bool LockAfterApply;
        public bool ProbePubgWithAdb = true;
        public bool ApplyToAllModes = true;
        public bool RemapOnlyInGameLoop = true;
        public List<RemapRule> RemapRules = new List<RemapRule>();
        public Dictionary<string, string> Backgrounds = new Dictionary<string, string>();

        public static string Folder
        {
            get
            {
                var f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeyLoopStudio");
                Directory.CreateDirectory(f);
                return f;
            }
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                var p = Path.Combine(Folder, "ayarlar.json");
                if (!File.Exists(p)) return s;
                var d = (IDictionary<string, object>)Json.Parse(File.ReadAllText(p, Encoding.UTF8));
                s.LastFile = Json.Str(d, "lastFile");
                s.LastApk = Json.Str(d, "lastApk");
                s.LockAfterApply = Json.Bool(d, "lockAfterApply");
                s.ProbePubgWithAdb = Json.Bool(d, "probePubgWithAdb", true);
                s.ApplyToAllModes = Json.Bool(d, "applyToAllModes", true);
                s.RemapOnlyInGameLoop = Json.Bool(d, "remapOnlyInGameLoop", true);
                var rules = Json.Arr(d, "remapRules");
                if (rules != null)
                    foreach (var r in rules.OfType<IDictionary<string, object>>())
                        s.RemapRules.Add(new RemapRule { From = (int)Json.Num(r, "from"), Mods = (int)Json.Num(r, "mods"), To = (int)Json.Num(r, "to"), Enabled = Json.Bool(r, "enabled", true), Note = Json.Str(r, "note", "") });
                var bg = Json.Obj(d, "backgrounds");
                if (bg != null) foreach (var kv in bg) if (kv.Value is string) s.Backgrounds[kv.Key] = (string)kv.Value;
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                var d = new Dictionary<string, object> {
                    { "lastFile", LastFile }, { "lastApk", LastApk }, { "lockAfterApply", LockAfterApply },
                    { "probePubgWithAdb", ProbePubgWithAdb }, { "applyToAllModes", ApplyToAllModes }, { "remapOnlyInGameLoop", RemapOnlyInGameLoop },
                    { "remapRules", RemapRules.Select(r => (object)new Dictionary<string, object> { { "from", (double)r.From }, { "mods", (double)r.Mods }, { "to", (double)r.To }, { "enabled", r.Enabled }, { "note", r.Note ?? "" } }).ToList() },
                    { "backgrounds", Backgrounds.ToDictionary(k => k.Key, v => (object)v.Value) }
                };
                File.WriteAllText(Path.Combine(Folder, "ayarlar.json"), Json.Write(d), new UTF8Encoding(false));
            }
            catch { }
        }
    }

    public enum ApplyStatus { Ok, NothingToDo, GameLoopRunning, ExternalChange, Failed }

    public sealed class ApplyResult
    {
        public ApplyStatus Status;
        public string Message;
        public BackupInfo Backup;
        public List<string> Details = new List<string>();
    }

    /// <summary>Yazma sonrası "GameLoop yeniden başlatıldığında ayarlar korundu mu?" doğrulaması.</summary>
    public sealed class PersistenceCheck
    {
        public string FilePath;
        public string Apk;
        public DateTime AppliedAt;
        public string WrittenSha;
        public List<string> Expected = new List<string>();   // "modeId|index|desc|type|slot|code" ve "modeId|index|desc|type|@pos|x|y"
        public bool SawGameLoopRun;
        public string Status = "Bekliyor";
        public string Detail = "GameLoop henüz yeniden başlatılmadı. GameLoop'u açıp PUBG'ye girin, sonra kapatın; uygulama dosyayı yeniden okuyup doğrulayacak.";
        public bool Done;

        public static PersistenceCheck Snapshot(TvmDocument doc, string apk)
        {
            var c = new PersistenceCheck { FilePath = doc.Path, Apk = apk, AppliedAt = DateTime.Now, WrittenSha = BackupStore.Sha(Encoding.UTF8.GetBytes(doc.Text)) };
            var it = doc.FindItem(apk);
            if (it == null) return c;
            foreach (var m in it.Modes)
                foreach (var e in m.Entries)
                {
                    string head = m.ModeId + "|" + e.Index + "|" + e.Description + "|" + e.Type + "|";
                    foreach (var s in e.KeySlots) c.Expected.Add(head + s.Id + "|" + (s.RawValue ?? ""));
                    c.Expected.Add(head + "@pos|" + (e.Get("Point_X") ?? "") + "|" + (e.Get("Point_Y") ?? ""));
                }
            return c;
        }

        /// <summary>Dosyayı yeniden okuyup beklenen değerlerle karşılaştırır.</summary>
        public void Verify(string reason)
        {
            try
            {
                var doc = TvmDocument.LoadAny(FilePath);
                var now = PersistenceCheck.Snapshot(doc, Apk);
                var set = new HashSet<string>(now.Expected);
                var missing = Expected.Where(x => !set.Contains(x)).ToList();
                if (missing.Count == 0)
                {
                    Status = "Doğrulandı";
                    Detail = reason + " (" + DateTime.Now.ToString("dd.MM HH:mm") + "): dosya yeniden okundu, uyguladığınız " + Expected.Count + " değerin tamamı yerinde. Ayarlar GameLoop tarafından korunuyor. Sonraki GameLoop kapanışlarında da izlenmeye devam eder.";
                }
                else
                {
                    Status = "GameLoop değiştirdi";
                    var sample = missing.Take(6).Select(Describe).ToList();
                    Detail = reason + ": " + missing.Count + " değer artık farklı. GameLoop dosyayı yeniden yazmış (ör. sunucudan akıllı tuş güncellemesi ya da kendi editöründen kayıt).\n• " +
                             string.Join("\n• ", sample) + "\nÇözüm: Yedekler sayfasından son yedeği geri yükleyin veya değişiklikleri yeniden uygulayın; kalıcı olması için \"Uygulamadan sonra dosyayı kilitle\" seçeneğini açabilirsiniz.";
                    Done = true;
                }
            }
            catch (Exception ex)
            {
                Status = "Okunamadı";
                Detail = "Doğrulama için dosya okunamadı: " + ex.Message;
            }
        }

        static string Describe(string key)
        {
            var p = key.Split('|');
            if (p.Length < 6) return key;
            string what = string.IsNullOrEmpty(p[2]) ? "girdi #" + p[1] : p[2];
            if (p[4] == "@pos") return "Mod " + p[0] + " · " + what + ": konum";
            int code;
            string k = int.TryParse(p[5], out code) ? KeyCodes.Name(code) : p[5];
            return "Mod " + p[0] + " · " + what + ": beklenen tuş " + k;
        }
    }

    /// <summary>Uygulamanın çalışma alanı: diskteki dosya + üzerinde çalışılan kopya + geri al / yinele.</summary>
    public sealed class Workspace
    {
        public AppSettings Settings { get; private set; }
        public BackupStore Backups { get; private set; }
        public ProfileStore Profiles { get; private set; }
        public EnvInfo Env { get; private set; }
        public TvmDocument Disk { get; private set; }      // diskte olan (son yükleme/yazma)
        public TvmDocument Doc { get; private set; }       // üzerinde çalışılan
        public string LoadError { get; private set; }
        public string Apk { get; set; }
        public PersistenceCheck Check { get; private set; }
        public List<LogEntry> Log { get; private set; }
        public event Action Changed;
        public event Action<LogEntry> Logged;

        readonly Stack<string> undo = new Stack<string>();
        readonly Stack<string> redo = new Stack<string>();
        DateTime diskStamp;

        public Workspace()
        {
            Settings = AppSettings.Load();
            Backups = new BackupStore(Path.Combine(AppSettings.Folder, "Yedekler"));
            Profiles = new ProfileStore(Path.Combine(AppSettings.Folder, "Profiller"));
            Log = new List<LogEntry>();
            Env = new EnvInfo();
            LoadCheck();
        }

        public bool Dirty { get { return Doc != null && Disk != null && Doc.Text != Disk.Text; } }
        public bool IsGl7 { get { return Disk != null && Disk.IsGl7; } }
        bool applyAllLayouts;
        /// <summary>TVM: çözünürlük modları (varsayılan açık). GameLoop 7: alternatif düzenler (varsayılan kapalı).</summary>
        public bool ApplyToAll
        {
            get { return IsGl7 ? applyAllLayouts : Settings.ApplyToAllModes; }
            set { if (IsGl7) applyAllLayouts = value; else { Settings.ApplyToAllModes = value; Settings.Save(); } }
        }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public GameItem Item { get { return Doc == null || Apk == null ? null : Doc.FindItem(Apk); } }

        public void Write(LogLevel level, string msg)
        {
            var e = new LogEntry { Time = DateTime.Now, Level = level, Message = msg };
            Log.Add(e);
            try { File.AppendAllText(Path.Combine(AppSettings.Folder, "gunluk.txt"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " [" + level + "] " + msg + Environment.NewLine, Encoding.UTF8); } catch { }
            var h = Logged; if (h != null) h(e);
        }

        void Raise() { var h = Changed; if (h != null) h(); }

        public void DetectEnvironment()
        {
            Env = GameLoopEnv.Detect(Settings.ProbePubgWithAdb);
        }

        public bool Load(string path)
        {
            try
            {
                Disk = TvmDocument.LoadAny(path);
                Doc = Disk.Clone();
                diskStamp = File.GetLastWriteTimeUtc(path);
                LoadError = null;
                undo.Clear(); redo.Clear();
                Settings.LastFile = path;
                if (Apk == null || Doc.FindItem(Apk) == null)
                {
                    var pick = (Settings.LastApk != null ? Doc.FindItem(Settings.LastApk) : null)
                               ?? Doc.Items.FirstOrDefault(i => i.IsPubg && i.Modes.Count > 0)
                               ?? Doc.Items.FirstOrDefault(i => i.IsPubg)
                               ?? Doc.Items.FirstOrDefault();
                    Apk = pick == null ? null : pick.ApkName;
                }
                Settings.Save();
                Write(LogLevel.Info, "Tuş dosyası yüklendi: " + path + " (" + Doc.Items.Count + " oyun)");
                Raise();
                return true;
            }
            catch (Exception ex)
            {
                Disk = null; Doc = null;
                LoadError = ex.Message;
                Write(LogLevel.Error, "Dosya okunamadı: " + path + " — " + ex.Message);
                Raise();
                return false;
            }
        }

        public bool Reload() { return Doc != null && Doc.Path != null && Load(Doc.Path); }

        public bool DiskChangedExternally()
        {
            if (Disk == null || Disk.Path == null || !File.Exists(Disk.Path)) return false;
            try
            {
                if (Disk.IsGl7) return TvmDocument.LoadAny(Disk.Path).Text != Disk.Text;
                if (File.GetLastWriteTimeUtc(Disk.Path) == diskStamp) return false;
                return !File.ReadAllBytes(Disk.Path).SequenceEqual(Disk.ToBytes());
            }
            catch { return false; }
        }

        /// <summary>Çalışma kopyasında bir değişiklik yapar (geri alınabilir).</summary>
        public void Mutate(string what, Action<TvmDocument> op)
        {
            if (Doc == null) throw new InvalidOperationException("Önce GameLoop tuş dosyası yüklenmeli.");
            string before = Doc.Text;
            var work = Doc.Clone();
            op(work);                       // hata olursa çalışma kopyası bozulmaz
            if (work.Text == before) return;
            undo.Push(before); redo.Clear();
            Doc = work;
            Write(LogLevel.Info, what);
            Raise();
        }

        public void Undo()
        {
            if (undo.Count == 0) return;
            redo.Push(Doc.Text);
            Doc = TvmDocument.FromText(undo.Pop(), Disk.Path);
            CopyMeta();
            Write(LogLevel.Info, "Geri alındı");
            Raise();
        }

        public void Redo()
        {
            if (redo.Count == 0) return;
            undo.Push(Doc.Text);
            Doc = TvmDocument.FromText(redo.Pop(), Disk.Path);
            CopyMeta();
            Write(LogLevel.Info, "Yinelendi");
            Raise();
        }

        void CopyMeta()
        {
            // BOM ve VM bilgisi diskteki belgeden gelir
            var d = Disk.Clone();
            d.Apply(new TextEdit(0, d.Text.Length, Doc.Text));
            Doc = d;
        }

        public void Discard()
        {
            if (Disk == null) return;
            undo.Push(Doc.Text); redo.Clear();
            Doc = Disk.Clone();
            Write(LogLevel.Info, "Kaydedilmemiş değişiklikler atıldı");
            Raise();
        }

        public bool FileIsReadOnly
        {
            get
            {
                try { return Disk != null && Disk.Path != null && !Disk.IsGl7 && (File.GetAttributes(Disk.Path) & FileAttributes.ReadOnly) != 0; }
                catch { return false; }
            }
        }

        public void SetReadOnly(bool on)
        {
            if (Disk == null || Disk.Path == null) return;
            if (Disk.IsGl7) throw new InvalidOperationException("GameLoop 7 tuşları GameLoop'un ortak ayar veritabanında (Configs.db) tutuluyor. Bu dosyayı kilitlemek GameLoop'un çalışmasını bozar; bu yüzden kilit GameLoop 7'de desteklenmiyor.");
            var a = File.GetAttributes(Disk.Path);
            File.SetAttributes(Disk.Path, on ? (a | FileAttributes.ReadOnly) : (a & ~FileAttributes.ReadOnly));
            Write(LogLevel.Info, on ? "Tuş dosyası kilitlendi (salt okunur)" : "Tuş dosyasının kilidi kaldırıldı");
            Raise();
        }

        /// <summary>
        /// Değişiklikleri GameLoop'a yazar: GameLoop kapalı olmalı → yedek → yazma → bayt bayt geri okuma
        /// → yeniden ayrıştırıp değerleri doğrulama → kalıcılık kontrolünü başlatma.
        /// </summary>
        public ApplyResult ApplyToGameLoop(bool overwriteExternal)
        {
            var r = new ApplyResult();
            if (Doc == null || Disk == null) { r.Status = ApplyStatus.Failed; r.Message = "Yüklü bir tuş dosyası yok."; return r; }
            if (!Dirty) { r.Status = ApplyStatus.NothingToDo; r.Message = "Uygulanacak değişiklik yok; dosya zaten güncel."; return r; }
            if (GameLoopEnv.GameLoopProcesses(false).Count > 0)
            {
                r.Status = ApplyStatus.GameLoopRunning;
                r.Message = "GameLoop emülatörü açık. GameLoop kapanırken tuş dosyasını yeniden yazdığı için şimdi yazılan değişiklik kaybolur. Önce GameLoop kapatılmalı.";
                return r;
            }
            if (!overwriteExternal && DiskChangedExternally())
            {
                r.Status = ApplyStatus.ExternalChange;
                r.Message = "Tuş dosyası siz düzenlerken başka bir program (büyük olasılıkla GameLoop) tarafından değiştirildi.";
                return r;
            }
            string path = Disk.Path;
            if (Disk.IsGl7) return ApplyGl7(r, path);
            bool wasReadOnly = FileIsReadOnly;
            try
            {
                r.Backup = Backups.Create(path, "Uygulamadan önce (" + Path.GetFileName(path) + ")");
                r.Details.Add("Yedek alındı: " + r.Backup.Folder);

                byte[] bytes = Doc.ToBytes();
                if (wasReadOnly) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                File.WriteAllBytes(path, bytes);

                byte[] back = File.ReadAllBytes(path);
                if (!back.SequenceEqual(bytes))
                {
                    File.WriteAllBytes(path, File.ReadAllBytes(r.Backup.FilePath));
                    throw new IOException("Diske yazılan veri geri okunduğunda farklı çıktı. Yedek otomatik geri yüklendi.");
                }
                r.Details.Add("Yazıldı ve bayt bayt doğrulandı (" + bytes.Length + " bayt).");

                // yeniden ayrıştırma doğrulaması: tüm tuş/konum değerleri beklenenle aynı mı?
                var reread = TvmDocument.Load(path);
                var expect = PersistenceCheck.Snapshot(Doc, Apk ?? "");
                var got = new HashSet<string>(PersistenceCheck.Snapshot(reread, Apk ?? "").Expected);
                int bad = expect.Expected.Count(x => !got.Contains(x));
                if (bad > 0) throw new IOException("Yeniden okunan dosyada " + bad + " değer beklenenden farklı.");
                r.Details.Add("Yeniden ayrıştırıldı: " + expect.Expected.Count + " tuş/konum değeri doğrulandı.");

                if (wasReadOnly || Settings.LockAfterApply)
                {
                    File.SetAttributes(path, File.GetAttributes(path) | FileAttributes.ReadOnly);
                    r.Details.Add("Dosya salt okunur olarak kilitlendi (GameLoop üzerine yazamaz).");
                }

                Disk = reread;
                Doc = Disk.Clone();
                diskStamp = File.GetLastWriteTimeUtc(path);
                Check = expect;
                Check.FilePath = path;
                lastRunning = false;
                SaveCheck();
                r.Status = ApplyStatus.Ok;
                r.Message = "Değişiklikler GameLoop tuş dosyasına yazıldı ve doğrulandı.";
                Write(LogLevel.Success, r.Message + " " + string.Join(" ", r.Details));
            }
            catch (Exception ex)
            {
                r.Status = ApplyStatus.Failed;
                r.Message = "Yazma başarısız: " + ex.Message;
                if (ex is UnauthorizedAccessException) r.Message += " (Dosya başka bir program tarafından kilitlenmiş veya yazma izni yok.)";
                Write(LogLevel.Error, r.Message);
            }
            Raise();
            return r;
        }

        ApplyResult ApplyGl7(ApplyResult r, string path)
        {
            try
            {
                r.Backup = Backups.CreateGl7(path, "Uygulamadan önce (GameLoop 7 tuş düzenleri)");
                r.Details.Add("Yedek alındı: " + r.Backup.Folder);
                int n = Gl7Store.Save(Disk, Doc);
                r.Details.Add(n + " tuş düzeni GameLoop 7 veritabanına tek işlemde yazıldı (Configs.db).");
                var reread = Gl7Store.Load(path);
                var expect = PersistenceCheck.Snapshot(Doc, Apk ?? "");
                var got = new HashSet<string>(PersistenceCheck.Snapshot(reread, Apk ?? "").Expected);
                int bad = expect.Expected.Count(x => !got.Contains(x));
                if (bad > 0)
                {
                    Gl7Store.Restore(r.Backup.FilePath, path);
                    throw new IOException("Veritabanından geri okunan " + bad + " değer beklenenden farklı. Yedek geri yüklendi.");
                }
                r.Details.Add("Veritabanından geri okundu: " + expect.Expected.Count + " tuş/konum değeri doğrulandı.");
                if (Settings.LockAfterApply) r.Details.Add("Not: GameLoop 7'de dosya kilidi desteklenmez (ortak veritabanı).");
                Disk = reread; Doc = Disk.Clone();
                Check = expect; Check.FilePath = path; lastRunning = false;
                SaveCheck();
                r.Status = ApplyStatus.Ok;
                r.Message = "Değişiklikler GameLoop 7 tuş veritabanına yazıldı ve doğrulandı.";
                Write(LogLevel.Success, r.Message + " " + string.Join(" ", r.Details));
            }
            catch (Exception ex)
            {
                r.Status = ApplyStatus.Failed;
                r.Message = "Yazma başarısız: " + ex.Message;
                Write(LogLevel.Error, r.Message);
            }
            Raise();
            return r;
        }

        public void RestoreBackup(BackupInfo b)
        {
            if (b.FilePath.EndsWith("gl7_keymaps.json", StringComparison.OrdinalIgnoreCase))
            {
                if (GameLoopEnv.GameLoopProcesses(false).Count > 0)
                    throw new InvalidOperationException("GameLoop emülatörü açıkken geri yükleme yapılamaz. Önce GameLoop'u kapatın.");
                string db = b.SourcePath ?? (Disk != null ? Disk.Path : Gl7Store.DefaultPath);
                Backups.CreateGl7(db, "Geri yüklemeden önce");
                int n = Gl7Store.Restore(b.FilePath, db);
                var check = Gl7Store.LoadBackup(b.FilePath, db);
                var live = Gl7Store.Load(db);
                if (check.Text != live.Text) throw new IOException("Geri yükleme doğrulanamadı.");
                Write(LogLevel.Success, "GameLoop 7 yedeği geri yüklendi (" + n + " satır): " + b);
                Load(db);
                return;
            }
            if (GameLoopEnv.GameLoopProcesses(false).Count > 0)
                throw new InvalidOperationException("GameLoop emülatörü açıkken geri yükleme yapılamaz (kapanışta üzerine yazılır). Önce GameLoop'u kapatın.");
            string target = b.SourcePath;
            if (string.IsNullOrEmpty(target) || !Directory.Exists(Path.GetDirectoryName(target))) target = Disk != null ? Disk.Path : null;
            if (target == null) throw new InvalidOperationException("Geri yüklenecek hedef dosya bilinmiyor.");
            if (File.Exists(target))
            {
                Backups.Create(target, "Geri yüklemeden önce");
                var a = File.GetAttributes(target);
                if ((a & FileAttributes.ReadOnly) != 0) File.SetAttributes(target, a & ~FileAttributes.ReadOnly);
            }
            byte[] bytes = File.ReadAllBytes(b.FilePath);
            File.WriteAllBytes(target, bytes);
            if (!File.ReadAllBytes(target).SequenceEqual(bytes)) throw new IOException("Geri yükleme doğrulanamadı.");
            Write(LogLevel.Success, "Yedek geri yüklendi: " + b + " → " + target);
            Load(target);
        }

        // ---- kalıcılık kontrolü (uygulama yeniden açılsa da sürer)
        string CheckFile { get { return Path.Combine(AppSettings.Folder, "dogrulama.json"); } }

        void SaveCheck()
        {
            if (Check == null) return;
            try
            {
                var d = new Dictionary<string, object> {
                    { "file", Check.FilePath }, { "apk", Check.Apk }, { "appliedAt", Check.AppliedAt.ToString("o") }, { "sha", Check.WrittenSha },
                    { "sawRun", Check.SawGameLoopRun }, { "status", Check.Status }, { "detail", Check.Detail }, { "done", Check.Done },
                    { "expected", Check.Expected.Cast<object>().ToList() }
                };
                File.WriteAllText(CheckFile, Json.Write(d, false), new UTF8Encoding(false));
            }
            catch { }
        }

        void LoadCheck()
        {
            try
            {
                if (!File.Exists(CheckFile)) return;
                var d = (IDictionary<string, object>)Json.Parse(File.ReadAllText(CheckFile, Encoding.UTF8));
                var c = new PersistenceCheck { FilePath = Json.Str(d, "file"), Apk = Json.Str(d, "apk"), WrittenSha = Json.Str(d, "sha"),
                    SawGameLoopRun = Json.Bool(d, "sawRun"), Status = Json.Str(d, "status", "Bekliyor"), Detail = Json.Str(d, "detail", ""), Done = Json.Bool(d, "done") };
                DateTime t; if (DateTime.TryParse(Json.Str(d, "appliedAt", ""), null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) c.AppliedAt = t;
                var ex = Json.Arr(d, "expected");
                if (ex != null) c.Expected = ex.Select(x => x as string).Where(x => x != null).ToList();
                Check = c;
            }
            catch { }
        }

        bool lastRunning;
        /// <summary>Periyodik çağrılır. GameLoop açılıp kapandığında dosyayı yeniden okuyup doğrular.</summary>
        public void TickPersistence(bool emulatorRunning)
        {
            if (Check == null || Check.Done) { lastRunning = emulatorRunning; return; }
            // Yalnızca uygulamadan SONRA başlayan bir GameLoop oturumu sayılır.
            if (emulatorRunning && DateTime.Now > Check.AppliedAt.AddSeconds(2)) Check.SawGameLoopRun = true;
            if (lastRunning && !emulatorRunning && Check.SawGameLoopRun)
            {
                System.Threading.Thread.Sleep(1500); // GameLoop'un kapanışta yazmasını bekle
                string prev = Check.Status;
                Check.Verify("GameLoop kapandıktan sonra");
                if (Check.Status != prev || Check.Status != "Doğrulandı")
                    Write(Check.Status == "Doğrulandı" ? LogLevel.Success : LogLevel.Warning, "Kalıcılık kontrolü: " + Check.Status + " — " + Check.Detail.Split('\n')[0]);
                SaveCheck();
                Raise();
            }
            else if (emulatorRunning && !lastRunning && Check.SawGameLoopRun && Check.Status != "Doğrulandı")
            {
                Check.Status = "GameLoop çalışıyor";
                Check.Detail = "GameLoop açıldı. Kapattığınızda dosya yeniden okunup değişikliklerin korunup korunmadığı kontrol edilecek.";
                SaveCheck();
                Raise();
            }
            lastRunning = emulatorRunning;
        }

        public void VerifyNow()
        {
            if (Check == null) return;
            Check.Verify("Elle kontrol");
            SaveCheck();
            Write(Check.Status == "Doğrulandı" ? LogLevel.Success : LogLevel.Warning, "Kalıcılık kontrolü: " + Check.Status);
            Raise();
        }

        public void NotifyChanged() { Raise(); }
    }
}
