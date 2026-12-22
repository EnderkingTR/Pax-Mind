using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diagnostics;
using PaxMind.Core.Military;

namespace PaxMind.Core.Tests;

/// <summary>Sea crossings and landings (TASARIM.md §6.16.3).</summary>
public class SeaTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static int P(string key) => TestMap.Get().Provinces.Single(p => p.Key == key).Id;

    private static Simulation War(string a, string b)
    {
        var sim = new Simulation(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });
        var d = MakeDemand.From(sim.World, C(b), FuzzPlayer.Demands(sim.World, C(a), C(b))[0]);
        sim.Commands.Submit(C(a), new DebugStartWar(d.Target, d.Kind, d.Key, d.Level));
        sim.Tick();
        Assert.Single(sim.World.Wars.All);
        return sim;
    }

    [Fact]
    public void Every_playable_province_can_be_reached_and_crossings_link_both_shores()
    {
        var map = TestMap.Get();
        Assert.NotEmpty(map.Crossings);
        foreach (var c in map.Crossings)
        {
            Assert.Contains(c.B, map.Province(c.A).Links);
            Assert.Contains(c.A, map.Province(c.B).Links);
            Assert.DoesNotContain(c.B, map.Province(c.A).Neighbors);
            Assert.Same(c, map.Crossing(c.B, c.A));
        }
        var seen = new HashSet<int> { P("TUR:Ankara") };
        var queue = new Queue<int>(seen);
        while (queue.Count > 0)
            foreach (int q in map.Province(queue.Dequeue()).Links)
                if (map.Province(q).Playable && seen.Add(q)) queue.Enqueue(q);
        Assert.All(map.Provinces.Where(p => p.Playable), p => Assert.True(seen.Contains(p.Id), p.Key));
    }

    [Fact]
    public void Countries_facing_each_other_across_a_crossing_can_go_to_war()
    {
        var w = TestMap.NewWorld();
        Assert.True(Wars.Touch(w, [C("IRN")], [C("ARE")]));
        Assert.True(Wars.Touch(w, [C("TUR")], [C("CYP")]));
        Assert.False(Wars.Touch(w, [C("IRN")], [C("EGY")]));
    }

    [Fact]
    public void A_unit_lands_on_an_enemy_island_fights_from_the_beach_and_takes_it()
    {
        var sim = War("TUR", "GRC");
        var w = sim.World;
        var a = w.Army!;
        var s = a.Definition.Army;
        int tur = C("TUR"), island = P("GRC:Notio Aigaio"), shore = P("TUR:Mugla");
        Assert.True(Moves.HopDays(w, tur, shore, island) >= (1 + s.SeaDays * (1 - Buildings.Construction.Local(w, shore, t => t.Sea))) * s.EnemySlowdown); // less what the port saves
        var group = a.Of(tur).Where(u => u.Kind == UnitKind.Infantry).Take(4).ToList();
        foreach (var u in group) sim.Commands.Submit(tur, new MoveUnit(u.Id, island));
        sim.Tick();
        Assert.All(sim.Journal.Where(r => r.Command is MoveUnit), r => Assert.True(r.Result.Accepted, r.Result.Reason));
        for (int d = 0; d < 60 && !group.Exists(u => u.Location == island); d++) sim.Tick();
        var landed = group.First(u => u.Location == island);
        Assert.True(landed.BeachUntil > w.Day);
        Assert.True(Armies.Supplied(w, tur)[island]); // fed across the water from its own shore
        for (int d = 0; d < 60 && w.Provinces.Controller(island) != tur && w.Wars.All.Count > 0; d++) sim.Tick();
        Assert.Equal(tur, w.Provinces.Controller(island));
    }

    [Fact]
    public void The_general_staff_attacks_by_land_before_it_lands_anywhere()
    {
        var sim = War("TUR", "GRC");
        var w = sim.World;
        int aim = Moves.Aim(w, w.Wars.All[0], C("TUR"), C("GRC"));
        Assert.Contains(w.Map.Province(aim).Neighbors, q => w.Provinces.Controller(q) == C("TUR"));
    }
}
