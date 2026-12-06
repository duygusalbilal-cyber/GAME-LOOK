using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using KeyLoop.Core;

namespace KeyLoop.UI
{
    /// <summary>Oyun ekranı üzerinde tuş konumlarını gösteren/düzenleyen tuval. Konumlar 0–1 oranlarıdır,
    /// bu yüzden çözünürlükten bağımsızdır; tuval yalnızca görüntü oranını korur.</summary>
    public class KeyCanvas : Control
    {
        public KeyMapMode Mode;
        public ModeMatch Match;
        public Image Background;
        public MapEntry Selected;
        public bool AddMode, Snap;
        public HashSet<int> ConflictIdx = new HashSet<int>();
        public event Action<MapEntry> SelectionChanged;
        public event Action<MapEntry, double, double> Moved;
        public event Action<double, double> AddRequested;
        public event Action<MapEntry, int> Nudge;

        MapEntry drag; PointF dragOffset; PointF? dragPos; MapEntry hover;
        RectangleF screen;
        double glow;

        public KeyCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Bg; TabStop = true;
            Action a = () => { glow += 0.07; if (Selected != null && IsHandleCreated && Visible) Invalidate(); };
            Anim.Add(a);
            Disposed += (s, e) => Anim.Remove(a);
        }

        double Aspect
        {
            get
            {
                if (Background != null && Background.Height > 0) return (double)Background.Width / Background.Height;
                return 16.0 / 9.0;
            }
        }

        void ComputeScreen()
        {
            float pad = 10;
            float w = Width - pad * 2, h = Height - pad * 2;
            double ar = Aspect;
            if (w / h > ar) { float nw = (float)(h * ar); screen = new RectangleF((Width - nw) / 2, pad, nw, h); }
            else { float nh = (float)(w / ar); screen = new RectangleF(pad, (Height - nh) / 2, w, nh); }
        }

        PointF ToScreen(double x, double y) { return new PointF(screen.X + (float)(x * screen.Width), screen.Y + (float)(y * screen.Height)); }
        void ToNorm(PointF p, out double x, out double y)
        {
            x = (p.X - screen.X) / screen.Width; y = (p.Y - screen.Y) / screen.Height;
            x = Math.Max(0, Math.Min(1, x)); y = Math.Max(0, Math.Min(1, y));
            if (Snap) { x = Math.Round(x * 200) / 200; y = Math.Round(y * 200) / 200; }
        }

        float RadiusOf(MapEntry e)
        {
            if (e.Type == "CrossKey")
            {
                var off = e.GetDouble("Offset") ?? 0.07;
                return Math.Max(26f, (float)(off * screen.Width));
            }
            return 17f;
        }

        PointF PosOf(MapEntry e)
        {
            if (drag == e && dragPos.HasValue) return dragPos.Value;
            return ToScreen(Math.Max(0, e.X), Math.Max(0, e.Y));
        }

        MapEntry HitTest(Point p)
        {
            if (Mode == null) return null;
            MapEntry best = null; float bestD = float.MaxValue;
            foreach (var e in Mode.Entries)
            {
                if (e.X < 0) continue;
                var c = PosOf(e);
                float r = e.Type == "CrossKey" ? 22 : 17;
                float d = (float)Math.Sqrt((c.X - p.X) * (c.X - p.X) + (c.Y - p.Y) * (c.Y - p.Y));
                if (d <= r + 4 && d < bestD) { best = e; bestD = d; }
            }
            return best;
        }

        string Label(MapEntry e)
        {
            switch (e.Type)
            {
                case "CrossKey":
                    {
                        var sl = e.KeySlots.Where(s => !s.IsLockSlot).Select(s => s.Code.HasValue ? KeyCodes.Name(s.Code.Value) : "?").ToList();
                        return sl.All(x => x.Length == 1) ? string.Concat(sl.Take(1)) + string.Concat(sl.Skip(2).Take(1)) + string.Concat(sl.Skip(1).Take(1)) + string.Concat(sl.Skip(3).Take(1)) : "WASD";
                    }
                case "LClick": return "Sol Tık";
                case "RClick": return "Bakış";
                case "Drive": return "Araç";
                case "WheelSlip": case "WheelClick": case "WheelZoom": case "WheelPointZoom": return "Tekerlek";
            }
            var k = e.KeySlots.FirstOrDefault(s => s.Attr == "AsciiCode");
            if (k != null && k.Code.HasValue) return KeyCodes.Name(k.Code.Value);
            return string.IsNullOrEmpty(e.ItemName) ? "?" : e.ItemName;
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics; Theme.Smooth(g);
            g.Clear(Theme.Panel);
            ComputeScreen();
            using (var path = Theme.Round(screen, 10))
            {
                if (Background != null)
                {
                    var st = g.Save();
                    g.SetClip(path);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(Background, screen);
                    using (var b = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(b, screen);
                    g.Restore(st);
                }
                else
                {
                    using (var b = new LinearGradientBrush(screen, Color.FromArgb(22, 28, 36), Color.FromArgb(12, 15, 19), LinearGradientMode.Vertical)) g.FillPath(b, path);
                    using (var pen = new Pen(Color.FromArgb(18, 255, 255, 255)))
                    {
                        for (int i = 1; i < 16; i++) { float x = screen.X + screen.Width * i / 16f; g.DrawLine(pen, x, screen.Y, x, screen.Bottom); }
                        for (int i = 1; i < 9; i++) { float y = screen.Y + screen.Height * i / 9f; g.DrawLine(pen, screen.X, y, screen.Right, y); }
                    }
                    if (Mode == null || Mode.Entries.Count == 0) TextRenderer.DrawText(g, "Arka plan için \"GameLoop ekranını yakala\" ya da \"Görüntü yükle\" kullanın — konumlar oyundaki düğmelerin üzerine böyle daha doğru oturur.",
                        Theme.Small, Rectangle.Round(new RectangleF(screen.X + 20, screen.Bottom - 34, screen.Width - 40, 24)), Theme.Dim, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                }
                using (var pen = new Pen(Theme.Border, 1.5f)) g.DrawPath(pen, path);
            }
            if (Mode == null) return;

            // FoldClick2 (açılır menü) gibi aynı konumdaki ikizleri bir kez çiz
            var drawn = new HashSet<string>();
            foreach (var e in Mode.Entries.OrderBy(x => x == Selected ? 1 : 0))
            {
                if (e.X < 0 || e.Y < 0) continue;
                var c = PosOf(e);
                string lbl = Label(e);
                string dk = (int)c.X + ":" + (int)c.Y + ":" + lbl;
                if (!drawn.Add(dk) && e != Selected) continue;
                bool sel = e == Selected, hov = e == hover;
                bool conflict = ConflictIdx.Contains(e.Index);
                bool mouseOnly = Catalog.IsMouseOnlyType(e) && e.Type != "CrossKey";
                Color col = conflict ? Theme.Danger : mouseOnly ? Theme.Muted : e.IsEx ? Theme.Accent : Theme.Accent2;

                if (e.Type == "CrossKey")
                {
                    float r = RadiusOf(e);
                    using (var b = new SolidBrush(Color.FromArgb(sel ? 60 : 35, col))) g.FillEllipse(b, c.X - r, c.Y - r, r * 2, r * 2);
                    using (var pen = new Pen(Color.FromArgb(160, col), sel ? 2f : 1.2f) { DashStyle = DashStyle.Dash }) g.DrawEllipse(pen, c.X - r, c.Y - r, r * 2, r * 2);
                }
                if (sel)
                {
                    float gr = 24 + (float)(3 * Math.Sin(glow));
                    using (var b = new SolidBrush(Color.FromArgb(50, col))) g.FillEllipse(b, c.X - gr, c.Y - gr, gr * 2, gr * 2);
                }
                var sz = TextRenderer.MeasureText(lbl, Theme.Bold);
                float w = Math.Max(34, sz.Width + 14), h = 26;
                var rr = new RectangleF(c.X - w / 2, c.Y - h / 2, w, h);
                using (var p = Theme.Round(rr, 13))
                {
                    using (var b = new SolidBrush(Color.FromArgb(sel ? 245 : hov ? 235 : 215, Theme.Blend(Theme.Panel, col, sel ? 0.45 : 0.18)))) g.FillPath(b, p);
                    using (var pen = new Pen(col, sel ? 2.2f : 1.3f)) g.DrawPath(pen, p);
                }
                TextRenderer.DrawText(g, lbl, Theme.Bold, Rectangle.Round(rr), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                if (sel || hov)
                {
                    string d = e.DisplayName;
                    GameAction ow; if (Match != null && Match.Owner.TryGetValue(e, out ow)) d = ow.Name;
                    var ds = TextRenderer.MeasureText(d, Theme.Small);
                    var tr = new RectangleF(c.X - ds.Width / 2f - 8, rr.Bottom + 4, ds.Width + 16, 20);
                    using (var p = Theme.Round(tr, 6)) using (var b = new SolidBrush(Color.FromArgb(230, 10, 12, 15))) g.FillPath(b, p);
                    TextRenderer.DrawText(g, d, Theme.Small, Rectangle.Round(tr), Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
            if (AddMode)
            {
                var r = new RectangleF(screen.X + 12, screen.Y + 12, 330, 30);
                using (var p = Theme.Round(r, 8)) using (var b = new SolidBrush(Color.FromArgb(230, Theme.Accent2))) g.FillPath(b, p);
                TextRenderer.DrawText(g, "Ekleme modu: yeni tuşun konumuna tıklayın (Esc: iptal)", Theme.Bold, Rectangle.Round(r), Color.FromArgb(5, 20, 20), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button != MouseButtons.Left) return;
            if (AddMode)
            {
                if (!screen.Contains(e.Location)) return;
                double x, y; ToNorm(e.Location, out x, out y);
                var h = AddRequested; if (h != null) h(x, y);
                return;
            }
            var hit = HitTest(e.Location);
            Selected = hit;
            var sc = SelectionChanged; if (sc != null) sc(hit);
            if (hit != null)
            {
                drag = hit;
                var c = PosOf(hit);
                dragOffset = new PointF(c.X - e.X, c.Y - e.Y);
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (drag != null && e.Button == MouseButtons.Left)
            {
                var p = new PointF(e.X + dragOffset.X, e.Y + dragOffset.Y);
                double x, y; ToNorm(p, out x, out y);
                dragPos = ToScreen(x, y);
                Invalidate();
                return;
            }
            var h = HitTest(e.Location);
            if (h != hover) { hover = h; Invalidate(); }
            Cursor = AddMode ? Cursors.Cross : (h != null ? Cursors.SizeAll : Cursors.Default);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (drag != null && dragPos.HasValue)
            {
                double x, y; ToNorm(dragPos.Value, out x, out y);
                var d = drag; drag = null; dragPos = null;
                if (Math.Abs(x - d.X) > 1e-6 || Math.Abs(y - d.Y) > 1e-6) { var mv = Moved; if (mv != null) mv(d, x, y); }
            }
            drag = null; dragPos = null;
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            var k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && AddMode) { AddMode = false; Invalidate(); return; }
            if (Selected == null) return;
            int dir = e.KeyCode == Keys.Left ? 0 : e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Up ? 2 : e.KeyCode == Keys.Down ? 3 : -1;
            if (dir >= 0) { var n = Nudge; if (n != null) n(Selected, dir + (e.Shift ? 10 : 0)); e.Handled = true; }
            if (e.KeyCode == Keys.Delete) { var n = Nudge; if (n != null) n(Selected, 99); }
        }
    }

    public class VisualPage : Page
    {
        public override string Title { get { return "Görsel Editör"; } }
        public override string Subtitle { get { return "Kontrolleri oyun ekranı üzerinde sürükleyin, boyutlandırın, ekleyin veya silin"; } }

        readonly ComboBox modeCombo;
        readonly KeyCanvas canvas;
        readonly Panel props;
        readonly ToggleSwitch snapToggle;
        readonly FlatButton addBtn;
        GameAction pendingAdd;
        bool suppress;
        string selKey;

        public VisualPage(MainForm m) : base(m)
        {
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.Bg, WrapContents = false };
            modeCombo = new ComboBox { Width = 200, Margin = new Padding(0, 8, 10, 0) }; Theme.StyleCombo(modeCombo);
            var cap = new FlatButton("Ekranı yakala", ButtonKind.Accent2, Theme.Icon('', "◉")) { Margin = new Padding(0, 4, 8, 0) };
            var load = new FlatButton("Görüntü yükle", ButtonKind.Secondary, Theme.Icon('', "▣")) { Margin = new Padding(0, 4, 8, 0) };
            var clear = new FlatButton("Kaldır", ButtonKind.Ghost) { Margin = new Padding(0, 4, 8, 0) };
            addBtn = new FlatButton("Yeni tuş", ButtonKind.Primary, Theme.Icon('', "+")) { Margin = new Padding(0, 4, 8, 0) };
            snapToggle = new ToggleSwitch("Izgara") { BackColor = Theme.Bg, Margin = new Padding(6, 10, 0, 0) };
            bar.Controls.AddRange(new Control[] { modeCombo, cap, load, clear, addBtn, snapToggle });
            var tt = new ToolTip();
            tt.SetToolTip(cap, "Açık GameLoop penceresinin görüntüsünü arka plan yapar (kenarlar otomatik kırpılır)");
            tt.SetToolTip(load, "Kendi PUBG ekran görüntünüzü arka plan yapar");
            tt.SetToolTip(clear, "Arka plan görüntüsünü kaldırır");
            tt.SetToolTip(addBtn, "Ekrana yeni bir dokunma tuşu ekler");

            props = new Panel { Dock = DockStyle.Right, Width = 330, BackColor = Theme.Bg, Padding = new Padding(14, 0, 0, 0), AutoScroll = true };
            canvas = new KeyCanvas { Dock = DockStyle.Fill };
            var frame = new Card { Dock = DockStyle.Fill, Padding = new Padding(6) };
            frame.Controls.Add(canvas);
            Controls.Add(frame);
            Controls.Add(props);
            Controls.Add(bar);

            modeCombo.SelectedIndexChanged += (s, e) => { if (!suppress) { canvas.Selected = null; selKey = null; canvas.Background = null; RefreshView(); } };
            cap.Click += (s, e) => CaptureGameLoop();
            load.Click += (s, e) =>
            {
                using (var d = new OpenFileDialog { Filter = "Görüntüler|*.png;*.jpg;*.jpeg;*.bmp", Title = "PUBG Mobile ekran görüntüsü seçin" })
                    if (d.ShowDialog(Main) == DialogResult.OK) SetBackground(Image.FromFile(d.FileName), "yüklendi");
            };
            clear.Click += (s, e) => { canvas.Background = null; var k = BgKey(); if (k != null) { Ws.Settings.Backgrounds.Remove(k); Ws.Settings.Save(); } canvas.Invalidate(); };
            addBtn.Click += (s, e) => { pendingAdd = null; canvas.AddMode = !canvas.AddMode; canvas.Invalidate(); canvas.Focus(); };
            snapToggle.CheckedChanged += (s, e) => canvas.Snap = snapToggle.Checked;
            canvas.SelectionChanged += en => { selKey = en == null ? null : en.Key; BuildProps(); };
            canvas.Moved += (en, x, y) => DoMove(en, x, y);
            canvas.AddRequested += (x, y) => DoAdd(x, y);
            canvas.Nudge += (en, d) =>
            {
                if (d == 99) { DeleteEntry(en); return; }
                double step = d >= 10 ? 0.01 : 0.002; d %= 10;
                double nx = en.X + (d == 0 ? -step : d == 1 ? step : 0), ny = en.Y + (d == 2 ? -step : d == 3 ? step : 0);
                DoMove(en, nx, ny);
            };
        }

        KeyMapMode Mode
        {
            get
            {
                var it = Ws.Item; if (it == null) return null;
                var sel = modeCombo.SelectedItem as KeyMapMode;
                if (sel != null) { var f = it.FindMode(sel.ModeId); if (f != null) return f; }
                return it.ActiveMode;
            }
        }

        string BgKey() { var md = Mode; return md == null ? null : md.Item.ApkName + "|" + md.ModeId; }

        public void BeginAdd(GameAction a)
        {
            pendingAdd = a;
            Main.Show(this);
            canvas.AddMode = true; canvas.Invalidate(); canvas.Focus();
            MessageDialog.Info(Main, "Yeni tuş: " + a.Name, "Oyun ekranında \"" + a.Name + "\" düğmesinin bulunduğu noktaya tıklayın. Arka plana gerçek bir ekran görüntüsü koyarsanız konum daha isabetli olur.");
        }

        public override void RefreshView()
        {
            suppress = true;
            int keep = Mode != null ? Mode.ModeId : -1;
            modeCombo.Items.Clear();
            var it = Ws.Item;
            if (it != null)
            {
                foreach (var md in it.Modes) modeCombo.Items.Add(md);
                var pick = it.Modes.FirstOrDefault(x => x.ModeId == keep) ?? it.ActiveMode;
                if (pick != null) modeCombo.SelectedItem = pick;
            }
            suppress = false;
            var mode = Mode;
            canvas.Mode = mode;
            canvas.Match = mode == null ? null : Catalog.Match(mode);
            canvas.ConflictIdx.Clear();
            if (mode != null)
            {
                var dict = new Dictionary<int, HashSet<string>>();
                foreach (var e in mode.Entries)
                {
                    GameAction ow; canvas.Match.Owner.TryGetValue(e, out ow);
                    foreach (var s in e.KeySlots.Where(s => !s.IsLockSlot && s.DriveIndex < 0 && s.Code.HasValue && !(e.Type == "RClick" && s.Attr == "AsciiCode")))
                    {
                        HashSet<string> set; if (!dict.TryGetValue(s.Code.Value, out set)) dict[s.Code.Value] = set = new HashSet<string>();
                        set.Add(ow != null ? ow.Id : "e" + e.Index);
                    }
                }
                foreach (var e in mode.Entries)
                    if (e.KeySlots.Any(s => !s.IsLockSlot && s.DriveIndex < 0 && s.Code.HasValue && dict.ContainsKey(s.Code.Value) && dict[s.Code.Value].Count > 1 && !(e.Type == "RClick" && s.Attr == "AsciiCode")))
                        canvas.ConflictIdx.Add(e.Index);
            }
            canvas.Selected = selKey == null || mode == null ? null : mode.Entries.FirstOrDefault(e => e.Key == selKey);
            // arka plan
            var key = BgKey();
            string file;
            if (canvas.Background == null && key != null && Ws.Settings.Backgrounds.TryGetValue(key, out file) && File.Exists(file))
            {
                try { using (var tmp = Image.FromFile(file)) canvas.Background = new Bitmap(tmp); } catch { }
            }
            if (canvas.Background == null && mode != null && Ws.Doc != null && Ws.Doc.IsGl7)
            {
                var jpg = Gl7Store.Screenshot(Ws.Doc, mode.Item.ApkName, mode.ModeId);
                if (jpg != null) { try { using (var ms = new MemoryStream(jpg)) using (var tmp = Image.FromStream(ms)) canvas.Background = new Bitmap(tmp); } catch { } }
            }
            canvas.Invalidate();
            BuildProps();
        }

        void SetBackground(Image img, string how)
        {
            canvas.Background = img;
            var key = BgKey();
            if (key != null)
            {
                try
                {
                    var dir = Path.Combine(AppSettings.Folder, "Ekranlar");
                    Directory.CreateDirectory(dir);
                    var f = Path.Combine(dir, key.Replace("|", "_").Replace(".", "_") + ".png");
                    img.Save(f, ImageFormat.Png);
                    Ws.Settings.Backgrounds[key] = f; Ws.Settings.Save();
                }
                catch { }
            }
            Ws.Write(LogLevel.Info, "Görsel editör arka planı " + how + " (" + img.Width + "×" + img.Height + ")");
            double ar = (double)img.Width / img.Height;
            if (Math.Abs(ar - 16.0 / 9) > 0.03 && Math.Abs(ar - 16.0 / 10) > 0.03)
                MessageDialog.Info(Main, "Görüntü oranı", "Görüntünün oranı " + img.Width + "×" + img.Height + " (16:9 veya 16:10 değil). GameLoop konumları oyun ekranının oranına göre saklar; kenar boşlukları içeren bir görüntü konumları kaydırır. Mümkünse yalnızca oyun alanını içeren bir görüntü kullanın.");
            canvas.Invalidate();
        }

        // --- GameLoop penceresini yakalama
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref POINT p);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

        void CaptureGameLoop()
        {
            if (!KeyCodes.IsWindows()) { MessageDialog.Info(Main, "Yakalama", "Ekran yakalama yalnızca Windows'ta çalışır."); return; }
            var proc = GameLoopEnv.GameLoopProcesses(false).FirstOrDefault(p => { try { return p.MainWindowHandle != IntPtr.Zero; } catch { return false; } });
            if (proc == null) { MessageDialog.Info(Main, "GameLoop penceresi yok", "Yakalamak için GameLoop'u açın ve PUBG Mobile'ı başlatın (lobide veya maçta). Sonra bu düğmeye tekrar basın."); return; }
            IntPtr h = proc.MainWindowHandle;
            if (IsIconic(h)) { MessageDialog.Info(Main, "Pencere simge durumunda", "GameLoop penceresi küçültülmüş. Pencereyi açın ve tekrar deneyin."); return; }
            RECT rc; GetClientRect(h, out rc);
            int w = rc.R - rc.L, hh = rc.B - rc.T;
            if (w < 200 || hh < 100) { MessageDialog.Error(Main, "Yakalanamadı", "GameLoop penceresinin boyutu okunamadı."); return; }
            var bmp = new Bitmap(w, hh, PixelFormat.Format32bppArgb);
            bool ok;
            using (var g = Graphics.FromImage(bmp))
            {
                var hdc = g.GetHdc();
                ok = PrintWindow(h, hdc, 1 | 2);   // PW_CLIENTONLY | PW_RENDERFULLCONTENT
                g.ReleaseHdc(hdc);
            }
            if (!ok || IsBlank(bmp))
            {
                var p = new POINT(); ClientToScreen(h, ref p);
                using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(p.X, p.Y, 0, 0, new Size(w, hh));
            }
            var cropped = CropToGame(bmp);
            SetBackground(cropped, "GameLoop penceresinden yakalandı");
        }

        static bool IsBlank(Bitmap b)
        {
            for (int i = 0; i < 40; i++)
            {
                var c = b.GetPixel(b.Width * (i % 8 + 1) / 10, b.Height * (i / 8 + 1) / 7);
                if (c.R + c.G + c.B > 30) return false;
            }
            return true;
        }

        /// <summary>GameLoop'un yan araç çubuğunu ve siyah kenarları kırpar: oyun alanı 16:9 / 16:10 olur.</summary>
        static Bitmap CropToGame(Bitmap b)
        {
            int left = 0, right = b.Width - 1, top = 0, bottom = b.Height - 1;
            Func<int, bool> colDark = x => { int s = 0; for (int y = 0; y < b.Height; y += Math.Max(1, b.Height / 30)) { var c = b.GetPixel(x, y); s += c.R + c.G + c.B; } return s < 30 * 25; };
            Func<int, bool> rowDark = y => { int s = 0; for (int x = 0; x < b.Width; x += Math.Max(1, b.Width / 40)) { var c = b.GetPixel(x, y); s += c.R + c.G + c.B; } return s < 40 * 25; };
            while (left < b.Width / 4 && colDark(left)) left++;
            while (right > b.Width * 3 / 4 && colDark(right)) right--;
            while (top < b.Height / 4 && rowDark(top)) top++;
            while (bottom > b.Height * 3 / 4 && rowDark(bottom)) bottom--;
            var r = Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
            if (r.Width == b.Width && r.Height == b.Height) return b;
            return b.Clone(r, b.PixelFormat);
        }

        void DoMove(MapEntry en, double x, double y)
        {
            string apk = en.Mode.Item.ApkName; int mid = en.Mode.ModeId, idx = en.Index;
            selKey = en.Key;
            try { Ws.Mutate(en.DisplayName + " konumu → " + Fmt.Coord(x).Substring(0, 5) + ", " + Fmt.Coord(y).Substring(0, 5), d => Editor.Move(d, Editor.Find(d, apk, mid, idx), x, y)); }
            catch (Exception ex) { MessageDialog.Error(Main, "Taşınamadı", ex.Message); }
        }

        void DoAdd(double x, double y)
        {
            canvas.AddMode = false; canvas.Invalidate();
            var mode = Mode; if (mode == null) return;
            int code;
            string what = pendingAdd != null ? pendingAdd.Name : "Yeni tuş";
            using (var d = new KeyCaptureDialog("Yeni tuş", what + " için tuş", false, false))
            {
                if (pendingAdd != null && pendingAdd.DefaultCode != 0) { }
                if (d.ShowDialog(Main) != DialogResult.OK) return;
                code = d.Code;
            }
            if (!KeyCodes.IsWritableToGameLoop(code)) { MessageDialog.Info(Main, "Desteklenmiyor", KeyCodes.Name(code) + " GameLoop dosyasına yazılamaz."); return; }
            var mm = Catalog.Match(mode);
            var conf = ActionOps.FindConflicts(mode, mm, code, null);
            if (conf.Count > 0 && !MessageDialog.Confirm(Main, "Tuş çakışması", KeyCodes.Name(code) + " zaten kullanılıyor:\n" + string.Join("\n", conf.Select(c => "• " + c.With)) + "\n\nYine de eklensin mi?", "Ekle", "Vazgeç", DialogIcon.Warning)) return;
            string desc = InputDialog.Ask(Main, "Açıklama", "Bu tuş ne yapıyor? (GameLoop'ta açıklama olarak saklanır; sorun tespiti ve eşleştirme bunu kullanır)", pendingAdd != null ? EnglishHint(pendingAdd) : "");
            if (desc == null) return;
            string apk = mode.Item.ApkName; int mid = mode.ModeId;
            try
            {
                Ws.Mutate("Yeni tuş eklendi: " + KeyCodes.Name(code) + " (" + desc + ") — " + mode.DisplayName, dd => Editor.AddTap(dd, dd.FindItem(apk).FindMode(mid), code, x, y, desc));
                var nm = Ws.Item.FindMode(mid);
                if (nm != null) { selKey = nm.Entries.Last().Key; RefreshView(); }
                MessageDialog.Info(Main, "Eklendi", "Tuş " + mode.DisplayName + " moduna eklendi. GameLoop farklı bir çözünürlük modu kullanıyorsa o moda da ekleyin (mod seçiciden).");
            }
            catch (Exception ex) { MessageDialog.Error(Main, "Eklenemedi", ex.Message); }
            pendingAdd = null;
        }

        static string EnglishHint(GameAction a)
        {
            switch (a.Id)
            {
                case "walk": return "Walk";
                case "holster": return "Holster";
                case "adrenaline": return "Adrenaline";
                default: return a.Name;
            }
        }

        void DeleteEntry(MapEntry en)
        {
            if (en.Has("NoDelete") && en.Get("NoDelete") == "1")
            {
                MessageDialog.Info(Main, "Silinemez", "GameLoop bu girdiyi silinemez olarak işaretlemiş (NoDelete).");
                return;
            }
            if (!MessageDialog.Confirm(Main, "Tuşu sil", "\"" + en.DisplayName + "\" (" + string.Join(", ", en.KeySlots.Select(s => s.Code.HasValue ? KeyCodes.Name(s.Code.Value) : "?")) + ") bu moddan silinsin mi? Geri al ile geri getirilebilir.", "Sil", "Vazgeç", DialogIcon.Warning)) return;
            string apk = en.Mode.Item.ApkName; int mid = en.Mode.ModeId, idx = en.Index;
            selKey = null;
            try { Ws.Mutate("Tuş silindi: " + en.DisplayName + " — Mod " + mid, d => Editor.Delete(d, Editor.Find(d, apk, mid, idx))); }
            catch (Exception ex) { MessageDialog.Error(Main, "Silinemedi", ex.Message); }
        }

        void BuildProps()
        {
            props.SuspendLayout();
            foreach (Control c in props.Controls.Cast<Control>().ToList()) { props.Controls.Remove(c); c.Dispose(); }
            var card = new Card("Seçili kontrol") { Location = new Point(14, 0), Width = 306 };
            props.Controls.Add(card);
            var en = canvas.Selected;
            int y = 46;
            Func<Control, Control> add = c => { card.Controls.Add(c); return c; };
            if (en == null)
            {
                var l = Theme.Label("Bir kontrol seçmek için tuvalde üzerine tıklayın.\n\n• Sürükleyerek taşıyın\n• Ok tuşları: ince ayar (Shift ile büyük adım)\n• Delete: sil\n• \"Yeni tuş ekle\" ile ekrana yeni dokunma noktası ekleyin\n\nKonumlar ekranın oranı olarak saklanır; GameLoop'un çözünürlüğü değişse de kaymaz.", Theme.Body, Theme.Muted);
                Theme.Wrap(l, 270); l.Location = new Point(16, y); add(l);
                card.Height = l.Bottom + 20;
                props.ResumeLayout();
                return;
            }
            GameAction owner = null;
            if (canvas.Match != null) canvas.Match.Owner.TryGetValue(en, out owner);
            var title = Theme.Label(owner != null ? owner.Name : en.DisplayName, Theme.H3); Theme.Wrap(title, 270); title.Location = new Point(16, y); add(title);
            y = title.Bottom + 4;
            var meta = Theme.Label("Dosyadaki açıklama: " + (string.IsNullOrEmpty(en.Description) ? "(boş)" : en.Description) + "\nTür: " + (en.Type.Length > 0 ? en.Type : "Dokunma (KeyMapping)") + "  ·  #" + en.Index, Theme.Small, Theme.Muted);
            Theme.Wrap(meta, 270); meta.Location = new Point(16, y); add(meta); y = meta.Bottom + 12;

            // tuşlar
            var slots = en.KeySlots;
            if (slots.Count > 0)
            {
                var lk = Theme.Label("Tuşlar", Theme.Small, Theme.Muted); lk.Location = new Point(16, y); add(lk); y += 18;
                int x = 16;
                foreach (var s in slots)
                {
                    var slot = s;
                    var chip = new KeyChip(s.Code.HasValue ? KeyCodes.Name(s.Code.Value) : "—", slots.Count > 1 ? s.Label : null) { Location = new Point(x, y) };
                    chip.Click += (o, e) => Main.AssignSlot(en, slot);
                    if (x + chip.Width > 290) { x = 16; y += chip.Height + 6; chip.Location = new Point(x, y); }
                    add(chip); x += chip.Width + 6;
                }
                y += (slots.Count > 1 ? 42 : 30) + 12;
            }
            else
            {
                var lk = Theme.Label("Bu kontrol fareye sabittir; tuş kodu yoktur.", Theme.Small, Theme.Muted); lk.Location = new Point(16, y); add(lk); y += 26;
            }

            // açıklama
            var ld = Theme.Label("Açıklama", Theme.Small, Theme.Muted); ld.Location = new Point(16, y); add(ld); y += 18;
            var desc = new TextBox { Text = en.Description, Location = new Point(16, y), Width = 200 }; Theme.StyleInput(desc); add(desc);
            var saveDesc = new FlatButton("Kaydet") { Height = 28, Location = new Point(222, y - 1) }; add(saveDesc);
            saveDesc.Click += (s, e) =>
            {
                string apk = en.Mode.Item.ApkName; int mid = en.Mode.ModeId, idx = en.Index; string v = desc.Text;
                Ws.Mutate("Açıklama değişti: " + v, d => Editor.SetDescription(d, Editor.Find(d, apk, mid, idx), v));
            };
            y += 38;

            // konum
            var lp = Theme.Label("Konum (ekran oranı 0–1)", Theme.Small, Theme.Muted); lp.Location = new Point(16, y); add(lp); y += 18;
            var nx = new NumericUpDown { DecimalPlaces = 4, Increment = 0.001m, Minimum = 0, Maximum = 1, Value = (decimal)Math.Max(0, Math.Min(1, en.X)), Location = new Point(16, y), Width = 90 };
            var ny = new NumericUpDown { DecimalPlaces = 4, Increment = 0.001m, Minimum = 0, Maximum = 1, Value = (decimal)Math.Max(0, Math.Min(1, en.Y)), Location = new Point(112, y), Width = 90 };
            Theme.StyleInput(nx); Theme.StyleInput(ny); add(nx); add(ny);
            var setPos = new FlatButton("Uygula") { Height = 28, Location = new Point(208, y - 1) }; add(setPos);
            setPos.Click += (s, e) => DoMove(en, (double)nx.Value, (double)ny.Value);
            y += 40;

            // boyut
            if (Editor.HasSize(en))
            {
                var ls = Theme.Label("Boyut (joystick / alan yarıçapı)", Theme.Small, Theme.Muted); ls.Location = new Point(16, y); add(ls); y += 18;
                bool mr = !en.Has("Offset") && en.Has("MoveRange");
                double scale = mr ? 1.0 : 1000.0;
                double cur = mr ? (en.GetDouble("MoveRange") ?? 50) : (en.GetDouble("Offset") ?? 0.07);
                var tb = new TrackBar { Minimum = 5, Maximum = 300, TickStyle = TickStyle.None, Value = Math.Max(5, Math.Min(300, (int)Math.Round(cur * scale))), Location = new Point(10, y), Width = 210, BackColor = Theme.Panel };
                string fmt = mr ? "0" : "0.000";
                var val = Theme.Label(cur.ToString(fmt), Theme.Bold); val.Location = new Point(226, y + 4); add(tb); add(val);
                tb.Scroll += (s, e) => val.Text = (tb.Value / scale).ToString(fmt);
                tb.MouseUp += (s, e) =>
                {
                    double v = tb.Value / scale;
                    if (Math.Abs(v - cur) < 1e-6) return;
                    string apk = en.Mode.Item.ApkName; int mid = en.Mode.ModeId, idx = en.Index;
                    Ws.Mutate(en.DisplayName + " boyutu → " + v.ToString("0.000"), d => Editor.SetSize(d, Editor.Find(d, apk, mid, idx), v));
                };
                y += 36;
                var note = Theme.Label("GameLoop'ta dokunma tuşlarının boyutu yoktur (tek nokta). Yalnızca joystick ve serbest bakış gibi alanlı kontrollerde \"Offset\" ayarlanabilir.", Theme.Small, Theme.Dim);
                Theme.Wrap(note, 270); note.Location = new Point(16, y); add(note); y = note.Bottom + 10;
            }
            else
            {
                var note = Theme.Label("Boyut: bu kontrol GameLoop'ta tek bir dokunma noktasıdır; boyut ayarı yoktur.", Theme.Small, Theme.Dim);
                Theme.Wrap(note, 270); note.Location = new Point(16, y); add(note); y = note.Bottom + 10;
            }

            // bağlamlar
            var ctx = en.SwitchDescriptions.Distinct().Take(10).ToList();
            if (ctx.Count > 0)
            {
                var lc = Theme.Label("Bağlama göre yaptığı işler", Theme.Small, Theme.Muted); lc.Location = new Point(16, y); add(lc); y += 18;
                var cl = Theme.Label("• " + string.Join("\n• ", ctx), Theme.Small, Theme.Text); Theme.Wrap(cl, 270); cl.Location = new Point(16, y); add(cl); y = cl.Bottom + 12;
            }

            var del = new FlatButton("Bu tuşu sil", ButtonKind.Danger, Theme.Icon('', "✕")) { Location = new Point(16, y) };
            del.Click += (s, e) => DeleteEntry(en);
            add(del); y = del.Bottom + 16;
            card.Height = y;
            props.ResumeLayout();
        }
    }
}
