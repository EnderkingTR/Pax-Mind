# Harita pipeline'ı

Natural Earth verisinden oyunun il haritasını üretir.

```powershell
cd tools/mapgen
.\.venv\Scripts\python.exe download.py   # ham veriyi indirir (bir kez)
.\.venv\Scripts\python.exe build.py      # haritayı üretir
```

- **Girdi:** `data/raw/` (Natural Earth, git'e girmez) ve `scenario_2027.toml` (tüm elle verilen kararlar).
- **Çıktı:** `game/assets/map/` altında `provinces.idmap`, `provinces.json`, `countries.json`. Hızlı bakış için `out/preview.png`.
- Sanal ortam yoksa: `python -m venv .venv` ve `.\.venv\Scripts\python.exe -m pip install -r requirements.txt`.

Toprak, işgal, güç merkezi veya il birleştirme gibi bir değişiklik gerektiğinde **kodu değil `scenario_2027.toml` dosyasını** düzenle, sonra `build.py`'yi yeniden çalıştır.

## İl kimliği haritası (`provinces.idmap`)

Dosya şu sırayla yazılır:
1. `PXID` sihirli kelimesi
2. `u32` sürüm, genişlik, yükseklik ve ham veri uzunluğu
3. zlib ile sıkıştırılmış, her piksel için bir `u16` il kimliği (küçük endian). `0` deniz demek.

Godot bu dosyayı bir RG8 dokusuna çevirir. Kırmızı kanal kimliğin alt baytını, yeşil kanal üst baytını taşır.
