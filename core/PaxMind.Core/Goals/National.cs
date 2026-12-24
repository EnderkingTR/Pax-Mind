using PaxMind.Core.Buildings;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;
using PaxMind.Core.Military;
using PaxMind.Core.People;

namespace PaxMind.Core.Goals;

/// <summary>A goal a country has set itself: where it stood and what it has to reach.</summary>
/// <param name="About">The country or the claim the goal is about, or -1.</param>
public sealed record Goal(string Key, double Start, double Target, int About = -1);

public enum Grade { Missed, Partly, Met }

/// <summary>Where a goal stands today.</summary>
/// <param name="Share">Way covered from the start to the target, 0..1.</param>
/// <param name="Rank">Place among the <paramref name="Of"/> countries by change since the start, 1 = best; 0 where there is none.</param>
public sealed record Progress(double Value, double Share, Grade Grade, int Rank, int Of);

/// <summary>
/// National goals (§5.3): which of them suit a country, what each asks of it, and how far it has
/// come. All of it is worked out from the world as it is; nothing here changes it.
/// </summary>
public static class National
{
    /// <summary>The horizon the targets are set for in a game without an end.</summary>
    public const int LongTerm = 25;

    /// <summary>Goals a country chooses.</summary>
    public const int Chosen = 3;

    public static bool Counts(WorldState world, int c) => world.Politics.Has(c) && world.Economy.Has(c) && world.Society.Has(c);

    // ---- measuring -------------------------------------------------------------------------

    /// <summary>The number behind a measure that needs no goal to be read.</summary>
    public static double Raw(WorldState world, Chronicle? past, GoalKind kind, int c)
    {
        var e = world.Economy.Of(c);
        switch (kind)
        {
            case GoalKind.Income: return world.Economy.GdpPerPerson(c, world.Society.Population(c));
            case GoalKind.Debt: return e.Debt;
            case GoalKind.Jobs: return e.Unemployment;
            case GoalKind.Prices: return e.Inflation;
            case GoalKind.Support: return past is { Weeks: > 0 } ? past.Approval[c] / past.Weeks : world.Society.MeanApproval(c);
            case GoalKind.Trust: return world.Society.Mean(c, Opinion.Trust);
            case GoalKind.Respect:
                var watching = Watching(world, c);
                return watching.Count == 0 ? 0 : watching.Average(x => world.Diplomacy.Opinion(x, c));
            case GoalKind.Treaties: return world.Diplomacy.TreatiesOf(c).Count();
            case GoalKind.Peace: return past is { Weeks: > 0 } ? (double)past.War[c] / past.Weeks : 0;
            case GoalKind.Neutral: return Powers(world, c).Select(p => world.Diplomacy.Opinion(p, c)).DefaultIfEmpty(0).Min();
            case GoalKind.Arms: return Construction.KitCapacity(world, c);
            case GoalKind.Services:
                if (world.Buildings is not { } b) return 0;
                int hospital = b.Definition.Find("hospital")!.Index, university = b.Definition.Find("university")!.Index;
                double sum = 0, people = 0;
                foreach (int p in world.Contacts.Owned(c))
                {
                    double here = world.Society.ProvincePopulation(p);
                    sum += here * (Construction.Working(world, p, hospital) + Construction.Working(world, p, university)) / 2;
                    people += here;
                }
                return people > 0 ? sum / people : 0;
            default: throw new ArgumentOutOfRangeException(nameof(kind), $"{kind} is measured by a goal");
        }
    }

    /// <summary>What a goal is measured by today.</summary>
    public static double Value(WorldState world, Chronicle past, GoalDef def, Goal goal, int c)
    {
        switch (def.Kind)
        {
            case GoalKind.Rival: return Ratio(world.Economy.Of(c).Gdp, world.Economy.Of(goal.About).Gdp);
            case GoalKind.Army: return Ratio(Armies.Weight(world, c), Armies.Weight(world, goal.About));
            case GoalKind.Land:
                var claim = world.Crises.Claim(goal.About);
                var land = LandOf(world, claim);
                if (land.Count == 0) return world.Crises.Status(claim.Index) == ClaimStatus.Recognised ? 1 : 0;
                return (double)land.Count(p => world.Provinces.Owner(p) == c) / land.Count;
            case GoalKind.Borders: return Whole(world, c);
            default: return Raw(world, past, def.Kind, c);
        }
    }

    private static double Ratio(double a, double b) => b > 0 ? a / b : 2;

    /// <summary>How far the goal has come. <paramref name="rank"/>: also find the country's place in the world, which looks at every country.</summary>
    public static Progress Of(WorldState world, Chronicle past, GoalDef def, Goal goal, int c, bool rank = true)
    {
        double v = Value(world, past, def, goal, c);
        double share;
        var grade = Grade.Missed;
        switch (def.Kind)
        {
            case GoalKind.Peace:
                share = 1 - Math.Min(1, v / Math.Max(1e-9, 2 * def["partly"]));
                grade = v <= 0 ? Grade.Met : v <= def["partly"] ? Grade.Partly : Grade.Missed;
                break;
            case GoalKind.Neutral:
                // the pact and the war decide; the coldest of the powers says how close the country has come to taking sides
                bool free = Pacts(world, c) == 0 && !world.Wars.AtWar(c) && Raw(world, past, GoalKind.Peace, c) <= def["partly"];
                share = !free ? 0 : Math.Clamp((v + 1) / (goal.Target + 1), 0, 1);
                grade = !free ? Grade.Missed : v >= goal.Target ? Grade.Met : Grade.Partly;
                break;
            case GoalKind.Support:
                share = Math.Clamp(v / goal.Target, 0, 1);
                grade = v >= goal.Target ? Grade.Met : v >= goal.Target - def["partly"] ? Grade.Partly : Grade.Missed;
                break;
            case GoalKind.Borders:
                // land lost since weighs as much as land not won back
                share = goal.Start >= 1 ? Math.Max(0, v) : Math.Clamp((v - goal.Start) / (1 - goal.Start), 0, 1);
                grade = v >= 1 ? Grade.Met : goal.Start < 1 && share >= 0.5 ? Grade.Partly : Grade.Missed;
                break;
            case GoalKind.Land:
                share = v;
                grade = v >= 1 ? Grade.Met : v > 0 || world.Crises.Status(goal.About) == ClaimStatus.Recognised ? Grade.Partly : Grade.Missed;
                if (grade == Grade.Partly) share = Math.Max(share, 0.5);
                break;
            default:
                share = goal.Target == goal.Start ? 1 : Math.Clamp((v - goal.Start) / (goal.Target - goal.Start), 0, 1);
                grade = share >= 1 ? Grade.Met : share >= 0.5 ? Grade.Partly : Grade.Missed;
                break;
        }
        var (place, of) = rank && Chronicle.Ranked(def.Kind) ? Rank(world, past, def.Kind, c) : (0, 0);
        return new Progress(v, share, grade, place, of);
    }

    /// <summary>The country's place in the world by what has changed since the start (approval: by its average), 1 = best.</summary>
    public static (int Rank, int Of) Rank(WorldState world, Chronicle past, GoalKind kind, int c)
    {
        double Change(int x)
        {
            double now = Raw(world, past, kind, x), then = past.Start[kind][x];
            return kind switch
            {
                GoalKind.Income => then > 0 ? now / then : 0,
                GoalKind.Debt or GoalKind.Jobs or GoalKind.Prices => then - now,
                GoalKind.Support => now,
                _ => now - then,
            };
        }
        double ours = Change(c);
        int better = 0, of = 0;
        for (int x = 0; x < world.Map.CountryCount; x++)
        {
            if (!Counts(world, x)) continue;
            of++;
            if (x != c && Change(x) > ours + 1e-9) better++;
        }
        return (better + 1, of);
    }

    // ---- choosing --------------------------------------------------------------------------

    /// <summary>The goals that suit a country as it stands, best first, with the numbers they ask for.</summary>
    /// <param name="years">Length of the term; 0 = no end.</param>
    public static List<(GoalDef Def, Goal Goal, double Suit)> Offer(WorldState world, GoalDefinition defs, int c, int years)
    {
        if (years <= 0) years = LongTerm;
        var list = new List<(GoalDef, Goal, double)>();
        foreach (var d in defs.Goals)
            if (Set(world, d, c, years) is { } g) list.Add((d, g.Goal, g.Suit));
        list = [.. list.OrderByDescending(x => x.Item3).ThenBy(x => x.Item1.Index)];
        // the first ones, which a player may simply accept, are not all of one kind
        var first = list.DistinctBy(x => x.Item1.Area).Take(Chosen).ToList();
        return [.. first, .. list.Except(first)];
    }

    /// <summary>What a goal asks of this country in this many years, or null if it makes no sense here.</summary>
    private static (Goal Goal, double Suit)? Set(WorldState world, GoalDef d, int c, int years)
    {
        double Now() => Raw(world, null, d.Kind, c);
        double span = (double)years / LongTerm;
        switch (d.Kind)
        {
            case GoalKind.Income:
            {
                double now = Now();
                return (new Goal(d.Key, now, now * Heading(world, c, years) * (1 + d["margin"] * span)), d["suit"]);
            }
            case GoalKind.Rival:
            {
                double ours = world.Economy.Of(c).Gdp * Heading(world, c, years) * (1 + d["margin"] * span);
                var (who, at) = Ahead(world, c, d, x => world.Economy.Of(x).Gdp, x => ours / (world.Economy.Of(x).Gdp * Heading(world, x, years)));
                return who < 0 ? null : (new Goal(d.Key, at, 1, who), d["suit"]);
            }
            case GoalKind.Army:
            {
                if (world.Army is null) return null;
                double ours = Armies.Weight(world, c);
                var (who, at) = Ahead(world, c, d, x => Armies.Weight(world, x), x => ours / Armies.Weight(world, x));
                return who < 0 ? null : (new Goal(d.Key, at, 1, who), d["suit"]);
            }
            case GoalKind.Prices:
            {
                // what can bring it down for good: steady money (§6.9.2) and power plants (§6.18)
                double now = Now(), drop = d["reach"] * (Buildings.Construction.InflationRoom(world, c) + Economy.EconomyModel.SettledRoom(world, c, years, d["tighter"]));
                if (now < d["from"] || drop < d["least"] * now) return null;
                return (new Goal(d.Key, now, now - drop), Math.Min(0.95, d["suit"] + (now - d["from"]) * d["steep"]));
            }
            case GoalKind.Jobs:
            {
                // what schools and labour law can bring down for good (§6.9.3)
                double now = Now(), drop = d["reach"] * Economy.EconomyModel.JobsRoom(world, c, years);
                if (now < d["from"] || drop < d["least"] * now) return null;
                return (new Goal(d.Key, now, now - drop), Math.Min(0.95, d["suit"] + (now - d["from"]) * d["steep"]));
            }
            case GoalKind.Debt:
            {
                double now = Now();
                if (now < d["from"]) return null;
                return (new Goal(d.Key, now, Math.Max(d["floor"], now * (1 - d["cut"] * Math.Sqrt(span)))), Math.Min(0.95, d["suit"] + (now - d["from"]) * d["steep"]));
            }
            case GoalKind.Support:
            {
                double now = Now();
                return (new Goal(d.Key, now, Math.Clamp(now + d["rise"], d["least"], d["most"])), d["suit"] + Math.Max(0, d["low"] - now) * d["steep"]);
            }
            case GoalKind.Trust or GoalKind.Services:
            {
                if (d.Kind == GoalKind.Services && world.Buildings is null) return null;
                double now = Now();
                return (new Goal(d.Key, now, now + d["rise"] * (d.Kind == GoalKind.Trust ? 1 : Math.Sqrt(span))), d["suit"] + Math.Max(0, d["low"] - now) * d["steep"]);
            }
            case GoalKind.Respect:
            {
                double now = Now();
                return (new Goal(d.Key, now, Math.Min(0.95, now + d["rise"])), d["suit"] + Math.Max(0, -now) * d["steep"]);
            }
            case GoalKind.Treaties:
            {
                double now = Now();
                return (new Goal(d.Key, now, now + Math.Max(d["rise"], Math.Round(now * d["share"]))), now <= d["few"] ? d["suit"] : d["suit"] / 2);
            }
            case GoalKind.Arms:
            {
                double now = Now();
                if (now < d["least"]) return null;
                return (new Goal(d.Key, now, now * (1 + d["rise"] * Math.Sqrt(span))), d["suit"]);
            }
            case GoalKind.Land:
            {
                // the claim of the most weight; of two alike, the one against the weaker
                var best = world.Crises.ClaimsOf(c).Where(x => x.Claimant == c && world.Crises.Status(x.Index) == ClaimStatus.Active && (x.Cede || LandOf(world, x).Count == 0))
                    .Select(x => (Claim: x, Suit: x.Kind switch { ClaimKind.Symbolic => d["symbolic"], ClaimKind.Historic => d["historic"], _ => d["core"] }))
                    .OrderByDescending(x => x.Suit).ThenByDescending(x => LandOf(world, x.Claim).Count > 0).ThenBy(x => Armies.Weight(world, x.Claim.Against)).ThenBy(x => x.Claim.Index)
                    .FirstOrDefault();
                return best.Claim is null ? null : (new Goal(d.Key, 0, 1, best.Claim.Index), best.Suit);
            }
            case GoalKind.Borders:
            {
                double held = Whole(world, c);
                bool wanted = world.Crises.ClaimsOf(c).Any(x => x.Against == c && world.Crises.Status(x.Index) == ClaimStatus.Active && (x.Whole || x.Provinces.Count > 0));
                if (Home(world, c).Count == 0 || held >= 1 && !wanted) return null;
                return (new Goal(d.Key, held, 1), held < 1 ? d["occupied"] : d["suit"]);
            }
            case GoalKind.Peace:
            {
                int region = world.Diplomacy.Definition.Region(c);
                bool tense = world.Wars.AtWar(c) || world.Crises.ClaimsOf(c).Any(x => world.Crises.Status(x.Index) == ClaimStatus.Active)
                    || Enumerable.Range(0, world.Map.CountryCount).Any(x => x != c && region >= 0 && Counts(world, x) && world.Diplomacy.Definition.Region(x) == region && world.Diplomacy.Opinion(x, c) < d["hostile"]);
                return tense ? (new Goal(d.Key, 0, 0), d["suit"]) : null;
            }
            case GoalKind.Neutral:
                if (world.Diplomacy.Definition.IsPower(c) || Pacts(world, c) > 0 || world.Diplomacy.Definition.InEu(c) || Now() < d["hostile"]) return null;
                return (new Goal(d.Key, Now(), d["cold"]), d["suit"]);
            default: return null;
        }
    }

    /// <summary>The country just ahead by a measure that could be caught: <paramref name="reach"/> says how close one may come; one of the region first.</summary>
    private static (int Who, double At) Ahead(WorldState world, int c, GoalDef d, Func<int, double> size, Func<int, double> reach)
    {
        double ours = size(c);
        int region = world.Diplomacy.Definition.Region(c);
        var ahead = Enumerable.Range(0, world.Map.CountryCount).Where(x => x != c && Counts(world, x) && size(x) > ours)
            .Select(x => (Who: x, Reach: reach(x), Near: region >= 0 && world.Diplomacy.Definition.Region(x) == region))
            .Where(x => x.Reach >= d["least"] && x.Reach <= d["most"]).ToList();
        if (ahead.Count == 0) return (-1, 0);
        int who = ahead.OrderByDescending(x => x.Near).ThenByDescending(x => x.Reach).ThenBy(x => x.Who).First().Who;
        return (who, ours / size(who));
    }

    /// <summary>How many times larger the economy would be in so many years with nothing changed (§6.9.1: growth slows as a country gets ahead of the world).</summary>
    public static double Heading(WorldState world, int c, int years)
    {
        var s = world.Economy.Start(c);
        double ahead = (s.Trend - EconomyModel.WorldPace) / EconomyModel.CatchUpPull * (1 - Math.Exp(-EconomyModel.CatchUpPull / 100 * years));
        return Math.Exp(EconomyModel.WorldPace / 100 * years + ahead);
    }

    // ---- who and what ----------------------------------------------------------------------

    private static IEnumerable<int> Powers(WorldState world, int c)
        => Enumerable.Range(0, world.Map.CountryCount).Where(x => x != c && world.Diplomacy.Definition.IsPower(x));

    /// <summary>Those whose view of the country counts: its region and the great powers.</summary>
    public static IReadOnlyList<int> Watching(WorldState world, int c)
    {
        var d = world.Diplomacy.Definition;
        int region = d.Region(c);
        return [.. Enumerable.Range(0, world.Map.CountryCount).Where(x => x != c && (d.IsPower(x) || region >= 0 && d.Region(x) == region && Counts(world, x)))];
    }

    /// <summary>Security treaties with great powers.</summary>
    public static int Pacts(WorldState world, int c)
        => world.Diplomacy.TreatiesOf(c).Count(t => t.Kind == TreatyKind.Security && world.Diplomacy.Definition.IsPower(t.Other(c)));

    /// <summary>The provinces a claim is for; none for one at sea.</summary>
    public static IReadOnlyList<int> LandOf(WorldState world, ClaimDef claim)
        => claim.Whole ? world.Contacts.OwnedAtStart(claim.Against) : claim.Provinces;

    /// <summary>What the country owned when the scenario began.</summary>
    public static IReadOnlyList<int> Home(WorldState world, int c) => world.Contacts.OwnedAtStart(c);

    /// <summary>Share of that land the country owns and controls today, 0..1.</summary>
    public static double Whole(WorldState world, int c)
    {
        var home = Home(world, c);
        if (home.Count == 0) return 0;
        double held = home.Sum(p => world.Provinces.Owner(p) == c && world.Provinces.Controller(p) == c ? 1 - world.Provinces.OccupiedShare(p) : 0);
        return held >= home.Count - 1e-6 ? 1 : held / home.Count;
    }
}
