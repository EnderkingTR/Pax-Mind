using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Systems;

/// <summary>
/// Holds elections on their days (§6.10). Checked daily; costs nothing on other days.
/// </summary>
public sealed class ElectionSystem : ISystem
{
    public string Name => "elections";

    public Schedule Schedule => Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (world.Politics.Has(country) && world.Politics.NextElectionDay(country) <= world.Day)
            Elections.Hold(world, ctx, country);
    }
}

/// <summary>
/// The election model (§6.10). People vote by their bloc support (vote intention); the more
/// active a group, the more of it turns out. Where elections are not free, the announced
/// result is bent towards the government: the less free, the more. The bloc with the most
/// announced votes wins; if the vote decides who leads and the winner is not in power, the
/// government changes hands and the winning bloc's leader takes office.
/// </summary>
public static class Elections
{
    /// <summary>Turnout of a cell: a floor plus its activism.</summary>
    private const double TurnoutFloor = 0.45, TurnoutActivism = 0.5;

    /// <summary>How far an unfree election moves the result: share of the opposition's votes moved at elections = 0.</summary>
    public const double Distortion = 0.8;

    /// <summary>Unrest per point of the government's share that the count added.</summary>
    public const double StolenUnrest = 0.5;

    public const string StolenSource = "election:bent";

    /// <summary>The true votes of a country now: shares per bloc and turnout.</summary>
    public static (double[] Shares, double Turnout) Votes(WorldState world, int country)
    {
        var soc = world.Society;
        int nb = soc.BlocCount(country);
        var votes = new double[nb];
        double adults = 0, voters = 0;
        for (int i = 0; i < soc.CellsOf(country); i++)
        {
            double n = soc.People(country, i);
            double turnout = TurnoutFloor + TurnoutActivism * soc.Value(country, i, Opinion.Activism);
            adults += n;
            voters += n * turnout;
            for (int b = 0; b < nb; b++) votes[b] += n * turnout * soc.Support(country, i, b);
        }
        double sum = votes.Sum();
        for (int b = 0; b < nb; b++) votes[b] = sum > 0 ? votes[b] / sum : 1.0 / nb;
        return (votes, adults > 0 ? voters / adults : 0);
    }

    /// <summary>The official result: the government gains a share of the rest, the others shrink in proportion.</summary>
    public static double[] Announced(IReadOnlyList<double> votes, int government, double freedom)
    {
        var result = votes.ToArray();
        if (government < 0) return result;
        double gov = votes[government];
        double gain = Distortion * (1 - freedom) * (1 - freedom) * (1 - gov);
        double scale = gov < 1 ? (1 - gov - gain) / (1 - gov) : 1;
        for (int b = 0; b < result.Length; b++) result[b] = b == government ? gov + gain : votes[b] * scale;
        return result;
    }

    internal static void Hold(WorldState world, in SystemContext ctx, int country)
    {
        var pol = world.Politics;
        var def = pol.Definition.For(country)!;
        var rule = def.Election!;
        int government = pol.GovernmentBloc(country);
        var (votes, turnout) = Votes(world, country);
        var announced = Announced(votes, government, pol.Settings(country).Elections);
        int winner = 0;
        for (int b = 1; b < announced.Length; b++)
            if (announced[b] > announced[winner]) winner = b;
        bool changed = rule.Decides && winner != government;

        var start = world.Map.StartDate;
        int next = start.AddDays(world.Day).AddYears(rule.TermYears).DayNumber - start.DayNumber;
        pol.RecordElection(country, new ElectionResult(world.Day, votes, announced, turnout, winner, government, changed), next);
        BlocBills.Elect(world, country, announced);
        world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.Election, def.Blocs[winner].Key, Motive.None));

        // a result bent towards the government angers people (§6.11): the more it was bent, the more
        world.Modifiers.RemoveSource(country, StolenSource);
        double bent = government >= 0 ? announced[government] - votes[government] : 0;
        if (bent > 0.02)
            world.Modifiers.Add(country, new Modifier(StolenSource, "Seçime hile şüphesi", Stat.Unrest, StolenUnrest * bent,
                [0, 0, 0], -1, CellSelector.All, world.Day, 240, 0));

        Generations.Learn(world, country, winner);
        var rng = ctx.Random(country, Rng.HashName("new-leader"));
        if (!changed)
        {
            if (rule.Decides) Succession.Renew(world, country, ref rng);
            return;
        }
        var bloc = def.Blocs[winner];
        int origin = bloc.Appeal.Count == 1 ? bloc.Appeal[0] : def.LeaderOrigin;
        var drawn = PoliticsTable.DrawLeader(pol.Definition, def, pol.BlocViews(country, winner), origin, Rise.Election, ref rng);
        var leader = drawn with { AgeAtStart = drawn.AgeAtStart - world.Day / 365, Since = world.Day }; // the panel adds the years since the start
        Rulers.Install(world, country, winner, leader);
        world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.GovernmentChanged, bloc.Key, Motive.None));
    }
}
