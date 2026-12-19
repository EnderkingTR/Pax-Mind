using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Modifiers;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class LeaderMemoryTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    private static void SetTraits(WorldState w, int country, LeaderTraits traits)
        => w.Politics.ReplaceRuler(country, w.Politics.GovernmentBloc(country), w.Politics.LeaderOf(country)! with { Traits = traits });

    [Fact]
    public void Traits_stay_within_the_ranges_of_the_way_to_power()
    {
        var w = TestMap.NewWorld();
        var def = w.Politics.Definition;
        var p = def.For(Country("EGY"))!;
        var coup = def.TraitRanges(Rise.Coup, p.Monarch);
        for (ulong seed = 0; seed < 50; seed++)
        {
            var rng = new Rng(seed);
            var a = PoliticsTable.DrawLeader(def, p, [0, 0, -0.8], 0, Rise.Coup, ref rng);
            rng = new Rng(seed);
            var b = PoliticsTable.DrawLeader(def, p, [0, 0, -0.8], 0, Rise.Coup, ref rng);
            Assert.Equal(a.Traits, b.Traits);
            Assert.Equal(Rise.Coup, a.Rise);
            for (int i = 0; i < LeaderTraits.Count; i++)
                Assert.InRange(a.Traits[i], coup[i][0], coup[i][1]);
        }
        Assert.True(coup[4][0] >= 0.5, "coup leaders are wary of the next coup");
    }

    [Fact]
    public void Personality_changes_how_a_leader_weighs_the_same_option()
    {
        int tur = Country("TUR");
        double Weigh(LeaderTraits t, Func<LeaderBrain.Option, double> part)
        {
            var w = TestMap.NewWorld();
            SetTraits(w, tur, t);
            return part(LeaderBrain.Weigh(w, tur, 0, [(w.Politics.Definition.FindPolicy("wage_support")!, 1)], actions: false).Single());
        }
        var neutral = LeaderTraits.Neutral;
        // the populist counts the people three times as much as the elitist
        double populist = Weigh(neutral with { Populism = 1 }, o => o.Support);
        double elitist = Weigh(neutral with { Populism = 0 }, o => o.Support);
        Assert.Equal(3, populist / elitist, 6);
        // the thrifty counts money three times as much as the spender
        Assert.Equal(3, Weigh(neutral with { Thrift = 1 }, o => o.Budget) / Weigh(neutral with { Thrift = 0 }, o => o.Budget), 6);
        // bold leaders act on smaller gains
        var leader = TestMap.NewWorld().Politics.LeaderOf(tur)!;
        Assert.True(LeaderBrain.ThresholdFor(leader with { Traits = neutral with { Risk = 1 } })
            < LeaderBrain.ThresholdFor(leader with { Traits = neutral with { Risk = 0 } }));
        // patient leaders look further ahead
        Assert.Equal(180, (neutral with { Patience = 0 }).HorizonDays);
        Assert.Equal(540, (neutral with { Patience = 1 }).HorizonDays);
    }

    [Fact]
    public void A_misjudged_decision_teaches_a_lesson_that_corrects_the_judgement()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        var w = sim.World;
        string subject = Decisions.Policy("religious_education");
        sim.Commands.Submit(tur, new SetPolicy("religious_education", true, Motive.Support, Misjudged: 0.5));
        Run(sim, Legislatures.DecreeDays + 1); // a decree
        Assert.Single(w.Memory.PendingOf(tur));
        Run(sim, MemoryTable.JudgeAfterDays + 31);
        Assert.Empty(w.Memory.PendingOf(tur));
        var lesson = Assert.Single(w.Memory.Of(tur), m => m.Kind == MemoryKind.Lesson);
        Assert.Equal(subject, lesson.Subject);
        Assert.Equal(-0.5, lesson.Value, 9); // it had overrated it by half
        Assert.Contains("beklenenden kötü", lesson.LabelTr);
        double now = w.Memory.Lesson(tur, subject, w.Day);
        Assert.InRange(now, -0.5, -0.4);
        // the lesson fades, and the old belief comes back
        Assert.Equal(0, w.Memory.Lesson(tur, subject, w.Day + lesson.Fade), 9);
        // what the player decides is not judged
        sim.Commands.Submit(tur, new SetPolicy("wage_support", true));
        Run(sim, 40); // a law: debated for 30 days
        Assert.Equal(1, w.Politics.PolicyLevel(tur, w.Politics.Definition.FindPolicy("wage_support")!.Index));
        Assert.Empty(w.Memory.PendingOf(tur));
    }

    [Fact]
    public void An_elite_that_grows_less_loyal_after_a_concession_is_distrusted()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        var w = sim.World;
        sim.Commands.Submit(tur, new TakeAction("concession", EliteKind.Army, Motive.Power, Misjudged: 0));
        Run(sim, 1);
        // something else turns the army against the ruler
        w.Modifiers.Add(tur, Modifier.OnElite("test:army", "test", (int)EliteKind.Army, -0.5, w.Day, 0, 1));
        Run(sim, MemoryTable.JudgeAfterDays + 31);
        Assert.True(w.Memory.Distrust(tur, EliteKind.Army, w.Day) > 0.4, $"distrust {w.Memory.Distrust(tur, EliteKind.Army, w.Day)}");
        var grudge = Assert.Single(w.Memory.Of(tur), m => m.Kind == MemoryKind.Distrust);
        Assert.Equal("army", grudge.Subject);
        Assert.Equal(LeaderMemory.DistrustFade(w.Politics.LeaderOf(tur)!.Traits), grudge.Fade);
        // no more favours for it: the concession buys the leader less than one to a trusted elite
        double Power() => LeaderBrain.Options(w, tur, w.Day).SingleOrDefault(o => o.Key == "concession" && o.Elite == (int)EliteKind.Army)?.Power ?? 0;
        Run(sim, 70); // past the cool-down
        double distrusted = Power();
        w.Memory.NewLeader(tur, w.Day);
        Assert.True(distrusted < Power(), $"{distrusted} vs {Power()}");
    }

    [Fact]
    public void A_new_leader_forgets_grudges_and_keeps_half_of_each_lesson()
    {
        var table = new MemoryTable(1);
        table.Add(0, new Memory(MemoryKind.Distrust, "army", "darbe girişimi", 1, 0, 1000));
        table.Add(0, new Memory(MemoryKind.Lesson, "policy:x", "x", -0.4, 0, 1000));
        table.AddPending(0, new PendingDecision("policy:y", "y", 0, "policy:y", 0.2, double.NaN));
        table.NewLeader(0, 500);
        Assert.Equal(0, table.Distrust(0, EliteKind.Army, 500));
        Assert.Empty(table.PendingOf(0));
        Assert.Equal(-0.1, table.Lesson(0, "policy:x", 500), 9); // half of what was left
        // a grudge lasts longer for a grudging leader
        Assert.True(LeaderMemory.DistrustFade(LeaderTraits.Neutral with { Grudge = 1 })
            > LeaderMemory.DistrustFade(LeaderTraits.Neutral with { Grudge = 0 }));
    }
}
