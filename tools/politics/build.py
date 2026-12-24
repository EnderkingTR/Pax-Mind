"""Checks politics_2027.toml, policies_2027.toml, actions_2027.toml, leaders_2027.toml,
institutions_2027.toml and speech_2027.toml and writes game/assets/politics/politics.json,
and goals_2027.toml into goals.json beside it (TASARIM.md §5.3, §6.6, §6.7, §6.11, §6.12, §6.13, §7, §8).

Hand-written data only; no downloads. Run after the society data is built, because identity
group keys are checked against game/assets/society/society.json.
"""
import json
import sys
import tomllib
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent.parent / "world"))
import world  # noqa: E402  (tools/world: drafts for countries not written by hand)

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent.parent
OUT = ROOT / "game" / "assets" / "politics" / "politics.json"
GOALS_OUT = OUT.with_name("goals.json")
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
                      "ideology": ideology(where, b["ideology"]), "appeal": b.get("appeal", []), "seats": b.get("seats")})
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
    if not datetime.date(2027, 1, 1) <= day <= datetime.date(2036, 12, 31):
        raise BuildError(f"elections.{tag}: {day} is outside 2027-2036")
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


CHANNELS = ("tv", "social", "print", "word")


def selector(where: str, target: dict) -> dict:
    out = {}
    for axis, keys in target.items():
        allowed = AXES.get(axis)
        if allowed is None or not keys or set(keys) - set(allowed):
            raise BuildError(f"{where}: bad target {axis} = {keys}")
        out[axis] = list(keys)
    return out


def speech(cfg: dict, issues: set[str], policy_levels: dict[str, int]) -> dict:
    """Addresses, channels and propaganda (§7, §8)."""
    if set(cfg) != {"settings", "channels", "tones", "audiences", "topics", "operations"}:
        raise BuildError(f"speech: needs exactly settings, channels, tones, audiences, topics, operations; got {sorted(cfg)}")
    s = cfg["settings"]
    for k in ("cooldown", "repeat_days", "fade", "promise_days", "promise_max"):
        if not isinstance(s.get(k), int) or s[k] <= 0:
            raise BuildError(f"speech.settings.{k}: a positive whole number")
    unit("speech.settings.credibility_start", s["credibility_start"])
    unit("speech.settings.promise_boost", s["promise_boost"], 1, 3)
    for k in ("kept", "broken"):
        unit(f"speech.settings.{k}.credibility", s[k]["credibility"], -1, 1)
        unit(f"speech.settings.{k}.approval", s[k]["approval"], -0.2, 0.2)
    if list(cfg["channels"]) != list(CHANNELS):
        raise BuildError(f"speech.channels: must be {CHANNELS} in this order")
    channels = []
    for key, c in cfg["channels"].items():
        control = c.get("control", {})
        for k, v in control.items():
            if k != "press" and k not in policy_levels:
                raise BuildError(f"speech.channels.{key}: control '{k}' is neither press nor a policy")
            unit(f"speech.channels.{key}.control.{k}", v)
        if control and abs(sum(control.values()) - 1) > 1e-6:
            raise BuildError(f"speech.channels.{key}: control weights must add up to 1")
        channels.append({"key": key, "name_tr": c["name_tr"], "control": control,
                         "shutdown_cut": unit(f"speech.channels.{key}.shutdown_cut", c.get("shutdown_cut", 0)),
                         "foreign": unit(f"speech.channels.{key}.foreign", c.get("foreign", 1))})
    tones = []
    for key, t in cfg["tones"].items():
        tones.append({"key": key, "name_tr": t["name_tr"], "value": unit(f"tone {key}.value", t["value"], -0.1, 0.1),
                      "lean_scale": unit(f"tone {key}.lean_scale", t["lean_scale"], 0, 3),
                      "outsiders": unit(f"tone {key}.outsiders", t["outsiders"], -0.1, 0.1)})
    audiences = [{"key": k, "name_tr": a["name_tr"], "target": selector(f"audience {k}", a.get("target", {}))}
                 for k, a in cfg["audiences"].items()]
    if set(cfg["topics"]) != issues:
        raise BuildError(f"speech.topics: must be the common issues {sorted(issues)}")
    topics = []
    for key, t in cfg["topics"].items():
        stances = []
        for i, st in enumerate(t["stances"]):
            if set(st) != {"key", "name_tr", "text_tr", "lean"}:
                raise BuildError(f"topic {key}.stances[{i}]: needs key, name_tr, text_tr, lean")
            stances.append({**st, "lean": ideology(f"topic {key}.stances[{i}].lean", st["lean"])})
        if len(stances) < 2:
            raise BuildError(f"topic {key}: needs at least two stances")
        topics.append({"key": key, "name_tr": t["name_tr"], "stances": stances})
    o = cfg["operations"]
    if set(o["education"]) != set(AXES["education"]):
        raise BuildError("speech.operations.education: one factor per education level")
    return {"settings": s, "channels": channels, "tones": tones, "audiences": audiences, "topics": topics, "operations": o}


def level(where: str, lv: dict, identities: set[str]) -> dict:
    known = {"name_tr", "effects", "cost", "growth", "steady", "jobs"}
    if set(lv) - known or "name_tr" not in lv:
        raise BuildError(f"{where}: needs name_tr; unknown fields {sorted(set(lv) - known)}")
    return {
        "name_tr": lv["name_tr"],
        "cost": unit(f"{where}.cost", lv.get("cost", 0), -8, 5),
        "growth": unit(f"{where}.growth", lv.get("growth", 0), -1, 1),
        "steady": unit(f"{where}.steady", lv.get("steady", 0), 0, 0.9),
        "jobs": unit(f"{where}.jobs", lv.get("jobs", 0), -0.5, 0.5),
        "effects": [effect(f"{where}.effects[{i}]", e, identities) for i, e in enumerate(lv.get("effects", []))],
    }


def policies(cfg: dict, areas: dict, issues: set[str], identities: set[str], tags: set[str]) -> list[dict]:
    """A switch (effects, cost, growth) becomes two levels, off and on, so the core sees one shape."""
    out = []
    for key, p in cfg.items():
        known = {"name", "name_tr", "note_tr", "area", "issue", "law", "rights", "start", "start_in",
                 "effects", "on_remove", "cost", "growth", "steady", "jobs", "on_name_tr", "levels"}
        if set(p) - known:
            raise BuildError(f"policy {key}: unknown fields {sorted(set(p) - known)}")
        if p.get("issue") not in issues:
            raise BuildError(f"policy {key}: issue '{p.get('issue')}' is not one of {sorted(issues)}")
        if p.get("area") not in areas:
            raise BuildError(f"policy {key}: area '{p.get('area')}' is not one of {sorted(areas)}")
        if "levels" in p:
            if {"effects", "cost", "growth", "steady", "jobs", "on_name_tr"} & set(p):
                raise BuildError(f"policy {key}: give either levels or effects/cost/growth, not both")
            levels = [level(f"policy {key}.levels[{i}]", lv, identities) for i, lv in enumerate(p["levels"])]
            if not 2 <= len(levels) <= 4:
                raise BuildError(f"policy {key}: needs 2..4 levels")
        else:
            if not p.get("effects"):
                raise BuildError(f"policy {key}: no effects")
            levels = [level(f"policy {key}.off", {"name_tr": "Yok"}, identities),
                      level(f"policy {key}.on", {"name_tr": p.get("on_name_tr", "Yürürlükte"), "effects": p["effects"],
                                                 "cost": p.get("cost", 0), "growth": p.get("growth", 0),
                                                 "steady": p.get("steady", 0), "jobs": p.get("jobs", 0)}, identities)]
        if not any(lv["effects"] or lv["cost"] or lv["growth"] for lv in levels):
            raise BuildError(f"policy {key}: no level does anything")
        start = p.get("start", 0)
        start_in = {}
        for lv, tag_list in p.get("start_in", {}).items():
            if not lv.isdigit() or not 0 <= int(lv) < len(levels):
                raise BuildError(f"policy {key}: start_in level '{lv}' does not exist")
            for t in tag_list:
                if t not in tags or t in start_in:
                    raise BuildError(f"policy {key}: start_in has unknown or repeated country '{t}'")
                start_in[t] = int(lv)
        if not isinstance(start, int) or not 0 <= start < len(levels):
            raise BuildError(f"policy {key}: start level {start} does not exist")
        out.append({
            "key": key, "name": p["name"], "name_tr": p["name_tr"], "note_tr": p["note_tr"],
            "area": p["area"], "issue": p["issue"], "law": bool(p.get("law", True)),
            "rights": unit(f"policy {key}.rights", p.get("rights", 0)),
            "levels": levels, "start": start, "start_in": start_in,
            "on_remove": [effect(f"policy {key}.on_remove[{i}]", e, identities) for i, e in enumerate(p.get("on_remove", []))],
        })
    return out


ROLES_LEG = ("full", "advisory", "none")
SYSTEMS = ("pr", "majoritarian", "mixed")
WAR_ROUTES = ("law", "consultation", "decree")


def institutions(cfg: dict, tags: list[str]) -> dict:
    """How each country decides (§6.13): its legislature, the executive's veto, a council."""
    if set(cfg) != set(tags):
        raise BuildError(f"institutions: unknown {sorted(set(cfg) - set(tags))}, missing {sorted(set(tags) - set(cfg))}")
    out = {}
    for tag, c in cfg.items():
        if set(c) - {"legislature", "veto", "council", "war"}:
            raise BuildError(f"institutions.{tag}: unknown fields {sorted(set(c) - {'legislature', 'veto', 'council', 'war'})}")
        leg = c["legislature"]
        known = {"name", "name_tr", "seats", "system", "threshold", "role", "debate"}
        if set(leg) - known or not {"name", "name_tr", "seats", "system", "role"} <= set(leg):
            raise BuildError(f"institutions.{tag}.legislature: needs name, name_tr, seats, system, role; unknown {sorted(set(leg) - known)}")
        if leg["role"] not in ROLES_LEG or leg["system"] not in SYSTEMS:
            raise BuildError(f"institutions.{tag}.legislature: role must be {ROLES_LEG}, system {SYSTEMS}")
        if not isinstance(leg["seats"], int) or not 10 <= leg["seats"] <= 3000:
            raise BuildError(f"institutions.{tag}.legislature: seats must be 10..3000")
        debate = leg.get("debate", 30)
        if not isinstance(debate, int) or not 7 <= debate <= 180:
            raise BuildError(f"institutions.{tag}.legislature: debate must be 7..180 days")
        council = c.get("council")
        if council is not None:
            if set(council) != {"name", "name_tr", "ideology"}:
                raise BuildError(f"institutions.{tag}.council: needs name, name_tr, ideology")
            council = {"name": council["name"], "name_tr": council["name_tr"], "ideology": ideology(f"institutions.{tag}.council", council["ideology"])}
        veto = c.get("veto")
        if veto is not None:
            if set(veto) != {"override"}:
                raise BuildError(f"institutions.{tag}.veto: needs override")
            veto = {"override": unit(f"institutions.{tag}.veto.override", veto["override"], 0.5, 1)}
        # war powers (§6.16.2): who decides a war and an operation; by default the chamber that
        # passes laws decides a war, and the executive alone an operation
        war = dict(c.get("war", {}))
        if set(war) - {"declare", "operation", "majority"}:
            raise BuildError(f"institutions.{tag}.war: unknown fields {sorted(set(war) - {'declare', 'operation', 'majority'})}")
        default = {"full": "law", "advisory": "consultation", "none": "decree"}[leg["role"]]
        war = {"declare": war.get("declare", default), "operation": war.get("operation", "decree"),
               "majority": unit(f"institutions.{tag}.war.majority", war.get("majority", 0.5), 0.5, 1)}
        for k in ("declare", "operation"):
            if war[k] not in WAR_ROUTES:
                raise BuildError(f"institutions.{tag}.war.{k}: must be one of {WAR_ROUTES}")
        out[tag] = {
            "war": war,
            "legislature": {"name": leg["name"], "name_tr": leg["name_tr"], "seats": leg["seats"], "system": leg["system"],
                            "threshold": unit(f"institutions.{tag}.threshold", leg.get("threshold", 0), 0, 0.2),
                            "role": leg["role"], "debate": debate},
            "veto": veto,
            "council": council,
        }
    return out


GOAL_AREAS = ("economy", "people", "abroad", "defence")
GOAL_NUMBERS = {
    "income": {"suit", "margin"}, "rival": {"suit", "margin", "least", "most"},
    **{k: {"suit", "from", "steep", "cut", "floor"} for k in ("debt",)},
    "jobs": {"suit", "from", "steep", "reach", "least"},
    "prices": {"suit", "from", "steep", "reach", "tighter", "least"},
    "support": {"suit", "low", "steep", "rise", "least", "most", "partly"}, "trust": {"suit", "low", "steep", "rise"},
    "land": {"core", "historic", "symbolic"}, "borders": {"suit", "occupied"}, "army": {"suit", "least", "most"},
    "respect": {"suit", "steep", "rise"}, "treaties": {"suit", "few", "rise", "share"}, "peace": {"suit", "hostile", "partly"},
    "neutral": {"suit", "hostile", "partly", "cold"}, "arms": {"suit", "rise", "least"}, "services": {"suit", "low", "steep", "rise"},
}


def goals(cfg: dict) -> list[dict]:
    """National goals (§5.3): what each measures and its thresholds."""
    out = []
    icons = json.loads((OUT.parents[1] / "icons" / "ui.json").read_text(encoding="utf-8"))
    terms = json.loads((OUT.parents[1] / "text" / "terms_tr.json").read_text(encoding="utf-8"))["terms"]
    for key, g in cfg.items():
        fields = {"measure", "area", "icon", "tip", "name_tr", "text_tr", "help_tr", "numbers"}
        if g.get("measure") == "land":
            fields |= {"text_sea_tr", "help_sea_tr"}
        if set(g) != fields:
            raise BuildError(f"goals.{key}: needs exactly {sorted(fields)}, got {sorted(g)}")
        if g["measure"] not in GOAL_NUMBERS or any(o["measure"] == g["measure"] for o in out):
            raise BuildError(f"goals.{key}: unknown or repeated measure '{g['measure']}'")
        if g["area"] not in GOAL_AREAS:
            raise BuildError(f"goals.{key}: area must be one of {GOAL_AREAS}")
        if set(g["numbers"]) != GOAL_NUMBERS[g["measure"]]:
            raise BuildError(f"goals.{key}.numbers: needs exactly {sorted(GOAL_NUMBERS[g['measure']])}")
        if g["icon"] not in icons:
            raise BuildError(f"goals.{key}: no icon '{g['icon']}' in ui.json")
        if g["tip"] not in terms:
            raise BuildError(f"goals.{key}: no term '{g['tip']}' in terms_tr.json")
        out.append({"key": key, **g})
    return out


def main() -> int:
    cfg = tomllib.loads((HERE / "politics_2027.toml").read_text(encoding="utf-8"))
    name_sets = {**world.name_sets(), **cfg.pop("names")}
    elections = cfg.pop("elections", {})
    drafts = {t: d for t, d in world.drafts().items() if t not in cfg}
    for t, d in drafts.items():
        cfg[t] = world.politics(t, d)
        if d["next"] and t not in elections:
            elections[t] = {"next": d["next"], "term": d["term"], "decides": d["decides"]}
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
    inst_cfg = tomllib.loads((HERE / "institutions_2027.toml").read_text(encoding="utf-8"))
    chambers = world.chambers()
    for t, d in drafts.items():
        inst_cfg.setdefault(t, world.institutions(t, d, chambers))
    inst = institutions(inst_cfg, playable)
    for c in out:
        c["institutions"] = inst[c["tag"]]
        c["election"] = election(c["tag"], elections.get(c["tag"]))
        if c["election"] and not c["blocs"]:
            c["blocs"] = draft_blocs(c["leader"]["ideology"])
        held = [b.get("seats") for b in c["blocs"]]
        if any(h is not None for h in held):
            total = c["institutions"]["legislature"]["seats"]
            if not all(isinstance(h, int) and h >= 0 for h in held) or sum(held) != total:
                raise BuildError(f"{c['tag']}: the camps' seats {held} must be given for all and add up to {total}")
    used = {c["names"] for c in out}
    # an issue every country shares; a policy on a local issue would need a country filter
    common = set.intersection(*({i["key"] for i in c["opinion"]["issues"]} for c in society_doc["countries"]))
    pol_cfg = tomllib.loads((HERE / "policies_2027.toml").read_text(encoding="utf-8"))
    areas = pol_cfg.pop("areas")
    # a country keeps its line in policies_2027.txt when its politics are written by hand;
    # a start_in here wins over it
    for key, levels in world.policy_starts(world.drafts()).items():
        table = pol_cfg[key].setdefault("start_in", {})
        written = {t for tags in table.values() for t in tags}
        for t, lv in sorted(levels.items()):
            if lv != pol_cfg[key].get("start", 0) and t not in written:
                table.setdefault(str(lv), []).append(t)
    pols = policies(pol_cfg, areas, common, {k for keys in society.values() for k in keys}, set(playable))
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
        "areas": [{"key": k, "name_tr": v} for k, v in areas.items()],
        "policies": pols,
        "actions": acts,
        "speech": speech(tomllib.loads((HERE / "speech_2027.toml").read_text(encoding="utf-8")), common,
                         {p["key"]: len(p["levels"]) for p in pols}),
        "leader_traits": leader_traits(tomllib.loads((HERE / "leaders_2027.toml").read_text(encoding="utf-8"))),
    }
    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps(doc, ensure_ascii=False, separators=(",", ":")), encoding="utf-8")
    GOALS_OUT.write_text(json.dumps({"goals": goals(tomllib.loads((HERE / "goals_2027.toml").read_text(encoding="utf-8")))},
                                    ensure_ascii=False, separators=(",", ":")), encoding="utf-8")

    print(f"{'tag':4} {'elec':>4} {'pres':>4} {'cour':>4} {'coal':>4}  strongest elites                  blocs")
    for c in out:
        r = c["regime"]
        top = sorted(c["elites"].items(), key=lambda kv: -kv[1]["power"])[:3]
        print(f"{c['tag']:4} {r['elections']:4.2f} {r['press']:4.2f} {r['courts']:4.2f} {r['coalition']:4.2f}  "
              f"{', '.join(f'{k} {v['power']:.2f}' for k, v in top):34} {len(c['blocs'])}")
    for a in areas:
        print(f"area {a:12} {', '.join(f"{p['key']}({len(p['levels'])})" for p in pols if p['area'] == a)}")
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
