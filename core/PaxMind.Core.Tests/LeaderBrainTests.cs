using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Tests;

public class LeaderBrainTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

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
    public void Options_follow_the_agenda_skip_policies_on_their_way_and_rank_best_first()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        var w = sim.World;
        var first = LeaderBrain.Options(w, tur, w.Day);
        var agenda = LeaderBrain.AgendaChanges(w, tur, w.Day).ToList();
        Assert.InRange(first.Count(o => o.Policy is not null), 1, 2 * LeaderBrain.Agenda);
        Assert.All(first.Where(o => o.Policy is not null), o => Assert.Contains((o.Policy!, o.Level), agenda));
        Assert.Contains(first, o => o.Key == "repression");
        Assert.Contains(first, o => o.Key == "concession" && o.Elite == (int)EliteKind.Army);
        Assert.True(first.Zip(first.Skip(1)).All(p => p.First.Utility >= p.Second.Utility));
        // the agenda turns over month by month
        Assert.NotEqual(agenda.Select(c => c.Policy.Key).Distinct(), LeaderBrain.AgendaChanges(w, tur, w.Day + 30).Select(c => c.Policy.Key).Distinct());

        // a bill on its way: not on the agenda, and no second bill on it
        var wage = w.Politics.Definition.FindPolicy("wage_support")!;
        sim.Commands.Submit(tur, new SetPolicy("wage_support", true));
        sim.Tick();
        Assert.NotNull(w.Politics.PendingBill(tur, wage.Index));
        for (int d = 0; d < 360; d += 30)
            Assert.DoesNotContain(LeaderBrain.AgendaChanges(w, tur, w.Day + d), c => c.Policy == wage);
        sim.Commands.Submit(tur, new SetPolicy("wage_support", 2));
        sim.Tick();
        Assert.Equal("a bill on it is on its way", sim.Journal[^1].Result.Reason);

        // the government's majority passes it after the debate; then the cool-down holds
        Run(sim, 31);
        Assert.Equal(1, w.Politics.PolicyLevel(tur, wage.Index));
        sim.Commands.Submit(tur, new SetPolicy("wage_support", false));
        sim.Tick();
        Assert.Equal("changed too recently", sim.Journal[^1].Result.Reason);
        Run(sim, 90);
        Assert.True(w.Politics.CanChangePolicy(tur, wage.Index, w.Day));
    }

    [Fact]
    public void Conviction_pulls_a_leader_towards_policies_that_fit_its_views()
    {
        var religious = TestMap.Politics().Policies.First(p => p.Key == "religious_education");
        Assert.True(LeaderBrain.Fit(religious, 0, 1, [0, -0.8, 0]) > 0, "a traditional leader (values < 0) likes it");
        Assert.True(LeaderBrain.Fit(religious, 0, 1, [0, 0.8, 0]) < 0, "a progressive leader does not");
    }

    [Fact]
    public void Ai_leaders_act_through_commands_and_leave_a_record()
    {
        var sim = NewSim();
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable)) sim.SetBrain(c.Index, new LeaderBrain());
        int tur = Country("TUR");
        sim.SetBrain(tur, null); // the player's country: no AI
        Run(sim, 400);

        // the government's own decisions; bills of the blocs in the legislature carry no motive,
        // and a demand given in to (§6.15) comes from a Concede command, not a policy one
        var events = sim.World.Events.All.Where(e => e.Kind is EventKind.PolicyEnacted or EventKind.PolicyRepealed or EventKind.ActionTaken
            && PolicyChanges.Parse(e.Subject).Bloc is null && e.Motive != Motive.Pressure).ToList();
        Assert.NotEmpty(events);
        Assert.DoesNotContain(events, e => e.Country == tur);
        Assert.All(events, e => Assert.NotEqual(Motive.None, e.Motive));
        // every decision came from an accepted command (some are still on their way), at most one a month per country
        Assert.True(events.Count <= sim.Journal.Count(r => r.Result.Accepted && r.Command is SetPolicy or TakeAction));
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
