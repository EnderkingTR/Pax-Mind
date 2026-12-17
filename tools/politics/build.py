"""Checks politics_2027.toml and writes game/assets/politics/politics.json (TASARIM.md §6.6).

Hand-written data only; no downloads. Run after the society data is built, because identity
group keys are checked against game/assets/society/society.json.
"""
import json
import sys
import tomllib
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "game" / "assets" / "politics" / "politics.json"
COUNTRIES = ROOT / "game" / "assets" / "map" / "countries.json"
SOCIETY = ROOT / "game" / "assets" / "society" / "society.json"

REGIME = ("elections", "press", "courts", "coalition")
ELITES = ("army", "security", "business", "clergy", "party", "tribes", "unions")
ROLES = ("government", "opposition")


class BuildError(Exception):
    pass


def unit(where: str, v, lo: float = 0.0, hi: float = 1.0) -> float:
    if not isinstance(v, (int, float)) or not lo <= v <= hi:
        raise BuildError(f"{where}: {v!r} is not a number in {lo}..{hi}")
    return float(v)


def ideology(where: str, v) -> list[float]:
    if not isinstance(v, list) or len(v) != 3:
        raise BuildError(f"{where}: ideology needs [economy, values, authority]")
    return [unit(f"{where}[{i}]", x, -1, 1) for i, x in enumerate(v)]


def country(tag: str, c: dict, name_sets: dict, identities: list[str]) -> dict:
    known = {"source", "title", "monarch", "regime", "elites", "leader", "names", "female", "blocs"}
    if set(c) - known:
        raise BuildError(f"{tag}: unknown fields {sorted(set(c) - known)}")
    for f in ("source", "title", "regime", "elites", "leader", "names"):
        if f not in c:
            raise BuildError(f"{tag}: missing {f}")

    if set(c["regime"]) != set(REGIME):
        raise BuildError(f"{tag}: regime needs exactly {REGIME}")
    regime = {k: unit(f"{tag}.regime.{k}", c["regime"][k]) for k in REGIME}

    if set(c["elites"]) - set(ELITES):
        raise BuildError(f"{tag}: unknown elites {sorted(set(c['elites']) - set(ELITES))}")
    elites = {}
    for k, pl in c["elites"].items():
        if not isinstance(pl, list) or len(pl) != 2:
            raise BuildError(f"{tag}.elites.{k}: needs [power, loyalty]")
        elites[k] = {"power": unit(f"{tag}.elites.{k} power", pl[0]), "loyalty": unit(f"{tag}.elites.{k} loyalty", pl[1])}
    if not elites:
        raise BuildError(f"{tag}: no elites")

    leader = c["leader"]
    lo, hi = leader["age"]
    if not 25 <= lo <= hi <= 95:
        raise BuildError(f"{tag}: leader age range {lo}..{hi}")
    origin = leader.get("origin")
    if origin is not None and origin not in identities:
        raise BuildError(f"{tag}: leader origin '{origin}' is not one of its identity groups {identities}")

    if c["names"] not in name_sets:
        raise BuildError(f"{tag}: unknown name set '{c['names']}'")

    blocs = []
    for b in c.get("blocs", []):
        where = f"{tag}.blocs.{b.get('key')}"
        if b.get("role") not in ROLES:
            raise BuildError(f"{where}: role must be one of {ROLES}")
        bad = set(b.get("appeal", [])) - set(identities)
        if bad:
            raise BuildError(f"{where}: appeal to unknown identity groups {sorted(bad)}")
        blocs.append({"key": b["key"], "name": b["name"], "name_tr": b["name_tr"], "role": b["role"],
                      "ideology": ideology(where, b["ideology"]), "appeal": b.get("appeal", [])})
    if blocs:
        if [b["role"] for b in blocs].count("government") != 1:
            raise BuildError(f"{tag}: blocs need exactly one government bloc")
        if len({b["key"] for b in blocs}) != len(blocs):
            raise BuildError(f"{tag}: bloc keys repeat")

    return {
        "tag": tag,
        "source": c["source"],
        "title": c["title"]["name"],
        "title_tr": c["title"]["name_tr"],
        "monarch": bool(c.get("monarch", False)),
        "regime": regime,
        "elites": elites,
        "leader": {"ideology": ideology(f"{tag}.leader", leader["ideology"]), "age": [lo, hi], "origin": origin},
        "names": c["names"],
        "female": unit(f"{tag}.female", c.get("female", 0.0)),
        "blocs": blocs,
    }


def main() -> int:
    cfg = tomllib.loads((HERE / "politics_2027.toml").read_text(encoding="utf-8"))
    name_sets = cfg.pop("names")
    for key, s in name_sets.items():
        for part in ("male", "last"):
            if not s.get(part):
                raise BuildError(f"names.{key}: empty {part}")

    playable = [c["tag"] for c in json.loads(COUNTRIES.read_text(encoding="utf-8"))["countries"] if c["playable"]]
    society = {c["tag"]: [i["key"] for i in c["identities"]]
               for c in json.loads(SOCIETY.read_text(encoding="utf-8"))["countries"]}
    unknown = set(cfg) - set(playable)
    missing = set(playable) - set(cfg)
    if unknown or missing:
        raise BuildError(f"countries: unknown {sorted(unknown)}, missing {sorted(missing)}")

    out = [country(tag, cfg[tag], name_sets, society.get(tag, [])) for tag in playable]
    used = {c["names"] for c in out}
    doc = {
        "meta": {
            "scenario": "2027",
            "regime": "0..1: " + ", ".join(REGIME),
            "elites": list(ELITES),
        },
        "names": {k: {"male": v["male"], "female": v.get("female", []), "last": v["last"]}
                  for k, v in name_sets.items() if k in used},
        "countries": out,
    }
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, indent=1), encoding="utf-8")

    print(f"{'tag':4} {'elec':>4} {'pres':>4} {'cour':>4} {'coal':>4}  strongest elites                  blocs")
    for c in out:
        r = c["regime"]
        top = sorted(c["elites"].items(), key=lambda kv: -kv[1]["power"])[:3]
        print(f"{c['tag']:4} {r['elections']:4.2f} {r['press']:4.2f} {r['courts']:4.2f} {r['coalition']:4.2f}  "
              f"{', '.join(f'{k} {v['power']:.2f}' for k, v in top):34} {len(c['blocs'])}")
    print(f"wrote {OUT.relative_to(ROOT)}: {len(out)} countries, {len(doc['names'])} name sets")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"BUILD ERROR: {e}", file=sys.stderr)
        sys.exit(1)
