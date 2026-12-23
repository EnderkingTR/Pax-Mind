"""Builds game/assets/diplomacy/diplomacy.json from diplomacy_2027.toml (TASARIM.md §6.14) and
crisis_2027.toml (crises, demands and territorial claims, §6.15).

Usage (from tools/diplomacy):  ../mapgen/.venv/Scripts/python.exe build.py
Run after the map and society data: it checks country tags and identity group keys against them.
"""
import json
import struct
import sys
import tomllib
import zlib
from pathlib import Path

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "world"))
import world  # noqa: E402  (tools/world: drafts for countries not written by hand)

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "game" / "assets" / "diplomacy" / "diplomacy.json"
COUNTRIES = ROOT / "game" / "assets" / "map" / "countries.json"
SOCIETY = ROOT / "game" / "assets" / "society" / "society.json"
PROVINCES = ROOT / "game" / "assets" / "map" / "provinces.json"
POLICIES = ROOT / "tools" / "politics" / "policies_2027.toml"
ECONOMY = ROOT / "game" / "assets" / "economy" / "economy.json"
MILITARY = ROOT / "game" / "assets" / "military" / "military.json"
CITIES = ROOT / "game" / "assets" / "map" / "cities.json"
IDMAP = ROOT / "game" / "assets" / "map" / "provinces.idmap"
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
    for region, tags in world.regions().items():
        for t in tags:
            regions.setdefault(actor(t, f"countries_2027.txt {region}"), region)

    powers = []
    if powers_on_map - set(cfg["powers"]):
        raise BuildError(f"powers: the map has {sorted(powers_on_map)}, the file {sorted(cfg['powers'])}")
    for tag, p in cfg["powers"].items():
        where = f"powers.{tag}"
        if len(p["ideology"]) != 3:
            raise BuildError(f"{where}.ideology: needs three axes")
        interests = {t: w for r, w in p.get("regions", {}).items() for t in regions if regions[t] == r and t != tag}
        if set(p.get("regions", {})) - set(regions.values()):
            raise BuildError(f"{where}.regions: unknown region")
        interests |= p["interests"]
        powers.append({
            "tag": tag, "gdp": unit(p["gdp"], f"{where}.gdp", 1, 1e6), "strength": unit(p["strength"], f"{where}.strength", 0, 1),
            "will": unit(p["will"], f"{where}.will", 0, 1), "budget": unit(p["budget"], f"{where}.budget", 0, 1000),
            "ideology": [unit(v, f"{where}.ideology") for v in p["ideology"]],
            "interests": {actor(t, f"{where}.interests"): unit(w, f"{where}.interests.{t}", 0, 1) for t, w in interests.items()},
        })

    strength = {actor(t, "strength"): unit(v, f"strength.{t}", 0, 1) for t, v in cfg["strength"].items()}
    # the rest by rule: an army weighs as much as the money behind it
    gdp = {c["tag"]: c["gdp"] for c in json.loads(ECONOMY.read_text(encoding="utf-8"))["countries"]}
    men = {c["tag"]: c["personnel"] / 1000 for c in json.loads(MILITARY.read_text(encoding="utf-8"))["countries"]}
    for t in world.drafts():
        if t not in strength and t not in cfg["powers"]:
            strength[t] = round(min(0.5, max(0.02, 0.0215 * gdp[t] ** 0.2 * men[t] ** 0.25)), 3)

    eu = cfg["eu"]
    for t in eu["members"] + eu["candidates"]:
        actor(t, "eu")
    if set(eu["members"]) & set(eu["candidates"]):
        raise BuildError("eu: a country is both a member and a candidate")
    eu_out = {"members": eu["members"], "candidates": eu["candidates"], "veto_below": unit(eu["veto_below"], "eu.veto_below")}

    # two-way lines first, then one-way lines override their direction
    drafts = world.diplomacy()
    relations: dict[tuple[str, str], dict] = {}
    for (a, b), (opinion, trust) in drafts["relations"].items():
        where = f"diplomacy_2027.txt {a} {b}"
        relations[actor(a, where), actor(b, where)] = {"opinion": unit(opinion, where), "trust": unit(trust, where, 0, 1)}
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
    for key in drafts["treaties"]:
        actor(key[1], str(key)), actor(key[2], str(key))
        if key not in seen:
            seen.add(key)
            treaties.append({"kind": key[0], "a": key[1], "b": key[2]})

    aid = []
    for i, x in enumerate(cfg["start"]["aid"]):
        aid.append({"from": actor(x["from"], f"aid[{i}]"), "to": actor(x["to"], f"aid[{i}]"),
                    "amount": unit(x["amount"], f"aid[{i}].amount", 0.001, 100)})
    sanctions = [{"from": actor(x["from"], f"sanctions[{i}]"), "to": actor(x["to"], f"sanctions[{i}]")}
                 for i, x in enumerate(cfg["start"]["sanctions"])]
    for a, b, amount in drafts["aid"]:
        if not any(x["from"] == a and x["to"] == b for x in aid):
            aid.append({"from": actor(a, "aid"), "to": actor(b, "aid"), "amount": unit(amount, "aid", 0.001, 100)})
    for a, b in drafts["sanctions"]:
        if {"from": a, "to": b} not in sanctions:
            sanctions.append({"from": actor(a, "sanction"), "to": actor(b, "sanction")})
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

    # the groups of a country may be written there and the country itself here
    written = {c for c, views in cfg.get("public", {}).items() if any(not isinstance(v, dict) for v in views.values())}
    for a, b, value in drafts["public"]:
        if a in written:
            raise BuildError(f"diplomacy_2027.txt public {a}: written in diplomacy_2027.toml too")
        public.append({"country": actor(a, "public"), "group": None, "actor": actor(b, "public"), "value": unit(value, f"public {a} {b}")})

    crisis = build_crisis(actor, {c["tag"] for c in countries if c["playable"]})

    return {
        "_note": "Generated by tools/diplomacy/build.py from diplomacy_2027.toml and crisis_2027.toml. Do not edit by hand.",
        "defaults": defaults, "regions": regions, "powers": powers, "strength": strength, "eu": eu_out,
        "relations": [{"from": a, "to": b, "opinion": r["opinion"], "trust": r["trust"]} for (a, b), r in sorted(relations.items())],
        "treaties": treaties, "aid": aid, "sanctions": sanctions, "public": public, "crisis": crisis,
    }


def capital_provinces(tags: set, provinces: dict) -> dict[str, str]:
    """The province holding the capital city; for a country without one on the map, its biggest city."""
    raw = IDMAP.read_bytes()
    _, w, h, _ = struct.unpack("<4I", raw[4:20])
    ids = np.frombuffer(zlib.decompress(raw[20:]), dtype="<u2").reshape(h, w)
    by_id = {p["id"]: p for p in provinces.values()}
    best = {}
    for c in json.loads(CITIES.read_text(encoding="utf-8")):
        x, y = int(c["x"]), int(c["y"])
        for r in range(0, 9):  # a town on the shore may fall just into the sea
            box = ids[max(0, y - r):y + r + 1, max(0, x - r):x + r + 1]
            found = [by_id[i] for i in np.unique(box) if i in by_id and by_id[i]["owner"] in tags]
            if found:
                p = found[0]
                score = (bool(c.get("capital")), c["pop"], c["name"])
                if score > best.get(p["owner"], ((False, -1, ""), ""))[0]:
                    best[p["owner"]] = (score, p["key"])
                break
    for t in tags - set(best):
        own = [p for p in provinces.values() if p["owner"] == t]
        best[t] = ((False, 0, "no city"), max(own, key=lambda p: p["pixels"])["key"])
    print("capitals: " + ", ".join(f"{k}{'' if s[0] else '?'} ({s[2]})" for t, (s, k) in sorted(best.items())))
    return {t: k for t, (_, k) in best.items()}


def build_crisis(actor, playable: set) -> dict:
    """Checks crisis_2027.toml: numbers in range, policy keys, claim sides and provinces."""
    cfg = tomllib.loads((HERE / "crisis_2027.toml").read_text(encoding="utf-8"))
    policies = tomllib.loads(POLICIES.read_text(encoding="utf-8"))
    provinces = {p["key"]: p for p in json.loads(PROVINCES.read_text(encoding="utf-8"))["provinces"]}

    def numbers(section: str, lo: float, hi: float, ints: tuple = ()) -> dict:
        out = {}
        for k, v in cfg[section].items():
            if k in ints:
                if not isinstance(v, int) or v < 1:
                    raise BuildError(f"{section}.{k}: {v!r} is not a positive whole number")
                out[k] = v
            else:
                out[k] = unit(v, f"{section}.{k}", lo, hi)
        return out

    settings = numbers("settings", 0, 0, ints=tuple(cfg["settings"]))
    stages = []
    for i, s in enumerate(cfg["stages"]):
        stages.append({"key": s["key"], "name_tr": s["name_tr"],
                       "back_down_approval": unit(s["back_down_approval"], f"stages[{i}].back_down_approval", -0.2, 0),
                       "back_down_resolve": unit(s["back_down_resolve"], f"stages[{i}].back_down_resolve", -1, 0),
                       "rally": unit(s.get("rally", 0), f"stages[{i}].rally", 0, 0.1)})
    if [s["key"] for s in stages] != ["warning", "threat", "mobilised", "ultimatum"]:
        raise BuildError("stages: must be warning, threat, mobilised, ultimatum in that order")

    d = cfg["demands"]
    demand_policies = []
    for i, p in enumerate(d["policy"]["policies"]):
        if p["key"] not in policies:
            raise BuildError(f"demands.policy[{i}]: no policy '{p['key']}' in policies_2027.toml")
        if p["direction"] not in ("up", "down") or p["reason"] not in ("kin", "rival"):
            raise BuildError(f"demands.policy[{i}]: direction is up or down, reason kin or rival")
        demand_policies.append({"key": p["key"], "direction": p["direction"], "reason": p["reason"]})

    claims, keys = [], set()
    for i, c in enumerate(cfg["claims"]):
        where = f"claims[{i}] ({c.get('key')})"
        if c["key"] in keys:
            raise BuildError(f"{where}: key twice")
        keys.add(c["key"])
        a, b = actor(c["claimant"], where), actor(c["against"], where)
        if a not in playable or b not in playable or a == b:
            raise BuildError(f"{where}: both sides must be different countries on the map")
        if c["kind"] not in ("core", "historic", "symbolic"):
            raise BuildError(f"{where}: kind is core, historic or symbolic")
        for p in c.get("provinces", []):
            if p not in provinces:
                raise BuildError(f"{where}: no province '{p}'")
            if provinces[p]["owner"] != b:
                raise BuildError(f"{where}: {p} belongs to {provinces[p]['owner']}, not {b}")
        claims.append({"key": c["key"], "name_tr": c["name_tr"], "claimant": a, "against": b, "kind": c["kind"],
                       "sacred": bool(c.get("sacred", False)), "whole": bool(c.get("whole", False)),
                       "provinces": c.get("provinces", []), "cede": bool(c.get("cede", True))})

    w = cfg["war"]
    war = {}
    for k, v in w.items():
        if k == "capitals":
            continue
        if k in ("conscription", "defend", "press", "attack"):
            war[k] = [unit(x, f"war.{k}", 0, 3) for x in v]
        elif k in ("offer_days", "truce_days", "peace_extra", "mediate_start", "mediate_cooldown", "call_days", "reparation_years", "rally_days", "urban_density", "motion_days"):
            if not isinstance(v, int) or v < 1:
                raise BuildError(f"war.{k}: {v!r} is not a positive whole number")
            war[k] = v
        else:
            war[k] = unit(v, f"war.{k}", -10, 10)
    if len(war["conscription"]) != len(policies["conscription"]["levels"]):
        raise BuildError("war.conscription: one value per conscription level")
    if any(len(war[k]) != 4 for k in ("defend", "press", "attack")):
        raise BuildError("war.defend/press/attack: attack, defence, weight, wear")
    capitals = {}
    for tag, p in w["capitals"].items():
        t = actor(tag, "war.capitals")
        if p not in provinces or provinces[p]["owner"] != t:
            raise BuildError(f"war.capitals.{tag}: {p} is not a province of {t}")
        capitals[t] = p
    for t, p in capital_provinces(playable - set(capitals), provinces).items():
        capitals[t] = p
    missing = playable - set(capitals)
    if missing:
        raise BuildError(f"war.capitals: no capital for {sorted(missing)}")
    war["capitals"] = capitals

    return {
        "settings": settings, "resolve": numbers("resolve", -1, 1, ints=("drift_days",)), "stages": stages,
        "mobilisation": numbers("mobilisation", -1, 5), "concession": numbers("concession", -1, 1),
        "clash": numbers("clash", -2, 2), "guarantee": numbers("guarantee", -1, 1, ints=("request_days",)),
        "belief": numbers("belief", 0, 1), "coercion": numbers("coercion", -1, 0),
        "demands": {"policy": {"stake": unit(d["policy"]["stake"], "demands.policy.stake", 0, 1), "policies": demand_policies},
                    "treaty": {"stake": unit(d["treaty"]["stake"], "demands.treaty.stake", 0, 1)},
                    "sanction": {"stake": unit(d["sanction"]["stake"], "demands.sanction.stake", 0, 1)},
                    "claim": {k: unit(d["claim"][k], f"demands.claim.{k}", 0, 2) for k in ("core", "historic", "symbolic", "lost", "kin", "conquest", "sacred")}},
        "opening": numbers("opening", -1, 5, ints=("cooldown", "war_cooldown", "resist_years")),
        "claims": claims,
        "war": war,
    }


def main() -> None:
    try:
        doc = build()
    except (BuildError, KeyError) as e:
        sys.exit(f"diplomacy: {e}")
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
    print(f"{len(doc['powers'])} powers, {len(doc['relations'])} directed relations, {len(doc['treaties'])} treaties, "
          f"{len(doc['aid'])} aid lines, {len(doc['sanctions'])} sanctions, {len(doc['public'])} public views, "
          f"{len(doc['crisis']['claims'])} claims")


if __name__ == "__main__":
    main()
