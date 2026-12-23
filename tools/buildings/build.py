"""Builds game/assets/buildings/buildings.json from buildings_2027.toml (TASARIM.md §6.18).

Usage (from tools/buildings):  ../mapgen/.venv/Scripts/python.exe build.py
Run the map, society, economy and diplomacy pipelines first. Checks the building types, places
what stood in 2027 and finds the provinces with a coast. Prints each country's start to check by eye.
"""
import json
import struct
import sys
import tomllib
import zlib
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "mapgen"))
from world import Miller  # noqa: E402  (tools/mapgen: the map's projection)

HERE = Path(__file__).resolve().parent
ASSETS = HERE.parent.parent / "game" / "assets"
OUT = ASSETS / "buildings" / "buildings.json"

GROUPS = ("economy", "army", "people")
NEEDS = ("", "coast", "deposit")
NUMBERS = ("price_share", "price", "upkeep", "growth", "inflation", "revenue", "kit", "march", "sea",
           "refill", "siege", "defence", "approval")
AXES = {
    "age": ["18-29", "30-44", "45-64", "65+"],
    "education": ["low", "middle", "high"],
    "settlement": ["urban", "rural"],
}
MAX_LEVEL = 3


class BuildError(Exception):
    pass


def load(*parts: str) -> dict:
    return json.loads(ASSETS.joinpath(*parts).read_text(encoding="utf-8"))


def rest_of_world(provinces: dict, people: dict) -> tuple[dict, dict]:
    """Deposits and arms factories of the countries not written by hand (tools/world/deposits_2027.txt)."""
    raw = (ASSETS / "map" / "provinces.idmap").read_bytes()
    _, w, h, _ = struct.unpack("<4I", raw[4:20])
    ids = np.frombuffer(zlib.decompress(raw[20:]), dtype="<u2").reshape(h, w)
    meta = load("map", "provinces.json")["meta"]
    a, _, x0, _, e, y0 = meta["transform"]
    proj = Miller(tomllib.loads((HERE.parent / "mapgen" / "scenario_2027.toml").read_text(encoding="utf-8"))["map"]["lon_0"])
    by_id = {p["id"]: k for k, p in provinces.items()}
    deposits, arms = {}, {}
    for line in (HERE.parent / "world" / "deposits_2027.txt").read_text(encoding="utf-8").splitlines():
        if not line.strip() or line.startswith("#"):
            continue
        f = line.split()
        if f[0] == "arms":
            for tag, n in zip(f[1::2], map(int, f[2::2])):
                own = sorted((k for k, p in provinces.items() if p["owner"] == tag), key=lambda k: -sum(people.get(provinces[k]["id"], (0, 0))))
                for k in own:  # three in each of the biggest, until they run out
                    arms[k] = min(MAX_LEVEL, n)
                    n -= arms[k]
                    if n <= 0:
                        break
            continue
        tag, lon, lat, level, most, size = f[0], *map(float, f[1:6])
        x, y = proj.xy(lon, lat)
        cx, cy = int((x - x0) / a), int((y - y0) / e)
        for r in range(0, 40, 2):
            box = ids[cy - r:cy + r + 1, cx - r:cx + r + 1]
            own = [by_id[i] for i in np.unique(box) if by_id.get(i, "").startswith(tag + ":")]
            if own:
                break
        else:
            raise BuildError(f"deposits_2027.txt: nothing of {tag} near {lon}, {lat}")
        if own[0] in deposits:
            raise BuildError(f"deposits_2027.txt: two deposits in {own[0]}")
        deposits[own[0]] = [int(level), int(most), size]
    return deposits, arms


def mask(axis: str, names: list[str] | None, where: str) -> int:
    if names is None:
        return 255
    unknown = set(names) - set(AXES[axis])
    if unknown or not names:
        raise BuildError(f"{where}: unknown {axis} {sorted(unknown)}")
    return sum(1 << AXES[axis].index(n) for n in names)


def check_types(cfg: dict) -> list[dict]:
    out = []
    for key, t in cfg.items():
        extra = set(t) - set(NUMBERS) - {"name_tr", "group", "days", "needs", "jobs", "airlift", "who"}
        if extra:
            raise BuildError(f"types.{key}: unknown keys {sorted(extra)}")
        if t.get("group") not in GROUPS or t.get("needs", "") not in NEEDS or not t.get("name_tr"):
            raise BuildError(f"types.{key}: bad name_tr, group or needs")
        if ("price" in t) == ("price_share" in t) or t.get("price", t.get("price_share")) <= 0:
            raise BuildError(f"types.{key}: give either price or price_share, above 0")
        if not isinstance(t.get("days"), int) or t["days"] <= 0:
            raise BuildError(f"types.{key}: days must be a whole number above 0")
        if t.get("march", 0) * MAX_LEVEL >= 1 or t.get("sea", 0) * MAX_LEVEL >= 1:
            raise BuildError(f"types.{key}: march and sea may not save all of the time")
        who = t.get("who", {})
        if set(who) - set(AXES):
            raise BuildError(f"types.{key}.who: unknown axis")
        out.append({
            "key": key, "name_tr": t["name_tr"], "group": t["group"], "days": t["days"],
            "needs": t.get("needs", ""), "jobs": t.get("jobs", False), "airlift": t.get("airlift", False),
            **{n: float(t.get(n, 0)) for n in NUMBERS},
            **{f"{a}_mask": mask(a, who.get(a), f"types.{key}.who") for a in AXES},
        })
    return out


def main() -> int:
    cfg = tomllib.loads((HERE / "buildings_2027.toml").read_text(encoding="utf-8"))
    types = check_types(cfg["types"])
    index = {t["key"]: i for i, t in enumerate(types)}
    provinces = {p["key"]: p for p in load("map", "provinces.json")["provinces"] if p["playable"]}
    gdp = {c["tag"]: c["gdp"] for c in load("economy", "economy.json")["countries"]}
    people = {}  # province id -> (urban, rural)
    total = {}
    for c in load("society", "society.json")["countries"]:
        for pid, urban, rural, *_ in c["provinces"]:
            people[pid] = (urban, rural)
        total[c["tag"]] = c["population"]
    capitals = set(load("diplomacy", "diplomacy.json")["crisis"]["war"]["capitals"].values())
    coastal_ids = {p for z in load("map", "provinces.json")["seas"] for p in z["coast"]}
    deposits, arms = rest_of_world(provinces, people)
    cfg["deposits"] = deposits | cfg["deposits"]
    cfg["start"]["arms"] = arms | cfg["start"]["arms"]

    start = cfg["start"]
    named = {k: v for k, v in start.items() if isinstance(v, dict) and k != "people"}
    for table, rows in [*named.items(), ("deposits", cfg["deposits"])]:
        if table != "deposits" and table not in index:
            raise BuildError(f"start.{table}: no such type")
        unknown = set(rows) - set(provinces)
        if unknown:
            raise BuildError(f"{table}: unknown provinces {sorted(unknown)}")
    if set(start["people"]) - set(index):
        raise BuildError("start.people: no such type")
    for key, (lv, most, size) in cfg["deposits"].items():
        if not (0 <= lv <= most <= 5 and most > 0 and size > 0):
            raise BuildError(f"deposits {key}: needs 0 <= level <= most <= 5 and size > 0")

    out, summary = [], {}
    for key, p in provinces.items():
        tag, pid = p["owner"], p["id"]
        urban, rural = people.get(pid, (0, 0))
        coastal = pid in coastal_ids
        income = gdp[tag] * 1e9 / total[tag]
        shift = 1 if income >= start["wealth"] else -1 if income < start["poor"] else 0
        levels = [0] * len(types)
        for t, steps in start["people"].items():
            crowd = (urban if t == "industry" else urban + rural) / 1e6
            lv = sum(crowd >= s for s in steps)
            levels[index[t]] = min(2, max(0, lv + shift)) if lv > 0 else 0
        if pid in capitals or key in capitals:
            levels[index["base"]] = 1
            levels[index["airport"]] = max(1, levels[index["airport"]])
        for t, rows in named.items():
            if key in rows:
                if not 0 <= rows[key] <= MAX_LEVEL:
                    raise BuildError(f"start.{t} {key}: level out of range")
                levels[index[t]] = max(levels[index[t]], rows[key])
        if not coastal:
            if key in named.get("port", {}):
                raise BuildError(f"start.port {key}: not on the coast")
            levels[index["port"]] = 0
        most, size = 0, 0.0
        if key in cfg["deposits"]:
            levels[index["mine"]], most, size = cfg["deposits"][key]
        out.append({"id": pid, "coast": coastal, "deposit": most, "deposit_size": size, "levels": levels})
        s = summary.setdefault(tag, [0] * len(types))
        for i, lv in enumerate(levels):
            s[i] += lv

    doc = {
        "meta": {"scenario": "2027", "source": "hand-written draft (tools/buildings/buildings_2027.toml); "
                 "starting levels of civil buildings by rule from population and GDP per person"},
        "max_level": MAX_LEVEL,
        "settings": {k: float(v) for k, v in cfg["settings"].items()},
        "types": types,
        "provinces": sorted(out, key=lambda x: x["id"]),
    }
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8", newline="\n")
    print("     " + " ".join(f"{t['key'][:6]:>6}" for t in types))
    for tag, s in sorted(summary.items()):
        print(f"{tag:4} " + " ".join(f"{v:6}" for v in s))
    print(f"{sum(p['coast'] for p in out)} coastal provinces, wrote {OUT}")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"error: {e}", file=sys.stderr)
        sys.exit(1)
