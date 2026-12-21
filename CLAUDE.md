# Pax Mind

2D, günümüz dünyasında geçen, gerçek sınırlara sadık bir büyük strateji oyunu. Ayırt edici özelliği, gerçek liderler gibi davranan AI'lar. Odak fetih değil, siyaset: toplumun kesimleri (yaş, eğitim, yerleşim, kimlik), iç politika, bilgi savaşı ve ulusa sesleniş. "Pax Mind" geçici bir isim.

**Tam tasarım ve kararlar:** `docs/TASARIM.md`. Her yeni kararda bu dosyanın "Karar Günlüğü" ve "Açık Sorular" bölümlerini güncelle.

## Değişmez Kurallar

1. **"AI ile yapılmış" görünmemeli. Bu kritik.** AI ile üretilmiş görsel yok, jenerik "epic" metin yok, neon veya mor gradyan yok. Metinler kısa ve kuru, diplomatik telgraf üslubunda.
2. **Oyunun içinde LLM yok.** AI kurallara ve modellere dayalı: Selectorate theory, Fearon'un pazarlık modeli, koalisyon sözleşmeleri, hafıza ve algı.
3. **Simülasyon deterministik ve tick tabanlı.** Gerçek saate bağlı değil. Tüm eylemler komut kuyruğundan girer. Duraklatılabilir gerçek zaman ve ileride eklenecek sıra tabanlı mod aynı çekirdeği kullanır.
4. **Çekirdek motordan bağımsız, saf C#.** Godot 4 yalnızca görüntüleme ve arayüz katmanı. Çekirdek, arayüzsüz modda AI'a-karşı-AI testleri koşturabilmeli.
5. **Yaşayan gerçek liderlerin isim ve yüzleri kullanılmaz.**
6. **Öğrenmesi kolay, ustalaşması zor.** Az sistem, derin etkileşim. Yeni bir mekanik eklemeden önce mevcut sistemlerle çözülüp çözülemeyeceği sorulur. Arayüzdeki her terim, üzerine gelince açıklanır (TASARIM.md §12.1); açıklamalar `game/assets/text/terms_tr.json` dosyasında.
7. **AI ülkeler oyuncuyla aynı kurallara tabidir.** Hile ya da kural esnetme yok.
8. **Performans baştan tasarlanır** (TASARIM.md §10.3). Kesimler ülke seviyesinde tutulur. Sistemler farklı hızlarda güncellenir. AI düşünmesi günlere yayılır. Her ülke yalnızca ilgili ülkeleri değerlendirir. Paralel hesaplama değişmez bir anlık görüntü üzerinden yapılır, komutlar sabit sırayla uygulanır. Performans headless runner ile sürekli ölçülür.
9. **Esnek altyapı:** Yeni mekanik, sistem hattına eklenen yeni bir sistemdir. Tüm etkiler kaynağıyla birlikte modifier olarak kaydedilir, böylece açıklanabilir. İçerik koda değil veri dosyalarına yazılır.

## Kullanıcı ve Çalışma Şekli

- Kullanıcı bilgisayar mühendisliği öğrencisi. Altyapısı var ama kodu tek başına yazacak seviyede değil. **Kodu Claude yazar.** Kullanıcı yönlendirir, inceler ve kararları verir. Kod ve kararlar kısa gerekçelerle açıklanmalı.
- Zamanı kısıtlı (okul ve iş). Okulun olmadığı günlerde çalışılır. İşler oturum başına bitirilebilir parçalara bölünmeli.
- İletişim dili Türkçe. Kod, tanımlayıcılar ve commit mesajları İngilizce.
- Steam sayfası, kullanıcının diğer oyunu gelir getirdikten sonra açılacak. Bu yakın vadeli bir hedef değil.

## Mevcut Aşama

**Aşama 0.5 tamamlandı** (performans denemesi, `spikes/PerfSpike/`, sonuçlar TASARIM.md §10.4: tüm dünya ortalama tick 0,27 ms, bütçe 5 ms, determinizm doğrulandı). Deneme kodu atılabilir; gerçek çekirdeğe kopyalanmaz, dersleri taşınır.

Tartışmalı bölgeler politikası kararlaştırıldı (`docs/TARTISMALI_BOLGELER.md`). Başlangıç tarihi 1 Ocak 2027. Haritada fiili kontrol gösterilir, talepler ayrı katmanda tutulur, işgal sahipliği değiştirmez. Yer adları oyuncunun ülkesine göre değişir.

**Aşama 1 (harita prototipi) ilk sürümü çalışıyor** (TASARIM.md §9.3). Kapsam: Balkanlar, Orta Doğu, Mısır ve Moldova (33 ülke, §9.1). ABD, Rusya, AB ve Çin harita dışı güçler olarak sade bir AI ile yer alacak (§9.2). Bilinen eksikler §9.3'te listeli.

**Aşama 2 (simülasyon çekirdeği) başladı** (TASARIM.md §10.5). İskelet hazır: tick döngüsü, komut kuyruğu, sistem hattı, AI arayüzü, arayüzsüz çalıştırıcı, testler, Godot'da tarih ve hız kontrolü. Henüz gerçek mekanik yok. Toplum modelinin temeli kesinleşti (TASARIM.md §6.1, §6.1.1, §6.2):
- **Hücreler:** yaş × eğitim × yerleşim × kimlik. Arayüz hücreleri tek eksende toplayarak gösterir.
- **İdeoloji:** 3 eksen.
- **Veri:** Sert sayılar açık verilerden gelir (BM, Dünya Bankası, GHSL). İdeoloji, güven ve talepler elle yazılır.

Toplum verisi pipeline'ı çalışıyor (`tools/society/`, çıktı `game/assets/society/society.json`). Çekirdek bu veriyi okuyor: `WorldState.Society` hücreleri ve il nüfuslarını tutuyor, Godot seçili ilin ve ülkenin nüfus görünümlerini gösteriyor. Kimlik grupları taslak olarak eklendi (`tools/society/identity_2027.toml`, 28 ülkede 2–4 grup; kullanıcı gözden geçirecek). Kesimlerin başlangıç görüşleri (ideoloji, güven, aktivizm, medya, talepler) eklendi (`tools/society/opinion_2027.toml`): ortak farklar + ülke istisnası; 5 ülke kendi değerleriyle (TUR, IRN, EGY, GRC, ISR), kalan 27 ülke bölge varsayılanında. Siyasi yapının ilk sürümü çalışıyor (TASARIM.md §6.6, `tools/politics/politics_2027.toml` → `game/assets/politics/politics.json`, çekirdekte `WorldState.Politics`): 32 ülkede rejim ayarları ve türetilen etiket, 7 elit türü, seed ile çekilen kurgusal lider; iktidar ve muhalefet blokları şimdilik 5 ülkede. İlk gerçek sistem olan haftalık kamuoyu çalışıyor (TASARIM.md §6.7): her hücrede lidere onay, güven ve oy niyeti hedefe doğru yavaşça kayar. Etkiler kaynağıyla modifier olarak kaydedilir (`WorldState.Modifiers`), arayüz "neden?" sorusunu yanıtlar. 12 alanda 48 politika (`tools/politics/policies_2027.toml`) var; bazıları açık/kapalı, bazıları seviyeli. Her ülke 2027'deki seviyesinden başlar ve etkiler ondan farka göre hesaplanır. Oyuncu haritadan ülkesini seçiyor ve yalnızca onun politikalarını değiştiriyor. Karar süreci çalışıyor (TASARIM.md §6.13, `tools/politics/institutions_2027.toml`, çekirdekte `Politics/Legislature.cs`, `Systems/Legislature.cs`): değişiklik ülkenin gerçek yoluyla geçer: kanun meclise gider ve sandalye oyuyla geçer, kararname bir haftada, danışma meclisi görüşür ama engelleyemez. Sandalyeler seçimden türer, muhalefet blokları kendi tekliflerini verir, yürütme veto edebilir, İran'da Koruyucular Konseyi, her yerde mahkemeler devreye girebilir. Paneller kapatılıp üstteki çubuktan açılabiliyor. Diğer ülkeleri AI liderler yönetiyor (TASARIM.md §6.8, `Ai/LeaderBrain.cs`): ayda bir, kazanan koalisyonun onayına ve kendi inancına göre politika açıp kapatıyorlar. Kararlar gerekçesiyle olay kaydına (`WorldState.Events`) yazılıyor. Aylık ekonomi çalışıyor (TASARIM.md §6.9, `tools/economy/` → `game/assets/economy/economy.json`, çekirdekte `WorldState.Economy`): büyüme, enflasyon, işsizlik, bütçe ve borç. Sert sayılar Dünya Bankası'ndan (CC BY 4.0; IMF verisi ticari kullanım izni istediği için kullanılmadı), bütçe elle yazılmış taslak. Politikaların bütçe maliyeti var; açık enflasyonu ve borcu artırıyor; halk ekonomiyi başlangıçla karşılaştırıp hissediyor (modifier). AI liderler maliyeti ve bütçe baskısını tartıyor. Seçimler çalışıyor (TASARIM.md §6.10, `Systems/Elections.cs`): 23 ülkede gerçek takvim (`politics_2027.toml`, `[elections]`), oy niyetinden sonuç, rejime göre çarpıtma, kaybeden hükümetin yerine yeni blok ve kurgusal lider. Bloğu yazılmamış 18 ülkenin iki kampı `build.py` tarafından türetiliyor (taslak). Elitler, protesto ve iktidar kaybı çalışıyor (TASARIM.md §6.11, `Systems/Stability.cs`): elit sadakati politikalarla, ekonomiyle, liderin desteğiyle ve protestoyla kayar; haftalık protesto (onay, huzursuzluk, korku); aylık zarla darbe ve devrim; iki eylem (`tools/politics/actions_2027.toml`): elite ödün ve bastırma. AI liderler iktidarı kaybetme riskini ve dar koalisyonlarda elit sadakatini tartıyor. Diplomasi ve dış güçler çalışıyor (TASARIM.md §6.14, `tools/diplomacy/diplomacy_2027.toml` → `game/assets/diplomacy/diplomacy.json`, çekirdekte `Diplomacy/`, `WorldState.Diplomacy`): 32 ülke ve dört büyük güç (ABD, Rusya, AB, Çin; haritada `power` türü) arasında yönlü bakış ve güven, nedenleriyle (`RelationModifier`); açıklama, yardım, yaptırım, kabul gerektiren ticaret ve güvenlik anlaşmaları (`ForeignMove`, kurallar `Foreign.Plan`); AB oybirliği vetosu; halkın yabancılara bakışı onayı etkiler, yardım, ticaret ve yaptırım ekonomiye girer. AI lider dış adımları "dış itibar" güdüsüyle tartar; büyük güçleri `Ai/PowerBrain.cs` kurallarla yönetir. Ulusa sesleniş ve bilgi savaşı çalışıyor (TASARIM.md §7.3, §8.1, `tools/politics/speech_2027.toml`, çekirdekte `Information/`, `WorldState.Information`): lider konu, tutum, ton, kitle ve kanal seçerek seslenir (`GiveAddress`); etki kesime haber aldığı kanal oranında ulaşır (`Modifier.Channel`); kanalların devlet denetimi basın özgürlüğünden ve medya politikalarından türer; politikaya bağlı sözler tutulur ya da tutulmaz, güvenilirliği değiştirir; ülkeler başka ülkelerde gizli propaganda operasyonu yürütür (`LaunchOperation`), her ay ifşa olabilir. Kriz pazarlığı ve toprak talepleri çalışıyor (TASARIM.md §6.15, `tools/diplomacy/crisis_2027.toml`, çekirdekte `Conflict/`, `WorldState.Crises`, AI'da `Ai/CrisisMind.cs`): bir ülke diğerinden politika, anlaşmadan çekilme, yaptırım kaldırma ya da toprak talebinin tanınmasını ister (`MakeDemand`); uyarı, açık tehdit, yığınak ve ültimatom merdiveni; geri adımın bedeli ve kararlılık itibarı; boyun eğme ya da sınırlı çatışma; krizde güvence istenir; liderler karşı tarafın gücünü gürültülü okur. 13 toprak talebi veride, harita sahipliği değişmez. Başka ülkeleri etkileyen sistem sonuçları paralel aşamanın sonuna ertelenir (`WorldState.Defer`). Savaş ve barış çalışıyor (TASARIM.md §6.16, `crisis_2027.toml` `[war]`, çekirdekte `Conflict/Wars.cs`, `WorldState.Wars`, `Systems/War.cs`, AI'da `Ai/WarMind.cs`): savaş yalnızca ültimatomu dolan krizden çıkar (`DeclareWar`), kara sınırı gerekir; güvence verenler girer, güvenlik ortakları çağrılır; cephe başına tutum (savunma, baskı, taarruz) ve hedef il; birlikler haritada (§6.16.1, `Military/Moves.cs`, `Conflict/Battles.cs`): tümen bir ilde durur, komşu illere yürür (`MoveUnit`), karşılaşan birlikler her gün çarpışır, boş düşman ili kuşatılıp alınır, yıpranan geri çekilir, yolu kesik olan dağılır, ikmal başkente bağlantıyla; genelkurmay tutuma göre sınırı tutar ve hedefe saldırır; oyuncu haritada sol tıkla seçip sağ tıkla gönderir; sırada maddeli barış masası ve arabuluculuk var; savaş yorgunluğu kesimlere göre (gençler, kırsal, zorunlu askerlik); barış pazarlıkla, yalnızca talep edilen ve işgal edilmiş iller halkıyla devredilir, tazminat; AI yanılgısı savaşta azalır. Ordu ve insan gücü çalışıyor (TASARIM.md §6.17, `tools/military/` → `game/assets/military/military.json`, çekirdekte `Military/`, `WorldState.Army`, `Systems/Army.cs`, AI'da `Ai/ArmyMind.cs`): 5 tür tümen (piyade, mekanize, zırhlı, topçu, hava savunma), her birinde asker, donanım, eğitim, moral; başlangıç asker sayısı Dünya Bankası'ndan (IISS, CC BY 4.0); insan gücü 18-44 yaş hücrelerinden ve zorunlu askerlikten; birlikler haritada yürür ve çarpışır (§6.16.1); genelkurmay (otomatik) ya da elle emir; kayıplar gençlerin nüfusundan düşer ve yorgunluğu artırır; donanım depodan, yurt içi sanayiden (seviye 0-3) ya da büyük güçlerden alınır; ordu büyüdükçe bütçe ve büyüme etkilenir. Fabrikalar ve bina inşası henüz yok. Liderlerin kişiliği ve hafızası var (TASARIM.md §6.12, `tools/politics/leaders_2027.toml`, çekirdekte `Politics/LeaderMemory.cs`, `Systems/LeaderMemory.cs`, `WorldState.Memory`): altı özellik seed ile çekilir ve AI'ın ağırlıklarını değiştirir; lider kararlarını kendine özgü oranda yanlış değerlendirir, 90 gün sonra sonuca bakıp ders alır; darbecilere ve ödüne rağmen sadakati düşen elitlere güvenmez. Arayüzdeki her terim açıklanır (§12.1).

## Proje Yapısı

- `docs/` — tasarım (TASARIM.md) ve tartışmalı bölgeler (TARTISMALI_BOLGELER.md)
- `tools/mapgen/` — harita pipeline'ı (Python). Kararlar `scenario_2027.toml` dosyasında, nasıl çalıştırılacağı README.md'de.
- `tools/politics/` — siyasi yapı (`politics_2027.toml`), kurumlar (`institutions_2027.toml`: meclis, veto, kurul), politikalar (`policies_2027.toml`), eylemler (`actions_2027.toml`), liderler (`leaders_2027.toml`) ve sesleniş, kanallar, propaganda (`speech_2027.toml`); elle yazılır, `build.py` denetleyip JSON'a çevirir
- `tools/diplomacy/` — diplomasi verisi: ilişkiler, büyük güçler, AB, başlangıç anlaşmaları, yardım, yaptırımlar ve halkların yabancılara bakışı `diplomacy_2027.toml`, krizler ve toprak talepleri `crisis_2027.toml` dosyasına elle yazılır; `build.py` denetler (toplum ve siyaset verisinden sonra) ve JSON üretir
- `tools/military/` — ordu verisi: `download.py` Dünya Bankası asker sayısını indirir, birlik türleri, ordu ayarları, sanayi seviyeleri ve elle yazılan istisnalar `military_2027.toml` dosyasında, `build.py` başlangıç ordusunu kurar ve JSON üretir (harita ve siyaset verisinden sonra)
- `tools/economy/` — ekonomi verisi: `download.py` Dünya Bankası göstergelerini indirir, bütçe ve eksik veriler `economy_2027.toml` dosyasına elle yazılır, `build.py` JSON üretir
- `tools/society/` — toplum verisi pipeline'ı (Python, mapgen'in sanal ortamını kullanır). Varsayımlar `society_2027.toml`, kimlik grupları `identity_2027.toml`, görüşler `opinion_2027.toml` dosyasında, açıklama README.md'de.
- `game/` — Godot 4.8 C# projesi
  - `scripts/Main.cs` — giriş noktası
  - `scripts/Map/` — harita verisi ve kamera
  - `shaders/map.gdshader` — harita çizimi
  - `scripts/Ui/Glossary.cs` — terim açıklamaları (ipucu kutusu)
  - `assets/map/`, `assets/society/`, `assets/politics/`, `assets/economy/`, `assets/diplomacy/`, `assets/military/` — pipeline çıktıları; elle düzenlenmez
  - `assets/text/` — arayüz metinleri (terim açıklamaları `terms_tr.json`, ilk oyun rehberi `guide_tr.json`); elle yazılır
- `core/` — saf C# simülasyon çekirdeği (Godot'ya bağımlı değil)
  - `PaxMind.Core/` — çekirdek kütüphane: `Simulation`, `WorldState`, komutlar, sistemler (`Systems/`, kamuoyu dahil), AI arayüzü, toplum (`People/`), siyaset (`Politics/`), ekonomi (`Economy/`), etkiler (`Modifiers/`)
  - `PaxMind.Runner/` — arayüzsüz çalıştırıcı (performans ve determinizm)
  - `PaxMind.Core.Tests/` — xUnit testleri
- `game/scripts/Sim/GameClock.cs` — simülasyonu gerçek zamanda süren saat (duraklat, hız)
- `PaxMind.slnx` — çekirdek, çalıştırıcı ve testlerin çözümü
- `spikes/PerfSpike/` — atılabilir performans denemesi

## Komutlar

- **Haritayı yeniden üretmek:** `tools/mapgen` içinde `.venv/Scripts/python.exe build.py`
- **Toplum verisini yeniden üretmek:** `tools/society` içinde `../mapgen/.venv/Scripts/python.exe build.py` (ilk sefer önce `download.py`). Harita değişirse bu da yeniden çalıştırılır.
- **Diplomasi verisini yeniden üretmek:** `tools/diplomacy` içinde `../mapgen/.venv/Scripts/python.exe build.py` (harita ve toplum verisinden sonra).
- **Ordu verisini yeniden üretmek:** `tools/military` içinde `../mapgen/.venv/Scripts/python.exe build.py` (ilk sefer önce `download.py`; harita ve siyaset verisinden sonra).
- **Ekonomi verisini yeniden üretmek:** `tools/economy` içinde `../mapgen/.venv/Scripts/python.exe build.py` (ilk sefer önce `download.py`).
- **Siyaset verisini yeniden üretmek:** `tools/politics` içinde `../mapgen/.venv/Scripts/python.exe build.py` (toplum verisinden sonra; kimlik grubu anahtarlarını oradan denetler).
- **Oyunu oynamak:** kökte `powershell -ExecutionPolicy Bypass -File .\Oyna.ps1` (derler, büyütülmüş pencerede açar; F11 tam ekran). Editörden çalıştırırken Game sekmesindeki "Embed Game on Next Play" kapatılmazsa oyun küçük gömülü pencerede açılır.
- **C# derlemek:** `game` içinde `dotnet build PaxMind.csproj`
- **Testler:** kökte `dotnet test core/PaxMind.Core.Tests`
- **Arayüzsüz çalıştırıcı:** kökte `dotnet run --project core/PaxMind.Runner -c Release -- --days 3650 --chaos --verify` (`--report` her ülkenin onayını, güvenini, oy niyetini ve politikalarını yazar; `--chaos` yerine `--ai` AI liderleri koşturur; `--war SRB:KOS:Recognise:kosovo` ilk gün bir savaş başlatıp haftalık izler)
- **Oyunu çalıştırıp ekran görüntüsü almak:** `game` içinde `<godot_console.exe> --path . -- --focus=x,y,zoom --select=id --chaos --days=N --tip=terim --player=TUR --policy=TUR:anahtar --tab=ekonomi (`politika`) --area=meclis (`--tab=dis`, `--area=diplomasi`, `--area=seslenis`, `--area=kriz`, `--demand=SRB:KOS:Recognise:kosovo`, `--area=savas`, `--war=SRB:KOS:Recognise:kosovo`, `--area=ordu`) --closed=news --map=iliskiler (`anlasmalar`, `savas`, `onay`) --guide --units=all (ya da il no; oyuncunun birliklerini seçer) --nodialog --shot=yol.png` (küçük ekran denemesi için `--path .` ardından `--resolution 1280x720`)

## Ortam

- Windows 11, Intel i5-14450HX (16 iş parçacığı).
- **Godot 4.8 .NET (Mono)**, winget ile kuruldu:
  `C:\Users\nadir\AppData\Local\Microsoft\WinGet\Packages\GodotEngine.GodotEngine.Mono_Microsoft.Winget.Source_8wekyb3d8bbwe\Godot_v4.8-stable_mono_win64\`
  (Komut satırı için `..._console.exe`.) Steam sürümü .NET desteklemediği için kullanılmadı.
- **.NET 10 SDK zorunlu** (Godot 4.8 bunu istiyor). .NET 9 SDK da kurulu.
- Godot C# projeleri `Godot.NET.Sdk/4.8.0` ve `net10.0` hedefiyle derleniyor. Godot `.csproj` dosyasını kendisi oluşturmayabilir; gerekirse elle yazılır.
- **Python 3.14.** Harita pipeline'ının sanal ortamı `tools/mapgen/.venv` içinde: geopandas, shapely, pyogrio, pyproj, numpy, pillow, rasterio. Paket listesi `tools/mapgen/requirements.txt`.
- Git deposu: https://github.com/EnderkingTR/Pax-Mind (ana dal `main`).
