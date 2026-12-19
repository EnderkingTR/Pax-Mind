using PaxMind.Core.Commands;
using PaxMind.Core.Information;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class InformationTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim()
        => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static double TargetOf(WorldState w, int country, CellSelector who) => PublicOpinion.Target(w, country, Stat.Approval, who);

    private static readonly CellSelector Young = CellSelector.All with { Age = 1 };
    private static readonly CellSelector Old = CellSelector.All with { Age = 8 };

    [Fact]
    public void Data_loads_topics_channels_and_tones()
    {
        var w = TestMap.NewWorld();
        var def = w.Information.Definition;
        Assert.Equal(8, def.Topics.Count);
        Assert.Equal(4, def.Channels.Count);
        Assert.True(def.ToneIndex("unifying") >= 0 && def.ToneIndex("polarising") >= 0);
        Assert.Equal(def.CredibilityStart, w.Information.Credibility(C("TUR")));
        // a closed press holds television; a free one does not
        Assert.True(w.Information.Control(C("EGY"), 0) > w.Information.Control(C("GRC"), 0) + 0.2);
    }

    [Fact]
    public void An_address_moves_approval_by_views_and_cannot_be_repeated_at_once()
    {
        var sim = NewSim();
        var w = sim.World;
        int tur = C("TUR");
        double before = TargetOf(w, tur, CellSelector.All);
        sim.Commands.Submit(tur, new GiveAddress("economy", "jobs", "unifying", "all", "tv"));
        Run(sim, 1);
        Assert.Single(w.Events.All, e => e.Kind == EventKind.Address);
        Assert.True(TargetOf(w, tur, CellSelector.All) > before, "a unifying address helps");
        Assert.Contains(PublicOpinion.Reasons(w, tur, Stat.Approval, CellSelector.All), r => r.Source.StartsWith("address:"));
        sim.Commands.Submit(tur, new GiveAddress("security", "firm", "unifying", "all", "tv"));
        Run(sim, 1);
        Assert.Single(w.Events.All, e => e.Kind == EventKind.Address); // cool-down
        Run(sim, w.Information.Definition.Fade + 10);
        Assert.DoesNotContain(w.Modifiers.Of(tur), m => m.Source.StartsWith("address:")); // words pass
    }

    [Fact]
    public void A_polarising_address_rallies_its_audience_and_costs_outside_it()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR");
        var def = w.Information.Definition;
        int topic = def.TopicIndex("security"), tone = def.ToneIndex("polarising");
        var plan = Speeches.Plan(w, tur, new Address(topic, 0, tone, "young", 1), w.Day);
        Assert.Null(plan.Rejected);
        Assert.Equal(2, plan.People.Count);
        Assert.True(plan.People[1].Value < 0, "people outside the audience are put off");
        Assert.Equal(Speeches.Outside(Young), plan.People[1].Target);
    }

    [Fact]
    public void A_channel_reaches_the_cells_that_use_it()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR");
        var soc = w.Society;
        double young = 0, old = 0;
        for (int i = 0; i < soc.CellsOf(tur); i++)
        {
            if (Young.Matches(i)) young += PublicOpinion.Reach(soc, tur, i, MediaChannel.Social);
            if (Old.Matches(i)) old += PublicOpinion.Reach(soc, tur, i, MediaChannel.Social);
        }
        Assert.True(young > old, "the young are on social media");
        // a modifier on a channel scales with reach; one without does not
        var social = new Modifier("t", "t", Stat.Approval, 0.1, Modifier.NoLean, -1, CellSelector.All, 0, 0, 1, -1, (int)MediaChannel.Social);
        var plain = social with { Channel = -1 };
        Assert.Equal(1, PublicOpinion.CellFactor(soc, tur, 0, plain), 9);
        Assert.Equal(PublicOpinion.Reach(soc, tur, 0, MediaChannel.Social), PublicOpinion.CellFactor(soc, tur, 0, social), 9);
    }

    [Fact]
    public void A_kept_promise_raises_credibility_and_a_broken_one_lowers_it()
    {
        var sim = NewSim();
        var w = sim.World;
        int tur = C("TUR");
        var pol = w.Politics.Definition.Policies.First(p => p.Issue == "economy" && !p.Law && p.Levels.Count >= 2);
        int now = w.Politics.PolicyLevel(tur, pol.Index), to = now == 0 ? 1 : now - 1;
        sim.Commands.Submit(tur, new GiveAddress("economy", "jobs", "unifying", "all", "tv", pol.Key, to));
        Run(sim, 1);
        var promise = Assert.Single(w.Information.Promises(tur));
        Assert.Equal(pol.Index, promise.Policy);
        sim.Commands.Submit(tur, new SetPolicy(pol.Key, to));
        Run(sim, 10); // a decree takes a week
        Assert.Empty(w.Information.Promises(tur));
        Assert.Single(w.Events.All, e => e.Kind == EventKind.PromiseKept);
        Assert.True(w.Information.Credibility(tur) > w.Information.Definition.CredibilityStart);

        // a promise left alone is broken at its deadline
        var sim2 = NewSim();
        var w2 = sim2.World;
        sim2.Commands.Submit(tur, new GiveAddress("economy", "jobs", "unifying", "all", "tv", pol.Key, to));
        Run(sim2, w2.Information.Definition.PromiseDays + 2);
        Assert.Single(w2.Events.All, e => e.Kind == EventKind.PromiseBroken);
        Assert.True(w2.Information.Credibility(tur) < w2.Information.Definition.CredibilityStart - 0.1);
        Assert.Contains(w2.Modifiers.Of(tur), m => m.LabelTr.StartsWith("Sözünü tutmadı"));
    }

    [Fact]
    public void A_promise_must_be_on_the_topic()
    {
        var w = TestMap.NewWorld();
        int tur = C("TUR");
        var def = w.Information.Definition;
        var off = w.Politics.Definition.Policies.First(p => p.Issue != "economy");
        var plan = Speeches.Plan(w, tur, new Address(def.TopicIndex("economy"), 0, 0, "all", 0, off.Index, off.Levels.Count - 1), w.Day);
        Assert.NotNull(plan.Rejected);
    }

    [Fact]
    public void Propaganda_works_through_open_channels_and_can_be_exposed()
    {
        var sim = NewSim();
        var w = sim.World;
        int rus = C("RUS"), mda = C("MDA");
        double before = TargetOf(w, mda, CellSelector.All);
        sim.Commands.Submit(rus, new LaunchOperation("MDA", "social", "all", Narrative.Against));
        Run(sim, 1);
        var op = Assert.Single(w.Information.OperationsIn(mda));
        Assert.True(TargetOf(w, mda, CellSelector.All) < before);
        Assert.DoesNotContain(w.Events.All, e => e.Issuer() == rus); // secret: no news
        // the same issuer cannot run a second one there
        Assert.NotNull(Speeches.PlanOperation(w, rus, mda, 1, "all", Narrative.Against, w.Day).Rejected);

        // exposure turns the target against the issuer and ends the operation
        double opinion = w.Diplomacy.Opinion(mda, rus);
        Operations.Expose(w, op, w.Day);
        w.Events.Flush();
        Assert.Empty(w.Information.OperationsIn(mda));
        Assert.DoesNotContain(w.Modifiers.Of(mda), m => m.Source == $"op:{rus}>{mda}");
        Assert.True(w.Diplomacy.Opinion(mda, rus) < opinion - 0.2);
        Assert.Single(w.Events.All, e => e.Kind == EventKind.OperationExposed);
        Assert.NotNull(Speeches.PlanOperation(w, rus, mda, 1, "all", Narrative.Against, w.Day).Rejected); // cool-down
    }

    [Fact]
    public void Censorship_keeps_foreign_voices_out()
    {
        var w = TestMap.NewWorld();
        int usa = C("USA");
        // Iran limits social media and holds television; Greece does neither
        double iran = Speeches.PlanOperation(w, usa, C("IRN"), 1, "all", Narrative.Against, w.Day).Strength;
        double greece = Speeches.PlanOperation(w, usa, C("GRC"), 1, "all", Narrative.Against, w.Day).Strength;
        Assert.True(iran < greece, $"{iran} < {greece}");
    }

    [Fact]
    public void Operations_expose_by_chance_over_time()
    {
        var sim = NewSim();
        var w = sim.World;
        sim.Commands.Submit(C("RUS"), new LaunchOperation("MDA", "social", "all", Narrative.Against));
        Run(sim, 365 * 6);
        // over six years at 2-12% a month, it came out
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.OperationExposed);
    }
}

internal static class EventExtensions
{
    /// <summary>Events name the country they happened in; a secret operation names nobody.</summary>
    public static int Issuer(this WorldEvent e) => e.Kind == EventKind.OperationExposed ? -1 : e.Country;
}
