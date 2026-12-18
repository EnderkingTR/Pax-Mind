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
        int government = -1;
        var blocs = pol.Definition.For(country)!.Blocs;
        for (int b = 0; b < blocs.Count; b++)
            if (blocs[b].Role == BlocRole.Government) government = b;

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
/// A leader that switches policies (§6.7, §4.1). Once a month it weighs every policy it could
/// switch: the change in approval among its coalition over the next year, a little for trust,
/// and, by the leader's conviction, whether the policy fits its own views. The forecast includes
/// what the policy's cost does to prices, jobs and growth (§6.9), so a leader with an empty
/// treasury thinks twice about a popular subsidy. Money also matters to the leader directly:
/// what goes to the public cannot go to the coalition, and a large deficit or debt makes every
/// point of GDP dearer (budget pressure). It acts on the best
/// one if that is worth it. It uses the same opinion model the player sees and the same command
/// the player uses (rule 7). One decision a month keeps leaders from lurching.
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

    public Schedule Schedule { get; } = Schedule.Monthly;

    public void Think(WorldState world, in BrainContext ctx, CommandBuffer output)
    {
        if (Best(world, ctx.Country, world.Day) is { } choice && choice.Utility > Threshold)
            output.Add(new SetPolicy(choice.Policy.Key, choice.Enact, choice.Motive));
    }

    /// <summary>One option the leader weighed.</summary>
    /// <param name="Support">Change in coalition approval (plus a share for trust).</param>
    /// <param name="Belief">How much the leader's own views favour the change, before conviction.</param>
    /// <param name="Budget">Utility of the money the change saves (positive) or spends (negative).</param>
    public sealed record Option(Policy Policy, bool Enact, double Support, double Belief, double Budget, double Utility, Motive Motive);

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

    /// <summary>Every policy the leader could switch today, best first. For the brain, tests and a future "advisor" view.</summary>
    public static List<Option> Options(WorldState world, int country, int day)
    {
        var pol = world.Politics;
        var options = new List<Option>();
        if (!pol.Has(country) || !world.Society.Has(country)) return options;
        var leader = pol.LeaderOf(country)!;
        Span<double> weights = stackalloc double[world.Society.CellsOf(country)];
        Coalition.Weights(world, country, weights);
        var (cost, growth) = EconomyModel.PolicyEffects(world, country);
        double pressure = BudgetPressure(world, country);
        var now = PublicOpinion.Forecast(world, country, weights, WithEconomy(world, country, world.Modifiers.Of(country), cost, growth, day), day, HorizonDays);

        foreach (var p in pol.Definition.Policies)
        {
            if (!pol.CanChangePolicy(country, p.Index, day)) continue;
            bool enact = !pol.PolicyActive(country, p.Index);
            double sign = enact ? 1 : -1;
            var mods = WithEconomy(world, country, SetPolicy.ModifiersAfter(world, country, p, enact, day),
                cost + sign * p.Cost, growth + sign * p.Growth, day);
            var after = PublicOpinion.Forecast(world, country, weights, mods, day, HorizonDays);
            double support = after.Approval - now.Approval + TrustWeight * (after.Trust - now.Trust);
            double belief = Fit(p, leader.Ideology) * (enact ? 1 : -1);
            double conviction = ConvictionWeight * leader.Conviction * belief;
            double budget = -sign * p.Cost * BudgetWeight * pressure;
            // the motive is the biggest reason for the change
            var motive = Motive.Support;
            if (conviction > support && conviction >= budget) motive = Motive.Conviction;
            else if (budget > support) motive = Motive.Budget;
            options.Add(new Option(p, enact, support, belief, budget, support + conviction + budget, motive));
        }
        options.Sort((a, b) => b.Utility != a.Utility ? b.Utility.CompareTo(a.Utility) : a.Policy.Index.CompareTo(b.Policy.Index));
        return options;
    }

    public static Option? Best(WorldState world, int country, int day) => Options(world, country, day).FirstOrDefault();

    /// <summary>
    /// The modifiers with today's economic ones swapped for those the economy would cause over the
    /// horizon if the policies in force cost this much: the economic side of a forecast.
    /// </summary>
    private static List<Modifier> WithEconomy(WorldState world, int country, IReadOnlyList<Modifier> mods, double cost, double growth, int day)
    {
        var list = mods.Where(m => !m.Source.StartsWith(EconomyModel.SourcePrefix, StringComparison.Ordinal)).ToList();
        if (world.Economy.Has(country))
            list.AddRange(EconomyModel.Felt(world, country, EconomyModel.Forecast(world, country, cost, growth, HorizonDays / 30), day));
        return list;
    }

    /// <summary>
    /// How well a policy suits these views: what the policy's approval effects would do to a
    /// person who thinks like the leader. Uses the policy's own data, nothing extra.
    /// </summary>
    public static double Fit(Policy policy, IReadOnlyList<double> ideology)
    {
        double fit = 0;
        foreach (var e in policy.Effects)
            if (e.Stat == Stat.Approval)
                fit += e.Lean[0] * ideology[0] + e.Lean[1] * ideology[1] + e.Lean[2] * ideology[2];
        return fit;
    }
}
