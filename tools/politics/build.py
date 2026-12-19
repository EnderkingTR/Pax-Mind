"""Checks politics_2027.toml, policies_2027.toml, actions_2027.toml and leaders_2027.toml and
writes game/assets/politics/politics.json (TASARIM.md §6.6, §6.7, §6.11, §6.12).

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
STATS = ("approval", "trust", "unrest", "loyalty")
AXES = {
    "age": ("18-29", "30-44", "45-64", "65+"),
    "education": ("low", "mid", "high"),
    "settlement": ("urban", "rural"),
}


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


def election(tag: str, e: dict | None) -> dict | None:
    if e is None:
        return None
    if set(e) != {"next", "term", "decides"}:
        raise BuildError(f"elections.{tag}: needs next, term, decides")
    import datetime
    try:
        day = datetime.date.fromisoformat(e["next"])
    except (TypeError, ValueError):
        raise BuildError(f"elections.{tag}: next must be YYYY-MM-DD")
    if not datetime.date(2027, 1, 1) <= day <= datetime.date(2035, 12, 31):
        raise BuildError(f"elections.{tag}: {day} is outside 2027-2035")
    if not isinstance(e["term"], int) or not 2 <= e["term"] <= 7:
        raise BuildError(f"elections.{tag}: term must be 2..7 years")
    return {"next": day.isoformat(), "term": e["term"], "decides": bool(e["decides"])}


CAMP_NAMES = (  # by the axis on which the two camps differ most: (negative side, positive side)
    (("statist", "Statist camp", "Devletçi kamp"), ("market", "Market camp", "Piyasacı kamp")),
    (("conservative", "Conservative camp", "Muhafazakâr kamp"), ("secular", "Secular-liberal camp", "Laik-liberal kamp")),
    (("order", "Law-and-order camp", "Düzen yanlısı kamp"), ("liberty", "Liberty camp", "Özgürlükçü kamp")),
)


def draft_blocs(leader: list[float]) -> list[dict]:
    """Two camps for a country whose blocs are not written yet: the leader's and the other side.
    Names say what a camp stands for, not whether it rules, because elections can swap them."""
    other = [round(max(-1.0, min(1.0, -0.6 * x)), 2) for x in leader]
    axis = max(range(3), key=lambda i: abs(leader[i] - other[i]))
    out = []
    for role, ideo in (("government", list(leader)), ("opposition", other)):
        key, name, name_tr = CAMP_NAMES[axis][1 if ideo[axis] > (leader[axis] + other[axis]) / 2 else 0]
        out.append({"key": key, "name": name, "name_tr": name_tr, "role": role,
                    "ideology": ideo, "appeal": [], "draft": True})
    return out


def effect(where: str, e: dict, identities: set[str], target_elite: bool = False) -> dict:
    """One effect. Loyalty effects name an elite (or "target", the one an action is aimed at)
    and reach no cells, so they take no target or lean."""
    known = {"stat", "value", "lean", "target", "fade", "lasting", "elite"}
    if set(e) - known:
        raise BuildError(f"{where}: unknown fields {sorted(set(e) - known)}")
    if e.get("stat") not in STATS:
        raise BuildError(f"{where}: stat must be one of {STATS}")
    elite = None
    if e["stat"] == "loyalty":
        elite = e.get("elite")
        allowed = ELITES + (("target",) if target_elite else ())
        if elite not in allowed:
            raise BuildError(f"{where}: a loyalty effect needs elite = one of {allowed}")
        if "target" in e or "lean" in e:
            raise BuildError(f"{where}: a loyalty effect reaches an elite, not people: no target or lean")
    elif "elite" in e:
        raise BuildError(f"{where}: only loyalty effects name an elite")
    target = {}
    for axis, keys in e.get("target", {}).items():
        allowed = identities if axis == "identity" else AXES.get(axis)
        if allowed is None:
            raise BuildError(f"{where}: unknown target axis '{axis}'")
        bad = set(keys) - set(allowed)
        if bad or not keys:
            raise BuildError(f"{where}: target {axis} has unknown or no keys {sorted(bad)}")
        target[axis] = list(keys)
    fade = e.get("fade", 0)
    if not isinstance(fade, int) or fade < 0:
        raise BuildError(f"{where}: fade must be whole days >= 0")
    return {
        "stat": e["stat"],
        "value": unit(f"{where}.value", e.get("value", 0.0), -1, 1),
        "lean": ideology(f"{where}.lean", e.get("lean", [0, 0, 0])),
        "target": target,
        "fade": fade,
        "lasting": unit(f"{where}.lasting", e.get("lasting", 1.0)),
        "elite": elite,
    }


TRAITS = ("risk", "populism", "patience", "thrift", "paranoia", "grudge")
TRAIT_TABLES = ("default", "monarch", "election", "coup", "revolution")


def leader_traits(cfg: dict) -> dict:
    """Trait ranges: the default table needs every trait, the others only what they change."""
    if set(cfg) - set(TRAIT_TABLES) or "default" not in cfg:
        raise BuildError(f"leaders: tables must be {TRAIT_TABLES}, with default")
    out = {}
    for table, ranges in cfg.items():
        if set(ranges) - set(TRAITS):
            raise BuildError(f"leaders.{table}: unknown traits {sorted(set(ranges) - set(TRAITS))}")
        if table == "default" and set(ranges) != set(TRAITS):
            raise BuildError(f"leaders.default: needs all of {TRAITS}")
        for k, r in ranges.items():
            if len(r) != 2 or not 0 <= r[0] <= r[1] <= 1:
                raise BuildError(f"leaders.{table}.{k}: needs [low, high] within 0..1")
        out[table] = {k: [float(r[0]), float(r[1])] for k, r in ranges.items()}
    return out


def actions(cfg: dict, issues: set[str], identities: set[str]) -> list[dict]:
    out = []
    for key, a in cfg.items():
        known = {"name", "name_tr", "note_tr", "issue", "effects", "cost", "cooldown", "target_elite", "power"}
        if set(a) - known:
            raise BuildError(f"action {key}: unknown fields {sorted(set(a) - known)}")
        if "issue" in a and a["issue"] not in issues:
            raise BuildError(f"action {key}: issue '{a['issue']}' is not one of {sorted(issues)}")
        if not a.get("effects"):
            raise BuildError(f"action {key}: no effects")
        targeted = bool(a.get("target_elite", False))
        power = a.get("power", {})
        for k, v in power.items():
            if k not in ELITES + (("target",) if targeted else ()):
                raise BuildError(f"action {key}: unknown elite '{k}' in power")
            unit(f"action {key}.power.{k}", v, -0.5, 0.5)
        cooldown = a.get("cooldown", 90)
        if not isinstance(cooldown, int) or not 30 <= cooldown <= 730:
            raise BuildError(f"action {key}: cooldown must be 30..730 days")
        out.append({
            "key": key, "name": a["name"], "name_tr": a["name_tr"], "note_tr": a["note_tr"], "issue": a.get("issue"),
            "cost": unit(f"action {key}.cost", a.get("cost", 0), 0, 3),
            "cooldown": cooldown, "target_elite": targeted, "power": power,
            "effects": [effect(f"action {key}.effects[{i}]", e, identities, targeted) for i, e in enumerate(a["effects"])],
        })
    return out


def policies(cfg: dict, issues: set[str], identities: set[str]) -> list[dict]:
    out = []
    for key, p in cfg.items():
        known = {"name", "name_tr", "note_tr", "issue", "effects", "on_remove", "cost", "growth"}
        if set(p) - known:
            raise BuildError(f"policy {key}: unknown fields {sorted(set(p) - known)}")
        if p.get("issue") not in issues:
            raise BuildError(f"policy {key}: issue '{p.get('issue')}' is not one of {sorted(issues)}")
        if not p.get("effects"):
            raise BuildError(f"policy {key}: no effects")
        out.append({
            "key": key, "name": p["name"], "name_tr": p["name_tr"], "note_tr": p["note_tr"], "issue": p["issue"],
            "cost": unit(f"policy {key}.cost", p.get("cost", 0), 0, 5),
            "growth": unit(f"policy {key}.growth", p.get("growth", 0), -1, 1),
            "effects": [effect(f"policy {key}.effects[{i}]", e, identities) for i, e in enumerate(p["effects"])],
            "on_remove": [effect(f"policy {key}.on_remove[{i}]", e, identities) for i, e in enumerate(p.get("on_remove", []))],
        })
    return out


def main() -> int:
    cfg = tomllib.loads((HERE / "politics_2027.toml").read_text(encoding="utf-8"))
    name_sets = cfg.pop("names")
    elections = cfg.pop("elections", {})
    for key, s in name_sets.items():
        for part in ("male", "last"):
            if not s.get(part):
                raise BuildError(f"names.{key}: empty {part}")

    playable = [c["tag"] for c in json.loads(COUNTRIES.read_text(encoding="utf-8"))["countries"] if c["playable"]]
    society_doc = json.loads(SOCIETY.read_text(encoding="utf-8"))
    society = {c["tag"]: [i["key"] for i in c["identities"]] for c in society_doc["countries"]}
    unknown = set(cfg) - set(playable)
    missing = set(playable) - set(cfg)
    if unknown or missing:
        raise BuildError(f"countries: unknown {sorted(unknown)}, missing {sorted(missing)}")

    if set(elections) - set(playable):
        raise BuildError(f"elections: unknown countries {sorted(set(elections) - set(playable))}")
    out = [country(tag, cfg[tag], name_sets, society.get(tag, [])) for tag in playable]
    for c in out:
        c["election"] = election(c["tag"], elections.get(c["tag"]))
        if c["election"] and not c["blocs"]:
            c["blocs"] = draft_blocs(c["leader"]["ideology"])
    used = {c["names"] for c in out}
    # an issue every country shares; a policy on a local issue would need a country filter
    common = set.intersection(*({i["key"] for i in c["opinion"]["issues"]} for c in society_doc["countries"]))
    pols = policies(tomllib.loads((HERE / "policies_2027.toml").read_text(encoding="utf-8")),
                    common, {k for keys in society.values() for k in keys})
    acts = actions(tomllib.loads((HERE / "actions_2027.toml").read_text(encoding="utf-8")),
                   common, {k for keys in society.values() for k in keys})
    doc = {
        "meta": {
            "scenario": "2027",
            "regime": "0..1: " + ", ".join(REGIME),
            "elites": list(ELITES),
            "policy_effect": "stat approval|trust|unrest|loyalty (loyalty names an elite); value and lean on the 0..1 scale; effect = (value + lean . ideology) "
                             "* issue salience * (lasting + (1 - lasting) * max(0, 1 - age / fade))",
        },
        "names": {k: {"male": v["male"], "female": v.get("female", []), "last": v["last"]}
                  for k, v in name_sets.items() if k in used},
        "countries": out,
        "policies": pols,
        "actions": acts,
        "leader_traits": leader_traits(tomllib.loads((HERE / "leaders_2027.toml").read_text(encoding="utf-8"))),
    }
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, indent=1), encoding="utf-8")

    print(f"{'tag':4} {'elec':>4} {'pres':>4} {'cour':>4} {'coal':>4}  strongest elites                  blocs")
    for c in out:
        r = c["regime"]
        top = sorted(c["elites"].items(), key=lambda kv: -kv[1]["power"])[:3]
        print(f"{c['tag']:4} {r['elections']:4.2f} {r['press']:4.2f} {r['courts']:4.2f} {r['coalition']:4.2f}  "
              f"{', '.join(f'{k} {v['power']:.2f}' for k, v in top):34} {len(c['blocs'])}")
    for p in pols:
        print(f"policy {p['key']:20} {p['issue']:16} {len(p['effects'])} effects, {len(p['on_remove'])} on removal")
    print(f"wrote {OUT.relative_to(ROOT)}: {len(out)} countries, {len(doc['names'])} name sets, "
          f"{len(pols)} policies, {len(acts)} actions")
    return 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    try:
        sys.exit(main())
    except BuildError as e:
        print(f"BUILD ERROR: {e}", file=sys.stderr)
        sys.exit(1)
