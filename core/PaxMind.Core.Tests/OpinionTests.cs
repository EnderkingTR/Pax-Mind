using PaxMind.Core.Commands;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class OpinionTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true });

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
        double trust0 = sim.World.Society.Mean(tur, Opinion.Trust);
        double approval0 = sim.World.Society.MeanApproval(tur);
        sim.Commands.Submit(tur, new SetPolicy("anti_corruption", true));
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
        Run(sim, 1);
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
        Assert.True(sim.World.Politics.PolicyActive(tur, sim.World.Politics.Definition.FindPolicy("wage_support")!.Index));
    }

    [Fact]
    public void An_effect_on_a_group_reaches_only_countries_that_have_it()
    {
        var sim = NewSim();
        sim.Commands.Submit(Country("TUR"), new SetPolicy("refugee_returns", true));
        sim.Commands.Submit(Country("GRC"), new SetPolicy("refugee_returns", true));
        sim.Tick();
        var tur = sim.World.Modifiers.Of(Country("TUR"));
        var grc = sim.World.Modifiers.Of(Country("GRC"));
        int syrian = TestMap.Society().For(Country("TUR"))!.Identities.ToList().FindIndex(g => g.Key == "syrian");
        Assert.Contains(tur, m => m.Target.Identity == 1 << syrian);
        Assert.Contains(grc, m => m.Target.Identity == 0);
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
