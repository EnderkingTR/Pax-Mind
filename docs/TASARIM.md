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
- **İlk uygulama (§6.8):** Lider kararlarını koalisyonun onayına göre verir. Koalisyon ayarı geniş olan ülkede her seçmen sayılır; dar olanda liderin tabanı ağır basar.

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

- **Dönem:** oyuncu yeni oyunda 10 yıl, 25 yıl ya da sınırsız seçer (§5.3).
- **Ulusal hedefler:** oyun başında üç tane seçilir. Dönem sonunda "tarihin değerlendirmesi" çıkar (§5.3).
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

### 5.3 Ulusal Hedefler ve Dönem (2026-12-24)

- **Seçim:** ülkeye uyan en az 7 (ortalama 10) hedef önerilir, oyuncu üçünü seçer; sonra değişmez. İlk üç öneri farklı alanlardandır (ekonomi, toplum, dış siyaset, savunma).
- **16 ölçü:** kişi başı gelir, ekonomide bir rakibi geçmek, borç, işsizlik, enflasyon, dönem ortalaması onay, güven, toprak davası, toprak bütünlüğü, orduda bir rakibi geçmek, dışarıda saygınlık, anlaşma ağı, savaştan uzak durmak, tarafsızlık, kendi silahını yapmak, hastane ve üniversite. Eşikler `tools/politics/goals_2027.toml` dosyasında.
- **Etkisi yok:** hedefler yalnızca ölçer, bonus vermez. Simülasyon oyuncunun neyin peşinde olduğunu bilmez; AI ülkelerle kurallar aynı kalır (kural 7). Hash ve oyun kayıtları (replay) değişmez.
- **Hedefin zorluğu ülkenin gidişine göre konur:** gelir hedefi, hiçbir şey yapılmasa varılacak yerin üstündedir; enflasyon hedefi, bağımsız merkez bankası, 2 puan sıkı bütçe ve enerji santralleriyle o sürede indirilebilecek payın %60'ıdır (§6.9.2; Türkiye için 10 yılda %35 → %20) ve bu pay küçükse önerilmez.
- **Değerlendirme:** her hedef ulaşıldı, kısmen ya da ulaşılmadı sayılır; aynı dönemde öteki ülkeler arasındaki sıra yazılır. Ulaşılan hedef iki, yarım kalan bir puandır; toplamdan "Başarılı bir dönem", "Karışık bir miras", "Kaçırılmış fırsatlar" ya da "Boşa geçen yıllar" çıkar. Paragrafa dönemin en çarpıcı iki olgusu eklenir (gelir sırası, savaşta geçen aylar, alınan ya da yitirilen il, onay, borç).
- **Erken bitiş:** iktidar düşerse ya da ülke yok olursa değerlendirme o güne göre yapılır. Lider Modundan Devlet Modunda sürdürülen oyunda hedefler ve dönem aynı kalır.
- **Dönem bitince** aynı oyun sınırsız sürdürülebilir. Sınırsız oyunda değerlendirme ilk yıldan sonra istenen gün alınır.
- **Ölçüm** (`--goals`, 195 ülke, hedeflerden habersiz AI, seed 1; 10 ve 25 yıl): gelir %11 ve %23, rakip %27 ve %25, borç %41 ve %49, onay %21 ve %26, güven %19 ve %21, savaştan uzak durmak %67 ve %55 oranında tuttu. Yeni kurallarla (§6.9.2, §6.9.3) enflasyon hedefi 10 yılda %25, işsizlik hedefi %0; ikisi de ipucunu izleyen Türkiye denemesinde tutuyor (`GoalTests`). Hedefler kendiliğinden gelmiyor; bir oyuncunun ne kadar zorlanacağı ancak oynanarak görülür.
- **Kod:** çekirdekte `Goals/` (`GoalDefinition`, `National`, haftalık notları tutan `Chronicle`), `WorldState` dışında; arayüzde `MainGoals.cs`.

## 6. Toplum Modeli (Milletin Kendisi)

Bir devletin varlığının temeli millettir. Millet tek bir blok değil, birbirinden farklı düşünen **kesimlerden** oluşur.

### 6.1 Kesimler (Segments)
Her ülkenin yetişkin nüfusu, birkaç eksenin kesişimiyle tanımlanan **hücrelere** bölünür. Eksenler (kesinleşti, 2026-12-17):
- **Yaş grubu:** 18–29, 30–44, 45–64, 65+. 18 yaş altı kesim sayılmaz; demografide bağımlı nüfus olarak tutulur.
- **Eğitim:** düşük (ilkokul veya altı), orta (ortaöğretim), yüksek (yükseköğretim)
- **Yerleşim:** kentsel, kırsal. Kentli oranı her ülkenin ulusal tanımından gelir (Dünya Bankası); kentli nüfusun nerede yaşadığı nüfus yoğunluğuyla belirlenir (§6.1.1).
- **Kimlik grubu** (yalnızca anlamlı olduğu ülkelerde, en fazla 4 grup): etnik veya mezhepsel (örneğin Irak'ta Şii Arap, Sünni Arap, Kürt)

Bir hücre örneği: "kentli, yükseköğretimli, 18–29 yaş, Kürt". Ülke başına 24 (kimliksiz) ile 96 (4 kimlik grubu) arasında hücre olur.

**Kimlik grupları (taslak, 2026-12-17):** `tools/society/identity_2027.toml` dosyasına elle yazılır. 32 ülkenin 28'inde 2–4 grup var. Grubu olmayan ülkeler ve gerekçeleri:
  - Arnavutluk ve Slovenya: nüfus tek parça.
  - Filistin: Gazze–Batı Şeria ayrımını güç merkezi katmanı taşıyor.
  - Transdinyester: Rus, Moldovalı ve Ukraynalılar ortak, Rusça konuşan bir siyasi kimlikte buluşuyor.
- **Grup türleri:** Etnik (Türkiye'de Kürtler), mezhepsel (Lübnan), yasal statü (Körfez'de yabancı işçiler, Kıbrıs'ta yabancılar), göçmen (Türkiye ve Ürdün'de Suriyeliler), köken (KKTC'de Türkiye kökenliler) ya da bölgesel (Yemen'de Kuzeyliler ve Güneyliler). Ülkenin siyasetinde hangi çizgi belirleyiciyse o seçilir.
- **Nasıl yazılır:** Her grup için il payları yazılır. Ulusal pay il nüfuslarından çıkar, ayrıca yazılmaz. İlk grup diğerlerinden artan payı alır. Modellenmeyen küçük gruplar ona sayılır.
- **Kaynak:** Sayım olan yerde sayım kullanılır (Bosna 2013, Kuzey Makedonya 2021, Sırbistan 2022, Karadağ 2023, Moldova 2024, Bulgaristan ve Romanya 2021, Hırvatistan 2021). Diğer yerlerde yaygın tahminler kullanılır. Her ülkenin kaynak notu dosyada.
- **Varsayım:** Bir grubun yaş ve eğitim dağılımı, aynı yerleşim türünde ülke ortalamasıyla aynı kabul edilir. Gruplar arasında yalnızca kent/kır farkı var. Örneğin Körfez'deki yabancı işçilerin genç ve erkek ağırlıklı olması henüz modelde yok.

**Hücre + görünüm:** Oyuncu hücreleri tek tek görmez. Arayüz hücreleri tek bir eksen boyunca toplayarak gösterir ("Gençler %38 onay", "Kırsal %61", "Kürtler %29"). Hesaplar hücre düzeyinde yapılır, böylece aynı kurallar tüm ülkelere veriyle uyar. Elle adlandırılmış toplumsal bloklar ("kentli seküler orta sınıf") kullanılmaz.

Kesimler **ülke seviyesinde** tutulur, il seviyesinde çoğaltılmaz. Her hücrenin hangi illerde ne oranda yaşadığını gösteren bir **bölgesel dağılım** vektörü vardır. Bölgesel huzursuzluk ve seçim haritaları bu vektörden hesaplanır.

**Kitle ve elit ayrımı:** Hücreler halkı temsil eder. Ordu, güvenlik servisleri, iş dünyası ve din adamları gibi kazanan koalisyon aktörleri (§4.1) hücre değildir; ayrı ve küçük bir listede tutulacaktır (henüz tasarlanmadı).

### 6.1.1 Veri Kaynakları (kesinleşti, 2026-12-17)
Sert sayılar lisansı ticari kullanıma uygun açık verilerden, `tools/` altındaki bir Python pipeline'ı ile üretilir:

| Veri | Kaynak | Lisans |
|---|---|---|
| Nüfus, yaş yapısı, doğum, ölüm | BM World Population Prospects 2024 | CC BY 3.0 IGO |
| Eğitim düzeyi, gelir, işsizlik, internet kullanımı | Dünya Bankası WDI | CC BY 4.0 |
| Kentli nüfus oranı (ulusal tanım) | Dünya Bankası WDI | CC BY 4.0 |
| Nüfusun ülke içinde nerede yaşadığı (1 km ızgara, 2020) | GHSL GHS-POP, AB JRC | CC BY 4.0 |
| Izgaranın çok saptığı ülkelerde il payları | Ulusal nüfus sayımları (şimdilik yalnızca İran 2016) | Resmi istatistik, yalnızca toplamlar |

Pipeline `tools/society/` altında. Nasıl çalıştığı ve bilinen sorunları README.md'de anlatılıyor.

- **Hücrelerin ortak dağılımı tahmin edilir.** Kaynaklar eksenleri ayrı ayrı veriyor: yaş yapısı, 25 yaş üstünün eğitimi, kentli oranı.
  - 25+ eğitim toplamı yaş gruplarına sabit bir eğimle dağıtılır (gençler daha eğitimli).
  - Her yaş × eğitim grubuna sabit oranlarla kentli payı verilir (eğitimliler ve gençler daha kentli).
  - Her ülke için tek bir kaydırma çözülür, böylece toplamlar veriyle tutar.
  - Eğimler ve oranlar `tools/society/society_2027.toml` dosyasında duruyor.
- **İl nüfusları ızgaradan gelir.** Izgara, ülkenin BM toplamına ölçeklenir. Çok saptığı yerlerde resmi sayımla kalibre edilir ya da tek tek elle düzeltilir; her düzeltmenin kaynak notu vardır. Kalibre edilmeyen ülkelerde il nüfusları ±%10–25 sapabilir.
- **GHSL'nin kendi kentleşme sınıfları kullanılmıyor.** Mısır'ı %86 kentli sayıyorlar (ulusal tanım %43), çünkü Nil Deltası köyleri kasaba kadar yoğun. Oysa bu köyler oyunda kırsal kesime girmeli.
- **İdeoloji, güven, talepler ve kimlik grupları** veri dosyalarına elle yazılır. Yayımlanmış anket raporları okunarak ayarlanır ama ham anket verisi oyuna girmez. Her değerin yanına kısa bir kaynak notu konur.
- **Kullanılmayanlar:**
  - World Values Survey: ticari kullanım yasak.
  - Arab Barometer: ticari kullanım koşulu belirsiz.
  - Wittgenstein Centre ve Barro-Lee: veri lisansı açık değil.
  - EPR etnik veri seti: lisans bulunamadı.
  - Bunlar ancak okunup yorumlanabilir.
- **WorldPop** (CC BY 4.0) ızgara için daha iyi bir kaynak. İl toplamlarını resmi sayımlara oturtuyor ve 2027 için hazır veri sunuyor. Ancak 2026-12-17'de dosya sunucusuna erişilemedi. Erişilebilince ızgara kaynağı değiştirilecek.

### 6.2 Bir Kesimin Taşıdığı Veriler
- **Büyüklük** ve demografik değişim (doğum, ölüm, göç, yaşlanma, eğitim)
- **Maddi durum:** gelir, işsizlik, refah
- **Değerler:** 3 eksenli bir ideoloji vektörü (kesinleşti):
  - **Ekonomi:** devletçi ↔ piyasacı
  - **Değerler:** dindar-geleneksel ↔ seküler-liberal
  - **Otorite:** düzen-otoriter ↔ özgürlükçü

  Milliyetçilik ayrı bir eksen değildir. Kimlik gruplarıyla ve kesimlerin diğer ülkelere bakışıyla ifade edilir.
- **Hükümete güven** ve **liderin onay oranı**
- **Medya alışkanlıkları:** televizyon, sosyal medya, basılı medya, ağızdan ağıza. Gençler sosyal medyada, yaşlılar televizyonda.
- **Talepler:** bu kesimin en çok önemsediği konular (ekonomi, güvenlik, özgürlükler, din, göç...)
- **Siyasi aktivizm:** protesto, oy verme ve örgütlenme eğilimi

Kuşaklar arası zıtlık bu verilerden kendiliğinden doğar: farklı değerler, farklı medya kaynakları ve farklı ekonomik koşullar.

**Başlangıç değerleri (kesinleşti, 2026-12-17; değerler taslak):** `tools/society/opinion_2027.toml` dosyasına elle yazılır.
- **Ölçekler:**
  - İdeoloji eksenleri −1..+1 arası.
  - Güven (kurumlara; lidere değil) ve aktivizm 0..1 arası.
  - Medya (TV, sosyal medya, basın, çevre) ve talepler ağırlıktır; her hücrede toplamları 1'dir.
- **Ortak fark + ülke istisnası:** Hücrenin değeri = ülke tabanı + yaş farkı + eğitim farkı + yerleşim farkı + kimlik farkı.
  - Yaş, eğitim ve yerleşim farkları bütün ülkeler için bir kez yazılır (örneğin gençler daha seküler ve sosyal medyada).
  - Ülke yalnızca tabanını, kimlik gruplarının farklarını ve ortak kuraldan saptığı yerleri yazar. Örnek: İsrail'de gençler yaşlılardan daha dindar ve sağcı.
  - Ülkeler arası birden çok kez görülen gruplar (yabancı işçiler, göçmenler, Suriyeliler) için ortak kimlik farkları var.
- **Talepler:** 8 ortak konu var: ekonomi, güvenlik, özgürlükler, din ve değerler, göç, yolsuzluk, kimlik hakları, dış politika. Her ülke 1–2 kendi konusunu ekleyebilir; örneğin Mısır'da Nil suyu, İran'da yaptırımlar, İsrail'de Filistin meselesi.
- **Kapsam:** İlk turda 5 ülke kendi değerleriyle yazıldı: Türkiye, İran, Mısır, Yunanistan, İsrail. Kalan 27 ülke şimdilik bölge varsayılanını (Balkanlar, Orta Doğu, Körfez) ve ortak farkları kullanıyor; arayüzde "bölge varsayılanı" diye işaretli.
- **İl düzeyi:** Görüşler il başına tutulmaz. İl ortalaması, ülkenin hücrelerinin ilin kentli/kırsal nüfusu ve kimlik paylarıyla karıştırılmasından hesaplanır. Örnek: Diyarbakır'da güven %23, Türkiye genelinde %39.
- **Onay ve oy niyeti:** Haftalık kamuoyu sistemi hesaplıyor (§6.7).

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

### 6.6 Siyasi Yapı (kesinleşti, 2026-12-17; ilk sürüm uygulandı)

Her ülkenin bir rejimi, bir lideri, bir kazanan koalisyonu (§4.1) ve siyasi blokları vardır.

- **Rejim: ayarlar ve türetilen etiket.** Her ülkenin 0..1 arası birkaç ayarı olur:
  - seçimlerin serbestliği
  - basın özgürlüğü
  - yargı bağımsızlığı
  - kazanan koalisyonun genişliği

  "Demokrasi", "rekabetçi otoriter", "mutlak monarşi" gibi etiketler bu ayarlardan türetilir ve yalnızca arayüz içindir. Ayarlar oyun içinde adım adım değişebilir: yavaş otoriterleşme ya da demokratikleşme. Sabit rejim türleri kullanılmaz.
- **Kazanan koalisyon: elitler ve seçmen blokları.**
  - **Elitler:** Sabit bir liste: ordu, güvenlik ve istihbarat, iş dünyası, din kurumu, iktidar partisi, aşiret ve aileler, sendikalar. Her ülke hangilerinin var olduğunu ve ne kadar güçlü olduğunu yazar. Her elitin iktidara bir sadakati vardır.
  - **Seçmen blokları:** Halk kesimleri (§6.1) koalisyona seçmen blokları olarak girer.
  - **Ağırlık:** Seçmenin ve elitlerin ağırlığı rejim ayarlarından gelir. Seçimler serbestse seçmen ağır basar; monarşide aileler ve güvenlik.
  - **Sonuç:** Darbe, ordu baskısı ve sermayenin desteğini çekmesi bu yapıyla ifade edilir.
- **Lider: kurgusal ad ve birkaç özellik.**
  - Ad, ülkenin ad listesinden seed ile üretilir.
  - Özellikler: makam, yaş, ideolojik konum (§6.2'deki 3 eksen), geldiği kesim.
  - Portre yok ya da sade bir siluet var.
  - Yaşayan gerçek liderlere benzememeli (Değişmez Kural 5).
- **Siyasi bloklar: iktidar ve muhalefet.**
  - Her ülkede iki-üç blok olur: iktidar, ana muhalefet, gerekirse üçüncü bir blok.
  - Her bloğun ideolojik konumu ve hitap ettiği kesimler vardır.
  - Adlar tanımlayıcıdır, örneğin "muhafazakâr iktidar" ya da "laik muhalefet". Gerçek parti adları kullanılmaz.
  - Ayrıntılı parti sistemi sonraya kalır.

**İlk sürüm (2026-12-17, değerler taslak):** `tools/politics/politics_2027.toml` dosyasına elle yazılır. `tools/politics/build.py` dosyayı denetler ve `game/assets/politics/politics.json` dosyasını yazar.
- **32 ülkenin hepsinde:** rejim ayarları, elitler (güç ve sadakat), lider özellikleri (makam, yaş aralığı, ideoloji, kökeni) ve ad listesi.
- **Bloklar:** Şimdilik yalnızca 5 ülkede var (Türkiye, İran, Mısır, Yunanistan, İsrail).
- **Lider:** Adı ve yaşı oyun başında seed ile çekilir. Ad listeleri, görevdeki liderlerin adlarını içermez.
- **Monarşiler:** Hükümdar "Kral Yusuf" gibi makam ve adla gösterilir. Hanedan adları kullanılmaz.
- **Rejim etiketi kuralları (çekirdekte):**
  - Monarşi: seçim ≥ %60 anayasal, ≥ %30 sınırlı, altı mutlak.
  - Seçim < %50 ve din kurumu gücü ≥ %70: teokratik otoriter.
  - Seçim < %30 ve ordu gücü ≥ %90: askerî otoriter.
  - Seçim ≥ %80, basın ve yargı ≥ %55: demokrasi.
  - Seçim ≥ %60: kusurlu demokrasi; ≥ %30: rekabetçi otoriter; altı: kapalı otoriter.

### 6.7 Kamuoyu ve Politikalar (kesinleşti ve ilk sürümü uygulandı, 2026-12-17; sayılar taslak)
İlk gerçek sistem. Kullanıcı dört konuda da önerilen seçeneği seçti.

**Ne hesaplanır:** Haftalık kamuoyu sistemi her hücre için üç şeyi günceller:
- **Lidere onay** (0..1).
- **Hükümete güven:** başlangıç değeri §6.2'den gelir; artık hareket ediyor.
- **Oy niyeti:** blok desteği; bir hücrenin blok payları toplamı 1'dir. Bloklar şimdilik 5 ülkede var.

**Yavaş kayma:** Her hafta her hücre için bir hedef hesaplanır. Değer o hedefe doğru bir adım atar:
- onay her hafta aradaki farkın %25'ini kapatır
- güven %4'ünü kapatır; yavaş değişir
- oy niyeti %15'ini kapatır
Kamuoyunun ataleti olur; bir karar haftalar içinde görülür. Oyun başında değerler doğrudan hedefe oturur.

**Hedefler:**
- **Onay:** 0,6 × güven + 0,5 × liderle görüş yakınlığı − 0,15, artı onaya etki eden modifier'lar.
  - Yakınlık = 1 − üç eksendeki farkların ortalaması.
- **Güven:** başlangıç değeri, artı güvene etki eden modifier'lar.
- **Oy niyeti:**
  - Her bloğun çekimi, görüş uzaklığıyla üstel olarak azalır.
  - Bloğun hitap ettiği kimliklerde çekim 3 katına çıkar; o kimliklerin dışında dörtte birine düşer.
  - İktidar bloğunun çekimi liderin onayıyla birlikte artar ve azalır (0,4 + 1,2 × onay).

**Modifier (kaynağı kayıtlı etki, §10.2):**
- Her etki şunları taşır: kaynak, ad, hangi değere etki ettiği (onay ya da güven), büyüklük, görüş eğimi, konu, hedef kesimler, başlangıç günü, sönme süresi, kalıcı pay.
- **Görüş eğimi:** Etkiye "eğim · hücrenin ideolojisi" eklenir. Böylece aynı karar gelenekçiyi memnun edip seküleri kızdırabilir.
- **Konu:** Etki, hücrenin o konuya verdiği önemle 0,5–1,5 kat çarpılır (§6.2 talepler).
- **Hedef:** Yaş, eğitim, yerleşim ve kimlik bitleriyle seçilir. Kimlik anahtarla yazılır; o gruba sahip olmayan ülkede etki boşa düşer.
- **Sönme:** Etki, sönme süresi boyunca kalıcı payına iner. Kalıcı payı 0 olan etki biter ve silinir.
- **"Neden?" sorusu:** Arayüz, nedenleri kaynaklara göre puanla gösterir. Örnek: "Nedenler: sosyal medya kısıtlaması −2".

**Alışma ve yıpranma (2026-12-23):** AI liderlerle dünya ortalaması üç yılda %46'dan %71'e çıkıyor, ülkeler birbirine benziyordu. Kaynak kaynak ölçülünce artışın neredeyse tamamı politikalardan geldi (+22 puan): tek tek küçük, ama kalıcı payları üst üste binen onlarca politika. Yeni bir mekanik eklenmedi; iki kural var ve oyuncuya da AI'a da aynı uygulanıyor:
- **Alışma:** Politikanın onaya etkisinin veride yazan kalıcı payının yalnızca %30'u kalır (`SetPolicy.Habit`). Sevinç de öfke de geçer. Güvene, huzursuzluğa ve elit sadakatine dokunmaz.
- **Etkinin iki parçası:** Kalıcı parça 2027'deki düzeye göre, geçici parça değişimden hemen önceki düzeye göre hesaplanır. Alınan şeyi geri vermek, aldığından fazlasını kazandırmaz.
- **İktidar yıpranması** (`PublicOpinion.WearOffice`): İlk yıldan sonra her yıl 2 puan, en çok 8 puan. 2027'de iktidarda olanlar oyunun başından sayılır, çünkü geçmişleri başlangıç görüşlerinin içinde. Yeni lider sıfırdan başlar. "Nedenler" listesinde görünür.

| Dünya ortalaması | Başlangıç | 1. yıl | 3. yıl | 5. yıl | 10. yıl |
|---|---|---|---|---|---|
| Önce | %46 | %63 | %71 | %71 | |
| Sonra | %46 | %58 | %54 | %51 | %50 |

Onuncu yılda ülkelerin çoğu %38 ile %62 arasında (başta %35-%56). Üçüncü yılda Fransa %27, Almanya %36, ABD %55, Rusya %78. İki seed aynı sonucu verdi. İlk sekiz yılda iktidar 35 yerine 46 kez el değiştirdi. Ölçüm: çalıştırıcıda `--approval` (yılda bir ortalama ve nedenlerin payı).

**Bilinen eksikler:** İlk yıl hâlâ kabarıyor, çünkü bütün liderler aynı anda işe başlıyor. Altıncı yıldan sonra iktidar seyrek değişiyor (BILINEN_HATALAR).

**Politikalar:** `tools/politics/policies_2027.toml` dosyasına elle yazılır; `build.py` dosyayı denetler. 6 politika var:
- akaryakıt sübvansiyonu
- asgari ücret desteği
- sosyal medya kısıtlaması
- sığınmacıların geri gönderilmesi
- okullarda din eğitiminin artırılması
- yolsuzlukla mücadele kampanyası

Politika `SetPolicy` komutuyla açılıp kapatılır; AI da aynı komutu kullanır. Açılınca etkileri modifier olarak eklenir. Kapatılınca etkileri silinir ve varsa "kaldırma" etkileri eklenir; örneğin sübvansiyonu kaldırmak öfke yaratır. Politikaların şimdilik maliyeti yok; ekonomi sistemiyle gelecek.

**Arayüz:**
- Kamuoyu sekmesinde lidere onay, gittiği hedef (ok), kimlik gruplarına göre onay, en büyük beş neden, güven, aktivizm ve oy niyeti gösterilir.
- Sağda seçili ülkenin politikaları listelenir. Oyuncu yalnızca kendi ülkesininkileri tıklayarak açıp kapatır (§6.8).
- Değiştirilen bir politikaya 90 gün dokunulamaz. Kural oyuncu ve AI için aynıdır; liste kalan günü gösterir.

**Başlangıç sonuçları (taslak veriyle):**
- Türkiye onayı %44: Türkler %47, Kürtler %27.
- Türkiye'de oy niyeti: ittifak %53, laik muhalefet %32, Kürt siyasi hareketi %15.
- İran onayı %10. Mısır'da iktidar yanlıları %69.
- Gerçek anketlerle karşılaştırılıp ayarlanmalı.

### 6.8 Oyuncu Ülkesi ve AI Liderin Politika Kararları (kesinleşti ve ilk sürümü uygulandı, 2026-12-18)

**Oyuncu ülkesi:**
- Oyun duraklatılmış başlar.
- Oyuncu haritada bir ile tıklar. Sağdaki panelde "Bu ülkeyle oyna" çıkar.
- Seçilene kadar ve seçildikten sonra diğer bütün ülkeleri AI lider yönetir.
- Oyuncunun ülkesinin AI'ı devreden çıkar. Ülke seçimi artık ana menüde (§12.21).

**AI liderin kararı (`LeaderBrain`, ayda bir):**
1. **Koalisyon ağırlığı.** Her hücrenin ağırlığı = W · nüfus payı + (1 − W) · taban payı.
   - W, rejimin koalisyon ayarıdır.
   - Taban, iktidar bloğunu destekleyenlerdir. Blok yazılmamış ülkede liderin görüşüne yakın kesimler, liderin kendi kimlik grubu iki kat.
   - Örnek: Yunanistan'da W = 0,85, lider seçmene bakar. Mısır'da W = 0,15, lider tabanına bakar.
2. **Tahmin.** Lider, her politika için kamuoyu modelinin hedefini önümüzdeki 365 güne göre hesaplar. Sönen etkiler, bu süredeki ortalama güçleriyle sayılır. Yani lider oyuncunun gördüğü modeli kullanır, fazlasını bilmez. Algı ve yanılma ileride ayrı bir sistem olarak gelecek (§4.4).
3. **Fayda** = koalisyon onayındaki değişim + 0,3 × güvendeki değişim + 0,5 × inanç × ideolojik uyum.
   - İdeolojik uyum, politikanın kendi verisinden gelir: etkilerinin eğilimi liderin görüşüyle çarpılır.
   - İnanç (0,2–1) liderle birlikte seed ile çekilir.
4. **Karar.** En iyi seçenek 0,4 puandan fazla kazandırıyorsa uygular. Karar `SetPolicy` komutuyla gider (kural 7).
   - Karar, gerekçesiyle olay kaydına yazılır: "destek için" ya da "inancı gereği".

**Olay kaydı:** `WorldState.Events`, son 1000 olayı tutar. Arayüzde iki yerde görünür:
- Sağ altta "Son kararlar": bütün hükümetlerin son beş kararı.
- Yönetim sekmesinde ülkenin son kararları, gerekçesiyle.

**Bilinen sınır:** Politikaların henüz maliyeti olmadığı için AI'lar birkaç ay içinde sevilen politikaların çoğunu açıyor, sonra duruyor. Farklar şimdilik rejimden ve inançtan geliyor:
- Sosyal medya kısıtlamasını yalnızca dar koalisyonlu rejimler açıyor (Körfez, Suriye, Sana).
- Din eğitimini geleneksel liderler açıyor.

Ekonomi sistemi politikalara bütçe maliyeti getirince seçimler gerçek bir ödünleşmeye dönüşecek. (2026-12-18: geldi, §6.9.)

### 6.9 Ekonomi (kesinleşti ve ilk sürümü uygulandı, 2026-12-18; sayılar taslak)

Kullanıcı dört konuda da önerilen seçeneği seçti:
- Kapsam: bütçe ve üç gösterge (büyüme, enflasyon, işsizlik). Sektörler yok.
- Halka etkisi: hissedilen koşullar modifier olarak.
- Veri: açık veri.
- Seçimler sonraki oturuma kaldı.

**Veri** (`tools/economy/`):
- GSYİH, büyüme, enflasyon ve işsizlik Dünya Bankası WDI'dan gelir (CC BY 4.0). Çoğu ülkede 2025 değeri var; 2027'ye taşınmadı.
- IMF World Economic Outlook kullanılmadı: kullanım koşulları IMF verisinin ticari kullanımı için yazılı izin istiyor.
- Trend büyüme, 2016–2025 ortalamasıdır; salgın yılları (2020, 2021) hariç.
- Bütçe (gelir, harcama, borç) elle yazılmış, yuvarlak tahminlerdir. Dünya Bankası'nın bütçe verisi bölgenin yarısında eski ya da eksik; Körfez'de yalnızca merkezi bütçeyi kapsıyor.
- Verisi olmayan ya da başka bir toprağı anlatan ülkeler elle yazılır (`override`): KKTC, Transdinyester, Sana yönetimi, Yemen, Suriye, Kosova ve Filistin işsizliği.

**Model** (`Economy/EconomyModel.cs`, aylık):
- Açık = harcama + politika maliyetleri + yeni borcun faizi − gelir.
- Başlangıçtakinden büyük açık enflasyonu yükseltir. Puan başına 0,8 + borç/100 puan; borç yüksekse açık daha çok fiyatlara yansır.
- Büyüme, trend + açığın küçük bir itişi + politikaların etkisi yönünde kayar. Başlangıçtan fazla borç (%60 üstü) ve enflasyon büyümeyi yavaşlatır.
- İşsizlik büyümeyi izler (Okun yasası).
- Borç açıkla artar. Ekonomi büyüdükçe ve fiyatlar yükseldikçe oranı erir. Enflasyonun eritme etkisi %8 ile sınırlı, çünkü yüksek enflasyonlu ülkelerin borcunun çoğu dolar cinsinden.
- Gelir ve politika dışı harcama şimdilik sabit. Vergi, kesinti ve para politikası sonra gelecek.

**Hissedilen ekonomi:** Halk ekonomiyi oyunun başındaki durumla karşılaştırır, mutlak düzeyle değil. Başlangıç görüşleri o günün ekonomisini zaten içeriyor. Etkiler her ay `economy:` kaynaklı modifier olarak yenilenir:
- Enflasyondaki her puanlık artış onayı 0,8 puan düşürür. Düşük eğitimliler ve 65 yaş üstü yarısı kadar daha fazla hisseder.
- İşsizlikteki her puanlık artış onayı 1,5 puan düşürür. Gençler %60 daha fazla hisseder.
- Büyümedeki her puanlık değişim onayı 0,8 puan değiştirir.
- Ekonomiyi öncelik sayan kesimlerde etki büyür (§6.2 talepleri).

**Politika maliyetleri:** `policies_2027.toml` içinde `cost` (GSYİH'nin yüzdesi, yıllık) ve `growth` (büyümeye etki, puan) alanları:
- akaryakıt sübvansiyonu %1,0
- asgari ücret desteği %0,5
- sosyal medya kısıtlaması büyümeye −0,1
- yolsuzlukla mücadele büyümeye +0,1
- diğerleri %0,1

**AI:** Lider tahmininde politikanın 12 ay içinde fiyatlara, işlere ve büyümeye etkisini de hesaba katar (§6.8). Ayrıca para lider için doğrudan değerlidir: halka giden para, koalisyona dağıtılamaz (selectorate theory). Bu değeri **bütçe baskısı** belirler:
- Formül: 1 + (açık − 3)/3 + (borç − 60)/60, her terim sıfırın altına inmez.
- Baskı yüksekse lider pahalı politikadan kaçınır, gerekirse "bütçe için" kaldırır.
- On yıllık denemede Yunanistan, Romanya, İsrail, Bahreyn, Moldova ve Transdinyester pahalı politikalardan kaçındı. Körfez ve dar koalisyonlu rejimler sübvansiyonları açtı.

**Arayüz:**
- Ekonomi sekmesi: GSYİH ve kişi başı, büyüme, enflasyon, işsizlik (gençler dahil), bütçe, açık, borç ve bütçe baskısı. Değer başlangıçtan ayrıldıysa başlangıç değeri de gösterilir.
- Politika listesinde maliyetler, ipucunda maliyet ve büyüme etkisi yer alır.

### 6.9.1 Uzun vadede ekonomi (ilk sürümü uygulandı, 2026-12-23; sayılar taslak)

300 yıllık koşu üç kusur gösterdi: borç sarmalı, sınırsız yaptırım, hiç yavaşlamayan büyüme. Dört kuralla düzeldi (`EconomyModel.Look`, `DiplomacyTable.EconomyNow`):

- **Zenginleşen yavaşlar, geride kalan toparlanır.** Dünyanın olağan hızı yılda %1,2. Ülke bu hızın önüne geçtikçe büyümesi yavaşlar, gerisinde kaldıkça hızlanır. Politikalar ve binalar bu yüzden sonsuz hız değil, daha zengin bir düzey getirir. Halk bu yavaşlamayı iktidara yazmaz.
- **Ekonomi yeni bütçeye alışır.** Açığın fiyatlara ve büyümeye etkisi yaklaşık üç yılda söner. Eskiden 2027'ye göre kalıcıydı; vergi artıran ülke sonsuza dek durgunlukta kalıyordu. Borcun faizi artık talep sayılmaz.
- **Borcun sonu var.** Borç %90'ı ve başlangıcın 30 puan üstünü geçince *kemer sıkma* başlar: harcama kısılır, büyüme ve onay düşer. 100 puan daha artarsa *temerrüt*: borcun yarısı silinir, bir yıl küçülme, üç yıl kimse borç vermez.
- **Yaptırımlar ve ticaret doyar.** Bütün yaptırımlar birlikte büyümeden en çok 4 puan götürür, bütün ticaret anlaşmaları en çok 3 puan getirir.

Kemer sıkma ve temerrüt kendiliğinden olur; oyuncunun ayrı bir kararı yok. Ölçüm aracı: `--economy CUB,AFG`.

**Ölçüm** (üç ayrı dünya, 300'er yıl): hiçbir ülkenin ekonomisi bozulmuyor, denetçi bulgu yazmıyor. Ortanca büyüme %3,4'ten 100 yılda %2'ye, 300 yılda %1,2'ye iniyor; ortanca ülke 100 yılda 11 katına çıkıyor (önceden 50). Dünyada on yılda 1–11 temerrüt oluyor.

### 6.9.2 Yerleşik enflasyon (2026-12-24; sayılar taslak)

Önceden enflasyon hep 2027'deki değerine dönüyordu; Türkiye ne yaparsa yapsın %35'te kalıyordu. Artık döndüğü değer (*yerleşik enflasyon*: insanların alıştığı fiyat artışı) yavaşça kayar (`EconomyModel.SettlesAt`, `Indicators.Settled`):

- **Merkez bankası bağımsızlığı** yerleşik enflasyonun %3 üstündeki bölümünün yarısını siler. Politikadaki alan `steady` (0–0,9).
- **Alışılmış bütçe:** başlangıçtan kalıcı olarak sıkı her GSYH puanı bu bölümden %12 daha siler; gevşek olan ekler. İkisi birlikte en çok %90.
- **Tersi de olur:** bağımsızlık kaldırılırsa ya da bütçe gevşek kalırsa yerleşik enflasyon yükselir; fiyatların sakin olduğu ülkede banka bağımsızlığını yitirmek yaklaşık 5 puan demektir.
- **Hız:** her ay aradaki farkın 1/36'sı; üç yılda yolun üçte ikisi.
- **Bedeli:** inerken büyüme yavaşlar (yılda inen her puan için 0,15; en çok 1,5 puan), yükselirken hızlanır. Kısa vadede gevşetmek bu yüzden çekicidir. Bağımsızlık hükümete bütçenin %0,15'ine ve parti sadakatinden 8 puana mal olur.
- **Örnek:** yalnızca bankayı bağımsız kılan Türkiye on yılda %35'ten %20 dolayına iner, ilk yıl büyüme yarım puandan fazla düşer.
- **AI:** aynı kuralla karar verir, bir yıl ilerisini görür. On yılda bağımsız bankası olmayan 60 ülkeden 17'si (seed 2: 12'si) bağımsızlığa geçti, 4 (seed 2: 5) ülke vazgeçti. Bedel sayıları bu dengeye göre seçildi: bedelsizken 39 ülke geçiyordu, %0,4'te 50 ülke vazgeçiyordu.
- **Uzun koşu** (iki dünya, 100'er yıl): denetçi bulgu yazmadı; yerleşik enflasyondaki kayma ülkelerin onda sekizinde −6 ile +3 puan arasında kaldı, dağılıp gitmiyor.
- **Arayüz:** Ekonomi, Genel durum: "Fiyatlar nereye gidiyor" altında yerleşik enflasyon ve varacağı yer.

### 6.9.3 Yerleşik işsizlik (2026-12-24; sayılar taslak)

Yerleşik enflasyonla aynı kural (`EconomyModel.JobsSettleAt`, `Indicators.Idle`): işsizliğin büyüme olağanken döndüğü değer artık sabit değil. Politikadaki alan `jobs`: %4 üstündeki işsizliğin silinen (eksiyse eklenen) payı.

- **İndirenler:** yüksek eğitim harcaması (%20), esnek çalışma yasası (%15), kamuya alım (%15), düşük asgari ücret (%10). Birlikte en çok %70.
- **Yükseltenler:** eğitimde kesinti ve yüksek asgari ücret (%10'ar); kamuya alımı bitirmek. İşsizliğin az olduğu ülkede bütün pay en az 5 puan üzerinden hesaplanır.
- **Hız:** her ay aradaki farkın 1/60'ı; beş yılda yolun üçte ikisi. Enflasyondan yavaş.
- **Bedeli** yeni değil: bütçe, sendikaların sadakati ve çalışanların onayı bu politikalarda zaten vardı.
- **Asgari ücret tartışmalı bir karar (2026-12-24):** yüksek seviye kamunun ücret faturasını büyütür (GSYH'nin %0,3'ü), işverenleri küstürür, yalnızca düşük eğitimlileri sevindirir; piyasa yanlısı seçmen karşı çıkar, düşük seviyeyi ister. Önce bedelsizdi ve ülkelerin %89'u yükseltiyordu; şimdi on yılda %46–48'i yükseltiyor, %10–11'i indiriyor.
- **Örnek:** esnek çalışma yasası Güney Afrika'nın işsizliğini iki yılda %32,4'ten %31,4'e indirir, yerleşik değer %28'e gider.
- **Hedef:** işsizlik hedefi, bütün bu politikalarla o sürede indirilebilecek payın %60'ıdır.
- **Uzun koşu** (iki dünya, 100'er yıl): denetçi bulgu yazmadı; ortanca işsizlik %5,3'ten 30 yılda %5,3'e, 100 yılda %4,3'e geldi. AI ülkeler çoğunlukla kamuya alımı ve eğitim harcamasını artırıyor.
- **Arayüz:** Ekonomi, Genel durum: "İşsizlik nereye gidiyor".

### 6.9.4 İş dünyasının yatırımı ve vergiler (2026-12-24; sayılar taslak)

İş dünyasının sadakati artık büyümeyi etkiler (`EconomyModel.Investment`): sadakatin kendi olağan değerinden farkı × iş dünyasının gücü × 4 puan, en çok ±1 puan. Güvenen iş dünyası daha çok yatırım yapar, küsen bekler ya da parasını dışarı taşır. Vergi, ödün, sokak olayları ve ekonominin gidişi aynı yoldan işler; yeni bir eylem ya da kayıt alanı yok.

- **AI liderler** bir kararı tartarken bu etkiyi de hesaplar (`Stability.LoyaltyShift`).
- **Vergiler:** yatırım tek başına yetmedi; asıl neden seçmendeki karşılıksız destekti. Yüksek kurumlar vergisi bir ölçüde fiyatlara yansır ve büyümeyi daha çok düşürür, düşük vergi daha gerçek bir seçenektir. Servet vergisi daha az gelir getirir, yalnızca devletçi seçmen destekler.
- **Ölçüm** (iki dünya): on yılda ülkelerin %24–28'i kurumlar vergisini yükseltiyor, %14–15'i düşürüyor (önce %90 ve %0); servet vergisi %35–36 (önce %96). Yüz yılda kurumlar vergisi iki yöne eşit dağılıyor. Ortanca büyüme ve işsizlik değişmedi, denetçi bulgu yazmadı.
- **Araç:** `--weigh all` bütün liderlerin her politikaya başlangıçta nasıl baktığını nedenleriyle yazar. `EconomyTests.Leaders_disagree_about` asgari ücret ve iki vergi için korur.
- **Arayüz:** Ekonomi, Genel durum, "Büyüme nereye gidiyor": "İş dünyasının yatırımı".

### 6.10 Seçimler (kesinleşti ve ilk sürümü uygulandı, 2026-12-18; takvim ve sayılar taslak)

Kullanıcı dört konuda da önerilen seçeneği seçti:
- Seçimi olan her ülkede seçim var; bloğu yazılmamış ülkelere taslak bloklar türetilir.
- Takvim gerçek, veri dosyasında yazılı.
- Oyuncu seçimi kaybederse Devlet Modunda oyun sürer, yeni hükümet gelir; Lider Modunda oyun biter (§12.22).
- Rejim ayarı açıklanan sonucu çarpıtır.

**Takvim** (`politics_2027.toml`, `[elections]`): 23 ülkede bir sonraki ulusal seçim, dönem süresi ve `decides` alanı.
- `decides = false`: seçim lideri belirlemez. Ürdün ve Bahreyn'de meclis, Lübnan'da meclis (cumhurbaşkanını o seçer), İran'da cumhurbaşkanı seçimi (Dinî Lider değişmez).
- Seçimi olmayan ülkeler: Körfez monarşileri (Bahreyn dışında), geçiş dönemindeki Suriye, Filistin, Yemen ve Sana.
- Tarihi henüz belli olmayan seçimler tahmindir ("est.").
- Erken seçim ileride bir karar olarak eklenebilir.

**Taslak bloklar:** Bloğu yazılmamış ve seçimi olan 18 ülkede `build.py` iki kamp türetir. Biri liderin görüşü, öteki onun karşı tarafı (−0,6 × liderin görüşü). Adları, iki kampın en çok ayrıştığı eksenden gelir: "Muhafazakâr kamp" / "Laik-liberal kamp", "Devletçi" / "Piyasacı", "Düzen yanlısı" / "Özgürlükçü". Adlar iktidar ya da muhalefet demez, çünkü seçimle yer değiştirebilirler. Gerçek bloklar yazıldıkça taslaklar kalkar.

**Model** (`Systems/Elections.cs`):
- İnsanlar oy niyetlerine göre oy verir.
- Katılım = 0,45 + 0,5 × aktivizm. Aktif kesimler sandığa daha çok gider.
- **Çarpıtma:** İktidar bloğu, kalan oyların 0,8 × (1 − seçim ayarı)² kadarını kazanır; diğerleri orantılı küçülür. Örnekler: Yunanistan (0,9) neredeyse hiç kaymaz; Türkiye (0,45) %53 → %64; Mısır (0,15) %71 → %88; İran (0,15) %18 → %65.
- En çok açıklanan oyu alan blok kazanır. Koalisyon pazarlığı yok; çoğunluk ve meclis aritmetiği sonra gelebilir.
- **İktidar değişimi:** Seçim lideri belirliyorsa ve kazanan iktidarda değilse, kazanan blok iktidara geçer. Bloğun görüşleriyle yeni bir kurgusal lider çekilir (seed ile). Politikalar kalır; yeni lider ayda bir onları yeniden tartar.
- Sonuç ve iktidar değişimi olay kaydına yazılır. Olaylar ülke başına biriktirilip ülke sırasıyla kayda geçer, böylece paralel çalışma sonucu değiştirmez.

**Arayüz:**
- Yönetim sekmesinde sonraki seçim tarihi, son seçimin açıklanan sonucu ve katılımı görünür. Sonuç çarpıtılmışsa gerçek oylar soluk renkle altında yazar.
- Seçimler ve iktidar değişimleri haber panelinde de çıkar.

**İlk on yılda (AI liderlerle):** Balkan demokrasilerinde iktidar sık değişiyor; Yunanistan'da üç seçimde iki kez. Türkiye'de ittifak kazanıyor; Mısır, İran ve Transdinyester'de sonuç çarpıtma sayesinde değişmiyor. Kuzey Makedonya'da iktidara gelen laik-liberal kamp din eğitimini kaldırdı.

### 6.11 Elitler, protesto ve iktidar kaybı (kesinleşti ve ilk sürümü uygulandı, 2026-12-18; sayılar taslak)

Selectorate theory'nin öteki yarısı: lider yalnızca halkı değil, devleti ayakta tutanları da gözetir. Kullanıcı dört konuda da önerilen seçeneği seçti:
- Sadakat politika verisiyle ve birkaç genel etkenle değişir.
- Darbe görünür bir risktir; ayda bir zar atılır.
- Protestonun yoğunluğu var ve devrim yolu açık.
- Liderin iki aracı var: elite ödün ve bastırma.

**Modifier türleri:** Onay ve güvene ek olarak iki yeni etki türü var:
- `unrest`: hücrenin protestoya hazırlığı.
- `loyalty`: bir elitin sadakati; hiçbir hücreye dokunmaz.

Hepsi kaynağıyla kaydedilir, "neden?" sorusu elitler için de yanıtlanır.

**Sadakat** (`Systems/Stability.cs`, aylık): Her elitin sadakati kendi taban değerine artı modifier'lara doğru ayda farkın 1/4'ü kadar kayar. Kaynaklar:
- Politikalar (`policies_2027.toml`): din eğitimi din kurumunu, asgari ücret desteği sendikaları memnun eder, iş dünyasını kızdırır. Yolsuzlukla mücadele iktidar partisini kızdırır.
- Genel etkenler, her ay yeniden hesaplanır:
  - İş dünyası enflasyona, büyümeye ve işsizliğe tepki verir; sendikalar fiyatlara ve işsizliğe.
  - Ordu ve iktidar partisi liderin halk desteğine bakar.
  - Güvenlik güçleri protestoları bastırmaktan yorulur; ordu ve iş dünyası sokak olaylarından rahatsız olur.
- Eylemler (ödün).

**Protesto** (haftalık, kamuoyuyla birlikte): Hücrenin sokaktaki payı = aktivizm × (0,12 × kızgınlık + huzursuzluk) × korku.
- Kızgınlık: onay %50'nin altına indikçe artar.
- Huzursuzluk: `unrest` modifier'larının toplamı.
- Korku = 0,4 + 0,6 × (basın + yargı) / 2. Özgür olmayan ülkede insanlar evde kalır.
- Çarpıtılmış seçim huzursuzluk ekler: iktidara eklenen her oy puanı için 0,5, 240 günde söner. İran'da büyük, Türkiye'de orta etki.
- Protesto büyümeyi düşürür: sokaktaki her %1 için 0,1 puan.
- Arayüz düzeyleri: sakin (<%0,5), küçük (<%2), büyük (<%5), kitlesel. Haritada %2'nin üstündeki illerde pankart işareti durur (`Map/ProtestLayer.cs`): %2 bir, %3,5 iki, %5 üç pankart. Uzaktan bakınca yalnızca birbirine değmeyecek kadarı çizilir, en büyükler öncelikli. İmleç ilin üzerindeyken alttaki satır payı yazar.

**Darbe:** Ordu ve güvenlik güçleri için aylık ihtimal = 0,08 × güç × ((0,5 − sadakat) / 0,3)² × (1 + 10 × protesto).
- Sadakat %50'nin üstündeyse risk yok.
- Başarı şansı silahlı elitin gücüyle artar, öteki silahlı elitin gücü × sadakatiyle azalır, kargaşayla artar.
- **Başarılı darbe:** Askerî lider (liderin görüşleri, otorite ekseni −0,8). İktidar bloğu yok. Rejim sertleşir: seçim −0,3, basın ve yargı −0,25, koalisyon yarıya iner. İktidar partisinin gücü yarıya iner. Seçim en az üç yıl ertelenir.
- **Başarısız darbe:** Tasfiye (darbecilerin gücü ×0,6, yerine gelenler sadık). Öteki silahlı elit güçlenir. Rejim sertleşir. Lidere onay geçici olarak artar.

**Devrim:** Aylık ihtimal = 0,5 × sokak × (0,1 + 0,9 × kaçış).
- Sokak: protesto %5'ten %15'e çıktıkça 0'dan 1'e.
- Kaçış: silahlı elitlerin sadakati %55'in altına indikçe güçleriyle ağırlıklı artar.
- Sonuç: En güçlü muhalefet bloğu yönetime gelir (blok yoksa ortalama vatandaş gibi düşünen bir lider). Rejim açılır: seçim ve basın +0,3, yargı +0,15, koalisyon +0,3. Bir yıl içinde seçim yapılır. Silahlı elitlerin sadakati %50'den başlar.

Tüm zarlar her ay aynı sırayla çekilir; böylece rastgele akış olaylara bağlı kalmaz ve oyun aynen tekrar oynanır.

**Eylemler** (`tools/politics/actions_2027.toml`): Politikadan farkı, açılıp kapanmaz; bir kez yapılır ve etkisi söner. Bekleme süreli ve bir yıl boyunca bütçeye yük olur.
- **Elite ödün:** Seçilen elitin sadakati +0,20; 365 günde %30'una iner. Maliyeti GSYH'nin %0,3'ü. Her elit için ayrı 180 gün bekleme.
- **Bastırma:** Huzursuzluk −0,25 (120 günde söner). Gençler ve eğitimliler bir yıl öfkeli kalır. Güven −0,04. Otorite yanlıları onaylar, özgürlükçüler karşı çıkar. Güvenlik güçlerinin gücü kalıcı +0,03. Bekleme süresi 90 gün.

**AI:** Lider artık iki şeyi daha tartar:
- Bir yıl içinde iktidarı kaybetme riskinin değişimi: %1 daha az risk, koalisyonda 1 puan onay değerinde.
- Dar koalisyonlarda elitlerin sadakati: güç × sadakat değişimi × (1 − koalisyon genişliği) × 0,15.

Eylemlerde liderin inancı hesaba katılmaz; eylem bir araçtır, ilkeden yapılmaz. İlk denemede çok otoriter ve inançlı liderler protesto yokken her 90 günde bir bastırıyordu.

**İlk on yılda:**
- Birkaç ödün var (İran ve BAE güvenlik güçlerine, Umman aşiretlere). Gereksiz bastırma yok.
- Darbe ya da devrim olmadı. Elitlerin başlangıç sadakati yüksek ve İran'daki protesto (%3) devrim eşiğinin altında.
- Testler zorlanmış durumlarda darbenin ve devrimin işlediğini gösteriyor.

**Performans:** AI her ay daha çok seçenek tartıyor (politikalar, bastırma, her elite ödün). Yalnızca elitleri etkileyen ödünler tek bir kamuoyu tahminini paylaşır. Aynı makine yükü altında tick süresi son commit'e göre yaklaşık 1,5–2 kat. Ölçüm sırasında makine meşguldü (%70 işlemci); boş makinede ilk ölçüm 0,67 ms idi. Bütçe 5 ms.

### 6.12 Liderin kişiliği ve hafızası (kesinleşti ve ilk sürümü uygulandı, 2026-12-19; sayılar taslak)

Amaç, AI liderlerin aynı durumda farklı davranması ve geçmişten etkilenmesi. LLM yok (kural 2). Her şey seed'den ve kurallardan türer, deterministiktir ve ucuzdur.

**Kişilik:** Altı özellik, her biri 0–1. Lider çekilirken seed ile çekilir; aralıkları veri belirler (`tools/politics/leaders_2027.toml`). Önce varsayılan, sonra monarşi, sonra iktidara geliş yolu (seçim, darbe, devrim) aralığı daraltır. Darbeyle gelen kuşkulu ve kincidir, seçimle gelen daha popülisttir. İnanç ayrı kalır.

| Özellik | Etkisi (0,5 = etkisiz; ağırlıklar 0,5–1,5 kat) |
|---|---|
| Risk | Eşik ve iktidar kaybı korkusu düşer: küçük kazançlarda da harekete geçer |
| Halk | Koalisyon onayını büyütür, elit sadakatini küçültür |
| Sabır | Ufuk 6–18 ay; daha az yanılır; dersleri daha uzun sürer |
| Tutum | Bütçe ağırlığı |
| Kuşku | Darbe riski devrim riskinden daha ağır tartılır |
| Kin | Güvensizlik daha uzun sürer (2–8 yıl) |

Arayüz kişiliği açıkça gösterir: en belirgin iki özellikten bir etiket (ör. "savurgan, temkinli") ve altı değer.

**Yanılgı ve ders:** Her lider her politikanın ve eylemin onaya etkisini kendine özgü bir oranda abartır ya da küçümser (en çok ±%60; sabırlı lider daha az). Oran lider ve karar başına sabittir, liderin seed'inden çekilir. Lider kararından 90 gün sonra kararın kendi koalisyonundaki etkisine bakar; bu, oyuncunun gördüğü "neden?" satırıyla aynı ölçümdür. Fark yarım puanı geçerse ders alır. Ders yanılgıyı düzeltir; hem açma hem kapama kararında geçerlidir. Ders zamanla söner ve eski kanı geri döner. Oyuncunun kararları değerlendirilmez.

**Güvensizlik:** Darbe girişimi, darbecilere tam güvensizlik bırakır. Ödün verildiği halde sadakati 2 puandan fazla düşen elite yarım güvensizlik kalır. Lider güvenmediği elitin sadakatini %30'a kadar düşük görür ve ona ödün vermenin faydasını güvensizlik oranında küçültür.

**Lider değişince:** Kişisel kinler ve bekleyen değerlendirmeler gider. Dersler devlette yarıya iner.

**Arayüz:** Hükümet sekmesinde "Hafıza" bölümü en güçlü üç anıyı kısa satırlarla gösterir ("Asgari ücret desteği: beklenenden kötü", "Güvenmiyor: Ordu (darbe girişimi)"). Deneyime dayanan kararlar haberlerde "deneyimine dayanarak" gerekçesiyle görünür.

**İlk on yılda:** Kararların çoğu ilk aylarda alınıyor; dersler ise sonradan geliyor (3. yılda 18 ders). Bu yüzden deneyimle değişen karar az. Darbe olmadığı için güvensizlik de oluşmuyor; testler ikisini zorlanmış durumlarda gösteriyor. Ortalama tick 0,7–1,2 ms (makine meşguldü).

### 6.13 Karar süreci: kanun, kararname, meclis ve veto (kesinleşti ve ilk sürümü uygulandı, 2026-12-19; kurumlar ve sayılar taslak)

Amaç, bir politikanın her ülkede o ülkenin gerçek karar yoluyla değişmesi ve politikaların sayıca derinlik kazanması. Kullanıcı dört konuda da önerilen seçeneği seçti.

**Politikalar:** 12 alanda 48 politika (`tools/politics/policies_2027.toml`): ekonomi, vergi, sosyal yardım, çalışma hayatı, eğitim, sağlık, din, medya ve internet, güvenlik, göç, kimlik ve yerel yönetim, devlet yönetimi. Bir politika ya açık/kapalıdır ya da seviyelidir (ör. düşük, olağan, yüksek). Her ülke 2027'deki seviyesinden başlar (`start`, ülkeye göre `start_in`). Bu başlangıç durumudur: bütçe verisi onu zaten içerir, halk ona alışıktır. Bu yüzden maliyet, büyüme ve kamuoyu etkileri başlangıçtan farka göre hesaplanır. Mısır'da akaryakıt sübvansiyonunu kaldırmak bütçeye kazandırır ve halkı kızdırır; Türkiye'de koymak bütçeye yük olur.

**Kurumlar** (`tools/politics/institutions_2027.toml`): her ülkenin meclisi (adı, sandalye sayısı, seçim sistemi, baraj, yetkisi, görüşme süresi), varsa yürütme vetosu (meclisin aşmak için gereken payı) ve varsa denetim kurulu (görüşleriyle). Meclisin yetkisi üç türlüdür:
- **Tam** (22 ülke): kanun gerektiren politika meclise tasarı olarak gider; görüşülür, sonra oylanır.
- **Danışma** (7 ülke: Suudi Arabistan, Katar, BAE, Umman, Bahreyn, Suriye, Sana yönetimi): meclis görüşür, engelleyemez.
- **Yok** (Filistin, Yemen, Kuveyt): her şey kararnameyle.

Politikanın `law` alanı kanun mu kararname mi gerektiğini söyler. Kararname 7 günde yürürlüğe girer. Bloğu tek olan bir ülkede tam yetkili meclis danışmaya düşer.

**Sandalyeler:** Seçim sonucundan, sisteme göre dağıtılır: nispi temsilde barajlı d'Hondt, çoğunluk sisteminde küp kuralı, karma sistemde yarı yarıya. Başlangıçta açıklanan oy niyetinden hesaplanır; ama iktidar 2027'deki çoğunluğunu korur, çünkü bloklar taslak ve oy niyeti son seçimin sonucu değil. İlk seçimden sonra sandalyeler oyları izler.

**Oylama:** Hükümet bloğu hükümetin tasarısına evet der; başkasının tasarısında liderin görüşüyle oy verir. Başkasının tasarısında güç odaklarının (ordu, iş dünyası…) öfkesini de güçleri oranında sayar; memnuniyetleri ise oy getirmez, çünkü hükümet onu kendisi teklif edebilir. Diğer bloklar tasarıdan ne kazanacaklarına bakar: değişikliğin onay etkilerinin kendi görüşlerine, hitap ettikleri gruplara ve herkese etkisi, eksi maliyeti (piyasacı kamp maliyeti daha çok önemser; hükümet bloğu ayrıca bütçeyi düşünür). Kazanç sıfırın biraz üstündeyse evet. Sandalyelerin yarısından fazlası evet derse geçer.

**Veto, kurul, mahkeme:**
- Bir bloğun meclisten geçirdiği kanun, vetosu olan ülkede 30 gün onay bekler. Yürütme veto edebilir; meclis aşma payını geçtiyse edemez. Veto halkın güvenini biraz düşürür (180 günde söner). Veto edilmezse yürürlüğe girer.
- Denetim kurulu (İran'daki Anayasayı Koruyucular Konseyi) görüşüne aykırı kanunu meclis kabul etse bile durdurur.
- Mahkemeler, hakları kısan bir artışı `0,6 × bağımsızlık × hak kısıtlaması` olasılığıyla iptal eder.

**Muhalefetin teklifleri:** Her blok ayda bir, sırayla değişen 6 politikalık gündemine bakar; kendi kazancı en büyük olan ve meclisten geçecek değişikliği teklif eder. Ülkede aynı anda en çok 2 blok teklifi bekler. Hükümetin çoğunluğu varsa muhalefetin teklifleri pek geçmez; çoğunluğu kaybeden hükümet, muhalefetin kanunlarıyla yüz yüze gelir.

**AI lider:** Ayda 8 politikalık, sırayla değişen bir gündeme bakar (kural 8: düşünme zamana yayılır) ve yalnızca bir seviye yukarı ya da aşağı değişiklikleri tartar. Geçmeyecek bir tasarıyı ve kurulun durduracağı bir kanunu sunmaz. Onay bekleyen kanunları, kendisi sunmuş olsaydı nasıl tartacaksa öyle tartar; sonucu eşiğin altındaysa veto eder.

**Arayüz:** Paneller kapatılabilir; üstteki çubuktan ya da B ve P tuşlarıyla yeniden açılır; H gazeteyi açar (§12.20). Boyut ve yer değiştirme sanat tasarımıyla gelecek. Politika paneli alanlara ayrıldı; her politika seviyeleriyle, maliyetiyle ve karar yoluyla (kanun, danışma, kararname) görünür; oyuncu bir seviyeye tıklayarak önerir. "Meclis" görünümü sandalyeleri, vetoyu, kurulu, mahkemeleri, gündemdeki tasarıları ve son oylamaları gösterir; oyuncu onay bekleyen kanunu buradan veto eder. Gazete (§12.20) tasarıları, oylamaları, vetoları ve iptalleri yazar.

**İlk on yılda:** AI liderler 10 yılda ~560 politika değişikliği yapıyor (önceki 6 politikalı sürümde birkaç düzine). Hükümetler çoğunluğunu koruduğu için muhalefet teklifleri az. Mahkemeler birkaç değişikliği iptal ediyor. Ortalama tick 1,2–1,5 ms (makine meşguldü; AI payı ~1 ms). Simülasyon deterministik.

### 6.14 Diplomasi ve dış güçler (kesinleşti ve ilk sürümü uygulandı, 2026-12-19; ilişkiler ve sayılar taslak)

Amaç, ülkelerin birbirine ve büyük güçlere karşı davranması ve bunun iç siyasete yansıması. Savaş yok; askerî güç şimdilik yalnızca bir sayı. Kullanıcı dört konuda da önerilen seçeneği seçti.

**Aktörler:** Haritadaki 32 oynanabilir ülke ve dört büyük güç (ABD, Rusya, AB, Çin; §9.2). Haritada `power` türüyle yer alırlar; Rusya illerini korur, diğerlerinin ili yok.

**İlişkiler** (`tools/diplomacy/diplomacy_2027.toml` → `game/assets/diplomacy/diplomacy.json`, çekirdekte `Diplomacy/`): Her yönlü çiftin bir **bakışı** (−1 düşmanca, +1 yakın) ve bir **güveni** (0–1) var. Önemli çiftler elle yazılır, iki yönlü ya da tek yönlü; geri kalanı türetilir: aynı bölgeden olmak artı, ideoloji uzaklığı eksi. Değişiklikler kaynağıyla `RelationModifier` olarak kaydedilir, söner ya da kalıcı bir pay bırakır; bu hafızadır ve arayüz nedenini gösterir. Her kimlik grubunun da yabancı aktörlere bir **bakışı** var (elle yazılmamışsa hükümetin bakışının yarısı).

**Araçlar** (`ForeignMove` komutu, kurallar `Foreign.Plan` içinde; oyuncu ve AI için aynı):
- **Açıklama:** destek, kınama, büyükelçiyi çağırmak. Karşı tarafın ve onu önemseyen ülkelerin bakışını bir süre değiştirir; etkisi tamamen söner. Aynı ülke için yılda bir.
- **Yardım:** yıllık tutar. Veren için bütçe yükü, alan için rahatlık; alan ısınır, ordusu ve iş dünyası memnun olur. Kesmek bir süre kızdırır. Küçük ülkeler GSYİH'nin %2'sinden fazlasını veremez; büyük güçlerin bir yardım bütçesi var.
- **Yaptırım:** hedefin büyümesini düşürür (büyük gücünkü çok daha sert), iş dünyasını kızdırır, ama halk bir süre hükümetin arkasında toplanır. Uygulayan da biraz kaybeder.
- **Anlaşmalar:** ticaret ve güvenlik. Karşı taraf kabul etmeli; teklif 30 gün bekler, yanıtsız kalırsa düşer. Reddedilen bir yıl aynı teklifi yineleyemez; bir ülke yılda bir teklif verebilir. Ticaret büyümeyi artırır (küçük ekonomi daha çok kazanır); güvenlik bakışı ve büyük güçle yapılırsa ordunun sadakatini artırır. Çekilmek ortağı kızdırır ve herkesin güvenini azaltır, güvenlik anlaşmasında daha çok.
- **AB:** üyeler ortak pazarda ve savunma maddesinde olduğundan aralarında ayrı anlaşma yapmaz. AB'nin her adımı oybirliği ister: karşı tarafa çok olumsuz bakan bir üye anlaşmayı, çok olumlu bakan bir üye yaptırımı veto eder. Veto haber olur.

**İç siyasete etkisi:** Her adımın halkta karşılığı var: halkın sevdiği ülkeye destek onayı artırır, sevmediğine yakınlaşmak düşürür (kimlik grubuna göre). Yardım, yaptırım ve anlaşmalar ekonomiye başlangıca göre fark olarak girer (`EconomyModel.PolicyEffects`), bütçeyi ve büyümeyi değiştirir.

**AI lider** (`LeaderBrain`): Ayda 2 aktörlük dönen bir dış gündeme bakar: büyük güçler, kendi bölgesi, bağı olan ve hakkında güçlü düşündüğü ülkeler. Adımları politikalarla aynı ölçüyle tartar (koalisyonun onayı, bütçe, güç, inanç) ve bir de **dış itibar** ekler: diğer hükümetlerin bakışındaki değişim, güçlerine, verdikleri yardıma ve güvenlik bağına göre ağırlıklı. Teklif, kabul edilme olasılığıyla çarpılır. Gelen teklifleri her ay yanıtlar.

**Büyük güçlerin AI'ı** (`PowerBrain`): Aylık ve kurallı. Teklifleri bakışa ve güvene göre yanıtlar; sonra en çok bir adım: önem verdiği bir ülkeyle ilişki çökerse yaptırım, düzelirse kaldırma; dostuna yardım, düşmana kesme; dostuna anlaşma; bakışı belirgin değişince yılda bir açıklama.

**Arayüz:** Bilgi panelinde "Dış" sekmesi: anlaşmalar, yardım, yaptırımlar, büyük güçlerle ve en yakın/en gergin ülkelerle ilişki (iki yönlü bakış, güven, halkın bakışı, nedenler). Oyuncunun politika panelinde "Diplomasi" görünümü: bekleyen teklifler (kabul/ret), karşı taraf seçimi ve adımlar; kuralın izin vermediği adım nedeniyle soluk görünür. Haberler adımları yazar.

**İlk on yılda:** ~370 açıklama, ~80 teklif ve ~20 yeni anlaşma, birkaç yaptırım ve yardım değişikliği. Adaylar AB'ye ısınıyor, İsrail–Filistin gerginleşiyor. Ortalama tick ~1,2 ms. Simülasyon deterministik.

### 6.15 Kriz pazarlığı ve toprak talepleri (kesinleşti ve ilk sürümü uygulandı, 2026-12-19; sayılar taslak)

Savaştan önceki adım. Fearon'a göre (§4.2) savaş, pazarlığın başarısız olmasıdır. Ülkeler önce birbirinden bir şey isteyebilmeli, ancak ondan sonra savaş gelir. Kullanıcı dört konuda da önerilen seçeneği seçti. Veri `tools/diplomacy/crisis_2027.toml` dosyasında, `diplomacy.json` içine yazılır; çekirdekte `Conflict/`, `WorldState.Crises`, AI'da `Ai/CrisisMind.cs`.

**Talepler** (`MakeDemand`):
- **Politika:** bir politikanın belli bir seviyeye gelmesi. Listede soydaş azınlığa ana dilde eğitim ve yerinden yönetim (soydaş talebi) ile askerî harcamanın azaltılması (rakip talebi) var.
- **Anlaşma:** bir ülkeyle güvenlik anlaşmasından çekilme.
- **Yaptırım:** talep edene uygulanan yaptırımların kaldırılması.
- **Toprak:** talep sahibi karşı taraftan talebini **tanımasını**, karşı taraf da talep sahibinden talebinden **vazgeçmesini** isteyebilir.

TARTISMALI_BOLGELER.md'deki toprak talepleri katmanı ilk kez veriye girdi. 13 talep var: Kosova, Kuzey Kıbrıs, Transdinyester, iki Yemen, Golan, Doğu Kudüs (kutsal), Hatay (sembolik), Ebu Musa ve Tunb, Ege'de iki taraflı talepler, Doğu Akdeniz, Abdullah Körfezi. Talep türü çekirdek, tarihî ya da sembolik olabilir. Haritada sahiplik değişmez; tanınan talep savaş ve barışta kullanılmak üzere kayıtta kalır. Baskıyla değiştirilen politika beş yıl geri alınamaz.

**Tırmanma merdiveni:**
- Basamaklar: uyarı → açık tehdit → askerî yığınak → ültimatom. Her basamakta en az iki hafta beklenir.
- Açık tehditten sonra geri adım atan lider halkın önünde verdiği sözün bedelini öder: onay ve **kararlılık itibarı** kaybeder. Bedel basamakla büyür (audience cost).
- Her basamak, hedefi seven ülkeleri baskı yapandan soğutur.
- Hedef de yığınak yapabilir. Yığınak bütçeye yıllık GSYH'nin %0,4'ü kadar yük getirir, çatışmada gücü ×1,3 artırır.
- Ültimatom bir ay sürer. Süre dolunca tehdit eden ya saldırır ya da geri adım atar. Bir ay daha bir şey yapmazsa geri adım atmış sayılır; tırmanmadan bekleyen kriz de sekiz ayda söner.
- Bir ülke aynı anda bir kriz yürütebilir, yılda en çok bir kriz başlatabilir. Bir ülke en çok iki krizin hedefi olabilir.

**Boyun eğme:** Hedef istenen şeyi yapar. Onay kaybı talebin ağırlığıyla orantılıdır (çekirdek toprak 1, kutsal ×1,5), itibarı düşer, baskı yapana bakışı kötüleşir. Talep eden kazanır.

**Sınırlı çatışma** (savaş sistemi gelene kadar son basamak):
- Sonucu güç oranına göre zar belirler. Güç şunlardan gelir: askerî ağırlık, yığınak, ordunun sadakati, savunanın ×1,25 avantajı ve güvence verenlerin katkısı (gücünün %60'ı, büyük güçlerin %40'ı).
- Tehdit eden kazanırsa hedef talebi yerine getirir.
- İki taraf da kayıp ve bir yıllık büyüme kaybı yaşar; kaybedenin ordusu liderine soğur.
- İki taraf birbirini kalıcı olarak kötü görür. Diğer ülkeler saldırana, hedefe bakışlarına göre tepki verir.

**Güvenceler:** Krizdeki iki taraf da başka ülkelerden açık destek isteyebilir, her tarafta en çok iki garantör olabilir. Güvence veren çatışmaya kendi gücüyle girer. Güvenceden dönmek, korunanın ve herkesin güvenini, ayrıca kararlılık itibarını düşürür. Güvenlik ortağının isteğini reddetmek de güveni sarsar. Büyük güçler önem verdikleri ve daha iyi gördükleri tarafa kurallı biçimde güvence verir.

**Gürültülü inanç:**
- Her lider karşı tarafın gücünü kendi ölçüsünde yanlış okur. En sabırsız lider ±%50'ye kadar yanılır. Yanılgı lider ve ülke başına sabittir, liderin algı tohumundan gelir (§6.12).
- Güvence verenlerin gelip gelmeyeceğini onların itibarından tahmin eder; güvence vermemiş güvenlik ortaklarından da biraz yardım bekler.
- Karşı tarafın gerçekten saldırıp saldırmayacağını itibarından ve saldırının ona değip değmeyeceğinden kestirir.
- Oyuncu da şansını kendi liderinin gözüyle görür (kural 7).

**AI:**
- Her seçeneği diğer kararlarla aynı birimde (koalisyonun onayı) tartar: boyun eğmenin, geri adımın ve çatışmanın değerini, inandığı olasılıklarla.
- Tehdit eden, hedefin boyun eğip eğmeyeceğini kendi tahminiyle hesaplar. Gözü kara liderler kazancı daha çok önemser.
- Yeni krize ancak kazanç eşiğin dört katını geçerse girer.
- Böylece güçlü taraf zayıfı zorlar, güçlü bir garantör tehdidi geri adıma çevirir, yanlış okunan güç çatışmaya yol açar.

**İlk on yılda:** Yaklaşık 24 kriz, 11 boyun eğme, 4 geri adım, 7 çatışma ve 36 güvence. Örnekler:
- Yunanistan, Kuzey Kıbrıs'tan yaptırımını kaldırmasını istedi; Türkiye Kuzey Kıbrıs'a güvence verince geri adım attı.
- İsrail, Suriye'den askerî harcamayı azaltmasını istedi; Suriye boyun eğdi.
- Türkiye, Bulgaristan'dan Türk azınlık için yerinden yönetim istedi.

**Altyapı:** Bir ülkenin sistemi, başka ülkelerin verisini değiştiren bir sonuca karar verirse (ifşa olan operasyon, süresi dolan kriz), bunu paralel aşamada yapmaz. Sonuç aşamanın sonuna ertelenir ve ülke sırasıyla uygulanır (`WorldState.Defer`). Propagandada bu kural ihlal edilmişti ve nadir bir çökme ile determinizm riski doğuruyordu; birlikte düzeltildi.

**Verilen söz bağlar (2026-12-23).** Baskıyla verilen söz beş yıl (`commitment_days`), barış anlaşmasında verilen on yıl (`commitment_peace_days`) sürer: değiştirilen politika geri alınamaz, bozdurulan güvenlik anlaşması iki taraftan da yeniden önerilemez, kaldırtılan yaptırım geri konamaz (`Pledge`, `CrisisTable.Bound`). Sözü alan ülke yaptırım uygular ya da savaş açarsa söz düşer. Kural oyuncu ve AI için aynı.

**AI krizde ve savaşta neyi daha dikkatli tartar (2026-12-23).**
- Komşu olmayan ülkede kazanma ihtimali uzaklıkla azalır, savaşın gideri uzaklıkla artar (`CrisisMind.Carry`). Aynı deniz bölgesine kıyısı olanlar komşu sayılır.
- Eskiden savaştığı ülkeyle yeni savaş daha pahalıdır; bu otuz yılda unutulur (`WarMind.Again`).
- Ekonomisine neredeyse hiç dokunmayan yaptırım için kriz açmaz (`CrisisMind.SanctionMatters`).

### 6.15.1 Oyun içinde talep açmak ve toprak almak (ilk sürümü uygulandı, 2026-12-23; sayılar taslak)

Verideki 46 talep 2027'nin talepleridir. Artık her ülke yeni talep açabilir (`OpenClaim`, kurallar `Conflict/Claims.cs`, ayarlar `crisis_2027.toml` `[opening]`). Yeni bir savaş yolu eklenmedi: talep açmak, var olan kriz, savaş ve barış masası yolunun kapısıdır.

**Hangi il istenebilir:** sınırımızdaki il, savaşta elimizde tuttuğumuz il ve 2027'de bizim olan her il. İstenemeyenler: başkent, güvenlik ortağının toprağı, vazgeçtiğimiz bir talebin konusu olan il. İki talep arasında 180 gün geçmeli; elde tutulan il için 30 gün.

**Gerekçe bedeli belirler:**
- *Kaybedilmiş toprak* (2027'de bizimdi): dünya tepki göstermez.
- *Soydaş* (il halkının en az dörtte biri bize çok sıcak bakan bir kimlik grubundan; ülkenin geneli öyle bakıyorsa sayılmaz): pay büyüdükçe tepki azalır.
- *Gerekçesiz:* her ülkenin bize bakışı ve güveni düşer. Meclis böyle bir savaşa kendi toprak talebi gibi evet demez.
- İlin sahibinin bakışı her durumda düşer. İl gerçekten alınınca dünyanın tepkisi iki katıyla gelir.

**Toprak nasıl geçer:**
- Krizde boyun eğen, ili verir; bunun onay bedeli sıradan boyun eğmenin iki katı.
- Savaşta talebin kabulü ili getirir; elde tutulan ve talep edilen iller ayrıca istenebilir.
- Askerî operasyon ve sınır çatışması toprak almaz.
- 2027'nin talepleri değişmedi: onlarda tanımak yalnızca tanımaktır.

**Alınan il direnir:** halkı yeni yönetime düşük onayla başlar ve protestoya yatkındır; direniş on yılda söner. Eskiden bizim olan ilde çok daha hafiftir.

**AI aynı kurallarla açar** (`CrisisMind.OpenClaim`): sevmediği ve kendinden güçlü olmayan bir komşudan, liderin sertliğine ve risk isteğine göre; toprağın değerini dünyadaki itibar kaybıyla tartar. Savaşta üstünse elinde tuttuğu illeri ister.

**Ölçüm** (10 yıl, iki ayrı seed): dünyada 4 ve 12 yeni talep, 2 ve 4 savaş, 1 ve 3 devredilen il. Dünya bir fetih oyununa dönmüyor. AI'ın açtığı taleplerin hepsi gerekçesiz çıktı; bkz. BILINEN_HATALAR.

**Arayüz:** yabancı bir ilin panelinde "Toprak talebi" bölümü gerekçeyi, bedeli ve "Talep aç" düğmesini gösterir. Talep açılınca gazeteye haber olur.

### 6.16 Savaş ve barış (kesinleşti ve ilk sürümü uygulandı, 2026-12-19; sayılar taslak)

Krizin son basamağının devamı. Kullanıcı dört konuda da önerilen seçeneği seçti. Veri `tools/diplomacy/crisis_2027.toml` dosyasında (`[war]`, `[war.capitals]`). Çekirdekte `Conflict/Wars.cs` (kurallar), `Conflict/WarTable.cs` (`WorldState.Wars`) ve `Systems/War.cs` var. AI kodu `Ai/WarMind.cs` dosyasında.

**Başlangıç: krizden ya da doğrudan.** 2026-12-21'den beri savaş ülkenin anayasal yolundan geçer ve krizsiz de başlatılabilir; askerî operasyon da var (§6.16.2).
- Ültimatom süresi dolunca tehdit eden üç şeyden birini seçer: sınırlı çatışma, savaş ya da geri adım.
- Savaş için iki tarafın, müttefikleriyle birlikte, kara sınırı olmalı. Örneğin Türkiye ile Kıbrıs arasında yalnızca çatışma olabilir.
- Krizde güvence verenler kendiliğinden savaşa girer.
- İki ana tarafın güvenlik ortakları (AB üyeleri için AB) savaşa çağrılır. Çağrıya bir ay içinde katılınır ya da reddedilir. Reddetmek çağıranın güvenini düşürür.
- Sonradan savaştan çekilen müttefik, güvenceden dönmüş gibi herkesin güvenini kaybeder. Ana taraflar savaştan çekilemez; savaş yalnızca barışla biter.
- Savaşan ülke kriz başlatamaz.

**Cephe sistemi** (ordu birimi yok). 2026-12-21'den beri ordu katmanı olan dünyada bunun yerine §6.16.1'deki birlikler savaşır; bu kurallar yalnızca ordusuz kurulan dünyada (bazı testler) işler:
- İki tarafın tuttuğu illerin komşu olduğu her ülke çifti arasında bir cephe oluşur. Cephenin uzunluğu, sınırdaki il çifti sayısıdır.
- Her ülke cephe başına bir tutum seçer: savunma, baskı ya da taarruz.
- Tutumun dört değeri var: taarruz gücü, savunma gücü, cepheye ayrılan kuvvet payı ve yıpranma.
- Ülke kuvvetini cephelerine uzunluk ve tutuma göre böler. Taarruz kuvveti o cepheye toplar.
- İsteğe bağlı bir hedef il seçilebilir. Seçilmezse sıra şöyledir: önce tarafın işgal edilmiş kendi toprağı, sonra talep edilen iller, sonra düşman başkentine giden yol.
- Kuvvetin kaynakları: askerî ağırlık, tam seferberlik (×1,3) ve ordunun lidere sadakati. Zorunlu askerlik ×1,15 ya da ×1,3 ekler; savaş yorgunluğu kuvveti azaltır.
- Cephesi olmayan müttefikler ve büyük güçler, güçlerinin bir payıyla (%60, büyük güç %40) taraflarının bütün hattına destek verir.
- Cephe haftada bir ilerler. Taarruzun savunmayı ne kadar aştığına küçük bir şans payı eklenir. Kendi tarafının toprağını savunan ×1,15 avantaj alır.
- Nüfus yoğunluğu km² başına 300'ü geçen illerde kent savaşı ilerlemeyi yarıya düşürür.
- İlerleme %100 olunca il el değiştirir. Sahiplik değişmez, yalnızca kontrol değişir; haritada işgal taraması görünür.
- Geri alınan il savaştan önceki hâline döner.
- **İkmal:** cephedeki illerin başkente, tarafın tuttuğu topraklar üzerinden bağlı olanlarının payı. Bağlantısı kesilen kuvvet yarı gücüyle savaşır. 32 ülkenin başkenti veride.

**Savaş yorgunluğu**, kesimlere göre:
- Her hafta birikir. Kaynakları: kayıplar (tutuma göre), işgal edilen nüfus payı, düşen başkent ve geçen zaman.
- Herkesin onayını düşürür.
- Askerlik çağındaki gençleri (18-29) daha çok etkiler; zorunlu askerlik seviyesiyle bu etki artar.
- Askerin çoğunu veren kırsalı da daha çok etkiler.
- Onay düşünce protesto, darbe riski ve seçim kaybı mevcut sistemlerden kendiliğinden gelir.
- Savaşın başında halk kenetlenir: savunan +6, saldıran +2 onay, altı ayda söner.
- Barıştan sonra yorgunluğun kalanı bir yılda söner.

**Ekonomi:**
- Savaş ana taraflara yılda GSYH'nin %1,5'i, müttefiklere %0,5'i kadar bütçe yükü getirir.
- Büyümeden yılda 2 puan götürür. İşgal edilen her nüfus payı için ek kayıp vardır.

**Barış:** pazarlıkla, yalnızca talep edilen toprak el değiştirir. 2026-12-22'den beri şartlar madde madde seçilir (§6.16.4).
- Ana taraflardan biri teklif verir; diğeri bir ay içinde kabul ya da reddeder.
- Kazanan taraf şunları isteyebilir:
  - Krizdeki talebin kabulü. Savunan kazanırsa saldıran toprak talebinden vazgeçer.
  - Kendi tarafının tuttuğu ve kendisinin talep ettiği iller. Başkent ve devri talebi aşan iller (Ebu Musa'nın bulunduğu Hürmüzgan) bunun dışındadır.
  - Beş yıl boyunca, yılda GSYH'nin %0,5'i olan 1-3 seviyede tazminat.
- Devredilen ilin halkı ve GSYH payı yeni sahibine geçer. Halk yeni ülkenin görüş dağılımını alır ve ilk kimlik grubunda sayılır. Bu, iller kendi hücrelerini tutana kadar bir sadeleştirmedir.
- Savaşın aldığı diğer her il eski hâline döner.
- Kazananın lideri ve ordusu kazanır, kaybedeninki kaybeder; kararlılık itibarı da buna göre değişir.

**AI**, Fearon'a göre: savaş, iki taraf da savaşmayı masadaki barıştan daha değerli gördükçe sürer.
- Her lider karşı tarafın gücünü kriz sırasındaki yanılgısıyla okur. Cephe gerçeği gösterdikçe yanılgı yaklaşık altı ayda kaybolur.
- Kabul edilebilir en kötü barışın hesabı: savaşın durumu, beklenen güç payı (gözü kara liderde daha çok) ve yorgunluğun bedeli. Yorgunluk 1,2'yi aşan ülke neredeyse her şeyi kabul eder.
- Lider ayda bir, karşı tarafın kabul edeceğini düşündüğü en iyi barışı önerir.
- Cephede tahmini güç oranı 1,3'ü aşarsa taarruz, 0,8'in altındaysa savunma seçer. Yorgunluk 0,9'u geçince savunmaya döner.
- Ültimatomda savaşı, ancak sınırlı çatışmadan ve geri adımdan açıkça daha değerliyse seçer.
- Müttefik, yorgunluğu 0,8'i geçince çekilir.
- Büyük güçler, önem verdikleri ve çok daha iyi gördükleri tarafın çağrısına uyar.

**İlk on yılda:** AI iki savaş başlattı. İkisi de İsrail–Filistin savaşıydı (Doğu Kudüs). Türkiye ve Sana yönetimi Filistin'in, ABD İsrail'in yanında yer aldı; iki savaş da birkaç ay içinde beyaz barışla bitti.

Elle başlatılan denemelerde:
- Sırbistan–Kosova: ABD Kosova'nın yanında savaşa girdi; Sırbistan yedi hafta sonra Kosova talebinden vazgeçti.
- Saldırıda bırakılan Kosova–Sırbistan: beş ayda Kosova bir Sırp ilini aldı.
- Türkiye–Yunanistan: Kıbrıs Yunanistan'ın, Kuzey Kıbrıs ve Suriye Türkiye'nin yanında girdi; Yunanistan bir ay sonra Ege talebini tanıdı.
- Moldova–Transdinyester: Rusya Transdinyester'in yanında girdi; Moldova üç ay sonra vazgeçti.

### 6.16.1 Birlikler haritada (ilk sürümü uygulandı, 2026-12-21; sayılar taslak)

Kullanıcı Suriye ve Filistin'le İsrail'e karşı savaştı ve "sonuçta pek değişen bir şey olmadı" dedi. AoH tarzında birlikleri haritada görmek ve emir vermek istedi. Ölçüm (SYR–İSR, 365 gün) nedenleri gösterdi:
- cephe ilerlemesi haftada 0,15 × (taarruz payı − karşı taraf payı); iki taraf da birbirini aşamayınca ilerleme sıfırda kaldı, bir yılda tek il el değiştirmedi;
- sınırı olmayan müttefikin (Türkiye) ordusu cepheye hiç ulaşmadı;
- güç her ülkenin kendi 2027 ordusuna göre ölçeklendiği için büyük ve küçük ordu birbirine benzedi;
- savaşın durumu yalnızca yorgunluk farkıyla değişti, AI beyaz barışa gitti.

Üç oturumluk plan kararlaştırıldı: (1) haritada birlikler ve emirler, (2) maddeli barış masası, (3) üçüncü ülkelerin arabuluculuğu. Bu bölüm birincisi. Bina sistemi bunlardan sonra.

Çekirdekte `Military/Moves.cs` (yürüyüş, yol bulma, genelkurmay), `Conflict/Battles.cs` (günlük çarpışma ve kuşatma) var. Sayılar `military_2027.toml` `[army]` içinde.

**Birlik bir ilde durur.**
- Başlangıçta tümenler başkente ve en kalabalık illere dağıtılır.
- Komşu ile ile yürür. Bir adım, iki ilin merkezleri arasındaki mesafe / günde 150 km, en az bir gün. Düşmanın tuttuğu ile girmek iki kat sürer.
- Girilebilen topraklar: kendi toprağı, savaştaki dostların ve düşmanların toprağı, güvenlik ortaklarının toprağı (AB üyeleri için AB). Tarafsız ülkeye girilmez.
- Yol düşman illerinden geçebilir, ama birlik düşmanın tuttuğu ilden o il alınmadan ileri gidemez. Yani derindeki bir hedefe giden birlik yoldaki illeri sırayla alır. Çarpışmadaki birlik yalnızca geri, dost ile çekilebilir.
- Savaş bitince başka ülkenin toprağında kalan birlik kendiliğinden eve döner. Bunu yaparken düşman olmayan her topraktan geçebilir. Yol yoksa en yakın kendi iline gemiyle taşınmış sayılır. Ülkenin hiç ili kalmamışsa birlik dağılır. Hiç ili kalmayan ülke yeni birlik kuramaz.
- Sınırı olmayan müttefik ortağının toprağından geçerek cepheye gider. Büyük güçlerin (haritada ordusu yok) desteği çarpışmalara çarpan olarak girer.

**Çarpışma** (her gün, paralel aşamanın sonunda):
- Bir ilde, ilin sahibi ile savaştaki ülkelerin birlikleri ve sahibin tarafının birlikleri varsa çarpışma olur.
- Her tarafın gücü: tümen türü × büyüklük × kalite (donanım, eğitim, moral). Destek birlikleri hat birliklerinin en çok yarısı kadar sayılır. Kalabalık ilde saldıranın kent çarpanı işler.
- Savunan, kendi toprağında ×1,15'i ve tutumunun savunma çarpanını (savunma ×1,25) alır. İlin yerel savunması (0,3 birlik gücü, kalabalık ilde iki katı) yalnızca kuşatmada sayılır; birliklerin çarpıştığı yerde sayılmaz.
- İkmali kesilen birlik yarı gücüyle savaşır. Yorgunluk gücü düşürür. Büyük güç desteği en çok %50 ekler, karşı tarafın hava savunması bunu keser. Küçük bir şans payı var.
- İki taraf her gün karşı tarafın baskısıyla (2 × karşı güç / toplam, en çok 2) asker ve donanım kaybeder: asker %0,3 × baskı.
- Moral kaybı güç oranına daha dik bağlıdır: günde 0,03 × baskı² (en çok 2). Eşit çarpışmada iki taraf da 0,03 kaybeder; güçlü taraf daha az, zayıf taraf daha çok. Böylece üstün saldıran, savunanı kendi morali tükenmeden kırabilir (`morale_steep`).
- Askeri ya da morali tükenen birlik dost bir ile, dost topraklardan geri çekilir. Yolu kesikse dağılır; askerleri kayıp sayılır.
- Kayıplar savaş yorgunluğuna ve (dörtte biri) nüfusa yazılır.

**Kuşatma:** Düşmanın tuttuğu ve içinde düşman birliği olmayan ilde duran birlikler ili kuşatır.
- Günlük ilerleme: güç / (güç + yerel savunma) / 10 gün; kalabalık ilde yarı hızla.
- %100 olunca il el değiştirir. Oraya düşman birliği gelirse çarpışma başlar, kuşatma sıfırlanır.

**İkmal:** birliğin ili, tarafın tuttuğu topraklar üzerinden başkente bağlıysa ya da böyle bir ile komşuysa ikmal alır. Kesik birlik haftada moral kaybeder ve tamamlanamaz.

**Moral toparlanması:** çarpışmada olmayan ve ikmal alan birlik haftada 0,05 moral toplar. Düşman toprağında (örneğin kuşatmada) bunun yarısını toplar (`morale_abroad`). Eskiden yalnızca dost toprakta toplanıyordu ve kuşatan birliklerin morali hiç dönmüyordu.

**Genelkurmay** (otomatik komuta, oyuncu ve AI için aynı):
- Her gün, ülkenin her düşmanına karşı sınır illerini (tarafın tuttuğu, düşmana komşu iller) ve saldırı hedefini bulur. Hedef: emredilen il, yoksa önce tarafın işgal edilmiş toprağı, sonra talep edilen iller, sonra düşman başkentine en yakın il.
- Birlikleri cephelere sınır uzunluğu ve tutumun ağırlığına göre dağıtır; ordunun %15'i başkentte kalır.
- Cephedeki birliklerin bir kısmı hedefe saldırır (savunma: hiç, baskı: yarısı, taarruz: hepsi), kalanı hedefe en yakın sınır illerini tutar.
- Yıpranan birlikleri başkente çeker; moral toplayınca yeniden gönderir. Moral tavanı ordunun sadakatine bağlı olduğu için "yıpranmış" ve "hazır" eşikleri bu tavana göre ölçülür; sadakatsiz ordunun birlikleri de savaşabilir.
- Oyuncu bir birliğe emir verince ordu elle yönetime geçer; genelkurmaya geri bırakılabilir.

**Arayüz:**
- Haritada her ülkenin her ildeki tümenleri bir kutu: içinde tümen sayısı. Renk oyuncunun gözünden: sarı biz, mavi müttefik, kırmızı düşman (savaş harita moduyla aynı). Çarpışmada kırmızı çerçeve, kuşatmada altta ilerleme çubuğu.
- Oyuncunun, savaştaki ülkelerin ve seçili ülkenin birlikleri gösterilir.
- Kendi kutuna sol tık: o ildeki tümenleri seçer (Shift ile ekler). Sağ tık (sürüklemeden): seçilenleri o ile gönderir. Yolu çizgiyle görünür. Esc seçimi bırakır.
- Sağ panel seçili tümenleri, konumlarını, yollarını ve durumlarını gösterir; "dur", "yalnız bunu seç", "dağıt".
- İl panelinde o ildeki birlikler ve kuşatma yazar. Ordu görünümü birlikleri konumlarına göre listeler.

**İlk ölçümler:**
- SYR–İSR elle başlatılan savaş: Dera'da ve Golan'da çarpışma; Türkiye Suriye üzerinden Golan'a geldi; İsrail'in morali Şubat'ta çöktü ve Golan kuşatıldı. Taraflar iki ay sonra beyaz barış yaptı.
- AI'lı on yıl: 4 savaş, 4 il el değiştirdi, 1 il barışla devredildi, 6 tümen kuşatılıp dağıldı. Belirlenimci; tick ortalaması 1,3-1,4 ms.

**Hata düzeltmeleri ve denge (2026-12-21):** Kullanıcı moralin çok hızlı düştüğünü, kabul ettiği barıştan sonra birliklerinin yabancı toprakta kıpırdayamadığını bildirdi. Test araçları (§10.6) bunları ve iki hatayı daha buldu:
- Barışta yabancı toprakta kalan birlik eve yol bulamıyordu: yol yalnızca girebildiği topraklardan geçiyordu. Artık çekilirken düşman olmayan her topraktan geçiyor.
- Derindeki bir düşman iline gönderilen birlik yola çıkamıyordu, çünkü yol düşman illerinden geçemiyordu.
- Tüm illerini kaybeden ülke birlik kurmaya çalışınca çekirdek çöküyordu.
- Sağ paneldeki politika sekmesinde kendi ülkesinin seviyeleri tıklanabilir görünüyordu, ama o panel tıklamaya kapalıydı.

Savaş laboratuvarıyla (`--warlab`, 30 savaş, AI iki tarafta, 365 gün) yapılan ölçümler:
- (Aşağıdaki değerler ortanca, ortalama değil.) İlk il 26. günde alındı (hedef: 2:1 üstün saldıran sınırdaki ili 2-4 haftada alsın).
- 1,5-3 kat asker üstünlüğüyle saldıran çarpışmaların %71'ini, 3 kattan fazlasıyla %77'sini kazandı. Eşit güçle saldıran %19'unu kazandı.
- Birlik çarpışmada 8 günde yıprandı. Kuşatmalar 10 gün sürdü. Kuşatan birliklerin morali %81.
- Savaşlar 61 gün sürdü.

**Sonraki iki oturum:**
- Barış masası: yapıldı (§6.16.4).
- Arabuluculuk: yapıldı (§6.16.5).

### 6.16.2 Savaş yetkisi ve askerî operasyon (ilk sürümü uygulandı, 2026-12-21; sayılar ve anayasa özetleri taslak)

Kullanıcının isteği: savaş ilanı her ülkenin kendi yolundan geçsin, meclis gerekiyorsa meclisten. ABD'nin İran'a yaptıkları gibi "savaş değil operasyon" açığı da olsun; kazanan yaptırım ya da taviz alabilsin ama toprak alamasın. Kullanıcı dört kararı verdi: operasyonu kazanan talebini ve tazminat alır; operasyonun süre sınırı yoktur; kriz olmadan doğrudan savaş açılabilir ama bedeli ağırdır; meclis reddederse lider zayıflar.

**Kim karar verir.** Her ülkenin `institutions_2027.toml` kaydında `war` alanı var. Çekirdekte bu `Institutions.War` (`WarPowers`) olarak tutulur. Alanın üç parçası var:
- `declare`: savaş ilanının yolu. Üç seçenek var: `law` (meclis oylar), `consultation` (meclis görüşür, engelleyemez) ve `decree` (hükümet karar verir). Yazılmadıysa meclisin rolünden türer: tam yetkili meclis oylar, danışma meclisi görüşür, meclis yoksa karar hükümetindir.
- `operation`: operasyonun yolu. Yazılmadıysa hükümet kararıdır. Açık budur.
- `majority`: gereken sandalye payı. Varsayılan %50; Mısır ve Irak'ta üçte iki.

Anayasa özetleri basitleştirilmiştir ve gözden geçirilecek:
- Türkiye'de operasyon için de TBMM tezkeresi gerekir.
- Yunanistan, İsrail, İran, Lübnan, Ürdün ve Körfez monarşilerinde savaş ilanı hükümetin ya da devlet başkanınındır.

**Önerge** (`Conflict/WarMotions.cs`, `WarTable.Motions`):
- Hükümet kararıyla savaş o gün başlar.
- Meclis yolunda önerge `motion_days` (7 gün) bekler, sonra oylanır.
- Hükümet bloğunun `motion_loyalty` (0,9) kadarı lidere uyar. Bloğun kendi isteksizliği bu payı düşürür, ama en az yarısı uyar.
- Diğer bloklar tutumlarına göre oy verir:
  - savaşa başlangıçtaki isteksizlik −0,3, operasyona −0,15;
  - otoriter ve gelenekçi bloklar daha istekli;
  - halkın hedefe bakışı kötüyse evet;
  - kendi toprak talebimiz için evet;
  - hedef bize karşı kriz açmışsa evet.
- Danışma meclisi görüşür ve savaş başlar.
- Reddedilirse liderin kararlılık itibarı −0,15 düşer, lidere onay −0,03 düşer, ordunun sadakati −0,04 düşer. Bir kriz varsa sürer.
- Önerge varken ikincisi verilemez. Oylama gününe kadar durum değişmişse önerge düşer; örneğin karşı taraf boyun eğmiş olabilir. Önerge beklerken krizin süresi dolmaz: karar verilmiş, meclis bekleniyordur.

**Krizsiz savaş** (`ProposeWar`):
- Kriz açmadan, talep edilebilecek her şey için savaş ya da operasyon önerilebilir.
- Dünyanın tepkisi `direct_react` (1,5) kat serttir.
- İki taraf arasında başka bir kriz varsa kapanır; o krizde güvence verenler savaşa girer.

**Askerî operasyon** (`War.Operation`):
- Güvenlik ortakları çağrılmaz. Krizde güvence verenler yine girer.
- Bütçe yükü ve büyüme kaybı savaşın yarısıdır (`operation_cost`).
- Dünyanın tepkisi savaşın 0,6 katıdır.
- Barışta il devredilmez (`CheckTerms`: "an operation takes no land"). Kazanan talebini ve tazminatı alabilir, işgal edilen iller geri verilir.
- Birlikler, kuşatma ve yorgunluk savaştaki gibidir.

**AI** (`CrisisMind`):
- Ültimatom dolunca savaşı yalnızca meclisinden geçecekse ister.
- Meclisten geçmeyecekse ve operasyon hükümetin elindeyse operasyon yapar.
- AI krizsiz savaş açmaz.

**Arayüz:**
- Diplomasi görünümünde her talebin yanında "savaş" ve "operasyon" bağlantıları var. Soluk notta kimin karar vereceği ve tahmini evet oyu yazar.
- Krizde ültimatom dolunca iki seçenek çıkar.
- Savaşlar görünümü meclisteki önergeyi ve operasyonun kurallarını gösterir.
- Terimler: `military_operation`, `war_motion`.

**İlk ölçümler:**
- Komşuya karşı sebepsiz bir savaşta (talep: yaptırım kaldırma) çoğu Avrupa meclisi reddeder: Romanya, Bulgaristan, Hırvatistan ve Karadağ'da evet oyu %25-45.
- Türkiye, Irak ve Mısır'ın meclisleri çoğunlukla geçirir.
- Kendi toprak talebi ya da kötü görülen bir hedef için (Sırbistan–Kosova, Kıbrıs–Kuzey Kıbrıs) oy %100'e yakın.
- AI'lı on yıl belirlenimci; tick ortalaması 1,2 ms.

### 6.17 Ordu ve insan gücü (ilk sürümü uygulandı, 2026-12-20; sayılar taslak)

Kullanıcı askerî tarafta büyük bir derinlik istedi (2026-12-19). Bu ilk adım insan gücünü ve birlikleri getiriyor. Fabrikalar ve binalar §6.18'de.

Kullanıcının dört kararı (üçünde önerilen seçenek):
- tümen ölçeğinde 5 tür birlik;
- donanım bütçeden ve büyük güçlerden;
- cepheye atama, yol süresiyle;
- insan gücü hücrelerden, kayıplar nüfustan düşer.

Veri `tools/military/` klasöründe: `download.py` Dünya Bankası'ndan asker sayısını indirir, `military_2027.toml` elle yazılır, `build.py` dosyayı `game/assets/military/military.json` olarak üretir. Çekirdekte `Military/` (`MilitaryDefinition`, `ArmyTable`, `Armies` kuralları), `WorldState.Army` ve `Systems/Army.cs` var. AI kodu `Ai/ArmyMind.cs` dosyasında.

**Başlangıç ordusu:**
- Asker sayısı Dünya Bankası'nın MS.MIL.TOTL.P1 serisinden gelir. Seri IISS Military Balance kaynaklı, lisansı CC BY 4.0, son yılı 2020.
- Askerî harcama serisi kullanılmadı, çünkü lisansı SIPRI'nin kendi şartları.
- Veri olmayan ya da artık uymayan 8 ülkenin sayısı elle yazıldı: Suriye, Yemen, Sana, Filistin, Kosova, KKTC, Transdinyester, Karadağ.
- Askerin %45'i kara birliklerine sayılır. Bu pay türlere bölünür ve tümenlere yuvarlanır.
- Küçük ordularda artan kısım daha küçük bir birlik olur. Karadağ'ın tek tümeni 1.100 kişidir.
- Sonuç: 32 ülkede 271 birlik.

**Birlik türleri:** piyade, mekanize, zırhlı, topçu, hava savunma.
- Her birliğin dört değeri var: asker, donanım dolululuğu, eğitim ve moral.
- Her türün taarruz ve savunma gücü, kent savaşı çarpanı ve donanım fiyatı var.
- Zırhlı birlik kentte zayıftır, piyade güçlüdür.
- Topçu ve hava savunma destek birliğidir: hat birliklerinin en çok yarısı kadar sayılırlar.
- Hava savunma, düşmanın dış yardımını (büyük güçlerin hava gücü) o cephede kısmen keser.

**Savaşta yalnızca cephedeki birlikler savaşır.** (2026-12-21: yerini §6.16.1'e bıraktı; birlikler artık ilde durur ve çarpışmada savaşır.)
- Cephe gücü, oraya varmış birliklerin toplamıdır: tür × büyüklük × kalite (donanım, eğitim, moral).
- Ölçek korunur: 2027 ordusunun tamamı tek cephede olsa, ülkenin eski askerî ağırlığını verir. Böylece savaş ve kriz dengesi korunur.
- Birliği olmayan cepheyi yalnızca sınır muhafızları ve milisler tutar, ülke gücünün %5'i kadar.
- Krizlerde ülkenin askerî ağırlığı ordunun gücüyle büyür ya da küçülür.
- Ordunun lidere sadakati ve zorunlu askerlik artık doğrudan çarpan değil. Moral ve insan gücü üzerinden etki eder.

**Sevk ve komuta** (2026-12-21: §6.16.1'deki yürüyüş ve genelkurmay bunun yerini aldı):
- Birlik bir cepheye atanır ve oraya karayoluyla, günde 150 km hesabıyla varır. Yolda savaşmaz. Yedekteki birlik savaşmaz.
- Varsayılan komuta genelkurmaydadır. Genelkurmay birlikleri cephelere, uzunluklarına ve tutuma göre dağıtır; tutumun "ağırlığı" artık bu dağılımda kullanılır.
- Ordunun %15'i yedekte kalır.
- Askeri ya da morali çeyreğin altına düşen birlik geri çekilir. Moral toplayan birlik yeniden gönderilir.
- Oyuncu bir birliği elle gönderince komuta elle yönetime geçer. Haritada tek tek yürütme yok.

**İnsan gücü ve toplum:**
- En çok silah altı, 18-44 yaş yetişkinlerin bir payıdır. Pay zorunlu askerliğe göre değişir: yok %2,5, kısa %6, uzun %12.
- Birlikler haftada bir, kadrolarının %10'u kadar takviye alır: asker insan gücünden, donanım depodan gelir.
- Savaşta haftalık kayıp, tutumun yıpratıcılığına ve düşmanın baskısına bağlıdır. Kayıpların dörtte biri ölür ve gençlerin hücrelerinden düşer (%70'i 18-29, %30'u 30-44 yaş).
- Kayıplar savaş yorgunluğunu artırır. Yorgunluğu eskiden yalnızca tutumun sabit yıpratıcılığı belirliyordu; artık ordunun kaybettiği payla hesaplanır.
- Eğitim her ay artar, cephede yarı hızla. Tavanı ülkenin 2027 düzeyidir ve zorunlu askerlik değişince kayar; profesyonel ordu daha iyi eğitilir.
- Moral cephede düşer, ikmali kesilende daha hızlı; yedekte toparlanır. Tavanı ordunun lidere sadakatidir.
- Birlik kurmak orduyu memnun eder, dağıtmak küstürür (elit sadakati modifier'ı).

**Donanım ve sanayi:**
- Bir "takım", tam bir tümeni donatır. Depodaki donanım birlikleri tamamlar ve yeni birlikleri donatır.
- Yurt içi üretim savunma sanayii seviyesine (0-3) bağlıdır. Seviye hangi türlerin yapılabileceğini ve yılda kaç milyar dolarlık üretim olacağını belirler. Türkiye ve İsrail 3, İran 2, on ülke 1.
- Büyük güçten alım: %25 daha pahalıdır ve 180 günde gelir. Satıcının alıcıya bakışı en az 0,15 olmalı; yaptırım ve karşı tarafta savaş olmamalı. Bu koşullar teslimden önce bozulursa satış durur.

**Ekonomi:** 2027 ordusu bütçenin içinde. Yalnızca farklar sayılır:
- başlangıçtan fazla her asker, kişi başı GSYH'nin 1,5 katı yıllık maliyet getirir;
- sürmekte olan siparişler bütçeden ödenir;
- iş gücünden çekilen her pay büyümeyi düşürür.

**AI**, ayda bir ve oyuncuyla aynı kurallarla:
- tehlikeye göre bir ordu gücü hedefler: savaşın ana tarafıyken 1,4, müttefikken 1,2, krizdeyken 1,15, barışta 1; açık büyükse 0,9;
- başlangıçtaki tür karışımına göre birlik kurar, ama hedefi tam bir birlikle aşacaksa kurmaz;
- eksik donanımı yurt içinden ya da kendisini en iyi gören büyük güçten sipariş eder;
- barışta, bütçe sıkışınca fazla birliği dağıtır;
- birlikleri genelkurmaya bırakır.

**İlk on yılda:**
- 27 birlik kuruldu, 38 birlik dağıtıldı.
- Mısır, İran ve Irak barışta küçülüp donanımını tamamladı.
- İsrail iki savaştan sonra ordusunu büyüttü.
- Savaş sayısı değişmedi: 2.

### 6.16.3 Deniz geçişleri ve çıkarma (2026-12-22; 2026-12-23'te §6.16.6 yerini aldı)

> Elle yazılan geçişler kalktı. Deniz artık bölgelere ayrılır ve savaş mesafeyle sınırlı değildir: §6.16.6. Çıkarmanın zayıflığı (10 gün, %60 güç) sürüyor.

Kullanıcı adalara çıkarma yapamadığını bildirdi ("yol yok diyor"). Deniz geçişi önerisini onayladı.

**Veri:** 21 geçiş `tools/mapgen/scenario_2027.toml` `[[crossing]]` içinde elle yazılı: Ege, Girit, Korfu, Kıbrıs, Bahreyn, Hürmüz, Tiran, Sokotra. `build.py` en kısa su mesafesini ve iki kıyı noktasını haritadan hesaplar. 400 km üstü, karada zaten komşu olan ya da oynanamayan iller hata verir. Artık oynanabilir her il her ilden ulaşılabilir (testle denetleniyor).

**Kurallar:**
- Geçiş, komşuluk gibi çalışır. Yükleme ve boşaltma yola 3 gün ekler. Düşman kıyısına gitmek her zamanki gibi iki kat sürer.
- Denizden düşman iline çıkan birlik 10 gün boyunca gücünün %60'ıyla saldırır ve kuşatır. Karşı tarafın baskısı arttığı için daha çok asker ve moral kaybeder.
- İkmal geçişten de akar. Kendi kıyısı düşen birliğin ikmali kesilir.
- Savaş için kara sınırı ya da deniz geçişi gerekir. Türkiye–Kıbrıs ve İran–BAE savaşı artık mümkün.
- Genelkurmay önce karadan saldırır; çıkarmayı yalnızca karadan saldıracak yer yoksa ya da oyuncu hedef gösterirse yapar.

**Arayüz:** Harita yakınlaşınca geçişler ince kesik çizgiyle görünür. İl panelinde "Deniz geçişi" satırı, seçili tümende çıkarmanın kalan günü yazar.

**Ölçüm** (`--warlab --pairs land|sea`, 30'ar savaş): kara savaşları değişmedi (61 il, ilk il ortanca 27. gün). Yalnızca denizden komşu ülkelerin savaşlarında 40 il alındı, ilk il ortanca 42. günde.

**Bilinen eksikler:** Donanma yok: geçişi kapatmak, abluka ya da gemi kaybı yok. Tek ilini kaybeden küçük ülkenin (Bahreyn) savaşı bitmiyordu; §6.16.4 ile çözüldü.

### 6.16.4 Barış masası (ilk sürümü uygulandı, 2026-12-22; sayılar taslak)

Hazır barış paketlerinin yerini tek tek seçilen maddeler aldı. Kurallar `Conflict/Peace.cs`, ekran `game/scripts/MainPeace.cs` dosyasında.

**Maddeler** (iki taraf da verebilir; hiç madde yoksa beyaz barış):
- **Savaşın konusu:** savunan talebi kabul eder ya da saldıran talebinden vazgeçer.
- **İl:** kural değişmedi. Karşı tarafın elinde tuttuğu ve talep ettiği iller; başkent hariç, operasyonda yok.
- **Tazminat:** beş yıl, yılda GSYH'nin %0,5, %1 ya da %1,5'i. Yalnızca bir taraf öder.
- **Ek talep:** krizde istenebilen her şey (politika, güvenlik anlaşmasından çekilme, yaptırımın kalkması, başka bir toprak talebi). Taraf başına en çok üç.

**Kurallar:**
- Her maddenin bir değeri var; ölçek savaşın durumuyla aynı. Net değer kazananı belirler. 40 puan ve üstü tam zafer sayılır, onay, ordu ve itibar etkisi buna göre ölçeklenir. Farkı 3 puanın altındaki barışın kazananı yoktur.
- Masadaki teklife karşı teklifle yanıt verilebilir. AI da uygun bir şart görürse reddetmek yerine karşı teklif verir.
- Barıştan sonra iki ana taraf üç yıl birbirine savaş açamaz (`truce_days`). Önceden barışın ertesi günü doğrudan savaş açılabiliyordu.

**AI:**
- Karşı tarafın vermeye razı olacağını tahmin ettiği sınıra kadar madde ister: önce savaşın konusu, sonra il, tazminat ve ek talepler. Kaybediyorsa sınırı karşılayan en az maddeyi verir.
- Kimse savaştan elde edebileceğinden fazlasını beklemez. Eskiden kazanan taraf, alabileceği en iyi barışı bile yetersiz bulup savaşı bitirmiyordu (Bahreyn).
- Savaşa yeni giren lider eli boş dönmek istemez: başta 25 puana kadar fazladan direnir (gözü karalığa göre), bu altı ayda söner. Bu olmadan her savaş ilk fırsatta, 40-60 günde bitiyordu.

**Arayüz:** Ordu menüsünde "Barış masası" sekmesi. Üstte masadaki teklif, bize değeri, karşı tarafın kabul edeceği tahminî sınır ve gönder satırı; altta tıklanıp konan ve kaldırılan maddeler. "Bakanlığın önerisi" masayı doldurur. Gelen teklif penceresindeki "Karşı teklif hazırla" şartları masaya alır.

**Ölçüm** (karadan ve denizden 30'ar AI savaşı): 60 savaşın hepsi bir yıl içinde bitti (önce denizden komşuların 30 savaşından 18'i bitmiyordu), 58'inde kazanan var. Süre ortanca 75 ve 73 gün; güçsüz taraf 42-50 günde razı oluyor, dengeli savaşlar 100-160 gün sürüyor.

**Bilinen eksikler:** Müttefikler masada yer almıyor ve kendileri için bir şey isteyemiyor. Üçüncü ülkelerin arabuluculuğu §6.16.5'te eklendi. Bu ölçümlerde hiçbir AI savaşı il devriyle bitmedi; devir testlerde ve oyuncunun masasında çalışıyor. Çoğu savaşta talep edilen il yok, bu yüzden beklenen bir sonuç olabilir, ama izlenmeli.

### 6.16.5 Arabuluculuk (ilk sürümü uygulandı, 2026-12-22; sayılar taslak)

Savaşın dışındaki bir ülke iki tarafa birden barış şartı sunar. Kurallar `Conflict/Mediations.cs`, AI `Ai/WarMind.cs`, ekran `game/scripts/MainMediation.cs` dosyasında; sayılar `crisis_2027.toml` `[war]`, `mediate_*`. Oyuncu, AI liderler ve büyük güçler aynı kurallara uyar.

**Kurallar:**
- Savaşın 60. gününden sonra denenir. İki tarafın da arabulucuya bakışı en az −0,3, güveni en az %30 olmalı. Arabulucu taraflardan biriyle savaşta olamaz.
- Aynı anda bir arabulucu olur. Aynı ülke aynı savaşta üç ayda bir deneyebilir.
- Şartlar barış masasının maddeleridir (§6.16.4). İki taraf da kabul ederse barış imzalanır; biri reddederse ya da 30 gün geçerse öneri düşer.
- **Neden işe yarar:** güvenilen bir arabulucunun önünde lider yüzünü kaybetmeden geri adım atar. Savaşın başındaki direnç güven oranında azalır, arabulucunun gücü de bir miktar indirir.
- Barış olursa iki taraf da arabulucuya daha olumlu bakar ve güvenir, arabulucunun lideri evinde +2 onay kazanır. Reddeden tarafa arabulucunun bakışı biraz bozulur.

**AI kime aracılık eder (ilişki ve çıkar):** taraflara verdiği önem, komşuluk, kendi ağırlığı ve kaybeden dostunu kurtarma isteği toplanır. Kazananı çok daha seven ülke savaşın sürmesini yeğler. Şartları iki tarafın razı olacağını sandığı aralıktan seçer, sevdiği tarafa biraz yakın.

**Arayüz:** Diplomasi menüsünde, başkalarının savaşı varken "Arabuluculuk" sekmesi: maddeler ve her tarafın beklenen yanıtı. Savaşan oyuncuya öneri gündem penceresiyle ve Barış masası sekmesinde gelir; karşı tarafın yanıt verip vermediği görünür.

**Ölçüm** (karadan ve denizden 30'ar AI savaşı, oyundaki diğer savaşlarla birlikte): 54 öneriden 49'u barış getirdi. Denenen 60 savaşın 25'ine arabulucu girdi; Körfez'de ABD, Çin ve Rusya, Balkanlar'da ABD, AB ve komşular, Doğu Akdeniz'de Mısır. Savaş süresi ortanca 83 (kara) ve 73 gün (deniz). Eşik ilk denemede düşüktü: neredeyse her savaşa 31. günde biri giriyordu.

**Bilinen eksikler:** Önerilerin %90'ı kabul görüyor, çünkü arabulucu iki tarafı oldukça iyi okuyor; oyuncu denemelerinde kolay gelirse yanılma payı artırılmalı. Arabulucu baskı uygulayamıyor (yaptırım tehdidi, yardım vaadi).

### 6.18 Binalar (ilk sürümü uygulandı, 2026-12-22; sayılar taslak)

Veri `tools/buildings/buildings_2027.toml`, çekirdekte `Buildings/`, `WorldState.Buildings`, `Systems/Building.cs`, AI'da `Ai/BuildMind.cs`.

**Kullanıcının kararları (2026-12-22):**
- Binalar il il kurulur. İşgal edilen ildeki bina iki tarafa da çalışmaz; il devredilirse bina yeni sahibine geçer.
- Ondan fazla tür olsun (öneri altı türdü).
- Savunma sanayii seviyesi ülkenin neyi yapabildiğini söyler; ne kadar yaptığını silah fabrikaları belirler.
- Yatırımın nereye gittiği iç siyaseti etkiler.

**Türler.** Her ilde tür başına 0–3 seviye. Her türün tek bir ana işi var:

| Grup | Tür | Ne yapar |
|---|---|---|
| Ekonomi | Sanayi bölgesi | büyüme |
| | Enerji santrali | enflasyonu düşürür |
| | Maden ve petrol sahası | bütçeye gelir; yalnızca yatağı olan illerde |
| | Liman | büyüme, çıkarma süresini kısaltır; yalnızca kıyıda |
| | Havaalanı | büyüme (turizm), yolu kesilen birliklere ikmal |
| | Ulaşım ağı | biraz büyüme, birliklerin yürüyüşünü kısaltır |
| Ordu | Silah fabrikası | yılda 1 milyar $'lık donanım |
| | Askerî üs | buradaki birlikler daha çabuk toparlanır |
| | Savunma hattı | kuşatmayı uzatır, savunmayı güçlendirir |
| Halk | Hastane | herkesin onayı |
| | Üniversite | 45 yaş altının onayı, biraz büyüme |
| | Toplu konut | düşük ve orta eğitimlilerin onayı |

**Fiyat ve etki.** Sivil binaların fiyatı ilin yıllık üretiminin bir yüzdesi, etkisi ilin nüfus payı kadardır. Böylece aynı bina küçük ve büyük ülkede aynı ağırlıktadır. Fabrika, üs ve savunma hattının fiyatı sabittir.

**Başlangıç.** 2027'de duran binalar ekonomi ve bütçe verisinin içinde sayılır; etkiler başlangıca göre farktır. Silah fabrikaları, yataklar, büyük limanlar, üsler ve savunma hatları elle yerleştirildi. Diğerleri ilin nüfusundan ve ülkenin gelirinden kuralla türetilir. Fabrikaların toplamı eski sanayi üretimiyle aynıdır (Türkiye ve İsrail 8 milyar $).

**İnşaat.**
- Ülke yılda en çok GSYH'nin %2'si kadar inşaat yürütebilir. Bir iş en çok %1'ini alır; büyük iş daha pahalı değil, daha uzun olur.
- Bütçe yılda %0,5'i zaten karşılar. Üstü açığa eklenir.
- İşgal edilen ilde inşaat durur ama kapasitedeki yerini korur. İl devredilirse inşaat kaybolur.
- Vazgeçilen inşaatın parası geri gelmez.
- İnşaat meclise gitmez; yürütmenin elindedir.

**Siyaset.**
- **Bölgeler:** İnsanlar kendi bölgelerine yapılan yatırımı üç yıl hatırlar. Ülke ortalamasından az alan bölgeler küser. Bölge, kimlik grubu ve kent-kır ayrımıyla bulunur; çünkü hücreler ülke seviyesindedir (kural 8). Bu yüzden aynı grubun başka ildeki üyeleri de memnun olur.
- **İhaleler:** Süren inşaat iş dünyasının sadakatini artırır.
- **Yolsuzluk payı:** Mahkemeler ne kadar bağımsız değilse fiyatlar o kadar yüksektir (en çok %35). Yolsuzlukla mücadele kampanyası payı düşürür.
- **Seçim:** Seçimden önce açılan bina sandıkta hatırlanır.

**AI.** Lider ayda bir, parasına göre en çok kazandıran işi seçer. İnşaatı bütçenin karşıladığı pay civarında tutar; büyüme düşükse ya da seçim yaklaşıyorsa artırır, borçluysa kısar. Dar koalisyonlu rejim tabanının yaşadığı yere yapar. Tehlikede sınırına savunma hattı kurar. Savaşta yalnızca fabrika ve savunma hattı yapar.

**Arayüz.** Ekonomi menüsünde "İnşaat" görünümü: süren işler ve seçili ilde yapılabilecekler, fiyat, süre ve etkisiyle. "Binalar" harita modu bir türün nerede olduğunu gösterir. Sağdaki İl sekmesi her ülkenin binalarını yazar. Son kararlarda yalnızca oyuncunun inşaatları görünür.

**Ölçüm** (10 yıl, 32 AI lider): 1.215 inşaat başladı, 1.062 bina açıldı. Büyümeye etkisi çoğu ülkede 0,2–0,5 puan. Savaş süreleri değişmedi (ortanca karadan 83, denizden 73 gün).

### 6.16.6 Deniz bölgeleri ve uzak savaş (ilk sürümü uygulandı, 2026-12-23; sayılar taslak)

Kullanıcı sınır aşırı ülkelere savaş ve operasyon açmak, deniz yollarını da Age of History gibi bölümlere ayırmak istedi. Kararları: birlikler denizden bölge bölge geçer, donanma ayrı bir sonraki adımdır; savaş açmak için mesafe şartı yoktur ve kural AI için de aynıdır.

**Deniz bölgeleri:** `tools/mapgen/seas.py` denizleri 457 bölgeye ayırır: kıyıda küçük, okyanusta büyük. Her bölge komşu bölgeleri ve kıyısındaki illeri bilir. Buzla kaplı denizlerden geçilmez. Haritanın çözünürlüğünde kapanan boğaz ve kanallar (İstanbul, Çanakkale, Kerç, Süveyş, Panama, Öresund) `scenario_2027.toml` `[[seas.link]]` ile bağlanır. Çekirdekte yer numaraları önce iller, sonra deniz bölgeleridir.

**Yolculuk:**
- Yükleme ve boşaltma 3 gün, liman varsa daha az; bölgeden bölgeye günde 600 km.
- Denizdeki birlik savaşamaz. Düşman kıyısına yakın bölgede her gün, düşmanın o kıyıdaki payı ölçüsünde asker kaybeder (en çok %3).
- Düşman bir bölgenin kıyısının %75'inden fazlasını tutuyorsa oradan ikmal geçmez.
- Savaşa giden birlik tarafsız ülkeden karadan geçebilir: iki kat yavaş, o ülkenin bakışı düşer.

**Uzak savaş:** Herkes herkese savaş ya da operasyon açabilir (§6.16.2'deki yetki kuralları aynı). Mesafe yalnızca yolu uzatır.

**Genelkurmay:**
- Karadan saldıracak yer yoksa kıyıya çıkar; dün gece asker olmayan kıyıyı seçer.
- Çıkan birlik bulunduğu ili almadan ilerlemez; çıkılan yer hedefte öne geçer.
- Yola çıkan birlikler, yolda kayıp verdikleri için geri çağrılmaz.
- Bir ülke günde en çok 12 yol arar; büyük ordunun emirleri birkaç güne yayılır.

**Arayüz:** Bölge çizgileri haritada ince görünür, birlik seçilince belirginleşir. Seçili birlik sağ tıkla bir ile ya da deniz bölgesine gönderilir. Uzaktan bakınca birlik işaretleri birleşir.

**Ölçüm** (`--warlab --pairs land|sea|far`, 10–20 savaş, 200 gün): bütün savaşlar bitiyor. Kara savaşlarında 10 savaşta 20 il alındı; denizden komşularda 9, uzak ülkelerde 20 savaşta 15. Uzak savaş pahalı ve çoğu zaman sonuçsuz: Türkiye–Brezilya denemesinde birlikler üç haftada varıyor, tutunamıyor.

**Bilinen eksikler:** Donanma, abluka ve deniz savaşı yok. Boğazlar düşmana kapanmıyor: Brezilya birlikleri Çanakkale'den geçip Düzce'ye çıkabiliyor. Donanma adımında çözülecek.

### 6.19 Kuşaklar ve liderlerin değişmesi (ilk sürümü uygulandı, 2026-12-23; sayılar taslak)

Uzun koşularda dünya yirmi yılda donuyordu: insanların görüşleri, partilerin çizgisi ve liderler 2027'de sabitti. Kod: `People/GenerationTable.cs`, `Systems/Generations.cs`, `Systems/Succession.cs`, `DiplomacyTable.NewEyes`, `Foreign.Renew`.

**Kuşaklar (yılda bir).** İnsan yaşlanınca fikir değiştirmez. Her yaş grubunun bir bölümü (grubun kapsadığı yıl sayısına göre) ideolojisini, kuruma güvenini ve haber alışkanlığını bir üst gruba taşır. Aktivizm ve öncelikler yaşa bağlı kalır. 18 yaşına basanlar anne babalarının görüşünden başlar, şunlar değiştirir:

| Neden | Etkisi |
|---|---|
| Gençlik | 2027'deki genç–yaşlı farkının yarısı |
| Ülkenin geleneği | 2027'deki görüşe geri çeker; sürüklenmeyi sınırlar |
| Savaş ve kriz | otoriteye |
| Geçim sıkıntısı | devletçiliğe |
| İyi yıllar | seküler ve özgürlükçü değerlere |
| Lidere bakış | sevilen lider çeker, sevilmeyen iter |
| Okul ve medya | basın özgür değilse liderin görüşünü öğretir |
| Dönemin havası | seed ile çekilen yavaş dalga; bir kısmı bütün dünyada ortak |

Yılların izi yaklaşık sekiz yılda silinir. **Nüfus ve yaş dağılımı sabit kalır**; yalnızca yeni kuşağın eğitimi biraz yükselir. Nüfusun büyümesi ve yaşlanması ayrı bir iş.

**Partiler.** Blok, seçmeninin görüşü 2027'den ne kadar uzaklaştıysa onu izler. Seçim kaybeden blok halkın geneline yaklaşır (yıllar içinde geçer), kazanan kendi çizgisine döner. Oy niyeti, meclis oyu ve yeni liderin görüşü artık verideki değil, bugünkü çizgiden gelir (`PoliticsTable.BlocViews`).

**Liderler.** Yaşa bağlı ölüm olasılığı (60 yaşında yılda %1, 80'de %6). Yerine hükümdarın vârisi, bloktan biri ya da yakın çevreden biri geçer. Seçimlerin belirleyici olmadığı ülkede elitlerin sadakati düşer. Özgür seçimli ülkede iktidar bloğu, yeniden kazandığı seçimden sonra 78 yaşını geçen ya da on yılı dolduran ve onayı %50'nin altındaki lideri değiştirir. Kural oyuncu için de aynı: Lider Modunda ölüm ve görevi devretmek oyunu bitirir.

**Diplomasi.**
- Halkın yabancılara bakışı ve hükümetlerin eski alışkanlığı yılda %3 yenilenir: bugünkü ilişkiye ve iki liderin görüş yakınlığına doğru.
- Yeni lider gelince iki ülkenin birbirine bakışı liderlerin görüş uzaklığına göre hemen değişir.
- Eski olayların kalıcı izi, yerleştikten sonra on iki yılda yarıya iner ve sonunda silinir.
- Anlaşmalar on yıl geçerlidir. Süresi dolunca iki hükümet birbirine hâlâ yeterince olumlu bakıyorsa (anlaşmanın kendi etkisi sayılmadan) uzar, yoksa cezasız sona erer.

**Arayüz:** Toplum menüsünde Kuşaklar görünümü: dört yaş grubunun görüşleri, 18 yaşına basanları biçimlendiren nedenler, partilerin 2027'den beri kayması.

**Ölçüm** (`--century 300`, iki seed, denetçi 0 bulgu). 40. yılda lideri hiç değişmeyen 2–4 ülke var (önce 148), 100. yılda hiç yok. İktidar on yılda 57, sonra 40–47 kez, uzun vadede 13–29 kez değişiyor (önce 3–9). On yılda 35–79 lider ölüyor. İlk 300 yıllık koşu yeni bir sarmal gösterdi: yaptırımlar 100. yıldan sonra birikip 2.571'e çıkıyordu. Nedeni, soğuk ilişkinin propaganda operasyonu, ifşanın da daha soğuk ilişki doğurmasıydı. Dört düzeltme:
- Aynı ülkenin yeni ifşası eskisinin yerine geçer, üstüne eklenmez.
- Eski izler üstel azalır (on iki yılda yarı) ve sonunda silinir.
- Yaptırıma duyulan kızgınlık on yılda yarıya iner, sonra unutulur; karşılıklı yaptırım kilitlenmez.
- Liderlerin "uzak" sayılması o günün dünyasındaki yayılıma göre ölçülür (`DiplomacyTable.Nearness`).

Sonuç: yaptırımlar 40. yılda ~190, 100. yılda ~400, 300. yılda ~1.350 ve artış neredeyse duruyor; ilişki kayıtları 60 bin civarında sabit (önce 190 bin). Yüzyıllar içinde dünya yine de iki uca ayrılıyor: sıcak bakışların payı %41'den %32'ye iniyor, soğukların payı %5'ten %34'e çıkıyor.

## 7. Bilgi Savaşı ve Dış Müdahale (ilk sürümü uygulandı, 2026-12-19; sayılar taslak)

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

### 7.3 İlk sürüm (kesinleşti, 2026-12-19)

Kullanıcı dört konuda da önerilen seçeneği seçti (§8.1 ile birlikte). Veri `tools/politics/speech_2027.toml` dosyasında, `politics.json` içine yazılır; çekirdekte `Information/`.

**Kanallar:** Dört kanal: televizyon, sosyal medya, gazeteler, yüz yüze. Her kesimin haber alışkanlığı zaten veride (§6.2). Bir mesaj her kesime o kesimin o kanalı kullanma oranıyla ulaşır: `Modifier.Channel`, ortalama kullanım 1 sayılır. Yeni politika eklenmedi; **devlet denetimi** mevcut olanlardan türer:
- Televizyon: basın özgürlüğü ve devlet medyası.
- Gazeteler: basın özgürlüğü ve basına lisans.
- Sosyal medya: sosyal medya kısıtlaması, internet kesintisi ve basın.
- Yüz yüze: denetlenemez.

Denetlenen kanal hükümetin sesini daha çok taşır, yabancı sesi dışarıda tutar. İnternet kesintisi sosyal medyanın erişimini herkes için azaltır.

**Propaganda operasyonu** (`LaunchOperation`): Bir ülke, başka bir ülkede bir kanaldan iki anlatıdan birini yayar:
- **Hükümet aleyhine:** onayı düşürür, en çok az eğitimlileri etkiler.
- **Lehimize:** halkın operasyonu yapan ülkeye bakışını iyileştirir.

Operasyonun ne kadarının ulaştığını kanalın erişimi, devlet denetimi ve hedefin karşı istihbaratı (askerî güç, kapalı basın) belirler. Yüz yüze ağlar dışarıdan zor kurulur (×0,4). Operasyon gizlidir, haberi yapılmaz. Yürüdüğü sürece kendi ülkesinin bütçesinden ödenir; büyük güçler yalnızca sayı sınırına tabidir (en çok 3). Her ay ifşa olabilir (%2 artı karşı istihbarata göre en çok %10 daha). İfşa olunca:
- Operasyon biter.
- Hedef hükümetin ve halkın operasyonu yapan ülkeye bakışı ve güveni düşer, bir kısmı kalıcıdır.
- Halk bir süre hükümetinin arkasında toplanır.
- Aynı hedefe bir yıl yeni operasyon yapılamaz.

**AI:**
- Liderler en kötü gördükleri iki hükümete karşı operasyonu inançlarıyla ve ifşa riskinin dış itibarlarına maliyetiyle tartar. Gözü kara liderler riski daha az önemser.
- Büyük güçler önem verdikleri ve kötü gördükleri ülkelerde kurallı biçimde başlatır.
- İlişki düzelince operasyonu durdururlar.

**İlk on yılda:** 45 kadar ifşa; sürekli 10–12 operasyon yürüyor (İran–İsrail, Sana–Yemen, Kosova–Sırbistan, Rusya–Moldova).

## 8. Ulusa Sesleniş (ilk sürümü uygulandı, 2026-12-19; sayılar taslak)

Lider ulusa seslenebilir ve **ne söylediği önemlidir.** Oyunun içinde LLM olmadığı için konuşma serbest metin değil, yapılandırılmış bir seçimdir:

- **Konu:** ekonomi, güvenlik, dış politika, değerler...
- **Tutum:** konu hakkında ne söylendiği
- **Ton:** birleştirici veya kutuplaştırıcı. Kutuplaştırıcı ton tabanı güçlendirir ama karşı kesimleri uzaklaştırır.
- **Hedef kitle:** konuşmanın kime yönelik olduğu
- **Vaatler:** Verilen her söz bir **taahhüt** olarak kaydedilir. Tutulmayan söz güvenilirliği düşürür. Bu, AI tasarımındaki taahhüt ve itibar mantığıyla aynı sistemdir.

Her kesim konuşmaya kendi değerleri, talepleri ve liderin geçmişteki güvenilirliğine göre tepki verir. Arayüzde ortaya çıkan konuşma metni, seçimlerden oluşturulan kısa ve kuru bir metindir.

### 8.1 İlk sürüm (kesinleşti, 2026-12-19)

**Sesleniş** (`GiveAddress`):
- **Konu:** 8 ortak talep konusundan biri.
- **Tutum:** konu başına 2–3 tutum. Her tutumun ideoloji eksenlerinde bir yönü var; tutum, o yöndeki kesimleri kazanır, karşıt yöndekileri kaybeder.
- **Ton:**
  - Birleştirici: herkese biraz hitap eder, görüş farkını azaltır.
  - Kutuplaştırıcı: görüş farkını büyütür ve kitle dışında kalanları soğutur.
- **Kitle:** bütün halk, altı kesim (gençler, yaşlılar, kentliler, kırsal kesim, eğitimliler, az eğitimliler) ya da bir kimlik grubu.
- **Kanal:** §7.3.

Etki, konunun kesim için önemiyle ve kanala erişimiyle çarpılan bir onay modifier'ıdır; dört ayda tamamen söner. Ayda bir sesleniş yapılabilir; aynı konuya altı ay içinde dönmek etkiyi yarıya indirir. Arayüz metni tutumun cümlesinden ve sözden kurulur; beklenen onay etkisini gösterir.

**Söz ve güvenilirlik:**
- Seslenişte, konunun bir politikası için bir yıl içinde belli bir seviyeye gelme sözü verilebilir. Sesleniş ×1,4 etki eder. Aynı anda en çok 3 açık söz olabilir.
- Süre dolmadan politika o seviyeye gelirse söz tutulmuş sayılır: güvenilirlik +0,08, kitlenin onayı artar. Süre dolarsa söz tutulmamış sayılır: güvenilirlik −0,15, kitlenin onayı bir yıl boyunca düşer.
- Güvenilirlik (0–1, başlangıç 0,6) her seslenişi `0,4 + güvenilirlik` ile çarpar. Yavaşça başlangıca geri kayar. Yeni lider temiz sayfayla başlar.

**AI lider:**
- Seslenişi politikadan ayrı bir karar olarak tartar: konuşmak yönetmenin yerini almaz.
- Koalisyonunun en çok önem verdiği iki konuda, inandığı tutumla seslenir.
- İki tonu dener, kutuplaştırıcı tonda kitlesi kendisini en çok destekleyen gruptur.
- Kanal, mesajı en uzağa taşıyan kanaldır.
- Söz yalnızca hükümetin meclise sunduğu bir kanun için verilir.
- Açık sözü olan politikayı geri almak onun için ağır bir maliyettir; sözü tutan değişiklik ise bir gerekçedir ("sözünü tutmak için").

**İlk on yılda:** Ülke başına yılda 6 kadar sesleniş, en çok güvenlik ve ekonomi konusunda, çoğu televizyondan. Verilen sözlerin hepsi tutuluyor, çünkü AI yalnızca sunduğu kanunlar için söz veriyor. Ortalama tick, aynı makinede son commit'e göre yaklaşık %30 daha uzun: 2,0 ms yerine 2,5 ms (makine meşguldü).

**Arayüz:**
- Politika panelinde "Sesleniş" görünümü: seçimler, metin, beklenen onay, açık sözler.
- Yönetim sekmesinde güvenilirlik ve sözler; Halk sekmesinde kanalların devlet denetimi.
- Diplomasi görünümünde hedef ülkeye propaganda (başlat ya da durdur, ulaşma ve ifşa olasılığı).
- Haberler seslenişleri, tutulan ve tutulmayan sözleri ve ifşa olan operasyonları yazar.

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

> 2026-12-23'ten beri oyun bütün dünyada geçiyor (§9.4). Bu liste ilk prototipin kapsamıdır.

- **Balkanlar ve Doğu Avrupa:** Slovenya, Hırvatistan, Bosna-Hersek, Sırbistan, Karadağ, Kosova, Arnavutluk, Kuzey Makedonya, Bulgaristan, Romanya, Yunanistan, Moldova, Transdinyester
- **Anadolu ve Doğu Akdeniz:** Türkiye, Kıbrıs, KKTC
- **Levant:** Suriye, Lübnan, İsrail, Filistin, Ürdün
- **Mezopotamya ve İran:** Irak, İran
- **Arap Yarımadası:** Suudi Arabistan, Kuveyt, Bahreyn, Katar, BAE, Umman, Yemen Cumhuriyeti, Sana yönetimi
- **Kuzey Afrika:** Mısır

Toplam 33 ülke. Macaristan ve Ukrayna gibi sınır komşuları harita kenarında kalır.

### 9.2 Harita Dışı Güçler

> 2026-12-23: ABD, Rusya ve Çin artık haritada, oynanabilir ülkelerdir ve öteki AI liderler gibi düşünürler; büyük güç özellikleri (çıkar ağırlığı, silah satışı) sürer. Yalnızca AB harita dışı örgüt olarak kaldı ve `PowerBrain` ile yönetilir.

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

**İlk sürümde (§6.14):** çıkar ağırlığı, yardım bütçesi, irade ve askerî güç veride. Kırmızı çizgiler ayrı bir kavram olarak yok; çıkar ağırlığıyla büyüyen tepkiler olarak sadeleştirildi. Üs, arabuluculuk ve propaganda yok. NATO yalnızca başlangıç güvenlik anlaşmaları olarak veride.

**AB'nin iki rolü var:** Hem harita dışı bir güç, hem de üyeleri haritada olan bir **örgüt**. Haritadaki üyeler (Slovenya, Hırvatistan, Romanya, Bulgaristan, Yunanistan, Kıbrıs) AB kararlarını etkiler. Örneğin dış politikada oybirliği gerektiği için Kıbrıs veya Yunanistan, Türkiye ile ilgili bir kararı veto edebilir. Aday ülkeler de (Sırbistan, Karadağ, Arnavutluk, Kuzey Makedonya, Bosna, Moldova, Türkiye) üyelik süreciyle AB'ye bağlanır. Bu, zengin bir diplomasi alanı.

**Örgütler:** NATO, Arap Birliği, Körfez İşbirliği Konseyi ve İslam İşbirliği Teşkilatı gibi yapılar ayrı bir kavram olarak ileride eklenecek: üyelik, ortak karar ve karşılıklı yükümlülük. Prototipin ilk sürümünde yalnızca AB'nin örgüt rolü ve NATO'nun karşılıklı savunma maddesi düşünülüyor.

**Birleşik Krallık:** Kıbrıs'taki üslerin (Ağrotur ve Dikelya) sahibi olarak **pasif bir veri varlığı.** AI'ı yok, ileride gerekirse beşinci harita dışı güç olur.

### 9.3 Harita Prototipi: İlk Sürüm (2026-12-17)

> Bölgesel harita 2026-12-23'te dünya haritasıyla değişti (§9.4). Bölünen iller ve ilçe verisiyle ilgili kısımlar geçerli.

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

### 9.4 Dünya Haritası (2026-12-23)

Kullanıcının kararı: bütün ülkeler baştan oynanabilir; veri kademeli ayrıntılanır.

**Harita:** Miller izdüşümü, 8192×3900 piksel (kıyı ve sınır için 16384×7800). Ekvatorda piksel başına 4,9 km, Türkiye'de 3,9 km; eski bölgesel harita 1,5 km idi. İşaretler ve sınır kalınlıkları bu yüzden `MapData.Detail` (2,5) ile ölçeklenir. 2.692 il, 209 ülke (195'i oynanabilir), 457 deniz bölgesi. Harita Bering Boğazı'nda kesilir; denizden iki kenar arasında geçilir ama kamera dolanmaz.

**İller:** Balkanlar ve Orta Doğu'nun elle yazılmış illeri duruyor. Dünyanın geri kalanında küçük Natural Earth illeri kendiliğinden birleşir; büyükler bölünmez, bütün sınırlar gerçektir (`world.py`; istisnalar `scenario_2027.toml` `[world]`).

**Veri iki düzeyde:**

| Düzey | Ülkeler | Kaynak |
|---|---|---|
| Ayrıntılı | Türkiye, Yunanistan, İran, Mısır, İsrail; ABD, Rusya, Çin, İngiltere, Almanya, Fransa, İtalya, İspanya, Hindistan, Japonya, Brezilya (§9.5); kısmen eski bölgenin öteki ülkeleri | elle yazılmış dosyalar |
| Taslak | yeni ülkeler | nüfus, yaş, ekonomi, asker açık veriden; rejim, seçim tarihi, meclis, bütçe `tools/world/*.txt` içinde birer satır; kesimler, bloklar, görüşler kurallarla türetilir (`tools/world/world.py`) |

Taslak satırlar tahmindir ve gözden geçirilmedi. Bir ülke ilgili dosyaya elle yazılınca taslağın yerini alır.

Ülkenin `policies_2027.txt` satırı elle yazıldıktan sonra da geçerlidir; `policies_2027.toml` içindeki `start_in` onu geçer.

**İl adları:** 479 ad elle yazılı (`province_names_tr.json`), 2.059 ad kaynak yazımdan kurallarla temizlendi (`names_tr.py` → `province_names_draft_tr.json`); elle yazılan kazanır.

**Tartışmalı yerler:** `TARTISMALI_BOLGELER.md` §7.

**Sıra:** `tools/mapgen` içinde `build.py` → `terrain.py` → `names_tr.py`, sonra kökten `tools/build_data.py`.

### 9.5 Elle Yazılan Büyük Ülkeler (2026-12-23)

ABD, Rusya, Çin, İngiltere, Almanya, Fransa, İtalya, İspanya, Hindistan, Japonya ve Brezilya taslaktan çıktı. Sayılar elle yazılmış tahmindir ve gözden geçirilecek.

**Neden:** Taslakta her ülke bölgesinin ortalamasıydı. ABD'de herkes biraz liberaldi; muhafazakâr başkan bu yüzden %25 onayla ve ülkenin her yerinde protestoyla başlıyordu. Gerçekte ülke ikiye bölünmüş durumda. Aynı nedenle İngiltere'de hükümet 650 sandalyenin 589'unu, Fransa'da 577'nin 510'unu alıyordu.

**Yazılanlar (ülke başına):**
- **Siyasi kamplar:** 2–4 kamp, tarafsız adlarla (parti ve gerçek lider adı yok). Çin'de seçim ve kamp yok.
- **Başlangıç sandalyeleri:** Kampın `seats` değeri meclisin 1 Ocak 2027'deki gerçek dağılımıdır; partiler en yakın kampa sayılır. Hükümet azınlıkta başlayabilir: ABD (175/435), Fransa (230/577), İspanya (152/350), Brezilya (135/513). İlk seçimden sonra sandalyeler oydan gelir. `seats` yazılmamış ülkede eski kural geçerli (§6.13).
- **Kurumlar:** Savaş ve operasyon yetkisi anayasaların özetidir. Almanya, İtalya, İspanya, Japonya ve Brezilya'da operasyon da meclis oyu ister; Japonya'da üçte iki (9. madde).
- **Kimlik grupları:** ABD'de ırk ve köken (2020 sayımı), Rusya'da bölge halkları (2021), Çin'de Han, Uygur ve Kazak, Tibetli, Hongkonglu; İngiltere'de İskoçlar, azınlıklar, İrlanda milliyetçileri; Almanya'da doğulular ve göçmen kökenliler; Fransa'da Müslümanlar ve denizaşırılar (resmî istatistik yok, tahmin); İtalya'da güney; İspanya'da Katalan ve Basklar; Hindistan'da kast ve din (2011); Brezilya'da din (2022). Japonya'da bölünme yok.
- **Görüşler:** Her ülkenin kendi tabanı ve yaş, eğitim, yerleşim, kimlik farkları. Grupların yabancı ülkelere bakışı da yazıldı.

**Başlangıç ölçümü:**

| Ülke | Onay | Güven | Oy niyeti (ilk sıradaki hükümet) |
|---|---|---|---|
| ABD | %35 | %32 | 43 / 57 |
| Rusya | %68 | %68 | 58 / 27 / 14 |
| Çin | %73 | %78 | – |
| İngiltere | %42 | %27 | 35 / 26 / 25 / 14 |
| Almanya | %33 | %15 | 43 / 31 / 26 |
| Fransa | %30 | %17 | 35 / 37 / 28 |
| İtalya | %44 | %38 | 52 / 48 |
| İspanya | %37 | %25 | 34 / 47 / 19 |
| Hindistan | %55 | %53 | 55 / 28 / 17 |
| Japonya | %57 | %52 | 51 / 32 / 18 |
| Brezilya | %45 | %41 | 33 / 38 / 29 |

Üç yıllık bir AI denemesinde ABD, Fransa ve İspanya'da iktidar seçimle el değiştirdi, ötekilerde kaldı.

**Bilinen sadeleştirmeler:** ABD'de Senato ve ara seçim yok. Almanya'da onay gerçekten yüksek (anketlerde yüzde 11 kadar); model bu kadar düşük bir değeri sürekli protesto olmadan taşımıyor. Koalisyonlar tek kamp sayılır. İkinci tur yok; en çok oyu alan kazanır.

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

**Dünya haritasıyla ölçüm (2026-12-23):** 195 ülke, 2.692 il, bütün AI liderler, 730 gün, 6 iş parçacığı: ortalama tick 7,6 ms, p99 31 ms, en kötü 128 ms; bir oyun yılı 2,8 sn. Hash 1 ve 5 iş parçacığında aynı.
- Ortalama, 5 ms'lik hedefin üstünde. Saniyede 40 günlük en yüksek hızda bile yetiyor, ama ağır günler bir karede hissedilebilir.
- Kazanılanlar: iller ve komşuluklar ülke başına bir anlık görüntüde (`Contacts`), anlaşmalar dizinde (`TreatyIndex`; türetilmiş alanlar `[Saves.Derived]` ile işaretlenir ve kaydedilmez), genelkurmayın yol araması günlük sınırlı.
- Runner sistem başına süreyi de yazar; sıradaki iyileştirme oradan seçilir.

### 10.5 Simülasyon Çekirdeği: İskelet (Aşama 2, 2026-12-17)

Kod: `core/PaxMind.Core/`. Godot'ya bağımlı değil. Godot projesi onu bir kütüphane olarak kullanıyor.

**Parçalar:**
- **`MapDefinition`:** Oyun boyunca değişmeyen veri: iller, ülkeler, komşuluklar, güç merkezleri. Harita pipeline'ının JSON çıktısından okunuyor ve yüklenirken tutarlılığı denetleniyor (örneğin komşulukların karşılıklı olması).
- **`WorldState`:** Oyun sırasında değişen her şey. İl ve ülke dizileri halinde tutuluyor (§10.3, kural 7). Şimdilik il sahibi, kontrol eden, işgal bilgisi ve toplum (aşağıda) var. Değişen iller işaretleniyor, böylece Godot yalnızca onları yeniden boyuyor. `ComputeHash()` tüm durumun özetini çıkarıyor.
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

- **Toplum (`People/`):**
  - `SocietyDefinition`, `society.json` dosyasını okuyor ve haritayla uyumunu denetliyor:
    - her oynanabilir ülke var mı,
    - iller doğru ülkenin mi,
    - il toplamları ülke nüfusunu tutuyor mu.
  - `WorldState.Society` (`SocietyTable`), değişen nüfusu düz dizilerde tutuyor: ülke başına 24–96 hücre (kimlik grubu başına 24), çocuk sayısı, il başına kentli ve kırsal nüfus ve kimlik payları. Her hücrenin görüşleri de burada: ideoloji, güven, aktivizm, medya ve talepler (§6.2). Görünümler için ağırlıklı ortalamalar (eksene göre, ülke ve il için) var.
  - `Aggregate` hücreleri tek bir eksende topluyor (§6.1'deki "görünüm"). Arayüz yalnızca bunu kullanıyor.
  - Toplum durumu durum özetine (`ComputeHash`) dahil.
  - Godot'da bir il seçilince ilin nüfusu ve kentli oranı, ayrıca ülkenin yaş, eğitim ve yerleşim görünümü gösteriliyor.

**Test amaçlı parçalar:**
- `DebugSetController`: bir ilin kontrolünü bir ülkeye veren geliştirici komutu.
- `ChaosBrain`: rastgele komşu il kapan bir test beyni. Gerçek AI değil; çalıştırıcı ve testlerin komut akışı üretmesi için var.

**Ölçüm** (10 yıl, ChaosBrain, i5-14450HX):
- Ortalama tick 0,016 ms. Gerçek sistem olmadığı için bu henüz bir taban değer.
- İlk tick'teki ısınma maliyeti hariç en kötü tick yaklaşık 0,04 ms.
- Paralel ve tek iş parçacıklı koşular aynı durum özetini veriyor.

**Testler:** `core/PaxMind.Core.Tests` (70 test). Kapsadıkları:
- harita yükleme ve tarih
- komut sırası
- işgalin sahipliği değiştirmemesi
- reddedilen komutun bir şey değiştirmemesi
- kademelendirme
- paralel ve tek iş parçacıklı koşuların aynı sonucu vermesi
- farklı seed'lerin farklı tarih üretmesi
- toplum verisi:
  - hücre indeksi
  - nüfus ve il toplamlarının tutması
  - görünümlerin yetişkin sayısını vermesi
  - kentli oranının veriyle tutması
  - akla yatkınlık (örneğin gençlerin daha eğitimli olması)
  - kimlik gruplarının il paylarıyla ve ulusal paylarla tutması
  - görüşlerin aralıkta kalması, ağırlıkların toplamının 1 olması, veriyle uyumu (örneğin Kürtlerin güveninin daha düşük olması, İsrail'deki yaş istisnası)
  - siyaset: her ülkede rejim, elit ve lider olması, rejim etiketleri, liderlerin seed'le aynı/farklı çekilmesi, blokların kimlik gruplarına bağlanması, bozuk verinin reddedilmesi
  - kamuoyu: başlangıç onayının ve oy niyetinin akla yatkınlığı; politikanın haftalar içinde etki etmesi ve en çok hedefini vurması; nedenlerin kaynağı göstermesi; güvenin onaydan yavaş değişmesi; kaldırma öfkesinin gelip geçmesi; komut kuralları; olmayan kimliğe etki; sönme hesabı
  - bozuk verinin reddedilmesi

**Henüz yok, sıradakiler:**
- Toplum modelinin devamı: kalan 27 ülkenin görüş değerleri (§6.2) ve siyasi blokları (§6.6).
- Oyuncu ülkesi seçimi ve AI'ın politikaları kullanması.
- **Paralel yük:** Haftalık kamuoyu sistemi eklenince 10 yıllık kaos koşusunda ortalama tick 0,28 ms oldu (sistemler 0,2 ms). Tek iş parçacığında süre bunun yarısı. Küçük işlerde paralel çalışmanın yükü kazancını aşıyor. Tüm dünya modunda tekrar ölçülmeli; gerekirse sistem aşaması yalnızca o gün işi olan ülkeleri dağıtmalı.
- Simülasyonu ayrı bir iş parçacığında çalıştırmak. Şu an Godot'nun ana iş parçacığında çalışıyor; tick'ler yeterince kısa.

### 10.6 Test Araçları (2026-12-21)

Kullanıcı savaşta birkaç hata buldu ve "bunları tek tek bulmak çok uzun sürer, nasıl test edebiliriz?" diye sordu. Karar: hataları oyuncunun bulmasını beklemek yerine, onları kendiliğinden arayan araçlar kurmak. Hepsi determinizme dayanıyor (§10.5): aynı tohum ve aynı komutlar aynı oyunu verir.

**Oyun kaydı ve hata raporu (F9):**
- Simülasyon dışarıdan giren her şeyi kaydeder: tohum, beyin değişiklikleri, oyuncunun komutları ve günleri (`Replay/GameRecord.cs`). AI komutları kaydedilmez, oynatmada yeniden üretilir.
- Oyunda F9 oyunu durdurur ve "ne ters gitti?" diye sorar. Not, ekran görüntüsü, son olaylar ve kayıt deponun kökündeki `bugs/<tarih>/` klasörüne yazılır (`bugs/` git'e girmez).
- `--replay bugs/<klasör>` kaydı arayüzsüz yeniden oynatır. Durum özeti kaydedilenle aynıysa hata tam olarak yeniden üretilmiş demektir. Reddedilen oyuncu komutlarını nedenleriyle listeler; `--after N` sonrasındaki N günü de oynatır.

**Kural denetçisi** (`Diagnostics/Audit.cs`): her gün oyunun bozulmaması gereken kurallarını denetler ve her bulguyu ilk görüldüğü günle bir kez yazar. Denetlenenler:
- birlik yanlış yerde ya da değerleri aralık dışında;
- birlik girmemesi gereken toprakta 14 günden uzun duruyor ya da eve yolu yok;
- birlik yolda takıldı;
- barışta çarpışma;
- kuşatansız kuşatma;
- savaş olmadan işgal;
- süresi geçmiş meclis önergesi;
- üç yıldan uzun savaş;
- onayda ya da ekonomide NaN.

**Rastgele oyuncu** (`Diagnostics/FuzzPlayer.cs`): her gün rastgele düğmelere basar. Birlik yürütür, savaş ve operasyon önerir, talep eder, krizi tırmandırır, barış önerir, politika değiştirir, birlik kurar ve dağıtır. `--fuzz 4 --seeds 12` her tohumda dört ülkeye rastgele oyuncu koyar, gerisini AI'a bırakır, denetçiyi çalıştırır. Çöküşleri yakalar ve her bulgu için yeniden üretme satırı verir. Reddedilen komutları nedenleriyle sayar; tuhaf bir ret nedeni sık görülüyorsa bakmaya değer.

**Denge ölçümü:**
- `Diagnostics/Balance.cs` çarpışmaları ölçer: süreleri, güç oranına göre kim kazandı, birlik kaç günde yıprandı. Ayrıca kuşatmaları, kuşatanların moralini, savaş süresini ve ilk ilin kaç günde alındığını ölçer.
- `--fuzz ... --balance` rastgele oyuncunun birliklerini genelkurmaya bırakarak ölçer.
- `--warlab --seeds 30` her tohumda iki komşu ülkeyi ilk gün savaşa sokar; iki taraf da AI'dır.
- Hedefler §6.16.1'de.

**Arayüz bağlantı taraması** (`--linkscan`, Godot):
- Ana panelin her görünümünü ve sağ panelin her sekmesini açar.
- İç içe bağlantıları, açıklaması olmayan terimleri ve tıklama almayan panelde duran düğmeleri bulur.
- Ana paneldeki her düğmeye tıklar; hiçbir şeyi değiştirmeyen düğmeleri yazar.
- Tıklamalar gerçek komut gönderdiği için atılacak bir oyunda çalışır.

**Kalıcı testler:**
- Bulunan her hata bir xUnit testine dönüşür: derin düşman toprağından eve dönüş, toprağı kalmayan ülkenin birlik kuramaması, her komut türünün JSON'dan sağ çıkması, kaydedilen oyunun aynı duruma varması.
- Bir değişiklikten sonra testler, `--ai --verify` ve bir fuzz taraması koşturulur.

### 10.7 Kayıt ve Yükleme (2026-12-22)

**Oyuncunun gördüğü.** Üst çubuktaki disket ya da F6 kayıt penceresini açar: ad yazıp kaydetmek, listeden açmak, silmek. F5 tek dosyaya hızlı kaydeder. Oyun kendisi de kaydeder: ay başında (gerçek zamanda en az 90 saniye arayla) ve pencere kapanırken, sırayla üç dosyaya. Kaydedilmemiş gün varken açmak ve silmek ikinci bir basış ister. Ana menüdeki «Devam et» son kaydı açar (§12.21). Açılan oyun duraklatılmış başlar.

**Dosya.** `user://saves/*.pax`: sıkıştırılmamış kısa bir başlık (ülke, tarih, lider, onay) ve sıkıştırılmış gövde. Liste yalnızca başlıkları okur. Kayıt oyunun baştan oynatılması değil, durumun kendisidir; yıllar sonrası da aynı sürede açılır (ölçüm: yazma 33–61 ms, açma 23–45 ms, en büyük dosya 368 KB).

- **Çekirdek:** `Saves/StateGraph.cs` durum tablolarını alan alan yazar, `Saves/SaveGame.cs` dosyayı kurar. Yeni bir sistemin durumu `WorldState.Tables` içindeyse kendiliğinden kaydedilir. Kuyruktaki komutlar ve F9 için oyun kaydı da içindedir.
- **Güvence:** Açılan durumun hash'i kaydedilirkenkiyle karşılaştırılır. Dosya önce ayrı bir simülasyona okunur; bozuksa süren oyun etkilenmez. Yazarken önce yan dosyaya yazılır, sonra eskisinin yerine geçer.
- **Arayüz:** Gazetenin sayıları, okunan gündem, kamera ve hız da kaydedilir (`MainSaves.cs`). Sahne baştan kurulur; eski oyundan ekranda bir şey kalmaz.
- **Test:** `--savelab` aynı oyunu iki kez oynar, birini 37 günde bir kaydedip açar; ikisi aynı kalmalıdır.

**Sınırlar.** Çekirdekte durum alanları ya da veri dosyalarındaki anahtarlar değişince eski kayıtlar açılmaz, oyun bunu söyler. Sürümler arası geçiş, oyun yayımlanmadan önce düşünülecek. Kod arada değiştiyse açılmış bir oyundan alınan F9 raporu farklı oynayabilir.

### 10.8 Paket (2026-12-23)

- **Ne:** `Paketle.ps1`, `export/PaxMind-<sürüm>.zip` üretir (105 MB, açılınca 230 MB). Alan kişinin Godot ya da .NET kurması gerekmez; ikisi de paketin içindedir. Yalnızca 64 bit Windows.
- **İçinde:** oyun, `OKU.txt` (başlatma, SmartScreen uyarısı, F9, sorular) ve `lisanslar/` (Godot ile içindekiler, .NET, üç yazı tipi).
- **Sürüm:** `project.godot` içindeki `config/version`; menüde ve hata raporunda yazar. Yeni paketten önce artırılır, `export_presets.cfg` içindeki iki sürüm satırıyla birlikte.
- **Şablon:** `tools/package/template.py`, Godot'nun 1,2 GB'lık şablon paketinden yalnızca gereken 37 MB'ı indirir. Git'e girmez.
- **Hata raporu:** pakette `%APPDATA%/Godot/app_userdata/Pax Mind/hata-raporlari/` içine yazılır ve klasör açılır. Rapor `--replay` ile burada yeniden oynatılır.
- **Godot .NET kısmını koyamazsa** yalnızca uyarır ve bozuk bir paket bırakır; betik bu yüzden dosyalara bakar. `game/PaxMind.sln` bu iş için gerekli.
- **Eksik:** oyun imzasız, Windows ilk açılışta uyarır. Sertifika yayın zamanına kaldı.

## 11. Kaynak ve Sistem Sadeliği (taslak)

En fazla 3–4 ana kaynak. Örnek aday listesi, kesin değil:
- Ekonomi / bütçe
- Askerî güç
- Meşruiyet / istikrar (kazanan koalisyonun memnuniyeti)
- Diplomatik sermaye / itibar
- İstihbarat (bilgi kendi başına bir kaynak gibi davranır)

Savaş operasyonel seviyede tutulur ve bilerek sadedir, çünkü oyunun odağı siyasettir. Ordular tek tek yönetilmez: cepheler, ikmal, yıpranma ve kent savaşı vardır (§6.16, 2026-12-19 kararı; önceki "bölgeler arası hareket eden ordular" fikrinin yerine geçti). Taktik muharebe mikro yönetimi yok.

## 12. Sanat Yönetimi ve "AI Slop" Karşıtlığı

- **Tek, güçlü ve kısıtlı bir görsel stil.** Aday: Soğuk Savaş dönemi istihbarat brifingi ya da baskı atlas estetiği. Kâğıt dokusu, sınırlı mürekkep paleti, tipografi ağırlıklı arayüz.
- **Kaçınılacaklar:** AI ile üretilmiş illüstrasyonlar, parlayan neon ve mor gradyanlar, jenerik "epic" metinler ("Embark on an epic journey..."), aşırı süslü ve tutarsız görseller.
- **Olay ve konuşma metinleri:** Kısa ve kuru. Gerçek diplomatik telgraf üslubu, edebiyat yok.
- **İsim:** "Pax Mind" geçici. "Mind" kelimesi bir AI ürününü çağrıştırabilir, ileride tekrar değerlendirilecek.

### 12.1 Öğretme: Her Terim Açıklanır (kesinleşti, 2026-12-17)

Oyuncu arayüzdeki hiçbir sayıyı açıklamasız görmez. Kullanıcı "hükümete güven" satırını açıklanana kadar anlamadı; ders bu.
- **Terim ipuçları:** Arayüzdeki her terim altı çizili gösterilir. Üzerine gelince kısa bir açıklama çıkar: ne olduğu ve nasıl okunacağı.
- **Metinler veride:** Açıklamalar `game/assets/text/terms_tr.json` dosyasında. Kısa ve kuru; §12'deki üsluba uyar. Kod bilinmeyen bir terimi işaretlemeye kalkarsa hata verir, böylece açıklamasız terim kalmaz.
- **Sayı yerine söz:** Oyuncunun yorumlaması zor olan sayılar sözle gösterilir. Örnek: ideoloji ortalaması "devletçi 0,17" değil, "hafif devletçi".
- **Sonraki adımlar (henüz yok):**
  - Değerin *neden* öyle olduğunu gösteren açıklama (kaynağıyla modifier'lar, §10.2).
  - İlk oyunda kısa bir yönlendirme.
  - Terimlerin toplandığı bir başvuru sayfası.

### 12.2 Ekran Düzeni (ilk sürüm, 2026-12-20)

Ekranda her şeyin yeri sabit. Paneller üst üste binmez:

- **Üst çubuk:** oyuncunun ülkesi bir bakışta: onay, büyüme, enflasyon, bütçe açığı, ordu gücü, savaş ve kriz sayısı. Her sayı tıklanınca ilgili paneli açar. Sağında gündem, gazete, tarih, hız, rehber ve tam ekran düğmeleri var. Ülke seçilmeden önce ilk yapılacak şeyi söyler.
- **Sol menü:** Devlet, Ekonomi, Toplum, Diplomasi ve Ordu. Her biri yanında tek bir ana panel açar. Panelin içindeki sekmeler o grubun görünümleridir; Ekonomi'de örneğin genel durum, ekonomi, vergi, sosyal yardım ve çalışma hayatı. Ana panel her zaman oyuncunun kendi ülkesini gösterir; oyuncu yalnızca onu değiştirir.
- **Sağ panel:** haritada seçilen il ve ülkesi. Sekmeleri sağ kenardaki dar, ikonlu şeritte durur; açık sekmenin düğmesi paneli şeride katlar, haritaya tıklamak yeniden açar. Sekmeler: İl, Diplomasi (yalnızca başka ülkelerde), Yönetim, Halk, Kamuoyu, Ekonomi, Dış ve Politikalar. Kendi birliği seçiliyken birlikleri gösterir. Başka ülkelerin seçtiği politikalar buradan okunur. Ülke seçilmeden önce burada «Bu ülkeyle oyna» düğmesi görünür.
- **Sağ alt:** son kararlar. **Sol alt:** farenin üstündeki il.

Görünümlerin hangi menü grubunda olduğu arayüz kodunda (`MainLayout.cs`) yazılı. Veride yeni bir politika alanı açılırsa Toplum grubuna düşer.

### 12.3 Tıklayınca Diplomasi (ilk sürüm, 2026-12-21)

Haritada bir ile tıklamak sağ paneli her zaman açar, panel daha önce kapatılmış olsa bile. Başka bir ülkenin ilinde panelin **Diplomasi** sekmesi, o ülkeyle yapılabilecek her şeyi toplar; İl sekmesinin başındaki düğme de oraya götürür. Sekmede iki hükümetin birbirine bakışı ve güveni, sonra her adım için bir düğme var:
- destek, kınama, büyükelçiyi çağırma;
- ticaret ve güvenlik anlaşması önerme ya da anlaşmadan çekilme;
- yardım gönderme ya da kesme;
- yaptırım uygulama ya da kaldırma;
- bekleyen teklifi kabul etme ya da reddetme;
- talep, savaş ve askerî operasyon;
- gizli propaganda.

Ana paneldeki Diplomasi görünümü aynı içeriği gösterir ve haritayı izler: son tıklanan yabancı ülke neyse odur. Ülke, paneldeki düğmelerden de seçilir.

Kurallar bir adıma izin vermiyorsa düğme soluk görünür ve nedeni yanında yazar. Üzerine gelince adımın ne yaptığı ve bütçe yükü açıklanır.

Anlaşma teklifinin yanında kabul ihtimali yazar (`LeaderBrain.AcceptChance`):
- **Büyük güç:** çizgisi bilinir; görüş ve güven eşiği geçilmişse kabul eder.
- **Lider:** hesabı dışarıdan görünmez. Tahmin karşı tarafın bakışından yapılır; güven %25'in altındaysa ret beklenir.

AI liderler teklif verirken aynı tahmini kullanır (kural 7).

### 12.4 Harita Modları (ilk sürüm, 2026-12-21)

Haritanın altında altı mod var. Modlar yalnızca illerin dolgu rengini değiştirir. Sınırlar, işgal taraması ve protesto pankartları her modda görünür.

- **Siyasi:** ülke renkleri.
- **İlişkiler:** her hükümetin bize bakışı, kırmızıdan (düşmanca) yeşile (yakın).
- **Anlaşmalar:** güvenlik ve ticaret anlaşması olanlar, yaptırımlar.
- **Savaş:** bizim taraf, düşman ve başka savaşlardaki ülkeler.
- **Onay:** il il lidere onay, %20 ile %70 arası.
- **Binalar:** il il bina seviyeleri; İnşaat görünümündeki "haritada" bağlantısı tek bir türü gösterir (§6.18).

Diplomatik modlar oyuncunun ülkesinin gözünden çizilir; oyuncu ülke seçmeden önce seçili ülkenin gözünden. Sarı, bakılan ülkedir. Renkler soluk ve kâğıda uygundur (kural 1). Her ilin rengi arama dokusundan okunduğu için mod değiştirmek ucuzdur. Mod gün geçtikçe yeniden çizilir.

### 12.5 Gündem ve Karar Pencereleri (ilk sürüm, 2026-12-21)

Oyuncunun yanıt vermesi gereken her şey üst çubuktaki **Gündem** düğmesinde toplanır. Düğmede bekleyen sayısı kırmızıyla yazar. Yeni bir madde gelince oyun duraklar ve ortada kısa bir pencere açılır. Penceredeki yanıtlar düğmedir ve paneldeki bağlantılarla aynı komutu verir. "Sonra" pencereyi kapatır; madde gündemde kalır.

Karar bekleyenler dünyanın durumundan okunur, ayrı bir kayıt tutulmaz:
- anlaşma teklifi;
- bize yöneltilen talep, her aşamada yeniden;
- süresi dolan ültimatomumuz;
- güvence isteği;
- barış teklifi;
- savaşa çağrı;
- veto edilebilen ülkelerde imza bekleyen kanun.

Bir kez gösterilip okununca kaybolan bilgi pencereleri de var:
- yeni savaş;
- kendi ülkemizde seçim, hükümet değişikliği, darbe, devrim ve mahkeme iptali;
- bize yönelik anlaşma imzası, reddi ya da çekilme;
- bize uygulanan yaptırım;
- ifşa olan operasyon;
- barış.

Yanıtı süre içinde verilmeyen madde kurallara göre kendiliğinden kapanır: teklif düşer, çağrı reddedilmiş sayılır, kanun yürürlüğe girer.

### 12.6 İlk Oyun Rehberi (ilk sürüm, 2026-12-21)

İlk açılışta haritanın altında küçük bir kutu dokuz adımı sırayla anlatır:
1. ülke seçmek;
2. ülkeyi devralmak;
3. üst çubuk;
4. zaman;
5. sol menü;
6. politika değiştirmek;
7. diplomasi;
8. harita modları;
9. gündem.

Çoğu adım, oyuncu söyleneni yapınca kendiliğinden geçer; yalnızca okunacak adımlarda "Devam" düğmesi var. Rehber oyunu durdurmaz, oyuncu dilediği sırayla ilerleyebilir. Zaten yapılmış adımlar atlanır.

Metinler `game/assets/text/guide_tr.json` dosyasında. Kod yalnızca bir adımın ne zaman bittiğini bilir. Rehberi bitirmek ya da kapatmak `user://settings.cfg` dosyasına yazılır, rehber bir daha kendiliğinden açılmaz. Üst çubuktaki «Rehber» düğmesi onu baştan açar.

### 12.7 Stil Denemesi (2026-12-22, seçim bekliyor)

Aynı ekran üç yönde kuruldu; sonra brifinge kâğıt panelli bir seçenek eklendi. Stil bir veri kaydıdır (`game/scripts/Ui/Look.cs`): kâğıt, mürekkepler, yazı tipleri, harita baskısı. `--style=` ile seçilir; seçim yapılana kadar oyun eski görünümle (`eski`) açılır.
- **Baskı atlas (`atlas`):** Okul atlası. Ülke rengi yalnızca sınır boyunca, içi kâğıt; kıyı boyunca çizgiler; tırnaklı yazı.
- **Soğuk Savaş brifingi (`brifing`):** Haki tonlar, daktilo başlıklar, dar gövde yazısı, taramalı deniz. Tek vurgu rengi kırmızı: oyuncunun sınırı, protesto, çarpışma.
- **Açık dosya (`dosya`):** Brifingin haritası, ama paneller de haritanın kâğıdının biraz koyusu. Koyu renk yalnızca açık sekmede ve seçili seçenekte, bordo ana eylemde ve uyarıda.
- **Karargâh (`karargah`):** Brifingin zeytin levhaları, haritası ve kırmızısı; üstüne kullanıcının Gemini'ye yaptırdığı denemeden beğendiği parçalar: kabartmalı ve basılınca çöken düğmeler, gömme sayı hücreleri, bayraklar, daktilo yerine kitap harfi (PT Serif başlık, Barlow Semi Condensed düğme ve sayı, Lato metin; dosyalar `game/assets/fonts/`, hepsi SIL OFL). Alınmayanlar: mavi çelik zemin, altın çift çerçeve ve perçinler, renkli ikonlar, pembe harita. Bayrağı aslına uygun çizilemeyen 8 ülke (SAU, IRQ, SNA, ALB, CYP, KOS, MNE, MDA) harita rengiyle gösterilir.
- **Gazete haritası (`gazete`):** Gri tonlar, beyaz sınırlar, yalnızca oyuncunun ülkesi renkli. 

Ekran görüntüleri: `docs/images/stil/`.

**Üçünde ortak:** haritada ülke, deniz ve (yakınken) il adları (`LabelLayer.cs`, deniz adları ve harita dışı ülkelerin Türkçe adları `map_labels_tr.json`); yakında yuvarlatılmış sınırlar; elle çizilmiş menü ikonları (`game/assets/icons/ui.json`). Bant ve kıyı çizgileri en yakın sınıra uzaklıktan çizilir (`BorderField.cs`); toprak el değiştirince arka planda yeniden hesaplanır.

**Durum:** kullanıcı brifinge yakın (daha sert, atmosferik); türü seven birkaç arkadaşına da soracak. O zamana kadar bütün yönler duruyor. Asıl soru artık brifingin panelleri koyu mu (`brifing`), kâğıt mı (`dosya`) olsun. Son aday `karargah`: kullanıcı brifing ile Gemini denemesinin birleşmesini istedi.

**Seçimden sonra:** seçilen stil varsayılan olur, ötekiler silinir; yazı tipleri şimdilik Windows'tan geliyor, yerlerine oyunla dağıtılabilen açık lisanslılar konur.

### 12.8 Paneller (ilk sürüm, 2026-12-22)

Paneller açık zeminde düz yazı olmaktan çıktı. Örnek Age of History 3'ün panelleri. Renk ve yazı tipi stilden gelir; `dosya` dışındaki stillerde levha koyu.

- **Çerçeve:** gölge yok, tek ince çizgi var; işlevi olmayan süs yok (köşe çentikleri, cetvel çizgileri ve levhadaki doku 2026-12-22'de silindi). Başlık, levhadan çıkan bir dosya kulakçığında yazar.

- **Üst çubuk:** her gösterge ikonlu, tıklanabilir bir hücre.
- **Sol menü ve harita modları:** ikonlu kareler; açık olanın kenarında kırmızı çizgi.
- **Panel içeriği** birkaç parçadan kurulur: gösterge hücresi (ikon, ad, sayı), kart (ikon, başlık, fiyat ve süre, etkiler, düğmeler), oran çubuğu (düz) ve bölüm başlığı. Liderin kişiliği ve rejim gibi birbirine benzer çok sayıda oran, çubuk yerine küçük rozetlerden bir tabloda durur. İyi etki yeşil, kötü etki kırmızı.
- **Düğmeler:** ana eylem kırmızı, seçili seçenek dolu, yapılamayan soluk ve nedeni yanında.
- **İkonlar** elle çizilmiş 24×24 dolu biçimlerdir, ayrıntılar damga gibi içlerinden kesilir (`game/assets/icons/ui.json`: `fill`, `line`, `hole`, `cut`, `top`). Birlik ikonları NATO işaretlerine benzer.
- **Kırpılma yok:** kaydırılan panel satır ortasında değil, bir parçanın sonunda biter.
- **Harita ile panel:** ülke ve deniz adları panelin altında yarım kalmaz; kendi çizgisi üzerinde açık alana kayar, sığmazsa yazılmaz. Tıklanan il açılan panelin altında kalacaksa harita gereken kadar kayar.
- **Diplomasi listesi** önce büyük güçleri ve ilişkisi en belirgin dört ülkeyi gösterir, ötekiler tek düğmeyle açılır.

Görünümler ne gösterileceğini bir `Sheet` kaydına yazar (`Ui/Sheet.cs`); `Ui/SheetView.cs` onu çizer ve parçaların biçimi değişmedikçe aynı denetimleri korur, böylece gün geçerken panel titremez. Bağlantı taraması aynı kaydı okur.

### 12.9 Harita: Arazi, Şehirler, Adlar (ilk sürüm, 2026-12-22)

Kullanıcı oyunun HOI4, AoH3 ve EU4 yanında yapay durduğunu söyledi. Tespit: her ekran aynı kart kalıbından çıkıyor, süsler ve dokular kodla üretiliyor, harita boş, ikonlar uygulama ikonu gibi, her şey aynı önemde. Kararlaştırılan sıra: **(1) harita, (2) işlevsiz süsleri silmek, (3) ekranları tek tek, kendi düzeniyle tasarlamak (önce Diplomasi), (4) gerçek malzeme** (taranmış doku, dolgulu ikon, portre; çizer ya da lisanslı paket). Bu bölüm birinci adım.

- **Arazi:** kabartma, göller ve nehirler Natural Earth 10m verisinden (kamu malı). `tools/mapgen/terrain.py`, il haritasının ızgarasında dört kanallı `terrain.dat` üretir: kabartma, göl kıyısına uzaklık, nehre uzaklık, nehrin büyüklüğü. Uzaklık tutulduğu için kıyı ve nehir her yakınlıkta keskin kalır. Kabartmanın gücü stilden gelir (`Look.Relief`); veri gösteren harita modlarında yarıya iner, `eski` stilinde yoktur.
- **Kahovka barajı** 2023'te yıkıldığı için gölü alınmadı.
- **Şehirler:** `cities.json`, Türkçe adlarıyla. Önce başkentler, yaklaştıkça küçük şehirler. Adlar birbirinin ve birliklerin üstüne yazılmaz. Kudüs başkent işareti taşımaz: her ülke kendi tanıdığı başkenti görür (TARTISMALI_BOLGELER.md), harita taraf tutmaz.
- **İl adları:** `game/assets/text/province_names_tr.json`. Natural Earth'ün Türkçe adlarından başladı, ekler ve hatalar elle düzeltildi (taslak, gözden geçirilecek). Oyuncunun okuduğu her yerde `ProvinceName` kullanılır; çekirdek kendi adlarını tutar.
- **Ülke adları** ülkenin şekline göre hafifçe kıvrılır.
- **Birlikler:** askerî harita işareti (piyade, mekanize, zırhlı, topçu, hava savunma), tümen sayısı ve mevcudu gösteren çubuk. Uzaktan bakınca küçülür.
- **Deniz tabanı:** aynı kaynaktan (Natural Earth `OB_LR` ve derinlik basamakları, kamu malı). `terrain.dat` denizde kabartma ve derinlik tutar: sahanlık açık, çanaklar koyu (`Look.SeaDeep`). Kabartmalı stillerde denizin cetvel çizgileri kalktı.
- **Işık (`Look.Light`):** HOI4, EU4 ve AoH3'teki derinlik tek efektten değil, birkaç katmandan gelir. Bizde: (1) ışık alan yamaç ısınıp açılır, gölgedeki soğuyup koyulaşır, renk grileşmez; (2) ülke rengi sınırda doygun ve koyu, içeride açık; (3) kara denize gölge düşürür; (4) haritanın üstünde sabit bir lamba var, kenarlar kararır, su lambanın altında hafif parlar. Brifing ailesinde (brifing, karargâh, dosya) açık; veri gösteren haritalarda %60.
- **Kıyı ve sınırlar:** `build.py` il haritasını bir de iki kat ince ızgarada yazar (`provinces_fine.idmap`, yalnızca çizim için; oyun hâlâ düz ızgarayı kullanır). Gölgelendirici çevredeki 25 noktayı yumuşak ağırlıkla oylatır, sınır oyların eşit olduğu eğridir; çizgi o eğriye olan uzaklıktan çizilir, bu yüzden basamak yoktur ve kalınlık her yerde aynıdır. Karanın gölgesi `terrain.dat` içinde yumuşatılmış durur.
- **Oyuncunun ülkesi:** kırmızı çerçeve kaldırıldı (kullanıcı kararı); yerine sınırın içinde ince, soluk ve eşit bir çizgi var (`Look.PlayerBorder`, saydamlığı gücüdür).
- **Ülke renkleri:** brifing ailesinde on renk artık on ayrı ton (haki, hardal, çelik mavisi, çam, kahve, kiremit, zeytin, pas, kum, mor-gri), hepsi mat.
- **Hız:** 1600x900'de saniyede 225 kare (yakın), 385 (uzak).

### 12.10 Diplomasi Ekranı (ilk sürüm, 2026-12-22)

Kendi düzeniyle tasarlanan ilk ekran. Diğer görünümlerden geniş; genişliği `ViewWidth` belirler.

- **Solda ülkeler:** önce dört büyük güç, sonra bölge ve bağımız olan ülkeler; bize bakışlarına göre sıralı. Savaş ve kriz sayının yerine yazılır.
- **Sağda iki ülke karşı karşıya:** bayrak, ad ve lider iki yanda; ortada ilişkinin adı ve tek bir ölçek. Üstteki ok onların bize, alttaki bizim onlara bakışımız. Altında anlaşmalar, güven ve iki tarafın nedenleri.
- **Adımlar:** aynı genişlikte düğmeler, yanında sonucu ya da neden yapılamadığı. Talepler satır satır: talep, savaş, operasyon.
- Sağ panelin Diplomasi sekmesi aynı parçaları dar hâliyle kullanır.
- Yalnızca okunan sayılar tek bir zeminde toplanır; ayrı kutusu olan sayı tıklanır.
- **Kod:** `Ui/SheetViewCountries.cs` (`RosterBlock`, `FacingBlock`, `StepsBlock`, `SplitBlock`), `MainForeign.cs`, `MainDiplomacyBar.cs`.

### 12.11 Ordu Ekranı (ilk sürüm, 2026-12-22)

- **Üstte dört sayı:** ordu gücü, silah altındakiler, tümen sayısı, ek maliyet.
- **Solda tümenler:** önce çarpışanlar, sonra yoldakiler, sonra yerinde duranlar; her birinde harita işareti, yeri ve üç çubuk (donanım, eğitim, moral). Tıklayınca birlik seçilir ve harita, panellerin boş bıraktığı alanın ortasına onu getirir.
- **Sağda türler:** tümen, asker ve depo tablosu. Seçilen türün gücü, "Tümen kur" ve donanım alınabilecek yerler altında yazar. Eskiden beş türün otuz düğmesi birden görünüyordu.
- İki sütunlu ekranlarda kısa olan sütun, sonuna gelince görünürde kalır.
- **Kod:** `Ui/SheetViewArmy.cs` (`UnitsBlock`, `KindsBlock`), `MainArmy.cs`.

### 12.12 Devlet Ekranı (ilk sürüm, 2026-12-22)

Menünün beş görünümü de aynı genişlikte ve iki sütunlu.

- **Meclis:** solda yarım daire, her nokta bir sandalye; iktidar sağda ve vurgu renginde, ortada sandalyesi ve gereken çoğunluk. Altında kamplar ve kanunu durdurabilenler. Sağda tasarılar, bugün oylansa kaç evet çıkacağı (çizgi yarıyı gösterir) ve son kararlar.
- **Eylemler:** solda istikrar ve bastırma, sağda elitler; her birinin sadakati, gücü ve ödün düğmesi yan yana.
- **Sesleniş:** solda seçimler, sağda okunacak metin, beklenen etki ve "Seslen". Metin seçim yapılırken hep görünür.
- **Politikalar** (Ekonomi ve Toplum menülerinde de): ad, yol ve satır boyunca tek bir anahtar gibi duran seviyeler. Kanunla değişenlerde seviyenin üzerine gelince oylama tahmini yazar.
- Tahmin çekirdeğin kendi hesabıdır (`Legislatures.YesShare`); yeni kural eklenmedi.
- **Kod:** `Ui/SheetViewState.cs` (`ChamberBlock`, `PolicyBlock`, `LetterBlock`), `Main.cs`, `MainSpeech.cs`.

### 12.13 Ekonomi Ekranı (ilk sürüm, 2026-12-22)

- **Genel durum:** solda büyüme, enflasyon, işsizlik ve borcun 2027'den (en çok son beş yıl) bugüne çizgisi; kesik çizgi başlangıç değeri. Altında halkın bundan ne hissettiği (onay puanı). Sağda üç hesap: bütçe, büyüme ve fiyatlar; her kalem kendi nedeniyle yazılır (değiştirilen politika, savaş, ticaret, protesto, binalar, faiz), altındaki çizginin altında toplamı.
- **İnşaat:** solda seçili ilde duran 12 bina türü, seviye ve bedelle tek tablo; tıklanan tür sağda açılır (etki, süre, "İnşa et", "Haritada"). Harita bina görünümündeyse seçilen türe geçer. Sağda ayrıca süren işler ve inşaat bütçesi.
- **Ekonomi, Vergi, Sosyal yardım, Çalışma hayatı:** §12.12'deki politika anahtarları, iki sütun.
- **Çekirdek:** `EconomyTable.Past` ay ay geçmişi tutar (simülasyon okumaz, hash'e girmez); `EconomyModel.Causes` ve `Explain` aynı hesabı kalemlerine ayırır. Kural değişmedi; kalemlerin modelle aynı toplamı verdiğini test denetler.
- Başka bir ülkenin ekonomisi sağ panelde eski özet hâliyle duruyor.
- **Kod:** `MainEconomy.cs`, `MainBuildings.cs`, `Ui/SheetViewEconomy.cs` (`TrendsBlock`, `LedgerBlock`).

### 12.14 Toplum Ekranı (ilk sürüm, 2026-12-22)

- **Kamuoyu:** solda bütün kesimler alt alta (yaş, eğitim, yerleşim, kimlik): nüfus payı, onay çubuğu (çizgi ülke ortalaması) ve protesto. Tıklanan kesim sağda açılır: onayın gittiği yer ve nedenleri, oy niyeti, ne istediği, eğilimi ve haberi nereden aldığı. Sesleniş kitlesi ve politika seçmek için bakılacak yer burası.
- **Eğitim, Sağlık, Din, Medya, Göç, Kimlik:** §12.12'deki politika anahtarları, iki sütun. Medya görünümünde kanalların devlet denetimi de yazar.
- Kural değişmedi: rakamlar çekirdekteki hücrelerin ortalaması, nedenler `PublicOpinion.Reasons`. Ülkede kimsenin bulunmadığı kesim (ör. Kuveyt'te kırsal) gösterilmez.
- Çubukların uzun adları kesilmek yerine alt satıra iner (her ekranda).
- Başka ülkelerin kamuoyu sağ panelde eski özet hâliyle duruyor.
- **Kod:** `MainPeople.cs`, `Ui/SheetViewPeople.cs` (`GroupsBlock`).

### 12.15 Sağ Panel (yeni düzen, 2026-12-22)

Haritada tıklanan il ve ülkesi. Kendi ülkemizde üç sekme (İl, Yönetim, Dış) kalır; halk, ekonomi ve politikalar zaten soldaki ekranlarda tam hâliyle durur. Başka ülkede yedi sekme: Halk ve Kamuoyu tek "Halk" sekmesinde birleşti.

- **İl:** nüfus, kentli payı ve alan tek satır; onay, güven ve protesto ülke ortalamasıyla yan yana; kimlikler tek şeritte paylarıyla; binalar ikon ve seviye kutularıyla.
- **Yönetim:** liderin kişiliği ve görüşleri iki uç arasında bir işaret (temkinli – gözü kara, devletçi – piyasacı); yüzde yazılmaz.
- **Halk:** seçilen kesimin onayı, nedenleri ve oyu üstte, bütün kesimlerin listesi altında (§12.14 ile aynı parçalar).
- **Ekonomi:** §12.13'teki çizgiler ve hesaplar alt alta; başka ülkelerin de nedenleri görünür.
- **Dış:** büyük güçler, en yakın ve en gergin üç ülke tek tablo düzeninde (bakışı, karşılığı, halkı); tıklanan satırın nedenleri altında açılır.
- **Politikalar:** düz liste; 2027'den beri değişen politika "eski → yeni" diye yazılır.
- **Kod:** `Ui/SheetViewPlace.cs` (`SharesBlock`, `SitesBlock`, `ScalesBlock`); tablo satırı bayrak ve renk alabilir (`KindRow.Mark`, `Moods`).

### 12.16 Savaşlar ve Barış Masası (yeni düzen, 2026-12-22)

Savaş varken iki ekran da geniş; savaş yokken Savaşlar dar kalır.

- **Savaşlar:** iki taraf bayrakları ve müttefikleriyle karşı karşıya, ortada savaşın durumu. Altında tahmini güç, kaybedilen toprak ve yorgunluk ortadan iki yana uzanan çubuklarla karşılaştırılır. Her cephe iki sütun: solda tümenlerimiz, onların tutumu ve bizim tutumumuz (seçili tutumun ne yaptığı yazılır); sağda hedef iller, oradaki düşman tümenleri ve kuşatmanın yüzdesiyle. Bayrak ikonu talep ettiğimiz ili gösterir.
- **Barış masası:** teklif, maddeleri numaralı bir metin olarak yazılır. Altındaki çizgide yeşil bölüm karşı tarafın kabul edeceği aralık, üçgen teklifin bize değeridir. İstediklerimiz solda, verdiklerimiz sağda, işaretlenen satırlar.
- **Arabuluculuk** aynı madde listesini kullanır (§12.18).
- **Kod:** `Ui/SheetViewWar.cs` (`DuelBlock`, `WorthBlock`, `ArticlesBlock`).

### 12.17 Krizler (yeni düzen, 2026-12-22)

Kriz varken ekran geniş; yokken itibarımız ve toprak talepleri dar bir listede durur.

- İki taraf karşı karşıya (§12.16 ile aynı parça): güvence verenler, yığınak yapan, ortada çatışmada tahmini şansımız, altında iki tarafın kararlılık itibarı.
- **Tırmanma merdiveni:** soldan sağa yükselen dört basamak. Bulunulan basamak kırmızı; her basamakta geri adımın onay ve itibar bedeli yazar, sıradakinde en erken ne zaman çıkılabileceği.
- Solda adımlarımız, her birinin yanında sonucu; sağda güvence istenebilecek ülkeler, bize ve karşı tarafa bakışlarıyla.
- Toprak talepleri ikiye ayrılır: bizimkiler ve bizden istenenler.
- **Kod:** `LadderBlock` (`Ui/SheetViewWar.cs`), `MainCrisis.cs` `DescribeCrisis`.

### 12.18 Arabuluculuk (yeni düzen, 2026-12-22)

Bizim olmadığımız her savaş için: iki taraf karşı karşıya (§12.16), önereceğimiz şartlar metin olarak, altında her taraf için bir değer çizgisi. Yeşil bölüm o tarafın razı olacağını tahmin ettiğimiz aralık; iki üçgen de yeşildeyse barış beklenir. Maddeler iki sütunda: kim ne verir. Süren bir arabuluculukta şartlar ve kimin yanıt verdiği görünür. **Kod:** `MainMediation.cs`; `WorthBlock.Least`. Bununla bütün ekranlar yeni düzene geçti.

### 12.19 Fotoğraflar

Birliklerin ve binaların görselleri kamu malı ya da CC0 fotoğraflardır (Wikimedia Commons), AI ile üretilmiş hiçbir şey yoktur.

- **Üslup:** "dosya fotoğrafı". Dosyada gri durur, oyunda stilin iki mürekkebi ve kâğıdıyla, hafif grenle basılır (`shaders/photo.gdshader`); böylece her stile kendiliğinden uyar.
- **Yer:** Ordu ekranında seçili türün başlığının altında, İnşaat'ta seçili binanın kartının üstünde (`PhotoBlock`). Fotoğraf varken kartta büyük ikon çizilmez. Küçük listelerde fotoğraf okunmaz, orada ikonlar kalır.
- **Araç:** `tools/pictures/`: `pictures_2027.toml` (hangi dosya, hangi kadraj) ve `build.py`. Lisans, sayfasındaki etiketten denetlenir; kamu malı ya da CC0 değilse durur. Kaynak, yazar ve lisans `game/assets/pictures/sources.json` dosyasına yazılır.
- **Kadraj:** Bayrak, yazı, arma ve tanınabilir yüz dışarıda kalır. Künyeye ABD ordusu fotoğrafları için "onay anlamına gelmez" notu girer.

### 12.20 Gazete (2026-12-22)

Haberler kutusunun yerini alır. Üst çubuktaki düğme ya da H açar; kendiliğinden hiç açılmaz. Dönerek yaklaşır, dönerek gider. Açıkken saat durur, kapanınca önceki hâline döner.

- **Haftalık sayı:** ciddi bir gazetenin ilk sayfası. Haberler önemine göre dizilir; oyuncunun ülkesi ×1,8, komşuları ×1,2 ağırlık alır. Manşetin altında harita, sağda ülkenin rakamları ve geçen haftadan farkı, altta küçük haberler ve seslenişlerden alıntılar.
- **Özel baskı:** büyük olayın ertesi günü çıkar: savaş ilanı, askerî operasyon, başkentin düşmesi, barış, darbe, devrim, oyuncunun ülkesinde iktidar değişimi. Dev başlık, fotoğraf ya da büyük harita, "Nasıl gelindi". Yalnızca düğme kızarır. Ölçüm: Sırbistan–Kosova savaşında 420 günde 3, Türkiye ile olağan 800 günde 0.
- **Süren savaş haberdir:** cephede bir şey değişmese de daha ağır bir haber yoksa manşettir.
- **Değişmeyen köşeler** haberin boş bıraktığı yeri doldurur: savaş ve krizler, meclisler, şantiyeler, seçim takvimi, gergin ilişkiler, toprak talepleri, komşuların liderleri, büyük güçlerin bakışı. İlk sayı yalnızca bunlardan oluşur.
- **Kullanım:** başlık haberin yerine ya da ekranına götürür. Sol ve sağ ok eski sayıları açar; her sayı kendi haritasını ve rakamlarını saklar. Esc, H, × ya da dışına tıklamak kapatır.
- **Sınır:** yalnızca görüntüdür; çekirdeğe, kayda ve hash'e dokunmaz. Sayılar kayıt dosyasında saklanır (§10.7). "Dünya Postası" geçici ad.
- **Kod:** `MainPaper.cs` (haber seçimi ve metin), `Ui/Paper.cs` (sayı), `Ui/PaperPage.cs` (dizgi), `Ui/PaperMap.cs` (harita), `Ui/Suffix.cs` (Türkçe ekler).

### 12.21 Ana Menü (2026-12-22)

Oyun menüyle açılır: solda dar bir levha, yanında haritanın kendisi. Ayrı bir kapak görseli yok.

- **Girişler:** Devam et (son kayıt; altında ülke ve tarih), Yeni oyun, Kayıtlı oyunlar, Tam ekran, Çık. Oyun içinde Esc ya da üst çubuktaki düğme aynı menüyü açar; ilk giriş «Oyuna dön» olur ve saat durur. Yeni oyuna geçerken ve çıkarken süren oyun kendiliğinden kaydedilir.
- **Yeni oyun:** ülke listeden ya da haritadan seçilir. Harita ona yaklaşır, öteki ülkeler solar. Kesimleri ve blokları elle yazılmış 16 ülke (Türkiye, Yunanistan, İran, Mısır, İsrail ve §9.5'teki on bir büyük ülke) listenin başındadır. Sağdaki dosyada ülkenin rakamları ve iktidarı neyin değiştirebileceği yazar: seçim tarihi, darbe ve devrim riski. "Hedefleri seç" aynı levhanın ikinci sayfasını açar: dönem ve üç ulusal hedef (§12.25).
- **195 ülke:** listenin üstünde arama kutusu var; ülkeler bölgelere ayrılır (2026-12-23).
- **Kimi yöneteceksin:** Lideri ya da Devleti (§5).
- **Seed:** her yeni oyun rastgele bir seed ile kurulur, liderler değişir. Test seçenekleriyle açılınca seed 1'dir ve menü çıkmaz.
- **Kod:** `MainMenu.cs`. Menü, kayıtlar ve sonuç ekranı ayrı bir katmandadır (`_top`); menü açıkken oyunun panelleri gizlenir.

### 12.22 Oyunun Sonu (2026-12-22)

- **Lider Modu:** seçim kaybı, darbe ya da devrim oyunu bitirir. **Devlet Modu:** yalnızca ülkenin ili kalmayınca biter.
- **Akış:** saat durur, gazetenin özel baskısı gelir; kapanınca sonuç penceresi açılır: ne oldu, yerine kim geldi, ne kadar sürdü, göreve başlarkenki ve son haftaki rakamlar, onayı düşüren nedenler.
- **Sonra:** ana menü, eski bir kaydı açmak ya da yeni hükümetle Devlet Modunda sürdürmek.
- **Kod:** `MainEnding.cs`. Yalnızca arayüzdedir: çekirdek oyuncunun kaybettiğini bilmez, dünya sürer. Mod ve bilanço kayıtta saklanır; bu özellikten önceki kayıtlar Devlet Modunda açılır.
- **Dönem sonu:** seçilen yıl dolunca aynı pencere "tarihin değerlendirmesi" ile açılır (§5.3); "Oyunu sürdür" ile oyun devam eder.

### 12.23 Künye ve Görünüm Seçimi (2026-12-23)

- **Künye:** ana menüden açılır. Harita, veri, fotoğraf, yazı tipi ve yazılım kaynakları lisanslarıyla yazar. Metin `assets/text/credits_tr.json` dosyasında, fotoğraflar `pictures/sources.json` dosyasından gelir. Yeni bir kaynak eklenince buraya da yazılır.
- **Görünüm:** stil denemesi (§12.7) sürdükçe ana menüden beş stil arasında seçim yapılır ve seçim hatırlanır. Oyun başladıktan sonra değiştirilemez. Stil kesinleşince bu pencere kalkar.
- **Varsayılan stil** artık `karargah`; "Bugünkü" (`eski`) yalnızca `--style=eski` ile açılır.
- **Simge:** baş harfler, arayüzün yazı tipi ve renkleriyle (`tools/package/icon.py`). İsim gibi geçici.
- **Kod:** `MainCredits.cs`.

### 12.24 Bayraklar (2026-12-23)

- **Kaynak:** hampusborgos/country-flags (Wikimedia Commons'tan derlenmiş, kamu malı); Afganistan ile ülke kodu olmayan Abhazya, Güney Osetya, KKTC, Somaliland ve Transdinyester doğrudan Commons'tan. Künyede yazılı.
- **Pipeline:** `tools/flags/build.py` indirir, haritadaki ülkelerle eşler, Godot'nun SVG çizicisiyle (`render.gd`) 112 piksel yüksekliğinde çizer; çıktı `game/assets/flags/<TAG>.dat` (207 bayrak, 746 KB). İstisnalar `flags_2027.toml` dosyasında.
- **Gösterim:** Her bayrak kendi en-boy oranında, kâğıdın rengiyle biraz matlaştırılmış. Dikdörtgen olmayanın (Nepal) çerçevesi yok. Bayrak yoksa ülkenin haritadaki rengi görünür.
- **Kural:** Yönetimin kullandığı bayrak gösterilir. Sana yönetimi Yemen, Doğu Libya Libya, RSF yönetimi Sudan bayrağını kullanır. Oynanamayan iki yer bayraksızdır: Bir Tavil'i hiçbir devlet istemez; Kıbrıs'taki ara bölgede BM gücü durur ve BM bayrağının ticari kullanımı izin ister.
- **Afganistan:** Ülkeyi fiilen yöneten Taliban'ın bayrağı kullanılır (Commons). Commons bu bayrağın bazı ülkelerde terörle ilgili yasalara takılabileceğini not eder; satıştan önce yeniden bakılmalı.

### 12.25 Ulusal Hedefler (2026-12-24)

- **Yeni oyunda:** üstte dönem (10 yıl, 25 yıl, sınırsız), altında alanlara ayrılmış hedef listesi ve bugünden hedefe rakamlar. Son tıklanan hedefin ne istediği ve nereden başlanacağı altta yazar. Üç hedef hazır seçili gelir; üçten azken başlanamaz. Alçak pencerede liste kayar, düğme yerinde kalır.
- **Oyunda:** Devlet menüsünde "Hedefler". Solda üç hedefin kartı (bugünkü değer, çubuk, ipucu), sağda dönemden kalan süre, bugün değerlendirilse çıkacak sonuç ve dokuz ölçüde dünyadaki sıra. Sıra, dönem başından beri olan değişime göredir.
- **Dönem sonu:** değerlendirme paragrafı, hedefler ve bilanço (§12.22).
- **Kayıt:** hedefler ve haftalık notlar arayüzün kaydında durur. Bu özellikten önceki kayıtlar açılır, onlarda Hedefler görünümü çıkmaz.
- **Deneme:** `--term=N` dönemi yıl olarak verir (0 = sınırsız); menüsüz açılınca ilk üç öneri seçilir.

## 13. Yol Haritası

| Aşama | İçerik | Çıktı |
|---|---|---|
| **0. Tasarım** | Temel prensipler, kaynak sistemi, bu doküman | Kesinleşmiş tasarım dokümanı |
| **0.5. Performans denemesi ✅** | Tüm dünya ölçeğinde sahte veriyle (200 ülke, kesimler, AI döngüsü iskeleti) headless C# benchmark | Tamamlandı, bkz. Bölüm 10.4 |
| **1. Harita prototipi 🟡** | Balkanlar, Orta Doğu, Mısır ve Moldova; Natural Earth'ten Godot'ya pipeline | İlk sürüm çalışıyor (§9.3). Doğrulama ve iyileştirmeler bekliyor. |
| **2. Simülasyon çekirdeği 🟡** | Toplum modeli (kesimler, kamuoyu), basit ekonomi, ordular (insan gücü ve birlikler, §6.17), diplomasi ve sözleşmeler, binalar (§6.18) | Arayüzsüz çalışan simülasyon |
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

Görülüp sonraya bırakılan kusurlar ayrı dosyada: `docs/BILINEN_HATALAR.md`.

- [ ] **Basın özgürlüğü gazeteyi etkilesin mi?** Denetimli basında bazı haberler çıkmayabilir ya da yumuşatılabilir (fikir, 2026-12-22). Gazetenin kalıcı adı da açık.
- [x] **Haberler gazete olacak** (kullanıcının fikri, 2026-12-22; yapıldı, §12.20):
  - Sağ alttaki Haberler kutusu kalkar. Üst çubuktaki düğmesi ve H kısayolu kalır; biri kullanılınca gazete açılır.
  - Gazete kısa bir efektle, dönerek gelir ve gider; filmlerdeki dönerek yaklaşan gazete sahneleri gibi ("Kolonya Cumhuriyeti"ndeki örnek). Efekt hafif olmalı.
  - Karar: haftalık sayı gerçek bir gazete sayfası, büyük olayda dev manşetli özel baskı.
- [x] **Birliklere ve binalara görseller** (AoH3'teki gibi). AI ile üretilmiş görsel olmaz; kaynak seçilmeli: elle çizim, lisanslı paket, kamu malı fotoğraf ya da sanatçı.
  - Araştırma (2026-12-22): bakılan hazır paketler uymadı. "Modern Military Vehicles…" (Unity, 19,99 $) AI ile üretildiğini kendisi yazıyor; "Military Units Icons" (14,99 $) İkinci Dünya Savaşı karışık ve mobil oyun havasında; "Strategy Buildings Icons" (9,99 $) fantastik.
  - Aday: Wikimedia Commons'taki kamu malı ve CC0 fotoğraflar, tek bir iki mürekkepli baskı işleminden geçirilerek. Kullanıcı bunu seçti (§12.19).
  - Kurallar: yalnızca kamu malı ya da CC0; her fotoğrafın kaynağı, yazarı ve lisansı kaydedilir; tanınabilir yüz, bayrak, arma ve yazı olmaz ya da kırpılır; ABD ordusu fotoğrafları için "onay anlamına gelmez" notu künyeye girer.
- [x] **Haritadaki kırmızı noktalar:** yerine pankart işareti geldi (§6.11, 2026-12-22).
- [x] **Bütün dünya:** yapıldı (2026-12-23, §9.4).
- [x] **Büyük ülkeleri elle yazmak:** ilk on biri yazıldı (2026-12-23, §9.5).
- [ ] **Sıradaki ülkeler:** Ukrayna, Polonya, Pakistan, Güney Kore, Endonezya, Kanada, Meksika, Nijerya… hâlâ taslak.
- [x] **Onay her yerde yükseliyor:** halk alıştığı politikayı daha az ödüllendiriyor ve uzun iktidar yıpranıyor (2026-12-23, §6.7).
- [ ] **İktidar altıncı yıldan sonra neden seyrek değişiyor?** Oy niyeti görüş uzaklığına fazla mı bağlı (`docs/BILINEN_HATALAR.md`)?
- [ ] **ABD'nin ara seçimleri ve Senato** modellenmedi (§9.5).
- [ ] **Donanma:** filo, abluka, deniz savaşı, boğazların kapanması (§6.16.6).
- [x] (2026-12-23, §12.24) **Bayraklar:** yeni ülkelerin bayrağı yok, haritadaki renkleri görünüyor. Serbest lisanslı bir set seçilmeli.
- [x] (2026-12-24, §5.3) **Kazanan için son:** dönem sınırı, ulusal hedefler ve "tarihin değerlendirmesi".
- [x] (2026-12-24, §5.3) Oyun dönemi uzunluğu: oyuncu 10 yıl, 25 yıl ya da sınırsız seçer.
- [ ] Prototip ülke listesinin onayı (§9.1)
- [ ] Haritanın doğrulanabilen en son duruma göre kontrolü, Aşama 1'in başında: Güney Lübnan hattı, Yemen cephesi, Kuzey Suriye'deki Türk askerî varlığı, Süveyda, Rusya'nın Suriye'deki üsleri
- [ ] Kesin kaynak listesi (Bölüm 11)
- [x] ~~Kesim eksenlerinin kesinleşmesi (Bölüm 6.1) ve ideoloji vektörünün boyutları~~: Kesinleşti (§6.1, §6.2).
- [ ] Ulusa sesleniş yapısının ayrıntıları (Bölüm 8)
- [x] ~~Veri lisansları: BM nüfus verisi, World Values Survey~~: Çözüldü (§6.1.1). BM CC BY 3.0 IGO; WVS ticari kullanıma kapalı, kullanılmıyor.
- [x] ~~Elit aktörlerin listesi ve yapısı~~: Kesinleşti (§6.6). Ülke ülke değerleri yazılacak.
- [ ] Eğitim (tutorial) tasarımı: ilk oyun rehberi eklendi (§12.6); terim başvuru sayfası henüz yok (§12.1)
- [ ] Kamuoyu modelinin sayılarının (onay formülü, kayma hızları, blok çekimi) ve politika etkilerinin gerçek anketlerle ayarlanması (§6.7)
- [x] ~~Oyuncu ülkesi seçimi~~: Haritadan tıkla ve onayla (§6.8).
- [x] ~~Politikaların maliyeti~~: Ekonomiyle geldi (§6.9). Bol bütçeli ve dar koalisyonlu ülkeler hâlâ çoğu politikayı açıyor; vergi ve kesinti kararları gelince yeniden bakılmalı.
- [ ] Bütçe tahminlerinin (gelir, harcama, borç) gözden geçirilmesi ve mümkünse açık bir kaynağa dayandırılması (§6.9, `tools/economy/economy_2027.toml`)
- [ ] Ekonomi modelinin sayıları taslak. Enflasyon kendiliğinden düşmüyor; para politikası yok. Türkiye ve İran'da %35–42 enflasyon olduğu gibi kalıyor (§6.9).
- [ ] Ekonomi verisi 2025 değerleri; 2027'ye taşınmadı. Oyun çıkmadan önce güncellenmeli (§6.9).
- [ ] Seçim takvimi taslak; tarihi belli olmayan seçimler tahmin (§6.10). Bulgaristan'da erken seçimler sık.
- [ ] 18 ülkenin blokları türetilmiş taslak; gerçek siyasi kamplar yazılmalı (§6.10).
- [ ] Seçimlerde koalisyon ve meclis aritmetiği yok; en çok oyu alan kazanıyor. İsrail ve Balkanlar için yetersiz (§6.10).
- [x] ~~Çarpıtılmış seçime tepki~~: Huzursuzluk olarak eklendi (§6.11). Erken seçim kararı hâlâ yok (§6.10).
- [ ] Elitlerin başlangıç sadakati taslak ve çoğu yüksek; on yılda darbe olmuyor. Gözden geçirilmeli (§6.11).
- [ ] Askerî yönetimde seçim çarpıtılmıyor (iktidar bloğu yok); cunta seçimi nasıl yönetir? (§6.11)
- [ ] Seçim kuralı olmayan bir ülkede devrim seçim getirmiyor; geçiş seçimi kuralı gerekli (§6.11).
- [x] ~~Kuşaklar~~ ve liderlerin ölümü: yapıldı (§6.19).
- [ ] **Nüfusun büyümesi ve yaşlanması:** kuşaklar görüşleri taşıyor ama nüfus ve yaş dağılımı 2027'deki gibi kalıyor. Doğum, ölüm ve göç; insan gücüne, emeklilik yüküne ve büyümeye etkisi.
- [ ] **Teknoloji ve çağlar** (kullanıcının fikri, 2026-12-23): ayrı bir teknoloji ağacı yerine az sayıda dünya çapında dönüşüm (ör. enerji, yapay zekâ, yaşlanan toplum); ülkelere farklı hızda yayılır. Kapsamı kararlaştırılacak.
- [ ] Eylemler iki tane; ileride ulusa sesleniş, erken seçim ve af gibi eylemler aynı yapıya eklenebilir (§6.11, §8).
- [ ] Lider/İktidar Modu'nda seçim kaybı oyunu bitirmeli; mod seçimi henüz yok (§5.1).
- [ ] AI liderin karar sayıları (365 günlük ufuk, 0,4 puan eşiği, inanç ağırlığı 0,5, 90 günlük bekleme) taslak; gözlemci moduyla ayarlanmalı (§6.8)
- [ ] Siyasi yapı taslağının gözden geçirilmesi (§6.6, `tools/politics/politics_2027.toml`): rejim ayarları ve etiketleri, elitlerin gücü ve sadakati
- [ ] İsrail'de iktidar kampı Ocak 2027 için kontrol edilmeli (seçimler Ekim 2026'ya kadar). Haritadaki gibi diğer ülkelerin durumu da çıkıştan önce güncellenmeli (§6.6).
- [ ] Rejim ayarlarını açık bir veriye (örneğin V-Dem) dayandırmak. Önce lisansı kontrol edilmeli (§6.6).
- [ ] Görüş değerleri taslağının gözden geçirilmesi: ortak farklar ve 5 ülke (§6.2, `tools/society/opinion_2027.toml`). Örneğin Türkiye'de Suriyelilerin hükümete güveni Türklerden biraz yüksek çıkıyor.
- [ ] Kalan 27 ülkenin görüş değerleri. Şimdilik bölge varsayılanı kullanılıyor; bu ülkelerde kimlik grupları arasında görüş farkı yok (§6.2).
- [ ] Grupların yaş yapısı farklı olmadığı için İsrail'de Haredi ve Arap nüfusunun gençliği, gençlerin görüşlerine kendiliğinden yansımıyor. Şimdilik yaş istisnasıyla karşılanıyor (§6.1, §6.2).
- [ ] Kimlik grupları taslağının gözden geçirilmesi (§6.1, `tools/society/identity_2027.toml`). Tartışmalı kararlar:
  - Suriyeliler Türkiye'de ayrı bir grup, Aleviler (Türkiye) ise grup değil.
  - Irak'ta Türkmenler ve İran'da Araplar beşinci grup sınırına takılıyor.
  - Lübnan'da Suriyeli mülteciler Sünni payını büyütüyor.
  - KKTC'de Türkiye kökenlilerin payı (%42) tartışmalı bir tahmin.
  - Batı Trakya azınlığının adı bakış açısına göre değişmeli: Yunanistan için "Müslüman azınlık", Türkiye için "Türk azınlığı". Şu an tarafsız bir ad kullanılıyor.
- [ ] Kimlik gruplarının yaş ve eğitim farkları. Şu an grup içi dağılım ülke ortalaması; Körfez'deki yabancı işçiler gibi belirgin durumlar için grup başına düzeltme gerekebilir (§6.1).
- [ ] Nüfus ızgarasını WorldPop'a geçirmek. Sunucusu 2026-12-17'de erişilemiyordu (§6.1.1, `tools/society/README.md`).
- [ ] Natural Earth'te bazı il sınırları gerçek idari sınırdan dar. Örneğin Bağdat'ın sınırı yalnızca şehri kapsıyor ve banliyöleri komşu illere düşüyor. Daha iyi sınır verisiyle düzeltilmeli (§9.3).
- [x] Oyunda kaynaklar (credits) ekranı (§12.23): fotoğraflar (`assets/pictures/sources.json`, §12.19), geoBoundaries ilçe verisi CC BY 3.0 IGO, atıf zorunlu (§9.3)
- [ ] Suudi Arabistan, İran, Umman ve BAE'de il içi sınırlar yapay (merkezler arası çizgi). Lisansı uygun gerçek ilçe verisi bulunursa değiştirilmeli (§9.3)
- [ ] Sanat stili kesinleşmesi: yönler oyunda denenebiliyor; kullanıcı brifinge yakın (koyu `brifing` mi, kâğıt `dosya` mı), arkadaşlarına da soracak (§12.7)
- [x] (2026-12-23, §12.24) Bayraklar: eldeki çizimler sade, 8 ülkeninki eksik; serbest lisanslı doğru bir bayrak setiyle değiştirilmeli (§12.7)
- [x] Oyunla gelen yazı tiplerinin OFL lisans metinleri `game/assets/fonts/` içine konmalı (§12.7)
- [ ] Türkçe il adları taslak (§12.9): Arapça, Farsça ve Balkan adları gözden geçirilmeli; çekirdeğin yazdığı metinlerde ("Cephede ilerleme: …") hâlâ kaynak adı var
- [ ] Yapaylığın kalan adımları (§12.9): ekranları tek tek tasarlamak (Diplomasi §12.10, Ordu §12.11, Devlet §12.12, Ekonomi §12.13, Toplum §12.14 ve sağ panel §12.15, Savaşlar ve Barış masası §12.16, Krizler §12.17 ve Arabuluculuk §12.18 bitti: bütün ekranlar), gerçek malzeme
- [ ] Oyunun kalıcı adı
- [ ] Liderin kişiliği ve hafızası (§6.12): ilk yıllardan sonra AI liderler pek karar değiştirmiyor; dersler ve kinler daha çok olayla anlam kazanacak (dış ilişkiler, yeni eylemler). Kişilik aralıkları ve yanılgı payı (±%60) taslak.
- [ ] Karar süreci (§6.13): koalisyon hükümetleri yok; iktidar tek blok. İsrail, Balkanlar ve Irak için yetersiz.
- [ ] Cumhurbaşkanı ile hükümetin ayrı olduğu ülkeler (ör. Fransa tipi) ve cumhurbaşkanının ayrı vetosu yok; veto yürütmeye ait tek bir yetki (§6.13).
- [ ] Kurumlar dosyası (`institutions_2027.toml`) taslak: sandalye sayıları, seçim sistemleri, barajlar, görüşme süreleri ve veto payları gözden geçirilmeli. Ürdün'ün iki meclisi ve Bosna'nın karmaşık yapısı tek meclise indirgendi (§6.13).
- [ ] 48 politikanın başlangıç seviyeleri, maliyetleri ve etkileri taslak; ülke ülke gözden geçirilmeli (§6.13).
- [ ] Bazı politikalar (yargı bağımsızlığı, parti yasakları, seçim adaleti) rejim ayarlarını değiştirmiyor; yalnızca kamuoyunu etkiliyor. Bağlanmalı mı? (§6.6, §6.13)
- [ ] Panellerin boyutunu ve yerini değiştirme, sanat tasarımı aşamasında (§6.13, §12).
- [ ] Diplomasi verisi (`tools/diplomacy/diplomacy_2027.toml`) taslak: ilişkiler, başlangıç anlaşmaları, yardım tutarları, büyük güçlerin çıkarları ve halkların yabancılara bakışı gözden geçirilmeli (§6.14).
- [ ] Diplomasi (§6.14): kırmızı çizgiler ayrı kavram değil; AB'ye katılım süreci yok; oyuncu AB üyesiyken AB kararlarında oy sorulmuyor (veto bakışla otomatik); NATO ve diğer örgütler yok; büyük güçlerin iradesi değişmiyor.
- [ ] Diplomasi görünümünde ülkeler kodla (TUR, GRC) gösteriliyor; ad ya da bayrak sanat tasarımıyla (§6.14).
- [ ] Ordu ve insan gücü (§6.17):
  - Sayıların hepsi taslak.
  - Asker sayıları 2020'den. Kara payı (%45) ve tür karışımı kaba.
  - Küçük ülkelerin "tümen"leri birkaç bin kişi.
  - Genelkurmay tüm birliklerin morali aynı anda düştüğünde hepsini birden geri çekebiliyor; cephe kısa süre milislere kalıyor.
  - Yığınak (kriz basamağı) birlikleri sınıra göndermiyor.
  - Hava ve deniz kuvvetleri yok.
  - Askerler iş gücünden çıkıyor ama işsizliğe yansımıyor.
  - Ölenler ilin nüfusundan değil, yalnızca hücrelerden düşüyor.
  - Silah satışı büyük gücün ilişkisini ya da gelirini değiştirmiyor.
- [ ] Binalar (§6.18):
  - Fiyatlar, etkiler, başlangıç seviyeleri ve yatakların yerleri taslak; kullanıcı gözden geçirecek.
  - On iki tür öğrenmeyi zorlaştırabilir. Oyun denemesinde az kullanılan türler birleştirilebilir.
  - AI hastaneyi neredeyse hiç seçmiyor; işletme gideri etkisine göre yüksek kalıyor.
  - Bahreyn ve Transdinyester'de AI hiç inşaat yapmıyor.
  - Binalar savaşta hasar görmüyor.
  - Barış masasında bir ilin değeri binalarını hesaba katmıyor.
  - Savunma sanayii seviyesi (0–3) oyun içinde yükselemiyor.
- [ ] Savaş (§6.16):
  - Sayıların hepsi taslak.
  - AI hedef seçmiyor, cepheler kendiliğinden yön buluyor.
  - Deniz yok: kara sınırı ya da deniz geçişi olmayan ülkeler yalnızca sınırlı çatışma yapabilir. Boğazlar ve yakın adalar deniz geçişiyle aşılıyor (§6.16.3), ama donanma ve abluka yok.
  - Denge hedefleri (§6.16.1) yalnızca ilk ilin alınma süresi için yazıldı. Çarpışma süresi, yıpranma ve savaş süresi için hedefler kullanıcıyla konuşulmalı. Savaşların çoğu 60. gün civarında bitiyor; bunun nedeni barış masası oturumunda incelenecek.
  - Hedefin kriz sırasındaki direnme hesabı yalnızca sınırlı çatışmayı düşünüyor, savaş ihtimalini düşünmüyor.
  - Barışta yalnızca beş hazır teklif var; oyuncu şartları tek tek seçemiyor.
  - Devredilen ilin halkı yeni ülkenin görüşlerini alıyor.
  - Büyük güçler savaş başlatmıyor; gücünün bir kısmıyla destek veriyor, cephesi yok.
  - Kayıplar sayı olarak gösterilmiyor; yalnızca yorgunluk var.
  - Savaş sırasında seçim ertelenmiyor.
  - Savaş yetkisi (§6.16.2): 32 ülkenin anayasa özetleri taslak ve gözden geçirilmeli. Operasyon meclisi her zaman atlıyor; ABD'deki 60 günlük sınır gibi bir süre yok (kullanıcının kararı). Meclis oylaması yalnızca blok düzeyinde; hükümet bloğundan kopma basit bir payla hesaplanıyor. AI krizsiz savaş açmıyor.
  - İşgal edilen ilde direniş ve işgal yönetimi yok.
- [ ] Oyun içinde açılan talepler (§6.15.1): sayıların hepsi taslak. AI kendi soydaşlarının yaşadığı ili nadiren istiyor. Talep açmanın yanında bir ülkeye özerklik ya da bağımsızlık verdirmek yok.
- [ ] Kriz pazarlığı (§6.15): sayıların hepsi taslak. Büyük güçler kriz başlatmıyor, yalnızca güvence veriyor. Karşı teklif ve kısmi uzlaşma yok: hedef ya boyun eğiyor ya direniyor. Talep edilebilecek politikalar az. Tanınan toprak talebinin şimdilik bir sonucu yok; savaş ve barış konferansında kullanılacak. Sınırlı çatışma savaş sistemi gelince onun parçası olacak. AB üyesine baskının AB'den bir tepkisi yok. Krizler haritada gösterilmiyor.
- [ ] Sesleniş ve propaganda (§7.3, §8.1): tutumlar, ton değerleri, kanal denetim ağırlıkları ve operasyon olasılıkları taslak. Muhalefetin kendi seslenişleri yok. Seslenişin etkisi yalnızca onay; güven ve aktivizm etkilenmiyor. Operasyonlar ilişkiye yalnızca ifşa olunca yansıyor; üçüncü ülkelerin tepkisi yok. AI yalnızca sunduğu kanunlar için söz verdiğinden tutulmayan söz pek görülmüyor.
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
- **2026-12-17:** Toplum modelinin temeli kesinleşti (§6.1, §6.1.1, §6.2).
  - **Kesimler:** Yaş (4) × eğitim (3) × yerleşim (2) × kimlik (en fazla 4) hücreleri. Arayüz bu hücreleri tek eksende toplayarak gösterir (hücre + görünüm). Elle adlandırılmış bloklar kullanılmaz.
  - **İdeoloji:** 3 eksen: ekonomi, değerler, otorite.
  - **Veri:** Sert sayılar açık lisanslı kaynaklardan gelir (BM WPP, Dünya Bankası WDI, GHSL). İdeoloji, güven ve talepler elle yazılır. WVS ve Arab Barometer lisans nedeniyle kullanılmıyor.
- **2026-12-17:** Toplum verisi pipeline'ı çalışıyor (`tools/society/`, çıktı `game/assets/society/society.json`). 32 ülke, 583 milyon kişi.
  - **Kentli oranı:** Ülkenin ulusal tanımından alınıyor (Dünya Bankası). GHSL sınıfları Mısır'ı %86 kentli saydığı için reddedildi. Kentli nüfusun yeri yoğunluk sıralamasıyla belirleniyor.
  - **Izgara:** GHSL'nin 2020 sürümü seçildi; 2025 sürümü resmi rakamlara daha uzak çıktı.
  - **İran:** Izgara çok saptığı için (Fars %70 fazla) il payları 2016 sayımına kalibre edildi.
  - **Elle düzeltme:** Kına ve Dihok, kaynak notlarıyla.
  - **Eğitim:** Kosova, Katar, Umman ve Suriye için elle tahmin.
  - **Bekleyen:** WorldPop'a geçiş (sunucusu erişilemiyordu).
- **2026-12-17:** Toplum verisi çekirdekte (§10.5). `WorldState.Society` ülke başına 24 hücreyi, çocuk sayısını ve il nüfuslarını tutuyor. Arayüz hücreleri yalnızca eksen görünümleriyle gösteriyor. Ad alanı `PaxMind.Core.People`; `Society` adı `WorldState` özelliğiyle karışmasın diye seçildi.
- **2026-12-17:** Kimlik grupları eklendi, taslak olarak (§6.1). 32 ülkenin 25'inde 2–4 grup var. Gruplar il paylarıyla `identity_2027.toml` dosyasına elle yazılıyor. Sayım olan Balkan ülkelerinde sayımdan, diğerlerinde yaygın tahminlerden alındı. Çekirdekte hücre sayısı artık ülkeye göre değişiyor (grup başına 24). İllerin kimlik payları bölgesel dağılımın parçası. Godot il ve ülke için kimlik dağılımını gösteriyor.
- **2026-12-17:** Yunanistan, Kıbrıs ve KKTC'ye kimlik grupları eklendi (kullanıcı kararı):
  - Yunanistan: Yunanlar, Batı Trakya azınlığı (Doğu Makedonya ve Trakya'da %20), göçmenler.
  - Kıbrıs: Kıbrıslı Rumlar, yabancılar (%24).
  - KKTC: Kıbrıslı Türkler, Türkiye kökenliler (%42).
  Grup olan ülke sayısı 28'e çıktı.
- **2026-12-17:** Kesimlerin başlangıç görüşleri eklendi (§6.2):
  - **Biçim:** ortak farklar + ülke istisnası.
  - **Talepler:** 8 ortak konu + ülkeye özel konu.
  - **Kapsam:** önce 5 ülke (Türkiye, İran, Mısır, Yunanistan, İsrail); diğerleri bölge varsayılanında.
  - Kullanıcı üç seçimi de yaptı; ilk ve üçüncüde önerilen seçenek seçildi.
  - Çekirdekte görüşler hücre başına tutuluyor. İl ortalaması kentli/kırsal nüfus ve kimlik paylarıyla hesaplanıyor. Godot panelinde "Kamuoyu" bölümü var.
- **2026-12-17:** Arayüzdeki her terim açıklanır (§12.1), kullanıcının isteğiyle. Bilgi paneli zengin metne geçti. Terimlerin üzerine gelince `terms_tr.json` dosyasındaki açıklama çıkıyor. İdeoloji ortalamaları sayı yerine sözle gösteriliyor (hafif, belirgin, güçlü). Geliştirici argümanı `--tip=anahtar` eklendi. Panelde "İl kimliği" adı "İl no" oldu; kimlik gruplarıyla karışıyordu.
- **2026-12-17:** Siyasi yapının biçimi kesinleşti (§6.6). Kullanıcı dört konuda da önerilen seçeneği seçti:
  - Rejim: sabit türler yerine ayarlar ve türetilen etiket.
  - Kazanan koalisyon: 7 elit türü ve seçmen blokları.
  - Lider: kurgusal ad ve birkaç özellik.
  - Partiler: gerçek parti adı yerine tanımlayıcı adlı iktidar ve muhalefet blokları.
  Uygulama sıradaki iş.
- **2026-12-17:** Değişmez Kural 5 (gerçek lider yok) kullanıcının onayıyla yerinde kaldı. Oyuncunun veri dosyalarıyla adları kendisinin değiştirebilmesi (mod) bir seçenek olarak not edildi.
- **2026-12-17:** Siyasi yapının ilk sürümü uygulandı (§6.6). 32 ülkede rejim, elitler ve kurgusal lider var; 5 ülkede siyasi bloklar. Çekirdekte `WorldState.Politics`; `WorldState` artık oyun başı çekilişleri için bir seed alıyor. Godot panelinde terimleri açıklanan "Yönetim" bölümü var. 42 test geçiyor, simülasyon deterministik.
- **2026-12-17:** Haftalık kamuoyu sistemi ve modifier altyapısı uygulandı (§6.7). Kullanıcı dört konuda da önerilen seçeneği seçti: onay + güven + oy niyeti, hedefe doğru yavaş kayma, eksen seçicili ve süreli etkiler, ilk eylem olarak birkaç politika. 6 politika veri dosyasında. Godot panelinde onay, hedefi, nedenleri ve oy niyeti gösteriliyor. Sağdaki listeden politika açılıp kapatılabiliyor. 51 test geçiyor, simülasyon deterministik.
- **2026-12-17:** Sol bilgi paneli sekmelere bölündü, kullanıcının isteğiyle; panel küçük ekranlarda ekranın altına taşıyordu. Başlıkta il, ülke ve nüfus her zaman görünüyor. Dört sekme var: İl, Yönetim (rejim, lider, tüm elitler güç ve sadakatiyle), Halk (yetişkinler, eğilim, öncelikler, haber), Kamuoyu (onay, nedenler, güven, oy niyeti). Metin pencereden uzunsa kaydırılıyor. Yeni sistemler kendi sekmesini alabilecek. Geliştirici argümanı `--tab=` eklendi.
- **2026-12-18:** Oyuncu ülkesi seçimi ve politika kullanan AI liderler uygulandı (§6.8). Kullanıcı dört konuda da önerilen seçeneği seçti:
  - Ülke haritadan tıklanıp onaylanarak seçiliyor.
  - AI, kazanan koalisyonun onayına bakıyor (selectorate theory).
  - Lider popülerliğin yanında kendi inancını da tartıyor.
  - AI, kamuoyu modeliyle tam bilgiyle tahmin yapıyor; algı hatası sonraya kaldı.

  Ayrıca bir politikaya değiştirildikten sonra 90 gün dokunulamıyor; kural oyuncu ve AI için aynı. Kararlar gerekçesiyle olay kaydına yazılıyor ve arayüzde görünüyor. Çalıştırıcıya `--ai`, Godot'ya `--player=` eklendi. 56 test geçiyor, simülasyon deterministik.
- **2026-12-18:** Aylık ekonomi uygulandı (§6.9). Kullanıcı dört konuda da önerilen seçeneği seçti: bütçe ve üç gösterge, hissedilen koşullar modifier olarak, açık veri, seçimler sonraki oturumda. IMF verisi, ticari kullanım için yazılı izin istediği için kullanılmadı; sert sayılar Dünya Bankası'ndan, bütçe elle yazılmış taslak. Politikaların maliyeti var. AI liderler maliyeti hem halkın hissedeceği enflasyon üzerinden hem de bütçe baskısıyla tartıyor; karar gerekçelerine "bütçe için" eklendi. Godot'da Ekonomi sekmesi var. 61 test geçiyor, simülasyon deterministik, ortalama tick 0,3 ms'nin altında.
- **2026-12-18:** Seçimler uygulandı (§6.10). Kullanıcı dört konuda da önerilen seçeneği seçti: seçimi olan her ülkede seçim ve eksik bloklar için türetilmiş taslak, gerçek takvim veri dosyasında, kaybedince oyunun sürmesi ve yeni hükümet, rejim ayarına göre çarpıtılan sonuç. İktidar bloğu artık değişebilir (`PoliticsTable.GovernmentBloc`). Sistemler olayları ülke başına biriktirir, ülke sırasıyla kayda geçirir. Taslak kampların adları iktidar ya da muhalefet değil görüş bildirir, çünkü seçimle yer değiştirebilirler. 64 test geçiyor, simülasyon deterministik.
- **2026-12-18:** Elitler, protesto ve iktidar kaybı uygulandı (§6.11). Kullanıcı dört konuda da önerilen seçeneği seçti: sadakat politika verisi ve genel etkenlerle değişir; darbe görünür risk ve aylık zar; protesto yoğunluğu ve devrim yolu; liderin araçları elite ödün ve bastırma. Sadakat ve protesto da modifier'la çalışır (`loyalty`, `unrest`), böylece açıklanabilir. Eylemler yeni bir veri dosyasında (`actions_2027.toml`). AI eylemleri ilkeden değil sonuçlarından ötürü yapar. 70 test geçiyor, simülasyon deterministik.
- **2026-12-19:** AI liderlere kişilik ve hafıza eklendi (§6.12). Kullanıcı ücretli bir LLM yerine ücretsiz ve hızlı bir sistem istedi; "kişilik + hafıza" yolunu ve dört konuda da önerilen seçeneği seçti: kişilik seed ile çekilir, sınırları veri belirler; hafıza hem kişileri hem sonuçları tutar; anılar modifier gibi söner, kişilik ne kadar süreceğini etkiler; kişilik açık, hafıza ipucuyla gösterilir. Dersin anlamlı olması için her liderin kararları kendine özgü bir oranda yanlış değerlendirmesi eklendi; ders bu yanılgıyı düzeltir. 75 test geçiyor, simülasyon deterministik.
- **2026-12-19:** Karar süreci uygulandı (§6.13). Kullanıcı politikaların "pat diye" yürürlüğe girmesi yerine ülkelerin gerçek karar yollarını, çok daha fazla politikayı, kapatılabilir panelleri ve meclisin kendi kararlarını istedi; dört konuda da önerilen seçeneği seçti: kanun ve kararname ayrımı ve veto sahipleri; sandalyeler seçimden türer; bloklar kendi tekliflerini verir; alanlar ve seviyeler. Politikalar 6'dan 48'e çıktı, 12 alanda. Her ülke 2027'deki seviyesinden başlar ve etkiler bu başlangıçtan farka göre hesaplanır. AI lider ayda 8 politikalık dönen bir gündeme bakar ve geçmeyecek tasarıyı sunmaz. 85 test geçiyor, simülasyon deterministik.
- **2026-12-19:** Diplomasi ve dış güçler uygulandı (§6.14). Kullanıcı dört konuda da önerilen seçeneği seçti: yönlü bakış, güven ve modifier hafızası (önemli çiftler elle, gerisi türetilir); açıklama, yardım, yaptırım ve kabul gerektiren ticaret ve güvenlik anlaşmaları, AB üyeliği ve oybirliği vetosu; halkın yabancılara bakışı, onaya ve ekonomiye etki, büyük güç desteğinin elitlere etkisi; savaş şimdilik yok. Büyük güçler haritaya `power` türüyle eklendi ve kurallı bir AI'la (`PowerBrain`) yönetiliyor. AI lider dış adımları politikalarla aynı ölçüyle ve "dış itibar" güdüsüyle tartıyor. §6.13'teki "Somaliland" hatası "Sana yönetimi" olarak düzeltildi. 94 test geçiyor, simülasyon deterministik.
- **2026-12-19:** Ulusa sesleniş ve bilgi savaşı uygulandı (§7.3, §8.1). Kullanıcı dört konuda da önerilen seçeneği seçti: konu, tutum, ton ve kitle ile sesleniş; politikaya bağlı söz ve güvenilirlik; kanallar ve erişim, denetim mevcut politikalardan; ifşa riskli propaganda operasyonları. Modifier'a kanal alanı eklendi: etki kesime o kanalı kullanma oranında ulaşır. Veri `speech_2027.toml` dosyasında, politika pipeline'ının parçası. Olay kaydı artık tür başına toplam sayıyı da tutuyor; çalıştırıcı özetleri son 1000 olaya değil toplama bakıyor. 103 test geçiyor, simülasyon deterministik.
- **2026-12-19:** Kriz pazarlığı ve toprak talepleri uygulandı (§6.15). Savaştan önce ayrı bir adım olarak yapıldı: Fearon'a göre savaş, pazarlığın başarısızlığıdır, bu yüzden önce pazarlık gelmeli. Kullanıcı dört konuda da önerilen seçeneği seçti: talepler politika, anlaşma, yaptırım ve toprak üzerine; tırmanma merdiveninin son basamağı savaş gelene kadar sınırlı sınır çatışması; kriz anında güvence istenir; liderler karşı tarafın gücünü gürültülü okur, blöf mümkün. Toprak talepleri katmanı (TARTISMALI_BOLGELER.md K2) ilk kez veriye girdi. İlk ayarda çatışma AI'a neredeyse bedava göründü (10 yılda 81 çatışma); kayıp, büyüme kaybı ve baskının dünyadaki bedeli eklenince 7'ye indi. Başka ülkeleri etkileyen sistem sonuçları artık paralel aşamanın sonuna erteleniyor (`WorldState.Defer`); bu, propagandadaki bir eşzamanlılık hatasını da düzeltti. 115 test geçiyor, simülasyon deterministik.
- **2026-12-19:** Savaş ve barış uygulandı (§6.16). Kullanıcı dört konuda da önerilen seçeneği seçti:
  - ordu birimi yerine cephe sistemi (tutum ve hedef);
  - savaş yalnızca ültimatomu reddedilen krizden çıkar;
  - barış pazarlıkla yapılır ve yalnızca talep edilen, işgal edilmiş iller devredilebilir;
  - savaş yorgunluğu kesimlere göre işler.

  §11'deki "bölgeler arası hareket eden ordular" fikri bu kararla terk edildi. Kriz, güç ve yanılgı altyapısı aynen kullanıldı; yeni olanlar cephe, ikmal, yorgunluk ve barış. 123 test geçiyor, simülasyon deterministik.
- **2026-12-19:** Kullanıcı askerî tarafta büyük bir derinlik istedi: fabrika kurmak, savaş aracı üretmek, asker almak, birlikleri cepheye sürmek; cephede yalnızca orada bulunan birlikler savaşacak. Bina inşası, birlik ve insan gücü henüz olmadığı için şimdilik yalnızca not olarak yazıldı (§6.17). Cephe sistemi (§6.16) kalacak; birlikler onun altına girecek, gücü soyut askerî ağırlığın yerine onlar verecek.
- **2026-12-20:** Çekirdek sağlamlaştırma ve performans turu yapıldı:
  - **Hata düzeltmeleri:** Savaş tazminatlarının barışta silinmemesi düzeltildi (`Systems/War.cs` içinde `PruneReparations` erken dönüşün önüne alındı; `Conflict/Wars.cs` `CostOf` içinde `until` günü kontrolü eklendi) ve `Wars.CostOf` içindeki paralel GSYH okuma yarışı `Economy.Now` yerine değişmez `Economy.Start` kullanılarak giderildi. `WarTests.Reparations_expire_in_peacetime` testi eklendi; `StabilityTests.cs` içindeki `xUnit2012` uyarısı temizlendi.
  - **Performans iyileştirmeleri (davranış ve durum özeti `2205385EC8038835` birebir korundu):**
    - `SetPolicy.AddedModifiers` ve `TakeAction.AddedModifiers` delta yardımcıları eklendi; `PublicOpinion.ForecastBaseline` / `ForecastDelta` ve `Stability.AddFactors` / `AssessDelta` ile `LeaderBrain.Weigh` her seçenek için modifier listesini kopyalamak yerine önceden hesaplanmış taban üzerine yalnızca farkı uyguluyor; ekonomi tahminleri `(extraCost, extraGrowth)` başına önbellekleniyor; `Enum.GetValues<EliteKind>()` ve `.ToList().FindIndex` sıcak döngülerden çıkarıldı.
    - `DiplomacyTable.Opinion` ve `Trust` için günlük O(1) önbellek eklendi (`RefreshCache`, paralel fazlar arasında çalışır).
    - `Simulation.RunDueAi` artık o gün işi olan 0 veya 1 ülke varsa `Parallel.For` başlatmıyor.
  - **Ölçüm (10 yıl / 3.650 gün, `--ai`, Release; makine yükü değişken):**
    - Tek iş parçacığı: ort. `3,072` → `1,481 ms`, p99 `12,964` → `5,163 ms` (AI: `2,387` → `0,769 ms`, **−%68 / ~3,1× hızlı**).
    - 16 iş parçacığı (ilk optimizasyon koşusu, boş makine): ort. `1,273` → `1,096 ms`, p99 `5,776` → `2,924 ms` (AI: `1,073` → `0,682 ms`). Önbellek sonrası 16 iş parçacıklı koşuda arka plan yükü nedeniyle ort. `1,442 ms` (AI `0,843 ms`, p99 `4,590 ms`) ölçüldü.
  - **Doğrulama:** 124/124 test geçti (0 uyarı), Godot derlemesi 0 uyarı / 0 hata, `--verify` ile tek ve 16 iş parçacığı birebir deterministik (`3.741` kabul, `0` red).
- **2026-12-20:** Ordu ve insan gücü uygulandı (§6.17). Kullanıcı birlikleri tümen ölçeğinde ve 5 türde istedi (öneri 3 türdü). Diğer üç konuda önerilen seçeneği seçti: donanım bütçeden ve büyük güçlerden gelir; birlikler cepheye atanır ve yol süresiyle varır; insan gücü hücrelerden gelir ve kayıplar nüfustan düşer.

  Cephe sistemi (§6.16) kaldı; gücünü artık cephedeki birlikler veriyor. 2027 ordusu ülkenin eski askerî ağırlığına ölçeklendi, böylece kriz ve savaş dengesi bozulmadı.

  Başlangıç asker sayısı için Dünya Bankası'nın IISS kaynaklı serisi (CC BY 4.0) kullanıldı. SIPRI harcama verisi, lisansı uygun olmadığı için kullanılmadı. Fabrikalar ve bina inşası sonraya kaldı.

  133 test geçiyor, simülasyon deterministik. Kullanıcının bilgisayarı genellikle oyun ya da render ile meşgul olduğundan süre ölçümleri gürültülü.
- **2026-12-20:** Kullanıcı oyunun şu an oynanabilir olmadığını söyledi: arayüz anlaşılmıyor, paneller üst üste biniyor, diplomasi AoH3'teki kadar basit değil, oyun Godot'nun küçük penceresinde açılıyor. Yeni mekanik bir süre durdu; arayüz dört adımda düzenlenecek:
  1. pencere ve ölçekleme;
  2. tek ana menülü ekran düzeni;
  3. ülkeye tıklayınca açılan AoH3 tarzı diplomasi menüsü;
  4. harita modları.

  İlk adım yapıldı:
  - oyun büyütülmüş pencerede açılıyor; F11 ve "Tam ekran" düğmesi tam ekrana geçiriyor;
  - arayüz pencereyle ölçekleniyor (taban 1600×900, `canvas_items`, `expand`);
  - politika paneli saatle haberler arasına sığıyor ve kaydırılıyor;
  - kökteki `Oyna.ps1` oyunu editörsüz başlatıyor.
- **2026-12-20:** Arayüz düzeninin ikinci adımı (§12.2) yapıldı:
  - üstte ülke özeti ve saat;
  - solda beş gruplu menü ve oyuncunun ülkesini gösteren tek ana panel;
  - sağda seçili il ve ülke; başka ülkelerin politikaları burada okunur;
  - ülke seçimi «Bu ülkeyle oyna» düğmesiyle yapılır;
  - politika, eylem ve veto tıklamaları artık seçili ile değil oyuncunun ülkesine gider.

  Sırada AoH3 tarzı diplomasi menüsü ve harita modları var.
- **2026-12-21:** Arayüzün üçüncü adımı (§12.3) yapıldı: AoH3 tarzı diplomasi. Başka bir ülkeye tıklayınca sağ panelin üstünde ilişki ve diplomasi adımlarının düğmeleri çıkıyor. Kurala takılan adım soluk görünür ve nedenini söyler; anlaşma teklifinde kabul ihtimali yazar. Kabul eşikleri sabite çevrildi (`LeaderBrain.AcceptTrust`, `PowerBrain.AcceptTrust`); davranış değişmedi, hash aynı. Sırada harita modları var.
- **2026-12-21:** Arayüzün dördüncü adımı (§12.4) yapıldı: harita modları. Siyasi, ilişkiler, anlaşmalar, savaş ve onay modları var; diplomatik modlar oyuncunun ülkesinin gözünden çizilir. Aşama 2'deki arayüz düzenlemesinin dört adımı tamamlandı.
- **2026-12-21:** Gündem ve karar pencereleri (§12.5) eklendi. Oyuncudan yanıt bekleyen her şey üst çubuktaki Gündem'de toplanıyor. Yeni madde oyunu duraklatıp yanıt düğmeli bir pencere açıyor; büyük olaylar için bir kerelik bilgi pencereleri var. Sırada ilk oyun rehberi var.
- **2026-12-21:** İlk oyun rehberi (§12.6) eklendi: dokuz adım, çoğu oyuncu söyleneni yapınca geçiyor. Metinler veri dosyasında; rehber bir kez kendiliğinden açılıyor, «Rehber» düğmesiyle yeniden açılıyor.
- **2026-12-21:** Kullanıcı savaşın sonuçsuz kaldığını söyledi ve AoH tarzı birlikler, barış masası ve arabuluculuk istedi. Bina sisteminden önce savaşa karar verildi, üç oturumda. İlk oturum (§6.16.1): tümenler ilde durur, komşu illere yürür, karşılaşınca her gün çarpışır, boş düşman ilini kuşatıp alır; yıpranan geri çekilir, yolu kesik olan dağılır. Genelkurmay tutuma göre sınırı tutar ve hedefe saldırır; oyuncu haritada sol tıkla seçip sağ tıkla gönderir. Eski haftalık cephe ilerlemesi yalnızca ordusuz dünyada kaldı. `DeployUnit` komutu yerini `MoveUnit`'e bıraktı.
- **2026-12-21:** Savaş yetkisi ve askerî operasyon eklendi (§6.16.2). Savaş ülkenin anayasal yolundan geçer: `institutions_2027.toml` her ülkede savaşı ve operasyonu kimin başlattığını ve gereken çoğunluğu tutar. Meclis yolunda bir haftalık oylama yapılır; reddedilirse lider itibar, onay ve ordu sadakati kaybeder. Kriz olmadan da savaş açılabilir; dünyanın tepkisi daha serttir. Askerî operasyon savaş ilanı değildir: çoğu ülkede hükümetin elindedir (Türkiye'de tezkere gerekir), ortak çağrılmaz, maliyeti ve tepkisi hafiftir, kazanan talebini ve tazminat alır ama il alamaz. Kullanıcı operasyona süre sınırı konmamasını seçti. Hükümet bloğu tam disiplinle oy verdiğinde hiçbir önerge düşmüyordu; bu yüzden sevilmeyen savaşta hükümet milletvekillerinin bir kısmı çizgiden ayrılıyor.
- **2026-12-21:** Kullanıcının savaş hata raporu üzerine test araçları kuruldu (§10.6): F9 hata raporu ve oyun kaydı, `--replay`, günlük kural denetçisi, rastgele oyuncu (`--fuzz`), denge ölçümü (`--balance`, `--warlab`) ve arayüz bağlantı taraması (`--linkscan`). Bunlarla bulunan hatalar düzeltildi (§6.16.1):
  - barışta yabancı toprakta kalan birlikler artık eve dönüyor;
  - yol düşman illerinden geçebiliyor;
  - toprağı kalmayan ülke birlik kuramıyor;
  - sağ paneldeki politika sekmesi salt okunur.

  Moral dengesi de değişti:
  - moral kaybı güç oranına daha dik bağlı;
  - kuşatanlar düşman toprağında da moral topluyor;
  - ilin yerel savunması yalnızca kuşatmada sayılıyor.

  Talep gönderme isteği barış masası oturumuna kaldı. Adalara çıkartma için deniz geçişleri öneriliyor ve kullanıcının kararını bekliyor.
- **2026-12-22:** Deniz geçişleri ve çıkarma eklendi (§6.16.3): boğazlar ve yakın adalar için elle yazılmış 21 geçiş. Tarama eski bir hata da buldu: iki savaş aynı ili üst üste alınca, ikinci barış ili savaşı çoktan bitmiş eski işgalciye geri veriyordu. Artık son barış ili asıl sahibine verir.
- **2026-12-22:** Barış masası eklendi (§6.16.4): şartlar madde madde ve iki yönlü, ek talepler, karşı teklif, barıştan sonra üç yıl savaş yasağı. AI savaştan elde edebileceğinden fazlasını beklemiyor; yeni başlayan savaşta bir süre direniyor.
- **2026-12-22:** Arabuluculuk eklendi (§6.16.5); üç oturumluk savaş planı bitti. Sırada bina sistemi ve savaş sanayii var.
- **2026-12-22:** Bina sistemi eklendi (§6.18). Kullanıcı il il kurulumu, ondan fazla türü (öneri altıydı), teknoloji ile üretimin ayrılmasını ve yatırımın iç siyaseti etkilemesini seçti. 12 tür var. Yıllık üretim artık savunma sanayii seviyesinden değil, işgal edilebilen silah fabrikalarından geliyor. Bütçenin 2027'de zaten karşıladığı inşaat (GSYH'nin %0,5'i) ayrı tutuldu, böylece AI ülkelerin bütçeleri kaymıyor. Rastgele oyuncu denemesi bir açık buldu: işgal edilen ildeki inşaat kapasiteden düşüyordu; düzeltildi. 162 test geçiyor, simülasyon deterministik.
- **2026-12-22:** Stil denemesi başladı (§12.7): baskı atlas, Soğuk Savaş brifingi ve gazete haritası aynı ekranda, oyunun içinde kuruldu. Seçim kullanıcıda; o zamana kadar varsayılan görünüm değişmedi.
- **2026-12-22:** Paneller yeniden tasarlandı (§12.8): koyu levha, ikonlar, kartlar. Haritada bir ile tıklamak bilgisini artık her zaman açıyor; o ülkeyle yapılabilecek her şey sağ paneldeki Diplomasi sekmesinde, ana paneldeki Diplomasi de haritayı izliyor (§12.3). Stil seçimi bekliyor: kullanıcı brifinge yakın, arkadaşlarına soracak.
- **2026-12-22:** Panel eleştirisi uygulandı (§12.8): kâğıt panelli `dosya` stili ayrı seçenek olarak eklendi (koyu `brifing` duruyor), gölge yerine ince çerçeve ve dosya kulakçığı, kişilik ve rejimde rozet, sağda dar sekme şeridi, haritadaki adlar panellerden kaçıyor. Haberler kutusu bilerek değiştirilmedi: kullanıcının onun için ayrı bir fikri var.
- **2026-12-22:** `karargah` stili eklendi (§12.7), kullanıcının isteğiyle: brifing ile Gemini denemesinin düğmeleri, yazı tipleri ve bayrakları birleşti. Diğer stiller karşılaştırma için duruyor.
- **2026-12-22:** Harita yenilendi (§12.9): kabartma, nehirler, göller, şehirler, Türkçe il adları, kıvrılan ülke adları, askerî işaretli birlikler. Kullanıcı arayüzün yapay durduğunu söyledi; dört adımlık sıra kararlaştırıldı, bu ilki.
- **2026-12-22:** Haritaya deniz tabanı kabartması, derinlik ve ışık eklendi, brifing ailesinin ülke renkleri ayrıştırıldı (§12.9). Kullanıcı kabartmayı beğendi; sırada panellerin yapaylığı var.
- **2026-12-22:** Kıyı ve sınırlar basamaksız ve eşit kalınlıkta çiziliyor; oyuncunun ülkesindeki kırmızı çerçeve kaldırıldı, yerine çok hafif bir kontür geldi (§12.9).
- **2026-12-22:** Panellerdeki işlevsiz süsler silindi (§12.8), Diplomasi ekranı iki ülkenin karşı karşıya durduğu kendi düzeniyle yeniden kuruldu (§12.10). Bilinen kusurlar `docs/BILINEN_HATALAR.md` dosyasında tutuluyor.
- **2026-12-22:** Ordu ekranı kendi düzeniyle kuruldu (§12.11). Haberler'in dönerek gelen bir gazeteye dönüşmesi, birlik ve bina görselleri ve bütün dünyaya genişleme sonraki işler olarak not edildi (§14).
- **2026-12-22:** Devlet ekranı kendi düzeniyle kuruldu (§12.12): yarım daire meclis, oylama tahmini, elitlerin sadakatiyle ödün, metni hep görünen sesleniş. Politika seviyeleri her menüde tek anahtar gibi duruyor.
- **2026-12-22:** Ekonomi ekranı kuruldu (§12.13): zaman içinde çizgiler, nedenleriyle bütçe, büyüme ve fiyat hesapları, bina tablosu.
- **2026-12-22:** Haritadaki kırmızı protesto noktaları değiştirilecek (§14); yerine ne geleceği açık.
- **2026-12-22:** Toplum ekranı kuruldu (§12.14): bütün kesimler yan yana, seçilen kesimin nedenleri, oyu ve istekleri.
- **2026-12-22:** Sağ panel yeniden düzenlendi (§12.15): kendi ülkemizde yalnızca soldaki ekranlarda olmayan sekmeler, kişilik ve görüşler iki uç arasında, il ülke ortalamasıyla karşılaştırılır.
- **2026-12-22:** Kırmızı protesto noktaları kalktı; protesto olan ilde, kalabalığa göre bir ile üç pankart durur (§6.11).
- **2026-12-22:** Savaşlar ve Barış masası yeniden düzenlendi (§12.16): taraflar karşı karşıya, teklif metin olarak ve kabul çizgisiyle.
- **2026-12-22:** Krizler yeniden düzenlendi (§12.17): iki taraf karşı karşıya, tırmanma merdiveni geri adımın bedelleriyle.
- **2026-12-22:** Arabuluculuk yeniden düzenlendi (§12.18); ekranların yeniden düzenlenmesi bitti. Sırada gerçek malzeme (görseller, ikonlar).
- **2026-12-22:** Birlik ve bina görselleri kamu malı fotoğraflardan, "dosya fotoğrafı" üslubunda yapıldı (§12.19). Hazır paketler elendi: biri AI ile üretilmiş, diğerleri döneme ya da konuya uymuyor. Küçük ikonların doldurulması ayrı iş.
- **2026-12-22:** Çizgi ikonlar dolu, damga gibi biçimlerle yeniden çizildi (§12.8); ince çizgili ikonlar web sitesi havası veriyordu.
- **2026-12-22:** Mecliste hükümet bloğu, muhalefetin tekliflerinde güç odaklarının öfkesini de sayıyor (§6.13). Başlangıçta muhalefetin istediği 63 değişiklikten geçebilenler 8'den 2'ye indi. Meclis kartı kimin evet, kimin hayır diyeceğini yazıyor.
- **2026-12-22:** Haberler kutusu kalktı, yerine haftalık gazete geldi (§12.20). Kullanıcı üç taslaktan ciddi gazeteyi, büyük olaylarda dev manşetli özel baskıyı seçti.
- **2026-12-22:** Kayıt ve yükleme eklendi (§10.7): kayıt penceresi (F6), hızlı kayıt (F5), otomatik kayıt. Durum olduğu gibi yazılır; baştan oynatma uzun oyunlarda yavaş ve kod değişince kırılgan olurdu. Arkadaşlarla denemeye giden yol: ana menü ve oyun sonu, sonra Godot'suz paket.
- **2026-12-22:** Ana menü ve oyunun sonu eklendi (§12.21, §12.22). İki mod ilk kez ayrıldı: Lider Modunda iktidarı kaybetmek oyunu bitirir, Devlet Modunda bitirmez. Biten oyun Devlet Modunda sürdürülebilir. Menünün arka planı görsel değil, haritanın kendisi.
- **2026-12-23:** Oyun bütün dünyaya genişledi (§9.4). Kullanıcı bütün ülkelerin baştan oynanabilir olmasını, verinin kademeli ayrıntılanmasını seçti. ABD, Rusya ve Çin gerçek ülke oldu, AB örgüt kaldı.
- **2026-12-23:** Deniz 457 bölgeye ayrıldı ve savaş açmak için mesafe şartı kalktı (§6.16.6). Birlikler denizden bölge bölge geçer ve orada savunmasızdır. Donanma ayrı adım.
- **2026-12-23:** Ukrayna'da ve Sudan'da süren savaşlar başlangıçta savaş olarak değil, işgal payı olarak yer alıyor (TARTISMALI_BOLGELER §7).
- **2026-12-23:** Dünyanın geri kalanında büyük iller artık bölünmüyor. Kullanıcı ikiye bölünmüş ABD eyaletlerinin bozuk durduğunu söyledi, sonra bütün ülkelerdeki uydurma bölünmelerin kalkmasını istedi (23 ülkede 93 il ve ABD). Bedeli: Yakutistan, Batı Avustralya, Nunavut gibi iller tek ve dev; oralarda ordu hareketi kaba. Orta Doğu'da daha önce elle bölünen iller (§9.3) duruyor.
- **2026-12-23:** Arkadaşlarla deneme için Windows paketi hazırlandı (§10.8). Godot ve .NET paketin içinde gelir. Künye ekranı ve ana menüden görünüm seçimi eklendi (§12.23): arkadaşlar stilleri aynı oyunda karşılaştırabilsin diye. Varsayılan stil `karargah` oldu; kesin seçim denemeden sonra.
- **2026-12-23:** On bir büyük ülke elle yazıldı (§9.5): ABD, Rusya, Çin, İngiltere, Almanya, Fransa, İtalya, İspanya, Hindistan, Japonya, Brezilya. Kullanıcı "büyük ülkeleri yaz" dedi, sıra ABD ile başladı. Meclisler artık gerçek sandalye dağılımıyla başlayabiliyor ve hükümet azınlıkta olabiliyor.
- **2026-12-23:** Onayın her ülkede yükselmesi düzeltildi (§6.7). Önce nedenler ölçüldü, sonra iki kural kondu: halk politikalara alışır, uzun süren iktidar yıpranır. Daha ağır bütçe bedeli seçilmedi, çünkü ölçümde artış ekonomiden değil, politikaların biriken etkisinden geliyordu. Liderin gününü tutan yeni alan yüzünden kayıt sürümü 2 oldu; eski kayıtlar açılmaz.
- **2026-12-23:** Oyun içinde yeni toprak talebi açılabiliyor (§6.15.1). Kullanıcı toprak ele geçirmenin hâlâ olmadığını fark etti ve talep açılmasını onayladı. Ayrı bir fetih mekaniği yerine var olan kriz, savaş ve barış masası yolu kullanıldı; bedel gerekçeye göre değişir. Operasyon toprak almaz kuralı korundu. Kayıt sürümü 3 oldu; eski kayıtlar açılmaz.
- **2026-12-23:** Savaş tazminatı, alanın kendi ekonomisinin yılda %3'üyle sınırlandı (§6.16.4). Büyük bir ülkenin yüzdesi küçücük bir ülkenin ekonomisinin yüz katını aşabiliyor ve onu çökertiyordu; ödeyen de yalnızca alınanı öder.
- **2026-12-23:** Ekonomi uzun vadede kararlı hâle getirildi (§6.9.1). Kullanıcı birkaç yüzyıllık koşu istedi, koşu borç sarmalını, sınırsız yaptırımları ve yavaşlamayan büyümeyi gösterdi; önce ekonominin düzeltilmesini, ardından kuşakları seçti. Kemer sıkma ve temerrüt yeni bir düğme değil, borcun kendiliğinden gelen sonucu. Kayıt sürümü 4 oldu; eski kayıtlar açılmaz.
- **2026-12-23:** Kuşaklar eklendi (§6.19). Fikir kullanıcının: kuşak farkları hem renk katsın hem diplomasinin donmasını önlesin. Kararlar: nüfus sayıları bu adımda sabit, yalnızca görüşler el değiştirir; liderler ölür ve kural oyuncuya da uygulanır; anlaşmalar on yılda bir yenilenir. Kayıt sürümü 5 oldu; eski kayıtlar açılmaz.
- **2026-12-23:** Meclisteki bir savaş önergesi beklerken kriz kendiliğinden kapanmaz (§6.16.2). Önceden ültimatomdan sonraki 30 günlük karar süresi oylamadan önce doluyor, AI liderlerin meclise giden savaş kararlarının hepsi boşa düşüyor ve geri adım sayılıyordu. `--century` artık krizlerin türünü, çıktığı basamağı, süre dolunca liderin tarttığı değerleri, önergelerin ve savaşların sonunu da yazar (`PaxMind.Runner/CrisisCount.cs`).
- **2026-12-23:** Krizde ve barışta verilen anlaşma ve yaptırım sözleri de politika gibi bağlayıcı oldu (§6.15); AI uzaklığı, eski savaşı ve yaptırımın gerçek etkisini tartıyor. Üç dünyada 100 yılda 15, 6 ve 15 savaş; komşu olmayanlar arasında savaş yok. Kayıt sürümü 6.
- **2026-12-23:** Fare tekerleği: çentik başına 1,28 kat (en uzaktan en yakına 35 yerine 20 çentik), görüntü yumuşak geçer, hassas tekerleklerin ara adımları hesaba katılır. Kaydırılacak içeriği olan listenin üstünde tekerlek yalnızca listeyi kaydırır; sonuna gelince harita oynamaz (`Chrome.KeepWheel`). Denetim aracı `--wheelscan`.
- **2026-12-23:** Bütün ülkelere kamu malı, doğru bayraklar geldi (§12.24); eski sade çizimler kaldırıldı.
- **2026-12-24:** Ulusal hedefler ve dönem sınırı eklendi (§5.3, §12.25). Kullanıcının kararları: dönemi oyuncu seçer (10, 25 yıl, sınırsız); ülkeye göre önerilenlerden üç hedef seçilir ve değişmez; hedefler yalnızca değerlendirmeye yarar, bonus yok; sonuç hedeflerle birlikte dünyayla kıyas verir.
- **2026-12-24:** Yerleşik enflasyon eklendi (§6.9.2): merkez bankası bağımsızlığı ve uzun süren bütçe disiplini enflasyonu kalıcı olarak indirir, tersi yükseltir, inerken büyüme yavaşlar. Yeni politika eklenmedi, var olan ikisi anlam kazandı (kural 6). Kayıt sürümü 7; eski kayıtlar açılmaz.
- **2026-12-24:** Yerleşik işsizlik eklendi (§6.9.3): eğitim harcaması ve çalışma hayatı politikaları işsizliğin döndüğü değeri yıllar içinde kaydırır. Yeni politika yok. Kayıt sürümü 8.
- **2026-12-24:** Yüksek asgari ücretin bütçe bedeli ve siyasi karşıtı var (§6.9.3). Aynı yöne gidilen öteki politikalar `BILINEN_HATALAR.md` dosyasında.
- **2026-12-24:** İş dünyasının sadakati yatırımı ve büyümeyi etkiler; kurumlar ve servet vergisi yeniden dengelendi (§6.9.4).
