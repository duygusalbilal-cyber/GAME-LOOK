using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KeyLoop.Core;

static class CoreTests
{
    static int pass, fail;
    static void Ok(bool cond, string name)
    {
        if (cond) { pass++; Console.WriteLine("  ✔ " + name); }
        else { fail++; Console.WriteLine("  ✘ " + name); }
    }

    static int Main(string[] args)
    {
        string pubg = args[0];
        string tmp = Path.Combine(Path.GetTempPath(), "keyloop_test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Path.Combine(tmp, "cfg"));

        Console.WriteLine("1) Ayrıştırma ve birebir geri yazma");
        byte[] orig = File.ReadAllBytes(pubg);
        var doc = TvmDocument.Load(pubg);
        Ok(doc.Items.Count == 1 && doc.Items[0].ApkName == "com.tencent.ig", "PUBG öğesi bulundu");
        var item = doc.Items[0];
        Ok(item.Modes.Count == 4, "4 mod (Normal 720, iPad 720/1080/2K)");
        Ok(item.LastModeId == 3, "etkin mod = 3");
        Ok(item.Modes.Sum(m => m.Entries.Count) == 29 + 54 * 3, "toplam girdi sayısı doğru");
        Ok(doc.ToBytes().SequenceEqual(orig), "değişiklik yokken baytlar birebir aynı");

        Console.WriteLine("2) Tuş değiştirme (cerrahi düzenleme)");
        var mode = item.FindMode(3);
        var mm = Catalog.Match(mode);
        var crouch = mm.Get("crouch");
        Ok(crouch != null && crouch.Code == 67, "Eğilme = C");
        var plan = ActionOps.Plan(mode, mm, crouch.Action, 0, 'X', null);
        string before = doc.Text;
        ActionOps.Apply(doc, plan);
        int pre, suf;
        Editor.DiffRange(before, doc.Text, out pre, out suf);
        string changed = doc.Text.Substring(pre, doc.Text.Length - pre - suf);
        Ok(doc.Text.Length - before.Length <= 2, "dosya boyutu yalnızca değer kadar değişti");
        var mm2 = Catalog.Match(doc.FindItem("com.tencent.ig").FindMode(3));
        Ok(mm2.Get("crouch").Code == 'X', "yeniden okununca Eğilme = X");
        Ok(mm2.Get("crouch").Primary.ItemName == "X", "görünen etiket C → X güncellendi");
        Ok(mm2.Get("prone").Code == 'Z', "Yatma etkilenmedi (Z)");
        // değişen bölge dışında hiçbir şey değişmemeli
        var docOrig = TvmDocument.FromBytes(orig);
        Ok(doc.Text.Substring(0, pre) == docOrig.Text.Substring(0, pre) &&
           doc.Text.Substring(doc.Text.Length - suf) == docOrig.Text.Substring(docOrig.Text.Length - suf), "değişen aralığın dışı birebir korundu");

        Console.WriteLine("3) İkiz girdiler (tuş + açılır menü)");
        var med = mm2.Get("medkit");
        Ok(med.Entries.Count == 2, "Medkit iki girdide (KeyMapping + FoldClick2)");
        ActionOps.Apply(doc, ActionOps.Plan(med.Primary.Mode, mm2, med.Action, 0, 'K', null));
        var mm3 = Catalog.Match(doc.FindItem("com.tencent.ig").FindMode(3));
        Ok(mm3.Get("medkit").Entries.All(e => e.KeySlots.First(s => s.Attr == "AsciiCode").Code == 'K'), "her iki girdi de K oldu");

        Console.WriteLine("4) Alternatif tuş korunur (Çanta: Tab + I)");
        var bag = mm3.Get("bag");
        Ok(bag.Code == 9 && bag.AlternateCodes.Contains('I'), "Çanta = Tab (+ I)");
        ActionOps.Apply(doc, ActionOps.Plan(bag.Primary.Mode, mm3, bag.Action, 0, 192 + 27, null)); // ']' 221
        var mm4 = Catalog.Match(doc.FindItem("com.tencent.ig").FindMode(3));
        Ok(mm4.Get("bag").Code == 219 && mm4.Get("bag").AlternateCodes.Contains('I'), "Tab → [ , I korundu");

        Console.WriteLine("5) WASD yönleri ve araç tuşları");
        var mv = mm4.Get("move");
        ActionOps.Apply(doc, ActionOps.Plan(mv.Primary.Mode, mm4, mv.Action, 0, 38, null)); // ileri = Yukarı ok
        var mm5 = Catalog.Match(doc.FindItem("com.tencent.ig").FindMode(3));
        Ok(mm5.Get("move").DirectionSlots[0].Code == 38, "ileri yönü = Yukarı Ok");
        Ok(mm5.Get("move").Primary.ItemName == "WASD", "WASD etiketi tek karakterli olmayan tuşta korunur");
        var dr = mm5.Get("drive");
        Ok(dr.DirectionSlots.Count == 4 && dr.DirectionSlots[0].Code == 87, "Araç ileri = W (DriveKey)");
        ActionOps.Apply(doc, ActionOps.Plan(dr.Primary.Mode, mm5, dr.Action, 2, 37, null));
        var mm6 = Catalog.Match(doc.FindItem("com.tencent.ig").FindMode(3));
        Ok(mm6.Get("drive").DirectionSlots.Any(s => s.Code == 37), "Araç sol = Sol Ok");

        Console.WriteLine("6) Fare kilidi tüm girdilerde");
        ActionOps.Apply(doc, ActionOps.Plan(mode, mm6, Catalog.Get("mouselock"), 0, 0x77, null));
        var mm7 = Catalog.Match(doc.FindItem("com.tencent.ig").FindMode(3));
        var lockCodes = mm7.Get("mouselock").Entries.SelectMany(e => e.KeySlots).Where(s => s.IsLockSlot).Select(s => s.Code).Distinct().ToList();
        Ok(lockCodes.Count == 1 && lockCodes[0] == 0x77, "tüm kilit yuvaları F8");

        Console.WriteLine("7) Konum taşıma ve bağlam noktaları");
        var cr = mm7.Get("crouch").Primary;
        double ox = cr.X, oy = cr.Y;
        int sameBefore = cr.Children.Count(c => Math.Abs((c.GetDouble("Point_X") ?? -9) - ox) < 1e-4);
        Editor.Move(doc, cr, 0.5, 0.4);
        var cr2 = Editor.Refind(doc, cr);
        Ok(Math.Abs(cr2.X - 0.5) < 1e-9 && Math.Abs(cr2.Y - 0.4) < 1e-9, "Eğilme 0.5,0.4'e taşındı");
        Ok(cr2.Children.Count(c => Math.Abs((c.GetDouble("Point_X") ?? -9) - 0.5) < 1e-6) == sameBefore, "aynı noktadaki bağlam noktaları birlikte taşındı");
        Ok(cr2.Children.Any(c => c.Get("Description") == "Seat Change" && Math.Abs((c.GetDouble("Point_X") ?? 0) - 0.965361) < 1e-6), "farklı noktadaki 'Seat Change' yerinde kaldı");

        Console.WriteLine("8) Kaydırma yolu (KeyMouseSlidePoints) taşınır");
        var m1 = doc.FindItem("com.tencent.ig").FindMode(1);
        var slide = m1.Entries.First(e => e.Has("KeyMouseSlidePoints"));
        Editor.Move(doc, slide, slide.X + 0.01, slide.Y);
        var slide2 = Editor.Refind(doc, slide);
        Ok(slide2.Get("KeyMouseSlidePoints").StartsWith("(0.302000,0.957000,0)"), "yol noktaları da +0.01 kaydı");

        Console.WriteLine("9) Yeni tuş ekleme ve silme");
        var m3 = doc.FindItem("com.tencent.ig").FindMode(3);
        int n = m3.Entries.Count;
        Editor.AddTap(doc, m3, 'U', 0.3, 0.3, "Yürüme");
        var m3b = doc.FindItem("com.tencent.ig").FindMode(3);
        Ok(m3b.Entries.Count == n + 1, "girdi eklendi");
        var added = m3b.Entries.Last();
        Ok(added.ItemName == "U" && added.Description == "Yürüme" && added.KeySlots[0].Code == 'U', "yeni girdi doğru");
        Ok(Catalog.Match(m3b).Get("walk") != null, "yeni 'Yürüme' girdisi katalogla eşleşti");
        Editor.Delete(doc, added);
        Ok(doc.FindItem("com.tencent.ig").FindMode(3).Entries.Count == n, "girdi silindi");
        Ok(doc.FindItem("com.tencent.ig").Modes.Count == 4, "mod yapısı bozulmadı");

        Console.WriteLine("10) Boyut (joystick yarıçapı)");
        var cross = doc.FindItem("com.tencent.ig").FindMode(3).Entries.First(e => e.Type == "CrossKey");
        Editor.SetSize(doc, cross, 0.08);
        Ok(Math.Abs(Editor.Refind(doc, cross).GetDouble("Offset").Value - 0.08) < 1e-9, "Offset = 0.08");

        Console.WriteLine("11) Çakışma ve sorun tespiti");
        var d2 = TvmDocument.FromBytes(orig);
        var md = d2.FindItem("com.tencent.ig").FindMode(3);
        var mmd = Catalog.Match(md);
        var conf = ActionOps.FindConflicts(md, mmd, 'Z', Catalog.Get("crouch"));
        Ok(conf.Count == 1 && conf[0].With.StartsWith("Yatma"), "Z için çakışma: Yatma");
        Ok(ActionOps.FindConflicts(md, mmd, 'Z', Catalog.Get("prone")).Count == 0, "Yatma'nın kendi tuşu çakışma sayılmaz");
        ActionOps.Apply(d2, ActionOps.Plan(md, mmd, Catalog.Get("crouch"), 0, 'Z', null));
        var issues = Diagnostics.Analyze(d2, "com.tencent.ig", new DiagContext());
        var ci = issues.FirstOrDefault(i => i.Category == "Çakışma" && i.Title.Contains("Z"));
        Ok(ci != null && ci.Fix != null, "çakışma tespit edildi ve düzeltme önerildi");
        ci.Fix(d2);
        var after = Diagnostics.Analyze(d2, "com.tencent.ig", new DiagContext());
        Ok(!after.Any(i => i.Category == "Çakışma" && i.ModeName == md.DisplayName && i.Title.Contains(" Z ")), "düzeltme sonrası çakışma kalmadı");
        var modeIssue = after.FirstOrDefault(i => i.Category == "Çözünürlük" && i.Fix != null);
        Ok(modeIssue != null, "modlar arası uyumsuzluk tespit edildi (1080'de değişti, 720/2K'da değil)");
        foreach (var iss in after.Where(i => i.Category == "Çözünürlük" && i.Fix != null)) iss.Fix(d2);
        var after2 = Diagnostics.Analyze(d2, "com.tencent.ig", new DiagContext());
        Ok(!after2.Any(i => i.Category == "Çözünürlük" && i.Fix != null), "modlar eşitlendi");
        var m4 = Catalog.Match(d2.FindItem("com.tencent.ig").FindMode(4));
        Ok(m4.Get("crouch").Code == 'Z', "2K modunda da Eğilme = Z");

        // bozuk değerler
        var d3 = TvmDocument.FromBytes(orig);
        var e3 = d3.FindItem("com.tencent.ig").FindMode(3).Entries.First(e => e.Description == "Reload");
        d3.Apply(e3.SetEdit("AsciiCode", ""));
        var e3b = d3.FindItem("com.tencent.ig").FindMode(3).Entries.First(e => e.Description == "Prone");
        d3.Apply(e3b.SetEdit("Point_X", "1.7"));
        var iss3 = Diagnostics.Analyze(d3, "com.tencent.ig", new DiagContext { ScreenWidth = 2560, ScreenHeight = 1080, Dirty = true, GameLoopRunning = true });
        Ok(iss3.Any(i => i.Category == "Atanmamış" && i.Title.Contains("Şarjör") && i.Fix != null), "atanmamış tuş tespit edildi");
        Ok(iss3.Any(i => i.Category == "Koordinat" && i.Title.Contains("Yanlış koordinat") && i.Fix != null), "ekran dışı koordinat tespit edildi");
        Ok(iss3.Any(i => i.Title.StartsWith("Ekran oranı")), "21:9 ekran uyarısı");
        Ok(iss3.Any(i => i.Title.Contains("GameLoop açıkken")), "GameLoop açıkken bekleyen değişiklik uyarısı");
        foreach (var i in iss3.Where(x => x.AutoFixSafe && x.Fix != null).ToList()) { try { i.Fix(d3); } catch { } }
        var iss3b = Diagnostics.Analyze(d3, "com.tencent.ig", new DiagContext());
        Ok(!iss3b.Any(i => i.Category == "Atanmamış" && i.Title.Contains("Şarjör") && i.ModeName.Contains("Mod 3")), "atanmamış tuş otomatik düzeltildi");
        Ok(!iss3b.Any(i => i.Title.StartsWith("Yanlış koordinat")), "koordinat otomatik düzeltildi");
        Ok(Catalog.Match(d3.FindItem("com.tencent.ig").FindMode(3)).Get("reload").Code == 'R', "Şarjör varsayılan R'ye döndü");

        Console.WriteLine("11b) Tahmini eşleşmeli modda takas kalıcı");
        var d6 = TvmDocument.FromBytes(orig);
        var n1 = d6.FindItem("com.tencent.ig").FindMode(1);
        var nm1 = Catalog.Match(n1);
        Ok(nm1.Get("crouch") != null && nm1.Get("crouch").Confidence == MatchConfidence.Guess, "Normal 720: Eğilme tahmini eşleşti (C)");
        var swapPlan = ActionOps.Plan(n1, nm1, Catalog.Get("crouch"), 0, 'Z', null);
        swapPlan.AddRange(ActionOps.Plan(n1, nm1, Catalog.Get("prone"), 0, 'C', null));
        ActionOps.Apply(d6, swapPlan);
        var nm2 = Catalog.Match(d6.FindItem("com.tencent.ig").FindMode(1));
        Ok(nm2.Get("crouch") != null && nm2.Get("crouch").Code == 'Z' && nm2.Get("prone").Code == 'C', "takas sonrası yeniden eşleşmede Eğilme=Z, Yatma=C");
        Ok(nm2.Get("crouch").Confidence == MatchConfidence.Sure, "açıklama yazıldı, eşleşme artık kesin");

        Console.WriteLine("12) Profiller");
        var store = new ProfileStore(Path.Combine(tmp, "prof"));
        Ok(store.Profiles.Count(p => p.Builtin) == 5, "5 hazır profil");
        foreach (var p in store.Profiles.Where(x => x.Builtin))
            Ok(ActionOps.ProfileConflicts(p).Count == 0, "çakışmasız: " + p.Name);
        var pro = store.Profiles.First(p => p.Name.StartsWith("Profesyonel"));
        var d4 = TvmDocument.FromBytes(orig);
        var rep = new List<string>();
        var pplan = ActionOps.PlanProfile(d4.FindItem("com.tencent.ig"), d4.FindItem("com.tencent.ig").Modes.Select(m => m.ModeId), pro, rep);
        ActionOps.Apply(d4, pplan);
        var pm = Catalog.Match(d4.FindItem("com.tencent.ig").FindMode(3));
        Ok(pm.Get("prone").Code == 'X' && pm.Get("melee").Code == 'N' && pm.Get("bandage").Code == 'T' && pm.Get("speaker").Code == 0x76, "Pro profil uygulandı (X, N, T, F7)");
        Ok(!Diagnostics.Analyze(d4, "com.tencent.ig", new DiagContext()).Any(i => i.Category == "Çakışma" && i.ModeName.Contains("Mod 3")), "Pro profil sonrası 1080 modunda çakışma yok");
        var cap = new Profile { Name = "Benim", Bindings = ActionOps.Capture(pm) };
        store.Save(cap);
        string exp = Path.Combine(tmp, "exp.json");
        ProfileStore.Export(cap, exp);
        var imp = store.Import(exp);
        Ok(imp.Bindings.Count == cap.Bindings.Count && imp.Bindings["prone"][0] == 'X', "dışa/içe aktarma birebir");
        var store2 = new ProfileStore(Path.Combine(tmp, "prof"));
        Ok(store2.Profiles.Count(p => !p.Builtin) == 2, "kaydedilen profiller yeniden yüklendi");

        Console.WriteLine("13) Yedekleme ve geri yükleme");
        string live = Path.Combine(tmp, "TVM_100.xml");
        File.WriteAllBytes(live, orig);
        var bs = new BackupStore(Path.Combine(tmp, "bk"));
        var b = bs.Create(live, "test");
        Ok(File.ReadAllBytes(b.FilePath).SequenceEqual(orig) && bs.List().Count == 1, "yedek birebir");

        Console.WriteLine("14) Uygula → doğrula → kalıcılık kontrolü (simülasyon)");
        var ldoc = TvmDocument.Load(live);
        var lm = ldoc.FindItem("com.tencent.ig").FindMode(3);
        var lmm = Catalog.Match(lm);
        ActionOps.Apply(ldoc, ActionOps.Plan(lm, lmm, Catalog.Get("reload"), 0, 'T', null));
        File.WriteAllBytes(live, ldoc.ToBytes());
        var chk = PersistenceCheck.Snapshot(TvmDocument.Load(live), "com.tencent.ig");
        chk.FilePath = live; chk.SawGameLoopRun = true;
        chk.Verify("test");
        Ok(chk.Status == "Doğrulandı", "dosya değişmeden kaldıysa: Doğrulandı");
        // GameLoop'un üzerine yazmasını taklit et
        File.WriteAllBytes(live, orig);
        chk.Verify("test");
        Ok(chk.Status == "GameLoop değiştirdi" && chk.Detail.Contains("Şarjör") == false && chk.Detail.Contains("Reload"), "üzerine yazılınca tespit edildi ve hangi değerin değiştiği yazıldı");

        Console.WriteLine("15) BOM / CRLF korunur");
        var crlf = Encoding.UTF8.GetString(orig).Replace("\n", "\r\n");
        var bom = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(new UTF8Encoding(false).GetBytes(crlf)).ToArray();
        var d5 = TvmDocument.FromBytes(bom);
        Ok(d5.HasBom && d5.NewLine == "\r\n" && d5.ToBytes().SequenceEqual(bom), "BOM + CRLF birebir");
        var m5 = d5.FindItem("com.tencent.ig").FindMode(3);
        Editor.AddTap(d5, m5, 'U', 0.2, 0.2, "x");
        Ok(d5.Text.Contains("AsciiCode=\"85\"/>\r\n"), "eklenen satır CRLF ile");
        Ok(d5.ToBytes().Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }), "BOM korundu");

        Console.WriteLine("16) Geçersiz kodlama reddedilir");
        try { TvmDocument.FromBytes(new byte[] { 0x3C, 0xFF, 0xFE, 0x3E }); Ok(false, "UTF-8 olmayan dosya reddedildi"); }
        catch (TvmFormatException) { Ok(true, "UTF-8 olmayan dosya reddedildi"); }

        Console.WriteLine("17) Doğrulanmamış fare tuşu dosyaya yazılmaz");
        try { Editor.SetKey(d5, d5.FindItem("com.tencent.ig").FindMode(3).Entries[3], "AsciiCode", KeyCodes.MouseX1Internal); Ok(false, "Fare Yan 1 reddedildi"); }
        catch (InvalidOperationException) { Ok(true, "Fare Yan 1 reddedildi"); }

        if (args.Length > 1)
        {
            Console.WriteLine("18) Farklı biçim: CODM şablonu (KeyMapSolution sarmalı)");
            var codmText = File.ReadAllText(args[1]).Replace("$lockMouseCode", "17").Replace("$tabCode", "9").Replace("$shiftCode", "16").Replace("$escCode", "27");
            codmText = System.Text.RegularExpressions.Regex.Replace(codmText, @"\$(\w+)Code", "70");
            var cd = TvmDocument.FromText(codmText);
            var ci2 = cd.FindItem("com.activision.callofduty.shooter");
            Ok(ci2 != null && ci2.Modes.Count == 1 && ci2.Modes[0].Entries.Count == 45, "CODM ayrıştırıldı (1 mod, 45 girdi)");
            Ok(TvmDocument.FromText(codmText).Text == codmText, "CODM birebir");
        }

        Console.WriteLine();
        Console.WriteLine("SONUÇ: " + pass + " başarılı, " + fail + " başarısız");
        try { Directory.Delete(tmp, true); } catch { }
        return fail == 0 ? 0 : 1;
    }
}
