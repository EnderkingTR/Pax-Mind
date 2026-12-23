using PaxMind.Core.Conflict;
using PaxMind.Core.Military;

namespace PaxMind.Core.Diagnostics;

/// <summary>One broken rule: what, first seen on which day, and about whom.</summary>
public sealed record Finding(string Code, int Day, string Detail);

/// <summary>
/// Things that should never happen, checked every day of a headless game (§10.6): units left on
/// land they may not be on, with no way home or stuck on the road; sieges no one is making;
/// provinces still occupied in peace; numbers out of range; motions past due; wars with no end.
/// Each problem is reported once, on the day it is first seen (or has lasted long enough to be one).
/// </summary>
public sealed class Audit
{
    private readonly Dictionary<string, int> _since = [];
    private readonly HashSet<string> _reported = [];
    public List<Finding> Findings { get; } = [];

    /// <summary>Days a unit may stand on land it may not enter before it counts as stranded.</summary>
    public int StrandedDays { get; init; } = 14;

    private void Report(string code, string key, int day, string detail)
    {
        if (_reported.Add(code + "|" + key)) Findings.Add(new Finding(code, day, detail));
    }

    /// <summary>True once the condition has held for <paramref name="days"/> days in a row.</summary>
    private bool Lasts(string key, bool now, int day, int days)
    {
        if (!now) { _since.Remove(key); return false; }
        if (!_since.TryGetValue(key, out int from)) _since[key] = from = day;
        return day - from >= days;
    }

    public void Day(WorldState w)
    {
        int day = w.Day;
        var map = w.Map;
        string Tag(int c) => c >= 0 && c < map.CountryCount ? map.Countries[c].Tag : c.ToString();
        string P(int p) => p > 0 && p <= map.ProvinceCount ? $"{map.Province(p).Name} ({p})" : p > 0 && p <= map.PlaceCount ? $"{map.Sea(p).Name} ({p})" : p.ToString();

        if (w.Army is { } army)
        {
            for (int c = 0; c < map.CountryCount; c++)
            {
                var units = army.Of(c);
                if (units.Count == 0) continue;
                var entry = Moves.Entry(w, c);
                double cap = Armies.MoraleCap(w, c);
                foreach (var u in units)
                {
                    string who = $"{Tag(c)} unit {u.Id} at {P(u.Location)}";
                    if (u.Location <= 0 || u.Location > map.PlaceCount || (!map.IsSea(u.Location) && !map.Province(u.Location).Playable))
                    {
                        Report("unit-bad-place", $"{u.Id}", day, who);
                        continue;
                    }
                    if (!Ok(u.Men, 0, u.Full * 1.0001) || !Ok(u.Morale, 0, 1) || !Ok(u.Equipment, 0, 1) || !Ok(u.Training, 0, 1))
                        Report("unit-numbers", $"{u.Id}", day, $"{who}: men {u.Men:F0}/{u.Full:F0} morale {u.Morale:F2} kit {u.Equipment:F2} training {u.Training:F2}");
                    int holder = w.Provinces.Controller(u.Location);
                    bool foreign = holder >= 0 && !entry[holder];
                    if (Lasts($"stranded|{u.Id}", foreign && !u.Moving, day, StrandedDays))
                        Report("unit-stranded", $"{u.Id}", day, $"{who}, held by {Tag(holder)}, has stood {StrandedDays}+ days on land it may not enter");
                    if (Lasts($"homeless|{u.Id}", foreign && !u.Moving && Moves.FindPath(w, c, u.Location, p => w.Provinces.Controller(p) == c) is null, day, 2))
                        Report("unit-no-way-home", $"{u.Id}", day, $"{who}, held by {Tag(holder)}: no path home; {Tag(c)} holds "
                            + $"{Enumerable.Range(1, map.ProvinceCount).Count(p => w.Provinces.Controller(p) == c)} provinces, owns "
                            + $"{Enumerable.Range(1, map.ProvinceCount).Count(p => w.Provinces.Owner(p) == c)}");
                    if (Lasts($"stuck|{u.Id}", u.Moving && day > u.NextHop + 30, day, 0))
                        Report("unit-stuck-on-road", $"{u.Id}", day, $"{who}: next hop due day {u.NextHop}, path {string.Join(",", u.Path)}");
                    if (u.InBattle && !w.Wars.AtWar(c))
                        Report("unit-battle-in-peace", $"{u.Id}", day, who);
                }
            }

            // a siege needs someone besieging: a unit at war with whoever holds the province
            foreach (var (p, _) in w.Wars.Sieges)
            {
                int holder = w.Provinces.Controller(p);
                bool besieged = Enumerable.Range(0, map.CountryCount)
                    .Any(c => Moves.Hostile(w, c, holder) && army.Of(c).Any(u => u.Location == p));
                if (Lasts($"siege|{p}", !besieged, day, 7))
                    Report("siege-without-besiegers", $"{p}|{holder}", day, $"{P(p)} held by {Tag(holder)}");
            }
        }

        // land taken in a war is held only while that war goes on (what was held at the start stays)
        for (int p = 1; p <= map.ProvinceCount; p++)
        {
            int owner = w.Provinces.Owner(p), holder = w.Provinces.Controller(p);
            if (owner == holder || owner < 0 || holder < 0 || holder == map.Province(p).StartController) continue;
            bool ofAWar = w.Wars.All.Any(x => x.Involves(holder) && w.Wars.Taken(x.Id).ContainsKey(p));
            if (Lasts($"occupied|{p}", !ofAWar, day, 2))
                Report("occupied-in-peace", $"{p}|{holder}", day, $"{P(p)} owned by {Tag(owner)}, held by {Tag(holder)}, taken in no war going on");
        }

        foreach (var m in w.Wars.Motions)
            if (day > m.Due + 2) Report("motion-overdue", $"{m.Id}", day, $"{Tag(m.Country)} against {Tag(m.Target)}, due day {m.Due}");
        foreach (var war in w.Wars.All)
            if (war.Mediation is { } md && (war.Involves(md.By) || day - md.Day > 40)) Report("mediation-stale", $"{war.Id}", day, $"{Tag(md.By)} between {Tag(war.Attacker)} and {Tag(war.Defender)} since day {md.Day}");
        foreach (var war in w.Wars.All)
            if (day - war.Start > 3 * 365) Report("war-endless", $"{war.Id}", day, $"{Tag(war.Attacker)} vs {Tag(war.Defender)} since day {war.Start}");

        // buildings (§6.18): levels within bounds, sites only on the builder's land and moving on
        if (w.Buildings is { } b)
        {
            for (int p = 1; p <= map.ProvinceCount; p++)
                foreach (var t in b.Definition.Types)
                    if (b.Level(p, t.Index) < 0 || b.Level(p, t.Index) > b.Definition.Most(p, t))
                        Report("building-level", $"{p}|{t.Key}", day, $"{P(p)}: {t.Key} level {b.Level(p, t.Index)}");
            for (int c = 0; c < map.CountryCount; c++)
            {
                foreach (var pr in b.Projects(c))
                {
                    string site = $"{Tag(c)} {b.Definition.Types[pr.Type].Key} in {P(pr.Province)}, {pr.Left} of {pr.Days} days left";
                    if (w.Provinces.Owner(pr.Province) != c) Report("site-abroad", $"{c}|{pr.Province}", day, site);
                    if (pr.Left <= 0 || pr.Left > pr.Days || !double.IsFinite(pr.Price)) Report("site-numbers", $"{c}|{pr.Province}|{pr.Type}", day, site);
                }
                if (b.Projects(c).Count > 0 && Buildings.Construction.Spending(w, c) > 1.5 * b.Definition.Settings.Capacity)
                    Report("site-overspending", Tag(c), day, $"{Tag(c)}: {Buildings.Construction.Spending(w, c):F2}% of GDP a year");
            }
        }

        for (int c = 0; c < map.CountryCount; c++)
        {
            if (!w.Politics.Has(c)) continue;
            if (!double.IsFinite(w.Society.MeanApproval(c))) Report("nan-approval", Tag(c), day, Tag(c));
            var e = w.Economy.Of(c);
            if (!double.IsFinite(e.Growth) || !double.IsFinite(e.Inflation) || !double.IsFinite(e.Debt))
                Report("nan-economy", Tag(c), day, $"{Tag(c)}: growth {e.Growth} inflation {e.Inflation} debt {e.Debt}");
        }
    }

    private static bool Ok(double v, double lo, double hi) => double.IsFinite(v) && v >= lo - 1e-9 && v <= hi + 1e-9;
}
