using PaxMind.Core.Commands;
using PaxMind.Core.Economy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class StabilityTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    /// <summary>Unrest on every cell that never fades: people ready to take to the streets.</summary>
    private static void Agitate(WorldState w, int country, double unrest)
        => w.Modifiers.Add(country, new Modifier("test:unrest", "test", Stat.Unrest, unrest, [0, 0, 0], -1, CellSelector.All, w.Day, 0, 1));

    [Fact]
    public void Policies_move_elite_loyalty_and_say_why()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        var w = sim.World;
        double before = Stability.LoyaltyTarget(w, tur, EliteKind.Clergy);
        sim.Commands.Submit(tur, new SetPolicy("religious_education", true));
        Run(sim, 120);
        Assert.True(Stability.LoyaltyTarget(w, tur, EliteKind.Clergy) > before + 0.05);
        Assert.True(w.Politics.EliteLoyalty(tur, EliteKind.Clergy) > w.Politics.EliteBaseLoyalty(tur, EliteKind.Clergy) + 0.03);
        Assert.Contains(Stability.Reasons(w, tur, EliteKind.Clergy), r => r.Source == "policy:religious_education" && r.Effect > 0);
        // loyalty modifiers reach no people
        Assert.All(w.Modifiers.Of(tur).Where(m => m.Stat == Stat.Loyalty), m => Assert.DoesNotContain(Enumerable.Range(0, 64), m.Target.Matches));
    }

    [Fact]
    public void A_concession_buys_loyalty_costs_money_and_waits_its_cool_down()
    {
        int tur = Country("TUR");
        var with = NewSim();
        var without = NewSim();
        with.Commands.Submit(tur, new TakeAction("concession", EliteKind.Army));
        with.Commands.Submit(tur, new TakeAction("concession"));
        with.Commands.Submit(tur, new TakeAction("repression", EliteKind.Army));
        Run(with, 1);
        Assert.True(with.Journal[^3].Result.Accepted);
        Assert.Equal("needs an elite", with.Journal[^2].Result.Reason);
        Assert.Equal("takes no elite", with.Journal[^1].Result.Reason);
        Assert.Equal(0.3, with.World.Politics.ActionCost(tur, with.World.Day), 9);
        Assert.Contains(with.World.Events.All, e => e.Kind == EventKind.ActionTaken && e.Subject == "concession:army");

        with.Commands.Submit(tur, new TakeAction("concession", EliteKind.Army));
        with.Commands.Submit(tur, new TakeAction("concession", EliteKind.Clergy)); // another elite: its own cool-down
        Run(with, 1);
        Assert.Equal("taken too recently", with.Journal[^2].Result.Reason);
        Assert.True(with.Journal[^1].Result.Accepted);

        Run(with, 120);
        Run(without, 122);
        Assert.True(with.World.Politics.EliteLoyalty(tur, EliteKind.Army) > without.World.Politics.EliteLoyalty(tur, EliteKind.Army) + 0.05);
        Assert.True(with.World.Economy.Of(tur).Deficit > without.World.Economy.Of(tur).Deficit + 0.5);
        Assert.Equal(0, with.World.Politics.ActionCost(tur, with.World.Day + 365));
    }

    [Fact]
    public void Unrest_brings_people_out_and_a_crackdown_sends_them_home_at_a_price()
    {
        int irn = Country("IRN");
        var calm = NewSim();
        var hit = NewSim();
        var angry = NewSim();
        Agitate(hit.World, irn, 0.3);
        Agitate(angry.World, irn, 0.3);
        Run(calm, 60);
        Run(hit, 60);
        Run(angry, 60);
        double protest = angry.World.Society.MeanProtest(irn);
        Assert.True(protest > calm.World.Society.MeanProtest(irn) + 0.03, $"protest {protest:P1}");
        Assert.True(angry.World.Economy.Of(irn).Growth < calm.World.Economy.Of(irn).Growth - 0.05, $"protests cost growth: {angry.World.Economy.Of(irn).Growth:F2} against {calm.World.Economy.Of(irn).Growth:F2}, protest {protest:P1} against {calm.World.Society.MeanProtest(irn):P1}");

        hit.Commands.Submit(irn, new TakeAction("repression"));
        Run(hit, 30);
        Run(angry, 30);
        Assert.True(hit.World.Society.MeanProtest(irn) < angry.World.Society.MeanProtest(irn) * 0.6);
        Assert.True(hit.World.Society.Mean(irn, People.Opinion.Trust) < angry.World.Society.Mean(irn, People.Opinion.Trust));
        Assert.True(hit.World.Politics.ElitePower(irn, EliteKind.Security) > angry.World.Politics.ElitePower(irn, EliteKind.Security));
    }

    [Fact]
    public void A_bent_election_angers_people()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        Run(sim, sim.World.Politics.NextElectionDay(tur) + 1);
        var r = sim.World.Politics.LastElection(tur)!;
        double bent = r.Announced[r.GovernmentBefore] - r.Votes[r.GovernmentBefore];
        var m = Assert.Single(sim.World.Modifiers.Of(tur), m => m.Source == Elections.StolenSource);
        Assert.Equal(Stat.Unrest, m.Stat);
        Assert.Equal(Elections.StolenUnrest * bent, m.Value, 9);
    }

    [Fact]
    public void A_powerful_disloyal_army_strikes_and_the_outcome_changes_the_state()
    {
        int egy = Country("EGY");
        var sim = NewSim();
        var w = sim.World;
        var pol = w.Politics;
        pol.SetElite(egy, EliteKind.Army, pol.ElitePower(egy, EliteKind.Army), 0.1, 0.1);
        var regime = pol.Settings(egy);
        double armyPower = pol.ElitePower(egy, EliteKind.Army);
        var leader = pol.LeaderOf(egy);
        Assert.True(Stability.Current(w, egy).Coup > 0.3, "the risk is shown before anything happens");

        WorldEvent? coup = null;
        for (int d = 0; d < 6 * 365 && coup is null; d++)
        {
            sim.Tick();
            coup = w.Events.All.FirstOrDefault(e => e.Country == egy && e.Kind is EventKind.Coup or EventKind.CoupFailed);
        }
        Assert.NotNull(coup);
        Assert.Equal("army", coup.Subject);
        Assert.True(pol.Settings(egy).Press < regime.Press, "either way the regime hardens");
        if (coup.Kind == EventKind.Coup)
        {
            Assert.NotSame(leader, pol.LeaderOf(egy));
            Assert.Equal(-1, pol.GovernmentBloc(egy));
            Assert.True(pol.EliteLoyalty(egy, EliteKind.Army) > 0.7);
        }
        else
        {
            Assert.Same(leader, pol.LeaderOf(egy));
            Assert.True(pol.ElitePower(egy, EliteKind.Army) < armyPower);
        }
    }

    [Fact]
    public void Mass_protests_topple_a_ruler_whose_forces_waver()
    {
        // chance decides whether the generals move before the crowds do: some game among a few must end in the streets
        int irn = Country("IRN");
        for (ulong seed = 7; seed < 13; seed++)
        {
            var sim = new Simulation(TestMap.NewWorld(), seed, new SimulationOptions { Parallel = false, BlocBills = false });
            var w = sim.World;
            var pol = w.Politics;
            foreach (var k in Stability.Armed)
                pol.SetElite(irn, k, pol.ElitePower(irn, k), 0.4, 0.4);
            Agitate(w, irn, 0.6);
            var regime = pol.Settings(irn);

            WorldEvent? fall = null;
            for (int d = 0; d < 2 * 365 && fall is null; d++)
            {
                sim.Tick();
                fall = w.Events.All.FirstOrDefault(e => e.Country == irn && e.Kind is EventKind.Revolution or EventKind.Coup);
            }
            Assert.NotNull(fall);
            if (fall.Kind == EventKind.Coup) continue;
            Assert.Equal("reformists", fall.Subject);
            Assert.Equal(1, pol.GovernmentBloc(irn));
            Assert.True(pol.Settings(irn).Elections > regime.Elections + 0.2);
            return;
        }
        Assert.Fail("no revolution in six games");
    }
}
