using System; using System.IO; using System.Linq; using System.Collections.Generic; using KeyLoop.Core;
static class Gl7Tests {
  static int pass, fail;
  static void Ok(bool c, string n) { if (c) { pass++; Console.WriteLine("  ✔ " + n); } else { fail++; Console.WriteLine("  ✘ " + n); } }
  static int Main(string[] a) {
    string db = a[0];
    var doc = Gl7Store.Load(db);
    var it = doc.FindItem("com.tencent.ig");
    Ok(it != null && it.Modes.Count == 2, "2 düzen okundu");
    Console.WriteLine("    " + string.Join(" | ", it.Modes.Select(m => m.DisplayName + " (" + m.Entries.Count + ")")) + " · etkin=" + (it.ActiveMode != null ? it.ActiveMode.Name : "-"));
    Ok(it.ActiveMode != null && it.ActiveMode.Name == "Smart key layout", "seçili düzen = Smart key layout");
    var rows0 = Gl7Store.BuildRows(doc); var raw = Gl7Store.ReadRows(db);
    Ok(rows0.All(kv => raw[kv.Key] == kv.Value), "değişiklik yokken düzen XML'leri birebir aynı");
    var smart = it.ActiveMode; var mm = Catalog.Match(smart);
    foreach (var id in new[]{"crouch","prone","peekL","peekR","reload","interact","map","bag","sprint","jump","gun1","gun2","gun3","grenade","smoke","molotov","medkit","firstaid","bandage","energy","melee","firemode","speaker","mic","quickchat","move","scope","fire"}) {
      var x = mm.Get(id); Console.WriteLine("    " + id.PadRight(10) + (x == null ? "YOK" : x.KeyText + " [" + x.Confidence + "]"));
    }
    Ok(mm.Get("crouch") != null && mm.Get("crouch").Code == 'C', "Eğilme = C");
    var iss = Diagnostics.Analyze(doc, "com.tencent.ig", new DiagContext());
    foreach (var i in iss.Where(i => i.Severity != Severity.Info)) Console.WriteLine("    [" + i.Severity + "] " + i.ModeName + " · " + i.Title);
    // tuş değiştir + yaz
    var work = doc.Clone();
    var wm = work.FindItem("com.tencent.ig").ActiveMode;
    ActionOps.Apply(work, ActionOps.Plan(wm, Catalog.Match(wm), Catalog.Get("crouch"), 0, 'X', null));
    var bk = Path.Combine(Path.GetTempPath(), "gl7bk_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(bk);
    Gl7Store.Backup(db, bk);
    int n = Gl7Store.Save(doc, work);
    Ok(n == 1, "yalnızca 1 düzen satırı yazıldı");
    var re = Gl7Store.Load(db);
    var rm = Catalog.Match(re.FindItem("com.tencent.ig").ActiveMode);
    Ok(rm.Get("crouch") != null && rm.Get("crouch").Code == 'X', "yeniden okununca Eğilme = X (eşleşme korundu)");
    Ok(rm.Get("crouch").Confidence == MatchConfidence.Sure, "Remark yazıldı, eşleşme kesin");
    var custom = re.FindItem("com.tencent.ig").Modes.First(m => m.Name.StartsWith("Özel"));
    Ok(Catalog.Match(custom).Get("crouch").Code == 'C', "diğer düzen (Özelleştirilmiş) etkilenmedi");
    // iyimser kilit: eski belgeyle tekrar yazmak reddedilmeli
    try { Gl7Store.Save(doc, work); Ok(false, "eski kopyayla yazma reddedildi"); } catch (InvalidOperationException) { Ok(true, "eski kopyayla yazma reddedildi (çakışma koruması)"); }
    // yeni tuş ekle (GL7 şablonu)
    var w2 = re.Clone(); var m2 = w2.FindItem("com.tencent.ig").ActiveMode;
    Editor.AddTap(w2, m2, 'U', 0.3, 0.4, "Walk");
    var added = w2.FindItem("com.tencent.ig").ActiveMode.Entries.Where(e => !e.IsEx).Last();
    Ok(added.Has("PreviewId") && added.Get("KeyName") == "Özel" && added.Get("Remark") == "Walk" && added.KeySlots[0].Code == 'U', "yeni tuş GameLoop 7 biçiminde (PreviewId, KeyName, Remark)");
    Ok(Catalog.Match(w2.FindItem("com.tencent.ig").ActiveMode).Get("walk") != null, "yeni tuş 'Yürüme' olarak tanındı");
    Ok(Gl7Store.Save(re, w2) == 1, "eklenen tuş yazıldı");
    // geri yükleme
    int r = Gl7Store.Restore(Path.Combine(bk, "gl7_keymaps.json"), db);
    var back = Gl7Store.Load(db);
    Ok(back.Text == doc.Text, "yedekten geri yükleme: düzenler ilk hale döndü (" + r + " satır)");
    Ok(Gl7Store.LoadBackup(Path.Combine(bk, "gl7_keymaps.json"), db).Text == doc.Text, "yedek dosyası okunabiliyor");
    Console.WriteLine("SONUÇ: " + pass + " başarılı, " + fail + " başarısız");
    return fail;
  }
}
