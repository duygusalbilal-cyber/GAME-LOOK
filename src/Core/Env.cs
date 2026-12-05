using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace KeyLoop.Core
{
    public enum PubgState { Unknown, Running, NotRunning }

    public sealed class EnvInfo
    {
        public List<string> ConfigDirs = new List<string>();
        public List<string> TvmFiles = new List<string>();
        public string InstallDir;
        public string InstallSource;
        public string Version;
        public string Edition;                 // 32/64 bit
        public string LauncherExe;
        public string AdbExe;
        public List<string> RunningEmulator = new List<string>();
        public bool LauncherRunning;
        public bool EmulatorRunning { get { return RunningEmulator.Count > 0; } }
        public PubgState Pubg = PubgState.Unknown;
        public string PubgPackage;
        public string PubgMethod;
        public List<string> Notes = new List<string>();
    }

    /// <summary>
    /// GameLoop algılama. Yollar ve süreç adları açık kaynak GameLoop araçlarında ve GameLoop
    /// kurulumlarında doğrulanmış değerlerdir:
    ///   tuş dosyası  : %APPDATA%\AndroidTbox\TVM_&lt;id&gt;.xml (32 ve 64 bit motor aynı dosyayı kullanır)
    ///   kurulum      : ...\Program Files\TxGameAssistant (AppMarket = başlatıcı, ui = emülatör arayüzü)
    ///   süreçler     : AndroidEmulatorEn / AndroidEmulator / AndroidEmulatorEx / aow_exe (emülatör), AppMarket (başlatıcı)
    /// </summary>
    public static class GameLoopEnv
    {
        public static readonly string[] EmulatorProcesses = { "GameLoopEmulator", "AndroidEmulatorEn", "AndroidEmulator", "AndroidEmulatorEx", "aow_exe" };
        public static readonly string[] LauncherProcesses = { "GameLoop", "AppMarket" };
        public static string OverrideConfigDir;   // test / gelişmiş kullanım

        public static IEnumerable<string> ConfigDirCandidates()
        {
            if (!string.IsNullOrEmpty(OverrideConfigDir)) { yield return OverrideConfigDir; yield break; }
            var roots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) };
            foreach (var r in roots.Where(x => !string.IsNullOrEmpty(x)).Distinct())
                foreach (var leaf in new[] { "AndroidTbox", "AndroidTbox64", "AOW", Path.Combine("Tencent", "AndroidTbox") })
                    yield return Path.Combine(r, leaf);
        }

        public static List<string> FindTvmFiles(List<string> dirsFound)
        {
            var found = new List<string>();
            // GameLoop 7.x: tuşlar SQLite veritabanında
            if (string.IsNullOrEmpty(OverrideConfigDir) || File.Exists(Path.Combine(OverrideConfigDir, "Configs.db")))
            {
                string gl7 = string.IsNullOrEmpty(OverrideConfigDir) ? Gl7Store.DefaultPath : Path.Combine(OverrideConfigDir, "Configs.db");
                if (File.Exists(gl7) && Gl7Store.HasKeymaps(gl7)) { found.Add(gl7); if (dirsFound != null) dirsFound.Add(Path.GetDirectoryName(gl7)); }
            }
            foreach (var d in ConfigDirCandidates())
            {
                try
                {
                    if (!Directory.Exists(d)) continue;
                    var files = Directory.GetFiles(d, "TVM_*.xml").Where(f => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"^TVM_\d+\.xml$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToList();
                    if (files.Count > 0 && dirsFound != null) dirsFound.Add(d);
                    found.AddRange(files);
                }
                catch { }
            }
            if (found.Count == 0 && string.IsNullOrEmpty(OverrideConfigDir))
            {
                // gelecekteki bir sürüm klasörü taşırsa: sığ tarama
                foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) })
                {
                    try { ShallowFind(root, 0, 3, found); } catch { }
                }
            }
            return found.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => Gl7Store.IsGl7Path(f) ? 0 : 1).ThenBy(f => f).ToList();
        }

        static void ShallowFind(string dir, int depth, int max, List<string> found)
        {
            if (depth > max || string.IsNullOrEmpty(dir)) return;
            string[] files, dirs;
            try { files = Directory.GetFiles(dir, "TVM_*.xml"); dirs = Directory.GetDirectories(dir); } catch { return; }
            foreach (var f in files)
                if (System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(f), @"^TVM_\d+\.xml$", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) found.Add(f);
            foreach (var d in dirs)
            {
                var n = Path.GetFileName(d);
                if (n.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Google", StringComparison.OrdinalIgnoreCase) ||
                    n.StartsWith("Mozilla", StringComparison.OrdinalIgnoreCase) || n.Equals("Packages", StringComparison.OrdinalIgnoreCase) || n.StartsWith(".")) continue;
                ShallowFind(d, depth + 1, max, found);
            }
        }

        public static List<Process> GameLoopProcesses(bool includeLauncher)
        {
            var names = includeLauncher ? EmulatorProcesses.Concat(LauncherProcesses).ToArray() : EmulatorProcesses;
            var r = new List<Process>();
            foreach (var n in names)
            {
                try { r.AddRange(Process.GetProcessesByName(n)); } catch { }
            }
            return r;
        }

        public static EnvInfo Detect(bool probePubg)
        {
            var info = new EnvInfo();
            info.TvmFiles = FindTvmFiles(info.ConfigDirs);

            foreach (var p in GameLoopProcesses(true))
            {
                try
                {
                    if (LauncherProcesses.Contains(p.ProcessName, StringComparer.OrdinalIgnoreCase)) info.LauncherRunning = true;
                    else if (!info.RunningEmulator.Contains(p.ProcessName)) info.RunningEmulator.Add(p.ProcessName);
                    if (info.InstallDir == null)
                    {
                        string exe = null;
                        try { exe = p.MainModule.FileName; } catch { }
                        if (exe != null)
                        {
                            var dir = FindTxRoot(exe);
                            if (dir != null) { info.InstallDir = dir; info.InstallSource = "çalışan süreç"; }
                        }
                    }
                }
                catch { }
            }

            if (info.InstallDir == null) FindInstallFromRegistry(info);
            if (info.InstallDir == null) FindInstallFromDisk(info);
            if (info.InstallDir != null) InspectInstall(info);

            if (probePubg && info.EmulatorRunning) ProbePubg(info);
            else if (!info.EmulatorRunning) { info.Pubg = PubgState.NotRunning; info.PubgMethod = "Emülatör kapalı"; }
            return info;
        }

        static string FindTxRoot(string path)
        {
            var d = Path.GetDirectoryName(path);
            while (!string.IsNullOrEmpty(d))
            {
                if (Path.GetFileName(d).Equals("TxGameAssistant", StringComparison.OrdinalIgnoreCase)) return d;
                d = Path.GetDirectoryName(d);
            }
            return Path.GetDirectoryName(Path.GetDirectoryName(path));
        }

        static void FindInstallFromRegistry(EnvInfo info)
        {
            if (!KeyCodes.IsWindows()) return;
            // Kaldırma kayıtlarından GameLoop / Tencent Gaming Buddy girişini ara (en taşınabilir yöntem).
            string[] uninstallRoots = {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                foreach (var root in uninstallRoots)
                {
                    try
                    {
                        using (var k = hive.OpenSubKey(root))
                        {
                            if (k == null) continue;
                            foreach (var sub in k.GetSubKeyNames())
                            {
                                using (var s = k.OpenSubKey(sub))
                                {
                                    if (s == null) continue;
                                    var name = (s.GetValue("DisplayName") as string) ?? "";
                                    if (name.IndexOf("GameLoop", StringComparison.OrdinalIgnoreCase) < 0 &&
                                        name.IndexOf("Gaming Buddy", StringComparison.OrdinalIgnoreCase) < 0 &&
                                        name.IndexOf("腾讯手游助手", StringComparison.Ordinal) < 0) continue;
                                    var loc = (s.GetValue("InstallLocation") as string) ?? "";
                                    if (string.IsNullOrWhiteSpace(loc))
                                    {
                                        var icon = (s.GetValue("DisplayIcon") as string) ?? (s.GetValue("UninstallString") as string) ?? "";
                                        icon = icon.Trim('"').Split(',')[0].Trim('"');
                                        if (icon.Length > 3) loc = FindTxRoot(icon);
                                    }
                                    if (!string.IsNullOrWhiteSpace(loc) && Directory.Exists(loc))
                                    {
                                        info.InstallDir = loc.TrimEnd('\\');
                                        info.InstallSource = "Windows kayıt defteri (" + name + ")";
                                        var ver = s.GetValue("DisplayVersion") as string;
                                        if (!string.IsNullOrEmpty(ver)) info.Version = ver;
                                        return;
                                    }
                                }
                            }
                        }
                    }
                    catch { }
                }
        }

        static void FindInstallFromDisk(EnvInfo info)
        {
            try
            {
                foreach (var drive in DriveInfo.GetDrives())
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                    foreach (var pf in new[] { "Program Files", "Program Files (x86)", "" })
                    {
                        var d = Path.Combine(drive.RootDirectory.FullName, pf, "TxGameAssistant");
                        if (Directory.Exists(d)) { info.InstallDir = d; info.InstallSource = "disk taraması"; return; }
                    }
                }
            }
            catch { }
        }

        static void InspectInstall(EnvInfo info)
        {
            try
            {
                var exes = new List<string>();
                CollectFiles(info.InstallDir, 0, 3, exes, new[] { "GameLoop.exe", "GameLoopEmulator.exe", "AppMarket.exe", "AndroidEmulatorEn.exe", "AndroidEmulatorEx.exe", "AndroidEmulator.exe", "adb.exe" });
                info.LauncherExe = exes.FirstOrDefault(f => Path.GetFileName(f).Equals("GameLoop.exe", StringComparison.OrdinalIgnoreCase)) ?? exes.FirstOrDefault(f => Path.GetFileName(f).Equals("AppMarket.exe", StringComparison.OrdinalIgnoreCase));
                info.AdbExe = exes.FirstOrDefault(f => Path.GetFileName(f).Equals("adb.exe", StringComparison.OrdinalIgnoreCase) && f.IndexOf("\\ui\\", StringComparison.OrdinalIgnoreCase) >= 0)
                              ?? exes.FirstOrDefault(f => Path.GetFileName(f).Equals("adb.exe", StringComparison.OrdinalIgnoreCase));
                if (info.Version == null)
                {
                    var vexe = info.LauncherExe ?? exes.FirstOrDefault(f => Path.GetFileName(f).StartsWith("AndroidEmulator", StringComparison.OrdinalIgnoreCase));
                    if (vexe != null)
                    {
                        var vi = FileVersionInfo.GetVersionInfo(vexe);
                        info.Version = vi.ProductVersion ?? vi.FileVersion;
                    }
                }
                if (exes.Any(f => Path.GetFileName(f).Equals("GameLoopEmulator.exe", StringComparison.OrdinalIgnoreCase))) info.Edition = "GameLoop 7 motoru (GameLoopEmulator)";
                else if (exes.Any(f => Path.GetFileName(f).Equals("AndroidEmulatorEx.exe", StringComparison.OrdinalIgnoreCase))) info.Edition = "64 bit motor (AndroidEmulatorEx)";
                else if (exes.Any(f => Path.GetFileName(f).Equals("AndroidEmulatorEn.exe", StringComparison.OrdinalIgnoreCase))) info.Edition = "32 bit motor (AndroidEmulatorEn)";
            }
            catch (Exception ex) { info.Notes.Add("Kurulum klasörü incelenemedi: " + ex.Message); }
        }

        static void CollectFiles(string dir, int depth, int max, List<string> outList, string[] names)
        {
            if (depth > max) return;
            try
            {
                foreach (var f in Directory.GetFiles(dir, "*.exe"))
                    if (names.Any(n => n.Equals(Path.GetFileName(f), StringComparison.OrdinalIgnoreCase))) outList.Add(f);
                foreach (var d in Directory.GetDirectories(dir)) CollectFiles(d, depth + 1, max, outList, names);
            }
            catch { }
        }

        /// <summary>
        /// PUBG'nin emülatörde açık olup olmadığını GameLoop'un kendi adb aracıyla sorar
        /// (127.0.0.1:5555, "pidof &lt;paket&gt;"). adb yanıt vermezse durum "bilinmiyor" olarak bildirilir;
        /// pencere başlığından tahmin yapılır ve bu açıkça belirtilir.
        /// </summary>
        public static void ProbePubg(EnvInfo info)
        {
            // GameLoop 7: emülatör penceresinin başlığı açık oyunun adıdır ("PUBG MOBILE")
            foreach (var p in GameLoopProcesses(false))
            {
                try
                {
                    var t = p.MainWindowTitle ?? "";
                    if (t.IndexOf("PUBG", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("BATTLEGROUNDS", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("BGMI", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        info.Pubg = PubgState.Running; info.PubgMethod = "emülatör penceresi: \"" + t + "\"";
                        return;
                    }
                }
                catch { }
            }
            if (info.AdbExe != null && File.Exists(info.AdbExe))
            {
                string serial = "127.0.0.1:5555";
                string outp;
                RunProcess(info.AdbExe, "connect " + serial, 4000, out outp);
                foreach (var pkg in Games.PubgPackages)
                {
                    string o;
                    int code = RunProcess(info.AdbExe, "-s " + serial + " shell pidof " + pkg, 4000, out o);
                    if (code == 0 && !string.IsNullOrWhiteSpace(o) && o.Trim().Split(' ').All(t => t.All(char.IsDigit)))
                    {
                        info.Pubg = PubgState.Running; info.PubgPackage = pkg; info.PubgMethod = "adb (emülatör içinden doğrulandı)";
                        return;
                    }
                    if (o != null && (o.Contains("not found") || o.Contains("offline") || o.Contains("unauthorized") || o.Contains("error")))
                    {
                        info.PubgMethod = "adb yanıt vermedi";
                        break;
                    }
                    if (code == 1) { info.Pubg = PubgState.NotRunning; info.PubgMethod = "adb (emülatör içinden doğrulandı)"; }
                }
                if (info.Pubg == PubgState.NotRunning) return;
            }
            // yedek yöntem: pencere başlığı
            foreach (var p in GameLoopProcesses(false))
            {
                try
                {
                    var t = p.MainWindowTitle ?? "";
                    if (t.IndexOf("PUBG", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("BGMI", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("BATTLEGROUNDS", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        info.Pubg = PubgState.Running; info.PubgMethod = "pencere başlığı (tahmini)";
                        return;
                    }
                }
                catch { }
            }
            info.Pubg = PubgState.Unknown;
            if (info.PubgMethod == null) info.PubgMethod = info.AdbExe == null ? "adb bulunamadı; doğrulanamadı" : "doğrulanamadı";
        }

        public static int RunProcess(string exe, string args, int timeoutMs, out string output)
        {
            output = null;
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                using (var p = Process.Start(psi))
                {
                    var so = p.StandardOutput.ReadToEndAsync();
                    var se = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } output = "timeout"; return -1; }
                    output = (so.Result ?? "") + (se.Result ?? "");
                    return p.ExitCode;
                }
            }
            catch (Exception ex) { output = "error: " + ex.Message; return -1; }
        }

        /// <summary>GameLoop'u kapatır: önce pencereleri kapatma isteği, sonra (gerekirse) sonlandırma.</summary>
        public static string CloseGameLoop(int waitMs = 8000)
        {
            var log = new StringBuilder();
            var procs = GameLoopProcesses(true);
            if (procs.Count == 0) return "GameLoop zaten kapalı.";
            foreach (var p in procs)
            {
                try { if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
            }
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < waitMs)
            {
                if (GameLoopProcesses(true).Count == 0) return "GameLoop normal şekilde kapandı.";
                System.Threading.Thread.Sleep(300);
            }
            bool allGone = true;
            foreach (var p in GameLoopProcesses(true))
            {
                string n = p.ProcessName;
                try
                {
                    p.Kill();
                    if (p.WaitForExit(5000)) log.Append(n + " sonlandırıldı. ");
                    else { allGone = false; log.Append(n + " sonlandırılamadı. "); }
                }
                catch (Exception ex) { allGone = false; log.Append(n + " kapatılamadı: " + ex.Message + " "); }
            }
            if (!allGone) log.Append("Bazı GameLoop süreçleri hâlâ açık (yönetici izni gerekebilir).");
            return log.ToString().Trim();
        }

        public static bool StartLauncher(EnvInfo info, out string error)
        {
            error = null;
            if (info.LauncherExe == null || !File.Exists(info.LauncherExe)) { error = "GameLoop başlatıcısı (AppMarket.exe) bulunamadı."; return false; }
            try { Process.Start(new ProcessStartInfo(info.LauncherExe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(info.LauncherExe) }); return true; }
            catch (Exception ex) { error = ex.Message; return false; }
        }
    }
}
