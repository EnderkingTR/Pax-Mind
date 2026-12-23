using PaxMind.Core.Modifiers;
using PaxMind.Core.People;

namespace PaxMind.Core.Systems;

/// <summary>
/// The weekly public opinion system (TASARIM.md §6.7). Every week each cell of a country gets a
/// target for approval, trust and bloc support, and moves part of the way towards it, so opinion
/// has inertia: a decision shows over weeks, not overnight. Trust moves slower than approval.
/// </summary>
public sealed class PublicOpinionSystem : ISystem
{
    public string Name => "public_opinion";

    public Schedule Schedule => Schedule.Weekly;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        PublicOpinion.WearOffice(world, country);
        Conflict.Claims.Resist(world, country);
        PublicOpinion.Step(world, country, settle: false);
    }
}

/// <summary>Where a country's people are heading, as a leader forecasts it.</summary>
/// <param name="Approval">Approval among the coalition (weighted).</param>
/// <param name="Trust">Trust among the coalition.</param>
/// <param name="PeopleApproval">Approval among all adults.</param>
/// <param name="Protest">Share of adults in the streets.</param>
public readonly record struct Outlook(double Approval, double Trust, double PeopleApproval, double Protest);

/// <summary>One cause of a value, for the "why?" lines of the interface.</summary>
/// <param name="Effect">Average change of the target it causes, on the 0..1 scale.</param>
public sealed record Reason(string Source, string LabelTr, double Effect);

/// <summary>
/// Precomputed effect of a country's current non-economic modifiers over one (day, horizon)
/// window, so <see cref="Ai.LeaderBrain"/> can weigh dozens of options by applying only each
/// option's small delta instead of cloning and re-scanning every modifier.
/// </summary>
internal sealed class ForecastBaseline
{
    public required List<Modifier> NonEcoMods { get; init; }
    public required double[] NonEcoStrength { get; init; }
    public required double[] BaseApproval { get; init; }
    public required double[] BaseTrust { get; init; }
    public required double[] BaseUnrest { get; init; }
    public required double[] BaseLoyaltyPush { get; init; }
    public required double Fear { get; init; }
}

/// <summary>The opinion model. Its numbers are a draft, tuned so the starting values look plausible.</summary>
public static class PublicOpinion
{
    /// <summary>Share of the gap to the target closed in one week.</summary>
    public const double ApprovalRate = 0.25, TrustRate = 0.04, SupportRate = 0.15;

    // Approval without modifiers: trust in institutions plus closeness to the leader's views.
    private const double TrustWeight = 0.6, ClosenessWeight = 0.5, ApprovalShift = -0.15;
    // Bloc support: closeness in views; a bloc that speaks to certain groups is strong among them
    // and weak outside them; the government bloc rises and falls with the leader's approval.
    private const double BlocSharpness = 4, AppealBonus = 3, OutsiderFactor = 0.25, GovernmentFloor = 0.4, GovernmentSlope = 1.2;

    private const int VC = CountryOpinion.ValueCount;

    // Protest (§6.11): low approval makes people angry, unrest modifiers (a stolen election, a
    // crackdown) add to it or hold it down, activism decides who goes out, fear keeps them home.
    public const double ProtestRate = 0.3;
    private const double GrievanceFrom = 0.5, GrievanceWeight = 0.12, FearFloor = 0.4;

    /// <summary>Share of a cell that protests once things settle.</summary>
    public static double ProtestTarget(double activism, double approval, double unrest, double fear)
    {
        double grievance = Math.Clamp((GrievanceFrom - approval) * 2, 0, 1);
        return activism * Math.Clamp(GrievanceWeight * grievance + unrest, 0, 1) * fear;
    }

    /// <summary>1 where people speak freely; lower where the press and courts are not free, so fewer dare to protest.</summary>
    public static double Fear(Politics.RegimeSettings r) => FearFloor + (1 - FearFloor) * (r.Press + r.Courts) / 2;

    /// <summary>Approval with no modifiers: what people think of the leader on views and trust alone.</summary>
    public static double BaseApproval(double economy, double values, double authority, double trust, IReadOnlyList<double> leader)
    {
        double distance = (Math.Abs(economy - leader[0]) + Math.Abs(values - leader[1]) + Math.Abs(authority - leader[2])) / 3;
        double closeness = Math.Clamp(1 - distance, 0, 1);
        return TrustWeight * trust + ClosenessWeight * closeness + ApprovalShift;
    }

    public const string WearSource = "office:wear";

    /// <summary>Days before a new ruler starts to wear out, and the approval lost per year after that, at most.</summary>
    public const int Honeymoon = 365;
    public const double WearPerYear = 0.02, WearMost = 0.08;

    /// <summary>
    /// The cost of ruling (§6.7): the longer a leader governs, the more small disappointments add
    /// up. Those who ruled at the start count from the start, where people's views already hold
    /// their past. A new leader starts fresh.
    /// </summary>
    internal static void WearOffice(WorldState world, int country)
    {
        if (!world.Society.Has(country) || !world.Politics.Has(country)) return;
        world.Modifiers.RemoveSource(country, WearSource);
        double wear = Math.Min(WearMost, WearPerYear * (world.Day - world.Politics.LeaderOf(country)!.Since - Honeymoon) / 365);
        if (wear > 0)
            world.Modifiers.Add(country, new Modifier(WearSource, "İktidar yıpranması", Stat.Approval, -wear, [0, 0, 0], -1, CellSelector.All, world.Day, 0, 1));
    }

    /// <summary>How strongly a cell feels an effect on an issue: 1 for an average weight, 0.5..1.5.</summary>
    public static double Salience(double weight, int issues) => Math.Clamp(0.5 + 0.5 * weight * issues, 0.5, 1.5);

    /// <summary>
    /// Moves every cell of a country towards its targets. With <paramref name="settle"/> the cells
    /// jump to the targets (game start). Changes only this country's data.
    /// </summary>
    internal static void Step(WorldState world, int country, bool settle)
    {
        var soc = world.Society;
        var pol = world.Politics;
        if (!soc.Has(country) || !pol.Has(country)) return;
        world.Modifiers.Prune(country, world.Day);

        var mods = world.Modifiers.ListOf(country);
        Span<double> strength = mods.Count <= 128 ? stackalloc double[mods.Count] : new double[mods.Count];
        for (int k = 0; k < mods.Count; k++) strength[k] = mods[k].Strength(world.Day);
        var blocs = pol.Definition.For(country)!.Blocs;
        int nb = soc.BlocCountArr[country];
        Span<double> weights = stackalloc double[Math.Max(nb, 1)];
        int o = soc.Offset[country], so = soc.SupportOffset[country];
        var values = soc.ValueArr;
        double fear = Fear(pol.Settings(country));

        for (int i = 0; i < soc.CellCount[country]; i++)
        {
            Targets(world, country, i, mods, strength, out double targetApproval, out double targetTrust, out double unrest);
            int v = (o + i) * VC;
            double trust = values[v + (int)Opinion.Trust];
            values[v + (int)Opinion.Trust] = settle ? targetTrust : trust + TrustRate * (targetTrust - trust);
            double approval = soc.ApprovalArr[o + i];
            approval = settle ? targetApproval : approval + ApprovalRate * (targetApproval - approval);
            soc.ApprovalArr[o + i] = approval;
            double protest = ProtestTarget(values[v + (int)Opinion.Activism], approval, unrest, fear);
            soc.ProtestArr[o + i] = settle ? protest : soc.ProtestArr[o + i] + ProtestRate * (protest - soc.ProtestArr[o + i]);
            if (nb == 0) continue;

            double e = values[v + (int)Opinion.Economy], val = values[v + (int)Opinion.Values], a = values[v + (int)Opinion.Authority];
            int identity = Cells.Identity(i);
            double sum = 0;
            for (int b = 0; b < nb; b++)
            {
                var bloc = blocs[b];
                var view = pol.BlocViewArr[country][b];
                double d = (Math.Abs(e - view[0]) + Math.Abs(val - view[1]) + Math.Abs(a - view[2])) / 3;
                double w = Math.Exp(-BlocSharpness * d);
                if (bloc.AppealMask != 0) w *= (bloc.AppealMask >> identity & 1) != 0 ? AppealBonus : OutsiderFactor;
                if (b == world.Politics.GovernmentBloc(country)) w *= GovernmentFloor + GovernmentSlope * approval;
                weights[b] = w;
                sum += w;
            }
            for (int b = 0; b < nb; b++)
            {
                int at = so + i * nb + b;
                double target = weights[b] / sum;
                soc.SupportArr[at] = settle ? target : soc.SupportArr[at] + SupportRate * (target - soc.SupportArr[at]);
            }
        }
    }

    /// <summary>The values one cell is drifting towards: base values plus every modifier on it.</summary>
    private static void Targets(WorldState world, int country, int cell, IReadOnlyList<Modifier> mods, ReadOnlySpan<double> strength,
        out double approval, out double trust, out double unrest)
    {
        var soc = world.Society;
        int v = (soc.Offset[country] + cell) * VC;
        double e = soc.ValueArr[v + (int)Opinion.Economy], val = soc.ValueArr[v + (int)Opinion.Values];
        double a = soc.ValueArr[v + (int)Opinion.Authority];
        double modApproval = 0, modTrust = 0;
        unrest = 0;
        for (int k = 0; k < mods.Count; k++)
        {
            var m = mods[k];
            if (m.Stat == Stat.Loyalty || !m.Target.Matches(cell)) continue;
            double effect = m.On(e, val, a, CellFactor(soc, country, cell, m)) * strength[k];
            switch (m.Stat)
            {
                case Stat.Approval: modApproval += effect; break;
                case Stat.Trust: modTrust += effect; break;
                default: unrest += effect; break;
            }
        }
        trust = Math.Clamp(soc.BaseTrustArr[soc.Offset[country] + cell] + modTrust, 0, 1);
        approval = Math.Clamp(BaseApproval(e, val, a, soc.ValueArr[v + (int)Opinion.Trust], world.Politics.LeaderOf(country)!.Ideology) + modApproval, 0, 1);
    }

    /// <summary>How strongly one cell feels a modifier: the issue's salience times the reach of its channel.</summary>
    internal static double CellFactor(SocietyTable soc, int country, int cell, Modifier m)
    {
        double s = m.Issue < 0 ? 1 : Salience(soc.Demand(country, cell, m.Issue), soc.IssueCount(country));
        return m.Channel < 0 ? s : s * Reach(soc, country, cell, (MediaChannel)m.Channel);
    }

    /// <summary>How much a cell uses a channel compared with an even split: 1 = a quarter of its news.</summary>
    public static double Reach(SocietyTable soc, int country, int cell, MediaChannel channel)
        => soc.Media(country, cell, channel) * CountryOpinion.ChannelCount;

    /// <summary>
    /// Precomputes the sum of a country's current non-economic modifiers per cell and per elite
    /// over <paramref name="days"/> days, for fast delta forecasting.
    /// </summary>
    internal static ForecastBaseline BuildBaseline(WorldState world, int country, int day, int days)
    {
        var soc = world.Society;
        int cells = soc.CellsOf(country);
        int o = soc.Offset[country];
        var values = soc.ValueArr;
        var leaderIdeology = world.Politics.LeaderOf(country)!.Ideology;

        var raw = world.Modifiers.Of(country);
        var nonEco = new List<Modifier>(raw.Count);
        var strength = new double[raw.Count];
        int count = 0;
        for (int k = 0; k < raw.Count; k++)
        {
            var m = raw[k];
            if (m.Source.StartsWith(Economy.EconomyModel.SourcePrefix, StringComparison.Ordinal)) continue;
            nonEco.Add(m);
            strength[count++] = m.AverageStrength(day, days);
        }

        var baseApproval = new double[cells];
        var baseTrust = new double[cells];
        var baseUnrest = new double[cells];
        var baseLoyalty = new double[Politics.PoliticsDefinition.EliteKinds];

        for (int k = 0; k < count; k++)
        {
            var m = nonEco[k];
            if (m.Stat == Stat.Loyalty && !m.Source.StartsWith(Stability.SourcePrefix, StringComparison.Ordinal))
                baseLoyalty[m.Elite] += m.Value * strength[k];
        }

        for (int i = 0; i < cells; i++)
        {
            int v = (o + i) * VC;
            double e = values[v + (int)Opinion.Economy], val = values[v + (int)Opinion.Values];
            double a = values[v + (int)Opinion.Authority];
            double modApproval = 0, modTrust = 0, modUnrest = 0;
            for (int k = 0; k < count; k++)
            {
                var m = nonEco[k];
                if (m.Stat == Stat.Loyalty || !m.Target.Matches(i)) continue;
                double effect = m.On(e, val, a, CellFactor(soc, country, i, m)) * strength[k];
                switch (m.Stat)
                {
                    case Stat.Approval: modApproval += effect; break;
                    case Stat.Trust: modTrust += effect; break;
                    default: modUnrest += effect; break;
                }
            }
            baseTrust[i] = soc.BaseTrustArr[o + i] + modTrust;
            baseApproval[i] = BaseApproval(e, val, a, values[v + (int)Opinion.Trust], leaderIdeology) + modApproval;
            baseUnrest[i] = modUnrest;
        }

        return new ForecastBaseline
        {
            NonEcoMods = nonEco,
            NonEcoStrength = strength,
            BaseApproval = baseApproval,
            BaseTrust = baseTrust,
            BaseUnrest = baseUnrest,
            BaseLoyaltyPush = baseLoyalty,
            Fear = Fear(world.Politics.Settings(country)),
        };
    }

    private static void ApplyCellModifier(SocietyTable soc, int country, int cells, int o, Modifier m, double strength,
        Span<double> approval, Span<double> trust, Span<double> unrest)
    {
        if (m.Stat == Stat.Loyalty) return;
        var values = soc.ValueArr;
        for (int i = 0; i < cells; i++)
        {
            if (!m.Target.Matches(i)) continue;
            int v = (o + i) * VC;
            double effect = m.On(values[v + (int)Opinion.Economy], values[v + (int)Opinion.Values],
                values[v + (int)Opinion.Authority], CellFactor(soc, country, i, m)) * strength;
            switch (m.Stat)
            {
                case Stat.Approval: approval[i] += effect; break;
                case Stat.Trust: trust[i] += effect; break;
                default: unrest[i] += effect; break;
            }
        }
    }

    /// <summary>
    /// Fast equivalent of <see cref="Forecast"/> against a precomputed <see cref="ForecastBaseline"/>:
    /// adjusts only the removed sources, the added modifiers and the economic modifiers.
    /// </summary>
    internal static Outlook ForecastDelta(WorldState world, int country, ReadOnlySpan<double> weights,
        ForecastBaseline baseline, ReadOnlySpan<string> removeSources, IReadOnlyList<Modifier>? addedMods,
        IReadOnlyList<Modifier>? ecoMods, int day, int days)
    {
        var soc = world.Society;
        int cells = soc.CellsOf(country);
        int o = soc.Offset[country];
        Span<double> approval = cells <= 128 ? stackalloc double[cells] : new double[cells];
        Span<double> trust = cells <= 128 ? stackalloc double[cells] : new double[cells];
        Span<double> unrest = cells <= 128 ? stackalloc double[cells] : new double[cells];
        baseline.BaseApproval.AsSpan().CopyTo(approval);
        baseline.BaseTrust.AsSpan().CopyTo(trust);
        baseline.BaseUnrest.AsSpan().CopyTo(unrest);

        if (removeSources.Length > 0)
        {
            var nonEco = baseline.NonEcoMods;
            var str = baseline.NonEcoStrength;
            for (int k = 0; k < nonEco.Count; k++)
            {
                var m = nonEco[k];
                if (m.Stat == Stat.Loyalty) continue;
                bool removed = false;
                for (int r = 0; r < removeSources.Length; r++)
                    if (m.Source == removeSources[r]) { removed = true; break; }
                if (removed) ApplyCellModifier(soc, country, cells, o, m, -str[k], approval, trust, unrest);
            }
        }
        if (addedMods is not null)
        {
            for (int k = 0; k < addedMods.Count; k++)
            {
                var m = addedMods[k];
                if (m.Stat == Stat.Loyalty) continue;
                ApplyCellModifier(soc, country, cells, o, m, m.AverageStrength(day, days), approval, trust, unrest);
            }
        }
        if (ecoMods is not null)
        {
            for (int k = 0; k < ecoMods.Count; k++)
            {
                var m = ecoMods[k];
                if (m.Stat == Stat.Loyalty) continue;
                double s = m.Fade <= 0 ? 1 : m.AverageStrength(day, days);
                ApplyCellModifier(soc, country, cells, o, m, s, approval, trust, unrest);
            }
        }

        double fear = baseline.Fear;
        double sumApproval = 0, sumTrust = 0, people = 0, peopleApproval = 0, protest = 0;
        var values = soc.ValueArr;
        for (int i = 0; i < cells; i++)
        {
            double a = Math.Clamp(approval[i], 0, 1);
            double t = Math.Clamp(trust[i], 0, 1);
            double u = unrest[i];
            sumApproval += weights[i] * a;
            sumTrust += weights[i] * t;
            double n = soc.People(country, i);
            people += n;
            peopleApproval += n * a;
            protest += n * ProtestTarget(values[(o + i) * VC + (int)Opinion.Activism], a, u, fear);
        }
        return people > 0 ? new Outlook(sumApproval, sumTrust, peopleApproval / people, protest / people) : new Outlook(sumApproval, sumTrust, 0, 0);
    }

    /// <summary>
    /// Where opinion heads over the next <paramref name="days"/> days if the country had these
    /// modifiers: what a leader expects from a decision. Approval and trust are weighted by the
    /// coalition, approval and protest also counted among all adults. Effects count with their
    /// average strength over the period, so a boost that fades counts for less than a lasting one.
    /// </summary>
    public static Outlook Forecast(WorldState world, int country, ReadOnlySpan<double> weights,
        IReadOnlyList<Modifier> mods, int day, int days)
    {
        var soc = world.Society;
        Span<double> strength = mods.Count <= 128 ? stackalloc double[mods.Count] : new double[mods.Count];
        for (int k = 0; k < mods.Count; k++) strength[k] = mods[k].AverageStrength(day, days);
        double fear = Fear(world.Politics.Settings(country));
        double approval = 0, trust = 0, people = 0, peopleApproval = 0, protest = 0;
        for (int i = 0; i < soc.CellsOf(country); i++)
        {
            Targets(world, country, i, mods, strength, out double a, out double t, out double u);
            approval += weights[i] * a;
            trust += weights[i] * t;
            double n = soc.People(country, i);
            people += n;
            peopleApproval += n * a;
            protest += n * ProtestTarget(soc.Value(country, i, Opinion.Activism), a, u, fear);
        }
        return people > 0 ? new Outlook(approval, trust, peopleApproval / people, protest / people) : new Outlook(approval, trust, 0, 0);
    }

    /// <summary>Average target of a stat among some of a country's people: where the value is heading.</summary>
    /// <param name="extra">Effects to add, for a preview of a decision.</param>
    public static double Target(WorldState world, int country, Stat stat, CellSelector who, IReadOnlyList<Modifier>? extra = null)
    {
        var soc = world.Society;
        IReadOnlyList<Modifier> mods = extra is null ? world.Modifiers.ListOf(country) : world.Modifiers.Of(country).Concat(extra).ToList();
        var strength = mods.Select(m => m.Strength(world.Day)).ToArray();
        double sum = 0, people = 0;
        for (int i = 0; i < soc.CellsOf(country); i++)
        {
            if (!who.Matches(i)) continue;
            Targets(world, country, i, mods, strength, out double approval, out double trust, out double unrest);
            double n = soc.People(country, i);
            sum += n * (stat == Stat.Approval ? approval : stat == Stat.Trust ? trust : unrest);
            people += n;
        }
        return people > 0 ? sum / people : 0;
    }

    /// <summary>What the modifiers of one cause do to a stat now, averaged with the given cell weights (summing to 1).</summary>
    public static double EffectOf(WorldState world, int country, Stat stat, string source, ReadOnlySpan<double> weights)
    {
        var soc = world.Society;
        double sum = 0;
        foreach (var m in world.Modifiers.Of(country))
        {
            if (m.Stat != stat || m.Source != source) continue;
            double strength = m.Strength(world.Day);
            for (int i = 0; i < weights.Length; i++)
            {
                if (weights[i] <= 0 || !m.Target.Matches(i)) continue;
                sum += weights[i] * m.On(soc.Value(country, i, Opinion.Economy), soc.Value(country, i, Opinion.Values),
                    soc.Value(country, i, Opinion.Authority), CellFactor(soc, country, i, m)) * strength;
            }
        }
        return sum;
    }

    /// <summary>
    /// Why a stat is where it is heading: the average effect of each cause among the chosen people,
    /// largest first. Effects of one cause (e.g. a policy with several effects) are added up.
    /// </summary>
    public static IReadOnlyList<Reason> Reasons(WorldState world, int country, Stat stat, CellSelector who)
    {
        var soc = world.Society;
        var sums = new Dictionary<string, (string Label, double Sum)>();
        double people = 0;
        for (int i = 0; i < soc.CellsOf(country); i++)
            if (who.Matches(i)) people += soc.People(country, i);
        if (people <= 0) return [];
        foreach (var m in world.Modifiers.Of(country))
        {
            if (m.Stat != stat) continue;
            double strength = m.Strength(world.Day), sum = 0;
            for (int i = 0; i < soc.CellsOf(country); i++)
            {
                if (!who.Matches(i) || !m.Target.Matches(i)) continue;
                double s = CellFactor(soc, country, i, m);
                sum += soc.People(country, i) * m.On(soc.Value(country, i, Opinion.Economy), soc.Value(country, i, Opinion.Values),
                    soc.Value(country, i, Opinion.Authority), s) * strength;
            }
            sums[m.Source] = (m.LabelTr, (sums.TryGetValue(m.Source, out var old) ? old.Sum : 0) + sum);
        }
        return sums.Select(kv => new Reason(kv.Key, kv.Value.Label, kv.Value.Sum / people))
            .OrderByDescending(r => Math.Abs(r.Effect)).ThenBy(r => r.Source, StringComparer.Ordinal).ToList();
    }
}
