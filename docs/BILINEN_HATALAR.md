# Bilinen Hatalar

Görülüp sonraya bırakılan kusurlar. Tasarım kararı bekleyen konular burada değil, TASARIM.md'nin "Açık Sorular" bölümündedir.

- Yeni bir kusur sonraya kalıyorsa buraya yazılır: nerede, ne görünüyor, neden, olası çözüm.
- Düzelince satır "Düzelenler"e tarihiyle taşınır.

## Harita

- [ ] **Sinop ada gibi duruyor.** Yarımadayı karaya bağlayan şerit, haritanın ızgarasına (1,5 km) sığmayacak kadar dar. *Çözüm:* kaynak veride şeridi biraz genişletmek (`tools/mapgen/build.py`); başka dar kıstaklar da taranmalı.
- [ ] **Kızılırmak denize varmadan bitiyor.** Bafra'da nehir çizgisi kıyıdan önce kesiliyor; başka nehir ağızları da olabilir. *Neden:* nehir verisiyle kıyı verisi tam örtüşmüyor. *Çözüm:* kıyıya yakın biten nehir uçlarını denize uzatmak (`terrain.py`).
- [ ] **Nehirlerde çıkıntılar.** En yakın görünümde bazı nehirlerde küçük kalınlaşmalar var (ör. Kızılırmak'ın Çorum–Samsun arası). *Neden:* veride birkaç piksellik yan kollar. *Çözüm:* çok kısa parçaları atmak.
- [ ] **Karanlık köşelerde küçük adlar zor okunuyor.** Lambanın dışında kalan şehir ve il adları koyu zeminde koyu kalıyor. *Çözüm:* adların zeminini oradaki ışığa göre açmak (`CityLayer`).
- [ ] **Kısa kıyı parçalarında ülke adı kalabalığı.** Küçük Balkan ülkelerinde başkent işareti ülke adının üstüne gelebiliyor (Karadağ, Kosova).
- [ ] **Harita kenarda dolanmıyor.** Kamera Bering Boğazı'nda durur; Pasifik'i aşan birliklerin yolu iki kenarda ayrı görünür.
- [ ] **Dev iller.** Yakutistan, Batı Avustralya, Nunavut gibi iller tek parça; ordu orada tek adımda çok yol alır ve işaretler ilin ortasında durur. *Olası çözüm:* gerçek ilçe sınırlarıyla bölmek (açık lisanslı veri olan ülkelerde).
- [ ] **Issız ada illeri ve "MEX:Mexico" lekesi.** Bazı ıssız adalar ayrı il; Meksika'da 20 piksellik adsız bir parça var (`tools/mapgen/world.py`).
- [ ] **Uzaktan bakınca küçük adlar üst üste gelebiliyor** (Arap Denizi, Bengal Körfezi).
- [ ] **Kıyı haritası yaklaşık 256 MB ekran belleği kullanıyor.** Zayıf ekran kartında denenmeli.

## Denge

- [x] **Onay bütün ülkelerde yükseliyordu** (üç yılda %46 → %71). Düzeldi (2026-12-23, TASARIM.md §6.7): halk politikalara alışır, uzun iktidar yıpranır; on yılda ortalama %50.
- [ ] **İlk yıl onay kabarıyor** (%46 → %58, sonra iniyor). Bütün liderler aynı anda yeni politikalara başlıyor.
- [x] **İktidar altıncı yıldan sonra seyrek değişiyor.** Düzeldi (2026-12-23, §6.19): ikinci on yılda 9 yerine 41–42 değişiklik. On yılda 366 seçimde 47 değişiklik, 40'ı ilk beş yılda. *Neden (ölçülmedi):* oy niyeti çoğunlukla görüş uzaklığından geliyor, büyük olan blok hep büyük kalıyor. *Bakılacak yer:* `PublicOpinion` içindeki `BlocSharpness` ve `GovernmentSlope`.
- [x] **Tazminat küçük ülkeyi çökertiyordu** (Abhazya'nın büyümesi −%287). Düzeldi (2026-12-23): alan, kendi GSYH'sinin yılda %3'ünden fazlasını alamaz.
- [x] **Aynı ilde iki savaş kesişince oyun çöküyordu** (`Battles.Fight`). Düzeldi (2026-12-23): birbiriyle savaşta olan en güçlü çift çarpışır.
- [ ] **AI'ın açtığı taleplerin hepsi gerekçesiz.** On yıllık iki ölçümde soydaş ya da kaybedilmiş toprak talebi çıkmadı. *Neden:* soydaş, o ülkede bize çok sıcak bakan kimlik grubu demek (`Claims.KinShare`); bu bakış az sayıda grup için yazılı. Birbirine soğuk bakan komşulara bakıldığında yalnızca Filistin–İsrail'de soydaş çıktı. *Çözüm:* grupların yabancılara bakışını yazmaya devam etmek (`diplomacy_2027.toml`) ya da kimlik gruplarına ortak bir halk anahtarı vermek.
- [ ] **Alınan tazminat birkaç yıl büyümeyi biraz düşürüyor.** Ekonomi modeli gelen parayı bütçe fazlası sayıyor, fazla da talebi kısıyor. *Çözüm:* dışarıdan gelen geliri uyarı hesabından ayırmak (`EconomyModel`).
- [x] **Borç sarmalı ekonomiyi sonsuza götürüyor.** Düzeldi (2026-12-23, TASARIM.md §6.9.1). 300 yıllık üç koşuda (2026-12-23) 45.–47. yılda önce Cezayir, sonunda 14–16 ülke sayı olmaktan çıkıyor (NaN). Çöküş çok daha erken başlıyor: bir koşuda Afganistan'ın ekonomisi ilk on yılda neredeyse sıfırlanıyor (bunun nedeni borç değil, üst üste binen yaptırımlardı), Küba 20. yılda üçte bire iniyor. *Neden (koddan okundu, denenmedi):* eski borcun faizi de bütçe açığı sayılıp enflasyonu besliyor, borç arttıkça bu etki de büyüyor; hiçbir fren yok (`EconomyModel.Next`). *Olası çözüm:* faizi canlandırma etkisinden ayırmak, borcun bir sınırında temerrüt ve kemer sıkma.
- [x] **Büyüme hiç yavaşlamıyor.** Düzeldi (2026-12-23, §6.9.1). Ortanca ülke 100 yılda 50 katına, 300 yılda milyonlarca katına çıkıyor; ortanca büyüme %3,4'ten %6'ya yükseliyor. *Olası çözüm:* ülke zenginleştikçe büyümenin yavaşlaması, politika ve bina etkisinin kalıcı büyüme yerine bir seferlik düzey artışı olması.
- [x] **Dünya yirmi yılda donuyor.** Düzeldi (2026-12-23, kuşaklar, TASARIM.md §6.19). 195 ülkenin 140'ında lider 300 yıl boyunca aynı kişiydi, anlaşmalar sıfıra yakına iniyordu.
- [x] **İlişki kayıtları birikiyor.** Düzeldi (2026-12-23, §6.19): eski izler siliniyor, sayı ~60 binde duruyor.
- [x] **Savaş ilk on yıldan sonra çok seyrek.** Düzeldi (2026-12-23, TASARIM.md §6.16.2). Meclise giden savaş önergeleri hep boşa düşüyordu: oylama gelmeden krizin süresi doluyor, lider geri adım atmış sayılıyordu. Üç dünyada 100 yılda 30, 4 ve 17 savaş ilanı var.
- [x] **Aynı iki ülke aynı savaşı tekrarlıyor.** Azaldı (2026-12-23, TASARIM.md §6.15). Bozdurulan anlaşma hemen yeniden imzalanabiliyordu ve lider önceki savaşı hesaba katmıyordu. Üç dünyada 100 yılda 51 savaşın 21'i Fas–Batı Sahra'ydı, şimdi 36'nın 9'u.
- [x] **Uzak ve ilgisiz ülkeler ara sıra savaşıyor.** Düzeldi (2026-12-23, §6.15). Son ölçümde komşu olmayanlar arasında savaş yok; sınırlı çatışma 100 yılda birkaç kez çıkıyor.
- [ ] **Dünya yüzyıllar içinde kutuplaşıyor.** Ülkelerin görüşleri birbirinden uzaklaşıyor, yaptırımlar 40. yılda ~190 iken 300. yılda ~1.350. İlk yüzyılda belirgin değil.
- [ ] **Hindistan'da seçim fazla tek taraflı bitebiliyor** (543 sandalyenin 496'sı; onay düzeltmesinden önce 510). *Neden:* çoğunluk sisteminin küp kuralı.
- [x] **Enflasyon kalıcı olarak değişmiyordu.** Düzeldi (2026-12-24, TASARIM.md §6.9.2): merkez bankası bağımsızlığı ve kalıcı bütçe disiplini yerleşik enflasyonu indirir.
- [x] **İşsizlik kalıcı olarak pek değişmiyordu.** Düzeldi (2026-12-24, TASARIM.md §6.9.3): eğitim ve çalışma hayatı politikaları yerleşik işsizliği kaydırır.
- [x] **Neredeyse her ülke asgari ücreti yükseltiyordu** (on yılda 195 ülkenin 175'i). Düzeldi (2026-12-24, TASARIM.md §6.9.3): on yılda ülkelerin %46–48'i yükseltiyor, %10–11'i indiriyor.
- [x] **Neredeyse her ülke servet vergisi koyuyor ve kurumlar vergisini yükseltiyordu** (on yılda %96 ve %90). Düzeldi (2026-12-24, TASARIM.md §6.9.4).
- [ ] **Bazı politikalarda bütün liderler aynı yöne gidiyor.** On yılda ülkelerin yüzde kaçı: yolsuzlukla mücadele 100, mülteci geri gönderme 85, savunmada kesinti 74, emeklilikte kesinti 73, sınır duvarı 72. *Neden:* yolsuzlukla mücadelenin bedeli yalnızca partinin küsmesi; mülteci az olan ülkede geri göndermenin karşı çıkanı yok; kesintilerin bütçe kazancı oy kaybından büyük. *Olası çözüm:* sınır ve mülteci politikalarının etkisini ülkedeki göçmen payına, savunma kesintisini komşu tehdidine bağlamak; yolsuzlukla mücadeleyi yolsuzluğun çok olduğu ülkede partiye daha pahalı yapmak. Ölçüm: `--weigh all` (başlangıçta nedenler) ve `--century` (yıllar içinde).

## Metin

- [x] **Gazete, adı tireyle biten ilde çöküyordu** (Guyana). Düzeldi (2026-12-23): beş Guyana ili elle yazıldı, ekler boş kelimede de çalışıyor.
- [ ] **Bazı savaş metinlerinde il adları Türkçe değil.** Çekirdeğin yazdığı "Cephede ilerleme: …" gibi metinler kaynak adı kullanıyor (`Conflict/Wars.cs`).
- [ ] **Türkçe il adları taslak.** Arapça, Farsça ve Balkan adları gözden geçirilmeli (`province_names_tr.json`). Dünyanın geri kalanındaki 2.059 ad kurallarla temizlendi, okunmadı (`province_names_draft_tr.json`); bazıları iki kez geçiyor (Uruzgan, Mbarara, Üsküp).

## Arayüz

- [x] **Çoğu ülkenin bayrağı yoktu.** Düzeldi (2026-12-23, TASARIM.md §12.24).
- [ ] **İlişkinin nedenleri toplamı vermiyor.** Diplomasi ekranı yalnızca sonradan olanları listeliyor; başlangıçtaki ilişki ayrı satır olarak yok.
- [ ] **P kısayolu** elle denenmedi.
- [x] **Yazı tipi klasöründe eksik ve fazlalık.** OFL lisans metinleri eklendi (2026-12-23). Kullanılmayan IBMPlexSans ve Spectral dosyaları git'e ve pakete girmiyor.
- [ ] **Küçük pencerede denenmedi.** `project.godot` pencereyi büyütülmüş açtığı için `--resolution` ve `--windowed` etkisiz; önce bunu aşan bir seçenek gerekiyor.

## Düzelenler

- [x] **2026-12-23 — Büyük iller düz çizgilerle bölünüyordu** (ABD, Kanada, Avustralya, Rusya…). Otomatik bölme kaldırıldı (TASARIM.md §9.4).
- [x] **2026-12-22 — Hükümet, muhalefetin savunma kesintisine evet diyordu** (Türkiye, 600/600). Hükümet bloğu tasarrufu sayıyor, ordunun tepkisini saymıyordu; artık güç odaklarının öfkesi de oyuna giriyor (TASARIM.md §6.13).
- 2026-12-22: Meclis görünümünde uzun blok adları kesiliyordu (TASARIM.md §12.12).
- 2026-12-22: Kıyı ve sınırlar yakında basamaklıydı; oyuncunun kırmızı çerçevesi bir kalın bir inceydi (TASARIM.md §12.9).

## Sistemlerin bilinen eksikleri

Bunlar TASARIM.md'de ilgili sistemin yanında ve "Açık Sorular"da duruyor: harita §9.3, savaş ve barış §6.16, ordu §6.17, binalar §6.18.
