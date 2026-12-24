using PaxMind.Core.Economy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Systems;

/// <summary>Moves elite loyalty once a month and settles coups and revolutions (§6.11).</summary>
public sealed class StabilitySystem : ISystem
{
    public string Name => "stability";

    public Schedule Schedule => Schedule.Monthly;

    public void Update(WorldState world, in SystemContext ctx, int country) => Stability.Step(world, ctx, country);
}

/// <summary>Chances of losing power within a year.</summary>
public readonly record struct Risk(double Coup, double Revolution)
{
    public double Total => 1 - (1 - Coup) * (1 - Revolution);
}

/// <summary>A ruler's outlook on its hold on power: yearly risks and the expected loyalty of each elite.</summary>
/// <param name="Loyalty">Per <see cref="EliteKind"/>: average loyalty over the period; 0 where the kind has no weight.</param>
public sealed record Assessment(Risk Risk, double[] Loyalty);

/// <summary>
/// The other half of selectorate theory (TASARIM.md §4.1, §6.11): a ruler must keep those who
/// hold up the state, not only the voters. Each elite's loyalty drifts towards its base plus
/// modifiers: policies, concessions, and general factors recreated each month (the economy for
/// business and unions, the leader's support for the army and the party, protests for the forces
/// that must face them). Powerful, disloyal armed forces may stage a coup; mass protests
/// topple a ruler when the forces will no longer shoot. Both are rolled once a month from the
/// seed, so a game replays the same, but the odds are shown and explained.
/// </summary>
public static class Stability
{
    /// <summary>Source key prefix of the general factors.</summary>
    public const string SourcePrefix = "elite:";

    /// <summary>Share of the gap to the target loyalty closed in a month.</summary>
    public const double LoyaltyRate = 0.25;

    /// <summary>Growth points lost per share of adults in the streets (5% protesting = -0.5).</summary>
    public const double ProtestDrag = 10;

    // coups: monthly chance = CoupChance * power * ((CoupFrom - loyalty) / CoupSpan)^2, more in chaos
    private const double CoupChance = 0.08, CoupFrom = 0.5, CoupSpan = 0.3, CoupChaos = 10;
    // revolutions: the streets (protest above RevolutionFrom) and the forces' defection
    private const double RevolutionChance = 0.5, RevolutionFrom = 0.05, RevolutionSpan = 0.10;
    private const double DefectFrom = 0.55, DefectSpan = 0.35, DefectFloor = 0.1;

    /// <summary>The elites that can take power by force.</summary>
    public static readonly EliteKind[] Armed = [EliteKind.Army, EliteKind.Security];

    private static readonly EliteKind[] Kinds = Enum.GetValues<EliteKind>();

    /// <summary>Loyalty a leader takes off an elite it fully distrusts.</summary>
    public const double DistrustWeight = 0.3;

    /// <summary>
    /// General factors on elite loyalty, as modifiers: what the economy, the leader's support among
    /// all adults and the protests do to each elite. Fade 0: recreated every month.
    /// </summary>
    public static List<Modifier> Factors(WorldState world, int country, double approval, double protest, Indicators? eco, int day)
    {
        var pol = world.Politics;
        var mods = new List<Modifier>();
        void Add(EliteKind k, string key, string label, double value)
        {
            if (pol.HasElite(country, k) && Math.Abs(value) >= 0.005)
                mods.Add(Modifier.OnElite($"{SourcePrefix}{PoliticsDefinition.EliteKey(k)}:{key}", label, (int)k, value, day, 0, 1));
        }

        Add(EliteKind.Army, "support", "Liderin halk desteği", Math.Clamp(0.3 * (approval - 0.45), -0.08, 0.08));
        Add(EliteKind.Party, "support", "Liderin halk desteği", Math.Clamp(0.4 * (approval - 0.45), -0.12, 0.12));
        Add(EliteKind.Army, "protest", "Sokak olayları", -1.5 * protest);
        Add(EliteKind.Security, "protest", "Protestoları bastırma yükü", -2.5 * protest);
        Add(EliteKind.Business, "protest", "Sokak olayları", -1.0 * protest);
        if (eco is { } e && world.Economy.Has(country))
        {
            var s = world.Economy.Start(country);
            double inflation = e.Inflation - s.Inflation, growth = e.Growth - s.Growth, jobs = e.Unemployment - s.Unemployment;
            Add(EliteKind.Business, "economy", "Ekonomi", Math.Clamp(-0.012 * inflation + 0.02 * growth - 0.01 * jobs, -0.25, 0.10));
            Add(EliteKind.Unions, "economy", "Fiyatlar ve işsizlik", Math.Clamp(-0.01 * inflation - 0.015 * jobs, -0.20, 0.08));
        }
        return mods;
    }

    /// <summary>Allocation-free equivalent of <see cref="Factors"/> for forecasting: adds directly into <paramref name="push"/>.</summary>
    internal static void AddFactors(WorldState world, int country, double approval, double protest, Indicators? eco, Span<double> push)
    {
        var pol = world.Politics;
        static void Add(PoliticsTable pol, int country, Span<double> push, EliteKind k, double value)
        {
            if (pol.HasElite(country, k) && Math.Abs(value) >= 0.005)
                push[(int)k] += value;
        }

        Add(pol, country, push, EliteKind.Army, Math.Clamp(0.3 * (approval - 0.45), -0.08, 0.08));
        Add(pol, country, push, EliteKind.Party, Math.Clamp(0.4 * (approval - 0.45), -0.12, 0.12));
        Add(pol, country, push, EliteKind.Army, -1.5 * protest);
        Add(pol, country, push, EliteKind.Security, -2.5 * protest);
        Add(pol, country, push, EliteKind.Business, -1.0 * protest);
        if (eco is { } e && world.Economy.Has(country))
        {
            var s = world.Economy.Start(country);
            double inflation = e.Inflation - s.Inflation, growth = e.Growth - s.Growth, jobs = e.Unemployment - s.Unemployment;
            Add(pol, country, push, EliteKind.Business, Math.Clamp(-0.012 * inflation + 0.02 * growth - 0.01 * jobs, -0.25, 0.10));
            Add(pol, country, push, EliteKind.Unions, Math.Clamp(-0.01 * inflation - 0.015 * jobs, -0.20, 0.08));
        }
    }

    /// <summary>Where an elite's loyalty heads with these modifiers at these strengths.</summary>
    private static double Target(WorldState world, int country, EliteKind kind, IReadOnlyList<Modifier> mods, Func<Modifier, double> strength)
    {
        double t = world.Politics.EliteBaseLoyalty(country, kind);
        foreach (var m in mods)
            if (m.Stat == Stat.Loyalty && m.Elite == (int)kind) t += m.Value * strength(m);
        return Math.Clamp(t, 0, 1);
    }

    /// <summary>Monthly chance that this elite tries a coup.</summary>
    public static double CoupChanceMonthly(double power, double loyalty, double protest)
    {
        double d = Math.Clamp((CoupFrom - loyalty) / CoupSpan, 0, 1);
        return Math.Min(0.5, CoupChance * power * d * d * (1 + CoupChaos * protest));
    }

    /// <summary>Monthly chance that protests bring the ruler down: the streets times the forces' defection.</summary>
    public static double RevolutionChanceMonthly(WorldState world, int country, double protest, Func<EliteKind, double> loyalty)
    {
        var pol = world.Politics;
        double street = Math.Clamp((protest - RevolutionFrom) / RevolutionSpan, 0, 1);
        if (street <= 0) return 0;
        double weight = 0, defect = 0;
        foreach (var k in Armed)
        {
            if (!pol.HasElite(country, k)) continue;
            double p = pol.ElitePower(country, k);
            weight += p;
            defect += p * Math.Clamp((DefectFrom - loyalty(k)) / DefectSpan, 0, 1);
        }
        double defection = weight > 0 ? defect / weight : 1;
        return RevolutionChance * street * (DefectFloor + (1 - DefectFloor) * defection);
    }

    private static double Yearly(double monthly) => 1 - Math.Pow(1 - monthly, 12);

    private static Risk RiskOf(WorldState world, int country, double protest, Func<EliteKind, double> loyalty)
    {
        var pol = world.Politics;
        double stay = 1;
        foreach (var k in Armed)
            if (pol.HasElite(country, k))
                stay *= 1 - CoupChanceMonthly(pol.ElitePower(country, k), loyalty(k), protest);
        return new Risk(Yearly(1 - stay), Yearly(RevolutionChanceMonthly(world, country, protest, loyalty)));
    }

    /// <summary>The risks as things stand today, for the interface.</summary>
    public static Risk Current(WorldState world, int country)
        => world.Politics.Has(country) && world.Society.Has(country)
            ? RiskOf(world, country, world.Society.MeanProtest(country), k => world.Politics.EliteLoyalty(country, k))
            : default;

    /// <summary>
    /// A ruler's forecast over <paramref name="days"/> days if the country had these modifiers and
    /// this opinion outlook: loyalty moves part of the way to its target, then the risks follow.
    /// </summary>
    /// <param name="distrust">Per <see cref="EliteKind"/>: how much the leader distrusts each elite; it sees them as less loyal (§6.12).</param>
    public static Assessment Assess(WorldState world, int country, IReadOnlyList<Modifier> mods, Outlook outlook, Indicators? eco, int day, int days,
        double[]? distrust = null)
    {
        var pol = world.Politics;
        Span<double> push = stackalloc double[PoliticsDefinition.EliteKinds];
        foreach (var m in mods)
            if (m.Stat == Stat.Loyalty && !m.Source.StartsWith(SourcePrefix, StringComparison.Ordinal))
                push[m.Elite] += m.Value * m.AverageStrength(day, days);
        foreach (var m in Factors(world, country, outlook.PeopleApproval, outlook.Protest, eco, day)) push[m.Elite] += m.Value;
        int months = Math.Max(1, days / 30);
        double lag = (1 - Math.Pow(1 - LoyaltyRate, months)) / (months * LoyaltyRate); // share of the gap left on average
        var loyalty = new double[PoliticsDefinition.EliteKinds];
        foreach (var k in Kinds)
        {
            if (!pol.HasElite(country, k)) continue;
            double target = Math.Clamp(pol.EliteBaseLoyalty(country, k) + push[(int)k], 0, 1);
            loyalty[(int)k] = target + (pol.EliteLoyalty(country, k) - target) * lag;
            if (distrust is not null) loyalty[(int)k] = Math.Max(0, loyalty[(int)k] - DistrustWeight * distrust[(int)k]);
        }
        return new Assessment(RiskOf(world, country, outlook.Protest, k => loyalty[(int)k]), loyalty);
    }

    /// <summary>Fast equivalent of <see cref="Assess"/> against a precomputed <see cref="ForecastBaseline"/>.</summary>
    internal static Assessment AssessDelta(WorldState world, int country, ForecastBaseline baseline,
        ReadOnlySpan<string> removeSources, IReadOnlyList<Modifier>? addedMods, Outlook outlook, Indicators? eco,
        int day, int days, double[]? distrust = null)
    {
        var pol = world.Politics;
        Span<double> push = stackalloc double[PoliticsDefinition.EliteKinds];
        baseline.BaseLoyaltyPush.AsSpan().CopyTo(push);
        if (removeSources.Length > 0)
        {
            var nonEco = baseline.NonEcoMods;
            var str = baseline.NonEcoStrength;
            for (int k = 0; k < nonEco.Count; k++)
            {
                var m = nonEco[k];
                if (m.Stat != Stat.Loyalty || m.Source.StartsWith(SourcePrefix, StringComparison.Ordinal)) continue;
                for (int r = 0; r < removeSources.Length; r++)
                    if (m.Source == removeSources[r]) { push[m.Elite] -= m.Value * str[k]; break; }
            }
        }
        if (addedMods is not null)
        {
            for (int k = 0; k < addedMods.Count; k++)
            {
                var m = addedMods[k];
                if (m.Stat == Stat.Loyalty && !m.Source.StartsWith(SourcePrefix, StringComparison.Ordinal))
                    push[m.Elite] += m.Value * m.AverageStrength(day, days);
            }
        }
        AddFactors(world, country, outlook.PeopleApproval, outlook.Protest, eco, push);
        int months = Math.Max(1, days / 30);
        double lag = (1 - Math.Pow(1 - LoyaltyRate, months)) / (months * LoyaltyRate);
        var loyalty = new double[PoliticsDefinition.EliteKinds];
        foreach (var k in Kinds)
        {
            if (!pol.HasElite(country, k)) continue;
            double target = Math.Clamp(pol.EliteBaseLoyalty(country, k) + push[(int)k], 0, 1);
            loyalty[(int)k] = target + (pol.EliteLoyalty(country, k) - target) * lag;
            if (distrust is not null) loyalty[(int)k] = Math.Max(0, loyalty[(int)k] - DistrustWeight * distrust[(int)k]);
        }
        return new Assessment(RiskOf(world, country, outlook.Protest, k => loyalty[(int)k]), loyalty);
    }

    /// <summary>
    /// How much more (or less) loyal an elite is on average over <paramref name="days"/> days if these
    /// modifiers come and those from <paramref name="removeSources"/> go: a leader's forecast.
    /// </summary>
    internal static double LoyaltyShift(WorldState world, int country, EliteKind kind, ReadOnlySpan<string> removeSources, IReadOnlyList<Modifier>? added, int day, int days)
    {
        if (!world.Politics.HasElite(country, kind)) return 0;
        double push = 0;
        if (added is not null)
            foreach (var m in added)
                if (m.Stat == Stat.Loyalty && m.Elite == (int)kind) push += m.Value * m.AverageStrength(day, days);
        if (removeSources.Length > 0)
            foreach (var m in world.Modifiers.Of(country))
                if (m.Stat == Stat.Loyalty && m.Elite == (int)kind && removeSources.Contains(m.Source)) push -= m.Value * m.AverageStrength(day, days);
        int months = Math.Max(1, days / 30);
        return push * (1 - (1 - Math.Pow(1 - LoyaltyRate, months)) / (months * LoyaltyRate));
    }

    /// <summary>Why an elite's loyalty is heading where it is: each cause and its effect now, largest first.</summary>
    public static IReadOnlyList<Reason> Reasons(WorldState world, int country, EliteKind kind)
    {
        var sums = new Dictionary<string, (string Label, double Sum)>();
        foreach (var m in world.Modifiers.Of(country))
        {
            if (m.Stat != Stat.Loyalty || m.Elite != (int)kind) continue;
            double v = m.Value * m.Strength(world.Day);
            sums[m.Source] = (m.LabelTr, (sums.TryGetValue(m.Source, out var old) ? old.Sum : 0) + v);
        }
        return sums.Select(kv => new Reason(kv.Key, kv.Value.Label, kv.Value.Sum))
            .OrderByDescending(r => Math.Abs(r.Effect)).ThenBy(r => r.Source, StringComparer.Ordinal).ToList();
    }

    /// <summary>Where an elite's loyalty is heading now.</summary>
    public static double LoyaltyTarget(WorldState world, int country, EliteKind kind)
        => Target(world, country, kind, world.Modifiers.Of(country), m => m.Strength(world.Day));

    /// <summary>One month: refresh the general factors, move loyalty, then roll for a revolution and coups.</summary>
    internal static void Step(WorldState world, in SystemContext ctx, int country)
    {
        var pol = world.Politics;
        var soc = world.Society;
        if (!pol.Has(country) || !soc.Has(country)) return;
        int day = world.Day;
        double protest = soc.MeanProtest(country);
        var mods = world.Modifiers.ListOf(country);
        mods.RemoveAll(m => m.Source.StartsWith(SourcePrefix, StringComparison.Ordinal));
        mods.AddRange(Factors(world, country, soc.MeanApproval(country), protest,
            world.Economy.Has(country) ? world.Economy.Of(country) : null, day));
        foreach (var k in Kinds)
        {
            if (!pol.HasElite(country, k)) continue;
            double now = pol.EliteLoyalty(country, k);
            pol.SetLoyalty(country, k, now + LoyaltyRate * (LoyaltyTarget(world, country, k) - now));
        }

        // every roll is drawn every month, so the stream never depends on what happened
        var rng = ctx.Random(country, Rng.HashName("stability"));
        float revolutionRoll = rng.NextFloat();
        Span<float> coupRolls = stackalloc float[Armed.Length];
        for (int i = 0; i < Armed.Length; i++) coupRolls[i] = rng.NextFloat();

        if (revolutionRoll < RevolutionChanceMonthly(world, country, protest, k => pol.EliteLoyalty(country, k)))
        {
            Revolution(world, country, ref rng);
            return;
        }
        for (int i = 0; i < Armed.Length; i++)
        {
            var k = Armed[i];
            if (pol.HasElite(country, k) && coupRolls[i] < CoupChanceMonthly(pol.ElitePower(country, k), pol.EliteLoyalty(country, k), protest))
            {
                Coup(world, country, k, protest, ref rng);
                return;
            }
        }
    }

    private static Leader NewLeader(WorldState world, CountryPolitics def, IReadOnlyList<double> ideology, int origin, Rise rise, ref Rng rng)
    {
        var drawn = PoliticsTable.DrawLeader(world.Politics.Definition, def, ideology, origin, rise, ref rng);
        return drawn with { AgeAtStart = drawn.AgeAtStart - world.Day / 365, Since = world.Day }; // the panel adds the years since the start
    }

    private static void AddToPeople(WorldState world, int country, string source, string label, Stat stat, double value, int fade)
    {
        world.Modifiers.RemoveSource(country, source);
        world.Modifiers.Add(country, new Modifier(source, label, stat, value, [0, 0, 0], -1, CellSelector.All, world.Day, fade, 0));
    }

    /// <summary>The armed elite tries to take power. It wins more often when it is strong, the other armed elite weak or disloyal, and the streets in chaos.</summary>
    private static void Coup(WorldState world, int country, EliteKind plotter, double protest, ref Rng rng)
    {
        var pol = world.Politics;
        var def = pol.Definition.For(country)!;
        var other = plotter == EliteKind.Army ? EliteKind.Security : EliteKind.Army;
        double counter = pol.HasElite(country, other) ? pol.ElitePower(country, other) * pol.EliteLoyalty(country, other) : 0;
        double success = Math.Clamp(0.2 + 0.6 * pol.ElitePower(country, plotter) - 0.5 * counter + 2 * protest, 0.1, 0.9);
        var r = pol.Settings(country);
        string key = PoliticsDefinition.EliteKey(plotter);

        if (rng.NextFloat() < success)
        {
            var old = pol.LeaderOf(country)!;
            var leader = NewLeader(world, def, [old.Ideology[0], old.Ideology[1], -0.8], def.LeaderOrigin, Rise.Coup, ref rng);
            Rulers.Install(world, country, -1, leader);
            pol.SetRegime(country, new RegimeSettings(r.Elections - 0.3, r.Press - 0.25, r.Courts - 0.25, r.Coalition * 0.5));
            pol.SetElite(country, plotter, pol.ElitePower(country, plotter) + 0.1, 0.9, Math.Max(0.8, pol.EliteBaseLoyalty(country, plotter)));
            if (pol.HasElite(country, EliteKind.Party))
                pol.SetElite(country, EliteKind.Party, pol.ElitePower(country, EliteKind.Party) * 0.5, 0.4, 0.5);
            if (pol.NextElectionDay(country) != int.MaxValue)
                pol.SetNextElection(country, Math.Max(pol.NextElectionDay(country), world.Day + 3 * 365));
            AddToPeople(world, country, "coup", "Darbe", Stat.Unrest, 0.05, 365);
            world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.Coup, key, Motive.None));
        }
        else
        {
            // a purge: the plotters lose power, the officers who replace them are loyal, the ruler hardens
            pol.SetElite(country, plotter, pol.ElitePower(country, plotter) * 0.6, 0.8, Math.Max(0.7, pol.EliteBaseLoyalty(country, plotter)));
            if (pol.HasElite(country, other))
                pol.SetElite(country, other, pol.ElitePower(country, other) + 0.1, pol.EliteLoyalty(country, other), pol.EliteBaseLoyalty(country, other));
            pol.SetRegime(country, new RegimeSettings(r.Elections - 0.1, r.Press - 0.15, r.Courts - 0.15, r.Coalition));
            AddToPeople(world, country, "coup-failed", "Darbe girişimi", Stat.Approval, 0.06, 365);
            // the ruler does not forget: how long depends on its grudge (§6.12)
            var traits = pol.LeaderOf(country)!.Traits;
            world.Memory.Add(country, new Memory(MemoryKind.Distrust, key, "darbe girişimi", 1.0, world.Day, LeaderMemory.DistrustFade(traits)));
            world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.CoupFailed, key, Motive.None));
        }
    }

    /// <summary>
    /// The ruler falls to the streets. The strongest opposition bloc takes over (or, where no blocs
    /// are modelled, a leader who thinks like the average citizen), and the regime opens up.
    /// </summary>
    private static void Revolution(WorldState world, int country, ref Rng rng)
    {
        var pol = world.Politics;
        var soc = world.Society;
        var def = pol.Definition.For(country)!;
        int government = pol.GovernmentBloc(country), winner = -1;
        for (int b = 0; b < def.Blocs.Count; b++)
            if (b != government && (winner < 0 || soc.MeanSupport(country, b) > soc.MeanSupport(country, winner))) winner = b;
        IReadOnlyList<double> ideology = winner >= 0 ? pol.BlocViews(country, winner)
            : [soc.Mean(country, Opinion.Economy), soc.Mean(country, Opinion.Values), soc.Mean(country, Opinion.Authority)];
        int origin = winner >= 0 && def.Blocs[winner].Appeal.Count == 1 ? def.Blocs[winner].Appeal[0] : def.LeaderOrigin;
        Rulers.Install(world, country, winner, NewLeader(world, def, ideology, origin, Rise.Revolution, ref rng));

        var r = pol.Settings(country);
        pol.SetRegime(country, new RegimeSettings(r.Elections + 0.3, r.Press + 0.3, r.Courts + 0.15, r.Coalition + 0.3));
        foreach (var k in Armed)
            if (pol.HasElite(country, k)) pol.SetElite(country, k, pol.ElitePower(country, k), 0.5, 0.55);
        if (pol.HasElite(country, EliteKind.Party))
            pol.SetElite(country, EliteKind.Party, pol.ElitePower(country, EliteKind.Party) * 0.4, 0.5, 0.6);
        if (def.Election is not null) pol.SetNextElection(country, world.Day + 365);
        AddToPeople(world, country, "revolution", "Devrim", Stat.Unrest, -0.15, 180);
        AddToPeople(world, country, "revolution-hope", "Devrim", Stat.Approval, 0.08, 365);
        world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.Revolution, winner >= 0 ? def.Blocs[winner].Key : "", Motive.None));
    }
}
