using System;
using System.Collections.Generic;
using System.Linq;

namespace KeyLoop.Core
{
    public sealed class SlotChange
    {
        public string Apk; public int ModeId; public int Index; public string SlotId; public int NewCode; public int? OldCode; public string What; public string SetDescription;
        public override string ToString()
        {
            return What + ": " + (OldCode.HasValue ? KeyCodes.Name(OldCode.Value) : "—") + " → " + KeyCodes.Name(NewCode) + " (Mod " + ModeId + ")";
        }
    }

    public sealed class Conflict
    {
        public KeyMapMode Mode; public int Code; public string With; public MapEntry Entry;
        public override string ToString() { return KeyCodes.Name(Code) + " zaten \"" + With + "\" için kullanılıyor (" + Mode.DisplayName + ")"; }
    }

    /// <summary>Kontrol (eylem) düzeyinde tuş atama: önce bir plan çıkarılır, sonra tek seferde uygulanır.
    /// Böylece takas gibi çok adımlı değişikliklerde ara durumlar eşleştirmeyi bozmaz.</summary>
    public static class ActionOps
    {
        /// <summary>Single/MouseLock: slotIndex yok sayılır. Direction/Drive: 0=ileri 1=geri 2=sol 3=sağ.</summary>
        public static List<SlotChange> Plan(KeyMapMode mode, ModeMatch mm, GameAction a, int slotIndex, int newCode, List<string> notFound)
        {
            var r = new List<SlotChange>();
            var am = mm.Get(a.Id);
            if (am == null || am.Entries.Count == 0)
            {
                if (notFound != null) notFound.Add(a.Name + " — " + mode.DisplayName);
                return r;
            }
            string apk = mode.Item.ApkName;
            switch (a.Kind)
            {
                case ActionKind.Single:
                    {
                        var old = am.Code;
                        foreach (var e in am.Entries)
                        {
                            var s = e.KeySlots.FirstOrDefault(x => x.Attr == "AsciiCode");
                            if (s == null) continue;
                            if (e != am.Primary && s.Code != old) continue; // farklı tuşlu ek girdi (ör. Çanta için I) korunur
                            if (s.Code == newCode) continue;
                            string desc = am.Confidence == MatchConfidence.Guess && (e.Has("Remark") ? string.IsNullOrWhiteSpace(e.Get("Remark")) : string.IsNullOrWhiteSpace(e.Description)) ? Catalog.Canonical(a.Id) : null;
                            r.Add(new SlotChange { Apk = apk, ModeId = mode.ModeId, Index = e.Index, SlotId = s.Id, NewCode = newCode, OldCode = s.Code, What = a.Name, SetDescription = desc });
                        }
                        break;
                    }
                case ActionKind.Direction:
                case ActionKind.Drive:
                    {
                        var slots = am.DirectionSlots;
                        if (slotIndex < 0 || slotIndex >= slots.Count) break;
                        var s = slots[slotIndex];
                        if (s.Code != newCode)
                            r.Add(new SlotChange { Apk = apk, ModeId = mode.ModeId, Index = s.Entry.Index, SlotId = s.Id, NewCode = newCode, OldCode = s.Code, What = a.Name + " (" + DirName(slotIndex) + ")" });
                        break;
                    }
                case ActionKind.MouseLock:
                    foreach (var e in am.Entries)
                        foreach (var s in e.KeySlots.Where(x => x.IsLockSlot))
                            if (s.Code != newCode)
                                r.Add(new SlotChange { Apk = apk, ModeId = mode.ModeId, Index = e.Index, SlotId = s.Id, NewCode = newCode, OldCode = s.Code, What = a.Name });
                    break;
            }
            return r;
        }

        public static string DirName(int i)
        {
            switch (i) { case 0: return "ileri"; case 1: return "geri"; case 2: return "sol"; case 3: return "sağ"; }
            return "?";
        }

        public static void Apply(TvmDocument doc, IEnumerable<SlotChange> plan)
        {
            foreach (var c in plan.ToList())
            {
                var e = Editor.Find(doc, c.Apk, c.ModeId, c.Index);
                if (e == null) throw new InvalidOperationException("Girdi bulunamadı (Mod " + c.ModeId + ", #" + c.Index + ")");
                Editor.SetKey(doc, e, c.SlotId, c.NewCode);
                if (c.SetDescription != null)
                {
                    var e2 = Editor.Find(doc, c.Apk, c.ModeId, c.Index);
                    if (e2 != null && e2.Has("Remark")) { if (string.IsNullOrWhiteSpace(e2.Get("Remark"))) Editor.SetAttr(doc, e2, "Remark", c.SetDescription); }
                    else if (e2 != null && string.IsNullOrWhiteSpace(e2.Description)) Editor.SetDescription(doc, e2, c.SetDescription);
                }
            }
        }

        /// <summary>Bir tuşun moddaki diğer kullanımları (fare kilidi ve araç sürme yuvaları hariç;
        /// bunlar başka bağlamda çalışır).</summary>
        public static List<Conflict> FindConflicts(KeyMapMode mode, ModeMatch mm, int code, GameAction exceptAction, MapEntry exceptEntry = null)
        {
            var r = new List<Conflict>();
            if (code == 0) return r;
            foreach (var e in mode.Entries)
            {
                if (e == exceptEntry) continue;
                GameAction owner;
                mm.Owner.TryGetValue(e, out owner);
                if (exceptAction != null && owner == exceptAction) continue;
                foreach (var s in e.KeySlots)
                {
                    if (s.IsLockSlot || s.DriveIndex >= 0) continue;
                    if (s.Code != code) continue;
                    if (e.Type == "RClick" && s.Attr == "AsciiCode") continue; // bakış girdisinin yardımcı tuşu
                    if (e.Switches.Count > 0 && exceptEntry != null && exceptEntry.Switches.Count > 0) continue; // bağlamsal
                    string with = owner != null ? owner.Name : (e.DisplayName + " [" + s.Label + "]");
                    if (!r.Any(x => x.With == with)) r.Add(new Conflict { Mode = mode, Code = code, With = with, Entry = e });
                }
            }
            return r;
        }

        /// <summary>Moddaki kullanılmayan, önerilecek bir tuş bulur.</summary>
        public static int SuggestFreeKey(KeyMapMode mode, IEnumerable<int> avoid = null)
        {
            var used = new HashSet<int>(mode.Entries.SelectMany(e => e.KeySlots).Where(s => s.Code.HasValue).Select(s => s.Code.Value));
            if (avoid != null) foreach (var a in avoid) used.Add(a);
            foreach (var k in KeyCodes.SpareKeys) if (!used.Contains(k)) return k;
            for (int k = 'A'; k <= 'Z'; k++) if (!used.Contains(k)) return k;
            for (int k = 0x70; k <= 0x7B; k++) if (!used.Contains(k)) return k;
            return 0;
        }

        /// <summary>Mevcut dosyadan kontrol → tuş tablosu (profil oluşturmak için).</summary>
        public static Dictionary<string, int[]> Capture(ModeMatch mm)
        {
            var r = new Dictionary<string, int[]>();
            foreach (var am in mm.Actions.Values)
            {
                switch (am.Action.Kind)
                {
                    case ActionKind.Single:
                        if (am.Code.HasValue) r[am.Action.Id] = new[] { am.Code.Value };
                        break;
                    case ActionKind.Direction:
                    case ActionKind.Drive:
                        {
                            var sl = am.DirectionSlots;
                            if (sl.Count == 4 && sl.All(s => s.Code.HasValue)) r[am.Action.Id] = sl.Select(s => s.Code.Value).ToArray();
                            break;
                        }
                    case ActionKind.MouseLock:
                        {
                            var c = am.Entries.SelectMany(e => e.KeySlots).Where(s => s.IsLockSlot && s.Code.HasValue).Select(s => s.Code.Value).FirstOrDefault();
                            if (c != 0) r[am.Action.Id] = new[] { c };
                            break;
                        }
                }
            }
            return r;
        }

        /// <summary>Profili bir veya birden çok moda uygulamak için plan.</summary>
        public static List<SlotChange> PlanProfile(GameItem item, IEnumerable<int> modeIds, Profile p, List<string> report)
        {
            var plan = new List<SlotChange>();
            foreach (var mid in modeIds)
            {
                var mode = item.FindMode(mid);
                if (mode == null) continue;
                var mm = Catalog.Match(mode);
                var notFound = new List<string>();
                foreach (var kv in p.Bindings)
                {
                    var a = Catalog.Get(kv.Key);
                    if (a == null || kv.Value == null || kv.Value.Length == 0) continue;
                    if (a.Kind == ActionKind.Direction || a.Kind == ActionKind.Drive)
                    {
                        for (int i = 0; i < kv.Value.Length && i < 4; i++)
                            plan.AddRange(Plan(mode, mm, a, i, kv.Value[i], i == 0 ? notFound : null));
                    }
                    else plan.AddRange(Plan(mode, mm, a, 0, kv.Value[0], notFound));
                }
                if (report != null)
                    foreach (var n in notFound) report.Add("Bulunamadı (uygulanmadı): " + n);
            }
            return plan;
        }

        /// <summary>Profilin kendi içindeki çakışmaları (iki kontrol aynı tuşta).</summary>
        public static List<string> ProfileConflicts(Profile p)
        {
            var r = new List<string>();
            var map = new Dictionary<int, List<string>>();
            foreach (var kv in p.Bindings)
            {
                var a = Catalog.Get(kv.Key);
                if (a == null || kv.Value == null) continue;
                if (a.Kind == ActionKind.Drive || a.Kind == ActionKind.MouseLock) continue;
                foreach (var c in kv.Value)
                {
                    if (c == 0) continue;
                    List<string> l;
                    if (!map.TryGetValue(c, out l)) map[c] = l = new List<string>();
                    if (!l.Contains(a.Name)) l.Add(a.Name);
                }
            }
            foreach (var kv in map)
                if (kv.Value.Count > 1) r.Add(KeyCodes.Name(kv.Key) + ": " + string.Join(", ", kv.Value));
            return r;
        }
    }
}
