using PaxMind.Core.Modifiers;
using PaxMind.Core.People;

namespace PaxMind.Core.Politics;

/// <summary>How a policy change becomes law in a country (§6.13).</summary>
public enum Route
{
    /// <summary>The executive decides alone; it takes effect after <see cref="Legislatures.DecreeDays"/>.</summary>
    Decree,
    /// <summary>An advisory chamber is heard first, which takes its debate time; it cannot block.</summary>
    Consultation,
    /// <summary>A bill: debated, then voted on by seat; vetoes and courts may follow.</summary>
    Law,
}

public enum BillStage
{
    /// <summary>Waiting for its date: a decree being drafted, a bill being debated or heard.</summary>
    Pending,
    /// <summary>Passed by the legislature, waiting for the executive's signature; it may be vetoed.</summary>
    Assent,
}

/// <summary>
/// A proposed change of one policy (§6.13), from the government or from a bloc in the legislature.
/// </summary>
/// <param name="Id">Unique within the country.</param>
/// <param name="Proposer">Index of the bloc that proposed it, or -1 for the government.</param>
/// <param name="Due">Day of the next step: the vote, enactment, or the end of the signature period.</param>
/// <param name="Misjudged">How the proposing leader misjudged it (§6.12); NaN if it is not judged.</param>
public sealed record Bill(int Id, int Policy, int Level, int Proposer, Route Route, int Day, int Due, BillStage Stage, Motive Motive, double Misjudged);

/// <summary>
/// The rules of decision making (§6.13): which route a change takes, how seats follow votes and
/// how blocs vote. Pure functions over the state; the legislature system and the commands use
/// them, and so do leaders weighing their options.
/// </summary>
public static class Legislatures
{
    /// <summary>Days a decree takes to draft and publish.</summary>
    public const int DecreeDays = 7;

    /// <summary>Days the executive has to sign or veto a bill it did not propose.</summary>
    public const int AssentDays = 30;

    /// <summary>A bloc votes against the other side's bill unless it gains at least this much from it.</summary>
    public const double PartyLine = 0.01;

    /// <summary>Weight of a change's general popularity (approval effects reaching everyone) in a bloc's stance.</summary>
    public const double Popularity = 0.5;

    /// <summary>
    /// Stance per point of GDP a change costs a year, for a camp at the market end; a statist camp
    /// does not count the cost. The government pays the bills, so its bloc counts it on top.
    /// </summary>
    public const double CostWeight = 0.01, GovernmentCost = 0.02;

    /// <summary>
    /// Weight of the elites' anger, times their power, in the government bloc's stance: a ruling party
    /// does not cut the army's money for the opposition where the army counts. Their thanks win no
    /// votes for the other side's bill: what the elites want the government can propose itself.
    /// </summary>
    public const double EliteWeight = 0.5;

    /// <summary>Chance per point of court independence and of rights cut that a court annuls a change.</summary>
    public const double CourtStrike = 0.6;

    public static Route RouteOf(CountryPolitics def, Policy policy) => def.Institutions.Legislature.Role switch
    {
        LegislatureRole.Full => policy.Law ? Route.Law : Route.Decree,
        LegislatureRole.Advisory => policy.Law ? Route.Consultation : Route.Decree,
        _ => Route.Decree,
    };

    /// <summary>Days from proposal to the next step.</summary>
    public static int Delay(CountryPolitics def, Route route) => route == Route.Decree ? DecreeDays : def.Institutions.Legislature.Debate;

    /// <summary>
    /// How much a camp with these views gains from a change of a policy: what the change's
    /// approval effects do to someone who thinks like it, what they do for the groups it speaks
    /// to, a share of what they do for everyone, and what it costs, which the market side minds
    /// more. The same data the people react to.
    /// </summary>
    public static double Stance(Policy policy, int from, int to, IReadOnlyList<double> ideology, int appealMask, IReadOnlyList<IdentityGroup> groups)
        => Value(policy.Levels[to].Effects, ideology, appealMask, groups) - Value(policy.Levels[from].Effects, ideology, appealMask, groups)
           - CostWeight * (1 + ideology[0]) * ExtraCost(policy, from, to);

    /// <summary>Yearly cost of the change, % of GDP.</summary>
    public static double ExtraCost(Policy policy, int from, int to) => policy.Levels[to].Cost - policy.Levels[from].Cost;

    private static double Value(IReadOnlyList<EffectSpec> effects, IReadOnlyList<double> ideology, int appealMask, IReadOnlyList<IdentityGroup> groups)
    {
        double v = 0;
        foreach (var e in effects)
        {
            if (e.Stat != Stat.Approval) continue;
            v += e.Lean[0] * ideology[0] + e.Lean[1] * ideology[1] + e.Lean[2] * ideology[2];
            if (e.Identities is null)
            {
                bool everyone = e.AgeMask == 0xFF && e.EducationMask == 0xFF && e.SettlementMask == 0xFF;
                v += Popularity * e.Value * (everyone ? 1 : 0.5);
            }
            else if (appealMask != 0)
            {
                for (int g = 0; g < groups.Count; g++)
                    if ((appealMask & 1 << g) != 0 && e.Identities.Contains(groups[g].Key)) { v += e.Value; break; }
            }
        }
        return v;
    }

    /// <summary>What a change does to the loyalty of the elites, each counted by its power in the country.</summary>
    public static double EliteStance(WorldState world, int country, Policy policy, int from, int to)
    {
        return Sum(policy.Levels[to].Effects) - Sum(policy.Levels[from].Effects);

        double Sum(IReadOnlyList<EffectSpec> effects)
        {
            double v = 0;
            foreach (var e in effects)
                if (e.Stat == Stat.Loyalty && e.Elite >= 0 && world.Politics.HasElite(country, (EliteKind)e.Elite))
                    v += e.Value * world.Politics.ElitePower(country, (EliteKind)e.Elite);
            return v;
        }
    }

    /// <summary>
    /// Whether a bloc would vote for a change. The proposer does. The government bloc follows the
    /// leader on the other side's bills, and minds the budget and the elites; other blocs vote by
    /// their stance, against the other side's bills unless they gain from them.
    /// </summary>
    public static bool VotesFor(WorldState world, int country, int bloc, Policy policy, int from, int to, int proposer)
    {
        var pol = world.Politics;
        var def = pol.Definition.For(country)!;
        bool governs = bloc == pol.GovernmentBloc(country);
        if (bloc == proposer || (proposer < 0 && governs)) return true;
        var views = governs ? pol.LeaderOf(country)!.Ideology : pol.BlocViews(country, bloc);
        double stance = Stance(policy, from, to, views, def.Blocs[bloc].AppealMask, world.Society.Definition.For(country)!.Identities);
        if (governs) stance += EliteWeight * Math.Min(0, EliteStance(world, country, policy, from, to)) - GovernmentCost * ExtraCost(policy, from, to);
        return stance > PartyLine;
    }

    /// <summary>Share of the seats that would vote for a change.</summary>
    public static double YesShare(WorldState world, int country, Policy policy, int from, int to, int proposer)
    {
        var seats = world.Politics.Seats(country);
        double yes = 0, total = 0;
        for (int b = 0; b < seats.Count; b++)
        {
            total += seats[b];
            if (seats[b] > 0 && VotesFor(world, country, b, policy, from, to, proposer)) yes += seats[b];
        }
        return total > 0 ? yes / total : 0;
    }

    /// <summary>True if a body with these views would block the change (Iran's Guardian Council).</summary>
    public static bool CouncilBlocks(Council council, Policy policy, int from, int to, IReadOnlyList<IdentityGroup> groups)
        => Stance(policy, from, to, council.Ideology, 0, groups) < -PartyLine;

    /// <summary>Chance that the courts annul a change: only one that raises a policy that cuts rights.</summary>
    public static double CourtChance(RegimeSettings regime, Policy policy, int from, int to)
        => to > from ? CourtStrike * regime.Courts * policy.Rights : 0;

    /// <summary>
    /// Seats from vote shares. Proportional: d'Hondt among the blocs above the threshold (all of
    /// them if none is). Majoritarian: the cube rule, which gives the winner a bonus. Mixed: half each.
    /// </summary>
    public static int[] Allocate(IReadOnlyList<double> votes, int seats, ElectoralSystem system, double threshold)
    {
        return system switch
        {
            ElectoralSystem.Proportional => DHondt(votes, seats, threshold),
            ElectoralSystem.Majoritarian => Cube(votes, seats),
            _ => Add(DHondt(votes, seats / 2, threshold), Cube(votes, seats - seats / 2)),
        };

        static int[] Add(int[] a, int[] b) => a.Select((x, i) => x + b[i]).ToArray();
    }

    private static int[] DHondt(IReadOnlyList<double> votes, int seats, double threshold)
    {
        var out_ = new int[votes.Count];
        bool any = votes.Any(v => v >= threshold);
        for (int s = 0; s < seats; s++)
        {
            int best = -1;
            double bestQ = -1;
            for (int b = 0; b < votes.Count; b++)
            {
                if (any && votes[b] < threshold) continue;
                double q = votes[b] / (out_[b] + 1);
                if (q > bestQ) { bestQ = q; best = b; }
            }
            if (best < 0) break;
            out_[best]++;
        }
        return out_;
    }

    private static int[] Cube(IReadOnlyList<double> votes, int seats)
    {
        var cubes = votes.Select(v => v * v * v).ToArray();
        double sum = cubes.Sum();
        var exact = cubes.Select(c => sum > 0 ? c / sum * seats : (double)seats / votes.Count).ToArray();
        var out_ = exact.Select(x => (int)Math.Floor(x)).ToArray();
        // largest remainders take what is left, ties to the earlier bloc
        foreach (int b in Enumerable.Range(0, votes.Count).OrderByDescending(b => exact[b] - out_[b]).ThenBy(b => b).Take(seats - out_.Sum()))
            out_[b]++;
        return out_;
    }
}
