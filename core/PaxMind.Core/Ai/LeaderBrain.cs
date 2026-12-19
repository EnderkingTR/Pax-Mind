using PaxMind.Core.Commands;
using PaxMind.Core.Economy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Ai;

/// <summary>
/// Who keeps a leader in power (selectorate theory, TASARIM.md §4.1). Each cell gets a weight:
/// part by its share of the people, part by how firmly it backs the leader. The coalition setting
/// of the regime decides the mix: a democracy counts every voter, a narrow regime its base.
/// </summary>
public static class Coalition
{
    /// <summary>Weights of the country's cells (sum 1). <paramref name="into"/> needs one slot per cell.</summary>
    public static void Weights(WorldState world, int country, Span<double> into)
    {
        var soc = world.Society;
        var pol = world.Politics;
        int n = soc.CellsOf(country);
        double width = pol.Settings(country).Coalition;
        var leader = pol.LeaderOf(country)!;
        int government = pol.GovernmentBloc(country);

        double people = 0, backing = 0;
        for (int i = 0; i < n; i++) people += soc.People(country, i);
        Span<double> base_ = n <= 128 ? stackalloc double[n] : new double[n];
        for (int i = 0; i < n; i++)
        {
            double affinity;
            if (government >= 0) affinity = soc.Support(country, i, government);
            else
            {
                // no blocs modelled: closeness of views to the leader, and the leader's own group
                double d = (Math.Abs(soc.Value(country, i, Opinion.Economy) - leader.Ideology[0])
                          + Math.Abs(soc.Value(country, i, Opinion.Values) - leader.Ideology[1])
                          + Math.Abs(soc.Value(country, i, Opinion.Authority) - leader.Ideology[2])) / 3;
                double close = Math.Clamp(1 - d, 0, 1);
                affinity = close * close * (Cells.Identity(i) == leader.Origin ? 2 : 1);
            }
            base_[i] = soc.People(country, i) * affinity;
            backing += base_[i];
        }
        for (int i = 0; i < n; i++)
            into[i] = width * soc.People(country, i) / people + (1 - width) * (backing > 0 ? base_[i] / backing : 0);
    }
}

/// <summary>
/// A leader that switches policies and takes actions (§6.7, §6.11, §4.1). Once a month it weighs
/// every policy it could switch and every action it could take: the change in approval among its
/// coalition over the next year, a little for trust, and, by the leader's conviction, whether the
/// policy fits its own views. The forecast includes what the cost does to prices, jobs and growth
/// (§6.9), so a leader with an empty treasury thinks twice about a popular subsidy. Money also
/// matters directly: what goes to the public cannot go to the coalition, and a large deficit or
/// debt makes every point of GDP dearer (budget pressure). Staying in power weighs too: the
/// chance of a coup or a revolution within a year, and, the narrower the coalition, the loyalty
/// of the elites themselves. It acts on the best option if that is worth it. It uses the same
/// models the player sees and the same commands the player uses (rule 7). One decision a month
/// keeps leaders from lurching.
/// </summary>
public sealed class LeaderBrain : ICountryBrain
{
    /// <summary>How far ahead a leader looks.</summary>
    public const int HorizonDays = 365;

    /// <summary>Smallest gain worth a change, in approval points among the coalition (0.004 = 0.4).</summary>
    public const double Threshold = 0.004;

    private const double TrustWeight = 0.3, ConvictionWeight = 0.5;

    /// <summary>Utility of one point of GDP a year, at no budget pressure.</summary>
    public const double BudgetWeight = 0.008;

    /// <summary>Utility of a lower yearly risk of losing power: 1% less risk is worth one approval point among the coalition.</summary>
    public const double SafetyWeight = 1.0;

    /// <summary>Utility of elite loyalty for a ruler of a narrow coalition: power · loyalty change · (1 - coalition width) · this.</summary>
    public const double EliteWeight = 0.15;

    public Schedule Schedule { get; } = Schedule.Monthly;

    public void Think(WorldState world, in BrainContext ctx, CommandBuffer output)
    {
        if (Best(world, ctx.Country, world.Day) is { } choice && choice.Utility > Threshold)
            output.Add(choice.ToCommand());
    }

    /// <summary>One option the leader weighed: a policy to switch or an action to take.</summary>
    /// <param name="Elite">The elite an action is aimed at, or -1.</param>
    /// <param name="Support">Change in coalition approval (plus a share for trust).</param>
    /// <param name="Belief">How much the leader's own views favour the change, before conviction.</param>
    /// <param name="Budget">Utility of the money the change saves (positive) or spends (negative).</param>
    /// <param name="Power">Utility of a firmer hold on power: less risk, more loyal elites.</param>
    public sealed record Option(Policy? Policy, ActionDef? Action, int Elite, bool Enact,
        double Support, double Belief, double Budget, double Power, double Utility, Motive Motive)
    {
        public string Key => Policy?.Key ?? Action!.Key;

        public Command ToCommand() => Policy is { } p
            ? new SetPolicy(p.Key, Enact, Motive)
            : new TakeAction(Action!.Key, Elite >= 0 ? (EliteKind)Elite : null, Motive);
    }

    /// <summary>
    /// How dear money is to a government: 1 when the budget is sound, more with a deficit above
    /// 3% of GDP or debt above 60% (the usual warning lines).
    /// </summary>
    public static double BudgetPressure(WorldState world, int country)
    {
        if (!world.Economy.Has(country)) return 1;
        var e = world.Economy.Of(country);
        return 1 + Math.Max(0, e.Deficit - 3) / 3 + Math.Max(0, e.Debt - 60) / 60;
    }

    /// <summary>Every policy and action the leader could use today, best first. For the brain, tests and a future "advisor" view.</summary>
    public static List<Option> Options(WorldState world, int country, int day)
    {
        var pol = world.Politics;
        var options = new List<Option>();
        if (!pol.Has(country) || !world.Society.Has(country)) return options;
        var leader = pol.LeaderOf(country)!;
        var weights = new double[world.Society.CellsOf(country)];
        Coalition.Weights(world, country, weights);
        var (cost, growth) = EconomyModel.PolicyEffects(world, country);
        double pressure = BudgetPressure(world, country);
        double narrow = 1 - pol.Settings(country).Coalition;
        var baseMods = WithEconomy(world, country, world.Modifiers.Of(country), cost, growth, day, out var baseEco);
        var now = PublicOpinion.Forecast(world, country, weights, baseMods, day, HorizonDays);
        var safeNow = Stability.Assess(world, country, baseMods, now, baseEco, day, HorizonDays);

        // options that only move elites (concessions) share one opinion forecast per cost
        var onlyElites = new Dictionary<(double, double), Outlook>();
        void Weigh(Policy? policy, ActionDef? action, int elite, bool enact, IReadOnlyList<Modifier> changed, double extraCost, double extraGrowth, double belief,
            bool peopleUnchanged = false)
        {
            var mods = WithEconomy(world, country, changed, cost + extraCost, growth + extraGrowth, day, out var eco);
            Outlook after;
            if (!peopleUnchanged || !onlyElites.TryGetValue((extraCost, extraGrowth), out after))
            {
                after = PublicOpinion.Forecast(world, country, weights, mods, day, HorizonDays);
                if (peopleUnchanged) onlyElites[(extraCost, extraGrowth)] = after;
            }
            var safe = Stability.Assess(world, country, mods, after, eco, day, HorizonDays);
            double support = after.Approval - now.Approval + TrustWeight * (after.Trust - now.Trust);
            double conviction = ConvictionWeight * leader.Conviction * belief;
            double budget = -extraCost * BudgetWeight * pressure;
            double elites = 0;
            foreach (var k in Enum.GetValues<EliteKind>())
                if (pol.HasElite(country, k)) elites += pol.ElitePower(country, k) * (safe.Loyalty[(int)k] - safeNow.Loyalty[(int)k]);
            double power = SafetyWeight * (safeNow.Risk.Total - safe.Risk.Total) + EliteWeight * narrow * elites;
            // the motive is the biggest reason for the change
            var motive = Motive.Support;
            double best = support;
            if (conviction > best) { motive = Motive.Conviction; best = conviction; }
            if (budget > best) { motive = Motive.Budget; best = budget; }
            if (power > best) motive = Motive.Power;
            options.Add(new Option(policy, action, elite, enact, support, belief, budget, power, support + conviction + budget + power, motive));
        }

        foreach (var p in pol.Definition.Policies)
        {
            if (!pol.CanChangePolicy(country, p.Index, day)) continue;
            bool enact = !pol.PolicyActive(country, p.Index);
            double sign = enact ? 1 : -1;
            Weigh(p, null, -1, enact, SetPolicy.ModifiersAfter(world, country, p, enact, day), sign * p.Cost, sign * p.Growth,
                Fit(p.Effects, leader.Ideology) * sign);
        }
        foreach (var a in pol.Definition.Actions)
        {
            if (!a.TargetsElite)
            {
                if (pol.CanTakeAction(country, a.Index, -1, day))
                    Weigh(null, a, -1, true, TakeAction.ModifiersAfter(world, country, a, -1, day), a.Cost, 0, 0); // actions are tools: taken for what they do, not on principle
                continue;
            }
            bool peopleUnchanged = a.Effects.All(e => e.Stat == Stat.Loyalty);
            foreach (var k in Enum.GetValues<EliteKind>())
                if (pol.HasElite(country, k) && pol.CanTakeAction(country, a.Index, (int)k, day))
                    Weigh(null, a, (int)k, true, TakeAction.ModifiersAfter(world, country, a, (int)k, day), a.Cost, 0, 0, peopleUnchanged);
        }
        options.Sort((x, y) => y.Utility != x.Utility ? y.Utility.CompareTo(x.Utility)
            : string.CompareOrdinal(x.Key, y.Key) != 0 ? string.CompareOrdinal(x.Key, y.Key) : x.Elite.CompareTo(y.Elite));
        return options;
    }

    public static Option? Best(WorldState world, int country, int day) => Options(world, country, day).FirstOrDefault();

    /// <summary>
    /// The modifiers with today's economic ones swapped for those the economy would cause over the
    /// horizon if the government's measures cost this much: the economic side of a forecast.
    /// </summary>
    private static List<Modifier> WithEconomy(WorldState world, int country, IReadOnlyList<Modifier> mods, double cost, double growth, int day,
        out Indicators? eco)
    {
        var list = mods.Where(m => !m.Source.StartsWith(EconomyModel.SourcePrefix, StringComparison.Ordinal)).ToList();
        eco = null;
        if (world.Economy.Has(country))
        {
            var forecast = EconomyModel.Forecast(world, country, cost, growth, HorizonDays / 30);
            eco = forecast;
            list.AddRange(EconomyModel.Felt(world, country, forecast, day));
        }
        return list;
    }

    /// <summary>
    /// How well a policy or action suits these views: what its approval effects would do to a
    /// person who thinks like the leader. Uses the data's own effects, nothing extra.
    /// </summary>
    public static double Fit(IEnumerable<EffectSpec> effects, IReadOnlyList<double> ideology)
    {
        double fit = 0;
        foreach (var e in effects)
            if (e.Stat == Stat.Approval)
                fit += e.Lean[0] * ideology[0] + e.Lean[1] * ideology[1] + e.Lean[2] * ideology[2];
        return fit;
    }

    public static double Fit(Policy policy, IReadOnlyList<double> ideology) => Fit(policy.Effects, ideology);
}
