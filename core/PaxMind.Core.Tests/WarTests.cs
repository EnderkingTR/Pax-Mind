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
    public void A_crisis_does_not_lapse_while_the_chamber_considers_the_war()
    {
        var sim = NewSim();
        var w = sim.World;
        int srb = C("SRB");
        sim.Commands.Submit(srb, new MakeDemand("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        int id = Assert.Single(w.Crises.All).Id;
        while (w.Crises.Find(id)!.Stage < Stage.Ultimatum)
        {
            Run(sim, w.Crises.Definition.StageDays);
            sim.Commands.Submit(srb, new Escalate(id));
            Run(sim, 1);
        }
        // AI leaders think once a month, so they too decide in the last days of grace
        Run(sim, w.Crises.Definition.UltimatumDays + w.Crises.Definition.GraceDays - 1);
        sim.Commands.Submit(srb, new DeclareWar(id));
        Run(sim, 1);
        Assert.NotNull(w.Wars.MotionOf(srb));
        Run(sim, w.Crises.Definition.War!.MotionDays + 1);
        Assert.DoesNotContain(w.Events.All, e => e.Kind == EventKind.CrisisBackedDown);
        Assert.True(w.Wars.Between(srb, C("KOS")) is not null || w.Events.All.Any(e => e.Kind == EventKind.WarMotionFailed));
    }

    [Fact]
    public void A_leader_thinks_less_of_a_war_it_must_carry_far()
    {
        var w = NewSim().World;
        (double Win, double Strength) Of(string me, string them)
        {
            var c = new Crisis(0, C(me), C(them), new Demand(DemandKind.Sanction), Stage.Ultimatum, 0, 0, false, []);
            double p = Crises.Odds(w, c, c.Challenger);
            return (Ai.WarMind.WinChance(w, c, c.Challenger), p * p / (p * p + (1 - p) * (1 - p)));
        }
        var near = Of("RUS", "UKR");
        Assert.Equal(near.Strength, near.Win, 9);
        Assert.False(w.Contacts.Near(C("TUR"), C("BRA")));
        var far = Of("TUR", "BRA");
        Assert.True(far.Win < 0.75 * far.Strength, $"{far.Win:F2} {far.Strength:F2}");

        // nor does it open a crisis over sanctions it hardly feels
        w.Diplomacy.SetSanction(C("OST"), C("NLD"), true);
        w.Diplomacy.SetSanction(C("USA"), C("NLD"), true);
        var asks = Ai.CrisisMind.Candidates(w, C("NLD")).Where(x => x.Demand.Kind == DemandKind.Sanction).Select(x => x.Target).ToList();
        Assert.Equal([C("USA")], asks);
    }

    [Fact]
    public void A_second_war_with_the_same_country_is_dearer_until_the_first_is_forgotten()
    {
        var sim = NewSim();
        var w = sim.World;
        int rus = C("RUS"), ukr = C("UKR");
        Assert.Equal(0, Ai.WarMind.Again(w, rus, ukr));
        Run(sim, 1);
        w.Wars.SetTruce(rus, ukr, w.Day + Wars.Settings(w)!.TruceDays);
        double fresh = Ai.WarMind.Again(w, rus, ukr);
        Assert.Equal(Ai.WarMind.AgainCost, fresh, 6);
        Assert.Equal(fresh, Ai.WarMind.Again(w, ukr, rus), 6);
        w.Wars.SetTruce(rus, ukr, w.Day); // the truce is over: three of the thirty years have passed
        Assert.Equal(fresh * (1 - Wars.Settings(w)!.TruceDays / 365.0 / Ai.WarMind.AgainYears), Ai.WarMind.Again(w, rus, ukr), 6);
    }

    [Fact]
    public void War_comes_only_after_the_ultimatum_and_at_any_distance()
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

        // Turkey and Cyprus face each other across a sea crossing (§6.16.3): a war
        var sim2 = NewSim();
        sim2.Commands.Submit(C("TUR"), new DebugStartWar("CYP", DemandKind.Recognise, "east_med"));
        Run(sim2, 1);
        Assert.Single(sim2.World.Wars.All);

        // Iran and Egypt share neither, and Turkey and Brazil not even a continent: distance forbids nothing (§6.16.6)
        var sim3 = NewSim();
        sim3.Commands.Submit(C("IRN"), new DebugStartWar("EGY", DemandKind.Policy, "defence_spending", 0));
        Run(sim3, 1);
        sim3.Commands.Submit(C("TUR"), new DebugStartWar("BRA", DemandKind.Policy, "defence_spending", 0));
        Run(sim3, 1);
        Assert.Equal(2, sim3.World.Wars.All.Count);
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
        sim.Commands.Submit(srb, new ProposePeace(war.Id, ["KOS:goal", $"KOS:cede:{pristina}"]));
        Run(sim, 1);
        Assert.Null(w.Wars.Find(war.Id)!.Offer);
        sim.Commands.Submit(srb, new ProposePeace(war.Id, ["KOS:goal", "KOS:pay:1", .. cede.Select(p => $"KOS:cede:{p}")]));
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
        sim.Commands.Submit(syr, new ProposePeace(war.Id, []));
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
        var call = w.Wars.Find(war.Id)!.Calls.FirstOrDefault(c => c.Side == kos && !w.Diplomacy.Definition.IsBloc(c.Country));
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
    public void A_small_winner_takes_in_no_more_than_its_economy_can()
    {
        var w = NewSim().World;
        int usa = C("USA"), kos = C("KOS"), srb = C("SRB");
        double most = Wars.Settings(w)!.ReparationMost;
        w.Wars.AddReparation(usa, kos, 1.5, 1000);
        Assert.Equal(-most, Wars.CostOf(w, kos), 6);
        Assert.InRange(Wars.CostOf(w, usa), 1e-9, 0.01); // it pays what the other takes
        Assert.Equal(0.5, Wars.Paid(w, kos, srb, 0.5)); // between ordinary pairs nothing changes
    }

    [Fact]
    public void Reparations_expire_in_peacetime()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        var s = Wars.Settings(w)!;
        sim.Commands.Submit(kos, new ProposePeace(war.Id, ["SRB:pay:2"]));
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
                else if (sim.World.Diplomacy.Definition.IsBloc(c.Index)) sim.SetBrain(c.Index, new Ai.PowerBrain());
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
        Assert.Equal("an operation takes no land", Peace.Check(w, war, kos, new([new(kos, ArticleKind.Goal), new(kos, ArticleKind.Cede, pristina)])));
        Assert.Null(Peace.Check(w, war, kos, new([new(kos, ArticleKind.Goal), new(kos, ArticleKind.Pay, 1)])));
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

    [Fact]
    public void When_two_wars_take_the_same_land_the_last_peace_gives_it_back_to_its_owner()
    {
        // found by the fuzzer (§10.6): the second peace brought back the first war's occupier
        var sim = NewSim();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS"), alb = C("ALB");
        sim.Commands.Submit(srb, new DebugStartWar("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        // Serbia took it from Kosovo, then Albania from Serbia
        int p = w.Map.Provinces.First(x => w.Provinces.Owner(x.Id) == kos).Id;
        var first = w.Wars.All.Single(x => x.Attacker == srb);
        var second = w.Wars.Add(alb, srb, first.Demand, w.Day, [alb], [srb], []);
        Wars.Take(w, first, p, srb, w.Day);
        Wars.Take(w, second, p, alb, w.Day);
        Wars.MakePeace(w, first, PeaceTerms.White, w.Day, Motive.None);
        Assert.Equal(alb, w.Provinces.Controller(p)); // the second war goes on
        Wars.MakePeace(w, second, PeaceTerms.White, w.Day, Motive.None);
        Assert.Equal(kos, w.Provinces.Controller(p));
    }

    [Fact]
    public void A_peace_can_go_both_ways_and_keeps_the_two_from_war_for_years()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        var extra = Peace.Options(w, war, kos).First(a => a.Kind == ArticleKind.Demand && a.Demand!.Kind == DemandKind.Policy);
        var terms = new PeaceTerms([new(kos, ArticleKind.Goal), extra, new(srb, ArticleKind.Pay, 2)]);
        Assert.Null(Peace.Check(w, war, srb, terms));
        foreach (var a in terms.Articles) Assert.Equal(a, Peace.Parse(w, Peace.Key(w, war, a)));
        Assert.Equal(Peace.ValueFor(w, war, terms, srb), -Peace.ValueFor(w, war, terms, kos), 9);
        sim.Commands.Submit(srb, ProposePeace.From(w, war, terms));
        Run(sim, 1);
        sim.Commands.Submit(kos, new AnswerPeace(war.Id, true));
        Run(sim, 1);
        Assert.Empty(w.Wars.All);
        Assert.Equal(ClaimStatus.Recognised, w.Crises.Status(war.Demand.Claim));
        Assert.Equal(extra.Demand!.Level, w.Politics.PolicyLevel(kos, extra.Demand.Policy));
        Assert.True(Wars.CostOf(w, srb) > 0); // the winner of the claim pays for it
        // no new war until the truce runs out, from either side
        var d = Crises.DemandsOn(w, kos, srb).First(x => Crises.CheckDemandKind(w, kos, srb, x) is null);
        Assert.Equal("the peace still binds us", WarMotions.Check(w, kos, srb, d, 0));
        Run(sim, Wars.Settings(w)!.TruceDays);
        Assert.NotEqual("the peace still binds us", WarMotions.Check(w, kos, srb, d, 0));
    }

    [Fact]
    public void The_table_turns_down_articles_that_make_no_sense()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        PeaceArticle goal = new(kos, ArticleKind.Goal), pay = new(kos, ArticleKind.Pay, 1);
        Assert.NotNull(Peace.Check(w, war, srb, new([goal, new(srb, ArticleKind.Goal)])));
        Assert.NotNull(Peace.Check(w, war, srb, new([pay, new(srb, ArticleKind.Pay, 1)])));
        Assert.NotNull(Peace.Check(w, war, srb, new([new(kos, ArticleKind.Pay, 4)])));
        Assert.NotNull(Peace.Check(w, war, srb, new([new(kos, ArticleKind.Demand, 0, war.Demand)]))); // the goal, twice
        Assert.NotNull(Peace.Check(w, war, C("ALB"), new([goal])));
        // Greece has many partners it could be asked to leave
        sim.Commands.Submit(C("TUR"), new DebugStartWar("GRC", DemandKind.Policy, "defence_spending", w.Politics.PolicyLevel(C("GRC"), w.Politics.Definition.FindPolicy("defence_spending")!.Index) - 1));
        Run(sim, 1);
        var second = w.Wars.All.Single(x => x.Attacker == C("TUR"));
        var many = Peace.Options(w, second, C("GRC")).Where(a => a.Kind == ArticleKind.Demand).ToList();
        int max = Wars.Settings(w)!.PeaceExtra;
        Assert.True(many.Count > max);
        Assert.Null(Peace.Check(w, second, C("TUR"), new(many.Take(max).ToList())));
        Assert.Equal("too many further demands", Peace.Check(w, second, C("TUR"), new(many.Take(max + 1).ToList())));
        foreach (var bad in new[] { null, "", "XXX:goal", "KOS:cede:x", "KOS:do:Policy:nothing:1", "KOS:do:99:x:1" })
            Assert.False(Peace.Parse(w, bad) is { } a && Peace.Check(w, war, srb, new([a])) is null);
    }

    [Fact]
    public void An_offer_can_be_answered_with_another()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        sim.Commands.Submit(srb, new ProposePeace(war.Id, ["KOS:goal"]));
        Run(sim, 1);
        sim.Commands.Submit(kos, new ProposePeace(war.Id, []));
        Run(sim, 1);
        var offer = w.Wars.Find(war.Id)!.Offer!;
        Assert.Equal(kos, offer.From);
        Assert.True(offer.Terms.IsWhite);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.PeaceRefused && e.Country == kos);
    }

    [Fact]
    public void The_best_terms_stay_within_what_the_other_side_grants()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB");
        foreach (double limit in new[] { 0, 0.1, 0.3, 0.7, 2 })
        {
            var t = Peace.Within(w, war, srb, limit)!;
            Assert.Null(Peace.Check(w, war, srb, t));
            Assert.InRange(Peace.ValueFor(w, war, t, srb), 0, limit);
        }
        var give = Peace.Within(w, war, srb, -0.3)!;
        Assert.Null(Peace.Check(w, war, srb, give));
        Assert.True(Peace.ValueFor(w, war, give, srb) <= -0.3);
        Assert.Null(Peace.Within(w, war, srb, -50));
    }

    [Fact]
    public void A_mediator_brings_peace_only_if_both_sides_say_yes()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        int srb = C("SRB"), kos = C("KOS");
        Assert.Equal("the war is too young", Mediations.Check(w, war, C("GRC"), w.Day));
        Run(sim, Wars.Settings(w)!.MediateStart);
        war = w.Wars.Find(war.Id)!;
        Assert.Equal("a side cannot mediate", Mediations.Check(w, war, srb, w.Day));
        var able = w.Diplomacy.Definition.Actors.Where(c => Mediations.Check(w, war, c, w.Day) is null).ToList();
        Assert.True(able.Count >= 2);
        int first = able[0], next = able[1];

        sim.Commands.Submit(first, new Mediate(war.Id, []));
        Run(sim, 1);
        Assert.Equal(first, w.Wars.Find(war.Id)!.Mediation!.By);
        Assert.Equal("someone is mediating already", Mediations.Check(w, w.Wars.Find(war.Id)!, next, w.Day));
        sim.Commands.Submit(srb, new AnswerMediation(war.Id, true));
        Run(sim, 1);
        Assert.Single(w.Wars.All); // one yes is not enough
        sim.Commands.Submit(kos, new AnswerMediation(war.Id, false));
        Run(sim, 1);
        Assert.Null(Assert.Single(w.Wars.All).Mediation);
        Assert.Equal("mediated too recently", Mediations.Check(w, w.Wars.Find(war.Id)!, first, w.Day));

        double trust = w.Diplomacy.Trust(srb, next), opinion = w.Diplomacy.Opinion(kos, next);
        sim.Commands.Submit(next, new Mediate(war.Id, ["KOS:pay:1"]));
        Run(sim, 1);
        sim.Commands.Submit(srb, new AnswerMediation(war.Id, true));
        sim.Commands.Submit(kos, new AnswerMediation(war.Id, true));
        Run(sim, 1);
        Assert.Empty(w.Wars.All);
        Assert.True(Wars.CostOf(w, kos) > 0);
        Assert.True(w.Diplomacy.Trust(srb, next) > trust && w.Diplomacy.Opinion(kos, next) > opinion);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.MediationSucceeded && e.Country == next);
    }

    [Fact]
    public void A_trusted_mediator_makes_both_sides_settle_for_less_and_finds_terms_they_take()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        Run(sim, Wars.Settings(w)!.MediateStart + 15);
        war = w.Wars.Find(war.Id)!;
        int found = 0;
        foreach (int by in w.Diplomacy.Definition.Actors.Where(c => Mediations.Check(w, war, c, w.Day) is null))
        {
            foreach (int side in new[] { war.Attacker, war.Defender })
                Assert.True(Ai.WarMind.Reservation(w, war, side, by, by) < Ai.WarMind.Reservation(w, war, side, by));
            if (Ai.WarMind.MediationTerms(w, war, by) is not { } t) continue;
            found++;
            Assert.Null(Peace.Check(w, war, war.Attacker, t));
            foreach (int side in new[] { war.Attacker, war.Defender })
                Assert.True(Peace.ValueFor(w, war, t, side) >= Ai.WarMind.Reservation(w, war, side, by, by) - 1e-9);
        }
        Assert.True(found > 0);
    }

    [Fact]
    public void Mediation_left_unanswered_lapses()
    {
        var (sim, war) = KosovoWar();
        var w = sim.World;
        Run(sim, Wars.Settings(w)!.MediateStart);
        int by = w.Diplomacy.Definition.Actors.First(c => Mediations.Check(w, w.Wars.Find(war.Id)!, c, w.Day) is null);
        sim.Commands.Submit(by, new Mediate(war.Id, []));
        Run(sim, 1);
        Assert.NotNull(w.Wars.Find(war.Id)!.Mediation);
        Run(sim, Wars.Settings(w)!.OfferDays + 1);
        Assert.Null(w.Wars.Find(war.Id)!.Mediation);
    }
}
