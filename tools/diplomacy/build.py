"""Builds game/assets/diplomacy/diplomacy.json from diplomacy_2027.toml (TASARIM.md §6.14).

Usage (from tools/diplomacy):  ../mapgen/.venv/Scripts/python.exe build.py
Run after the map and society data: it checks country tags and identity group keys against them.
"""
import json
import sys
import tomllib
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "game" / "assets" / "diplomacy" / "diplomacy.json"
COUNTRIES = ROOT / "game" / "assets" / "map" / "countries.json"
SOCIETY = ROOT / "game" / "assets" / "society" / "society.json"
TREATY_KINDS = ("trade", "security")


class BuildError(Exception):
    pass


def unit(v, what: str, lo: float = -1.0, hi: float = 1.0) -> float:
    if not isinstance(v, (int, float)) or not lo <= v <= hi:
        raise BuildError(f"{what}: {v!r} is not a number in {lo}..{hi}")
    return float(v)


def build() -> dict:
    cfg = tomllib.loads((HERE / "diplomacy_2027.toml").read_text(encoding="utf-8"))
    countries = json.loads(COUNTRIES.read_text(encoding="utf-8"))["countries"]
    powers_on_map = {c["tag"] for c in countries if c["kind"] == "power"}
    actors = {c["tag"] for c in countries if c["playable"]} | powers_on_map
    groups = {c["tag"]: [g["key"] for g in c.get("identities", [])]
              for c in json.loads(SOCIETY.read_text(encoding="utf-8"))["countries"]}

    def actor(tag: str, where: str) -> str:
        if tag not in actors:
            raise BuildError(f"{where}: '{tag}' is not a playable country or a great power")
        return tag

    d = cfg["defaults"]
    defaults = {"opinion": unit(d["opinion"], "defaults.opinion"), "trust": unit(d["trust"], "defaults.trust", 0, 1),
                "region_bonus": unit(d["region_bonus"], "defaults.region_bonus"),
                "ideology_weight": unit(d["ideology_weight"], "defaults.ideology_weight", 0, 1)}

    regions = {}
    for region, tags in cfg["regions"].items():
        for t in tags:
            if t in regions:
                raise BuildError(f"regions: {t} is in two regions")
            regions[actor(t, f"regions.{region}")] = region

    powers = []
    if set(cfg["powers"]) != powers_on_map:
        raise BuildError(f"powers: the map has {sorted(powers_on_map)}, the file {sorted(cfg['powers'])}")
    for tag, p in cfg["powers"].items():
        where = f"powers.{tag}"
        if len(p["ideology"]) != 3:
            raise BuildError(f"{where}.ideology: needs three axes")
        powers.append({
            "tag": tag, "gdp": unit(p["gdp"], f"{where}.gdp", 1, 1e6), "strength": unit(p["strength"], f"{where}.strength", 0, 1),
            "will": unit(p["will"], f"{where}.will", 0, 1), "budget": unit(p["budget"], f"{where}.budget", 0, 1000),
            "ideology": [unit(v, f"{where}.ideology") for v in p["ideology"]],
            "interests": {actor(t, f"{where}.interests"): unit(w, f"{where}.interests.{t}", 0, 1) for t, w in p["interests"].items()},
        })

    strength = {actor(t, "strength"): unit(v, f"strength.{t}", 0, 1) for t, v in cfg["strength"].items()}

    eu = cfg["eu"]
    for t in eu["members"] + eu["candidates"]:
        actor(t, "eu")
    if set(eu["members"]) & set(eu["candidates"]):
        raise BuildError("eu: a country is both a member and a candidate")
    eu_out = {"members": eu["members"], "candidates": eu["candidates"], "veto_below": unit(eu["veto_below"], "eu.veto_below")}

    # two-way lines first, then one-way lines override their direction
    relations: dict[tuple[str, str], dict] = {}
    for one_way in (False, True):
        written = set()
        for key, r in cfg["relations"].items():
            if (">" in key) != one_way:
                continue
            a, b = key.split(">" if one_way else "-")
            actor(a, f"relations.{key}"), actor(b, f"relations.{key}")
            if a == b:
                raise BuildError(f"relations.{key}: a country and itself")
            value = {"opinion": unit(r["opinion"], f"relations.{key}.opinion"), "trust": unit(r["trust"], f"relations.{key}.trust", 0, 1)}
            for pair in [(a, b)] if one_way else [(a, b), (b, a)]:
                if pair in written:
                    raise BuildError(f"relations.{key}: {pair[0]}>{pair[1]} is written twice")
                written.add(pair)
                relations[pair] = value

    treaties, seen = [], set()
    for i, t in enumerate(cfg["start"]["treaties"]):
        if t["kind"] not in TREATY_KINDS:
            raise BuildError(f"treaties[{i}]: unknown kind '{t['kind']}'")
        a, b = (actor(x, f"treaties[{i}]") for x in t["between"])
        key = (t["kind"], *sorted((a, b)))
        if key in seen or a == b:
            raise BuildError(f"treaties[{i}]: {key} twice or with itself")
        seen.add(key)
        treaties.append({"kind": t["kind"], "a": a, "b": b})

    aid = []
    for i, x in enumerate(cfg["start"]["aid"]):
        aid.append({"from": actor(x["from"], f"aid[{i}]"), "to": actor(x["to"], f"aid[{i}]"),
                    "amount": unit(x["amount"], f"aid[{i}].amount", 0.001, 100)})
    sanctions = [{"from": actor(x["from"], f"sanctions[{i}]"), "to": actor(x["to"], f"sanctions[{i}]")}
                 for i, x in enumerate(cfg["start"]["sanctions"])]
    if any(s["from"] == a["from"] and s["to"] == a["to"] for s in sanctions for a in aid):
        raise BuildError("a country both sanctions and aids the same country")

    public = []
    for country, views in cfg.get("public", {}).items():
        actor(country, f"public.{country}")
        if country not in groups:
            raise BuildError(f"public.{country}: no society data")
        for key, v in views.items():
            if isinstance(v, dict):  # a group's exceptions
                if key not in groups[country]:
                    raise BuildError(f"public.{country}.{key}: {country} has no such identity group ({groups[country]})")
                for target, value in v.items():
                    public.append({"country": country, "group": key, "actor": actor(target, f"public.{country}.{key}"),
                                   "value": unit(value, f"public.{country}.{key}.{target}")})
            else:
                public.append({"country": country, "group": None, "actor": actor(key, f"public.{country}"),
                               "value": unit(v, f"public.{country}.{key}")})

    return {
        "_note": "Generated by tools/diplomacy/build.py from diplomacy_2027.toml. Do not edit by hand.",
        "defaults": defaults, "regions": regions, "powers": powers, "strength": strength, "eu": eu_out,
        "relations": [{"from": a, "to": b, "opinion": r["opinion"], "trust": r["trust"]} for (a, b), r in sorted(relations.items())],
        "treaties": treaties, "aid": aid, "sanctions": sanctions, "public": public,
    }


def main() -> None:
    try:
        doc = build()
    except (BuildError, KeyError) as e:
        sys.exit(f"diplomacy: {e}")
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"{len(doc['powers'])} powers, {len(doc['relations'])} directed relations, {len(doc['treaties'])} treaties, "
          f"{len(doc['aid'])} aid lines, {len(doc['sanctions'])} sanctions, {len(doc['public'])} public views")


if __name__ == "__main__":
    main()
