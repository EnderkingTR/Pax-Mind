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
    public void Zones_and_shores_link_both_ways_and_nearly_every_province_can_be_reached()
    {
        var map = TestMap.Get();
        Assert.True(map.Seas.Count > 300);
        for (int p = 1; p <= map.PlaceCount; p++)
            foreach (int q in map.Links(p))
                if (map.IsSea(p) || map.IsSea(q) || map.Province(p).Playable) Assert.Contains(p, map.Links(q));
        foreach (var c in map.Canals) Assert.Contains(c.B, map.Links(c.A));
        var seen = new HashSet<int> { P("TUR:Ankara") };
        var queue = new Queue<int>(seen);
        while (queue.Count > 0)
            foreach (int q in map.Links(queue.Dequeue()))
                if ((map.IsSea(q) || map.Province(q).Playable) && seen.Add(q)) queue.Enqueue(q);
        Assert.All(map.Provinces.Where(p => p.Playable), p => Assert.True(seen.Contains(p.Id), p.Key));
    }

    [Fact]
    public void Distances_follow_the_globe()
    {
        var map = TestMap.Get();
        Assert.InRange(map.Km(P("TUR:Istanbul"), P("TUR:Ankara")), 280, 420); // 350 km from city to city
        Assert.InRange(map.Km(P("TUR:Istanbul"), P("JPN:Tokyo")), 8500, 9500);
    }

    [Fact]
    public void Contacts_know_who_meets_by_land_by_sea_or_not_at_all()
    {
        var k = TestMap.NewWorld().Contacts;
        Assert.True(k.ByLand(C("TUR"), C("IRN")));
        Assert.True(k.Near(C("TUR"), C("CYP")) && !k.ByLand(C("TUR"), C("CYP")));
        Assert.False(k.Near(C("TUR"), C("BRA")));
        Assert.Equal(1, k.Reach(C("TUR"), C("IRN")));
        Assert.InRange(k.Reach(C("TUR"), C("BRA")), 0.49, 0.8);
    }

    [Fact]
    public void A_unit_sails_zone_by_zone_lands_on_an_enemy_island_and_takes_it()
    {
        var sim = War("TUR", "GRC");
        var w = sim.World;
        var a = w.Army!;
        int tur = C("TUR"), island = P("GRC:Notio Aigaio");
        sim.Commands.Submit(C("GRC"), new SetArmyCommand(true)); // nobody comes to its help
        var group = a.Of(tur).Where(u => u.Kind == UnitKind.Infantry).Take(5).ToList();
        foreach (var u in group) sim.Commands.Submit(tur, new MoveUnit(u.Id, island));
        sim.Tick();
        Assert.All(sim.Journal.Where(r => r.Command is MoveUnit), r => Assert.True(r.Result.Accepted, r.Result.Reason));
        Assert.All(group, u => Assert.True(u.Path.Count < 2 ? w.Map.IsSea(u.Location) : w.Map.IsSea(u.Path[^2]))); // the last step to an island is from the sea
        bool sailed = false;
        for (int d = 0; d < 60 && !group.Exists(u => u.Location == island); d++)
        {
            sim.Tick();
            sailed |= group.Exists(u => w.Map.IsSea(u.Location));
        }
        Assert.True(sailed);
        var landed = group.First(u => u.Location == island);
        Assert.True(landed.BeachUntil > w.Day);
        Assert.True(Armies.Supplied(w, tur)[island]); // fed across the water from its own shore
        for (int d = 0; d < 60 && w.Provinces.Controller(island) != tur && w.Wars.All.Count > 0; d++) sim.Tick();
        Assert.Equal(tur, w.Provinces.Controller(island));
    }

    [Fact]
    public void Units_lose_men_at_sea_off_an_enemy_coast()
    {
        var sim = War("TUR", "GRC");
        var w = sim.World;
        int tur = C("TUR"), grc = C("GRC");
        var zone = w.Map.Seas.OrderByDescending(z => z.Coast.Count(p => w.Provinces.Controller(p) == grc)).First();
        var u = w.Army!.Of(tur).First(x => x.Kind == UnitKind.Infantry);
        sim.Commands.Submit(tur, new SetArmyCommand(true));
        u.Location = zone.Id;
        u.SetPath([], w.Day);
        double men = u.Men;
        sim.Tick();
        Assert.True(u.Men < men);
        Assert.False(u.InBattle);
    }

    [Fact]
    public void A_war_can_be_fought_across_the_world()
    {
        var sim = War("TUR", "BRA");
        var w = sim.World;
        int tur = C("TUR"), bra = C("BRA");
        int aim = Moves.Aim(w, w.Wars.All[0], tur, bra);
        Assert.NotEmpty(w.Map.Province(aim).Seas);
        var u = w.Army!.Of(tur)[0];
        sim.Commands.Submit(tur, new MoveUnit(u.Id, aim));
        sim.Tick();
        Assert.True(u.Path.Count(w.Map.IsSea) > 5);
        for (int d = 0; d < 120 && u.Location != aim; d++) sim.Tick();
        Assert.Equal(aim, u.Location);
    }

    [Fact]
    public void A_landlocked_country_crosses_neutral_land_and_is_resented_for_it()
    {
        var sim = War("BOL", "URY");
        var w = sim.World;
        int bol = C("BOL"), ury = C("URY");
        var u = w.Army!.Of(bol)[0];
        sim.Commands.Submit(bol, new SetArmyCommand(true));
        var path = Moves.FindPath(w, bol, u.Location, p => w.Provinces.Controller(p) == ury)!;
        int crossed = path.Select(w.Provinces.Controller).First(c => c >= 0 && c != bol);
        double before = w.Diplomacy.Opinion(crossed, bol);
        sim.Commands.Submit(bol, new MoveUnit(u.Id, path[^1]));
        for (int d = 0; d < 90 && w.Provinces.Controller(u.Location) != crossed; d++) sim.Tick();
        sim.Tick();
        Assert.True(w.Diplomacy.Opinion(crossed, bol) < before - 0.1);
        Assert.NotNull(Moves.CheckMove(w, u, w.Map.Provinces.First(p => p.StartController == crossed && p.Id != u.Location).Id)); // passing through is all it may do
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
