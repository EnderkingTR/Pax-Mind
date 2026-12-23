# Harita pipeline'ı

Natural Earth verisinden oyunun il haritasını üretir.

```powershell
cd tools/mapgen
.\.venv\Scripts\python.exe download.py   # ham veriyi indirir (bir kez)
.\.venv\Scripts\python.exe build.py      # haritayı üretir
.\.venv\Scripts\python.exe terrain.py    # kabartma, deniz tabanı, göl, nehir ve şehirler (build.py sonrası)
.\.venv\Scripts\python.exe names_tr.py   # taslak Türkçe il adları
```

Sonra kökten `tools/build_data.py`: haritaya bağlı bütün veriyi (toplum, ekonomi, siyaset, ordu, diplomasi, bina) doğru sırayla yeniden üretir.

- `world.py` elle yazılmayan ülkelerin illerini birleştirir ve böler; `seas.py` denizi bölgelere ayırır.
- **Girdi:** `data/raw/` (Natural Earth, git'e girmez) ve `scenario_2027.toml` (tüm elle verilen kararlar).
- **Çıktı:** `game/assets/map/` altında `provinces.idmap`, `seas.idmap`, `provinces.json`, `countries.json`. Hızlı bakış için `out/preview.png`.
- Sanal ortam yoksa: `python -m venv .venv` ve `.\.venv\Scripts\python.exe -m pip install -r requirements.txt`.

Toprak, işgal, güç merkezi veya il birleştirme gibi bir değişiklik gerektiğinde **kodu değil `scenario_2027.toml` dosyasını** düzenle, sonra `build.py`'yi yeniden çalıştır.

## İl kimliği haritası (`provinces.idmap`)

Dosya şu sırayla yazılır:
1. `PXID` sihirli kelimesi
2. `u32` sürüm, genişlik, yükseklik ve ham veri uzunluğu
3. zlib ile sıkıştırılmış, her piksel için bir `u16` il kimliği (küçük endian). `0` deniz demek.

Godot bu dosyayı bir RG8 dokusuna çevirir. Kırmızı kanal kimliğin alt baytını, yeşil kanal üst baytını taşır.

## Büyük illerin bölünmesi

60 bin km²'den büyük iller `scenario_2027.toml` dosyasındaki `[[split]]` bölümleriyle bölünüyor. Her parça bir merkezle, yani gerçek bir kasabanın `[boylam, enlem]` koordinatıyla tanımlanıyor.

- **İlçe verisi olan ülkelerde** (`data/raw/geoboundaries/` altında dosyası olanlar) her ilçe en yakın merkeze bütün olarak gidiyor. Böylece yeni sınırlar gerçek ilçe sınırları oluyor.
- **Diğer ülkelerde** il, merkezlerin ortasından geçen çizgilerle bölünüyor.

Bir parçayı değiştirmek ya da yeni parça eklemek için yalnızca merkez listesini düzenle.

## Kaynaklar ve lisanslar

| Veri | Kaynak | Lisans |
|---|---|---|
| Ülke, il, tartışmalı bölge sınırları; şehirler, nehirler, göller, kabartma, deniz tabanı ve derinlik | Natural Earth 10m | Kamu malı |
| Mısır, Yemen, Irak, Suriye ilçe sınırları | geoBoundaries gbOpen ADM2. Asıl kaynaklar: CAPMAS, OCHA, ilgili ülkelerin istatistik kurumları | CC BY 3.0 IGO, **atıf zorunlu** |
| Ürdün ilçe sınırları | geoBoundaries gbOpen ADM2 | Kamu malı |

- `download.py` yalnızca bu lisanslara izin veriyor. Bir kaynağın lisansı değişirse indirmeyi reddediyor.
- OpenStreetMap kaynaklı, paylaşımlı-aynı lisans şartlı veri bilerek kullanılmıyor.
- Atıf metni `provinces.json` dosyasının `meta.attribution` alanına yazılıyor. Oyundaki kaynaklar ekranında gösterilmeli.
