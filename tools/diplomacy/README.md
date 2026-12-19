# Diplomasi verisi

Ülkeler ve büyük güçler arasındaki başlangıç ilişkileri (TASARIM.md §6.14). Her şey `diplomacy_2027.toml` dosyasına elle yazılır; `build.py` denetler ve `game/assets/diplomacy/diplomacy.json` dosyasını üretir.

```
../mapgen/.venv/Scripts/python.exe build.py
```

Harita (`tools/mapgen`) ve toplum verisinden (`tools/society`) sonra çalıştırılır: aktörleri haritadan, kimlik grubu anahtarlarını toplum verisinden denetler.

## Dosyanın bölümleri

- `[defaults]`: yazılmamış çiftlerin bakışı ve güveni, aynı bölgeden olmanın artısı, ideoloji uzaklığının ağırlığı.
- `[regions]`: bölgeler (Balkanlar, Doğu Akdeniz, Körfez). Aynı bölgeden ülkeler birbirine biraz daha yakın başlar ve birbirini önemser.
- `[powers.TAG]`: büyük güçler. GSYİH, askerî güç, irade (dışarıyla ilgilenme isteği), yıllık yardım bütçesi, ideoloji ve ülke başına çıkar ağırlığı.
- `[strength]`: haritadaki ülkelerin askerî gücü, 0–1. Şimdilik yalnızca dış itibarı ağırlıklandırır.
- `[eu]`: üyeler, adaylar ve veto eşiği.
- `[relations]`: `"A-B"` iki yönlü, `"A>B"` tek yönlü satır; `{ opinion, trust }`. Tek yönlü satır iki yönlüyü ezer. Aynı çift iki kez yazılırsa derleme hata verir.
- `[start]`: 1 Ocak 2027'de yürürlükteki anlaşmalar (`treaties`), yardımlar (`aid`, yıllık milyar $) ve yaptırımlar (`sanctions`). Bunlar başlangıç durumudur; ekonomi verisi onları zaten içerir, etkiler bunlardan farka göre hesaplanır.
- `[public.TAG]`: halkın yabancı aktörlere bakışı. Ülke geneli için `ACTOR = değer`, bir kimlik grubu için alt tablo `[public.TAG.grup]`.

Tüm değerler taslaktır; gözden geçirilmeli. Yaşayan liderler yazılmaz, ilişkiler ülkeler arasıdır.
