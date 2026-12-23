"""Builds game/assets/military/military.json from World Bank data and military_2027.toml (TASARIM.md §6.17).

Usage (from tools/military):  ../mapgen/.venv/Scripts/python.exe build.py
Run download.py first, and the map and politics pipelines before. Prints each country's
starting army to check by eye.
"""
import json
import math
import sys
import tomllib
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "world"))
import world  # noqa: E402  (tools/world: drafts for countries not written by hand)

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "game" / "assets" / "military" / "military.json"
COUNTRIES = ROOT / "game" / "assets" / "map" / "countries.json"
ECONOMY = ROOT / "game" / "assets" / "economy" / "economy.json"
SOCIETY = ROOT / "game" / "assets" / "society" / "society.json"
DIPLOMACY = ROOT / "tools" / "diplomacy" / "diplomacy_2027.toml"
POLITICS = ROOT / "game" / "assets" / "politics" / "politics.json"
RAW = HERE / "data" / "raw" / "wdi_military.json"

WB_CODE = {"KOS": "XKX", "SDS": "SSD"}
KINDS = ["infantry", "mechanized", "armour", "artillery", "air_defence"]
UNIT_KEYS = {"name_tr", "men", "attack", "defence", "urban", "support", "air_cover", "price", "tech"}
OVERRIDE_KEYS = {"personnel", "training", "equipment", "mix"}
LISTS = {"manpower", "training_cap"}
INTS = {"speed_km", "min_days", "delivery_days", "sea_days", "sea_speed_km", "landing_days"}


class BuildError(Exception):
    pass


def check_mix(where: str, mix: dict) -> dict:
    if set(mix) != set(KINDS):
        raise BuildError(f"{where}: mix needs exactly {KINDS}")
    total = sum(mix.values())
    if any(v < 0 for v in mix.values()) or not 0.99 <= total <= 1.01:
        raise BuildError(f"{where}: mix shares must be >= 0 and add up to 1 (got {total})")
    return {k: mix[k] / total for k in KINDS}


def order_of_battle(ground: float, mix: dict, units: dict, min_unit: float) -> list[dict]:
    """Splits ground troops into units: whole units, then one smaller unit for a big enough rest."""
    out = []
    for k in KINDS:
        full = units[k]["men"]
        x = ground * mix[k] / full
        n = math.floor(x)
        out += [{"kind": k, "men": full} for _ in range(n)]
        rest = x - n
        if rest >= min_unit:
            out.append({"kind": k, "men": int(round(rest * full, -2))})
    if not any(u["kind"] == "infantry" for u in out):
        out.insert(0, {"kind": "infantry", "men": max(500, int(round(ground * mix["infantry"], -2)))})
    return out


def main() -> int:
    if not RAW.exists():
        raise BuildError(f"missing {RAW}; run download.py first")
    wdi = json.loads(RAW.read_text(encoding="utf-8"))["MS.MIL.TOTL.P1"]["rows"]
    cfg = tomllib.loads((HERE / "military_2027.toml").read_text(encoding="utf-8"))
    playable = [c["tag"] for c in json.loads(COUNTRIES.read_text(encoding="utf-8"))["countries"] if c["playable"]]
    powers = list(tomllib.loads(DIPLOMACY.read_text(encoding="utf-8"))["powers"])
    income = {c["tag"]: c["gdp"] * 1e9 for c in json.loads(ECONOMY.read_text(encoding="utf-8"))["countries"]}
    for c in json.loads(SOCIETY.read_text(encoding="utf-8"))["countries"]:
        income[c["tag"]] /= c["population"]
    drafts = world.drafts()
    politics = json.loads(POLITICS.read_text(encoding="utf-8"))
    conscription = next((p for p in politics["policies"] if p["key"] == "conscription"), None)
    if conscription is None:
        raise BuildError("politics: no conscription policy")

    units = cfg["units"]
    if list(units) != KINDS:
        raise BuildError(f"units: need exactly {KINDS} in this order")
    for k, u in units.items():
        if set(u) - UNIT_KEYS:
            raise BuildError(f"units.{k}: unknown keys {sorted(set(u) - UNIT_KEYS)}")
        for f in ("name_tr", "men", "attack", "defence", "urban", "price", "tech"):
            if f not in u:
                raise BuildError(f"units.{k}: missing {f}")
        if not (u["men"] > 0 and u["attack"] >= 0 and u["defence"] > 0 and u["urban"] > 0 and u["price"] > 0 and 0 <= u["tech"] <= 3):
            raise BuildError(f"units.{k}: implausible values")
        u.setdefault("support", False)
        u.setdefault("air_cover", 0.0)

    army = dict(cfg["army"])
    army["mix"] = check_mix("army", army["mix"])
    levels = len(conscription["levels"])
    for key in ("manpower", "training_cap"):
        if len(army[key]) != levels:
            raise BuildError(f"army.{key}: needs one value per conscription level ({levels})")
    for key, v in army.items():
        if key == "mix" or key in LISTS:
            continue
        if not isinstance(v, (int, float)):
            raise BuildError(f"army.{key}: must be a number")
        if key in INTS and not isinstance(v, int):
            raise BuildError(f"army.{key}: must be a whole number")
    classes = cfg["draft"]
    for i, k in enumerate(classes):
        k["mix"] = check_mix(f"draft[{i}]", k["mix"])

    industry = cfg.get("industry_level", {})
    overrides = cfg.get("override", {})
    for name, table in (("industry_level", industry), ("override", overrides)):
        unknown = set(table) - set(playable)
        if unknown:
            raise BuildError(f"{name}: unknown countries {sorted(unknown)}")
    for tag, lv in industry.items():
        if lv not in (0, 1, 2, 3):
            raise BuildError(f"industry_level.{tag}: must be 0..3")

    latest = {}
    for r in wdi:
        if r["year"] >= latest.get(r["country"], (0, 0))[0]:
            latest[r["country"]] = (r["year"], r["value"])

    out = []
    for tag in playable:
        o = overrides.get(tag, {})
        if set(o) - OVERRIDE_KEYS:
            raise BuildError(f"override.{tag}: unknown keys {sorted(set(o) - OVERRIDE_KEYS)}")
        if "personnel" in o:
            personnel, year = float(o["personnel"]), "override"
        else:
            wb = latest.get(WB_CODE.get(tag, tag))
            if wb is not None and wb[1] <= 0 and tag in drafts:
                wb = (wb[0], 300)  # no army: a few hundred armed police
            if wb is None or wb[1] <= 0:
                raise BuildError(f"{tag}: no World Bank personnel; add override.{tag}.personnel")
            year, personnel = wb
        # a drafted country's army is as good as its income allows; the hand-written ones keep the defaults
        plain = next(k for k in classes if income[tag] < k["below"]) if tag in drafts else army
        mix = check_mix(f"override.{tag}", o["mix"]) if "mix" in o else plain["mix"]
        training = float(o.get("training", plain["training"]))
        equipment = float(o.get("equipment", plain["equipment"]))
        if not (0 < training <= 1 and 0 < equipment <= 1):
            raise BuildError(f"{tag}: training and equipment must be in 0..1")
        oob = order_of_battle(personnel * army["ground_share"], mix, units, army["min_unit"])
        out.append({
            "tag": tag,
            "personnel": personnel,
            "year": year,
            "industry": industry.get(tag, 0),
            "training": training,
            "equipment": equipment,
            "units": oob,
            "spare": {k: round(army["spare"] * sum(1 for u in oob if u["kind"] == k), 2) for k in KINDS},
        })

    doc = {
        "meta": {
            "scenario": "2027",
            "units": "men: soldiers; price: billion US$ per set of kit; industry: what it can make, 0..3 (how much: factories, tools/buildings)",
            "sources": "World Bank WDI MS.MIL.TOTL.P1, from the IISS Military Balance (CC BY 4.0), for personnel; "
                       "everything else hand-written (tools/military/military_2027.toml)",
        },
        "kinds": [{"key": k, **units[k]} for k in KINDS],
        "army": army,
        "sellers": powers,
        "countries": out,
    }
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")

    print(f"{'tag':4} {'person.':>8} {'year':>8} {'ind':>3} {'train':>5} {'equip':>5}  units (inf/mech/arm/art/ad)  men")
    for c in out:
        counts = "/".join(str(sum(1 for u in c["units"] if u["kind"] == k)) for k in KINDS)
        men = sum(u["men"] for u in c["units"])
        print(f"{c['tag']:4} {c['personnel']:8.0f} {str(c['year']):>8} {c['industry']:3} {c['training']:5.2f} {c['equipment']:5.2f}  {counts:27} {men:7}")
    print(f"wrote {OUT.relative_to(ROOT)} ({len(out)} countries, {sum(len(c['units']) for c in out)} units)")
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"error: {e}", file=sys.stderr)
        sys.exit(1)
