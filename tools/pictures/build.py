"""Makes the photographs of divisions and buildings (TASARIM.md §12.19).

Reads pictures_2027.toml, fetches each photograph once from Wikimedia Commons into data/raw, checks
that its page says public domain or CC0, cuts and evens it out, and writes grey pictures (JPEG named
.dat, so that Godot does not import them) and sources.json into game/assets/pictures.
"""
import json, re, sys, time, tomllib, urllib.parse, urllib.request
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter, ImageOps

HERE = Path(__file__).parent
RAW = HERE / "data" / "raw"
OUT = HERE.parents[1] / "game" / "assets" / "pictures"
API = "https://commons.wikimedia.org/w/api.php?"
HEADERS = {"User-Agent": "photo-pipeline/1.0 (script)"}
SIZE = (840, 336)
FREE = re.compile(r"public domain|cc0|pd", re.I)
sys.stdout.reconfigure(encoding="utf-8")


def fetch(url: str) -> bytes:
    with urllib.request.urlopen(urllib.request.Request(url, headers=HEADERS), timeout=60) as r:
        return r.read()


def look_up(titles: list[str]) -> dict:
    """What Commons says about the files, all in one request: without contact details only 10 a minute are allowed."""
    query = dict(action="query", format="json", prop="imageinfo", iiprop="url|extmetadata", iiurlwidth=1280, titles="|".join("File:" + t for t in titles))
    found = {}
    for page in json.loads(fetch(API + urllib.parse.urlencode(query)))["query"]["pages"].values():
        if "imageinfo" not in page:
            raise SystemExit(f"not on Commons: {page['title']}")
        info = page["imageinfo"][0]
        said = lambda field: re.sub(r"\s+", " ", re.sub("<[^>]*>", "", info["extmetadata"].get(field, {}).get("value", ""))).strip()
        found[page["title"][5:]] = dict(page=info["descriptionurl"], license=said("LicenseShortName"), artist=said("Artist"), credit=said("Credit"), url=info["thumburl"])
    return found


def prepare(photo: Image.Image, crop: list[float]) -> Image.Image:
    """Cuts the part named (left, top, right, bottom as shares) and evens out the tones."""
    w, h = photo.size
    part = photo.convert("L").crop((int(crop[0] * w), int(crop[1] * h), int(crop[2] * w), int(crop[3] * h)))
    part = ImageOps.autocontrast(ImageOps.fit(part, SIZE, Image.LANCZOS), cutoff=2)
    tone = np.asarray(part, float)
    around = np.asarray(part.filter(ImageFilter.GaussianBlur(50)), float)
    return Image.fromarray(np.clip(tone + (128 - around) * 0.35, 0, 255).astype("uint8"))


def main() -> None:
    pictures = tomllib.loads((HERE / "pictures_2027.toml").read_text(encoding="utf-8"))
    RAW.mkdir(parents=True, exist_ok=True)
    OUT.mkdir(parents=True, exist_ok=True)
    book = RAW / "sources.json"
    known = json.loads(book.read_text(encoding="utf-8")) if book.exists() else {}
    missing = sorted({p["title"] for p in pictures.values()} - known.keys())
    if missing:
        known |= look_up(missing)
        book.write_text(json.dumps(known, ensure_ascii=False, indent=1), encoding="utf-8")
    sources = {}
    for key, p in pictures.items():
        source = known[p["title"]]
        if not FREE.match(source["license"]):
            raise SystemExit(f"{key}: licence is {source['license']}, only public domain and CC0 are used")
        file = RAW / (re.sub(r"\W+", "_", p["title"]) + ".img")
        if not file.exists():
            file.write_bytes(fetch(source["url"]))
            time.sleep(1)
        prepare(Image.open(file), p.get("crop", [0, 0, 1, 1])).save(OUT / f"{key}.dat", "JPEG", quality=86)
        sources[key] = dict(title=p["title"]) | {k: source[k] for k in ("page", "license", "artist", "credit")}
        print(f"{key}: {source['license']}, {source['artist'][:60]}")
    (OUT / "sources.json").write_text(json.dumps(sources, ensure_ascii=False, indent=1), encoding="utf-8")


if __name__ == "__main__":
    main()
