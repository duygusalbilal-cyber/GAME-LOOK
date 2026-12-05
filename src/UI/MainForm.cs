using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    public abstract class Page : UserControl
    {
        protected MainForm Main;
        protected Workspace Ws { get { return Main.Ws; } }
        public abstract string Title { get; }
        public abstract string Subtitle { get; }

        protected Page(MainForm main)
        {
            Main = main;
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
            DoubleBuffered = true;
        }

        /// <summary>Çalışma alanı değiştiğinde (dosya, seçili oyun, düzenleme) çağrılır.</summary>
        public abstract void RefreshView();

        /// <summary>Yalnızca ortam (GameLoop/PUBG durumu) değiştiğinde.</summary>
        public virtual void RefreshEnv() { }

        /// <summary>Sayfa gösterilirken.</summary>
        public virtual void OnActivated() { RefreshView(); }

        protected Label NoFileLabel()
        {
            var l = Theme.Label("GameLoop tuş dosyası yüklenmedi. Kontrol Paneli'nden \"Yeniden tara\" ya da \"Dosya seç\" ile yükleyin.", Theme.Body, Theme.Muted);
            l.Location = new Point(10, 10);
            return l;
        }
    }

    public class MainForm : Form
    {
        public Workspace Ws { get; private set; }
        public Remapper Remap { get; private set; }

        readonly Panel side, top, content, status;
        readonly List<NavButton> navs = new List<NavButton>();
        readonly List<Page> pages = new List<Page>();
        Page current;
        readonly Label titleLbl, subLbl;
        readonly ComboBox gameCombo;
        readonly FlatButton applyBtn, undoBtn, redoBtn, discardBtn;
        readonly StatusPill stGameLoop, stPubg, stFile, stDirty, stVerify;
        readonly System.Windows.Forms.Timer poll;
        int polling;
        bool suppressGameCombo;

        public DashboardPage Dashboard; public KeysPage KeysP; public VisualPage Visual; public ProfilesPage ProfilesP;
        public DiagnosticsPage Diag; public BackupsPage BackupsP; public RemapPage RemapP; public LogPage LogP; public TroubleshootPage Fixer;

        public MainForm()
        {
            Ws = new Workspace();
            Remap = new Remapper();
            Text = "KeyLoop Stüdyo — GameLoop × PUBG Mobile tuş yöneticisi";
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
            MinimumSize = new Size(1180, 720);
            Size = new Size(1360, 840);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            try { Icon = AppIcon.Make(); } catch { }

            // ---------- kenar çubuğu
            side = new Panel { Dock = DockStyle.Left, Width = 236, BackColor = Theme.Side };
            var logo = new LogoPanel { Dock = DockStyle.Top, Height = 92 };
            side.Controls.Add(logo);
            var navHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Side, Padding = new Padding(0, 6, 0, 0) };
            side.Controls.Add(navHost);
            navHost.BringToFront();

            // ---------- üst çubuk
            top = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Theme.Bg, Padding = new Padding(28, 0, 24, 0) };
            titleLbl = Theme.Label("", Theme.H1); titleLbl.Location = new Point(28, 14);
            subLbl = Theme.Label("", Theme.Body, Theme.Muted); subLbl.Location = new Point(30, 48);
            top.Controls.Add(titleLbl); top.Controls.Add(subLbl);

            applyBtn = new FlatButton("GameLoop'a Uygula", ButtonKind.Primary, Theme.Icon('', "⤓")) { Height = 40 };
            applyBtn.AutoSizeToText();
            discardBtn = new FlatButton("Değişiklikleri at", ButtonKind.Ghost, Theme.Icon('', "✕")) { Height = 40 };
            discardBtn.AutoSizeToText();
            undoBtn = new FlatButton("", ButtonKind.Secondary, Theme.Icon('', "↶")) { Width = 42, Height = 40 };
            redoBtn = new FlatButton("", ButtonKind.Secondary, Theme.Icon('', "↷")) { Width = 42, Height = 40 };
            var tip = new ToolTip();
            tip.SetToolTip(undoBtn, "Geri al (Ctrl+Z)"); tip.SetToolTip(redoBtn, "Yinele (Ctrl+Y)");
            tip.SetToolTip(applyBtn, "Değişiklikleri yedek alarak GameLoop'un tuş dosyasına yazar ve doğrular (Ctrl+S)");
            gameCombo = new ComboBox { Width = 300 };
            Theme.StyleCombo(gameCombo);
            gameCombo.SelectedIndexChanged += (s, e) =>
            {
                if (suppressGameCombo) return;
                var it = gameCombo.SelectedItem as GameItem;
                if (it == null || it.ApkName == Ws.Apk) return;
                Ws.Apk = it.ApkName; Ws.Settings.LastApk = it.ApkName; Ws.Settings.Save();
                RefreshAll();
            };
            top.Controls.AddRange(new Control[] { applyBtn, discardBtn, undoBtn, redoBtn, gameCombo });
            top.Resize += (s, e) => LayoutTop();
            applyBtn.Click += (s, e) => ApplyChanges();
            discardBtn.Click += (s, e) =>
            {
                if (MessageDialog.Confirm(this, "Değişiklikleri at", "GameLoop'a uygulanmamış tüm değişiklikler atılacak ve dosyanın diskteki hali yeniden yüklenecek.", "At", "Vazgeç", DialogIcon.Warning))
                    Ws.Discard();
            };
            undoBtn.Click += (s, e) => Ws.Undo();
            redoBtn.Click += (s, e) => Ws.Redo();

            // ---------- durum çubuğu
            status = new Panel { Dock = DockStyle.Bottom, Height = 32, BackColor = Theme.Side, Padding = new Padding(16, 4, 16, 4) };
            stGameLoop = new StatusPill(); stPubg = new StatusPill(); stFile = new StatusPill(); stDirty = new StatusPill(); stVerify = new StatusPill();
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Side, WrapContents = false };
            foreach (var p in new[] { stGameLoop, stPubg, stDirty, stVerify, stFile }) { p.Margin = new Padding(0, 0, 18, 0); flow.Controls.Add(p); }
            status.Controls.Add(flow);

            content = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(28, 4, 24, 18) };

            Controls.Add(content);
            Controls.Add(top);
            Controls.Add(status);
            Controls.Add(side);

            // ---------- sayfalar
            Dashboard = new DashboardPage(this); KeysP = new KeysPage(this); Visual = new VisualPage(this); ProfilesP = new ProfilesPage(this);
            Fixer = new TroubleshootPage(this); Diag = new DiagnosticsPage(this); BackupsP = new BackupsPage(this); RemapP = new RemapPage(this); LogP = new LogPage(this);
            AddNav(navHost, "Kontrol Paneli", Theme.Icon('', "⌂"), Dashboard);
            AddNav(navHost, "Sorun Giderici", Theme.Icon('\uE90F', "✚"), Fixer);
            AddNav(navHost, "Tuş Atamaları", Theme.Icon('', "⌨"), KeysP);
            AddNav(navHost, "Görsel Editör", Theme.Icon('', "◎"), Visual);
            AddNav(navHost, "Profiller", Theme.Icon('', "☰"), ProfilesP);
            AddNav(navHost, "Sorun Tespiti", Theme.Icon('', "⚑"), Diag);
            AddNav(navHost, "Yedekler", Theme.Icon('', "↺"), BackupsP);
            AddNav(navHost, "Tuş Yönlendirici", Theme.Icon('', "⇄"), RemapP);
            AddNav(navHost, "Günlük ve Yardım", Theme.Icon('', "?"), LogP);
            var ver = Theme.Label("Sürüm 1.0  ·  GameLoop TVM biçimi", Theme.Small, Theme.Dim);
            ver.Dock = DockStyle.Bottom; ver.AutoSize = false; ver.Height = 30; ver.TextAlign = ContentAlignment.MiddleCenter;
            navHost.Controls.Add(ver);

            Ws.Changed += () => { if (IsHandleCreated) BeginInvoke(new Action(RefreshAll)); };
            Ws.Logged += e => { if (IsHandleCreated) BeginInvoke(new Action(() => LogP.Append(e))); };

            poll = new System.Windows.Forms.Timer { Interval = 3000 };
            poll.Tick += (s, e) => PollEnv(false);
            Shown += (s, e) => Startup();
            FormClosing += OnClosingCheck;
        }

        void AddNav(Panel host, string text, string glyph, Page page)
        {
            var b = new NavButton(text, glyph) { Dock = DockStyle.Top };
            b.Click += (s, e) => Show(page);
            host.Controls.Add(b);
            b.BringToFront();
            navs.Add(b);
            pages.Add(page);
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            content.Controls.Add(page);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(this); }

        void LayoutTop()
        {
            int x = top.Width - 24;
            applyBtn.Left = x - applyBtn.Width; applyBtn.Top = 20; x = applyBtn.Left - 10;
            discardBtn.Left = x - discardBtn.Width; discardBtn.Top = 20; x = discardBtn.Left - 10;
            redoBtn.Left = x - redoBtn.Width; redoBtn.Top = 20; x = redoBtn.Left - 6;
            undoBtn.Left = x - undoBtn.Width; undoBtn.Top = 20; x = undoBtn.Left - 16;
            gameCombo.Left = x - gameCombo.Width; gameCombo.Top = 28;
            int maxW = gameCombo.Left - 50;
            titleLbl.AutoSize = false; titleLbl.AutoEllipsis = true; titleLbl.Size = new Size(Math.Max(100, maxW), 34);
            subLbl.AutoSize = false; subLbl.AutoEllipsis = true; subLbl.Size = new Size(Math.Max(100, maxW), 20);
        }

        public void Show(Page p)
        {
            if (current == p) return;
            int idx = pages.IndexOf(p);
            for (int i = 0; i < navs.Count; i++) { navs[i].Selected = i == idx; navs[i].Invalidate(); }
            if (current != null) current.Visible = false;
            current = p;
            titleLbl.Text = p.Title; subLbl.Text = p.Subtitle;
            p.OnActivated();
            // giriş animasyonu: içerik hafifçe kayarak gelir
            int target = content.Padding.Left;
            int off = 26;
            content.Padding = new Padding(target + off, content.Padding.Top, content.Padding.Right, content.Padding.Bottom);
            p.Visible = true;
            Action step = null;
            step = () =>
            {
                off = (int)(off * 0.62);
                content.Padding = new Padding(target + off, content.Padding.Top, content.Padding.Right, content.Padding.Bottom);
                if (off <= 0) { content.Padding = new Padding(target, content.Padding.Top, content.Padding.Right, content.Padding.Bottom); Anim.Remove(step); }
            };
            Anim.Add(step);
        }

        void Startup()
        {
            LayoutTop();
            Show(Dashboard);
            Ws.Write(LogLevel.Info, "KeyLoop Stüdyo başlatıldı");
            Rescan(true);
            poll.Start();
            Remap.Event += s => { if (IsHandleCreated) BeginInvoke(new Action(() => RemapP.OnRemapEvent(s))); };
        }

        /// <summary>GameLoop'u ve tuş dosyalarını yeniden algılar; gerekiyorsa dosyayı yükler.</summary>
        public void Rescan(bool initial)
        {
            var env = BusyDialog.Run(this, "GameLoop algılanıyor…", () => { Ws.DetectEnvironment(); return Ws.Env; });
            Ws.Write(LogLevel.Info, "Algılama: " + (env.InstallDir != null ? "kurulum " + env.InstallDir : "kurulum klasörü bulunamadı") +
                                   ", " + env.TvmFiles.Count + " tuş dosyası, emülatör " + (env.EmulatorRunning ? "açık" : "kapalı"));
            string path = null;
            if (Ws.Doc != null && Ws.Doc.Path != null && env.TvmFiles.Contains(Ws.Doc.Path, StringComparer.OrdinalIgnoreCase)) path = null; // zaten yüklü
            else if (Ws.Settings.LastFile != null && File.Exists(Ws.Settings.LastFile)) path = Ws.Settings.LastFile;
            else path = env.TvmFiles.OrderBy(f => Gl7Store.IsGl7Path(f) ? 0 : f.EndsWith("TVM_100.xml", StringComparison.OrdinalIgnoreCase) ? 1 : 2).FirstOrDefault();
            // GameLoop 7 veritabanı varsa ve son dosya eski bir TVM ise yeni olanı tercih et
            if (path != null && !Gl7Store.IsGl7Path(path) && env.TvmFiles.Any(Gl7Store.IsGl7Path)) path = env.TvmFiles.First(Gl7Store.IsGl7Path);
            if (path != null && (Ws.Doc == null || !Ws.Dirty)) Ws.Load(path);
            else RefreshAll();
            if (initial && Ws.Check != null && !Ws.Check.Done && !env.EmulatorRunning && Ws.Check.SawGameLoopRun) Ws.VerifyNow();
            if (initial && Ws.Doc == null && env.TvmFiles.Count == 0)
            {
                MessageDialog.Show(this, "GameLoop tuş dosyası bulunamadı",
                    "GameLoop'un tuş atamaları ne GameLoop 7 veritabanında (%APPDATA%\\Tencent\\GameLoop\\db\\Configs.db) ne de eski TVM_100.xml dosyasında bulunamadı.\n\n" +
                    "• GameLoop'u açın, PUBG Mobile'ı bir kez başlatın, lobide ~30 saniye bekleyip GameLoop'u kapatın. GameLoop dosyayı o zaman oluşturur.\n" +
                    "• Yeni \"Tenstore Android Connect\" tabanlı GameLoop sürümleri farklı bir yapı kullanıyorsa dosyayı Kontrol Paneli → \"Dosya seç\" ile elle gösterebilirsiniz.\n\n" +
                    "Bu durumda uygulama hiçbir değişikliği başarılı gibi göstermez; önce dosya gereklidir.",
                    DialogIcon.Warning, new[] { "Tamam" });
            }
        }

        void PollEnv(bool force)
        {
            if (Interlocked.Exchange(ref polling, 1) == 1) return;
            var t = new Thread(() =>
            {
                try
                {
                    var env = GameLoopEnv.Detect(Ws.Settings.ProbePubgWithAdb);
                    Ws.TickPersistence(env.EmulatorRunning);
                    BeginInvoke(new Action(() =>
                    {
                        var old = Ws.Env;
                        // kurulum bilgilerini koru; yalnızca canlı durumları güncelle
                        env.InstallDir = env.InstallDir ?? old.InstallDir;
                        typeof(Workspace).GetProperty("Env").SetValue(Ws, env, null);
                        UpdateStatus();
                        foreach (var p in pages) p.RefreshEnv();
                        if (Ws.DiskChangedExternally() && !Ws.Dirty && !env.EmulatorRunning)
                        {
                            Ws.Write(LogLevel.Warning, "Tuş dosyası dışarıdan değişti (GameLoop yazdı); yeniden yüklendi.");
                            Ws.Reload();
                        }
                    }));
                }
                catch { }
                finally { Interlocked.Exchange(ref polling, 0); }
            }) { IsBackground = true };
            t.Start();
        }

        public void RefreshAll()
        {
            suppressGameCombo = true;
            gameCombo.Items.Clear();
            if (Ws.Doc != null)
            {
                foreach (var it in Ws.Doc.Items.OrderBy(i => i.IsPubg ? 0 : 1).ThenBy(i => i.ApkName)) gameCombo.Items.Add(it);
                var sel = Ws.Item;
                if (sel != null) gameCombo.SelectedItem = gameCombo.Items.Cast<GameItem>().FirstOrDefault(i => i.ApkName == sel.ApkName);
            }
            suppressGameCombo = false;
            undoBtn.Enabled = Ws.CanUndo; redoBtn.Enabled = Ws.CanRedo;
            discardBtn.Enabled = Ws.Dirty;
            applyBtn.Enabled = Ws.Doc != null;
            applyBtn.Pulse = Ws.Dirty;
            UpdateStatus();
            if (current != null) current.RefreshView();
            UpdateBadges();
        }

        public void UpdateBadges()
        {
            int problems = 0;
            try
            {
                if (Ws.Doc != null && Ws.Apk != null)
                    problems = Diagnostics.Analyze(Ws.Doc, Ws.Apk, MakeDiagContext()).Count(i => i.Severity != Severity.Info && i.Category != "Kayıt" && i.Category != "GameLoop");
            }
            catch { }
            var nb = navs[pages.IndexOf(Diag)];
            nb.Badge = problems; nb.Invalidate();
        }

        public DiagContext MakeDiagContext()
        {
            var scr = Screen.PrimaryScreen.Bounds;
            return new DiagContext { Dirty = Ws.Dirty, GameLoopRunning = Ws.Env.EmulatorRunning, FileReadOnly = Ws.FileIsReadOnly, ScreenWidth = scr.Width, ScreenHeight = scr.Height };
        }

        void UpdateStatus()
        {
            var env = Ws.Env;
            if (env.EmulatorRunning) stGameLoop.Set("GameLoop: çalışıyor", Theme.Ok, true);
            else if (env.LauncherRunning) stGameLoop.Set("GameLoop: başlatıcı açık, emülatör kapalı", Theme.Warn);
            else stGameLoop.Set("GameLoop: kapalı", Theme.Dim);
            switch (env.Pubg)
            {
                case PubgState.Running: stPubg.Set("PUBG Mobile: açık (" + env.PubgMethod + ")", Theme.Ok, true); break;
                case PubgState.NotRunning: stPubg.Set("PUBG Mobile: kapalı", Theme.Dim); break;
                default: stPubg.Set("PUBG Mobile: " + (env.PubgMethod ?? "bilinmiyor"), Theme.Warn); break;
            }
            if (Ws.Doc == null) stFile.Set("Tuş dosyası: yüklenmedi", Theme.Danger);
            else stFile.Set(Ws.Doc.Path + (Ws.FileIsReadOnly ? "  (kilitli)" : ""), Theme.Accent);
            if (Ws.Dirty) stDirty.Set("Uygulanmamış değişiklik var", Theme.Warn, true);
            else stDirty.Set("GameLoop ile senkron", Theme.Ok);
            if (Ws.Check == null) stVerify.Set("Doğrulama: henüz uygulama yapılmadı", Theme.Dim);
            else stVerify.Set("Kalıcılık: " + Ws.Check.Status, Ws.Check.Status == "Doğrulandı" ? Theme.Ok : (Ws.Check.Status == "GameLoop değiştirdi" ? Theme.Danger : Theme.Accent));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.S)) { ApplyChanges(); return true; }
            if (keyData == (Keys.Control | Keys.Z) && !(ActiveControl is TextBox)) { Ws.Undo(); return true; }
            if (keyData == (Keys.Control | Keys.Y) && !(ActiveControl is TextBox)) { Ws.Redo(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        /// <summary>Kaydet → GameLoop'a uygula akışı (kapatma, dış değişiklik, sonuç raporu).</summary>
        public void ApplyChanges()
        {
            if (Ws.Doc == null) { MessageDialog.Error(this, "Dosya yok", "Önce GameLoop tuş dosyası yüklenmeli."); return; }
            var r = Ws.ApplyToGameLoop(false);
            if (r.Status == ApplyStatus.GameLoopRunning)
            {
                int c = MessageDialog.Show(this, "GameLoop açık", r.Message + "\n\nGameLoop'u şimdi kapatıp değişiklikleri uygulayayım mı? (Açık oyununuz kapanır.)",
                    DialogIcon.Warning, new[] { "Vazgeç", "GameLoop'u kapat ve uygula" }, 1);
                if (c != 1) return;
                string res = BusyDialog.Run(this, "GameLoop kapatılıyor…", () => GameLoopEnv.CloseGameLoop());
                Ws.Write(LogLevel.Info, res);
                Thread.Sleep(800);
                if (GameLoopEnv.GameLoopProcesses(false).Count > 0)
                {
                    MessageDialog.Error(this, "GameLoop kapatılamadı", res + "\n\nGameLoop'u görev çubuğundaki simgesinden elle kapatıp tekrar deneyin.");
                    return;
                }
                // GameLoop kapanırken dosyayı yazmış olabilir
                if (Ws.DiskChangedExternally())
                    Ws.Write(LogLevel.Warning, "GameLoop kapanırken tuş dosyasını yeniden yazdı.");
                r = Ws.ApplyToGameLoop(false);
            }
            if (r.Status == ApplyStatus.ExternalChange)
            {
                int c = MessageDialog.Show(this, "Dosya dışarıdan değişti", r.Message +
                    "\n\n• Üzerine yaz: sizin çalışma kopyanız yazılır (GameLoop'un son değişiklikleri kaybolur; yine de yedeği alınır).\n• Yeniden yükle: sizin uygulanmamış değişiklikleriniz atılır.",
                    DialogIcon.Warning, new[] { "Vazgeç", "Yeniden yükle", "Üzerine yaz" }, 2);
                if (c == 1) { Ws.Reload(); return; }
                if (c != 2) return;
                r = Ws.ApplyToGameLoop(true);
            }
            switch (r.Status)
            {
                case ApplyStatus.NothingToDo: MessageDialog.Info(this, "Değişiklik yok", r.Message); break;
                case ApplyStatus.Failed: MessageDialog.Error(this, "Uygulanamadı", r.Message, string.Join("\n", r.Details)); break;
                case ApplyStatus.Ok:
                    {
                        int c = MessageDialog.Show(this, "GameLoop'a uygulandı", r.Message +
                            "\n\nSon adım — gerçek ortamda doğrulama: GameLoop'u açın, PUBG Mobile'da tuşları deneyin ve GameLoop'u kapatın. " +
                            "Uygulama kapanıştan sonra dosyayı yeniden okuyup ayarların korunup korunmadığını otomatik bildirecek (alt çubukta \"Kalıcılık\").",
                            DialogIcon.Success, Ws.Env.LauncherExe != null ? new[] { "Tamam", "GameLoop'u başlat" } : new[] { "Tamam" }, 0, string.Join("\n", r.Details));
                        if (c == 1)
                        {
                            string err;
                            if (!GameLoopEnv.StartLauncher(Ws.Env, out err)) MessageDialog.Error(this, "Başlatılamadı", err);
                        }
                        break;
                    }
            }
            RefreshAll();
        }

        void OnClosingCheck(object sender, FormClosingEventArgs e)
        {
            if (Ws.Dirty)
            {
                int c = MessageDialog.Show(this, "Uygulanmamış değişiklikler", "GameLoop'a uygulanmamış değişiklikleriniz var. Çıkmadan önce uygulamak ister misiniz?",
                    DialogIcon.Warning, new[] { "İptal", "Uygulamadan çık", "Uygula ve çık" }, 2);
                if (c == 0 || c == -1) { e.Cancel = true; return; }
                if (c == 2)
                {
                    ApplyChanges();
                    if (Ws.Dirty) { e.Cancel = true; return; }
                }
            }
            try { Remap.Stop(); } catch { }
            Ws.Settings.Save();
        }

        // ------------------------------------------------------------ ortak akışlar

        /// <summary>Bir PUBG kontrolüne tuş atama (çakışma kontrolü, takas, tüm modlar, fare yönlendirme).</summary>
        public void AssignAction(GameAction a, int slotIndex, KeyMapMode selectedMode, bool allModes)
        {
            if (Ws.Item == null || selectedMode == null) return;
            var mm = Catalog.Match(selectedMode);
            var am = mm.Get(a.Id);
            string slotName = (a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive) ? " (" + ActionOps.DirName(slotIndex) + ")" : "";
            int? currentCode = null;
            if (am != null)
            {
                if (a.Kind == ActionKind.Single) currentCode = am.Code;
                else if (a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive) { var sl = am.DirectionSlots; if (slotIndex < sl.Count) currentCode = sl[slotIndex].Code; }
                else if (a.Kind == ActionKind.MouseLock) currentCode = am.Entries.SelectMany(e => e.KeySlots).Where(s => s.IsLockSlot).Select(s => s.Code).FirstOrDefault();
            }
            int code;
            using (var d = new KeyCaptureDialog("Tuş ata", a.Name + slotName, false, a.Kind == ActionKind.Single))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                code = d.Code;
            }
            if (KeyCodes.IsInternalMouse(code))
            {
                if (!currentCode.HasValue || !KeyCodes.IsWritableToGameLoop(currentCode.Value))
                {
                    MessageDialog.Info(this, "Fare tuşu", KeyCodes.Name(code) + " için GameLoop dosyasında doğrulanmış bir kod yok ve bu kontrolün yönlendirilebilecek bir klavye tuşu da bulunmuyor. Önce kontrole bir klavye tuşu atayın, sonra fare tuşunu Tuş Yönlendirici ile o tuşa yönlendirin.");
                    return;
                }
                if (MessageDialog.Confirm(this, "Fare tuşunu yönlendir",
                    KeyCodes.Name(code) + " GameLoop'un tuş dosyasına doğrudan yazılamıyor (GameLoop bu tuş için doğrulanmış bir kod kullanmıyor).\n\n" +
                    "Çözüm: Tuş Yönlendirici, GameLoop penceresi öndeyken " + KeyCodes.Name(code) + " basışını \"" + a.Name + "\" kontrolünün mevcut tuşuna (" + KeyCodes.Name(currentCode.Value) + ") birebir çevirir.\n\nBu yönlendirme kuralı eklensin mi?",
                    "Kural ekle", "Vazgeç"))
                {
                    RemapP.AddRule(new RemapRule { From = code, To = currentCode.Value, Mods = 0, Enabled = true, Note = a.Name });
                    Show(RemapP);
                }
                return;
            }
            if (currentCode == code) return;

            var conflicts = ActionOps.FindConflicts(selectedMode, mm, code, a);
            bool swap = false;
            if (conflicts.Count > 0 && a.Kind != ActionKind.MouseLock)
            {
                string list = string.Join("\n", conflicts.Select(c => "• " + c.With));
                string[] buttons = currentCode.HasValue ? new[] { "Vazgeç", "Yine de ata (çakışmalı)", "Takas et" } : new[] { "Vazgeç", "Yine de ata (çakışmalı)" };
                int c2 = MessageDialog.Show(this, "Tuş çakışması", KeyCodes.Name(code) + " bu modda zaten kullanılıyor:\n" + list +
                    (currentCode.HasValue ? "\n\nTakas: \"" + a.Name + "\" " + KeyCodes.Name(code) + " olur, diğer kontrol(ler) " + KeyCodes.Name(currentCode.Value) + " tuşunu alır." : ""),
                    DialogIcon.Warning, buttons, buttons.Length - 1);
                if (c2 <= 0) return;
                swap = c2 == 2;
            }

            int oldCode = currentCode ?? 0;
            var modeIds = allModes ? Ws.Item.Modes.Select(m => m.ModeId).ToList() : new List<int> { selectedMode.ModeId };
            var notFound = new List<string>();
            string apk = Ws.Apk;
            try
            {
                Ws.Mutate(a.Name + slotName + " → " + KeyCodes.Name(code) + (allModes ? " (tüm modlar)" : " (" + selectedMode.DisplayName + ")"), doc =>
                {
                    var item = doc.FindItem(apk);
                    var plan = new List<SlotChange>();
                    foreach (var mid in modeIds)
                    {
                        var mode = item.FindMode(mid);
                        var m2 = Catalog.Match(mode);
                        plan.AddRange(ActionOps.Plan(mode, m2, a, slotIndex, code, notFound));
                        if (swap)
                        {
                            foreach (var c in ActionOps.FindConflicts(mode, m2, code, a))
                            {
                                GameAction owner;
                                if (m2.Owner.TryGetValue(c.Entry, out owner) && owner.Kind == ActionKind.Single)
                                    plan.AddRange(ActionOps.Plan(mode, m2, owner, 0, oldCode, null));
                                else
                                {
                                    var s = c.Entry.KeySlots.FirstOrDefault(x => x.Code == code && !x.IsLockSlot);
                                    if (s != null) plan.Add(new SlotChange { Apk = apk, ModeId = mid, Index = c.Entry.Index, SlotId = s.Id, NewCode = oldCode, OldCode = code, What = c.With });
                                }
                            }
                        }
                    }
                    ActionOps.Apply(doc, plan);
                });
                if (notFound.Count > 0)
                    MessageDialog.Show(this, "Bazı modlarda uygulanmadı", "Aşağıdaki modlarda bu kontrol bulunamadığı için değişiklik yapılmadı:", DialogIcon.Warning, new[] { "Tamam" }, 0, string.Join("\n", notFound));
            }
            catch (Exception ex) { MessageDialog.Error(this, "Atanamadı", ex.Message); }
        }

        /// <summary>Tek bir girdinin tek bir tuş yuvasını değiştirir (eşleşmemiş girdiler / görsel editör).</summary>
        public void AssignSlot(MapEntry e, KeySlot slot)
        {
            int code;
            using (var d = new KeyCaptureDialog("Tuş ata", e.DisplayName + " — " + slot.Label, false, false))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                code = d.Code;
            }
            if (!KeyCodes.IsWritableToGameLoop(code)) { MessageDialog.Info(this, "Desteklenmiyor", KeyCodes.Name(code) + " GameLoop dosyasına yazılamaz. Tuş Yönlendirici sayfasından bir klavye tuşuna yönlendirebilirsiniz."); return; }
            var mm = Catalog.Match(e.Mode);
            if (!slot.IsLockSlot && slot.DriveIndex < 0)
            {
                GameAction owner; mm.Owner.TryGetValue(e, out owner);
                var conflicts = ActionOps.FindConflicts(e.Mode, mm, code, owner, e);
                if (conflicts.Count > 0 && !MessageDialog.Confirm(this, "Tuş çakışması", KeyCodes.Name(code) + " bu modda zaten kullanılıyor:\n" + string.Join("\n", conflicts.Select(c => "• " + c.With)) + "\n\nYine de atansın mı?", "Ata", "Vazgeç", DialogIcon.Warning))
                    return;
            }
            string apk = e.Mode.Item.ApkName; int mid = e.Mode.ModeId, idx = e.Index; string sid = slot.Id;
            try
            {
                Ws.Mutate(e.DisplayName + " [" + slot.Label + "] → " + KeyCodes.Name(code), doc => Editor.SetKey(doc, Editor.Find(doc, apk, mid, idx), sid, code));
            }
            catch (Exception ex) { MessageDialog.Error(this, "Atanamadı", ex.Message); }
        }
    }

    class LogoPanel : Panel
    {
        public LogoPanel() { DoubleBuffered = true; BackColor = Theme.Side; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g); g.Clear(Theme.Side);
            var r = new RectangleF(24, 26, 40, 40);
            using (var p = Theme.Round(r, 10))
            using (var b = new LinearGradientBrush(r, Theme.Accent, Theme.Accent2, LinearGradientMode.ForwardDiagonal)) g.FillPath(b, p);
            // stilize tuş + döngü simgesi
            using (var pen = new Pen(Color.FromArgb(235, 10, 12, 15), 2.6f))
            {
                g.DrawArc(pen, r.X + 9, r.Y + 9, 22, 22, 200, 280);
                g.DrawLine(pen, r.X + 12, r.Y + 13, r.X + 9.5f, r.Y + 19);
            }
            using (var b = new SolidBrush(Color.FromArgb(235, 10, 12, 15))) g.FillRectangle(b, r.X + 17, r.Y + 17, 6, 6);
            TextRenderer.DrawText(g, "KeyLoop", Theme.F(15f, FontStyle.Bold), new Point(74, 24), Theme.Text, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, "STÜDYO  ·  PUBG MOBILE", Theme.F(7.5f, FontStyle.Bold), new Point(76, 50), Theme.Accent2, TextFormatFlags.NoPrefix);
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, 20, Height - 1, Width - 20, Height - 1);
        }
    }

    static class AppIcon
    {
        public static Icon Make()
        {
            var bmp = new Bitmap(64, 64);
            using (var g = Graphics.FromImage(bmp))
            {
                Theme.Smooth(g);
                var r = new RectangleF(2, 2, 60, 60);
                using (var p = Theme.Round(r, 14))
                using (var b = new LinearGradientBrush(r, Theme.Accent, Theme.Accent2, LinearGradientMode.ForwardDiagonal)) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(10, 12, 15), 5f)) g.DrawArc(pen, 16, 16, 32, 32, 200, 280);
                using (var b = new SolidBrush(Color.FromArgb(10, 12, 15))) g.FillRectangle(b, 27, 27, 10, 10);
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}
