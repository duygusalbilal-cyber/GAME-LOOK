using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace KeyLoop.Core
{
    /// <summary>
    /// GameLoop tuş kodları. GameLoop'un TVM_*.xml dosyası tuşları Windows sanal tuş (VK) kodlarıyla
    /// saklar (W=87, Space=32, Tab=9, Shift=16, Ctrl=17, Alt=18, ~=192 ...).
    /// Fare: dosyalarda doğrulanmış tek fare kodu sağ tıktır (-2).
    /// Diğer fare tuşları (orta, yan tuşlar) için GameLoop'un dosya kodu doğrulanamadığından
    /// bunlar dosyaya yazılmaz; yalnızca Tuş Yönlendirici üzerinden bir klavye tuşuna yönlendirilebilir.
    /// </summary>
    public static class KeyCodes
    {
        public const int MouseRight = -2;          // GameLoop dosyasında doğrulandı
        // Yalnızca uygulama içi (Tuş Yönlendirici) kodları — GameLoop dosyasına asla yazılmaz.
        public const int MouseLeftInternal = 1001;
        public const int MouseMiddleInternal = 1003;
        public const int MouseX1Internal = 1004;
        public const int MouseX2Internal = 1005;
        public const int WheelUpInternal = 1006;
        public const int WheelDownInternal = 1007;

        static readonly Dictionary<int, string> names = new Dictionary<int, string>();
        static readonly Dictionary<string, int> byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        static KeyCodes()
        {
            for (int c = 'A'; c <= 'Z'; c++) Add(c, ((char)c).ToString());
            for (int c = '0'; c <= '9'; c++) Add(c, ((char)c).ToString());
            for (int i = 1; i <= 24; i++) Add(0x6F + i, "F" + i);
            for (int i = 0; i <= 9; i++) Add(0x60 + i, "Num " + i);
            Add(0x6A, "Num *"); Add(0x6B, "Num +"); Add(0x6D, "Num -"); Add(0x6E, "Num ."); Add(0x6F, "Num /");
            Add(8, "Backspace"); Add(9, "Tab"); Add(13, "Enter"); Add(16, "Shift"); Add(17, "Ctrl"); Add(18, "Alt");
            Add(19, "Pause"); Add(20, "Caps Lock"); Add(27, "Esc"); Add(32, "Space");
            Add(33, "Page Up"); Add(34, "Page Down"); Add(35, "End"); Add(36, "Home");
            Add(37, "Sol Ok"); Add(38, "Yukarı Ok"); Add(39, "Sağ Ok"); Add(40, "Aşağı Ok");
            Add(45, "Insert"); Add(46, "Delete"); Add(144, "Num Lock"); Add(145, "Scroll Lock");
            Add(160, "Sol Shift"); Add(161, "Sağ Shift"); Add(162, "Sol Ctrl"); Add(163, "Sağ Ctrl"); Add(164, "Sol Alt"); Add(165, "Sağ Alt");
            Add(186, ";"); Add(187, "="); Add(188, ","); Add(189, "-"); Add(190, "."); Add(191, "/");
            Add(192, "~"); Add(219, "["); Add(220, "\\"); Add(221, "]"); Add(222, "'"); Add(226, "<");
            Add(MouseRight, "Sağ Tık");
            Add(MouseLeftInternal, "Sol Tık");
            Add(MouseMiddleInternal, "Orta Tık");
            Add(MouseX1Internal, "Fare Yan 1");
            Add(MouseX2Internal, "Fare Yan 2");
            Add(WheelUpInternal, "Tekerlek Yukarı");
            Add(WheelDownInternal, "Tekerlek Aşağı");
        }

        static void Add(int code, string name)
        {
            names[code] = name;
            if (!byName.ContainsKey(name)) byName[name] = code;
        }

        /// <summary>GameLoop dosyasına yazılabilir (doğrulanmış) bir kod mu?</summary>
        public static bool IsWritableToGameLoop(int code)
        {
            if (code == MouseRight) return true;
            if (code <= 0 || code > 254) return false;
            if (code == 91 || code == 92 || code == 93) return false; // Windows / menü tuşları — sistem tarafından yakalanır
            return names.ContainsKey(code);
        }

        public static bool IsKnown(int code) { return names.ContainsKey(code); }

        public static bool IsInternalMouse(int code) { return code >= 1001 && code <= 1007; }

        /// <summary>Sol/sağ ayrımlı değiştirici tuşları GameLoop'un kullandığı genel koda çevirir.</summary>
        public static int NormalizeForGameLoop(int vk)
        {
            switch (vk)
            {
                case 160: case 161: return 16;
                case 162: case 163: return 17;
                case 164: case 165: return 18;
                default: return vk;
            }
        }

        public static string Name(int code)
        {
            if (code == 0) return "—";
            string local = LocalName(code);
            if (local != null) return local;
            string n;
            if (names.TryGetValue(code, out n)) return n;
            return "Kod " + code;
        }

        public static string NameOrNull(int code)
        {
            string n;
            return names.TryGetValue(code, out n) ? n : null;
        }

        public static int? Parse(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            int code;
            if (byName.TryGetValue(s.Trim(), out code)) return code;
            if (int.TryParse(s.Trim(), out code)) return code;
            return null;
        }

        /// <summary>Tuş kodunun GameLoop'ta tuş etiketi olarak kullanılan kısa adı (ItemName).</summary>
        public static string ItemLabel(int code)
        {
            switch (code)
            {
                case MouseRight: return "Right Click";
                case 9: return "Tab"; case 13: return "Enter"; case 16: return "Shift"; case 17: return "Ctrl";
                case 18: return "Alt"; case 20: return "Caps Lock"; case 27: return "Esc"; case 32: return "Space";
                case 37: return "Left"; case 38: return "Up"; case 39: return "Right"; case 40: return "Down";
            }
            string n = NameOrNull(code);
            if (n == null) return "Key " + code;
            if (n.StartsWith("Num ")) return "Num" + n.Substring(4);
            return n;
        }

        // ---- Windows'ta yerel klavye düzenine göre tuş adı (Türkçe Q klavyede doğru etiket) ----
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint uCode, uint uMapType);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetKeyNameText(int lParam, StringBuilder lpString, int nSize);
        static bool localFailed = !IsWindows();
        static readonly Dictionary<int, string> localCache = new Dictionary<int, string>();

        public static bool IsWindows()
        {
            return Environment.OSVersion.Platform == PlatformID.Win32NT;
        }

        static string LocalName(int code)
        {
            // Yalnızca noktalama (OEM) tuşları için: harf/rakam/özel tuşlar sabit adlarla gösterilir.
            if (localFailed || !(code >= 186 && code <= 226)) return null;
            string cached;
            if (localCache.TryGetValue(code, out cached)) return cached;
            try
            {
                uint scan = MapVirtualKey((uint)code, 0);
                if (scan == 0) { localCache[code] = null; return null; }
                var sb = new StringBuilder(64);
                int len = GetKeyNameText((int)(scan << 16), sb, 64);
                string r = len > 0 ? sb.ToString() : null;
                if (r != null && r.Length == 1) r = r.ToUpperInvariant();
                localCache[code] = r;
                return r;
            }
            catch { localFailed = true; return null; }
        }

        /// <summary>Çatışma önerileri için sık kullanılan, genelde boş kalan tuşlar.</summary>
        public static readonly int[] SpareKeys = {
            'J','K','L','U','O','P','N','I','Y','T','X','B','G','H',
            0x75,0x76,0x77,0x78, // F6-F9
            219,221,186,222,188,190
        };
    }
}
