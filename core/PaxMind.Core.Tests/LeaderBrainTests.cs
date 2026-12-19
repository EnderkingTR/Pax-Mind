using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Tests;

public class LeaderBrainTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    [Fact]
    public void Coalition_weights_sum_to_one_and_narrow_regimes_lean_on_their_base()
    {
        var w = TestMap.NewWorld();
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable))
        {
            var weights = new double[w.Society.CellsOf(c.Index)];
            Coalition.Weights(w, c.Index, weights);
            Assert.Equal(1, weights.Sum(), 9);
            Assert.All(weights, x => Assert.True(x >= 0));
        }

        // Turkey's coalition is narrower than its people: Kurds weigh less than their share
        int tur = Country("TUR");
        var tw = new double[w.Society.CellsOf(tur)];
        Coalition.Weights(w, tur, tw);
        double people = Enumerable.Range(0, tw.Length).Sum(i => w.Society.People(tur, i));
        double kurdShare = 0, kurdWeight = 0;
        for (int i = 0; i < tw.Length; i++)
            if (People.Cells.Identity(i) == 1)
            {
                kurdShare += w.Society.People(tur, i) / people;
                kurdWeight += tw[i];
            }
        Assert.True(kurdWeight < kurdShare * 0.8, $"weight {kurdWeight:F3} vs share {kurdShare:F3}");
    }

    [Fact]
    public void Options_skip_policies_in_cool_down_and_rank_best_first()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        var first = LeaderBrain.Options(sim.World, tur, sim.World.Day);
        Assert.Equal(sim.World.Politics.Definition.Policies.Count, first.Count(o => o.Policy is not null));
        Assert.Contains(first, o => o.Key == "repression");
        Assert.Contains(first, o => o.Key == "concession" && o.Elite == (int)EliteKind.Army);
        Assert.True(first.Zip(first.Skip(1)).All(p => p.First.Utility >= p.Second.Utility));

        sim.Commands.Submit(tur, new SetPolicy("wage_support", true));
        sim.Tick();
        var after = LeaderBrain.Options(sim.World, tur, sim.World.Day);
        Assert.DoesNotContain(after, o => o.Key == "wage_support");

        // the same rule holds for commands, and it ends after the cool-down
        sim.Commands.Submit(tur, new SetPolicy("wage_support", false));
        sim.Tick();
        Assert.Equal("changed too recently", sim.Journal[^1].Result.Reason);
        Run(sim, 90);
        Assert.Contains(LeaderBrain.Options(sim.World, tur, sim.World.Day), o => o.Key == "wage_support");
    }

    [Fact]
    public void Conviction_pulls_a_leader_towards_policies_that_fit_its_views()
    {
        var religious = TestMap.Politics().Policies.First(p => p.Key == "religious_education");
        Assert.True(LeaderBrain.Fit(religious, [0, -0.8, 0]) > 0, "a traditional leader (values < 0) likes it");
        Assert.True(LeaderBrain.Fit(religious, [0, 0.8, 0]) < 0, "a progressive leader does not");
    }

    [Fact]
    public void Ai_leaders_act_through_commands_and_leave_a_record()
    {
        var sim = NewSim();
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable)) sim.SetBrain(c.Index, new LeaderBrain());
        int tur = Country("TUR");
        sim.SetBrain(tur, null); // the player's country: no AI
        Run(sim, 400);

        var events = sim.World.Events.All.Where(e => e.Kind is EventKind.PolicyEnacted or EventKind.PolicyRepealed or EventKind.ActionTaken).ToList();
        Assert.NotEmpty(events);
        Assert.DoesNotContain(events, e => e.Country == tur);
        Assert.All(events, e => Assert.NotEqual(Motive.None, e.Motive));
        // every event came from an accepted command, at most one decision a month per country
        Assert.Equal(sim.Journal.Count(r => r.Result.Accepted), events.Count);
        foreach (var g in events.GroupBy(e => (e.Country, e.Day / 30)))
            Assert.True(g.Count() <= 2, $"{g.Key} made {g.Count()} decisions");
        // AI leaders do not all decide the same: narrow and broad regimes end up with different sets
        var sets = TestMap.Get().Countries.Where(c => c.Playable && c.Index != tur)
            .Select(c => string.Join(",", sim.World.Politics.Definition.Policies.Where(p => sim.World.Politics.PolicyActive(c.Index, p.Index)).Select(p => p.Key)))
            .Distinct().Count();
        Assert.True(sets >= 3, $"only {sets} distinct policy sets");
    }

    [Fact]
    public void Ai_runs_are_deterministic()
    {
        ulong RunOnce(bool parallel)
        {
            var sim = new Simulation(TestMap.NewWorld(), 3, new SimulationOptions { Parallel = parallel });
            foreach (var c in TestMap.Get().Countries.Where(c => c.Playable)) sim.SetBrain(c.Index, new LeaderBrain());
            Run(sim, 200);
            return sim.World.ComputeHash();
        }
        Assert.Equal(RunOnce(false), RunOnce(true));
    }
}
