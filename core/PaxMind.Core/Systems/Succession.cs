using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Systems;

/// <summary>Leaders are mortal (§6.19): checked once a month.</summary>
public sealed class SuccessionSystem : ISystem
{
    public string Name => "succession";

    public Schedule Schedule => Schedule.Monthly;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (!world.Politics.Has(country) || !world.Society.Has(country)) return;
        var rng = ctx.Random(country, Rng.HashName("death"));
        if (rng.NextFloat() < Succession.DeathChanceYearly(Succession.AgeOf(world.Politics.LeaderOf(country)!, world.Day)) / 12)
            Succession.Die(world, country, ref rng);
    }
}

/// <summary>
/// How a leader is followed by another without an election or a coup (§6.19). A dead monarch is
/// followed by an heir, a bloc's leader by another of the bloc, anyone else by a man or woman of the
/// inner circle. Where elections do not decide, the elites are less sure of the new ruler, so the
/// first years after a strongman are dangerous. A free country's bloc also replaces a leader who
/// is very old, or who has led for ten years and is no longer liked, when it wins again.
/// </summary>
public static class Succession
{
    public const int RetireAge = 78, LongRule = 10 * 365;
    public const double FreeElections = 0.6, LoyaltyLost = 0.15;

    public static int AgeOf(Leader leader, int day) => leader.AgeAtStart + day / 365;

    /// <summary>Chance of dying within a year at an age: 1% at 60, 2.5% at 70, 6% at 80, 16% at 90.</summary>
    public static double DeathChanceYearly(int age) => Math.Min(0.6, 0.01 * Math.Exp(0.092 * (age - 60)));

    internal static void Die(WorldState world, int country, ref Rng rng)
    {
        var pol = world.Politics;
        var old = pol.LeaderOf(country)!;
        bool free = pol.Settings(country).Elections >= FreeElections;
        int bloc = pol.GovernmentBloc(country);
        IReadOnlyList<double> views;
        if (bloc >= 0 && !pol.Monarch(country)) views = pol.BlocViews(country, bloc);
        else
        {
            double own = pol.Monarch(country) ? 0.6 : 0.75;
            var mix = new double[3];
            for (int a = 0; a < 3; a++)
                mix[a] = Math.Clamp(own * old.Ideology[a] + (1 - own) * world.Society.Mean(country, (Opinion)a) + 0.3 * (rng.NextFloat() - 0.5), -1, 1);
            views = mix;
        }
        var next = Draw(world, country, views, old.Origin, ref rng);
        if (pol.Monarch(country)) // an heir is of the next generation
            next = next with { AgeAtStart = Math.Max(20, AgeOf(old, world.Day) - 22 - rng.Next(16)) - world.Day / 365 };
        Rulers.Install(world, country, bloc, next);
        if (!free)
            foreach (var k in Enum.GetValues<EliteKind>())
                if (pol.HasElite(country, k)) pol.SetLoyalty(country, k, pol.EliteLoyalty(country, k) - LoyaltyLost);
        world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.LeaderDied, old.Name, Motive.None));
    }

    /// <summary>After an election the government won: whether its bloc sends someone else.</summary>
    internal static void Renew(WorldState world, int country, ref Rng rng)
    {
        var pol = world.Politics;
        int bloc = pol.GovernmentBloc(country);
        if (bloc < 0 || pol.Monarch(country) || pol.Settings(country).Elections < FreeElections) return;
        var old = pol.LeaderOf(country)!;
        bool tired = world.Day - old.Since >= LongRule && world.Society.MeanApproval(country) < 0.5;
        if (AgeOf(old, world.Day) < RetireAge && !tired) return;
        Rulers.Install(world, country, bloc, Draw(world, country, pol.BlocViews(country, bloc), old.Origin, ref rng));
        world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.LeaderRetired, old.Name, Motive.None));
    }

    private static Leader Draw(WorldState world, int country, IReadOnlyList<double> views, int origin, ref Rng rng)
        => PoliticsTable.DrawLeader(world.Politics.Definition, world.Politics.Definition.For(country)!, views, origin, Rise.Succession, ref rng)
            is var l ? l with { AgeAtStart = l.AgeAtStart - world.Day / 365, Since = world.Day } : null!;
}

/// <summary>The one door through which a new leader takes office, however it came to power.</summary>
internal static class Rulers
{
    internal static void Install(WorldState world, int country, int bloc, Leader leader)
    {
        var before = world.Politics.LeaderOf(country)!.Ideology;
        world.Memory.NewLeader(country, world.Day);
        world.Politics.ReplaceRuler(country, bloc, leader);
        // other governments see the new one with other eyes, and it sees them so: their data, so after the phase
        world.Defer(country, w => w.Diplomacy.LeaderChanged(country, before, leader.Ideology));
    }
}
