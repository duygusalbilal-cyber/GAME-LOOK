using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace KeyLoop.Core
{
    [Flags]
    public enum Mods { None = 0, Ctrl = 1, Shift = 2, Alt = 4 }

    public sealed class RemapRule
    {
        public int From;        // VK kodu veya KeyCodes.Mouse*Internal
        public int Mods;        // Mods bayrakları (kombinasyon)
        public int To;          // GameLoop'un tanıdığı klavye tuşu (VK)
        public bool Enabled = true;
        public string Note;

        public string FromText
        {
            get
            {
                var m = (Mods)Mods;
                string p = "";
                if ((m & Core.Mods.Ctrl) != 0) p += "Ctrl + ";
                if ((m & Core.Mods.Shift) != 0) p += "Shift + ";
                if ((m & Core.Mods.Alt) != 0) p += "Alt + ";
                return p + KeyCodes.Name(From);
            }
        }
        public string ToText { get { return KeyCodes.Name(To); } }
    }

    /// <summary>
    /// Tuş Yönlendirici: GameLoop dosyasının desteklemediği girişleri (fare yan tuşları, orta tık,
    /// tekerlek, Ctrl+Q gibi kombinasyonlar) GameLoop'un tanıdığı tek bir klavye tuşuna 1'e 1 çevirir.
    /// Windows düşük seviyeli klavye/fare kancası kullanır. Makro (zamanlı tekrar, otomatik ateş, sekme
    /// kontrolü vb.) özellikle yoktur: her basış tek bir basışa, her bırakış tek bir bırakışa çevrilir.
    /// </summary>
    public sealed class Remapper : IDisposable
    {
        const int WH_KEYBOARD_LL = 13, WH_MOUSE_LL = 14;
        const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        const int WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_XBUTTONDOWN = 0x20B, WM_XBUTTONUP = 0x20C, WM_MOUSEWHEEL = 0x20A;
        const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 2, KEYEVENTF_SCANCODE = 8, KEYEVENTF_EXTENDEDKEY = 1;
        static readonly IntPtr Marker = new IntPtr(0x4B4C4F50); // "KLOP": kendi gönderdiğimiz olayları tanımak için

        delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)] struct KBDLLHOOKSTRUCT { public uint vkCode, scanCode, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Sequential)] struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
        [StructLayout(LayoutKind.Explicit)] struct InputUnion { [FieldOffset(0)] public MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; }
        [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public InputUnion u; }

        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, HookProc fn, IntPtr hMod, uint threadId);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        IntPtr kbHook = IntPtr.Zero, msHook = IntPtr.Zero;
        HookProc kbProc, msProc;
        readonly Dictionary<int, int> held = new Dictionary<int, int>(); // From → To (basılı tutulan)
        List<RemapRule> rules = new List<RemapRule>();
        public bool OnlyInGameLoop = true;
        public bool Active { get { return kbHook != IntPtr.Zero; } }
        public event Action<string> Event;        // test paneli için
        uint cachedPid; bool cachedIsGameLoop; DateTime cacheTime;

        public void SetRules(IEnumerable<RemapRule> r) { rules = r.Where(x => x.Enabled && x.To > 0 && x.To < 255).ToList(); }

        public void Start()
        {
            if (Active) return;
            if (!KeyCodes.IsWindows()) throw new PlatformNotSupportedException("Tuş Yönlendirici yalnızca Windows'ta çalışır.");
            kbProc = KbHook; msProc = MsHook;
            IntPtr mod = GetModuleHandle(null);
            kbHook = SetWindowsHookEx(WH_KEYBOARD_LL, kbProc, mod, 0);
            msHook = SetWindowsHookEx(WH_MOUSE_LL, msProc, mod, 0);
            if (kbHook == IntPtr.Zero || msHook == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                Stop();
                throw new InvalidOperationException("Windows giriş kancası kurulamadı (hata " + err + "). Güvenlik yazılımı engelliyor olabilir.");
            }
        }

        public void Stop()
        {
            if (kbHook != IntPtr.Zero) { UnhookWindowsHookEx(kbHook); kbHook = IntPtr.Zero; }
            if (msHook != IntPtr.Zero) { UnhookWindowsHookEx(msHook); msHook = IntPtr.Zero; }
            foreach (var to in held.Values.ToList()) Send(to, false);
            held.Clear();
        }

        public void Dispose() { Stop(); }

        bool TargetFocused()
        {
            if (!OnlyInGameLoop) return true;
            IntPtr fg = GetForegroundWindow();
            uint pid; GetWindowThreadProcessId(fg, out pid);
            if (pid == cachedPid && (DateTime.Now - cacheTime).TotalSeconds < 2) return cachedIsGameLoop;
            bool r = false;
            try
            {
                var name = Process.GetProcessById((int)pid).ProcessName;
                r = GameLoopEnv.EmulatorProcesses.Contains(name, StringComparer.OrdinalIgnoreCase);
            }
            catch { }
            cachedPid = pid; cachedIsGameLoop = r; cacheTime = DateTime.Now;
            return r;
        }

        Mods CurrentMods()
        {
            Mods m = Mods.None;
            if ((GetAsyncKeyState(0x11) & 0x8000) != 0) m |= Mods.Ctrl;
            if ((GetAsyncKeyState(0x10) & 0x8000) != 0) m |= Mods.Shift;
            if ((GetAsyncKeyState(0x12) & 0x8000) != 0) m |= Mods.Alt;
            return m;
        }

        RemapRule FindRule(int from, Mods mods)
        {
            // önce birebir kombinasyon, sonra değiştiricisiz kural
            return rules.FirstOrDefault(r => r.From == from && (Mods)r.Mods == mods && r.Mods != 0)
                ?? rules.FirstOrDefault(r => r.From == from && r.Mods == 0);
        }

        /// <returns>true: olay yutuldu</returns>
        bool Handle(int from, bool down, bool isWheel)
        {
            if (down)
            {
                if (!TargetFocused()) return false;
                var rule = FindRule(from, CurrentMods());
                if (rule == null) return false;
                if (isWheel)
                {
                    Send(rule.To, true); Send(rule.To, false);
                    Fire(rule.FromText + " → " + rule.ToText + " (tek dokunuş)");
                    return true;
                }
                if (held.ContainsKey(from)) return true; // tekrar eden basış: zaten basılı
                held[from] = rule.To;
                Send(rule.To, true);
                Fire(rule.FromText + " ↓ → " + rule.ToText + " ↓");
                return true;
            }
            else
            {
                int to;
                if (!held.TryGetValue(from, out to)) return false;
                held.Remove(from);
                Send(to, false);
                Fire(KeyCodes.Name(from) + " ↑ → " + KeyCodes.Name(to) + " ↑");
                return true;
            }
        }

        void Fire(string s) { var h = Event; if (h != null) { try { h(s); } catch { } } }

        IntPtr KbHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var k = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                if (k.dwExtraInfo != Marker)
                {
                    int msg = wParam.ToInt32();
                    bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
                    bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
                    int vk = KeyCodes.NormalizeForGameLoop((int)k.vkCode);
                    if ((down || up) && Handle(vk, down, false)) return new IntPtr(1);
                }
            }
            return CallNextHookEx(kbHook, nCode, wParam, lParam);
        }

        IntPtr MsHook(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                var m = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));
                if (m.dwExtraInfo != Marker)
                {
                    int msg = wParam.ToInt32();
                    int code = 0; bool down = false, wheel = false, relevant = true;
                    switch (msg)
                    {
                        case WM_MBUTTONDOWN: code = KeyCodes.MouseMiddleInternal; down = true; break;
                        case WM_MBUTTONUP: code = KeyCodes.MouseMiddleInternal; break;
                        case WM_XBUTTONDOWN: code = ((m.mouseData >> 16) & 0xFFFF) == 1 ? KeyCodes.MouseX1Internal : KeyCodes.MouseX2Internal; down = true; break;
                        case WM_XBUTTONUP: code = ((m.mouseData >> 16) & 0xFFFF) == 1 ? KeyCodes.MouseX1Internal : KeyCodes.MouseX2Internal; break;
                        case WM_MOUSEWHEEL:
                            short delta = (short)((m.mouseData >> 16) & 0xFFFF);
                            code = delta > 0 ? KeyCodes.WheelUpInternal : KeyCodes.WheelDownInternal; down = true; wheel = true; break;
                        default: relevant = false; break;
                    }
                    if (relevant && Handle(code, down, wheel)) return new IntPtr(1);
                }
            }
            return CallNextHookEx(msHook, nCode, wParam, lParam);
        }

        static bool IsExtended(int vk)
        {
            return (vk >= 33 && vk <= 46) || vk == 0x6F || vk == 0x90 || vk == 163 || vk == 165;
        }

        void Send(int vk, bool down)
        {
            // Oyunlar çoğunlukla tarama kodunu okur; bu nedenle tarama kodu ile gönderilir.
            uint scan = MapVirtualKey((uint)vk, 0);
            var inp = new INPUT { type = INPUT_KEYBOARD };
            inp.u.ki = new KEYBDINPUT
            {
                wVk = 0, wScan = (ushort)scan,
                dwFlags = KEYEVENTF_SCANCODE | (down ? 0 : KEYEVENTF_KEYUP) | (IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0),
                dwExtraInfo = Marker
            };
            if (scan == 0) { inp.u.ki.wVk = (ushort)vk; inp.u.ki.dwFlags &= ~KEYEVENTF_SCANCODE; }
            SendInput(1, new[] { inp }, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
