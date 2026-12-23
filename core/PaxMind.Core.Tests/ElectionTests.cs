using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class ElectionTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    [Fact]
    public void Unfree_elections_bend_the_announced_result_towards_the_government()
    {
        double[] votes = [0.3, 0.5, 0.2];
        Assert.Equal(votes, Elections.Announced(votes, 0, 1.0));
        var bent = Elections.Announced(votes, 0, 0.15);
        Assert.Equal(1, bent.Sum(), 9);
        Assert.True(bent[0] > 0.6, $"government {bent[0]:F2}");
        Assert.True(bent[1] / bent[2] - votes[1] / votes[2] < 1e-9, "the others shrink in proportion");
        Assert.Equal(votes, Elections.Announced(votes, -1, 0.0));
    }

    [Fact]
    public void Elections_are_held_on_their_day_and_the_next_one_is_a_term_later()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        var w = sim.World;
        int day = w.Politics.NextElectionDay(tur);
        Assert.Equal(new DateOnly(2028, 5, 14), w.Map.StartDate.AddDays(day));
        Run(sim, day);
        Assert.Null(w.Politics.LastElection(tur));
        Run(sim, 1);
        var r = w.Politics.LastElection(tur)!;
        Assert.Equal(day, r.Day);
        Assert.Equal(1, r.Votes.Sum(), 9);
        Assert.InRange(r.Turnout, 0.5, 0.95);
        Assert.True(r.Announced[r.GovernmentBefore] > r.Votes[r.GovernmentBefore], "Turkey's elections are not fully free");
        Assert.Equal(new DateOnly(2033, 5, 14), w.Map.StartDate.AddDays(w.Politics.NextElectionDay(tur)));
        Assert.Contains(w.Events.All, e => e.Country == tur && e.Kind == EventKind.Election);
    }

    [Fact]
    public void A_lost_election_hands_power_to_the_winner_unless_the_vote_does_not_decide()
    {
        var sim = NewSim();
        var w = sim.World;
        var before = TestMap.Get().Countries.ToDictionary(c => c.Index, c => w.Politics.LeaderOf(c.Index));
        Run(sim, 4 * 365);
        int changes = 0;
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable))
        {
            var r = w.Politics.LastElection(c.Index);
            var rule = w.Politics.Definition.For(c.Index)!.Election;
            if (rule is null) { Assert.Null(r); continue; }
            if (r is null)
            {
                Assert.True(w.Politics.NextElectionDay(c.Index) >= 4 * 365, $"{c.Tag}: its first election was due");
                continue;
            }
            if (!rule.Decides) Assert.False(r.Changed, $"{c.Tag}: this vote does not decide who leads");
            if (!r.Changed) continue;
            changes++;
            Assert.Equal(r.Winner, w.Politics.GovernmentBloc(c.Index));
            var leader = w.Politics.LeaderOf(c.Index)!;
            Assert.NotSame(before[c.Index], leader);
            // the leader took the bloc's views as they stood on the day; blocs move slowly (§6.19)
            for (int a = 0; a < 3; a++) Assert.Equal(w.Politics.BlocViews(c.Index, r.Winner)[a], leader.Ideology[a], 0.2);
            Assert.Contains(w.Events.All, e => e.Country == c.Index && e.Kind == EventKind.GovernmentChanged);
        }
        Assert.True(changes > 0, "in four years some government should lose");
        // Iran: the reformists win the vote, the Supreme Leader stays
        int irn = Country("IRN");
        Assert.Equal(0, w.Politics.GovernmentBloc(irn));
        if (!w.Events.All.Any(e => e.Country == irn && e.Kind is EventKind.LeaderDied)) Assert.Same(before[irn], w.Politics.LeaderOf(irn));
    }
}
