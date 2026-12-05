using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    /// <summary>Büyük durum kartı.</summary>
    class StatCard : Card
    {
        public string Caption = "", Value = "", Sub = ""; public Color Color = Theme.Dim; public string Glyph;
        public StatCard(string caption, string glyph) { Caption = caption; Glyph = glyph; Height = 112; Padding = new Padding(0); }
        public void Set(string value, string sub, Color c) { Value = value; Sub = sub; Color = c; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics; Theme.Smooth(g);
            using (var b = new SolidBrush(Color.FromArgb(40, Color))) g.FillEllipse(b, 16, 18, 40, 40);
            using (var f = Theme.IconFont(14f)) TextRenderer.DrawText(g, Glyph, f, new Rectangle(16, 18, 40, 40), Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, Caption.ToUpperInvariant(), Theme.F(7.5f, FontStyle.Bold), new Point(68, 18), Theme.Muted, TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, Value, Theme.F(13f, FontStyle.Bold), new Rectangle(66, 32, Width - 76, 28), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, Sub, Theme.Small, new Rectangle(16, 66, Width - 28, 40), Theme.Muted, TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    public class DashboardPage : Page
    {
        public override string Title { get { return "Kontrol Paneli"; } }
        public override string Subtitle { get { return "GameLoop ve PUBG Mobile durumu, tuş dosyası ve hızlı işlemler"; } }

        readonly StatCard cGl, cPubg, cFile, cVerify;
        readonly Card info, modes, actions, summary;
        readonly Label infoText, modesText, summaryText, verifyText;
        readonly ComboBox fileCombo;
        readonly ToggleSwitch lockToggle, lockAfter, adbToggle;
        bool suppress;

        public DashboardPage(MainForm m) : base(m)
        {
            var scroll = new ScrollPanel { Dock = DockStyle.Fill };
            Controls.Add(scroll);
            cGl = new StatCard("GameLoop", Theme.Icon('', "G"));
            cPubg = new StatCard("PUBG Mobile", Theme.Icon('', "P"));
            cFile = new StatCard("Tuş dosyası", Theme.Icon('', "F"));
            cVerify = new StatCard("Kalıcılık doğrulaması", Theme.Icon('', "✓"));
            foreach (var c in new[] { cGl, cPubg, cFile, cVerify }) scroll.Controls.Add(c);

            info = new Card("Algılanan kurulum");
            infoText = Theme.Label("", Theme.Body, Theme.Muted); infoText.Location = new Point(16, 44);
            fileCombo = new ComboBox { Width = 420 };
            Theme.StyleCombo(fileCombo);
            fileCombo.SelectedIndexChanged += (s, e) =>
            {
                if (suppress) return;
                var f = fileCombo.SelectedItem as string;
                if (f == null || (Ws.Doc != null && Ws.Doc.Path == f)) return;
                if (Ws.Dirty && !MessageDialog.Confirm(Main, "Dosya değiştir", "Uygulanmamış değişiklikler atılacak. Devam edilsin mi?", "Devam", "Vazgeç", DialogIcon.Warning)) { RefreshView(); return; }
                Ws.Load(f);
            };
            info.Controls.Add(infoText); info.Controls.Add(fileCombo);
            scroll.Controls.Add(info);

            modes = new Card("Modlar / tuş düzenleri");
            modesText = Theme.Label("", Theme.Body, Theme.Muted); modesText.Location = new Point(16, 44);
            modes.Controls.Add(modesText);
            scroll.Controls.Add(modes);

            actions = new Card("Hızlı işlemler");
            var flow = new FlowLayoutPanel { Location = new Point(14, 44), BackColor = Theme.Panel, AutoSize = false, WrapContents = true };
            Action<string, string, ButtonKind, Action> add = (t, gl, k, a) =>
            {
                var b = new FlatButton(t, k, gl) { Margin = new Padding(0, 0, 8, 8) };
                b.Click += (s, e) => { try { a(); } catch (Exception ex) { MessageDialog.Error(Main, "Hata", ex.Message); } };
                flow.Controls.Add(b);
            };
            add("Yeniden tara", Theme.Icon('', "⟳"), ButtonKind.Accent2, () => Main.Rescan(false));
            add("Dosyayı yeniden yükle", Theme.Icon('', "↻"), ButtonKind.Secondary, () =>
            {
                if (Ws.Dirty && !MessageDialog.Confirm(Main, "Yeniden yükle", "Uygulanmamış değişiklikler atılacak.", "Yeniden yükle", "Vazgeç", DialogIcon.Warning)) return;
                Ws.Reload();
            });
            add("Dosya seç…", Theme.Icon('', "…"), ButtonKind.Secondary, PickFile);
            add("Şimdi yedek al", Theme.Icon('', "⎘"), ButtonKind.Secondary, () =>
            {
                if (Ws.Disk == null) throw new InvalidOperationException("Yüklü dosya yok.");
                var b = Ws.Backups.Create(Ws.Disk.Path, "Elle alınan yedek");
                Ws.Write(LogLevel.Success, "Yedek alındı: " + b.Folder);
                MessageDialog.Success(Main, "Yedek alındı", "GameLoop tuş dosyasının birebir kopyası kaydedildi.", b.FilePath);
                Main.BackupsP.RefreshView();
            });
            add("GameLoop'u kapat", Theme.Icon('', "■"), ButtonKind.Danger, () =>
            {
                if (!MessageDialog.Confirm(Main, "GameLoop'u kapat", "GameLoop ve açık oyun kapatılacak.", "Kapat", "Vazgeç", DialogIcon.Warning)) return;
                var r = BusyDialog.Run(Main, "GameLoop kapatılıyor…", () => GameLoopEnv.CloseGameLoop());
                Ws.Write(LogLevel.Info, r);
                MessageDialog.Info(Main, "GameLoop", r);
            });
            add("GameLoop'u başlat", Theme.Icon('', "▶"), ButtonKind.Secondary, () =>
            {
                string err;
                if (!GameLoopEnv.StartLauncher(Ws.Env, out err)) MessageDialog.Error(Main, "Başlatılamadı", err);
                else Ws.Write(LogLevel.Info, "GameLoop başlatıldı");
            });
            add("Klasörü aç", Theme.Icon('', "📁"), ButtonKind.Secondary, () =>
            {
                if (Ws.Disk == null) throw new InvalidOperationException("Yüklü dosya yok.");
                Process.Start("explorer.exe", "/select,\"" + Ws.Disk.Path + "\"");
            });
            add("Kalıcılığı şimdi doğrula", Theme.Icon('', "✓"), ButtonKind.Secondary, () =>
            {
                if (Ws.Check == null) { MessageDialog.Info(Main, "Doğrulama", "Henüz bu uygulamadan GameLoop'a bir değişiklik uygulanmadı."); return; }
                Ws.VerifyNow();
                MessageDialog.Show(Main, "Kalıcılık: " + Ws.Check.Status, Ws.Check.Detail, Ws.Check.Status == "Doğrulandı" ? DialogIcon.Success : DialogIcon.Warning, new[] { "Tamam" });
            });
            actions.Controls.Add(flow);
            var toggles = new FlowLayoutPanel { BackColor = Theme.Panel, AutoSize = false, WrapContents = true, FlowDirection = FlowDirection.TopDown };
            lockToggle = new ToggleSwitch("Tuş dosyasını kilitle (GameLoop üzerine yazamasın)");
            lockAfter = new ToggleSwitch("Her uygulamadan sonra otomatik kilitle");
            adbToggle = new ToggleSwitch("PUBG'yi emülatör içinden doğrula (GameLoop'un adb aracı)");
            lockToggle.CheckedChanged += (s, e) =>
            {
                if (suppress || Ws.Disk == null) return;
                try
                {
                    if (lockToggle.Checked && Ws.Env.EmulatorRunning)
                        MessageDialog.Info(Main, "Kilit", "Kilit şimdi uygulanıyor. GameLoop açıkken kendi editöründe yaptığınız değişiklikler artık kaydedilmeyecek.");
                    Ws.SetReadOnly(lockToggle.Checked);
                }
                catch (Exception ex) { MessageDialog.Error(Main, "Kilit değiştirilemedi", ex.Message); RefreshView(); }
            };
            lockAfter.CheckedChanged += (s, e) => { if (suppress) return; Ws.Settings.LockAfterApply = lockAfter.Checked; Ws.Settings.Save(); };
            adbToggle.CheckedChanged += (s, e) => { if (suppress) return; Ws.Settings.ProbePubgWithAdb = adbToggle.Checked; Ws.Settings.Save(); };
            foreach (var t in new Control[] { lockToggle, lockAfter, adbToggle }) { t.Margin = new Padding(0, 0, 0, 6); toggles.Controls.Add(t); }
            actions.Controls.Add(toggles);
            scroll.Controls.Add(actions);

            summary = new Card("Durum özeti");
            summaryText = Theme.Label("", Theme.Body, Theme.Muted); summaryText.Location = new Point(16, 44);
            var goDiag = new FlatButton("Sorun Tespiti'ni aç", ButtonKind.Secondary, Theme.Icon('', "⚑"));
            goDiag.Click += (s, e) => Main.Show(Main.Diag);
            summary.Controls.Add(summaryText); summary.Controls.Add(goDiag);
            verifyText = Theme.Label("", Theme.Small, Theme.Muted);
            summary.Controls.Add(verifyText);
            scroll.Controls.Add(summary);

            scroll.Resize += (s, e) => DoLayout(scroll);
            Load += (s, e) => DoLayout(scroll);

            Action relayout = () => DoLayout(scroll);
            this.relayout = relayout;
            this.flow = flow; this.toggles = toggles; this.goDiag = goDiag;
        }

        Action relayout; FlowLayoutPanel flow, toggles; FlatButton goDiag;

        void DoLayout(Control host)
        {
            int w = host.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
            if (w < 400) return;
            int gap = 14, cw = (w - gap * 3) / 4, y = 0;
            var stats = new[] { cGl, cPubg, cFile, cVerify };
            for (int i = 0; i < 4; i++) { stats[i].SetBounds(i * (cw + gap), y, cw, 112); }
            y += 112 + gap;
            int half = (w - gap) / 2;
            Theme.Wrap(infoText, half - 32);
            fileCombo.SetBounds(16, infoText.Bottom + 10, half - 32, 26);
            info.SetBounds(0, y, half, Math.Max(220, fileCombo.Bottom + 18));
            Theme.Wrap(modesText, half - 32);
            modes.SetBounds(half + gap, y, half, Math.Max(info.Height, modesText.Bottom + 18));
            y = Math.Max(info.Bottom, modes.Bottom) + gap;
            flow.SetBounds(14, 44, w - 28, 92);
            toggles.SetBounds(16, 140, w - 32, 110);
            actions.SetBounds(0, y, w, 258);
            y = actions.Bottom + gap;
            Theme.Wrap(summaryText, w - 260);
            goDiag.Location = new Point(w - goDiag.Width - 16, 12);
            verifyText.Location = new Point(16, summaryText.Bottom + 10);
            Theme.Wrap(verifyText, w - 32);
            summary.SetBounds(0, y, w, Math.Max(120, verifyText.Bottom + 18));
        }

        void PickFile()
        {
            using (var d = new OpenFileDialog { Filter = "GameLoop tuşları (Configs.db, TVM_*.xml)|Configs.db;TVM_*.xml|Tüm dosyalar|*.*", Title = "GameLoop tuş dosyasını seçin" })
            {
                var appdata = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AndroidTbox");
                if (Directory.Exists(appdata)) d.InitialDirectory = appdata;
                if (d.ShowDialog(Main) != DialogResult.OK) return;
                if (Ws.Dirty && !MessageDialog.Confirm(Main, "Dosya değiştir", "Uygulanmamış değişiklikler atılacak.", "Devam", "Vazgeç", DialogIcon.Warning)) return;
                Ws.Load(d.FileName);
            }
        }

        public override void RefreshEnv() { if (Visible) RefreshView(); }

        public override void RefreshView()
        {
            suppress = true;
            var env = Ws.Env;
            if (env.EmulatorRunning) cGl.Set("Çalışıyor", string.Join(", ", env.RunningEmulator) + (env.Version != null ? "  ·  sürüm " + env.Version : ""), Theme.Ok);
            else if (env.InstallDir != null) cGl.Set(env.LauncherRunning ? "Başlatıcı açık" : "Kapalı", (env.Version != null ? "Sürüm " + env.Version + "  ·  " : "") + (env.Edition ?? "kurulu"), env.LauncherRunning ? Theme.Warn : Theme.Accent);
            else cGl.Set(env.TvmFiles.Count > 0 ? "Kurulum klasörü bulunamadı" : "Bulunamadı", env.TvmFiles.Count > 0 ? "Tuş dosyası var; düzenleme yapılabilir." : "GameLoop kurulu mu? Kurulu değilse bu uygulama hiçbir şeyi değiştirmez.", env.TvmFiles.Count > 0 ? Theme.Warn : Theme.Danger);

            switch (env.Pubg)
            {
                case PubgState.Running: cPubg.Set("Açık", (env.PubgPackage != null ? Games.Name(env.PubgPackage) + "\n" : "") + "Yöntem: " + env.PubgMethod, Theme.Ok); break;
                case PubgState.NotRunning: cPubg.Set("Kapalı", env.EmulatorRunning ? "Emülatör açık, PUBG çalışmıyor (" + env.PubgMethod + ")" : "Emülatör kapalı", Theme.Dim); break;
                default: cPubg.Set("Bilinmiyor", env.PubgMethod ?? "Doğrulanamadı", Theme.Warn); break;
            }

            if (Ws.Doc == null) cFile.Set("Yüklenmedi", Ws.LoadError ?? "GameLoop'un TVM_*.xml dosyası bulunamadı.", Theme.Danger);
            else
            {
                var it = Ws.Item;
                cFile.Set(Path.GetFileName(Ws.Doc.Path) + (Ws.FileIsReadOnly ? "  🔒" : ""), Ws.Doc.Items.Count + " oyun  ·  " + (it != null ? it.Modes.Count + " mod, " + it.Modes.Sum(x => x.Entries.Count) + " tuş girdisi" : "oyun seçilmedi") + (Ws.Dirty ? "\nUygulanmamış değişiklik var" : ""), Ws.Dirty ? Theme.Warn : Theme.Accent);
            }

            if (Ws.Check == null) cVerify.Set("Bekleyen yok", "Bir değişikliği GameLoop'a uyguladığınızda, GameLoop yeniden başlatılınca korunup korunmadığı burada görünür.", Theme.Dim);
            else cVerify.Set(Ws.Check.Status, Ws.Check.AppliedAt.ToString("dd.MM HH:mm") + " uygulaması — " + Ws.Check.Detail.Split('\n')[0], Ws.Check.Status == "Doğrulandı" ? Theme.Ok : Ws.Check.Status == "GameLoop değiştirdi" ? Theme.Danger : Theme.Accent);

            var lines = new List<string>();
            lines.Add("Kurulum: " + (env.InstallDir ?? "bulunamadı") + (env.InstallSource != null ? "  (" + env.InstallSource + ")" : ""));
            if (env.Edition != null) lines.Add("Motor: " + env.Edition);
            lines.Add("Başlatıcı: " + (env.LauncherExe ?? "bulunamadı"));
            lines.Add("adb: " + (env.AdbExe ?? "bulunamadı (PUBG durumu yalnızca tahmin edilebilir)"));
            lines.Add("Tuş klasörü: " + (env.ConfigDirs.Count > 0 ? string.Join("; ", env.ConfigDirs) : "bulunamadı"));
            lines.Add(Ws.IsGl7 ? "Tuş yönetimi: GameLoop 7 — tuş düzenleri SQLite veritabanında (Configs.db, key_map_configs_cache_official). Uygulama yalnızca GameLoop emülatörü kapalıyken, tek işlemle ve önce yedek alarak yazar." : "Tuş yönetimi: GameLoop, tuşları her VM için TVM_<id>.xml dosyasında saklar ve emülatör kapanırken bu dosyayı yeniden yazar. Bu uygulama yalnızca GameLoop kapalıyken yazar.");
            foreach (var n in env.Notes) lines.Add("Not: " + n);
            lines.Add("Dosya:");
            infoText.Text = string.Join("\n", lines);
            fileCombo.Items.Clear();
            foreach (var f in env.TvmFiles) fileCombo.Items.Add(f);
            if (Ws.Doc != null && !fileCombo.Items.Contains(Ws.Doc.Path)) fileCombo.Items.Add(Ws.Doc.Path);
            if (Ws.Doc != null) fileCombo.SelectedItem = Ws.Doc.Path;

            var item = Ws.Item;
            if (item == null) modesText.Text = "Oyun seçilmedi.";
            else
            {
                var ml = new List<string>();
                ml.Add(item.DisplayName);
                ml.Add("");
                foreach (var md in item.Modes)
                {
                    bool active = item.LastModeId == md.ModeId;
                    var mm = Catalog.Match(md);
                    ml.Add((active ? "▶ " : "   ") + md.DisplayName + " — " + md.Entries.Count + " girdi, " + mm.Actions.Count + " kontrol tanındı" + (active ? (Ws.IsGl7 ? "   ← GameLoop'ta seçili düzen" : "   ← GameLoop son bu modu kullandı") : ""));
                }
                ml.Add("");
                ml.Add(Ws.IsGl7 ? "GameLoop 7'de her satır bir tuş düzenidir (Smart key layout, kendi düzenleriniz). Oyunda hangisi seçiliyse o geçerlidir; düzenlemeleri o düzende yapın. \"Smart key layout\" sunucudaki resmi düzenden türetilir ve GameLoop onu güncelleyebilir; kalıcı değişiklikler için kendi düzeninizi kullanmanız daha güvenlidir." : "GameLoop, motor çözünürlüğüne göre modlardan birini kullanır. \"Tuşlarım bozuldu\" sorununun en sık nedeni, bir modda değişiklik yapıp başka modda oynamaktır. Bu nedenle tuş atamaları varsayılan olarak tüm modlara uygulanır.");
                modesText.Text = string.Join("\n", ml);
            }

            lockToggle.Checked = Ws.FileIsReadOnly; lockToggle.Enabled = Ws.Disk != null;
            lockAfter.Checked = Ws.Settings.LockAfterApply;
            adbToggle.Checked = Ws.Settings.ProbePubgWithAdb;

            if (Ws.Doc != null && Ws.Apk != null)
            {
                var iss = Diagnostics.Analyze(Ws.Doc, Ws.Apk, Main.MakeDiagContext());
                int er = iss.Count(i => i.Severity == Severity.Error), wa = iss.Count(i => i.Severity == Severity.Warning), inf = iss.Count(i => i.Severity == Severity.Info);
                summaryText.Text = (er + wa == 0 ? "✓ Kritik sorun bulunamadı." : er + " hata, " + wa + " uyarı bulundu.") + "  (" + inf + " bilgi)\n" +
                    string.Join("\n", iss.Where(i => i.Severity != Severity.Info).Take(4).Select(i => "• " + i.Title));
                summaryText.ForeColor = er > 0 ? Theme.Danger : wa > 0 ? Theme.Warn : Theme.Ok;
            }
            else { summaryText.Text = "Analiz için tuş dosyası gerekli."; summaryText.ForeColor = Theme.Muted; }
            verifyText.Text = Ws.Check == null ? "" : "Son kalıcılık kontrolü: " + Ws.Check.Detail;
            suppress = false;
            if (relayout != null) relayout();
        }
    }
}
