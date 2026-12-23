using PaxMind.Core.Commands;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class OpinionTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static double ApprovalOf(WorldState w, int country, AgeBand age)
    {
        var by = new double[Cells.AgeBands];
        w.Society.MeanApprovalBy(country, SocietyAxis.Age, by);
        return by[(int)age];
    }

    [Fact]
    public void Starting_approval_and_vote_intention_are_plausible()
    {
        var w = TestMap.NewWorld();
        var soc = w.Society;
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable))
        {
            Assert.InRange(soc.MeanApproval(c.Index), 0.05, 0.8);
            for (int cell = 0; cell < soc.CellsOf(c.Index); cell++)
            {
                Assert.InRange(soc.Approval(c.Index, cell), 0, 1);
                if (soc.BlocCount(c.Index) == 0) continue;
                double sum = Enumerable.Range(0, soc.BlocCount(c.Index)).Sum(b => soc.Support(c.Index, cell, b));
                Assert.Equal(1, sum, 9);
            }
        }
        int tur = Country("TUR");
        Assert.InRange(soc.MeanApproval(tur), 0.35, 0.55);
        var by = new double[Cells.MaxIdentities];
        soc.MeanApprovalBy(tur, SocietyAxis.Identity, by);
        Assert.True(by[1] < by[0] - 0.1, "Kurds should approve of the leader less than Turks");
        // the Kurdish bloc is strongest among Kurds, the government bloc leads overall
        var kurdish = new double[Cells.MaxIdentities];
        soc.MeanSupportBy(tur, SocietyAxis.Identity, 2, kurdish);
        Assert.True(kurdish[1] > 0.4 && kurdish[0] < 0.1);
        Assert.True(soc.MeanSupport(tur, 0) > soc.MeanSupport(tur, 1));
    }

    [Fact]
    public void A_policy_moves_opinion_over_weeks_and_hits_its_targets_hardest()
    {
        int tur = Country("TUR");
        var with = NewSim();
        var without = NewSim();
        with.Commands.Submit(tur, new SetPolicy("social_media_limits", true));
        Run(with, Legislatures.DecreeDays + 1); // a decree takes a week
        Run(without, Legislatures.DecreeDays + 1);
        Run(with, 7);
        Run(without, 7);
        double weekOne = ApprovalOf(without.World, tur, AgeBand.From18To29) - ApprovalOf(with.World, tur, AgeBand.From18To29);
        Run(with, 63);
        Run(without, 63);
        double young = ApprovalOf(without.World, tur, AgeBand.From18To29) - ApprovalOf(with.World, tur, AgeBand.From18To29);
        double old = ApprovalOf(without.World, tur, AgeBand.Over65) - ApprovalOf(with.World, tur, AgeBand.Over65);
        Assert.True(weekOne > 0 && young > weekOne * 2, $"week one {weekOne:F3}, week ten {young:F3}");
        Assert.True(young > old + 0.02, $"young {young:F3}, 65+ {old:F3}");

        var reasons = PublicOpinion.Reasons(with.World, tur, Stat.Approval, CellSelector.Only(SocietyAxis.Age, (int)AgeBand.From18To29));
        var reason = Assert.Single(reasons);
        Assert.Equal("policy:social_media_limits", reason.Source);
        Assert.True(reason.Effect < -0.03);
        Assert.True(PublicOpinion.Target(with.World, tur, Stat.Approval, CellSelector.All)
                  < PublicOpinion.Target(without.World, tur, Stat.Approval, CellSelector.All));
    }

    [Fact]
    public void Trust_moves_slower_than_approval()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        sim.Commands.Submit(tur, new SetPolicy("anti_corruption", true));
        Run(sim, Legislatures.DecreeDays + 1);
        double trust0 = sim.World.Society.Mean(tur, Opinion.Trust);
        double approval0 = sim.World.Society.MeanApproval(tur);
        Run(sim, 28);
        double trustGain = sim.World.Society.Mean(tur, Opinion.Trust) - trust0;
        double target = PublicOpinion.Target(sim.World, tur, Stat.Trust, CellSelector.All) - trust0;
        double approvalGain = sim.World.Society.MeanApproval(tur) - approval0;
        Assert.True(trustGain > 0 && trustGain < target * 0.3, $"trust {trustGain:F4} of {target:F4}");
        Assert.True(approvalGain > trustGain);
    }

    [Fact]
    public void Taking_a_benefit_away_hurts_and_the_anger_passes()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        sim.Commands.Submit(tur, new SetPolicy("fuel_subsidy", true));
        Run(sim, 200);
        sim.Commands.Submit(tur, new SetPolicy("fuel_subsidy", false));
        Run(sim, Legislatures.DecreeDays + 1);
        var mods = sim.World.Modifiers.Of(tur);
        Assert.DoesNotContain(mods, m => m.Source == "policy:fuel_subsidy");
        Assert.Contains(mods, m => m.Source == "policy-removed:fuel_subsidy");
        var reason = PublicOpinion.Reasons(sim.World, tur, Stat.Approval, CellSelector.All).Single(r => r.Source.StartsWith("policy"));
        Assert.True(reason.Effect < -0.05);
        Assert.EndsWith("kaldırıldı", reason.LabelTr);
        Run(sim, 190); // the unions' anger lasts longest: 180 days
        Assert.DoesNotContain(sim.World.Modifiers.Of(tur), m => m.Source.StartsWith("policy")); // spent effects are dropped
    }

    [Fact]
    public void Policy_commands_follow_the_rules()
    {
        int tur = Country("TUR");
        int offMap = TestMap.Get().Countries.First(c => !c.Playable).Index;
        var sim = NewSim();
        sim.Commands.Submit(tur, new SetPolicy("no_such_policy", true));
        sim.Commands.Submit(tur, new SetPolicy("wage_support", false));
        sim.Commands.Submit(tur, new SetPolicy("wage_support", true));
        sim.Commands.Submit(tur, new SetPolicy("wage_support", true));
        sim.Commands.Submit(offMap, new SetPolicy("wage_support", true));
        sim.Tick();
        Assert.Equal([false, false, true, false, false], sim.Journal.Select(r => r.Result.Accepted));
        Assert.Equal(["no such policy", "already at that level", null, "a bill on it is on its way", "the issuer has no government"],
            sim.Journal.Select(r => r.Result.Reason));
        // a law: on its way, not in force yet
        int wage = sim.World.Politics.Definition.FindPolicy("wage_support")!.Index;
        Assert.False(sim.World.Politics.PolicyActive(tur, wage));
        Assert.Equal(Route.Law, sim.World.Politics.PendingBill(tur, wage)!.Route);
        sim.Commands.Submit(tur, new SetPolicy("wage_support", 5));
        sim.Tick();
        Assert.Equal("no such level", sim.Journal[^1].Result.Reason);
    }

    [Fact]
    public void An_effect_on_a_group_reaches_only_countries_that_have_it()
    {
        var w = TestMap.NewWorld();
        var returns = w.Politics.Definition.FindPolicy("refugee_returns")!;
        var tur = SetPolicy.ModifiersAfter(w, Country("TUR"), returns, 1, 0);
        var grc = SetPolicy.ModifiersAfter(w, Country("GRC"), returns, 1, 0);
        int syrian = TestMap.Society().For(Country("TUR"))!.Identities.ToList().FindIndex(g => g.Key == "syrian");
        Assert.Contains(tur, m => m.Target.Identity == 1 << syrian);
        Assert.Contains(grc, m => m.Target.Identity == 0);
    }

    private static double PolicyEffect(IEnumerable<Modifier> mods, Policy p, int day)
        => mods.Where(m => m.Source == p.Source && m.Stat == Stat.Approval).Sum(m => m.Value * m.Strength(day));

    [Fact]
    public void People_get_used_to_what_they_are_given()
    {
        var w = TestMap.NewWorld();
        int tur = Country("TUR");
        var fuel = w.Politics.Definition.FindPolicy("fuel_subsidy")!;
        var given = fuel.Levels[1].Effects.Where(e => e.Stat == Stat.Approval).ToList();
        var mods = SetPolicy.ModifiersAfter(w, tur, fuel, 1, 0);
        Assert.Equal(given.Sum(e => e.Value), PolicyEffect(mods, fuel, 0), 9); // all of it at first
        Assert.Equal(given.Sum(e => e.Value * e.Lasting * SetPolicy.Habit), PolicyEffect(mods, fuel, 1000), 9);
    }

    [Fact]
    public void Giving_back_what_was_taken_wins_no_more_than_the_taking_cost()
    {
        var w = TestMap.NewWorld();
        int tur = Country("TUR");
        var vat = w.Politics.Definition.FindPolicy("vat")!;
        int start = vat.StartLevel(tur);
        w.Modifiers.Replace(tur, SetPolicy.ModifiersAfter(w, tur, vat, start + 1, 0));
        w.Politics.SetPolicy(tur, vat.Index, start + 1, 0);
        double taken = PolicyEffect(w.Modifiers.Of(tur), vat, 0);
        Assert.True(taken < 0);
        w.Modifiers.Replace(tur, SetPolicy.ModifiersAfter(w, tur, vat, start, 400)); // everyone is used to it by now
        double back = PolicyEffect(w.Modifiers.Of(tur), vat, 400);
        Assert.True(back > 0 && back <= -taken, $"taken {taken:F3}, back {back:F3}");
        Assert.Equal(0, PolicyEffect(w.Modifiers.Of(tur), vat, 2000), 9); // the status quo again
    }

    [Fact]
    public void Ruling_wears_a_leader_out_and_a_new_one_starts_fresh()
    {
        int tur = Country("TUR");
        double At(int day, int since)
        {
            var w = TestMap.NewWorld();
            w.Politics.ReplaceRuler(tur, w.Politics.GovernmentBloc(tur), w.Politics.LeaderOf(tur)! with { Since = since });
            w.Day = day;
            PublicOpinion.WearOffice(w, tur);
            PublicOpinion.WearOffice(w, tur); // refreshed, not added up
            return w.Modifiers.Of(tur).Where(m => m.Source == PublicOpinion.WearSource).Sum(m => m.Value);
        }
        Assert.Equal(0, At(PublicOpinion.Honeymoon, 0));
        Assert.Equal(-PublicOpinion.WearPerYear, At(PublicOpinion.Honeymoon + 365, 0), 9);
        Assert.Equal(-PublicOpinion.WearMost, At(9000, 0), 9);
        Assert.Equal(0, At(9000, 8900));
    }

    [Fact]
    public void Modifiers_fade_to_their_lasting_share()
    {
        var m = new Modifier("test", "test", Stat.Approval, 0.1, [0, 0, 0], -1, CellSelector.All, StartDay: 10, Fade: 100, Lasting: 0.4);
        Assert.Equal(1, m.Strength(10), 9);
        Assert.Equal(0.7, m.Strength(60), 9);
        Assert.Equal(0.4, m.Strength(110), 9);
        Assert.Equal(0.4, m.Strength(500), 9);
        Assert.False(m.Spent(500));
        Assert.True((m with { Lasting = 0 }).Spent(110));
        Assert.Equal(0.1 + 0.2 * 0.5, m with { Lean = [0, 0.2, 0] } is var lean ? lean.On(0, 0.5, 0, 1) : 0, 9);
    }
}
