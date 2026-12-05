using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KeyLoop.UI
{
    public static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(10, 12, 15);
        public static readonly Color Side = Color.FromArgb(14, 16, 20);
        public static readonly Color Panel = Color.FromArgb(20, 23, 28);
        public static readonly Color Panel2 = Color.FromArgb(27, 31, 38);
        public static readonly Color Panel3 = Color.FromArgb(35, 40, 49);
        public static readonly Color Border = Color.FromArgb(40, 46, 56);
        public static readonly Color Text = Color.FromArgb(230, 234, 240);
        public static readonly Color Muted = Color.FromArgb(138, 148, 163);
        public static readonly Color Dim = Color.FromArgb(90, 98, 112);
        public static readonly Color Accent = Color.FromArgb(30, 167, 255);
        public static readonly Color Accent2 = Color.FromArgb(25, 211, 197);
        public static readonly Color Danger = Color.FromArgb(255, 77, 94);
        public static readonly Color Warn = Color.FromArgb(255, 176, 32);
        public static readonly Color Ok = Color.FromArgb(43, 214, 123);

        public static readonly string FontName = PickFont("Segoe UI Variable Text", "Segoe UI", "DejaVu Sans") ?? SystemFonts.DefaultFont.Name;
        public static readonly string IconFontName = PickFont("Segoe Fluent Icons", "Segoe MDL2 Assets");
        public static bool HasIconFont { get { return IconFontName != null; } }

        public static Font F(float size, FontStyle st = FontStyle.Regular) { return new Font(FontName, size, st, GraphicsUnit.Point); }
        public static readonly Font Body = F(9.5f);
        public static readonly Font Small = F(8.5f);
        public static readonly Font Bold = F(9.5f, FontStyle.Bold);
        public static readonly Font H1 = F(17f, FontStyle.Bold);
        public static readonly Font H2 = F(12f, FontStyle.Bold);
        public static readonly Font H3 = F(10.5f, FontStyle.Bold);
        public static readonly Font Mono = new Font(PickFont("Cascadia Mono", "Consolas", "DejaVu Sans Mono") ?? FontFamily.GenericMonospace.Name, 9f);

        static string PickFont(params string[] names)
        {
            try
            {
                using (var fc = new InstalledFontCollection())
                {
                    var all = fc.Families.Select(f => f.Name).ToList();
                    foreach (var n in names) if (all.Contains(n)) return n;
                }
            }
            catch { }
            return null;
        }

        public static Font IconFont(float size) { return HasIconFont ? new Font(IconFontName, size) : F(size * 0.9f, FontStyle.Bold); }

        /// <summary>Simge: Windows'ta Segoe MDL2/Fluent glifi, yoksa basit karakter.</summary>
        public static string Icon(char glyph, string fallback) { return HasIconFont ? glyph.ToString() : fallback; }

        public static Color Blend(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        public static void Style(Control c)
        {
            c.BackColor = Panel; c.ForeColor = Text; c.Font = Body;
        }

        public static void StyleInput(Control c)
        {
            c.BackColor = Panel2; c.ForeColor = Text; c.Font = Body;
            var tb = c as TextBox; if (tb != null) tb.BorderStyle = BorderStyle.FixedSingle;
            var nu = c as NumericUpDown; if (nu != null) nu.BorderStyle = BorderStyle.FixedSingle;
        }

        public static void StyleGrid(DataGridView g)
        {
            g.BackgroundColor = Panel; g.BorderStyle = BorderStyle.None; g.GridColor = Border;
            g.EnableHeadersVisualStyles = false;
            g.ColumnHeadersDefaultCellStyle.BackColor = Panel2;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Muted;
            g.ColumnHeadersDefaultCellStyle.Font = Bold;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Panel2;
            g.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            g.ColumnHeadersHeight = 34;
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            g.DefaultCellStyle.BackColor = Panel; g.DefaultCellStyle.ForeColor = Text;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(24, 60, 90); g.DefaultCellStyle.SelectionForeColor = Text;
            g.DefaultCellStyle.Font = Body; g.DefaultCellStyle.Padding = new Padding(6, 0, 6, 0);
            g.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(23, 26, 32);
            g.RowHeadersVisible = false; g.AllowUserToAddRows = false; g.AllowUserToDeleteRows = false; g.AllowUserToResizeRows = false;
            g.SelectionMode = DataGridViewSelectionMode.FullRowSelect; g.MultiSelect = false; g.ReadOnly = true;
            g.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            g.RowTemplate.Height = 32;
            g.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        }

        public static void StyleCombo(ComboBox c)
        {
            c.DropDownStyle = ComboBoxStyle.DropDownList;
            c.FlatStyle = FlatStyle.Flat;
            c.BackColor = Panel2; c.ForeColor = Text; c.Font = Body;
            c.DrawMode = DrawMode.OwnerDrawFixed;
            c.ItemHeight = 22;
            c.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var b = new SolidBrush(sel ? Color.FromArgb(24, 60, 90) : Panel2)) e.Graphics.FillRectangle(b, e.Bounds);
                TextRenderer.DrawText(e.Graphics, c.GetItemText(c.Items[e.Index]), c.Font, new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 6, e.Bounds.Height), Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
        }

        public static void StyleCheck(CheckBox c)
        {
            c.ForeColor = Text; c.BackColor = Color.Transparent; c.Font = Body; c.FlatStyle = FlatStyle.Flat;
            c.FlatAppearance.BorderColor = Border; c.FlatAppearance.CheckedBackColor = Accent;
        }

        public static Label Label(string text, Font f = null, Color? color = null)
        {
            return new Label { Text = text, AutoSize = true, Font = f ?? Body, ForeColor = color ?? Text, BackColor = Color.Transparent, UseMnemonic = false };
        }

        /// <summary>Etiketi verilen genişlikte satır kaydırarak boyutlandırır.</summary>
        public static void Wrap(Label l, int width)
        {
            l.AutoSize = false;
            l.Width = Math.Max(50, width);
            l.Height = TextRenderer.MeasureText(l.Text ?? "", l.Font, new Size(l.Width, 100000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height + 4;
        }

        // ---- Windows 10/11 koyu başlık çubuğu
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        public static void DarkTitle(Form f)
        {
            if (!Core.KeyCodes.IsWindows()) return;
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
                int corner = 2; DwmSetWindowAttribute(f.Handle, 33, ref corner, 4);
            }
            catch { }
        }
    }

    /// <summary>Hafif animasyon motoru (tek zamanlayıcı).</summary>
    public static class Anim
    {
        static readonly Timer timer = new Timer { Interval = 15 };
        static event Action Tick;
        static Anim() { timer.Tick += (s, e) => { var t = Tick; if (t != null) t(); }; }
        public static void Add(Action a) { Tick += a; timer.Enabled = true; }
        public static void Remove(Action a) { Tick -= a; if (Tick == null) timer.Enabled = false; }
    }

    public enum ButtonKind { Primary, Secondary, Ghost, Danger, Accent2 }

    public class FlatButton : Control
    {
        public ButtonKind Kind = ButtonKind.Secondary;
        public string Glyph;          // simge
        double hover, press; bool over, down; Action anim;
        public float Radius = 8;
        public bool Pulse;            // dikkat çekme (ör. uygulanmamış değişiklik)
        double pulsePhase;

        public FlatButton(string text, ButtonKind kind = ButtonKind.Secondary, string glyph = null)
        {
            Text = text; Kind = kind; Glyph = glyph;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            Font = Theme.Bold; Cursor = Cursors.Hand; Height = 36;
            BackColor = Color.Transparent;
            AutoSizeToText();
            anim = () =>
            {
                double th = over && Enabled ? 1 : 0, tp = down ? 1 : 0;
                bool changed = false;
                if (Math.Abs(hover - th) > 0.01) { hover += (th - hover) * 0.25; changed = true; } else if (hover != th) { hover = th; changed = true; }
                if (Math.Abs(press - tp) > 0.01) { press += (tp - press) * 0.35; changed = true; } else if (press != tp) { press = tp; changed = true; }
                if (Pulse && Enabled) { pulsePhase += 0.06; changed = true; }
                if (changed && IsHandleCreated && Visible) Invalidate();
            };
            Anim.Add(anim);
        }

        public void AutoSizeToText()
        {
            using (var g = CreateGraphics())
            {
                var sz = TextRenderer.MeasureText(g, Text ?? "", Font);
                Width = sz.Width + 30 + (Glyph != null ? 22 : 0);
            }
        }

        protected override void Dispose(bool disposing) { Anim.Remove(anim); base.Dispose(disposing); }
        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; down = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) down = true; base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            Color bg, fg, border;
            switch (Kind)
            {
                case ButtonKind.Primary: bg = Theme.Accent; fg = Color.White; border = Theme.Accent; break;
                case ButtonKind.Accent2: bg = Theme.Accent2; fg = Color.FromArgb(5, 20, 20); border = Theme.Accent2; break;
                case ButtonKind.Danger: bg = Color.FromArgb(60, 255, 77, 94); fg = Theme.Danger; border = Color.FromArgb(120, 255, 77, 94); break;
                case ButtonKind.Ghost: bg = Color.FromArgb(0, Theme.Panel2); fg = Theme.Text; border = Color.FromArgb(0, Theme.Border); break;
                default: bg = Theme.Panel2; fg = Theme.Text; border = Theme.Border; break;
            }
            if (!Enabled) { bg = Theme.Blend(bg, Theme.Panel, 0.65); fg = Theme.Dim; border = Theme.Blend(border, Theme.Panel, 0.6); }
            else
            {
                bg = Kind == ButtonKind.Ghost ? Theme.Blend(Color.FromArgb(0, Theme.Panel3), Theme.Panel3, hover) : Theme.Blend(bg, Color.White, hover * 0.12);
                bg = Theme.Blend(bg, Color.Black, press * 0.18);
            }
            var r = new RectangleF(0.5f, 0.5f + (float)press, Width - 1.5f, Height - 1.5f - (float)press);
            if (Pulse && Enabled)
            {
                float glow = (float)(0.5 + 0.5 * Math.Sin(pulsePhase));
                using (var p = Theme.Round(new RectangleF(r.X, r.Y, r.Width, r.Height), Radius))
                using (var pen = new Pen(Color.FromArgb((int)(60 + 140 * glow), Theme.Accent2), 2f)) g.DrawPath(pen, p);
                r.Inflate(-2, -2);
            }
            using (var p = Theme.Round(r, Radius))
            {
                if (Kind == ButtonKind.Primary && Enabled)
                    using (var lb = new LinearGradientBrush(r, Theme.Blend(Theme.Accent, Color.White, hover * 0.12), Theme.Blend(Theme.Accent2, Color.White, hover * 0.1), LinearGradientMode.Horizontal)) g.FillPath(lb, p);
                else using (var b = new SolidBrush(bg)) g.FillPath(b, p);
                if (border.A > 0) using (var pen = new Pen(border)) g.DrawPath(pen, p);
            }
            var tr = Rectangle.Round(r);
            if (Glyph != null)
            {
                using (var gf = Theme.IconFont(10.5f))
                {
                    var tw = TextRenderer.MeasureText(Text ?? "", Font).Width;
                    int total = tw + 20;
                    int x0 = (Width - total) / 2;
                    TextRenderer.DrawText(g, Glyph, gf, new Rectangle(x0, tr.Y, 18, tr.Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, Text, Font, new Rectangle(x0 + 20, tr.Y, tw + 4, tr.Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix);
                }
            }
            else TextRenderer.DrawText(g, Text, Font, tr, fg, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Kenar çubuğu menü öğesi.</summary>
    public class NavButton : Control
    {
        public string Glyph; public bool Selected; public int Badge; public Color BadgeColor = Theme.Danger;
        double hover, sel; bool over; Action anim;

        public NavButton(string text, string glyph)
        {
            Text = text; Glyph = glyph; Height = 44; Cursor = Cursors.Hand; Font = Theme.F(10f);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Side;
            anim = () =>
            {
                double th = over ? 1 : 0, ts = Selected ? 1 : 0; bool ch = false;
                if (Math.Abs(hover - th) > 0.01) { hover += (th - hover) * 0.25; ch = true; } else if (hover != th) { hover = th; ch = true; }
                if (Math.Abs(sel - ts) > 0.01) { sel += (ts - sel) * 0.2; ch = true; } else if (sel != ts) { sel = ts; ch = true; }
                if (ch && IsHandleCreated && Visible) Invalidate();
            };
            Anim.Add(anim);
        }
        protected override void Dispose(bool d) { Anim.Remove(anim); base.Dispose(d); }
        protected override void OnMouseEnter(EventArgs e) { over = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            g.Clear(Theme.Side);
            var r = new RectangleF(10, 3, Width - 20, Height - 6);
            var bg = Theme.Blend(Theme.Side, Theme.Panel2, Math.Max(hover * 0.7, sel));
            using (var p = Theme.Round(r, 8)) using (var b = new SolidBrush(bg)) g.FillPath(b, p);
            if (sel > 0.01)
            {
                float h = (float)(18 * sel);
                using (var b = new LinearGradientBrush(new RectangleF(10, Height / 2f - 10, 4, 20), Theme.Accent, Theme.Accent2, LinearGradientMode.Vertical))
                using (var p = Theme.Round(new RectangleF(10, Height / 2f - h / 2, 4, Math.Max(1, h)), 2)) g.FillPath(b, p);
            }
            var fg = Theme.Blend(Theme.Muted, Theme.Text, Math.Max(hover, sel));
            var gc = Theme.Blend(Theme.Muted, Theme.Accent2, sel);
            using (var gf = Theme.IconFont(12f))
                TextRenderer.DrawText(g, Glyph, gf, new Rectangle(22, 0, 26, Height), gc, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, Text, Selected ? Theme.F(10f, FontStyle.Bold) : Font, new Rectangle(54, 0, Width - 90, Height), fg, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Badge > 0)
            {
                string s = Badge > 99 ? "99+" : Badge.ToString();
                var sz = TextRenderer.MeasureText(s, Theme.Small);
                var br = new RectangleF(Width - 22 - sz.Width, Height / 2f - 9, sz.Width + 8, 18);
                using (var p = Theme.Round(br, 9)) using (var b = new SolidBrush(BadgeColor)) g.FillPath(b, p);
                TextRenderer.DrawText(g, s, Theme.Small, Rectangle.Round(br), Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
            }
        }
    }

    /// <summary>Yuvarlatılmış kart paneli.</summary>
    public class Card : Panel
    {
        public string Title; public Color? Stripe;
        public Card(string title = null)
        {
            Title = title;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
            Padding = new Padding(16, title == null ? 14 : 44, 16, 14);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(r, 12))
            {
                using (var b = new SolidBrush(Theme.Panel)) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, p);
            }
            if (Stripe.HasValue)
                using (var p = Theme.Round(new RectangleF(0.5f, 10, 4, Height - 20), 2)) using (var b = new SolidBrush(Stripe.Value)) g.FillPath(b, p);
            if (Title != null)
                TextRenderer.DrawText(g, Title, Theme.H3, new Point(16, 14), Theme.Text, TextFormatFlags.NoPrefix);
        }
        protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
    }

    /// <summary>Durum noktası + metin.</summary>
    public class StatusPill : Control
    {
        public Color Dot = Theme.Dim; double phase; Action anim; public bool Blink;
        public StatusPill()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 24; Font = Theme.Small; ForeColor = Theme.Muted; BackColor = Theme.Side;
            anim = () => { if (Blink && IsHandleCreated && Visible) { phase += 0.08; Invalidate(); } };
            Anim.Add(anim);
        }
        protected override void Dispose(bool d) { Anim.Remove(anim); base.Dispose(d); }
        public void Set(string text, Color dot, bool blink = false)
        {
            Text = text; Dot = dot; Blink = blink;
            using (var g = CreateGraphics()) Width = TextRenderer.MeasureText(g, text, Font).Width + 26;
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g); g.Clear(BackColor);
            float a = Blink ? (float)(0.55 + 0.45 * Math.Sin(phase)) : 1f;
            using (var b = new SolidBrush(Color.FromArgb((int)(60 * a), Dot))) g.FillEllipse(b, 3, Height / 2f - 7, 14, 14);
            using (var b = new SolidBrush(Color.FromArgb((int)(255 * a), Dot))) g.FillEllipse(b, 6, Height / 2f - 4, 8, 8);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(20, 0, Width - 20, Height), ForeColor, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Animasyonlu aç/kapa anahtarı.</summary>
    public class ToggleSwitch : Control
    {
        bool on; double pos; Action anim;
        public event EventHandler CheckedChanged;
        public bool Checked { get { return on; } set { if (on == value) return; on = value; var h = CheckedChanged; if (h != null) h(this, EventArgs.Empty); Invalidate(); } }
        public ToggleSwitch(string text)
        {
            Text = text; Font = Theme.Body; ForeColor = Theme.Text; Cursor = Cursors.Hand; Height = 28;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel;
            using (var g = CreateGraphics()) Width = TextRenderer.MeasureText(g, text, Font).Width + 60;
            anim = () => { double t = on ? 1 : 0; if (Math.Abs(pos - t) > 0.01) { pos += (t - pos) * 0.25; if (IsHandleCreated) Invalidate(); } else if (pos != t) { pos = t; if (IsHandleCreated) Invalidate(); } };
            Anim.Add(anim);
        }
        protected override void Dispose(bool d) { Anim.Remove(anim); base.Dispose(d); }
        protected override void OnClick(EventArgs e) { if (Enabled) Checked = !Checked; base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g); g.Clear(BackColor);
            var tr = new RectangleF(1, Height / 2f - 10, 40, 20);
            using (var p = Theme.Round(tr, 10))
            {
                using (var b = new SolidBrush(Theme.Blend(Theme.Panel3, Theme.Accent2, pos))) g.FillPath(b, p);
                using (var pen = new Pen(Theme.Blend(Theme.Border, Theme.Accent2, pos))) g.DrawPath(pen, p);
            }
            float kx = (float)(4 + pos * 20);
            using (var b = new SolidBrush(Enabled ? Color.White : Theme.Muted)) g.FillEllipse(b, kx, Height / 2f - 7, 14, 14);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(50, 0, Width - 50, Height), Enabled ? ForeColor : Theme.Dim, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Tıklanabilir tuş "çipi".</summary>
    public class KeyChip : Control
    {
        public string Caption;          // üst küçük etiket (ör. "İleri")
        public bool Clickable = true; public Color Accent = Theme.Accent2; public bool Warning; public bool Muted;
        bool over;
        public KeyChip(string text, string caption = null)
        {
            Text = text; Caption = caption; Font = Theme.Bold;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = caption == null ? 30 : 42;
            using (var g = CreateGraphics())
            {
                int w = TextRenderer.MeasureText(g, text, Font).Width + 24;
                if (caption != null) w = Math.Max(w, TextRenderer.MeasureText(g, caption, Theme.Small).Width + 12);
                Width = Math.Max(44, w);
            }
        }
        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            int top = 0;
            if (Caption != null)
            {
                TextRenderer.DrawText(g, Caption, Theme.Small, new Rectangle(0, 0, Width, 13), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                top = 13;
            }
            var r = new RectangleF(0.5f, top + 0.5f, Width - 1.5f, Height - top - 1.5f);
            Color border = Warning ? Theme.Danger : (Muted ? Theme.Border : Theme.Blend(Theme.Border, Accent, over && Clickable ? 1 : 0.45));
            Color fill = Muted ? Theme.Panel2 : Theme.Blend(Theme.Panel3, Accent, over && Clickable ? 0.22 : 0.08);
            using (var p = Theme.Round(r, 7))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, p);
                using (var pen = new Pen(border, Warning ? 1.6f : 1f)) g.DrawPath(pen, p);
            }
            // klavye tuşu hissi: alt kenar
            using (var pen = new Pen(Color.FromArgb(70, 0, 0, 0), 2f)) g.DrawLine(pen, r.X + 6, r.Bottom - 1, r.Right - 6, r.Bottom - 1);
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), Muted ? Theme.Muted : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            if (Clickable) Cursor = Cursors.Hand;
        }
    }

    /// <summary>Küçük durum rozeti.</summary>
    public class Badge : Control
    {
        public Color Color;
        public Badge(string text, Color color)
        {
            Text = text; Color = color; Font = Theme.Small; Height = 22;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            using (var g = CreateGraphics()) Width = TextRenderer.MeasureText(g, text, Font).Width + 18;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (var p = Theme.Round(r, 11))
            {
                using (var b = new SolidBrush(Color.FromArgb(38, Color))) g.FillPath(b, p);
                using (var pen = new Pen(Color.FromArgb(110, Color))) g.DrawPath(pen, p);
            }
            TextRenderer.DrawText(g, Text, Font, Rectangle.Round(r), Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Kaydırılabilir koyu dikey liste (titremesiz).</summary>
    public class ScrollPanel : Panel
    {
        public ScrollPanel()
        {
            AutoScroll = true; BackColor = Theme.Bg;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }
    }
}
