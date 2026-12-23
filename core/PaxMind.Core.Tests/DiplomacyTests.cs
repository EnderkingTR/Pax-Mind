using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;

namespace PaxMind.Core.Tests;

public class DiplomacyTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim()
        => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static List<WorldEvent> News(WorldState w, EventKind kind) => w.Events.All.Where(e => e.Kind == kind).ToList();

    [Fact]
    public void Data_loads_powers_relations_and_the_eu()
    {
        var w = TestMap.NewWorld();
        var def = w.Diplomacy.Definition;
        foreach (var tag in new[] { "USA", "RUS", "EUU", "CHN" }) Assert.True(def.IsPower(C(tag)), tag);
        Assert.False(def.IsPower(C("TUR")));
        Assert.Equal(C("EUU"), def.Eu);
        Assert.Contains(C("GRC"), def.EuMembers);
        Assert.True(w.Diplomacy.Opinion(C("EUU"), C("RUS")) < -0.5, "written: the EU sees Russia badly");
        Assert.True(w.Diplomacy.Sanctions(C("USA"), C("IRN")), "start sanctions");
        Assert.True(w.Diplomacy.Aid(C("USA"), C("ISR")) > 3);
        // derived pairs stay in range and the start is the status quo: no economic effect yet
        Assert.InRange(w.Diplomacy.Opinion(C("SVN"), C("OMN")), -1, 1);
        var (cost, growth) = w.Diplomacy.EconomicEffects(C("EGY"));
        Assert.Equal(0, cost, 9);
        Assert.Equal(0, growth, 9);
    }

    [Fact]
    public void A_statement_moves_opinion_for_a_while_and_cannot_be_repeated_at_once()
    {
        var sim = NewSim();
        var w = sim.World;
        int tur = C("TUR"), grc = C("GRC");
        double before = w.Diplomacy.Opinion(grc, tur);
        sim.Commands.Submit(tur, new ForeignMove(MoveKind.Condemn, "GRC"));
        Run(sim, 1);
        Assert.Single(News(w, EventKind.Statement));
        Assert.True(w.Diplomacy.Opinion(grc, tur) < before - 0.05, "the target took offence");
        Assert.NotEmpty(w.Diplomacy.Reasons(grc, tur, RelationStat.Opinion));
        sim.Commands.Submit(tur, new ForeignMove(MoveKind.Condemn, "GRC"));
        Run(sim, 1);
        Assert.Single(News(w, EventKind.Statement)); // cooldown
        Run(sim, 800);
        Assert.DoesNotContain(w.Diplomacy.ModifiersOf(grc), m => m.Target == tur && m.Source.StartsWith("statement")); // words fade entirely
    }

    [Fact]
    public void An_offer_becomes_a_treaty_with_its_id_and_leaving_it_costs_trust()
    {
        var sim = NewSim();
        var w = sim.World;
        int srb = C("ALB"), hun = C("RUS");
        Assert.Null(w.Diplomacy.TreatyBetween(TreatyKind.Trade, srb, C("CHN")));
        sim.Commands.Submit(srb, new ForeignMove(MoveKind.ProposeTrade, "CHN"));
        Run(sim, 1);
        var offer = Assert.Single(w.Diplomacy.ProposalsTo(C("CHN")));
        sim.Commands.Submit(C("CHN"), new ForeignMove(MoveKind.Accept, Id: offer.Id));
        Run(sim, 1);
        var treaty = w.Diplomacy.TreatyBetween(TreatyKind.Trade, srb, C("CHN"));
        Assert.NotNull(treaty);
        Assert.Equal(offer.Id, treaty!.Id);
        Assert.Empty(w.Diplomacy.ProposalsTo(C("CHN")));
        Assert.True(w.Diplomacy.EconomicEffects(srb).Growth > 0, "trade helps growth");

        double partner = w.Diplomacy.Opinion(C("CHN"), srb), bystander = w.Diplomacy.Trust(hun, srb);
        sim.Commands.Submit(srb, new ForeignMove(MoveKind.Leave, Id: treaty.Id));
        Run(sim, 1);
        Assert.Null(w.Diplomacy.TreatyBetween(TreatyKind.Trade, srb, C("CHN")));
        Assert.True(w.Diplomacy.Opinion(C("CHN"), srb) < partner - 0.2);
        Assert.True(w.Diplomacy.Trust(hun, srb) < bystander, "others trust a treaty-breaker less");
        Assert.Single(News(w, EventKind.TreatyBroken));
    }

    [Fact]
    public void An_unanswered_offer_lapses_and_blocks_another_for_a_year()
    {
        var sim = NewSim();
        var w = sim.World;
        int alb = C("KOS");
        sim.Commands.Submit(alb, new ForeignMove(MoveKind.ProposeTrade, "CHN"));
        Run(sim, DiplomacyTable.ProposalDays + 2);
        Assert.Empty(w.Diplomacy.ProposalsTo(C("CHN")));
        Assert.True(w.Diplomacy.RecentlyRefused(alb, C("CHN"), w.Day));
        var plan = Foreign.Plan(w, alb, new Move(MoveKind.ProposeTrade, C("CHN")), w.Day);
        Assert.NotNull(plan.Rejected);
    }

    [Fact]
    public void Sanctions_hurt_the_target_and_rally_its_people()
    {
        var sim = NewSim();
        var w = sim.World;
        int usa = C("USA"), tur = C("TUR");
        sim.Commands.Submit(usa, new ForeignMove(MoveKind.Sanction, "TUR"));
        Run(sim, 1);
        Assert.True(w.Diplomacy.Sanctions(usa, tur));
        Assert.True(w.Diplomacy.EconomicEffects(tur).Growth < -0.5, "a great power's sanctions bite");
        Assert.Contains(w.Modifiers.Of(tur), m => m.Source.StartsWith("rally:"));
        Assert.True(w.Diplomacy.Opinion(tur, usa) < w.Diplomacy.StartOpinion(tur, usa) - 0.3);
        // the economy feels it through the same policy effects the budget uses
        Assert.True(EconomyModel.PolicyEffects(w, tur).Growth < -0.5);

        sim.Commands.Submit(usa, new ForeignMove(MoveKind.LiftSanction, "TUR"));
        Run(sim, 1);
        Assert.False(w.Diplomacy.Sanctions(usa, tur));
        Assert.Equal(0, w.Diplomacy.EconomicEffects(tur).Growth, 6);
    }

    [Fact]
    public void Aid_is_capped_for_small_givers_and_wins_the_receiver_over()
    {
        var w = TestMap.NewWorld();
        int sau = C("SAU"), jor = C("JOR");
        double gdp = w.Diplomacy.Gdp(sau);
        var tooMuch = Foreign.Plan(w, sau, new Move(MoveKind.Aid, jor, gdp * Foreign.MaxAidShare * 1.5), w.Day);
        Assert.NotNull(tooMuch.Rejected);
        var fine = Foreign.Plan(w, sau, new Move(MoveKind.Aid, jor, 1.0), w.Day);
        Assert.Null(fine.Rejected);
        Assert.True(fine.Cost > 0, "aid is paid from the giver's budget");
        Assert.Contains(fine.Relations, r => r.Holder == jor && r.Mod.Stat == RelationStat.Opinion && r.Mod.Value > 0);
    }

    [Fact]
    public void The_eu_needs_every_member()
    {
        var sim = NewSim();
        var w = sim.World;
        int eu = C("EUU"), tur = C("TUR");
        // Cyprus and Greece see Turkey badly: no EU security treaty with it
        sim.Commands.Submit(eu, new ForeignMove(MoveKind.ProposeSecurity, "TUR"));
        Run(sim, 1);
        var veto = Assert.Single(News(w, EventKind.EuVeto));
        Assert.True(w.Diplomacy.Opinion(veto.Country, tur) < w.Diplomacy.Definition.EuVetoBelow);
        Assert.Empty(w.Diplomacy.ProposalsTo(tur));

        // a member fond of a country blocks sanctions against it
        int srb = C("ISR"), cyp = C("CYP"); // the EU gives Serbia aid, so Israel
        w.Diplomacy.Add(cyp, new RelationModifier(srb, RelationStat.Opinion, -1, "test", "test", 1, 0, 0, 1));
        var plan = Foreign.Plan(w, eu, new Move(MoveKind.Sanction, srb), w.Day);
        Assert.True(plan.EuBlocker >= 0, plan.Rejected);
        Assert.True(w.Diplomacy.Opinion(plan.EuBlocker, srb) > -w.Diplomacy.Definition.EuVetoBelow);
        // and members do not sign separate trade deals inside the single market
        Assert.NotNull(Foreign.Plan(w, C("GRC"), new Move(MoveKind.ProposeTrade, eu), w.Day).Rejected);
    }

    [Fact]
    public void Leaders_answer_offers_and_powers_act_by_rule()
    {
        var sim = NewSim();
        var w = sim.World;
        int usa = C("USA"), grc = C("CYP");
        sim.SetBrain(grc, new LeaderBrain());
        sim.Commands.Submit(usa, new ForeignMove(MoveKind.ProposeSecurity, "CYP"));
        Run(sim, 40);
        Assert.Empty(w.Diplomacy.ProposalsTo(grc)); // answered or lapsed, never left hanging
        Assert.True(News(w, EventKind.TreatySigned).Count + News(w, EventKind.TreatyRefused).Count == 1
                    || w.Diplomacy.RecentlyRefused(usa, grc, w.Day));

        // a power sanctions a country it cares about once relations collapse
        var w2 = TestMap.NewWorld();
        int eu = C("EUU");
        var def = w2.Diplomacy.Definition;
        int most = def.Power(eu)!.Interests.Where(kv => def.IsActor(kv.Key) && !def.InEu(kv.Key) && !w2.Diplomacy.Sanctions(eu, kv.Key))
            .OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
        foreach (int m in def.EuMembers.Append(eu))
            w2.Diplomacy.Add(m, new RelationModifier(most, RelationStat.Opinion, -1, "test", "test", -2, 0, 0, 1));
        foreach (int a in def.Actors.Where(a => w2.Diplomacy.Aid(eu, a) > 0)) w2.Diplomacy.SetAid(eu, a, 0, 0);
        var moves = PowerBrain.Decide(w2, eu, w2.Day);
        Assert.Contains(moves, m => m is ForeignMove { Kind: MoveKind.Sanction });
    }

    [Fact]
    public void Diplomacy_is_deterministic_with_every_brain()
    {
        ulong RunOnce(bool parallel)
        {
            var sim = new Simulation(TestMap.NewWorld(), 11, new SimulationOptions { Parallel = parallel });
            foreach (var c in sim.World.Map.Countries)
            {
                if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
                if (c.Kind == Map.CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
            }
            Run(sim, 400);
            return sim.World.ComputeHash();
        }
        Assert.Equal(RunOnce(false), RunOnce(true));
    }
}
