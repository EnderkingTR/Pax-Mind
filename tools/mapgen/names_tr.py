"""Turkish province names for the whole world (TASARIM.md §9.4).

Reads the drafts build.py takes from Natural Earth (out/names_tr_draft.json), drops the words for
"province" and the like, translates the compass where Natural Earth left it in English, and writes
game/assets/text/province_names_draft_tr.json. Names written by hand in province_names_tr.json win.
"""
import json
import re
from collections import Counter
from pathlib import Path

HERE = Path(__file__).parent
TEXT = HERE.parents[1] / "game" / "assets" / "text"
SUFFIX = re.compile(
    r"(?:\s+(?:Özerk|İdari|Zhuang|Huizu|Uygur))*\s+(?:Özerk Cumhuriyeti|Bölgesi|bölgesi|ili|İli|İlçesi|Vilayeti|vilayeti|Eyaleti|eyaleti|Oblastı|oblastı|Departmanı|departmanı|Voyvodalığı|"
    r"Prefecture|Prefektörlüğü|Province|Region|District|Zone|Zon|Krayı|Voblastı|Belediyesi|Okrugu|Rayonu|Bölümü|Governorate|Kontluğu|kontluğu)$")
COMPASS = {
    "Northern": "Kuzey", "North": "Kuzey", "Southern": "Güney", "South": "Güney", "Eastern": "Doğu", "East": "Doğu",
    "Western": "Batı", "West": "Batı", "Central": "Orta", "Upper": "Yukarı", "Lower": "Aşağı",
    "North-Eastern": "Kuzeydoğu", "Northeast": "Kuzeydoğu", "Northwest": "Kuzeybatı", "Southeast": "Güneydoğu", "Southwest": "Güneybatı",
}
ENGLISH = {"USA", "CAN", "AUS", "GBR", "IRL", "NZL"}  # there the English word is the name itself
ALONE = set(COMPASS.values()) | {"Merkez", "Merkezî", "Kıyı", "Başkent", "Federal", "Yaylalar", "Göller"}
FIXES = {"DZA:Naâma": "Naama", "NGA:Federal Capital Territory": "Abuja", "FIN:Tavastia Proper": "Tavastiya", "FIN:Ostrobothnia": "Ostrobotniya"}


def clean(key: str, name: str) -> str:
    name = re.sub(r"\s*\(.*\)$", "", name.strip())
    short = SUFFIX.sub("", name)
    if short in ALONE:
        return name
    first, _, rest = short.partition(" ")
    if key[:3] not in ENGLISH and first in COMPASS and rest:
        short = f"{COMPASS[first]} {rest}"
    return short


def main() -> None:
    drafts = json.loads((HERE / "out" / "names_tr_draft.json").read_text(encoding="utf-8"))
    hand = json.loads((TEXT / "province_names_tr.json").read_text(encoding="utf-8"))
    out = {k: FIXES.get(k) or clean(k, v) for k, v in drafts.items() if k not in hand}
    # two provinces of one country may end up the same (Moskova the city and the oblast): those keep the long form
    seen = Counter((k[:3], v) for k, v in out.items())
    out = {k: drafts[k] if seen[k[:3], v] > 1 else v for k, v in sorted(out.items())}
    (TEXT / "province_names_draft_tr.json").write_text(json.dumps(out, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"{len(out)} names, {len(hand) - 1} by hand")


if __name__ == "__main__":
    main()
