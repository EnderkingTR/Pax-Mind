using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Modifiers;

namespace PaxMind.Core.Tests;

/// <summary>Claims opened in play (TASARIM.md §6.15.1).</summary>
public class ClaimTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim()
        => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    /// <summary>A province of one country that another may claim now, on a given ground.</summary>
    private static int Claimable(WorldState w, string by, string of, ClaimKind? ground = null)
        => w.Contacts.Owned(C(of)).First(p => Claims.Check(w, C(by), p, 0) is null && (ground is null || Claims.Ground(w, C(by), p) == ground));

    [Fact]
    public void Only_land_within_reach_and_never_a_capital_can_be_claimed()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR"), bgr = C("BGR"), chl = C("CHL");
        Assert.Equal("already ours", Claims.Check(w, tur, w.Contacts.Owned(tur)[0], 0));
        Assert.Equal("their capital", Claims.Check(w, tur, w.Crises.Definition.Capital(bgr), 0));
        Assert.Contains(w.Contacts.Owned(chl), p => Claims.Check(w, tur, p, 0) == "not next to our land");
        int hatay = w.Map.Provinces.First(p => p.Key == "TUR:Hatay").Id;
        Assert.Equal("already claimed", Claims.Check(w, C("SYR"), hatay, 0));
    }

    [Fact]
    public void A_claim_without_ground_costs_standing_everywhere_and_can_be_pressed_in_a_crisis()
    {
        var sim = NewSim();
        var w = sim.World;
        int irn = C("IRN"), irq = C("IRQ"), bra = C("BRA");
        int p = w.Contacts.Owned(irq).Where(x => Claims.Check(w, irn, x, 0) is null).OrderByDescending(x => Claims.Offence(w, irn, x)).First();
        Assert.Equal(ClaimKind.Conquest, Claims.Ground(w, irn, p));
        double opinion = w.Diplomacy.Opinion(bra, irn), theirs = w.Diplomacy.Trust(irq, irn);
        sim.Commands.Submit(irn, new OpenClaim(p));
        Run(sim, 2);
        var claim = w.Crises.Claims.Last();
        Assert.True(w.Crises.IsOpened(claim));
        Assert.True(w.Diplomacy.Opinion(bra, irn) < opinion - 0.02);
        Assert.True(w.Diplomacy.Trust(irq, irn) < theirs);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.ClaimOpened && e.Subject == $"{p}:IRQ:conquest");
        // not twice, nor another so soon
        sim.Commands.Submit(irn, new OpenClaim(p));
        Run(sim, 1);
        Assert.Equal("already claimed", sim.Journal[^1].Result.Reason);
        Assert.Contains(Crises.DemandsOn(w, irn, irq), d => d.Kind == DemandKind.Recognise && d.Claim == claim.Index);
        sim.Commands.Submit(irn, new MakeDemand("IRQ", DemandKind.Recognise, claim.Key));
        Run(sim, 1);
        Assert.Equal(claim.Index, Assert.Single(w.Crises.LedBy(irn)).Demand.Claim);
    }

    [Fact]
    public void Land_where_kin_live_is_claimed_at_less_cost()
    {
        var w = TestMap.NewWorld();
        var kin = (from c in w.Map.Countries where w.Politics.Has(c.Index)
                   from o in w.Map.Countries where o.Index != c.Index && w.Politics.Has(o.Index) && w.Contacts.ByLand(c.Index, o.Index)
                   from p in w.Contacts.Owned(o.Index)
                   where Claims.Check(w, c.Index, p, 0) is null && Claims.Ground(w, c.Index, p) == ClaimKind.Kin
                   select (By: c.Index, Province: p)).ToList();
        Assert.NotEmpty(kin);
        Assert.All(kin, k => Assert.True(Claims.Offence(w, k.By, k.Province) <= 0.75));
    }

    [Fact]
    public void Land_taken_resists_and_calms_and_the_loser_may_claim_it_back()
    {
        var sim = NewSim();
        var w = sim.World;
        int irn = C("IRN"), irq = C("IRQ");
        int p = Claimable(w, "IRN", "IRQ", ClaimKind.Conquest);
        sim.Commands.Submit(irn, new OpenClaim(p));
        Run(sim, 1);
        double trust = w.Diplomacy.Trust(C("BRA"), irn);
        Wars.Cede(w, p, irq, irn, w.Day);
        Assert.Equal(ClaimStatus.Recognised, w.Crises.Status(w.Crises.Claims.Last().Index));
        double first = w.Society.Resistance(p);
        Assert.True(first > 0.2);
        Run(sim, 8);
        Assert.Contains(w.Modifiers.Of(irn), m => m.Source == Claims.ResistSource && m.Stat == Stat.Approval && m.Value < 0);
        Assert.True(w.Society.ProvinceApproval(p) < w.Society.MeanApproval(irn));
        Assert.True(w.Diplomacy.Trust(C("BRA"), irn) < trust);
        Run(sim, 200);
        Assert.InRange(w.Society.Resistance(p), 0.01, first - 0.01);
        Assert.Equal(ClaimKind.Lost, Claims.Ground(w, irq, p));
        Assert.Equal(0, Claims.Offence(w, irq, p));
        Assert.Null(Claims.Check(w, irq, p, w.Day));
    }

    [Fact]
    public void Land_held_in_a_war_can_be_claimed_and_then_asked_for_in_the_peace()
    {
        var sim = NewSim();
        var w = sim.World;
        int rus = C("RUS"), est = C("EST");
        sim.Commands.Submit(rus, new DebugStartWar("EST", DemandKind.Policy, "defence_spending", 0));
        Run(sim, 1);
        var war = Assert.Single(w.Wars.All);
        sim.Commands.Submit(rus, new SetPosture(war.Id, "EST", Posture.Attack));
        sim.Commands.Submit(est, new SetPosture(war.Id, "RUS", Posture.Defend));
        int p = -1;
        for (int week = 0; week < 60 && p < 0; week++)
        {
            Run(sim, 7);
            p = w.Contacts.Held(rus).FirstOrDefault(x => Claims.Held(w, rus, x) && Claims.Check(w, rus, x, w.Day) is null, -1);
        }
        Assert.True(p > 0, "nothing taken");
        Assert.DoesNotContain(p, Wars.Cedable(w, war, rus));
        sim.Commands.Submit(rus, new OpenClaim(p));
        Run(sim, 1);
        Assert.Contains(p, Wars.Cedable(w, w.Wars.Find(war.Id)!, rus));
    }

    [Fact]
    public void Giving_in_hands_the_land_over_but_an_operation_or_a_skirmish_cannot_take_it()
    {
        var sim = NewSim();
        var w = sim.World;
        int irn = C("IRN"), irq = C("IRQ");
        int p = Claimable(w, "IRN", "IRQ");
        sim.Commands.Submit(irn, new OpenClaim(p));
        Run(sim, 1);
        var claim = w.Crises.Claims.Last();
        sim.Commands.Submit(irn, new ProposeWar("IRQ", DemandKind.Recognise, claim.Key, Operation: true));
        Run(sim, 1);
        Assert.Equal("an operation takes no land", sim.Journal[^1].Result.Reason);
        sim.Commands.Submit(irn, new MakeDemand("IRQ", DemandKind.Recognise, claim.Key));
        Run(sim, 1);
        var c = Assert.Single(w.Crises.LedBy(irn));
        double before = w.Society.Population(irn);
        sim.Commands.Submit(irq, new Concede(c.Id));
        Run(sim, 1);
        Assert.Equal(irn, w.Provinces.Owner(p));
        Assert.True(w.Society.Population(irn) > before);
        Assert.Equal(ClaimStatus.Recognised, w.Crises.Status(claim.Index));
        // the claims of 2027 are about recognition: no land goes with them
        var kosovo = w.Crises.FindClaim("kosovo")!;
        Assert.Equal(0, Claims.LandOf(w, new Demand(DemandKind.Recognise, Claim: kosovo.Index)));
    }

    [Fact]
    public void The_goal_of_a_war_over_a_claim_opened_in_play_is_the_land()
    {
        var sim = NewSim();
        var w = sim.World;
        int rus = C("RUS"), est = C("EST");
        int p = Claimable(w, "RUS", "EST");
        sim.Commands.Submit(rus, new OpenClaim(p));
        Run(sim, 1);
        sim.Commands.Submit(rus, new DebugStartWar("EST", DemandKind.Recognise, w.Crises.Claims.Last().Key));
        Run(sim, 1);
        var war = Assert.Single(w.Wars.All);
        sim.Commands.Submit(rus, new ProposePeace(war.Id, ["EST:goal"]));
        Run(sim, 1);
        sim.Commands.Submit(est, new AnswerPeace(war.Id, true));
        Run(sim, 1);
        Assert.Empty(w.Wars.All);
        Assert.Equal(rus, w.Provinces.Owner(p));
        Assert.Equal(rus, w.Provinces.Controller(p));
    }
}
