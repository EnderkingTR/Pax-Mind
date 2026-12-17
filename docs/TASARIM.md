# Pax Mind — Tasarım Notları

> Yaşayan doküman. Kararlar değiştikçe güncellenir. Kısa bağlam ve çalışma kuralları için kök dizindeki `CLAUDE.md`'ye bak.
> Son güncelleme: 2026-12-17

---

## 1. Vizyon

Küçük çaplı ama stratejik ve teknik derinliği olan, 2D, gerçek dünya haritası üzerinde geçen bir büyük strateji oyunu. **Odak fetih değil, siyaset:** bir devletin varlığının temeli olan milletin kendisi, iç politika ve ülkeler arası nüfuz mücadelesi.

**Sektördeki açık:** Age of History 3, HOI4 gibi oyunlarda NPC'ler bir süre sonra tekrar eden kalıplarla davranıyor ve gerçek dünyayla tutarsız kararlar veriyor.
Örnek (AoH3): Küçük bir devlet, arkasındaki güçlü müttefike güvenip tek başına alamayacağı bir ülkeye saldırıyor, işgali müttefik yapıyor ve toprakları da müttefik alıyor. Gerçek bir lider bu savaşı önceden pazarlıksız açmazdı.

**Hedef:** Yapay zekâ ülkelerin gerçek liderler gibi davrandığı, öğrenmesi kolay ama ustalaşması zor bir oyun.

## 2. Temel Prensipler

1. **Gerçekçi AI:** NPC'ler "kim zayıf?" diye değil, "bu kararın bana, iktidarıma ve müttefiklerime maliyeti ne?" diye düşünür.
2. **Herkes aynı kurallara tabidir:** AI ülkeler de oyuncuyla aynı iç politika, toplum ve ekonomi sistemlerinden geçer. AI liderleri de iktidarda kalmak zorundadır. AI için kural esnetmek veya hile yok.
3. **Öğrenmesi kolay, ustalaşması zor:** Az sayıda sistem ve kaynak, ama bunların birbiriyle etkileşimi derin. Ustalık, karşı tarafın teşviklerini okumaktan ve manipüle etmekten gelir; daha fazla buton ezberlemekten değil.
4. **Ortaya çıkan davranış, senaryolaştırılmış davranış değil:** Örneğin Türkiye'deki Z kuşağı ile yaşlı kesim arasındaki siyasi zıtlık elle yazılmaz. Başlangıç verisinden (değerler, medya alışkanlıkları, ekonomik durum) kendiliğinden ortaya çıkar.
5. **Hafiflik ve performans:** Düşük sistem gereksinimi, 2D. Tüm dünya modunda bile akıcı olmalı. Bkz. Bölüm 10.
6. **Yapay zekâ ile yapılmış görünmemek (KRİTİK):** Sanat, metin ve arayüzde "AI slop" ve klişe AI kalıplarından uzak durulur. Bkz. Bölüm 12.
7. **Gerçek dünyaya sadakat:** Ülke, eyalet ve il sınırları gerçek veriden gelir (AoH3'teki gibi uydurma bölgeler yok).

## 3. Kesinleşen Kararlar

| Konu | Karar | Not |
|---|---|---|
| Başlangıç dönemi | **Günümüz.** Başlangıç tarihi **1 Ocak 2027** | Tarih sabit; harita verisi çıkıştan önce ileri alınabilir. |
| Oyuncu rolü | **İki oyun modu:** (a) Lider/İktidar modu, (b) Devlet modu | Bkz. Bölüm 5. |
| Oyunun odağı | **Siyaset ve iç işler**, fetih ikincil | Toplum modeli oyunun merkezinde. Bkz. Bölüm 6. |
| Zaman akışı | **Duraklatılabilir gerçek zaman** (öncelik). **Sıra tabanlı** mod ileride, oyun başında seçilebilir | Çekirdek tick tabanlı ve ortak, bkz. Bölüm 10. |
| Oyunun içinde LLM | **Kullanılmaz** | AI kurallara ve modellere dayalı, deterministik. Ulusa sesleniş de yapılandırılmış, bkz. Bölüm 8. |
| Harita | 2D, gerçek sınırlar, ID-map ve shader yaklaşımı | Bkz. Bölüm 9. |
| İlk prototip bölgesi | **Balkanlar, Orta Doğu, Mısır, Moldova** | Kafkasya, Sudan ve Libya dışarıda. Ülke listesi §9.1. |
| Tartışmalı bölgeler | **Fiili kontrol, talepler ayrı katmanda, işgal sahipliği değiştirmez** | Ayrıntılar `docs/TARTISMALI_BOLGELER.md`. |
| Yer adları | **Oyuncunun ülkesine göre** | Örneğin "KKTC" veya "işgal altındaki bölgeler". |
| Oyun motoru | **Godot 4.8 .NET** | Kesinleşti. .NET 10 gerekiyor. |
| Simülasyon dili | **C#**, motordan bağımsız çekirdek | Kodu Claude yazar, kullanıcı yönlendirir ve inceler. |
| Altyapı | **Esnek ve modüler:** yeni sistemler zamanla eklenebilir | Bkz. Bölüm 10.2. |

## 4. AI Tasarımı

### 4.1 Selectorate Theory (Bueno de Mesquita, *The Dictator's Handbook*)
- Her liderin birinci önceliği iktidarda kalmaktır.
- Her rejimin bir **kazanan koalisyonu** vardır (ordu, oligarklar, parti, seçmen...). Koalisyonun genişliği davranışı belirler.
- Diktatörlük ve demokrasi aynı durumda farklı karar verir. Çeşitlilik rastgele kişilik özelliklerinden değil **yapıdan** gelir.
- Kazanan koalisyon, toplum modelindeki kesimlerden oluşur (Bölüm 6). Bu ikisi aynı sistemin parçasıdır.

### 4.2 Savaşın Rasyonel Açıklamaları (Fearon, 1995)
Savaş iki taraf için de pahalıdır; normalde pazarlıkla çözülmesi gerekir. Savaş yalnızca şu durumlarda çıkar:
1. **Bilgi asimetrisi:** Taraflar birbirinin gücünü yanlış biliyordur (blöf, gizlenen güç).
2. **Taahhüt sorunu:** Taraflar birbirinin sözüne güvenemez.
3. **Bölünemezlik:** Paylaşılamayan bir şey vardır (kutsal şehir, başkent).

AI önce pazarlık yapar, savaş son seçenektir. Oyuncu bilgiyi ve inandırıcılığı manipüle edebilir: blöf, caydırıcılık, güvenilirlik inşası.

### 4.3 Koalisyon Sözleşmeleri (AoH3 sorununun çözümü)
- Küçük devlet, büyük müttefikinden önceden **garanti** almadan savaş açmaz.
- Büyük devlet savaşa girmeden önce **payını pazarlık eder**: "Kuzey eyaletleri benim, güney senin."
- **İşgal, ilhak demek değildir.** Barış konferansındaki paylaşım üç şeye göre yapılır: sözleşme, savaşa katkı ve o anki pazarlık gücü.
- Sözleşmeyi çiğnemek mümkündür ama **itibar maliyeti** vardır ve diğer AI'lar bunu hatırlar.

### 4.4 Hafıza ve Algı
- Her AI'ın diğer ülkeler hakkında kendi **inançları** vardır: "Güçlü mü? Saldırgan mı? Sözünü tutar mı?"
- Bu inançlar **yanlış olabilir.** Yanlış algıdan doğan savaşlar oyunun en gerçekçi anları olur.
- Kırılan sözler, yardımlar ve ihanetler kalıcı hafızada tutulur.

### 4.5 Açıklanabilir AI
- Diplomatik mesajlar ve istihbarat raporları AI'ın gerekçesini oyuncuya sızdırır.
  Örnek: *"Ankara büyükelçisi, hükümetin ordu içindeki baskı nedeniyle geri adım atamayacağını ima etti."*
- Oyuncu AI'ı okuyabiliyorsa AI akıllı hissettirir; okuyamıyorsa rastgele hissettirir.
- Geliştirici için ayrı bir debug görünümü olur: "Bu AI bu kararı neden verdi?"

### 4.6 Teknik Yaklaşım
- Utility AI ve basit planlama (GOAP/HTN benzeri). Oyunun içinde LLM yok.
- Deterministik: Aynı seed ve aynı komutlar her zaman aynı sonucu verir.
- **Ölçerek geliştirme:** Arayüzsüz modda binlerce AI'a-karşı-AI oyunu koşturulur, sonra istatistik çıkarılır. Örnek sorular: "Kaç anlamsız savaş açıldı?", "Sözleşmelerin yüzde kaçı tutuldu?"

## 5. Oyun Modları ve Oyunun Bitişi

Civ tarzı çoklu zafer koşulları **uygun değil**. Bunun yerine:

- **Sabit zaman penceresi:** Örneğin 25–30 yıllık bir dönem. Kesin süre açık soru.
- **Ulusal hedefler:** Oyun başında seçilir. Örnekler: bölgesel hegemonya, ekonomik yükseliş, kayıp toprakların geri alınması, tarafsızlığın korunması. Dönem sonunda "tarihin değerlendirmesi" skor olarak çıkar.
- **Dünya fethi** teknik olarak mümkündür ama aşırı yayılma, isyan ve karşı koalisyonlar yüzünden neredeyse imkânsızdır.

### 5.1 Lider/İktidar Modu
- Oyuncu bir **rejimi/lideri** yönetir. Oyun fetihten çok **politika ve siyaset** üzerine kuruludur.
- Darbe, devrim, seçim kaybı veya iç savaşla iktidarı kaybedersen oyun biter.
- Kazanan koalisyonu ve toplumun farklı kesimlerini yönetmek oyunun merkezindedir. Ulusa sesleniş gibi araçlar bu modun temel parçasıdır.

### 5.2 Devlet Modu
- Oyuncu **soyut ve kalıcı bir devleti** yönetir. Liderler değişir, oyuncu devam eder.
- Oyun yalnızca devlet yıkılırsa biter.
- İç politika ve toplum modeli burada da tam olarak çalışır. Fark şu: iktidar kaybı oyunu bitirmez, ama hükümet değişince politikalar ve kısıtlar da değişir.

İki mod aynı simülasyonu paylaşır; fark kayıp koşulunda ve oyuncunun hangi kısıtları doğrudan hissettiğindedir.

## 6. Toplum Modeli (Milletin Kendisi)

Bir devletin varlığının temeli millettir. Millet tek bir blok değil, birbirinden farklı düşünen **kesimlerden** oluşur.

### 6.1 Kesimler (Segments)
Her ülkenin nüfusu, birkaç eksenin kesişimiyle tanımlanan kesimlere bölünür. Taslak eksenler:
- **Yaş grubu:** 15–29, 30–44, 45–64, 65+
- **Eğitim:** düşük, orta, yüksek
- **Yerleşim:** kentsel, kırsal
- **Kimlik grubu** (yalnızca anlamlı olduğu ülkelerde): etnik veya mezhepsel (örneğin Irak'ta Sünni, Şii, Kürt)

Ülke başına yaklaşık 24–100 kesim olur. Kesimler **ülke seviyesinde** tutulur, il seviyesinde çoğaltılmaz. Her kesimin hangi illerde ne oranda yaşadığını gösteren bir **bölgesel dağılım** vektörü vardır. Bölgesel huzursuzluk ve seçim haritaları bu vektörden hesaplanır.

### 6.2 Bir Kesimin Taşıdığı Veriler
- **Büyüklük** ve demografik değişim (doğum, ölüm, göç, yaşlanma, eğitim)
- **Maddi durum:** gelir, işsizlik, refah
- **Değerler:** birkaç eksenli bir ideoloji vektörü (taslak: ekonomik sol/sağ, muhafazakâr/liberal, milliyetçi/küreselci, otoriter/özgürlükçü)
- **Hükümete güven** ve **liderin onay oranı**
- **Medya alışkanlıkları:** televizyon, sosyal medya, basılı medya, ağızdan ağıza. Gençler sosyal medyada, yaşlılar televizyonda.
- **Talepler:** bu kesimin en çok önemsediği konular (ekonomi, güvenlik, özgürlükler, din, göç...)
- **Siyasi aktivizm:** protesto, oy verme ve örgütlenme eğilimi

Kuşaklar arası zıtlık bu verilerden kendiliğinden doğar: farklı değerler, farklı medya kaynakları ve farklı ekonomik koşullar.

### 6.3 Devlet Göstergeleri
Ülke düzeyindeki göstergeler kesimlerden **toplanarak** hesaplanır, ayrıca tutulmaz:
- Refah seviyesi
- Eğitim düzeyi
- Ekonomik düzey (GSYH, kişi başı gelir, işsizlik, enflasyon)
- Suç oranı
- İstikrar ve meşruiyet

### 6.4 Yavaş Değişkenler ve Zaman Ufku
- Eğitim, suç ve demografi gibi değişkenler **yavaş** değişir ve gecikmeli tepki verir. Bir eğitim reformu 10–15 yıl sonra meyve verir.
- Bu, temel stratejik gerilimi yaratır: demokrasilerdeki bir lider seçimi kazanmak için kısa vadeli düşünmek ister, ama ülke uzun vadeli yatırımla güçlenir.

### 6.5 Güç Merkezleri (devlet içindeki rakip otoriteler)

Bir ülke tek bir yönetimden oluşmak zorunda değil. Bir ülkenin içinde birden çok **güç merkezi** olabilir. Her güç merkezinin şunları vardır:
- kendi lideri ve AI'ı
- kendi kazanan koalisyonu
- kendi toprağı ve (varsa) silahlı gücü
- bir **özerklik düzeyi**

Güç merkezleri **aynı halkın desteği için yarışır**. Aynı kesimler, birine ya da diğerine onay verir.

Özerklik düzeyleri:

| Düzey | Anlamı | Örnekler (başlangıç) |
|---|---|---|
| Zayıf özerk | Merkezî hükümete bağlı, ama yerelde fiilen söz sahibi | Suriye kuzeydoğusundaki Kürt güçleri, Süveyda |
| Güçlü özerk | Anayasal özerklik: kendi meclisi ve güvenlik gücü var | Irak Kürt Bölgesi, Sırp Cumhuriyeti, Gagavuzya |
| Yarı bağımsız rakip | Kâğıt üzerinde aynı çatı altında, pratikte bağımsız kararlar alıyor | Hamas (Filistin içinde) |
| Ayrı fiili devlet | Ayrı ülke olarak oynanır, tanınma değeri taşır (TARTISMALI_BOLGELER K3) | KKTC, Transdinyester, Sana yönetimi (Husiler) |

Özerklik düzeyi oyun içinde değişebilir: özerklik genişler, merkez yeniden kontrol kurar, ayrılık olur ya da uzlaşma sağlanır. Tek bir genel mekanik, Filistin, Irak, Bosna, Suriye ve Moldova'daki birbirinden çok farklı durumları karşılıyor. İleride yeni bölgeler eklendiğinde de aynı mekanik kullanılacak.

**Kapsam uyarısı:** İlk sürümde yalnızca Filistin (Filistin Yönetimi ve Hamas) tam olarak modellenir. Diğer güç merkezleri sade bir özerk bölge olarak başlar.

## 7. Bilgi Savaşı ve Dış Müdahale

Ülkeler birbirinin iç işlerine karışabilir. Modern çağın ana aracı bilgidir.

### 7.1 Bilgi Alanı
- Her ülkenin bir **bilgi alanı** vardır. Bu alan kanallardan oluşur: devlet medyası, bağımsız medya, sosyal medya platformları.
- Her kanalın her kesime **erişimi** farklıdır (Bölüm 6.2'deki medya alışkanlıkları).
- Devletler kendi bilgi alanlarını şekillendirebilir: sansür, platform yasakları, devlet medyasına yatırım. Bunların da maliyeti vardır. Örneğin bir sosyal medya yasağı gençleri öfkelendirir ve ekonomiye zarar verir.

### 7.2 Propaganda Operasyonları
- Bir ülke, başka bir ülkenin belirli bir **kanalı** üzerinden belirli bir **kesimi** hedefleyerek bir **anlatı** yayabilir. Örnek: "X ülkesindeki kentli gençleri, sosyal medya üzerinden hükümete karşı kışkırt."
- **Etkinliği belirleyenler:** hedef kesimin eğitim düzeyi, kurumlara güveni, kanalın erişimi, hedef ülkenin karşı istihbarat kapasitesi ve basın özgürlüğü.
- **Geri tepme:** Operasyonlar ifşa olabilir. İfşa diplomatik skandala yol açar ve hedef toplumu operasyonu yapan ülkeye karşı birleştirebilir.
- AI ülkeler de aynı araçları kullanır ve aynı riskleri taşır.

## 8. Ulusa Sesleniş

Lider ulusa seslenebilir ve **ne söylediği önemlidir.** Oyunun içinde LLM olmadığı için konuşma serbest metin değil, yapılandırılmış bir seçimdir:

- **Konu:** ekonomi, güvenlik, dış politika, değerler...
- **Tutum:** konu hakkında ne söylendiği
- **Ton:** birleştirici veya kutuplaştırıcı. Kutuplaştırıcı ton tabanı güçlendirir ama karşı kesimleri uzaklaştırır.
- **Hedef kitle:** konuşmanın kime yönelik olduğu
- **Vaatler:** Verilen her söz bir **taahhüt** olarak kaydedilir. Tutulmayan söz güvenilirliği düşürür. Bu, AI tasarımındaki taahhüt ve itibar mantığıyla aynı sistemdir.

Her kesim konuşmaya kendi değerleri, talepleri ve liderin geçmişteki güvenilirliğine göre tepki verir. Arayüzde ortaya çıkan konuşma metni, seçimlerden oluşturulan kısa ve kuru bir metindir.

## 9. Harita

- **Ülke ve eyalet sınırları:** Natural Earth (public domain). Admin-1 seviyesinde dünya genelinde yaklaşık 4.500 bölge var.
- **Şehirler:** GeoNames.
- **Başlangıç verileri:**
  - Nüfus ve GSYH: Dünya Bankası (CC BY 4.0, atıf gerekir)
  - Yaş yapısı: BM Dünya Nüfus Beklentileri (lisansı kontrol edilecek)
  - Değerler ve tutumlar: World Values Survey (ticari kullanım lisansı **kontrol edilecek**)
  - Suç: UNODC
- **Pipeline:** Python (geopandas, shapely) ile veri işlenir ve bir **province ID map** üretilir: her bölgenin benzersiz bir renkle kodlandığı bir görüntü. Godot'da bir shader bu görüntüden siyasi renkleri ve sınırları çizer (Paradox yöntemi, hafif).
- **Hassas konular:**
  - Tartışmalı bölgeler: Ayrıntılı liste ve önerilen kurallar `docs/TARTISMALI_BOLGELER.md` dosyasında, karar bekliyor. Bir ilke belirlenmeli, örneğin "fiili kontrol". İlk prototip bölgesi bu tür bölgelerle dolu: Kosova, Kuzey Kıbrıs, İsrail ve Filistin toprakları, Golan, Suriye'deki kontrol bölgeleri, Kürt bölgeleri. Harita pipeline'ından **önce** karara bağlanmalı. Güncel durum o tarihte kontrol edilecek.
  - Gerçek liderler: Yaşayan liderlerin isim ve yüzleri **kullanılmaz**. Kurgusal liderler veya yalnızca unvanlar kullanılır.
  - Gerçek siyasi partiler: İsimleri kullanılmaz. Partiler ideoloji vektörleri üzerinden kurgusal olarak temsil edilir.

### 9.1 Prototip Ülke Listesi (öneri)

- **Balkanlar ve Doğu Avrupa:** Slovenya, Hırvatistan, Bosna-Hersek, Sırbistan, Karadağ, Kosova, Arnavutluk, Kuzey Makedonya, Bulgaristan, Romanya, Yunanistan, Moldova, Transdinyester
- **Anadolu ve Doğu Akdeniz:** Türkiye, Kıbrıs, KKTC
- **Levant:** Suriye, Lübnan, İsrail, Filistin, Ürdün
- **Mezopotamya ve İran:** Irak, İran
- **Arap Yarımadası:** Suudi Arabistan, Kuveyt, Bahreyn, Katar, BAE, Umman, Yemen Cumhuriyeti, Sana yönetimi
- **Kuzey Afrika:** Mısır

Toplam 33 ülke. Macaristan ve Ukrayna gibi sınır komşuları harita kenarında kalır.

### 9.2 Harita Dışı Güçler

**ABD, Rusya, Avrupa Birliği ve Çin** haritada toprağı olmayan, oynanamayan güçler olarak yer alır. Bölgedeki gerçek dengeler bunlar olmadan kurulamaz:
- İsrail ve Körfez, ABD olmadan
- Transdinyester ve Sırbistan, Rusya olmadan
- Balkanlar, AB olmadan

**Elinde tuttukları:**
- Haritadaki her ülkeyle bir ilişki satırı. Aynı ilişki sistemini kullanır: görüş, güven, gerilim, hafıza.
- Ülke başına bir **çıkar ağırlığı:** "Bu ülkenin hangi tarafta durması benim için ne kadar önemli?"
- **Kırmızı çizgiler:** Örneğin ABD için İsrail'in güvenliği; Rusya için Transdinyester'deki varlığı.
- Bir **dış politika bütçesi:** Yardım ve operasyonlar için sınırlı kaynak.
- Bir **iç irade** değeri: Toplum modeli yok. Bunun yerine "bu güç şu an dış meselelerle ne kadar ilgilenmeye istekli?" sorusuna karşılık gelen tek bir değer var. Zamanla değişebilir; örneğin ABD'de seçimler.
- Kendi aralarında güç rekabeti gerilimi: ABD–Rusya, ABD–Çin, AB–Rusya.

**Kullandıkları araçlar** (haritadaki ülkelerle aynı komut sistemi):
- ekonomik ve askerî yardım
- yaptırım
- askerî üs ve varlık (örneğin ABD'nin Katar, Bahreyn ve İncirlik'teki varlığı; Rusya'nın Transdinyester'deki birlikleri)
- diplomatik baskı ve arabuluculuk
- propaganda

**AI'ları:** Aylık ve sade. Çıkar ağırlığına göre en önemli ülkelere kaynak dağıtır, kırmızı çizgi ihlallerine tepki verir. Toplum modeli olmadığı için performans maliyeti ihmal edilebilir.

**AB'nin iki rolü var:** Hem harita dışı bir güç, hem de üyeleri haritada olan bir **örgüt**. Haritadaki üyeler (Slovenya, Hırvatistan, Romanya, Bulgaristan, Yunanistan, Kıbrıs) AB kararlarını etkiler. Örneğin dış politikada oybirliği gerektiği için Kıbrıs veya Yunanistan, Türkiye ile ilgili bir kararı veto edebilir. Aday ülkeler de (Sırbistan, Karadağ, Arnavutluk, Kuzey Makedonya, Bosna, Moldova, Türkiye) üyelik süreciyle AB'ye bağlanır. Bu, zengin bir diplomasi alanı.

**Örgütler:** NATO, Arap Birliği, Körfez İşbirliği Konseyi ve İslam İşbirliği Teşkilatı gibi yapılar ayrı bir kavram olarak ileride eklenecek: üyelik, ortak karar ve karşılıklı yükümlülük. Prototipin ilk sürümünde yalnızca AB'nin örgüt rolü ve NATO'nun karşılıklı savunma maddesi düşünülüyor.

**Birleşik Krallık:** Kıbrıs'taki üslerin (Ağrotur ve Dikelya) sahibi olarak **pasif bir veri varlığı.** AI'ı yok, ileride gerekirse beşinci harita dışı güç olur.

### 9.3 Harita Prototipi: İlk Sürüm (2026-12-17)

**Pipeline:** `tools/mapgen/`
- `download.py` Natural Earth verisini indirir.
- `build.py` haritayı üretir.
- Elle verilen tüm kararlar `scenario_2027.toml` dosyasında: ülkeler, il birleştirmeleri, ayrılıkçı bölgeler, Yemen bölünmesi, Golan ve Doğu Kudüs kesimleri, işgaller, güç merkezleri.

**Çıktılar:** `game/assets/map/` altında üç dosya:
- `provinces.idmap`: il kimliği haritası, 0,17 MB
- `provinces.json`: iller; sahip, kontrol eden, işgal oranı, güç merkezi, alan, komşular
- `countries.json`: ülkeler

**Harita:** 4096×3140 piksel, Lambert konik projeksiyon, piksel başına 1,52 km.
- 528 oynanabilir il ve 40 harita dışı birim. (Bölmeden önce 453 ildi.)
- Komşuluk ilişkileri rasterdan hesaplanıyor.

**Godot tarafı:** `game/`
- Tek bir shader haritayı çiziyor. İl kimliği dokusu ve 256×256'lık arama dokuları kullanılıyor.
- Harita modunu değiştirmek, haritanın kendisini değil yalnızca arama dokusunu değiştirmek demek.
- Sınırlar her yakınlaştırma seviyesinde bir ekran pikseli kalınlığında. Ülke sınırları koyu, il sınırları açık.
- İşgal, işgalcinin renginde çapraz tarama ile gösteriliyor. Taramanın yoğunluğu işgal oranına göre artıyor.
- Kullanıcı etkileşimi: tekerlekle imlece doğru yakınlaştırma; sağ ya da orta tuşla sürükleyerek veya WASD ile kaydırma; il üzerine gelme ve tıklayıp seçme; seçili il için bilgi paneli.
- Geliştirme için komut satırı seçenekleri: `-- --focus=x,y,zoom --select=id --shot=dosya.png`.

**Büyük illerin bölünmesi (2026-12-17):**
- **Neden:** Bazı iller çok büyüktü; örneğin Suudi Arabistan'ın Doğu Bölgesi 553 bin km²'ydi. 60 bin km²'den büyük 28 il bölündü ve oynanabilir il sayısı 453'ten 528'e çıktı.
- **Senaryo dosyasında tanım:** Her parça `scenario_2027.toml` içindeki `[[split]]` bölümünde bir merkezle tanımlanıyor; merkez, gerçek bir kasabanın koordinatı. İlk parça ilin adını ve il merkezini koruyor.
- **İlçe verisi olan ülkeler (karma yöntem):** Mısır, Yemen, Irak ve Suriye'de geoBoundaries ilçe sınırları kullanılıyor; lisansları CC BY 3.0 IGO. Ürdün'ün verisi kamu malı, indiriliyor ama henüz bölünecek il yok. Her ilçe en yakın merkeze bütün olarak bağlanıyor, böylece yeni sınırlar gerçek ilçe sınırları oluyor. Bir ilçenin içine birden fazla merkez düşerse yalnızca o ilçe kendi içinde bölünüyor (örneğin Mısır'daki Dahla ilçesi).
- **İlçe verisi olmayan ülkeler:** Suudi Arabistan, İran, Umman ve BAE'de il, merkezlerin ortasından geçen çizgilerle (Voronoi) bölünüyor. Bu sınırlar gerçek idari sınır değil. Bu ülkeler için ticari kullanıma uygun açık lisanslı ilçe verisi yok: Suudi ve İran verisi OpenStreetMap kaynaklı ve paylaşımlı-aynı lisans (share-alike) şartı taşıyor, Umman'ın lisansı belirsiz, BAE'nin verisi yok.
- **Yeni il:** Sokotra (Suqutra) Hadramut'tan ayrıldı; 2013'ten beri ayrı bir valilik.
- **Hâlâ büyük kalan iller tamamen ıssız kum denizleri:** Rub'ül Hali 170 bin km², Gilf Kebir 126 bin, Dahla 119 bin, Şeybe ve Yabrin 107'şer bin. Buraları daha fazla bölmek oynanışa bir şey katmaz.
- **Natural Earth'teki bir sınır hatası:** Firdevs, Güney Horasan yerine Razavi Horasan'ın içinde. Bu yüzden Güney Horasan'ın kuzey parçasının merkezi Kayen yapıldı.
- **Atıf zorunlu:** CC BY lisansı, oyunda bir kaynaklar ekranı ister. Atıf metni `provinces.json` dosyasının `meta.attribution` alanında duruyor.

**Bilinen eksikler ve sonraki işler:**
- ~~İl büyüklükleri dengesiz.~~ **Çözüldü:** 60 bin km²'den büyük 28 il bölündü; aşağıdaki "Büyük illerin bölünmesi" bölümüne bak.
- **İl adları İngilizce ya da yerel yazımla.** Türkçe adlar ve bakış açısına göre adlandırma (TARTISMALI_BOLGELER §5) henüz yok.
- **Kısmi işgaller il bölünerek değil, oranla gösteriliyor** (Gazze, Batı Şeria, Kuneytra, Güney Lübnan). Haritada gerçek hatları göstermek K8 kapsamında ileride yapılacak.
- **Bazı veriler doğrulanmalı:** Yemen cephesi valilik düzeyinde ve yaklaşık. İşgal oranları da tahmini. Doğrulanacaklar Açık Sorular'da.
- **Deniz bölgeleri ve deniz komşulukları yok.** Kıbrıs, Bahreyn ve adalar şimdilik kara yoluyla bağlı değil.
- **Sanat yönetimi uygulanmadı.** Renk paleti geçici, yumuşak ve baskı tarzı. Kâğıt dokusu ve tipografi sonra gelecek.
- **Sınırlar yakınlaşınca pikselli görünüyor.** Gerçek dünyadaki gibi pürüzsüz çizilmeli. Birebir aynı olması şart değil ama iyi olur. Sanat tasarımı aşamasında yapılacak. İki seçenek var:
  - Pipeline sınırları vektör çizgi olarak da dışa aktarır, Godot bunları çizgi olarak çizer. Sınırlar her yakınlaşmada keskin kalır; gerçek veriye en sadık seçenek budur.
  - Shader'da kimlik haritası yumuşatılır: işaretli mesafe alanı ya da daha yüksek çözünürlüklü kimlik haritası kullanılır.
  - Tıklama ve il kimliği raster olarak kalabilir; değişen yalnızca görüntü.
- **Dışa aktarım ayarı eksik.** `.idmap` ve `.json` dosyaları için Godot dışa aktarım filtresi eklenmeli.

## 10. Teknik Mimari

### 10.1 Temel Yapı
- **Motor:** Godot 4. Ücretsiz, MIT lisanslı, telif payı yok, 2D desteği güçlü, hafif. Steam entegrasyonu için GodotSteam.
- **Çekirdek:** Motordan bağımsız, saf C# simülasyonu. Godot yalnızca görüntüleme ve arayüz katmanıdır.
- **Tick tabanlı simülasyon:** Simülasyon sabit zaman adımlarıyla (gün) ilerler ve **gerçek saate asla bağlı değildir.**
- **Komut kuyruğu:** Oyuncunun ve AI'ın her eylemi bir komut nesnesi olarak simülasyona girer.
  - Duraklatılabilir gerçek zaman: Komutlar anında kuyruğa girer, tick'ler zamanlayıcıyla akar.
  - Sıra tabanlı mod: Oyuncu tur boyunca komut biriktirir, "turu bitir" deyince N tick koşar.
  - Bu sayede iki mod aynı çekirdeği kullanır. Sıra tabanlı modu ileride eklemek için bu kuralın baştan uygulanması şart.
- **Headless runner:** Arayüzsüz çalışıp AI'a-karşı-AI istatistik ve performans ölçümü üreten bir komut satırı aracı.
- **Determinizm:** Rastgele sayılar seed'ten türetilir; sıralaması garanti edilmeyen koleksiyonlar üzerinde gezinilmez; kayan nokta kullanımına dikkat edilir.

### 10.2 Esnek Altyapı
Yeni sistemler (sesleniş, propaganda, suç...) zamanla eklenecek. Bunun için:
- **Sistem hattı (pipeline):** Her mekanik bağımsız bir "sistem"dir: demografi, ekonomi, kamuoyu, bilgi alanı, AI... Her sistem ortak veriyi okur, kendi işini yapar. Yeni bir özellik, hattın içine yeni bir sistem eklemek demektir. Var olan sistemler yeniden yazılmaz.
- **Kaynağı takip edilen etki sistemi (modifier):** Bir kesimi ya da ülkeyi etkileyen her şey (bir politika, bir konuşma, bir propaganda operasyonu) kaynağını belirten bir etki olarak eklenir. Bu sayede oyun her değişimi açıklayabilir: "Gençlerin onayı neden düştü?" → "%40 enflasyon, %35 sosyal medya yasağı, %25 yabancı propaganda." Bu, açıklanabilir AI için de aynı altyapıdır.
- **Veriye dayalı içerik:** Politikalar, konuşma konuları, anlatılar ve olaylar koda değil veri dosyalarına yazılır. Yeni içerik eklemek kod değiştirmeyi gerektirmez.

### 10.3 Performans Mimarisi (KRİTİK)
Tüm dünya modunda yaklaşık 200 ülke, her biri hem iç hem dış işleriyle aynı anda uğraşacak. Performans baştan tasarlanmalı, sonradan yamanamaz.

**Hesap:** 200 ülke × ~24–100 kesim ≈ 5.000–20.000 kesim. Kesim başına birkaç düzine sayı, toplam birkaç MB bellek. Haftalık kamuoyu güncellemesi yaklaşık bir milyon basit işlem eder; modern bir işlemcide bu milisaniyeler seviyesindedir. **Asıl risk veri miktarı değil, yanlış tasarım:**
- Kesimleri il seviyesinde çoğaltmak (Victoria 3'ün performans sorunlarının ana kaynağı nüfus birimlerinin çok fazla olmasıdır).
- Her ülkenin her ülkeyi her tick'te değerlendirmesi.
- Her tick'te her şeyi yeniden hesaplamak.

**Kurallar:**
1. **Doğru kümeleme seviyesi:** Kesimler ülke seviyesinde tutulur, iller yalnızca dağılım vektörüyle temsil edilir.
2. **Çok hızlı güncelleme:** Her sistem kendi hızında çalışır. Askerî hareket günlük, kamuoyu haftalık, ekonomi aylık, demografi yıllık güncellenir.
3. **Yük dağıtma:** AI'ın stratejik düşünmesi aylıktır, ama 200 ülke aynı gün düşünmez. Her ülke ayın farklı bir gününde düşünür, böylece her gün yalnızca birkaç ülke ağır hesap yapar ve ani takılmalar olmaz.
4. **Seyrek ilişki ağı:** Her ülke yalnızca kendisiyle **ilgili** ülkeleri ayrıntılı değerlendirir: komşular, rakipler, müttefikler, büyük güçler, ticaret ortakları. Bu, her ülkenin her ülkeyle hesaplaşması yerine ülke başına 10–20 ilişki demektir.
5. **Değişince hesapla:** Girdisi değişmeyen değerler yeniden hesaplanmaz (dirty flag).
6. **Paralel ama deterministik:** AI kararları birden çok işlemci çekirdeğinde paralel hesaplanır. Her AI, tick başındaki **değişmez bir anlık görüntüyü** okur ve komut üretir. Komutlar sabit bir sırayla (ülke kimliği, sıra numarası) uygulanır. Böylece iş parçacıklarının zamanlaması sonucu değiştirmez. Her ülkenin rastgele sayı akışı (seed, ülke, tick) üçlüsünden türetilir.
7. **Veri odaklı tasarım:** Sıcak döngülerdeki veri nesne ağaçları yerine düz diziler (struct dizileri) halinde tutulur.
8. **Performans bütçesi ve sürekli ölçüm:** Headless runner ile tüm dünya simülasyonu baştan ölçülür. Taslak hedef: orta seviye bir işlemcide ortalama günlük tick süresi tüm dünya için **5 ms'nin altında**. Aşılırsa yeni özellik eklenmeden önce düzeltilir.

### 10.4 Performans Denemesi Sonuçları (Aşama 0.5, 2026-12-17)

Kod: `spikes/PerfSpike/`. Ham çıktı: `spikes/PerfSpike/bench-results.txt`. Sistemler sahte ama maliyet olarak gerçek tasarıma benzetildi: kesimler, sosyal temas ve medya etkisi, modifier'lar, ekonomi, il huzursuzluğu, demografi, ordu hareketi, istihbarat gürültülü ilişkiler, ve AI'da koalisyon ağırlıklı politika araması, 12 aylık ileriye bakış, sesleniş seçimi, müttefik tahminli Fearon pazarlığı ve propaganda hedeflemesi.

Makine: Intel i5-14450HX (16 iş parçacığı), .NET 9.

| Senaryo | Ort. tick | p99 | En kötü | Oyun yılı süresi |
|---|---|---|---|---|
| A. Tüm dünya, paralel, kademeli (hedef kurulum) | 0,27 ms | 0,46 ms | 1,06 ms | 0,10 sn |
| B. Tek iş parçacığı (zayıf işlemci yaklaşımı) | 0,49 ms | 0,79 ms | 0,98 ms | 0,18 sn |
| C. Paralel, kademesiz (her şey aynı gün) | 0,11 ms | 1,43 ms | 2,00 ms | 0,04 sn |
| D. Stres: her ülkede 96 kesim, 24 aylık ileriye bakış | 0,45 ms | 0,61 ms | 1,17 ms | 0,16 sn |

Dünya: 200 ülke, ~8.600 kesim (stres: 19.200), ~4.500 il, ~2.900 ilişki, 1.200 ordu. Bellek: 5 MB (stres: 13,5 MB).

**Sonuçlar:**
- Bütçenin (5 ms) yaklaşık **18 katı pay** var; tek iş parçacığında bile yaklaşık 10 kat. Veri miktarı sorun değil.
- **Kademelendirme ani takılmaları önlüyor:** Ortalama biraz artıyor ama en kötü tick yarıya iniyor. Gerçek AI ağırlaştıkça bu fark büyüyecek. Kural olarak kalıyor.
- **Ölçekleme doğrusal:** 2,2 kat kesim ve 2 kat ileriye bakış yalnızca 1,6 kat maliyet getirdi. Patlama yok.
- **Determinizm doğrulandı:** İki paralel koşu ve bir tek iş parçacıklı koşu 730 gün sonunda bit düzeyinde aynı durumu üretti.
- **AI'a-karşı-AI testleri ucuz:** 30 yıllık bir oyun yaklaşık 3 saniye sürüyor. 1.000 oyunluk bir istatistik koşusu tek süreçte bir saatin altında biter.
- Bellek ayırma tick başına yaklaşık 10 KB, tamamı `Parallel.For` kaynaklı. Çöp toplayıcı neredeyse hiç çalışmıyor.

**Sınırlar (ölçülmeyenler):**
- Gerçek AI mantığı sahte olandan çok daha ağır olacak. Pay bunun için var, ama her yeni AI katmanında yeniden ölçülmeli.
- Savaş operasyonları, yol bulma ve barış konferansları denemede yok.
- Görüntüleme (Godot) ölçülmedi; simülasyondan ayrı iş parçacığında çalışacak.
- **Farklı bilgisayarlar arası determinizm test edilmedi.** Kayan noktalı sayılar farklı işlemcilerde farklı sonuç verebilir. Çok oyunculu mod veya bilgisayarlar arası paylaşılan tekrar (replay) gerekirse sabit noktalı sayılara geçilmesi gerekebilir.
- Şu anki iş yükünde paralel çalışmanın kazancı küçük, çünkü iş parçacığı yönetim maliyeti işin kendisine yakın. AI ağırlaştıkça kazanç artacak.

### 10.5 Simülasyon Çekirdeği: İskelet (Aşama 2, 2026-12-17)

Kod: `core/PaxMind.Core/`. Godot'ya bağımlı değil. Godot projesi onu bir kütüphane olarak kullanıyor.

**Parçalar:**
- **`MapDefinition`:** Oyun boyunca değişmeyen veri: iller, ülkeler, komşuluklar, güç merkezleri. Harita pipeline'ının JSON çıktısından okunuyor ve yüklenirken tutarlılığı denetleniyor (örneğin komşulukların karşılıklı olması).
- **`WorldState`:** Oyun sırasında değişen her şey. İl ve ülke dizileri halinde tutuluyor (§10.3, kural 7). Şimdilik yalnızca il sahibi, kontrol eden ve işgal bilgisi var. Değişen iller işaretleniyor, böylece Godot yalnızca onları yeniden boyuyor. `ComputeHash()` tüm durumun özetini çıkarıyor.
- **Komutlar:** Oyuncunun ve AI'ın her eylemi bir `Command`.
  - Komut, uygulanacağı anda, herkes için aynı kurallarla denetleniyor (kural 7); reddedilen komut hiçbir şeyi değiştirmiyor.
  - Gönderilen komutlar bir sonraki tick'in başında uygulanıyor. Sıra: önce gönderen ülke, sonra gönderiliş sırası.
  - İstenirse her komutun sonucu bir günlüğe yazılıyor (tekrar oynatma ve hata ayıklama için).
- **Sistemler (`ISystem`):** Her mekanik ayrı bir sistem ve kendi hızında çalışıyor (`Schedule`: günlük, haftalık, aylık, yıllık).
  - Ülkeler döngüye kademeli dağıtılıyor (§10.3, kural 3).
  - Bir sistem yalnızca o anda işlediği ülkenin verisini değiştirebiliyor. Bu sayede ülkeler paralel işlenebiliyor.
- **AI (`ICountryBrain`):** Dünyayı yalnızca okuyor ve oyuncu gibi komut yazıyor. Farklı günlerde düşünüyor, paralel çalışıyor; komutlar ülke sırasıyla kuyruğa giriyor.
- **Tick sırası:** komutlar (sıralı) → sistemler (ülke başına paralel) → AI (ülke başına paralel) → gün ilerler.
- **Rastgelelik:** Her kullanım kendi akışını (seed, gün, sahip, amaç) dörtlüsünden türetiyor. Bu yüzden iş parçacıklarının zamanlaması sonucu değiştirmiyor.
- **Gerçek zaman çekirdekte yok.** Godot'daki `GameClock` saniyede kaç gün simüle edileceğine karar veriyor.
  - Hızlar saniyede 1, 3, 7, 15 ve 40 gün.
  - Kare başına en fazla 8 gün simüle ediliyor; böylece ağır bir gün kare hızını düşürmüyor.
  - Sıra tabanlı mod ileride aynı `Tick()` çağrısını "turu bitir" ile N kez yapacak.

**Test amaçlı parçalar:**
- `DebugSetController`: bir ilin kontrolünü bir ülkeye veren geliştirici komutu.
- `ChaosBrain`: rastgele komşu il kapan bir test beyni. Gerçek AI değil; çalıştırıcı ve testlerin komut akışı üretmesi için var.

**Ölçüm** (10 yıl, ChaosBrain, i5-14450HX):
- Ortalama tick 0,016 ms. Gerçek sistem olmadığı için bu henüz bir taban değer.
- İlk tick'teki ısınma maliyeti hariç en kötü tick yaklaşık 0,04 ms.
- Paralel ve tek iş parçacıklı koşular aynı durum özetini veriyor.

**Testler:** `core/PaxMind.Core.Tests` (12 test). Kapsadıkları: harita yükleme, tarih, komut sırası, işgalin sahipliği değiştirmemesi, reddedilen komutun bir şey değiştirmemesi, kademelendirme, paralel ve tek iş parçacıklı koşuların aynı sonucu vermesi, farklı seed'lerin farklı tarih üretmesi.

**Henüz yok, sıradakiler:**
- Modifier altyapısı (kaynağı kayıtlı etkiler, §10.2). İlk gerçek sistemle birlikte gelecek.
- Toplum modeli: önce kesim eksenleri (§6.1) ve veri kaynakları kararlaştırılacak.
- Kayıt ve yükleme.
- Simülasyonu ayrı bir iş parçacığında çalıştırmak. Şu an Godot'nun ana iş parçacığında çalışıyor; tick'ler yeterince kısa.

## 11. Kaynak ve Sistem Sadeliği (taslak)

En fazla 3–4 ana kaynak. Örnek aday listesi, kesin değil:
- Ekonomi / bütçe
- Askerî güç
- Meşruiyet / istikrar (kazanan koalisyonun memnuniyeti)
- Diplomatik sermaye / itibar
- İstihbarat (bilgi kendi başına bir kaynak gibi davranır)

Savaş operasyonel seviyede tutulur: bölgeler arası hareket eden ordular, ikmal, yıpranma ve arazi. Taktik muharebe mikro yönetimi yok. Oyunun odağı siyaset olduğu için savaş sistemi bilerek sade tutulur.

## 12. Sanat Yönetimi ve "AI Slop" Karşıtlığı

- **Tek, güçlü ve kısıtlı bir görsel stil.** Aday: Soğuk Savaş dönemi istihbarat brifingi ya da baskı atlas estetiği. Kâğıt dokusu, sınırlı mürekkep paleti, tipografi ağırlıklı arayüz.
- **Kaçınılacaklar:** AI ile üretilmiş illüstrasyonlar, parlayan neon ve mor gradyanlar, jenerik "epic" metinler ("Embark on an epic journey..."), aşırı süslü ve tutarsız görseller.
- **Olay ve konuşma metinleri:** Kısa ve kuru. Gerçek diplomatik telgraf üslubu, edebiyat yok.
- **İsim:** "Pax Mind" geçici. "Mind" kelimesi bir AI ürününü çağrıştırabilir, ileride tekrar değerlendirilecek.

## 13. Yol Haritası

| Aşama | İçerik | Çıktı |
|---|---|---|
| **0. Tasarım** | Temel prensipler, kaynak sistemi, bu doküman | Kesinleşmiş tasarım dokümanı |
| **0.5. Performans denemesi ✅** | Tüm dünya ölçeğinde sahte veriyle (200 ülke, kesimler, AI döngüsü iskeleti) headless C# benchmark | Tamamlandı, bkz. Bölüm 10.4 |
| **1. Harita prototipi 🟡** | Balkanlar, Orta Doğu, Mısır ve Moldova; Natural Earth'ten Godot'ya pipeline | İlk sürüm çalışıyor (§9.3). Doğrulama ve iyileştirmeler bekliyor. |
| **2. Simülasyon çekirdeği 🟡** | Toplum modeli (kesimler, kamuoyu), basit ekonomi, soyut ordular, diplomasi ve sözleşmeler | Arayüzsüz çalışan simülasyon |
| **3. AI v1** | Pazarlık, kazanan koalisyon, hafıza ve algı | Gözlemci modu: AI'ları izleyip "mantıklı mı?" diye sormak |
| **4. Oynanabilir dilim** | Oyuncu arayüzü, ulusa sesleniş, istihbarat ve diplomasi ekranları | Arkadaşlarla playtest |
| **5. Genişleme** | Bilgi savaşı, tüm dünya, sanat, ses | Steam "Coming Soon" sayfası, wishlist |
| **6. Demo ve çıkış** | Steam Next Fest demosu, cilalama | Yayın |

**En riskli varsayımlar:**
1. AI'ın gerçekten lider gibi hissettirip hissettirmediği (Aşama 3'te test edilir).
2. ~~Tüm dünya modunun performansı~~: Aşama 0.5'te mimarinin yeterli olduğu gösterildi (Bölüm 10.4). Gerçek AI ağırlaştıkça yeniden ölçülecek.

**Kapsam uyarısı:** Toplum modeli, bilgi savaşı ve sesleniş çok derin sistemler. Her biri önce en sade haliyle eklenir, oynanış kanıtlandıkça derinleştirilir.

**Steam notları:**
- Uygulama başına ücret 100 dolar.
- Coming Soon sayfası çıkıştan 6–12 ay önce açılmalı.
- **Kısıt:** Steam sayfası, kullanıcının diğer oyununun satışları gelir getirdikten sonra açılacak.

## 14. Açık Sorular

- [ ] Oyun dönemi uzunluğu: 25 mi, 30 yıl mı? (Başlangıç tarihi kesinleşti: 1 Ocak 2027)
- [ ] Prototip ülke listesinin onayı (§9.1)
- [ ] Haritanın doğrulanabilen en son duruma göre kontrolü, Aşama 1'in başında: Güney Lübnan hattı, Yemen cephesi, Kuzey Suriye'deki Türk askerî varlığı, Süveyda, Rusya'nın Suriye'deki üsleri
- [ ] Kesin kaynak listesi (Bölüm 11)
- [ ] Kesim eksenlerinin kesinleşmesi (Bölüm 6.1) ve ideoloji vektörünün boyutları
- [ ] Ulusa sesleniş yapısının ayrıntıları (Bölüm 8)
- [ ] Veri lisansları: BM nüfus verisi, World Values Survey
- [ ] Oyunda kaynaklar (credits) ekranı: geoBoundaries ilçe verisi CC BY 3.0 IGO, atıf zorunlu (§9.3)
- [ ] Suudi Arabistan, İran, Umman ve BAE'de il içi sınırlar yapay (merkezler arası çizgi). Lisansı uygun gerçek ilçe verisi bulunursa değiştirilmeli (§9.3)
- [ ] Sanat stili kesinleşmesi
- [ ] Oyunun kalıcı adı
- [ ] Çok oyunculu mod olacak mı? (Olacaksa bilgisayarlar arası determinizm için sabit noktalı sayılar gerekebilir, Bölüm 10.4)

## 15. Karar Günlüğü

- **2026-12-17:** Proje başlatıldı. Günümüz başlangıcı seçildi. İki oyun modu kararlaştırıldı: iktidar ve devlet. Zaman akışı duraklatılabilir gerçek zaman olacak; sıra tabanlı mod ileride eklenecek ve ortak tick çekirdeğini kullanacak. Oyunun içinde LLM kullanılmayacak. Önerilen motor Godot 4 ve C#.
- **2026-12-17:** Oyunun odağı fetihten siyasete kaydırıldı. Toplum modeli (yaş, eğitim, yerleşim ve kimlik eksenli kesimler), bilgi savaşı ve sosyal medya propagandası, yapılandırılmış ulusa sesleniş eklendi. Tüm ülkeler aynı kurallara tabi. Esnek, sistem hattına dayalı altyapı ve performans mimarisi kuralları belirlendi. İlk prototip bölgesi: Balkanlar ve Orta Doğu. Haritadan önce bir performans denemesi aşaması (0.5) eklendi.
- **2026-12-17:** Tick birimi **gün** olarak kesinleşti (kullanıcı onayladı; ileride gerekirse değiştirilebilir). Sistemler farklı hızlarda güncellenir (Bölüm 10.3). Haritadan önce performans denemesi (Aşama 0.5) yapılmasına karar verildi.
- **2026-12-17:** Aşama 0.5 tamamlandı. Tüm dünya ölçeğinde ortalama tick 0,27 ms (bütçe 5 ms), determinizm iş parçacığı sayısından bağımsız doğrulandı. Performans mimarisi kuralları (Bölüm 10.3) onaylandı. Deneme kodu `spikes/PerfSpike/` altında; gerçek çekirdeğe kopyalanmayacak, dersleri taşınacak.
- **2026-12-17:** Tartışmalı bölgeler politikası kabul edildi (`docs/TARTISMALI_BOLGELER.md`, K1–K10).
  - Başlangıç tarihi **1 Ocak 2027**.
  - Doğu Kudüs ve Golan **işgal altında**.
  - Hamas, Filistin içinde **yarı bağımsız rakip güç merkezi**. Bunun için genel "güç merkezi" mekaniği eklendi (§6.5).
  - Yemen iki ülke: tanınan hükümet ve Sana yönetimi (Husiler).
  - Kapsama Mısır ve Moldova eklendi. Kafkasya, Sudan ve Libya dışarıda.
  - Yer adları oyuncunun ülkesinin bakış açısına göre gösterilecek.
- **2026-12-17:** ABD, Rusya, AB ve Çin **harita dışı güçler** olarak sade bir AI ile eklenecek (§9.2). AB aynı zamanda bir örgüt rolü taşıyor. Birleşik Krallık pasif bir veri varlığı. Başlangıç tarihi 1 Ocak 2027 olarak kalıyor. Bu tarih henüz gelmediği için harita, hazırlandığı andaki doğrulanabilen en son duruma göre çizilecek (karar Claude'a bırakıldı).
- **2026-12-17:** Motor kesinleşti: **Godot 4.8 .NET**, C# ile, .NET 10. Steam sürümü .NET desteklemediği için winget ile kuruldu. Harita pipeline'ı için Python sanal ortamı kuruldu.
- **2026-12-17:** Aşama 1'in ilk sürümü çalışıyor (§9.3). Proje git deposu oldu.
  - Çok küçük birimler birleştirildi: Slovenya, Kosova ve Kuzey Makedonya'da istatistik bölgeleri; Karadağ'da 3 bölge; Moldova'da 5 bölge; Bahreyn ve Katar tek il; Kuveyt 2 il; Beyrut, Şam ve Luksor komşularına katıldı.
  - Kısmi işgaller şimdilik il bölünerek değil, oranla gösteriliyor.

- **2026-12-17:** 60 bin km²'den büyük 28 il bölündü (453 → 528 il). Karma yöntem seçildi: lisansı uygun ilçe verisi olan ülkelerde gerçek ilçe sınırları, diğerlerinde merkezler arası çizgi. OpenStreetMap kaynaklı, paylaşımlı-aynı lisans şartlı veri ticari sürüm riski nedeniyle kullanılmadı. GitHub deposu: EnderkingTR/Pax-Mind.
- **2026-12-17:** Aşama 2 başladı. Simülasyon çekirdeğinin iskeleti yazıldı (§10.5): `core/` altında saf C# kütüphane, arayüzsüz çalıştırıcı ve testler. Godot artık harita verisini çekirdekten okuyor; tarih ve hız kontrolü var. Pikselli sınırların pürüzsüzleştirilmesi sanat tasarımı aşamasına bırakıldı (§9.3).