using PaxMind.Core.Politics;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;

namespace PaxMind.Core.Tests;

public class WarTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim(bool parallel = false)
        => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = parallel, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    /// <summary>Serbia goes to war with Kosovo over its claim, skipping the ladder.</summary>
    private static (Simulation Sim, War War) KosovoWar(bool parallel = false)
    {
        var sim = NewSim(parallel);
        sim.Commands.Submit(C("SRB"), new DebugStartWar("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        return (sim, Assert.Single(sim.World.Wars.All));
    }

    private static int Province(WorldState w, string key) => w.Map.Provinces.First(p => p.Key == key).Id;

    [Fact]
    public void Data_has_war_numbers_and_a_capital_for_every_country()
    {
        var w = TestMap.NewWorld();
        var s = Wars.Settings(w);
        Assert.NotNull(s);
        Assert.Equal(3, s!.Postures.Count);
        Assert.True(s.Postures[(int)Posture.Attack].Attack > s.Postures[(int)Posture.Press].Attack);
        Assert.True(s.Postures[(int)Posture.Defend].Defence > s.Postures[(int)Posture.Attack].Defence);
        foreach (var c in w.Map.Countries.Where(c => w.Politics.Has(c.Index)))
        {
            int cap = w.Crises.Definition.Capital(c.Index);
            Assert.True(cap > 0, c.Tag);
            Assert.Equal(c.Index, w.Provinces.Owner(cap));
        }
        Assert.False(w.Crises.Definition.Claims.First(c => c.Key == "gulf_islands").Cede);
    }

    [Fact]
    public void War_comes_only_after_the_ultimatum_and_across_a_land_border()
    {
        var sim = NewSim();
        var w = sim.World;
        int srb = C("SRB");
        sim.Commands.Submit(srb, new MakeDemand("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        var c = Assert.Single(w.Crises.All);
        Assert.Equal("only the challenger", Wars.CheckDeclare(w, c, C("KOS"), w.Day));
        Assert.NotNull(Wars.CheckDeclare(w, c, srb, w.Day)); // no ultimatum yet
        while (w.Crises.Find(c.Id)!.Stage < Stage.Ultimatum)
        {
            Run(sim, w.Crises.Definition.StageDays);
            sim.Commands.Submit(srb, new Escalate(c.Id));
            Run(sim, 1);
        }
        Run(sim, w.Crises.Definition.UltimatumDays);
        sim.Commands.Submit(srb, new DeclareWar(c.Id));
        Run(sim, 1);
        // Serbia's war goes to the National Assembly first (§6.16.2)
        Assert.Equal(Route.Law, WarMotions.RouteOf(w, srb, false));
        Assert.NotNull(w.Wars.MotionOf(srb));
        Assert.Empty(w.Wars.All);
        Run(sim, w.Crises.Definition.War!.MotionDays);
        Assert.Null(w.Wars.MotionOf(srb));
        Assert.Empty(w.Crises.All);
        var war = Assert.Single(w.Wars.All);
        Assert.Equal(srb, war.Attacker);
        Assert.NotEmpty(w.Wars.Fronts(war.Id));
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.WarDeclared && e.Country == srb);
        // Kosovo's friends judge who struck first
        Assert.True(w.Diplomacy.Opinion(C("ALB"), srb) < w.Diplomacy.StartOpinion(C("ALB"), srb) - 0.05);
        // no crises while at war
        Assert.Equal("at war", Crises.CheckDemand(w, srb, C("BIH"), new Demand(DemandKind.Sanction), w.Day));

        // Turkey and Cyprus share no land: no war, only a clash
        var sim2 = NewSim();
        sim2.Commands.Submit(C("TUR"), new DebugStartWar("CYP", DemandKind.Recognise, "east_med"));
        Run(sim2, 1);
        Assert.Empty(sim2.World.Wars.All);
    }

    [Fact]
    public void The_stronger_side_on_the_attack_takes_provinces_and_the_map_keeps_the_owner()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        sim.Commands.Submit(srb, new SetPosture(war.Id, "KOS", Posture.Attack));
        sim.Commands.Submit(kos, new SetPosture(war.Id, "SRB", Posture.Defend));
        Run(sim, 7 * 30);
        var taken = w.Wars.Taken(war.Id);
        Assert.NotEmpty(taken);
        foreach (int p in taken.Keys)
        {
            Assert.Equal(kos, w.Provinces.Owner(p));
            Assert.Equal(srb, w.Provinces.Controller(p));
        }
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.ProvinceTaken && e.Country == srb);
        Assert.True(Wars.OccupiedShare(w, kos) > 0);
        Assert.True(Wars.Score(w, war, srb) > 0);
        // both sides tire, and the people feel it
        Assert.True(w.Wars.Exhaustion(srb) > 0.1 && w.Wars.Exhaustion(kos) > w.Wars.Exhaustion(srb));
        Assert.Contains(w.Modifiers.Of(kos), m => m.Source == "war:weary-young" && m.Value < 0);
        Assert.True(Wars.GrowthOf(w, kos) < Wars.GrowthOf(w, srb));
        Assert.True(Wars.CostOf(w, srb) > 0);
    }

    [Fact]
    public void A_peace_can_hand_over_claimed_provinces_held_and_gives_the_rest_back()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        sim.Commands.Submit(srb, new SetPosture(war.Id, "KOS", Posture.Attack));
        sim.Commands.Submit(kos, new SetPosture(war.Id, "SRB", Posture.Defend));
        // the capital cannot be handed over: fight on until Serbia holds another claimed province
        var cede = Wars.Cedable(w, w.Wars.Find(war.Id)!, srb);
        for (int week = 0; week < 80 && cede.Count == 0; week++)
        {
            Run(sim, 7);
            cede = Wars.Cedable(w, w.Wars.Find(war.Id)!, srb);
        }
        Assert.NotEmpty(cede);
        Assert.DoesNotContain(w.Crises.Definition.Capital(kos), cede);
        double srbPeople = w.Society.Population(srb), kosPeople = w.Society.Population(kos);
        double moved = cede.Sum(p => w.Society.ProvincePopulation(p));
        // a province Serbia does not hold may not be asked for
        int pristina = w.Crises.Definition.Capital(kos);
        sim.Commands.Submit(srb, new ProposePeace(war.Id, "SRB", true, [pristina], 0));
        Run(sim, 1);
        Assert.Null(w.Wars.Find(war.Id)!.Offer);
        sim.Commands.Submit(srb, new ProposePeace(war.Id, "SRB", true, [.. cede], 1));
        Run(sim, 1);
        Assert.NotNull(w.Wars.Find(war.Id)!.Offer);
        sim.Commands.Submit(kos, new AnswerPeace(war.Id, true));
        Run(sim, 1);
        Assert.Empty(w.Wars.All);
        Assert.Equal(ClaimStatus.Recognised, w.Crises.Status(w.Crises.Definition.Claims.First(c => c.Key == "kosovo").Index));
        foreach (int p in cede)
        {
            Assert.Equal(srb, w.Provinces.Owner(p));
            Assert.Equal(srb, w.Provinces.Controller(p));
        }
        Assert.Equal(srbPeople + moved, w.Society.Population(srb), 0);
        Assert.Equal(kosPeople - moved, w.Society.Population(kos), 0);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.ProvinceCeded);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.PeaceSigned);
        // reparations: Kosovo pays, Serbia is paid
        Assert.True(Wars.CostOf(w, kos) > 0 && Wars.CostOf(w, srb) < 0);
        // the weariness that is left fades
        Assert.All(w.Modifiers.Of(kos).Where(m => m.Source.StartsWith("war:weary")), m => Assert.True(m.Fade > 0));
    }

    [Fact]
    public void A_white_peace_puts_everything_back_as_it_was()
    {
        var sim = NewSim();
        var w = sim.World;
        int isr = C("ISR"), syr = C("SYR");
        var before = w.Map.Provinces.Select(p => (w.Provinces.Controller(p.Id), w.Provinces.Occupier(p.Id), w.Provinces.OccupiedShare(p.Id))).ToArray();
        sim.Commands.Submit(isr, new DebugStartWar("SYR", DemandKind.Recognise, "golan"));
        Run(sim, 1);
        var war = Assert.Single(w.Wars.All);
        sim.Commands.Submit(isr, new SetPosture(war.Id, "SYR", Posture.Attack));
        Run(sim, 7 * 20);
        Assert.NotEmpty(w.Wars.Taken(war.Id));
        sim.Commands.Submit(syr, new ProposePeace(war.Id, "", false, [], 0));
        Run(sim, 1);
        sim.Commands.Submit(isr, new AnswerPeace(war.Id, true));
        Run(sim, 1);
        Assert.Empty(w.Wars.All);
        var after = w.Map.Provinces.Select(p => (w.Provinces.Controller(p.Id), w.Provinces.Occupier(p.Id), w.Provinces.OccupiedShare(p.Id))).ToArray();
        Assert.Equal(before, after);
    }

    [Fact]
    public void Partners_are_called_and_who_leaves_is_trusted_less()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int kos = C("KOS");
        var call = w.Wars.Find(war.Id)!.Calls.FirstOrDefault(c => c.Side == kos && !w.Diplomacy.Definition.IsPower(c.Country));
        if (call is null)
        {
            // Kosovo's partners are great powers here: take any call
            call = Assert.Single(w.Wars.Find(war.Id)!.Calls.Take(1));
        }
        int ally = call.Country, side = call.Side;
        sim.Commands.Submit(ally, new AnswerCall(war.Id, true));
        Run(sim, 1);
        Assert.Contains(ally, w.Wars.Find(war.Id)!.Members(side));
        double trust = w.Diplomacy.Trust(side, ally);
        sim.Commands.Submit(side, new LeaveWar(war.Id));
        Run(sim, 1);
        Assert.Contains(side, w.Wars.Find(war.Id)!.Members(side)); // a main side cannot leave
        sim.Commands.Submit(ally, new LeaveWar(war.Id));
        Run(sim, 1);
        Assert.DoesNotContain(ally, w.Wars.Find(war.Id)!.Members(side));
        Assert.True(w.Diplomacy.Trust(side, ally) < trust - 0.2);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.WarLeft && e.Country == ally);
    }

    [Fact]
    public void Calls_left_unanswered_lapse_as_a_refusal()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        Assert.NotEmpty(war.Calls);
        Run(sim, Wars.Settings(w)!.CallDays + 2);
        Assert.Empty(w.Wars.Find(war.Id)!.Calls);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.WarCallRefused);
    }

    [Fact]
    public void Reparations_expire_in_peacetime()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        var s = Wars.Settings(w)!;
        sim.Commands.Submit(kos, new ProposePeace(war.Id, "KOS", false, [], 2));
        Run(sim, 1);
        sim.Commands.Submit(srb, new AnswerPeace(war.Id, true));
        Run(sim, 1);
        Assert.Empty(w.Wars.All);
        Assert.True(Wars.CostOf(w, srb) > 0);
        Assert.True(Wars.CostOf(w, kos) < 0);
        Assert.NotEmpty(w.Wars.ReparationsOf(srb));
        Assert.NotEmpty(w.Wars.ReparationsOf(kos));

        // advance past the reparation term while country 0 is at peace
        Run(sim, s.ReparationYears * 365 + 31);
        Assert.Equal(0, Wars.CostOf(w, srb));
        Assert.Equal(0, Wars.CostOf(w, kos));
        Assert.Empty(w.Wars.ReparationsOf(srb));
        Assert.Empty(w.Wars.ReparationsOf(kos));
    }

    [Fact]
    public void Wars_are_deterministic_across_threads()
    {
        ulong Hash(bool parallel)
        {
            var (sim, _) = KosovoWar(parallel);
            foreach (var c in sim.World.Map.Countries)
                if (sim.World.Politics.Has(c.Index)) sim.SetBrain(c.Index, new Ai.LeaderBrain());
                else if (sim.World.Diplomacy.Definition.IsPower(c.Index)) sim.SetBrain(c.Index, new Ai.PowerBrain());
            Run(sim, 400);
            return sim.World.ComputeHash();
        }
        Assert.Equal(Hash(false), Hash(true));
    }

    [Fact]
    public void An_operation_skips_a_chamber_that_does_not_decide_it_calls_no_one_and_takes_no_land()
    {
        var sim = NewSim();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        Assert.Equal(Route.Law, WarMotions.RouteOf(w, srb, false));
        Assert.Equal(Route.Decree, WarMotions.RouteOf(w, srb, true));
        double before = w.Diplomacy.Opinion(C("ALB"), srb);
        sim.Commands.Submit(srb, new ProposeWar("KOS", DemandKind.Recognise, "kosovo", Operation: true));
        Run(sim, 1);
        var war = Assert.Single(w.Wars.All);
        Assert.True(war.Operation);
        Assert.Empty(war.Calls);
        Assert.Null(w.Wars.MotionOf(srb));
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.OperationStarted && e.Country == srb);
        Assert.DoesNotContain(w.Events.All, e => e.Kind == EventKind.WarDeclared);
        Assert.True(w.Diplomacy.Opinion(C("ALB"), srb) < before);
        // the demand and reparations may be had, land may not
        int pristina = w.Map.Provinces.First(p => w.Provinces.Owner(p.Id) == kos).Id;
        Assert.Equal("an operation takes no land", Wars.CheckTerms(w, war, kos, new PeaceTerms(srb, true, [pristina], 1)));
        Assert.Null(Wars.CheckTerms(w, war, kos, new PeaceTerms(srb, true, [], 1)));
    }

    [Fact]
    public void Turkey_takes_even_an_operation_to_its_assembly_and_a_declared_war_without_a_crisis_waits_for_the_vote()
    {
        var sim = NewSim();
        var w = sim.World;
        int tur = C("TUR"), syr = C("SYR");
        Assert.Equal(Route.Law, WarMotions.RouteOf(w, tur, true));
        sim.Commands.Submit(tur, new ProposeWar("SYR", DemandKind.Recognise, "hatay", Operation: true));
        Run(sim, 1);
        Assert.Empty(w.Wars.All); // hatay is Syria's claim on Turkey, not the other way round
        var d = new Demand(DemandKind.Sanction);
        Assert.Equal("no sanctions to lift", WarMotions.Check(w, tur, syr, d, 0));

        // Greece decides by decree, at once
        int grc = C("GRC");
        sim.Commands.Submit(grc, new ProposeWar("TUR", DemandKind.Recognise, "aegean_gr"));
        Run(sim, 1);
        var war = Assert.Single(w.Wars.All);
        Assert.Equal(grc, war.Attacker);
        Assert.False(war.Operation);
        Assert.Empty(w.Crises.All);
    }

    [Fact]
    public void A_chamber_turns_down_an_unwanted_war_and_the_leader_pays_for_it()
    {
        var sim = NewSim();
        var w = sim.World;
        int rou = C("ROU"), bgr = C("BGR");
        // a war over a policy, with no claim and no grudge: Romania's parties will not have it
        var def = w.Crises.Definition;
        var (key, level) = Enumerable.Range(0, w.Politics.Definition.Policies.Count)
            .Where(i => def.DemandPolicy(i) is not null)
            .SelectMany(i => Enumerable.Range(0, w.Politics.Definition.Policies[i].Levels.Count).Select(l => (i, l)))
            .Where(x => Crises.CheckDemandKind(w, rou, bgr, new Demand(DemandKind.Policy, x.i, x.l)) is null)
            .Select(x => (w.Politics.Definition.Policies[x.i].Key, x.l)).First();
        var d = new Demand(DemandKind.Policy, w.Politics.Definition.FindPolicy(key)!.Index, level);
        Assert.False(WarMotions.WouldPass(w, rou, bgr, d, false));
        double resolve = w.Crises.Resolve(rou);
        sim.Commands.Submit(rou, new ProposeWar("BGR", DemandKind.Policy, key, level));
        Run(sim, 1);
        Assert.NotNull(w.Wars.MotionOf(rou));
        Assert.Equal("a motion is already on its way", WarMotions.Check(w, rou, bgr, d, 0));
        Run(sim, def.War!.MotionDays);
        Assert.Empty(w.Wars.All);
        Assert.Null(w.Wars.MotionOf(rou));
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.WarMotionFailed && e.Country == rou);
        Assert.True(w.Crises.Resolve(rou) < resolve);
        Assert.Contains(w.Modifiers.Of(rou), m => m.Source.StartsWith("war-motion:"));
    }
}
