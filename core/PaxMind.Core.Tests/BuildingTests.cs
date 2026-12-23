using PaxMind.Core.Buildings;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Economy;
using PaxMind.Core.Military;
using PaxMind.Core.Modifiers;

namespace PaxMind.Core.Tests;

public class BuildingTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static int P(string key) => TestMap.Get().Provinces.First(p => p.Key == key).Id;

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static BuildingType T(WorldState w, string key) => w.Buildings!.Definition.Find(key)!;

    [Fact]
    public void At_the_start_buildings_change_nothing_that_the_data_already_counts()
    {
        var w = TestMap.NewWorld();
        Assert.Equal(12, w.Buildings!.Definition.Types.Count);
        foreach (var c in w.Map.Countries.Where(c => c.Playable))
        {
            Assert.Equal(0, Construction.CostOf(w, c.Index), 9);
            Assert.Equal(0, Construction.GrowthOf(w, c.Index), 9);
            Assert.Equal(0, Construction.InflationOf(w, c.Index), 9);
            Assert.Empty(Construction.Felt(w, c.Index, 0));
        }
        Assert.Equal(8, Construction.KitCapacity(w, C("TUR")), 9);
        Assert.Equal(8, Construction.KitCapacity(w, C("ISR")), 9);
        Assert.Equal(0, Construction.KitCapacity(w, C("MNE")), 9);
    }

    [Fact]
    public void A_building_takes_its_time_and_money_and_then_does_its_work()
    {
        var sim = NewSim();
        var w = sim.World;
        int tur = C("TUR"), kon = P("TUR:Konya");
        var industry = T(w, "industry");
        int before = w.Buildings!.Level(kon, industry.Index);
        var q = Construction.QuoteOf(w, tur, kon, industry);
        Assert.Equal(industry.Days, q.Days);
        Assert.True(q.Rate > 0 && q.Rate < 0.5);
        sim.Commands.Submit(tur, new Build("industry", kon));
        sim.Commands.Submit(tur, new Build("industry", kon)); // once at a time
        Run(sim, 1);
        Assert.Equal(["Accepted", "under way"], sim.Journal.Where(j => j.Command is Build).Select(j => j.Result.Reason ?? "Accepted"));
        Assert.Equal(q.Rate, Construction.Spending(w, tur), 6);
        Run(sim, q.Days - 5);
        Assert.Equal(before, w.Buildings.Level(kon, industry.Index));
        Run(sim, 10);
        Assert.Equal(before + 1, w.Buildings.Level(kon, industry.Index));
        Assert.Empty(w.Buildings.Projects(tur));
        Assert.Equal(0, Construction.Spending(w, tur));
        Assert.True(Construction.GrowthOf(w, tur) > 0);
        Assert.True(w.Buildings.Invested(kon, w.Day) > 0);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.BuildingFinished && e.Country == tur);
    }

    [Fact]
    public void Coasts_deposits_owners_and_capacity_are_checked()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR");
        Assert.Equal("no coast", Construction.Check(w, tur, T(w, "port"), P("TUR:Ankara")));
        Assert.Equal("no deposit", Construction.Check(w, tur, T(w, "mine"), P("TUR:Ankara")));
        Assert.Equal("not our province", Construction.Check(w, tur, T(w, "fort"), P("GRC:Attiki")));
        Assert.Equal("occupied", Construction.Check(w, C("SYR"), T(w, "fort"), P("SYR:Golan Heights")));
        Assert.Equal("highest level", Construction.Check(w, tur, T(w, "arms"), P("TUR:Ankara")));
        Assert.Equal("too big", Construction.Check(w, C("TRN"), T(w, "arms"), P("TRN:Transnistria")));
        // a one-province country can build, only more slowly
        Assert.Null(Construction.Check(w, C("QAT"), T(w, "industry"), P("QAT:Qatar")));
        Assert.True(Construction.QuoteOf(w, C("QAT"), P("QAT:Qatar"), T(w, "industry")).Rate <= 1.0001);

        // capacity: a country can only build so much at once
        var sim = NewSim();
        foreach (var p in w.Map.Provinces.Where(p => w.Provinces.Owner(p.Id) == tur))
            foreach (var t in w.Buildings!.Definition.Types) sim.Commands.Submit(tur, new Build(t.Key, p.Id));
        Run(sim, 1);
        Assert.Contains(sim.Journal, j => j.Result.Reason == "no capacity");
        double spending = Construction.Spending(sim.World, tur);
        Assert.InRange(spending, 1.5, sim.World.Buildings!.Definition.Settings.Capacity + 1e-6);
        // beyond what the budget already pays for, it costs
        Assert.Equal(spending - sim.World.Buildings.Definition.Settings.Routine, Construction.CostOf(sim.World, tur), 6);
    }

    [Fact]
    public void An_occupied_building_works_for_no_one_and_ceded_land_takes_its_buildings_along()
    {
        var sim = NewSim();
        var w = sim.World;
        int irn = C("IRN"), irq = C("IRQ"), khz = P("IRN:Khuzestan");
        var mine = T(w, "mine");
        int level = w.Buildings!.Level(khz, mine.Index);
        sim.Commands.Submit(irn, new Build("fort", khz));
        Run(sim, 1);
        var site = Assert.Single(w.Buildings.Projects(irn));

        w.Provinces.SetControl(khz, irq);
        Assert.True(Construction.CostOf(w, irn) > 1); // the oil revenue is gone
        Assert.Equal(0, Construction.CostOf(w, irq), 9);
        Assert.Equal(0, Construction.Working(w, khz, mine.Index));
        Assert.Equal(0, Construction.Spending(w, irn));
        Assert.True(Construction.Spending(w, irn, waiting: true) > 0); // but it still holds its place in the capacity
        Construction.Day(w, irn, w.Day);
        Assert.Equal(site.Left, w.Buildings.Projects(irn)[0].Left); // no work under occupation

        Wars.Cede(w, khz, irn, irq, w.Day);
        Assert.Empty(w.Buildings.Projects(irn));
        Assert.Equal(level, Construction.Working(w, khz, mine.Index));
        Assert.True(Construction.CostOf(w, irq) < -1); // and now earns for Iraq
        Assert.True(Construction.CostOf(w, irn) > 1);
    }

    [Fact]
    public void Kit_comes_from_factories_and_the_enemy_can_take_them()
    {
        var w = TestMap.NewWorld();
        int srb = C("SRB");
        Assert.Null(Armies.CheckOrder(w, srb, UnitKind.Infantry, 1, -1));
        w.Provinces.SetControl(P("SRB:Šumadijski"), C("KOS"));
        Assert.Equal("no factory", Armies.CheckOrder(w, srb, UnitKind.Infantry, 1, -1));
        Assert.Equal("industry too weak", Armies.CheckOrder(w, srb, UnitKind.Armour, 1, -1));
    }

    [Fact]
    public void Roads_ports_and_airports_move_and_feed_the_army()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR");
        var b = w.Buildings!;
        int road = T(w, "transport").Index;
        // the same road is quicker once it is built up
        var (from, to) = w.Map.Provinces.Where(p => w.Provinces.Owner(p.Id) == tur && b.Level(p.Id, road) <= 1)
            .SelectMany(p => p.Neighbors.Where(q => w.Provinces.Owner(q) == tur).Select(q => (q, p.Id)))
            .OrderByDescending(x => Moves.HopDays(w, tur, x.q, x.Id)).First();
        int slow = Moves.HopDays(w, tur, from, to);
        for (int i = b.Level(to, road); i < 3; i++) Open(w, tur, to, "transport");
        Assert.True(Moves.HopDays(w, tur, from, to) < slow);

        // an airport keeps a province in supply when the capital is lost
        int ant = P("TUR:Antalya");
        var sim = new Simulation(w, 7, new SimulationOptions { Parallel = false });
        sim.Commands.Submit(C("GRC"), new DebugStartWar("TUR", DemandKind.Recognise, "aegean_gr"));
        sim.Tick();
        Assert.Single(w.Wars.All);
        Assert.True(Armies.Supplied(w, tur)[ant]);
        w.Provinces.SetControl(w.Crises.Definition.Capital(tur), C("GRC"));
        var fed = Armies.Supplied(w, tur);
        Assert.True(fed[ant]);
        Assert.Contains(w.Map.Provinces, p => w.Provinces.Controller(p.Id) == tur && !fed[p.Id]);
    }

    private static void Open(WorldState w, int country, int province, string type, double share = 5)
    {
        var p = new Project(province, T(w, type).Index, w.Day, 1, 0.1, share, 0);
        w.Buildings!.Add(country, p);
        w.Buildings.Finish(country, p, w.Day);
    }

    [Fact]
    public void The_region_that_gets_the_money_is_pleased_and_the_rest_is_not()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR");
        int kurds = w.Society.Definition.For(tur)!.Identities.ToList().FindIndex(g => g.Key.Contains("kurd"));
        Assert.True(kurds >= 0);
        // invest everywhere but in provinces where most people are Kurdish
        foreach (var p in w.Map.Provinces.Where(p => w.Provinces.Owner(p.Id) == tur && w.Society.ProvinceIdentityShare(p.Id, kurds) < 0.3))
            Open(w, tur, p.Id, "industry");
        var felt = Construction.Felt(w, tur, w.Day).Where(m => m.Source.StartsWith("build:region:")).ToList();
        double Of(int group) => felt.Where(m => m.Target.Identity == 1 << group).Sum(m => m.Value) / 2;
        int most = Enumerable.Range(0, w.Society.IdentityCount(tur)).Where(g => g != kurds).OrderByDescending(g => w.Society.Share(tur, People.SocietyAxis.Identity, g)).First();
        Assert.True(Of(most) > 0.02);
        Assert.True(Of(most) > Of(kurds) + 0.01);
        // and it is forgotten in time
        Assert.Empty(Construction.Felt(w, tur, w.Day + 2000).Where(m => m.Source.StartsWith("build:region:")));
    }

    [Fact]
    public void Corruption_makes_work_dearer_and_a_campaign_against_it_cheaper()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR"), svn = C("SVN");
        Assert.True(Construction.Markup(w, tur) > Construction.Markup(w, svn));
        var p = w.Politics.Definition.FindPolicy("anti_corruption")!;
        double before = Construction.Markup(w, tur);
        w.Politics.SetPolicy(tur, p.Index, 1, w.Day);
        Assert.True(Construction.Markup(w, tur) < before);
    }

    [Fact]
    public void Leaders_build_within_the_same_limits()
    {
        var sim = NewSim();
        var w = sim.World;
        foreach (var c in w.Map.Countries.Where(c => c.Playable)) sim.SetBrain(c.Index, new Ai.LeaderBrain());
        Run(sim, 730);
        var builds = sim.Journal.Where(j => j.Command is Build).ToList();
        Assert.True(builds.Count(j => j.Result.Accepted) > 60);
        Assert.True(builds.Select(j => j.Issuer).Distinct().Count() > 20);
        Assert.True(builds.Select(j => ((Build)j.Command).Type).Distinct().Count() >= 5);
        foreach (var c in w.Map.Countries.Where(c => c.Playable))
            Assert.True(Construction.Spending(w, c.Index) <= w.Buildings!.Definition.Settings.Capacity * 1.3, c.Tag);
    }
}
