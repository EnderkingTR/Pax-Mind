using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Economy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class LegislatureTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim(bool blocBills = false)
        => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = blocBills });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static Policy P(WorldState w, string key) => w.Politics.Definition.FindPolicy(key)!;

    private static List<WorldEvent> News(WorldState w, int country, EventKind kind)
        => w.Events.All.Where(e => e.Country == country && e.Kind == kind).ToList();

    [Fact]
    public void Seats_follow_votes_by_the_electoral_system()
    {
        double[] votes = [0.45, 0.35, 0.17, 0.03];
        var pr = Legislatures.Allocate(votes, 100, ElectoralSystem.Proportional, 0.05);
        Assert.Equal(100, pr.Sum());
        Assert.Equal(0, pr[3]); // below the threshold
        Assert.InRange(pr[0], 45, 48); // d'Hondt favours the largest a little
        var cube = Legislatures.Allocate(votes, 100, ElectoralSystem.Majoritarian, 0);
        Assert.Equal(100, cube.Sum());
        Assert.True(cube[0] > 55, "the winner's bonus");
        var mixed = Legislatures.Allocate(votes, 101, ElectoralSystem.Mixed, 0.05);
        Assert.Equal(101, mixed.Sum());
        Assert.InRange(mixed[0], pr[0], cube[0]);
    }

    [Fact]
    public void A_president_without_the_house_starts_in_the_minority()
    {
        var w = TestMap.NewWorld();
        int usa = Country("USA");
        var seats = w.Politics.Seats(usa);
        Assert.Equal(435, seats.Sum());
        Assert.True(seats[w.Politics.GovernmentBloc(usa)] * 2 < 435);
        // a polarised country: neither camp is wiped out, and the president is not loved
        Assert.InRange(w.Society.MeanApproval(usa), 0.3, 0.45);
    }

    [Fact]
    public void Governments_start_with_their_majority_and_the_status_quo_is_free()
    {
        var w = TestMap.NewWorld();
        foreach (var def in w.Politics.Definition.Countries)
        {
            int c = def.Country;
            var seats = w.Politics.Seats(c);
            if (def.Blocs.Count > 0 && def.Blocs[0].StartSeats >= 0)
                Assert.Equal(def.Blocs.Select(b => b.StartSeats), seats); // the real chamber, which the government may not control
            else if (def.Institutions.Legislature.Role == LegislatureRole.Full)
                Assert.True(seats[w.Politics.GovernmentBloc(c)] * 2 > seats.Sum(), $"{TestMap.Get().Countries[c].Tag} has no majority");
            // what is in force on the start date costs nothing extra and moves no one
            var (cost, growth) = EconomyModel.PolicyEffects(w, c);
            Assert.Equal(0, cost);
            Assert.Equal(-Stability.ProtestDrag * w.Society.MeanProtest(c), growth, 9); // only what protests cost
            foreach (var p in w.Politics.Definition.Policies)
                Assert.Equal(p.StartLevel(c), w.Politics.PolicyLevel(c, p.Index));
        }
        Assert.Empty(w.Modifiers.Of(Country("EGY")));
        Assert.Equal(1, w.Politics.PolicyLevel(Country("EGY"), P(w, "fuel_subsidy").Index));
        Assert.Equal(0, w.Politics.PolicyLevel(Country("TUR"), P(w, "fuel_subsidy").Index));
    }

    [Fact]
    public void Removing_what_the_status_quo_gives_takes_its_effects_away()
    {
        var w = TestMap.NewWorld();
        int egy = Country("EGY");
        var fuel = P(w, "fuel_subsidy");
        var mods = SetPolicy.ModifiersAfter(w, egy, fuel, 0, 0);
        // the subsidy's approval is taken back, and taking it hurts on top
        Assert.Contains(mods, m => m.Source == fuel.Source && m.Stat == Stat.Approval && m.Value < 0);
        Assert.Contains(mods, m => m.Source == fuel.RemovedSource);
        // the budget saves what it cost
        w.Politics.SetPolicy(egy, fuel.Index, 0, 0);
        Assert.Equal(-1.0, EconomyModel.PolicyEffects(w, egy).Cost, 9);
    }

    [Fact]
    public void Each_country_decides_its_own_way()
    {
        var w = TestMap.NewWorld();
        var pol = w.Politics.Definition;
        CountryPolitics D(string tag) => pol.For(Country(tag))!;
        Assert.Equal(Route.Law, Legislatures.RouteOf(D("TUR"), P(w, "wage_support")));
        Assert.Equal(Route.Decree, Legislatures.RouteOf(D("TUR"), P(w, "social_media_limits")));
        Assert.Equal(Route.Consultation, Legislatures.RouteOf(D("SAU"), P(w, "income_tax"))); // the Shura is heard
        Assert.Equal(Route.Decree, Legislatures.RouteOf(D("KWT"), P(w, "income_tax")));       // parliament suspended
        Assert.NotNull(D("IRN").Institutions.Council);
        Assert.Null(D("GRC").Institutions.VetoOverride);
    }

    [Fact]
    public void A_bill_without_a_majority_fails()
    {
        int grc = Country("GRC");
        var sim = NewSim();
        var w = sim.World;
        // the government has lost its majority; the left and the nationalists dislike a flexible labour law
        w.Politics.SetSeats(grc, [100, 160, 40]);
        var flex = P(w, "labour_flexibility");
        Assert.True(Legislatures.YesShare(w, grc, flex, 0, 1, -1) <= 0.5);
        sim.Commands.Submit(grc, new SetPolicy("labour_flexibility", true));
        Run(sim, D(w, grc).Institutions.Legislature.Debate + 1);
        Assert.Single(News(w, grc, EventKind.BillSubmitted));
        Assert.Single(News(w, grc, EventKind.BillRejected));
        Assert.Equal(0, w.Politics.PolicyLevel(grc, flex.Index));
        Assert.Empty(w.Politics.Bills(grc));
    }

    [Fact]
    public void A_government_does_not_cut_the_army_for_the_opposition_where_the_army_counts()
    {
        int tur = Country("TUR");
        var w = TestMap.NewWorld();
        var defence = P(w, "defence_spending");
        int kurdish = D(w, tur).Blocs.ToList().FindIndex(b => b.Key == "kurdish");
        Assert.True(Legislatures.EliteStance(w, tur, defence, 1, 0) < 0);
        Assert.True(Legislatures.VotesFor(w, tur, kurdish, defence, 1, 0, kurdish));
        Assert.False(Legislatures.VotesFor(w, tur, w.Politics.GovernmentBloc(tur), defence, 1, 0, kurdish));
        Assert.True(Legislatures.YesShare(w, tur, defence, 1, 0, kurdish) < 0.5);
        // its own bill it passes all the same
        Assert.True(Legislatures.VotesFor(w, tur, w.Politics.GovernmentBloc(tur), defence, 1, 0, -1));
    }

    private static CountryPolitics D(WorldState w, int c) => w.Politics.Definition.For(c)!;

    [Fact]
    public void The_executive_may_veto_a_bill_it_did_not_propose_at_a_price()
    {
        int egy = Country("EGY");
        var sim = NewSim();
        var w = sim.World;
        w.Politics.SetSeats(egy, [240, 356]); // the civil opposition has 60%, less than the 67% that overrides a veto
        var judges = P(w, "judicial_independence");
        PolicyChanges.Submit(w, egy, judges, 1, 1, w.Day, Motive.None, double.NaN, post: false);
        Run(sim, D(w, egy).Institutions.Legislature.Debate + 1);
        var bill = Assert.Single(w.Politics.Bills(egy));
        Assert.Equal(BillStage.Assent, bill.Stage);
        Assert.Single(News(w, egy, EventKind.BillPassed));

        sim.Commands.Submit(egy, new VetoBill(bill.Id));
        sim.Tick();
        Assert.Empty(w.Politics.Bills(egy));
        Assert.Single(News(w, egy, EventKind.BillVetoed));
        Assert.Contains(w.Modifiers.Of(egy), m => m.Source.StartsWith(VetoBill.Source) && m.Stat == Stat.Trust);
        Assert.Equal(0, w.Politics.PolicyLevel(egy, judges.Index));
        sim.Commands.Submit(egy, new VetoBill(bill.Id));
        sim.Tick();
        Assert.Equal("no bill waiting for signature", sim.Journal[^1].Result.Reason);
    }

    [Fact]
    public void An_unsigned_bill_becomes_law_and_a_leader_vetoes_what_it_dislikes()
    {
        int egy = Country("EGY");
        var signed = NewSim();
        signed.World.Politics.SetSeats(egy, [240, 356]);
        var judges = P(signed.World, "judicial_independence");
        PolicyChanges.Submit(signed.World, egy, judges, 1, 1, 0, Motive.None, double.NaN, post: false);
        Run(signed, D(signed.World, egy).Institutions.Legislature.Debate + Legislatures.AssentDays + 2);
        Assert.Equal(1, signed.World.Politics.PolicyLevel(egy, judges.Index));
        var enacted = Assert.Single(News(signed.World, egy, EventKind.PolicyEnacted));
        Assert.Equal("civil", PolicyChanges.Parse(enacted.Subject).Bloc);

        // an AI ruler weighs it: an authoritarian army man does not want independent judges
        var ai = NewSim();
        ai.SetBrain(egy, new LeaderBrain());
        ai.World.Politics.SetSeats(egy, [240, 356]);
        PolicyChanges.Submit(ai.World, egy, judges, 1, 1, 0, Motive.None, double.NaN, post: false);
        Run(ai, D(ai.World, egy).Institutions.Legislature.Debate + Legislatures.AssentDays + 2);
        Assert.Single(News(ai.World, egy, EventKind.BillVetoed));
        Assert.Equal(0, ai.World.Politics.PolicyLevel(egy, judges.Index));
    }

    [Fact]
    public void A_council_blocks_laws_against_its_views()
    {
        int irn = Country("IRN");
        var sim = NewSim();
        var w = sim.World;
        var dress = P(w, "dress_code");
        Assert.Equal(1, w.Politics.PolicyLevel(irn, dress.Index));
        Assert.True(Legislatures.YesShare(w, irn, dress, 1, 0, -1) > 0.5, "the government's majority would pass it");
        sim.Commands.Submit(irn, new SetPolicy("dress_code", false));
        Run(sim, D(w, irn).Institutions.Legislature.Debate + 1);
        Assert.Single(News(w, irn, EventKind.BillBlocked));
        Assert.Equal(1, w.Politics.PolicyLevel(irn, dress.Index));
        // the leader counts the council before it proposes
        Assert.DoesNotContain(LeaderBrain.AgendaChanges(w, irn, 0).Concat(LeaderBrain.AgendaChanges(w, irn, 400)), c => c.Policy == dress && c.Level == 0);
    }

    [Fact]
    public void Courts_may_annul_only_changes_that_cut_rights()
    {
        var w = TestMap.NewWorld();
        var bans = P(w, "party_bans");
        var free = w.Politics.Settings(Country("GRC"));
        var captured = w.Politics.Settings(Country("EGY"));
        Assert.True(Legislatures.CourtChance(free, bans, 0, 1) > 0.3);
        Assert.True(Legislatures.CourtChance(captured, bans, 0, 1) < 0.15);
        Assert.Equal(0, Legislatures.CourtChance(free, bans, 1, 0));
        Assert.Equal(0, Legislatures.CourtChance(free, P(w, "pensions"), 1, 2));
    }

    [Fact]
    public void An_opposition_with_a_majority_passes_its_own_bills()
    {
        int grc = Country("GRC");
        var sim = NewSim(blocBills: true);
        var w = sim.World;
        w.Politics.SetSeats(grc, [100, 160, 40]);
        Run(sim, 200);
        var bills = News(w, grc, EventKind.BillSubmitted).Where(e => PolicyChanges.Parse(e.Subject).Bloc is not null).ToList();
        Assert.NotEmpty(bills);
        Assert.All(bills, b => Assert.Equal("left", PolicyChanges.Parse(b.Subject).Bloc));
        Assert.Contains(w.Events.All, e => e.Country == grc && e.Kind is EventKind.PolicyEnacted or EventKind.PolicyRepealed
            && PolicyChanges.Parse(e.Subject).Bloc == "left");
        // with its majority back, the government faces no bills from the others
        var calm = NewSim(blocBills: true);
        Run(calm, 200);
        Assert.DoesNotContain(calm.World.Events.All, e => e.Country == grc && e.Kind == EventKind.BillSubmitted);
    }
}
