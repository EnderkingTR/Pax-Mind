using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Tests;

public class CrisisTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim()
        => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static int Claim(WorldState w, string key) => w.Crises.Definition.Claims.First(c => c.Key == key).Index;

    /// <summary>Opens Serbia's demand that Kosovo recognise its claim.</summary>
    private static (Simulation Sim, Crisis Crisis) Kosovo()
    {
        var sim = NewSim();
        sim.Commands.Submit(C("SRB"), new MakeDemand("KOS", DemandKind.Recognise, "kosovo"));
        Run(sim, 1);
        return (sim, Assert.Single(sim.World.Crises.All));
    }

    private static void Climb(Simulation sim, int crisis, Stage to)
    {
        var w = sim.World;
        while (w.Crises.Find(crisis)!.Stage < to)
        {
            Run(sim, w.Crises.Definition.StageDays);
            sim.Commands.Submit(w.Crises.Find(crisis)!.Challenger, new Escalate(crisis));
            Run(sim, 1);
        }
    }

    [Fact]
    public void Data_loads_claims_and_the_ladder()
    {
        var w = TestMap.NewWorld();
        var def = w.Crises.Definition;
        Assert.Equal(4, def.Stages.Count);
        Assert.True(def.Claims.Count >= 10);
        var kosovo = def.Claims[Claim(w, "kosovo")];
        Assert.Equal(C("SRB"), kosovo.Claimant);
        Assert.Equal(ClaimKind.Core, kosovo.Kind);
        Assert.True(def.Claims[Claim(w, "east_jerusalem")].Sacred);
        Assert.All(def.Claims, c => Assert.Equal(ClaimStatus.Active, w.Crises.Status(c.Index)));
        Assert.Equal(def.ResolveStart, w.Crises.Resolve(C("TUR")));
    }

    [Fact]
    public void A_demand_must_fit_the_claims_and_the_rules()
    {
        var w = TestMap.NewWorld();
        int srb = C("SRB"), kos = C("KOS");
        Assert.Null(Crises.CheckDemand(w, srb, kos, new Demand(DemandKind.Recognise, Claim: Claim(w, "kosovo")), 0));
        // it is Serbia's claim: Kosovo can ask Serbia to give it up, not the other way round
        Assert.NotNull(Crises.CheckDemand(w, srb, kos, new Demand(DemandKind.Renounce, Claim: Claim(w, "kosovo")), 0));
        Assert.Null(Crises.CheckDemand(w, kos, srb, new Demand(DemandKind.Renounce, Claim: Claim(w, "kosovo")), 0));
        Assert.NotNull(Crises.CheckDemand(w, srb, C("GRC"), new Demand(DemandKind.Recognise, Claim: Claim(w, "kosovo")), 0));
        // great powers have no crises of their own
        Assert.NotNull(Crises.CheckDemand(w, C("RUS"), C("MDA"), new Demand(DemandKind.Sanction), 0));
        // a policy only the listed way
        int minority = w.Politics.Definition.FindPolicy("minority_language_education")!.Index;
        int now = w.Politics.PolicyLevel(C("BGR"), minority);
        var max = w.Politics.Definition.Policies[minority].Levels.Count - 1;
        if (now < max) Assert.Null(Crises.CheckDemand(w, C("TUR"), C("BGR"), new Demand(DemandKind.Policy, minority, now + 1), 0));
        if (now > 0) Assert.NotNull(Crises.CheckDemand(w, C("TUR"), C("BGR"), new Demand(DemandKind.Policy, minority, now - 1), 0));
    }

    [Fact]
    public void One_crisis_at_a_time_and_a_pause_after_it()
    {
        var (sim, c) = Kosovo();
        var w = sim.World;
        Assert.Single(w.Events.All, e => e.Kind == EventKind.CrisisStarted);
        Assert.NotNull(Crises.CheckDemand(w, C("SRB"), C("BIH"), new Demand(DemandKind.Sanction), w.Day));
        sim.Commands.Submit(C("SRB"), new BackDown(c.Id));
        Run(sim, 1);
        Assert.Empty(w.Crises.All);
        Assert.Equal("a crisis with them ended too recently",
            Crises.CheckDemand(w, C("SRB"), C("KOS"), new Demand(DemandKind.Recognise, Claim: Claim(w, "kosovo")), w.Day));
    }

    [Fact]
    public void Backing_down_costs_more_the_higher_the_rung()
    {
        var (sim, c) = Kosovo();
        var w = sim.World;
        int srb = C("SRB");
        // escalating before the stage days are up is refused
        sim.Commands.Submit(srb, new Escalate(c.Id));
        Run(sim, 1);
        Assert.Equal(Stage.Warning, w.Crises.Find(c.Id)!.Stage);
        Climb(sim, c.Id, Stage.Threat);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.CrisisEscalated);
        double resolve = w.Crises.Resolve(srb);
        sim.Commands.Submit(srb, new BackDown(c.Id));
        Run(sim, 1);
        Assert.True(w.Crises.Resolve(srb) < resolve - 0.05);
        Assert.Contains(w.Modifiers.Of(srb), m => m.Source == $"crisis:{c.Id}:backed" && m.Value < 0);
    }

    [Fact]
    public void Giving_in_does_what_was_asked_and_binds_a_policy()
    {
        var sim = NewSim();
        var w = sim.World;
        int tur = C("TUR"), bgr = C("BGR");
        // a policy others may push Bulgaria up on, with room to go
        var p = w.Crises.Definition.Policies.Where(d => d.Up).Select(d => w.Politics.Definition.Policies[d.Policy])
            .First(x => w.Politics.PolicyLevel(bgr, x.Index) < x.Levels.Count - 1);
        int now = w.Politics.PolicyLevel(bgr, p.Index);
        sim.Commands.Submit(tur, new MakeDemand("BGR", DemandKind.Policy, p.Key, now + 1));
        Run(sim, 1);
        var c = Assert.Single(w.Crises.All);
        sim.Commands.Submit(bgr, new Concede(c.Id));
        Run(sim, 1);
        Assert.Equal(now + 1, w.Politics.PolicyLevel(bgr, p.Index));
        Assert.False(w.Politics.CanChangePolicy(bgr, p.Index, w.Day + 365), "a change under pressure holds for years");
        Assert.Empty(w.Crises.All);
        Assert.True(w.Crises.Resolve(bgr) < w.Crises.Definition.ResolveStart);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.CrisisConceded && e.Country == bgr);
        Assert.Contains(w.Modifiers.Of(bgr), m => m.Source == $"crisis:{c.Id}:conceded" && m.Value < 0);
    }

    [Fact]
    public void A_claim_given_in_to_is_recognised()
    {
        var (sim, c) = Kosovo();
        var w = sim.World;
        sim.Commands.Submit(C("KOS"), new Concede(c.Id));
        Run(sim, 1);
        Assert.Equal(ClaimStatus.Recognised, w.Crises.Status(Claim(w, "kosovo")));
        Assert.Equal(C("KOS"), w.Provinces.Owner(w.Map.Provinces.First(p => p.Key.StartsWith("KOS:")).Id)); // the map does not change
    }

    [Fact]
    public void A_strike_waits_for_the_ultimatum_and_settles_the_crisis()
    {
        var sim = NewSim();
        var w = sim.World;
        int isr = C("ISR"), pse = C("PSE");
        sim.Commands.Submit(isr, new MakeDemand("PSE", DemandKind.Recognise, "east_jerusalem"));
        Run(sim, 1);
        var c = Assert.Single(w.Crises.All);
        Climb(sim, c.Id, Stage.Ultimatum);
        sim.Commands.Submit(isr, new Strike(c.Id));
        Run(sim, 1);
        Assert.NotNull(w.Crises.Find(c.Id)); // too soon
        double odds = Crises.Odds(w, w.Crises.Find(c.Id)!);
        Assert.True(odds > 0.5, $"Israel is the stronger side: {odds}");
        Run(sim, w.Crises.Definition.UltimatumDays);
        sim.Commands.Submit(isr, new Strike(c.Id));
        Run(sim, 1);
        Assert.Empty(w.Crises.All);
        var clash = Assert.Single(w.Events.All, e => e.Kind == EventKind.Clash);
        bool won = clash.Subject.EndsWith(":won");
        Assert.Equal(won ? ClaimStatus.Recognised : ClaimStatus.Active, w.Crises.Status(Claim(w, "east_jerusalem")));
        Assert.True(w.Crises.GrowthOf(isr, w.Day) < 0 && w.Crises.GrowthOf(pse, w.Day) < 0, "both pay in growth");
        Assert.True(w.Diplomacy.Opinion(pse, isr) < w.Diplomacy.StartOpinion(pse, isr) - 0.2);
    }

    [Fact]
    public void An_ultimatum_left_to_run_out_is_a_back_down()
    {
        var (sim, c) = Kosovo();
        var w = sim.World;
        Climb(sim, c.Id, Stage.Ultimatum);
        double resolve = w.Crises.Resolve(C("SRB"));
        Run(sim, w.Crises.Definition.UltimatumDays + w.Crises.Definition.GraceDays + 2);
        Assert.Empty(w.Crises.All);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.CrisisBackedDown && e.Subject == "KOS:ultimatum");
        Assert.True(w.Crises.Resolve(C("SRB")) < resolve - 0.1);
    }

    [Fact]
    public void A_guarantee_shifts_the_odds_and_breaking_it_costs_trust()
    {
        var (sim, c) = Kosovo();
        var w = sim.World;
        int usa = C("USA"), kos = C("KOS");
        double before = Crises.Odds(w, w.Crises.Find(c.Id)!);
        sim.Commands.Submit(kos, new AskGuarantee(c.Id, "USA"));
        Run(sim, 1);
        var r = Assert.Single(w.Crises.RequestsTo(usa));
        sim.Commands.Submit(usa, new AnswerGuarantee(r.Id, true));
        Run(sim, 1);
        Assert.Single(w.Crises.Find(c.Id)!.Guarantees);
        Assert.True(Crises.Odds(w, w.Crises.Find(c.Id)!) < before, "Serbia's chances fall");
        double trust = w.Diplomacy.Trust(kos, usa), resolve = w.Crises.Resolve(usa);
        sim.Commands.Submit(usa, new WithdrawGuarantee(c.Id));
        Run(sim, 1);
        Assert.Empty(w.Crises.Find(c.Id)!.Guarantees);
        Assert.True(w.Diplomacy.Trust(kos, usa) < trust - 0.2);
        Assert.True(w.Crises.Resolve(usa) < resolve);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.GuaranteeBroken);
    }

    [Fact]
    public void Leaders_misread_the_other_side_but_not_their_own()
    {
        var (sim, c) = Kosovo();
        var w = sim.World;
        var srb = w.Politics.LeaderOf(C("SRB"))!;
        // each leader misreads each country its own way; some read differently from others
        var reads = w.Map.Countries.Where(x => w.Politics.Has(x.Index)).Select(x => Crises.Misread(w, srb, x.Index)).ToList();
        Assert.True(reads.Max() - reads.Min() > 0.1);
        Assert.All(reads, r => Assert.InRange(r, 0.2, 1 + w.Crises.Definition.BeliefNoise));
        // the same leader always misreads the same country the same way
        Assert.Equal(Crises.Misread(w, srb, C("KOS")), Crises.Misread(w, srb, C("KOS")));
        Assert.InRange(Crises.Odds(w, c, C("SRB")), 0.01, 0.99);
    }

    [Fact]
    public void Mobilising_costs_money_and_adds_strength()
    {
        var (sim, c) = Kosovo();
        var w = sim.World;
        Climb(sim, c.Id, Stage.Threat);
        double before = Crises.Odds(w, w.Crises.Find(c.Id)!);
        sim.Commands.Submit(C("KOS"), new Mobilise(c.Id));
        Run(sim, 1);
        Assert.True(w.Crises.Find(c.Id)!.TargetMobilised);
        Assert.True(Crises.Odds(w, w.Crises.Find(c.Id)!) < before);
        Assert.Equal(w.Crises.Definition.MobilisationCost, w.Crises.CostOf(C("KOS")), 9);
        Assert.Equal(0, w.Crises.CostOf(C("SRB")), 9);
    }

    [Fact]
    public void Ai_crises_are_deterministic()
    {
        ulong Hash()
        {
            var world = TestMap.NewWorld();
            var sim = new Simulation(world, 11, new SimulationOptions { Parallel = true });
            foreach (var c in world.Map.Countries)
                if (world.Politics.Has(c.Index)) sim.SetBrain(c.Index, new Ai.LeaderBrain());
                else if (world.Diplomacy.Definition.IsBloc(c.Index)) sim.SetBrain(c.Index, new Ai.PowerBrain());
            Run(sim, 900);
            return world.ComputeHash();
        }
        Assert.Equal(Hash(), Hash());
    }

    [Fact]
    public void A_promise_made_under_pressure_holds_for_years_and_longer_in_a_peace()
    {
        var w = NewSim().World;
        var def = w.Crises.Definition;
        Assert.True(def.CommitmentPeaceDays > def.CommitmentDays);
        var tr = w.Diplomacy.Treaties.First(t => t.Kind == TreatyKind.Security && w.Politics.Has(t.A) && w.Politics.Has(t.B));
        int us = tr.A, friend = tr.B, foe = w.Diplomacy.Definition.Actors.First(x => x != us && x != friend && w.Politics.Has(x) && !w.Diplomacy.Sanctions(x, us));

        Crises.Fulfil(w, new Crisis(0, foe, us, new Demand(DemandKind.Treaty, Third: friend), Stage.Ultimatum, 0, 0, false, []), 0, peace: true);
        Assert.Null(w.Diplomacy.TreatyBetween(TreatyKind.Security, us, friend));
        Assert.Equal(def.CommitmentPeaceDays, w.Crises.Bound(us, DemandKind.Treaty, friend)!.Until);
        // neither of the two may offer the pact again; trade is free
        Assert.Equal("gave its word", Foreign.Plan(w, us, new Move(MoveKind.ProposeSecurity, friend), 1).Rejected);
        Assert.Equal("gave its word", Foreign.Plan(w, friend, new Move(MoveKind.ProposeSecurity, us), 1).Rejected);
        Assert.NotEqual("gave its word", Foreign.Plan(w, us, new Move(MoveKind.ProposeTrade, friend), 1).Rejected);

        w.Diplomacy.SetSanction(us, foe, true);
        Crises.Fulfil(w, new Crisis(0, foe, us, new Demand(DemandKind.Sanction), Stage.Ultimatum, 0, 0, false, []), 0);
        Assert.False(w.Diplomacy.Sanctions(us, foe));
        Assert.Equal(def.CommitmentDays, w.Crises.Bound(us, DemandKind.Sanction, foe)!.Until);
        Assert.Equal("gave its word", Foreign.Plan(w, us, new Move(MoveKind.Sanction, foe), 1).Rejected);

        // who sanctions us can no longer hold us to our word
        w.Diplomacy.SetSanction(foe, us, true);
        Assert.Null(w.Crises.Bound(us, DemandKind.Sanction, foe));
        Assert.Null(w.Crises.Bound(us, DemandKind.Treaty, friend));
    }
}
