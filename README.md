# KeyLoop Stüdyo — GameLoop × PUBG Mobile tuş yöneticisi

GameLoop'un **kendi tuş atama dosyasını** (`%APPDATA%\AndroidTbox\TVM_100.xml`) okuyan, yedekleyen, düzenleyen ve doğrulayan Windows masaüstü uygulaması. Yaptığınız atamalar yalnızca uygulamanın içinde değişmiş gibi görünmez. GameLoop'un kullandığı dosyaya yazılır, geri okunarak doğrulanır, GameLoop yeniden açılıp kapandığında da korunup korunmadığı kontrol edilir.

![Kontrol Paneli](docs/kontrol-paneli.png)

## İndirme ve çalıştırma

1. `dist/KeyLoopStudio.exe` dosyasını (ya da **Releases** sayfasındaki en son sürümü) indirin.
2. Çift tıklayın. Kurulum gerekmez (Windows 10/11, .NET Framework 4.8 Windows'ta hazır gelir).
3. Uygulama GameLoop'u ve tuş dosyasını kendisi bulur. Dosya yoksa GameLoop'ta PUBG Mobile'ı bir kez açıp kapatın.

> Windows SmartScreen "tanınmayan uygulama" uyarısı verebilir: **Ek bilgi → Yine de çalıştır**. Uygulama imzasızdır; kaynak kodu bu depodadır.

## Özellikler

| Bölüm | Ne yapar |
|---|---|
| **Kontrol Paneli** | GameLoop kurulumunu (kayıt defteri / disk / çalışan süreç), sürümü, 32/64 bit motoru, tuş dosyalarını, emülatör ve PUBG durumunu gösterir. Yedek alma, GameLoop'u kapatma/başlatma ve dosya kilidi buradadır. |
| **Tuş Atamaları** | 60'a yakın PUBG kontrolü (hareket, kamera, silah yuvaları, dürbün, fırlatılabilirler, sağlık, kapı, toplama, araç, harita, çanta, sohbet…). Tuşa tıklayıp yeni tuşa basmanız yeterli. Çakışma uyarısı ve **takas** seçeneği vardır. Varsayılan olarak **tüm çözünürlük modlarına** uygulanır. |
| **Görsel Editör** | GameLoop penceresini yakalar ya da kendi ekran görüntünüzü yükler. Tuşları sürükleyebilir, ok tuşlarıyla ince ayar yapabilir, joystick yarıçapını değiştirebilir, yeni tuş ekleyebilir ve silebilirsiniz. Konumlar 0–1 oranlarıyla saklandığı için çözünürlük değişince kaymaz. |
| **Profiller** | Hazır profiller: Standart, Rekabetçi, Profesyonel, Keskin nişancı, Araç. GameLoop'taki mevcut düzeninizden profil oluşturabilir, profilleri kopyalayıp düzenleyebilir, içe/dışa aktarabilirsiniz (.json). Uygulamadan önce önizleme gösterilir. |
| **Sorun Tespiti** | Tuş çakışmaları, atanmamış ve geçersiz tuşlar, ekran dışı koordinatlar, üst üste binen tuşlar, modlar arası farklılıklar, 16:9 / 16:10 olmayan ekran, GameLoop'un tanımadığı bağlamlar, kaydedilmemiş değişiklikler. Güvenli olanlar tek tıkla düzeltilir. |
| **Yedekler** | Her yazmadan önce birebir yedek alınır (SHA-256 ile). Yedekleri geri yükleyebilir ve mevcut düzenle karşılaştırabilirsiniz. |
| **Tuş Yönlendirici** | Fare yan tuşları, orta tık, tekerlek ve Ctrl/Shift/Alt kombinasyonları GameLoop dosyasında desteklenmez. Yönlendirici bunları GameLoop penceresi öndeyken tek bir klavye tuşuna **1'e 1** çevirir (makro yoktur). |
| **Günlük ve Yardım** | Yapılan her işlemin kaydı ve entegrasyonun nasıl çalıştığının açıklaması. |

![Tuş Atamaları](docs/tus-atamalari.png)
![Görsel Editör](docs/gorsel-editor.png)

## GameLoop entegrasyonu nasıl çalışır

**GameLoop 7.x (yeni sürümler):** Tuş düzenleri `%APPDATA%\Tencent\GameLoop\db\Configs.db` SQLite veritabanında tutulur (`key_map_configs_cache_official` tablosu, `keymap_data.<hesap>.<paket>.<mod>.<düzen>` satırları). Her satırda bir `<KeyMapSolution>` XML'i bulunur. Program her düzeni ("Smart key layout", kendi düzenleriniz) ayrı ayrı gösterir. Yalnızca değişen düzenin satırını, tek bir işlemle ve satırın bu arada değişmediğini kontrol ederek günceller. Veritabanına erişim için Windows 10/11'de hazır gelen `winsqlite3.dll` kullanılır, ek kurulum gerekmez. GameLoop'un her düzen için kaydettiği oyun ekran görüntüsü Görsel Editör'de arka plan olarak kendiliğinden kullanılır. Not: "Smart key layout" sunucudaki resmi düzenden türetilir ve GameLoop bu düzeni güncelleyebilir; kalıcı değişiklikler için kendi düzeninizi kullanmanız daha güvenlidir.

**GameLoop 4.x / 5.x (eski sürümler):** Aşağıdaki TVM_100.xml yöntemi kullanılır.

- **Dosya (eski sürümler):** GameLoop her sanal makine için tuşları `TVM_<id>.xml` dosyasında tutar. Her oyun bir `<Item ApkName="com.tencent.ig">`, her çözünürlük bir `<KeyMapMode>` içerir. Tuşlar Windows tuş kodlarıyla (W=87, sağ tık=-2), konumlar ekran oranıyla saklanır.
- **Neden GameLoop kapalıyken yazılır:** Emülatör kapanırken bu dosyayı bellekteki haliyle yeniden yazar. Uygulama emülatör açıkken yazmayı reddeder ve kapatmayı önerir.
- **Cerrahi düzenleme:** Dosya bir XML kütüphanesiyle baştan yazılmaz. Yalnızca değişen değerler değiştirilir; Çince metinler, BOM ve satır sonları dahil geri kalan her bayt korunur.
- **Doğrulama:** Yazmadan sonra dosya bayt bayt geri okunur ve tüm tuş/konum değerleri yeniden ayrıştırılarak kontrol edilir. Uyuşmazlık olursa yedek otomatik geri yüklenir.
- **Kalıcılık:** Uygulamadan sonraki her GameLoop açılış-kapanışında dosya yeniden okunur. Değerler korunduysa "Doğrulandı", GameLoop ezdiyse (örneğin sunucudan gelen akıllı tuş güncellemesiyle) hangi değerlerin değiştiği gösterilir. İsterseniz dosyayı salt okunur kilitleyebilirsiniz.
- **PUBG algılama:** GameLoop'un kendi `adb` aracıyla emülatörün içine `pidof com.tencent.ig` sorulur. Bu yapılamazsa durum açıkça "doğrulanamadı" olarak gösterilir.

## Açıkça desteklenmeyenler

- Sol tık GameLoop'ta ateş etmeye sabittir.
- Orta tık, fare yan tuşları ve tekerlek için GameLoop dosyasında doğrulanmış bir kod yoktur. Bunlar Tuş Yönlendirici ile kullanılır.
- Dokunma tuşlarının GameLoop'ta boyutu yoktur. Yalnızca joystick gibi alanlı kontrollerin yarıçapı (`Offset`) ayarlanabilir.
- GameLoop'un yeni "Tenstore Android Connect" tabanlı sürümleri farklı bir dosya kullanıyorsa uygulama dosyayı bulamaz ve bunu bildirir. Hiçbir işlemi başarılı gibi göstermez.

## Derleme

- **Windows:** `build.ps1` (Visual Studio 2019/2022 veya Build Tools)
- **Linux/macOS:** `build.sh` (Mono `mcs`)
- **GitHub Actions:** `main` dalına her gönderimde Windows'ta derlenir ve **Releases** sayfasına yeni sürüm eklenir.

Çekirdek testleri: `build/CoreTests.exe <TVM_100.xml yolu>`. Testler gerçek bir PUBG Mobile tuş dosyası üzerinde ayrıştırma, birebir geri yazma, tuş değiştirme, takas, ikiz girdiler, WASD/araç tuşları, konum taşıma, ekleme/silme, çakışma ve sorun tespiti, modlar arası eşitleme, profiller, yedekler, kalıcılık kontrolü ve BOM/CRLF korumasını kapsar (67 test).

Ayarlar, profiller, yedekler ve günlük `%APPDATA%\KeyLoopStudio` klasöründe tutulur.
