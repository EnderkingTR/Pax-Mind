namespace PaxMind.Core.Goals;

/// <summary>
/// What history needs to judge a term by (§5.3): where every country stood on the first day, and
/// what is summed up week by week. It only reads the world and is not part of it: whoever keeps
/// score (the interface, the runner) owns one, so goals can never change how a game goes.
/// Plain properties, so that the interface can save it as JSON.
/// </summary>
public sealed class Chronicle
{
    /// <summary>Day the term began.</summary>
    public int From { get; set; }

    public int Weeks { get; set; }

    /// <summary>Per country, sums over the weeks: approval, and weeks at war.</summary>
    public double[] Approval { get; set; } = [];

    public int[] War { get; set; } = [];

    /// <summary>What each country could be measured by on the first day, by <see cref="GoalKind"/>; empty where a kind has no number for every country.</summary>
    public Dictionary<GoalKind, double[]> Start { get; set; } = [];

    /// <summary>Whether a list of countries ordered by change in this measure says anything.</summary>
    public static bool Ranked(GoalKind kind)
        => kind is GoalKind.Income or GoalKind.Debt or GoalKind.Jobs or GoalKind.Prices or GoalKind.Support or GoalKind.Trust or GoalKind.Respect or GoalKind.Treaties or GoalKind.Services;

    public static Chronicle Begin(WorldState world)
    {
        int n = world.Map.CountryCount;
        var c = new Chronicle { From = world.Day, Approval = new double[n], War = new int[n] };
        foreach (var kind in Enum.GetValues<GoalKind>().Where(Ranked))
            c.Start[kind] = [.. Enumerable.Range(0, n).Select(x => National.Counts(world, x) ? Math.Round(National.Raw(world, c, kind, x), 6) : 0)];
        return c;
    }

    /// <summary>Call once a week, between ticks.</summary>
    public void Note(WorldState world)
    {
        Weeks++;
        for (int c = 0; c < Approval.Length; c++)
        {
            if (!National.Counts(world, c)) continue;
            Approval[c] += world.Society.MeanApproval(c);
            if (world.Wars.AtWar(c)) War[c]++;
        }
    }
}
