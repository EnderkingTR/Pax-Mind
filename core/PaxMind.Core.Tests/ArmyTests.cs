using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Military;
using PaxMind.Core.People;

namespace PaxMind.Core.Tests;

public class ArmyTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static double Young(WorldState w, int c)
    {
        double y = 0;
        for (int i = 0; i < w.Society.CellsOf(c); i++)
            if (Cells.Age(i) == AgeBand.From18To29) y += w.Society.People(c, i);
        return y;
    }

    [Fact]
    public void Every_country_on_the_map_starts_with_an_army_that_weighs_what_the_data_says()
    {
        var w = TestMap.NewWorld();
        var a = w.Army!;
        foreach (var c in w.Map.Countries.Where(c => c.Playable))
        {
            Assert.NotEmpty(a.Of(c.Index));
            Assert.True(a.StartPower(c.Index) > 0, c.Tag);
            Assert.Equal(w.Diplomacy.Definition.Strength(c.Index), Armies.Weight(w, c.Index), 9);
            Assert.True(a.Men(c.Index) <= Armies.Manpower(w, c.Index) * 1.5, $"{c.Tag}: the army is far beyond its manpower");
        }
        Assert.False(a.Has(C("USA")));
        Assert.True(a.Of(C("TUR")).Count > a.Of(C("GRC")).Count);
    }

    [Fact]
    public void Raising_a_unit_takes_men_and_kit_and_the_army_is_pleased()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int tur = C("TUR");
        int units = a.Of(tur).Count;
        double men = a.Men(tur), power = Armies.Power(a, tur), spare = a.Stock(tur, UnitKind.Armour);
        sim.Commands.Submit(tur, new RaiseUnit(UnitKind.Armour));
        Run(sim, 1);
        Assert.Equal(units + 1, a.Of(tur).Count);
        var u = a.Of(tur)[^1];
        Assert.Equal(UnitKind.Armour, u.Kind);
        Assert.Equal(men + 8000, a.Men(tur), 0);
        Assert.Equal(Math.Max(0, spare - 1), a.Stock(tur, UnitKind.Armour), 9);
        Assert.True(u.Training < 0.3);
        Assert.True(Armies.Power(a, tur) > power);
        Assert.Contains(w.Modifiers.Of(tur), m => m.Source == $"army:raise:{u.Id}");
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.UnitRaised && e.Country == tur);
        // the army now costs more than the 2027 budget pays, and the economy misses the men
        Assert.True(Armies.CostOf(w, tur) > 0);
        Assert.True(Armies.GrowthOf(w, tur) < 0);
        // it trains month by month
        Run(sim, 120);
        Assert.True(u.Training > 0.3);
    }

    [Fact]
    public void Manpower_limits_the_army_and_the_last_unit_cannot_go()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int mne = C("MNE");
        Assert.Equal("no manpower", Armies.CheckRaise(w, mne, UnitKind.Infantry));
        var only = Assert.Single(a.Of(mne));
        sim.Commands.Submit(mne, new DisbandUnit(only.Id));
        Run(sim, 1);
        Assert.Single(a.Of(mne));
        // Montenegro cannot make tanks; Turkey can
        Assert.Equal("industry too weak", Armies.CheckOrder(w, mne, UnitKind.Armour, 1, -1));
        Assert.Null(Armies.CheckOrder(w, C("TUR"), UnitKind.Armour, 1, -1));
    }

    [Fact]
    public void Disbanding_sends_the_men_home_and_the_kit_to_the_store()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int tur = C("TUR");
        var u = a.Of(tur).First(x => x.Kind == UnitKind.Infantry);
        double men = a.Men(tur), store = a.Stock(tur, UnitKind.Infantry), kit = u.Equipment;
        sim.Commands.Submit(tur, new DisbandUnit(u.Id));
        Run(sim, 1);
        Assert.Null(a.Find(tur, u.Id));
        Assert.Equal(men - u.Men, a.Men(tur), 0);
        Assert.True(a.Stock(tur, UnitKind.Infantry) >= store + kit - 0.11); // a week's refill may have used some
        Assert.True(Armies.CostOf(w, tur) < 0); // fewer soldiers than the budget pays for
    }

    [Fact]
    public void The_general_staff_sends_units_to_the_front_and_they_need_time_to_get_there()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int srb = C("SRB");
        Assert.All(a.Of(srb), u => Assert.True(u.InReserve));
        sim.Commands.Submit(srb, new DebugStartWar("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 2);
        var war = Assert.Single(w.Wars.All);
        var sent = a.Of(srb).Where(u => u.War == war.Id).ToList();
        Assert.NotEmpty(sent);
        Assert.Contains(a.Of(srb), u => u.InReserve); // a share stays in reserve
        Assert.All(sent, u => Assert.True(u.Arrive > war.Start));
        Run(sim, 10);
        Assert.Contains(sent, u => u.AtFront(w.Day));
        // a white peace: everyone goes home
        sim.Commands.Submit(srb, new ProposePeace(war.Id, "", false, [], 0));
        Run(sim, 1);
        sim.Commands.Submit(C("KOS"), new AnswerPeace(war.Id, true));
        Run(sim, 8);
        Assert.Empty(w.Wars.All);
        Assert.All(a.Of(srb), u => Assert.True(u.InReserve));
    }

    [Fact]
    public void Only_units_at_the_front_fight_and_they_bleed()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int srb = C("SRB"), kos = C("KOS");
        sim.Commands.Submit(srb, new DebugStartWar("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        var war = Assert.Single(w.Wars.All);
        // Kosovo calls its unit back by hand (the staff had sent it): only its border guards hold the line
        foreach (var u in a.Of(kos).Where(u => !u.InReserve))
            sim.Commands.Submit(kos, new DeployUnit(u.Id, 0));
        sim.Commands.Submit(srb, new SetPosture(war.Id, "KOS", Posture.Attack));
        double young = Young(w, srb);
        Run(sim, 7 * 8);
        Assert.All(a.Of(kos), u => Assert.True(u.InReserve));
        Assert.True(a.Manual(kos));
        Assert.NotEmpty(w.Wars.Taken(war.Id));
        Assert.True(Young(w, srb) < young); // soldiers died
        Assert.True(a.Of(srb).Where(u => u.War == war.Id).All(u => u.Equipment < 1));
    }

    [Fact]
    public void A_unit_sent_by_hand_takes_the_army_out_of_auto_command()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int srb = C("SRB");
        sim.Commands.Submit(srb, new DebugStartWar("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        var war = Assert.Single(w.Wars.All);
        var u = a.Of(srb).First(x => x.InReserve);
        sim.Commands.Submit(srb, new DeployUnit(u.Id, war.Id, "KOS"));
        Run(sim, 1);
        Assert.True(a.Manual(srb));
        Assert.Equal(war.Id, u.War);
        Assert.True(u.OnTheWay(w.Day) || u.AtFront(w.Day));
        // not an enemy, no front
        Assert.Equal("not an enemy", Armies.CheckDeploy(w, srb, u, war.Id, srb));
        sim.Commands.Submit(srb, new DeployUnit(u.Id, 0));
        sim.Commands.Submit(srb, new SetArmyCommand(false));
        Run(sim, 1);
        Assert.False(a.Manual(srb));
    }

    [Fact]
    public void Kit_is_made_at_home_in_turn_or_bought_from_a_great_power_that_sells()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int tur = C("TUR"), isr = C("ISR"), usa = C("USA"), rus = C("RUS");
        double store = a.Stock(tur, UnitKind.Armour);
        sim.Commands.Submit(tur, new OrderArms(UnitKind.Armour, 2));
        Run(sim, 1);
        Assert.Single(a.Orders(tur));
        Assert.True(Armies.CostOf(w, tur) > 0);
        Run(sim, 120); // 2.4 billion at 8 a year
        Assert.Empty(a.Orders(tur));
        Assert.True(a.Stock(tur, UnitKind.Armour) > store + 1.5);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.ArmsDelivered && e.Country == tur);

        Assert.True(Armies.Sells(w, usa, isr));
        Assert.False(Armies.Sells(w, rus, isr) && w.Diplomacy.Opinion(rus, isr) < 0.15);
        Assert.Equal("not a seller", Armies.CheckOrder(w, isr, UnitKind.Armour, 1, tur));
        double isrStore = a.Stock(isr, UnitKind.AirDefence);
        sim.Commands.Submit(isr, new OrderArms(UnitKind.AirDefence, 1, "USA"));
        Run(sim, 2);
        var o = Assert.Single(a.Orders(isr));
        Assert.Equal(usa, o.Seller);
        Run(sim, a.Definition.Army.DeliveryDays);
        Assert.Empty(a.Orders(isr));
        Assert.True(a.Stock(isr, UnitKind.AirDefence) > isrStore + 0.5);
    }

    [Fact]
    public void A_leader_in_danger_builds_up_its_army()
    {
        var sim = NewSim();
        var w = sim.World;
        var a = w.Army!;
        int srb = C("SRB");
        foreach (var c in w.Map.Countries)
            if (w.Politics.Has(c.Index)) sim.SetBrain(c.Index, new Ai.LeaderBrain());
        sim.Commands.Submit(srb, new DebugStartWar("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        Assert.True(Ai.ArmyMind.Target(w, srb) > 1.3);
        Run(sim, 120);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.UnitRaised && e.Motive == Motive.Security);
    }
}
