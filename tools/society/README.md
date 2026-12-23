# Toplum verisi pipeline'ı

Oynanabilir her ülkenin başlangıç toplumunu açık verilerden üretir: nüfus, yaş yapısı, eğitim, kent/kır dağılımı, il başına nüfus ve birkaç ekonomik gösterge. Tasarım: `docs/TASARIM.md` §6.1 ve §6.1.1.

Harita pipeline'ının sanal ortamını kullanır (`tools/mapgen/.venv`). Haritanın önce üretilmiş olması gerekir, çünkü il nüfusları `game/assets/map/provinces.idmap` üzerinden hesaplanır.

## Çalıştırma

`tools/society` içinde:

```
../mapgen/.venv/Scripts/python.exe download.py   # bir kez; ~400 MB indirir, data/raw/ altına
../mapgen/.venv/Scripts/python.exe build.py      # game/assets/society/society.json (~10 sn)
```

Harita yeniden üretilirse (il sınırları veya adları değişirse) `build.py` da yeniden çalıştırılmalı. `society_2027.toml` ve `identity_2027.toml` içindeki il adları haritadaki adlarla aynı olmalı; uymazsa betik hata verir.

## Ne nereden geliyor

| Veri | Kaynak | Lisans |
|---|---|---|
| Nüfus ve tek tek yaşlar (2027, orta senaryo), doğum, ölüm, göç | BM World Population Prospects 2024 | CC BY 3.0 IGO |
| Eğitim düzeyi (25+), kentli nüfus oranı, ekonomi, işsizlik, internet | Dünya Bankası WDI | CC BY 4.0 |
| Ülke içinde nüfusun nerede yaşadığı (1 km ızgara, 2020) | GHSL GHS-POP (AB JRC) | CC BY 4.0 |
| İran il nüfusları | İran İstatistik Merkezi, 2016 sayımı | Resmi istatistik; yalnızca toplam sayılar kullanılır |

Üç açık kaynak da atıf şartıyla ticari kullanıma izin veriyor. Atıf metinleri `society.json` içinde `meta.attribution` alanında. Oyundaki kaynaklar ekranına bunlar yazılacak.

İndirmeyle ilgili notlar:
- Dünya Bankası'nın JSON API'si 502 hatası veriyor ya da takılıyor. Bu yüzden her gösterge ayrı bir CSV dosyası olarak indiriliyor.
- GHSL'nin 2025 sürümü yerine 2020 sürümü kullanılıyor. 2025 bir tahmin ve resmi il rakamlarına daha uzak çıktı: Türkiye'de ortalama sapma 2025'te %14, 2020'de %9.

## Nasıl hesaplanıyor

1. **İl nüfusu.** GHSL ızgarasının her 1 km'lik hücresi, merkezinin düştüğü ile eklenir. Haritada denize düşen kıyı hücreleri en yakın kara iline gider; bu, nüfusun yaklaşık %2'sini etkiliyor. Ardından her ülkenin hücreleri, BM'nin 2027 toplamını tutacak şekilde ölçeklenir.
2. **Kalibrasyon.** Bazı ülkelerde ızgara resmi rakamlardan çok sapıyor. Örneğin İran'da Fars %70 fazla, Razavi Horasan %40 fazla çıkıyor. Bu ülkelerde il payları resmi nüfus sayımından alınır; ızgara yalnızca bir ilin kendi içindeki dağılımını belirler. Kalibre edilen illerin toplamı değişmez, sadece aralarındaki paylaşım değişir. Şu an yalnızca İran kalibre ediliyor.
3. **Elle düzeltme.** Tek tek bariz hatalı iller elle düzeltilir: Kına (Luksor'da hatalı bir yoğunluk kümesi var) ve Dihok. Düzeltilen ile verilen sayı aynen yazılır, ülkenin geri kalanı kalan nüfusu paylaşır. Her düzeltmenin kaynak notu olmak zorunda.
4. **Ülke nüfusu ve yaş yapısı.** BM verisinden gelir. Bir BM ülkesi oyunda birden çok ülkeye denk geliyorsa, nüfus GHSL payına göre bölünür. Bu ülkeler Kıbrıs ve KKTC, Moldova ve Transdinyester, Yemen ve Sana yönetimi.
5. **Kent ve kır.**
   - Kentli oranı her ülkenin kendi ulusal tanımından gelir (Dünya Bankası).
   - Kentli nüfusun nerede yaşadığını yoğunluk belirler. Çevresindeki 5×5 km'de en çok insan olan hücreler, ulusal oran dolana kadar kentsel sayılır.
   - GHSL'nin kendi kentleşme sınıfları denendi ve reddedildi. Mısır'ı %86 kentli sayıyor (ulusal tanım %43), çünkü Nil Deltası köyleri kasaba kadar yoğun.
6. **Eğitim.** Dünya Bankası yalnızca 25 yaş üstünün toplamını veriyor.
   - Bu toplam yaş gruplarına sabit bir eğimle dağıtılır; gençler daha eğitimli sayılır. Ardından her ülke için bir kaydırma çözülür, böylece 25+ ortalaması veriyle tutar.
   - Verisi olmayan ya da eski olan ülkelerde değerler elle yazılır, notuyla birlikte. Bu ülkeler Kosova, Katar, Umman ve Suriye.
7. **Hücreler.** Her yaş × eğitim grubuna sabit oranlarla bir kentli payı verilir: eğitimliler ve gençler daha kentli. Ülke toplamı ulusal oranı tutacak şekilde kaydırılır. Sonuç, yetişkin nüfusun 24 hücreye dağılımıdır. Kimlik grupları henüz yok; sonra elle eklenecek.

Varsayımların hepsi veri dosyalarında, gerekçeleriyle birlikte duruyor: nüfus ve eğitim `society_2027.toml`, kimlik grupları `identity_2027.toml`, görüşler `opinion_2027.toml` dosyasında. Kodda hiçbir sayı ayarlanmıyor.

## Çıktı (`game/assets/society/society.json`)

Her ülke için:

| Alan | İçerik |
|---|---|
| `population`, `adults`, `children` | Toplam nüfus, 18 yaş ve üstü, 0–17 yaş |
| `age` | Yetişkin sayısı: 18–29, 30–44, 45–64, 65+ |
| `education` | Her yaş grubu için düşük, orta ve yüksek eğitim payları |
| `education_source` | Eğitim verisinin kaynağı |
| `urban_share`, `urban_source` | Kentli nüfusun payı ve kaynağı |
| `opinion` | Hücre başına başlangıç görüşleri: `ideology` (her hücre için ekonomi, değerler, otorite; −1..1), `trust` ve `activism` (0..1), `media` (TV, sosyal medya, basın, çevre ağırlıkları), `demands` (ülkenin konularının ağırlıkları; konular `issues` içinde). `region_default` doluysa değerler bölge varsayılanıdır. Kaynak `opinion_2027.toml` |
| `identities`, `identity_source` | Kimlik grupları (anahtar, İngilizce ve Türkçe ad) ve kaynak notu. Grubu olmayan ülkede boş |
| `cells` | Yetişkinlerin hücrelere dağılımı, grup başına 24 hücre. Sıra: `kimlik * 24 + (yaş * 3 + eğitim) * 2 + yerleşim` |
| `provinces` | Her il için `[il kimliği, kentli nüfus, kırsal nüfus]`, gruplu ülkelerde ardından her grubun il içindeki payı |
| `province_source` | İl dağılımının kaynağı: ızgara, kalibrasyon, elle düzeltme |
| `demography` | BM göstergeleri: doğum, ölüm, göç, yaşam süresi, medyan yaş |
| `economy` | Dünya Bankası göstergeleri, değer ve yılıyla. Veri yoksa `null` |

## Bilinen sorunlar

- **İl nüfusları yer yer ±%10–25 sapıyor.** Bunun iki kaynağı var:
  - GHSL ızgarasının kendisi. Kalibre edilmeyen ülkelerdeki sapma örnekleri, Türkiye: Adana %17 eksik, Kocaeli %19 fazla.
  - Natural Earth il sınırları. Örneğin Bağdat'ın sınırı yalnızca şehri kapsıyor; banliyöleri komşu illere düşüyor.
  - Daha iyi kaynak WorldPop (CC BY 4.0). İl toplamlarını resmi sayımlara oturtarak hesaplıyor ve 2027 yılı için hazır veri sunuyor. Ama dosya sunucusu (data.worldpop.org) 2026-12-17'de bu ağdan bağlantıyı kesiyordu. Sunucuya erişilebilince ızgara kaynağı değiştirilmeli.
- **Eğitim illere göre değişmiyor.** Yalnızca kent/kır farkı var.
- **Görüş değerleri taslak ve elle.** Türkiye, İran, Mısır, Yunanistan, İsrail ve on bir büyük ülke (TASARIM.md §9.5) kendi değerlerine sahip; diğerleri bölge varsayılanında.
- **Kimlik grupları taslak.** `identity_2027.toml` dosyasında elle yazılı il paylarından geliyor. Bir grubun yaş ve eğitim dağılımı, aynı yerleşim türünde ülke ortalamasıyla aynı kabul ediliyor.
- **İsrail illeri biraz fazla çıkıyor.** İsrail'in BM nüfusu Doğu Kudüs ve Golan'ı da içeriyor ve bu nüfus İsrail'in kendi illerine dağıtılıyor.
