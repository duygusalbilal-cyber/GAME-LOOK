using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    public class ProfilesPage : Page
    {
        public override string Title { get { return "Profiller"; } }
        public override string Subtitle { get { return "Hazır PUBG düzenleri ve kendi profilleriniz — düzenleyin, içe/dışa aktarın, GameLoop'a uygulayın"; } }

        readonly ListBox listBox;
        readonly ScrollPanel detail;
        Profile selected;

        public ProfilesPage(MainForm m) : base(m)
        {
            var left = new Panel { Dock = DockStyle.Left, Width = 300, BackColor = Theme.Bg, Padding = new Padding(0, 0, 14, 0) };
            var leftCard = new Card("Profiller") { Dock = DockStyle.Fill, Padding = new Padding(10, 44, 10, 10) };
            listBox = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Text, Font = Theme.Body, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 46, IntegralHeight = false };
            listBox.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                var p = (Profile)listBox.Items[e.Index];
                bool sel = (e.State & DrawItemState.Selected) != 0;
                var g = e.Graphics; Theme.Smooth(g);
                using (var b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, e.Bounds);
                var r = new RectangleF(e.Bounds.X + 2, e.Bounds.Y + 3, e.Bounds.Width - 4, e.Bounds.Height - 6);
                using (var path = Theme.Round(r, 8)) using (var b = new SolidBrush(sel ? Color.FromArgb(24, 60, 90) : Theme.Panel2)) g.FillPath(b, path);
                TextRenderer.DrawText(g, p.Name, Theme.Bold, new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 6, e.Bounds.Width - 80, 20), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                TextRenderer.DrawText(g, p.Builtin ? "Hazır profil" : "Kullanıcı · " + p.Modified.ToString("dd.MM.yyyy HH:mm"), Theme.Small, new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 24, e.Bounds.Width - 20, 18), Theme.Muted, TextFormatFlags.NoPrefix);
                if (p.Builtin) TextRenderer.DrawText(g, "HAZIR", Theme.F(7f, FontStyle.Bold), new Rectangle(e.Bounds.Right - 60, e.Bounds.Y + 8, 52, 16), Theme.Accent2, TextFormatFlags.Right);
            };
            listBox.SelectedIndexChanged += (s, e) => { selected = listBox.SelectedItem as Profile; BuildDetail(); };
            var btns = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 132, BackColor = Theme.Panel, Padding = new Padding(0, 8, 0, 0) };
            Action<string, ButtonKind, Action> add = (t, k, a) =>
            {
                var b = new FlatButton(t, k) { Margin = new Padding(0, 0, 6, 6), Height = 32 };
                b.Click += (s, e) => { try { a(); } catch (Exception ex) { MessageDialog.Error(Main, "Hata", ex.Message); } };
                btns.Controls.Add(b);
            };
            add("GameLoop'tan oluştur", ButtonKind.Accent2, CaptureCurrent);
            add("Kopyala", ButtonKind.Secondary, CopySelected);
            add("Sil", ButtonKind.Danger, DeleteSelected);
            add("İçe aktar", ButtonKind.Secondary, Import);
            add("Dışa aktar", ButtonKind.Secondary, Export);
            leftCard.Controls.Add(listBox);
            leftCard.Controls.Add(btns);
            left.Controls.Add(leftCard);
            detail = new ScrollPanel { Dock = DockStyle.Fill };
            Controls.Add(detail);
            Controls.Add(left);
            detail.Resize += (s, e) => BuildDetail();
        }

        public override void RefreshView()
        {
            string keep = selected != null ? selected.Id : null;
            listBox.Items.Clear();
            foreach (var p in Ws.Profiles.Profiles) listBox.Items.Add(p);
            var pick = Ws.Profiles.Profiles.FirstOrDefault(p => p.Id == keep) ?? Ws.Profiles.Profiles.FirstOrDefault();
            if (pick != null) listBox.SelectedItem = pick;
            selected = pick;
            if (listBox.Items.Count > 0) listBox.TopIndex = 0;
            BuildDetail();
        }

        void CaptureCurrent()
        {
            var item = Ws.Item;
            if (item == null || item.ActiveMode == null) throw new InvalidOperationException("Önce GameLoop tuş dosyası yüklenmeli.");
            var mm = Catalog.Match(item.ActiveMode);
            string name = InputDialog.Ask(Main, "Yeni profil", "Profil adı (GameLoop'taki mevcut \"" + item.ActiveMode.DisplayName + "\" tuşlarından oluşturulur):", "Kendi düzenim " + DateTime.Now.ToString("dd.MM"));
            if (string.IsNullOrWhiteSpace(name)) return;
            var p = new Profile { Name = name.Trim(), Description = "GameLoop'tan alındı: " + item.ActiveMode.DisplayName, Bindings = ActionOps.Capture(mm) };
            Ws.Profiles.Save(p);
            Ws.Write(LogLevel.Success, "Profil oluşturuldu: " + p.Name + " (" + p.Bindings.Count + " kontrol)");
            selected = p; RefreshView();
        }

        void CopySelected()
        {
            if (selected == null) return;
            string name = InputDialog.Ask(Main, "Profili kopyala", "Yeni profil adı:", selected.Name + " (kopya)");
            if (string.IsNullOrWhiteSpace(name)) return;
            var p = selected.Clone(name.Trim());
            Ws.Profiles.Save(p);
            selected = p; RefreshView();
        }

        void DeleteSelected()
        {
            if (selected == null) return;
            if (selected.Builtin) { MessageDialog.Info(Main, "Silinemez", "Hazır profiller silinemez; kopyalayıp kopyasını düzenleyebilirsiniz."); return; }
            if (!MessageDialog.Confirm(Main, "Profili sil", "\"" + selected.Name + "\" silinsin mi?", "Sil", "Vazgeç", DialogIcon.Warning)) return;
            Ws.Profiles.Delete(selected); selected = null; RefreshView();
        }

        void Import()
        {
            using (var d = new OpenFileDialog { Filter = "KeyLoop profili (*.json)|*.json", Title = "Profil içe aktar" })
            {
                if (d.ShowDialog(Main) != DialogResult.OK) return;
                var p = Ws.Profiles.Import(d.FileName);
                Ws.Write(LogLevel.Success, "Profil içe aktarıldı: " + p.Name);
                selected = p; RefreshView();
            }
        }

        void Export()
        {
            if (selected == null) return;
            using (var d = new SaveFileDialog { Filter = "KeyLoop profili (*.json)|*.json", FileName = string.Concat(selected.Name.Split(System.IO.Path.GetInvalidFileNameChars())) + ".json" })
            {
                if (d.ShowDialog(Main) != DialogResult.OK) return;
                ProfileStore.Export(selected, d.FileName);
                Ws.Write(LogLevel.Success, "Profil dışa aktarıldı: " + d.FileName);
                MessageDialog.Success(Main, "Dışa aktarıldı", "Profil kaydedildi. Başka bir bilgisayarda \"İçe aktar\" ile yükleyebilirsiniz.", d.FileName);
            }
        }

        void BuildDetail()
        {
            detail.SuspendLayout();
            foreach (Control c in detail.Controls.Cast<Control>().ToList()) { detail.Controls.Remove(c); c.Dispose(); }
            int w = detail.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 4;
            if (selected == null || w < 300) { detail.ResumeLayout(); return; }
            var p = selected;

            var head = new Card(null) { Location = new Point(0, 0), Width = w };
            var nm = Theme.Label(p.Name, Theme.H2); nm.Location = new Point(16, 14); head.Controls.Add(nm);
            var ds = Theme.Label(p.Description ?? "", Theme.Body, Theme.Muted); Theme.Wrap(ds, w - 220); ds.Location = new Point(16, 42); head.Controls.Add(ds);
            int hy = Math.Max(ds.Bottom + 12, 70);
            if (!p.Builtin)
            {
                var ren = new FlatButton("Adı / açıklamayı düzenle", ButtonKind.Ghost) { Location = new Point(16, hy) };
                ren.Click += (s, e) =>
                {
                    var n = InputDialog.Ask(Main, "Profil adı", "Ad:", p.Name); if (string.IsNullOrWhiteSpace(n)) return;
                    var d2 = InputDialog.Ask(Main, "Açıklama", "Açıklama:", p.Description, true); if (d2 == null) return;
                    p.Name = n.Trim(); p.Description = d2; Ws.Profiles.Save(p); RefreshView();
                };
                head.Controls.Add(ren); hy = ren.Bottom + 12;
            }
            else
            {
                var note = Theme.Label("Hazır profil — düzenlemek için \"Kopyala\" deyin.", Theme.Small, Theme.Accent2); note.Location = new Point(16, hy); head.Controls.Add(note); hy += 26;
            }
            var conf = ActionOps.ProfileConflicts(p);
            if (conf.Count > 0)
            {
                var cl = Theme.Label("Profil içinde çakışma: " + string.Join("  ·  ", conf), Theme.Small, Theme.Danger); Theme.Wrap(cl, w - 40); cl.Location = new Point(16, hy); head.Controls.Add(cl); hy = cl.Bottom + 10;
            }
            // uygula
            var apply = new FlatButton("Bu profili uygula", ButtonKind.Primary, Theme.Icon('', "▶")) { Location = new Point(w - 210, 14) };
            apply.Click += (s, e) => ApplyProfile(p);
            head.Controls.Add(apply);
            head.Height = hy + 4;
            detail.Controls.Add(head);

            // bağlamalar tablosu
            int y = head.Bottom + 14;
            foreach (var cat in Catalog.Categories)
            {
                var acts = Catalog.Actions.Where(a => a.Category == cat && a.Kind != ActionKind.Context && a.Kind != ActionKind.FixedMouse).ToList();
                if (acts.Count == 0) continue;
                var card = new Card(cat) { Location = new Point(0, y), Width = w };
                int cy = 44, col = 0, colW = (w - 32) / 2;
                foreach (var a in acts)
                {
                    int[] codes; p.Bindings.TryGetValue(a.Id, out codes);
                    int cx = 16 + col * colW;
                    var l = Theme.Label(a.Name, Theme.Body); l.Location = new Point(cx, cy + 8); l.AutoSize = false; l.Size = new Size(colW - 170, 20); l.AutoEllipsis = true;
                    card.Controls.Add(l);
                    int kx = cx + colW - 160;
                    int n = (a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive) ? 4 : 1;
                    for (int i = 0; i < n; i++)
                    {
                        int idx = i;
                        int code = codes != null && i < codes.Length ? codes[i] : 0;
                        var chip = new KeyChip(code != 0 ? KeyCodes.Name(code) : "—") { Location = new Point(kx, cy + 2), Clickable = !p.Builtin, Muted = code == 0 };
                        if (n == 4) chip.Width = 36;
                        chip.Click += (s, e) => EditBinding(p, a, idx);
                        card.Controls.Add(chip);
                        kx += chip.Width + 4;
                    }
                    col++;
                    if (col == 2) { col = 0; cy += 38; }
                }
                if (col == 1) cy += 38;
                card.Height = cy + 10;
                detail.Controls.Add(card);
                y = card.Bottom + 12;
            }
            detail.ResumeLayout();
        }

        void EditBinding(Profile p, GameAction a, int idx)
        {
            if (p.Builtin) { MessageDialog.Info(Main, "Hazır profil", "Hazır profiller değiştirilemez. Önce \"Kopyala\" ile kendi profilinizi oluşturun."); return; }
            using (var d = new KeyCaptureDialog("Profil tuşu", a.Name + ((a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive) ? " (" + ActionOps.DirName(idx) + ")" : ""), false, false))
            {
                if (d.ShowDialog(Main) != DialogResult.OK) return;
                if (!KeyCodes.IsWritableToGameLoop(d.Code)) { MessageDialog.Info(Main, "Desteklenmiyor", KeyCodes.Name(d.Code) + " GameLoop dosyasına yazılamaz; fare yan tuşları için Tuş Yönlendirici'yi kullanın."); return; }
                int[] codes;
                if (!p.Bindings.TryGetValue(a.Id, out codes) || codes == null) codes = new int[(a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive) ? 4 : 1];
                if (idx >= codes.Length) Array.Resize(ref codes, idx + 1);
                codes[idx] = d.Code;
                p.Bindings[a.Id] = codes;
                Ws.Profiles.Save(p);
                BuildDetail();
            }
        }

        void ApplyProfile(Profile p)
        {
            var item = Ws.Item;
            if (item == null) { MessageDialog.Error(Main, "Dosya yok", "Önce GameLoop tuş dosyası yüklenmeli."); return; }
            var conf = ActionOps.ProfileConflicts(p);
            if (conf.Count > 0 && !MessageDialog.Confirm(Main, "Profilde çakışma var", "Bu profilde aynı tuşa atanmış kontroller var:\n" + string.Join("\n", conf) + "\n\nYine de uygulansın mı?", "Uygula", "Vazgeç", DialogIcon.Warning)) return;
            int choice = MessageDialog.Show(Main, "Profili uygula: " + p.Name, "Profil hangi çözünürlük modlarına uygulansın?\n\nÖnerilen: tüm modlar (GameLoop çözünürlüğe göre mod değiştirdiğinde tuşlar aynı kalır).",
                DialogIcon.Question, new[] { "Vazgeç", "Yalnızca etkin mod (" + (item.ActiveMode != null ? item.ActiveMode.Name : "?") + ")", "Tüm modlar" }, 2);
            if (choice <= 0) return;
            var modeIds = choice == 2 ? item.Modes.Select(x => x.ModeId).ToList() : new List<int> { item.ActiveMode.ModeId };
            var report = new List<string>();
            var plan = ActionOps.PlanProfile(item, modeIds, p, report);
            if (plan.Count == 0)
            {
                MessageDialog.Info(Main, "Değişiklik yok", "GameLoop dosyası zaten bu profille aynı." + (report.Count > 0 ? "" : ""), report.Count > 0 ? string.Join("\n", report) : null);
                return;
            }
            var preview = string.Join("\n", plan.Select(c => c.ToString()).Distinct().Take(200));
            if (!MessageDialog.Confirm(Main, "Önizleme", plan.Count + " tuş değişecek. Değişiklikler önce çalışma kopyasına yapılır; GameLoop'a yazmak için ardından \"GameLoop'a Uygula\" düğmesine basın.", "Profili uygula", "Vazgeç", DialogIcon.Question,
                preview + (report.Count > 0 ? "\n\n" + string.Join("\n", report) : ""))) return;
            string apk = item.ApkName;
            try
            {
                Ws.Mutate("Profil uygulandı: " + p.Name + " (" + plan.Count + " tuş)", d =>
                {
                    var it2 = d.FindItem(apk);
                    ActionOps.Apply(d, ActionOps.PlanProfile(it2, modeIds, p, null));
                });
                int c = MessageDialog.Show(Main, "Profil hazır", "\"" + p.Name + "\" çalışma kopyasına uygulandı." + (report.Count > 0 ? "\n\nBazı kontroller dosyada bulunmadığı için uygulanmadı (ayrıntılar aşağıda)." : "") + "\n\nŞimdi GameLoop'a yazılsın mı?",
                    DialogIcon.Success, new[] { "Sonra", "GameLoop'a Uygula" }, 1, report.Count > 0 ? string.Join("\n", report) : null);
                if (c == 1) Main.ApplyChanges();
            }
            catch (Exception ex) { MessageDialog.Error(Main, "Uygulanamadı", ex.Message); }
        }
    }
}
