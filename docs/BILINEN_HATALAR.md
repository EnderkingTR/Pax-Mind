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

## Metin

- [ ] **Bazı savaş metinlerinde il adları Türkçe değil.** Çekirdeğin yazdığı "Cephede ilerleme: …" gibi metinler kaynak adı kullanıyor (`Conflict/Wars.cs`).
- [ ] **Türkçe il adları taslak.** Arapça, Farsça ve Balkan adları gözden geçirilmeli (`province_names_tr.json`).

## Arayüz

- [ ] **Sekiz ülkenin bayrağı yok** (SAU, IRQ, SNA, ALB, CYP, KOS, MNE, MDA); yerine harita rengi görünüyor. Doğru ve serbest lisanslı bir set gerekiyor.
- [ ] **İlişkinin nedenleri toplamı vermiyor.** Diplomasi ekranı yalnızca sonradan olanları listeliyor; başlangıçtaki ilişki ayrı satır olarak yok.
- [ ] **P kısayolu** elle denenmedi.
- [ ] **Yazı tipi klasöründe eksik ve fazlalık.** OFL lisans metinleri yok; IBMPlexSans ve Spectral dosyaları kullanılmıyor.
- [ ] **Küçük pencerede denenmedi.** `project.godot` pencereyi büyütülmüş açtığı için `--resolution` ve `--windowed` etkisiz; önce bunu aşan bir seçenek gerekiyor.

## Simülasyon

- [ ] **Bir teklife bütün meclis evet diyor görünüyor (incelenmedi).** Türkiye, 21 Ocak 2027: Kürt siyasi hareketinin "Savunma harcaması: Düşük" teklifinde "Bugün oylansa evet" 600/600. Blokların hepsinin desteklemesi beklenmez. *Bakılacak yer:* `Politics/Legislature.cs` oy hesabı ve bu göstergenin nasıl dolduğu.

## Düzelenler

- 2026-12-22: Meclis görünümünde uzun blok adları kesiliyordu (TASARIM.md §12.12).
- 2026-12-22: Kıyı ve sınırlar yakında basamaklıydı; oyuncunun kırmızı çerçevesi bir kalın bir inceydi (TASARIM.md §12.9).

## Sistemlerin bilinen eksikleri

Bunlar TASARIM.md'de ilgili sistemin yanında ve "Açık Sorular"da duruyor: harita §9.3, savaş ve barış §6.16, ordu §6.17, binalar §6.18.
