using PaxMind.Core.Commands;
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
/// and, by the leader's conviction, whether the policy fits its own views. It acts on the best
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

    public Schedule Schedule { get; } = Schedule.Monthly;

    public void Think(WorldState world, in BrainContext ctx, CommandBuffer output)
    {
        if (Best(world, ctx.Country, world.Day) is { } choice && choice.Utility > Threshold)
            output.Add(new SetPolicy(choice.Policy.Key, choice.Enact, choice.Motive));
    }

    /// <summary>One option the leader weighed.</summary>
    /// <param name="Support">Change in coalition approval (plus a share for trust).</param>
    /// <param name="Belief">How much the leader's own views favour the change, before conviction.</param>
    public sealed record Option(Policy Policy, bool Enact, double Support, double Belief, double Utility, Motive Motive);

    /// <summary>Every policy the leader could switch today, best first. For the brain, tests and a future "advisor" view.</summary>
    public static List<Option> Options(WorldState world, int country, int day)
    {
        var pol = world.Politics;
        var options = new List<Option>();
        if (!pol.Has(country) || !world.Society.Has(country)) return options;
        var leader = pol.LeaderOf(country)!;
        Span<double> weights = stackalloc double[world.Society.CellsOf(country)];
        Coalition.Weights(world, country, weights);
        var now = PublicOpinion.Forecast(world, country, weights, world.Modifiers.Of(country), day, HorizonDays);

        foreach (var p in pol.Definition.Policies)
        {
            if (!pol.CanChangePolicy(country, p.Index, day)) continue;
            bool enact = !pol.PolicyActive(country, p.Index);
            var after = PublicOpinion.Forecast(world, country, weights, SetPolicy.ModifiersAfter(world, country, p, enact, day), day, HorizonDays);
            double support = after.Approval - now.Approval + TrustWeight * (after.Trust - now.Trust);
            double belief = Fit(p, leader.Ideology) * (enact ? 1 : -1);
            double conviction = ConvictionWeight * leader.Conviction * belief;
            options.Add(new Option(p, enact, support, belief, support + conviction,
                Math.Abs(conviction) > Math.Abs(support) ? Motive.Conviction : Motive.Support));
        }
        options.Sort((a, b) => b.Utility != a.Utility ? b.Utility.CompareTo(a.Utility) : a.Policy.Index.CompareTo(b.Policy.Index));
        return options;
    }

    public static Option? Best(WorldState world, int country, int day) => Options(world, country, day).FirstOrDefault();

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
