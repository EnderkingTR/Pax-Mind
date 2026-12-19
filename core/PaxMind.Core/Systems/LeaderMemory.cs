using PaxMind.Core.Ai;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Systems;

/// <summary>Once a month a leader looks back: it judges its decisions and forgets old memories (§6.12).</summary>
public sealed class MemorySystem : ISystem
{
    public string Name => "memory";

    public Schedule Schedule => Schedule.Monthly;

    public void Update(WorldState world, in SystemContext ctx, int country) => LeaderMemory.Step(world, country);
}

/// <summary>
/// How leaders remember (§6.12). Every leader misjudges what its decisions do for its approval,
/// some more than others (<see cref="LeaderBrain.Misjudgement"/>). Three months after a decision
/// it looks at what the decision is doing to its coalition, the same "why?" the player sees, and
/// a clear gap to what it believed becomes a lesson that corrects its judgement for a while.
/// When the lesson fades the old belief comes back.
/// A concession after which the elite grew less loyal, and a failed coup, become distrust of that
/// elite. How long a grudge lasts depends on the leader's grudge, a lesson on its patience.
/// </summary>
public static class LeaderMemory
{
    /// <summary>Smallest surprise, in approval points, that teaches a lesson.</summary>
    public const double Surprise = 0.005;

    private const double LetDown = 0.02, LetDownDistrust = 0.5;

    public static int DistrustFade(LeaderTraits t) => (int)(1460 * (0.5 + 1.5 * t.Grudge));

    public static int LessonFade(LeaderTraits t) => (int)(730 * (0.5 + t.Patience));

    /// <summary>What a decision does to approval now among the leader's coalition: what the leader watches.</summary>
    public static double EffectOf(WorldState world, int country, string source)
    {
        var weights = new double[world.Society.CellsOf(country)];
        Coalition.Weights(world, country, weights);
        return PublicOpinion.EffectOf(world, country, Modifiers.Stat.Approval, source, weights);
    }

    internal static void Step(WorldState world, int country)
    {
        var pol = world.Politics;
        if (!pol.Has(country) || !world.Society.Has(country)) return;
        int day = world.Day;
        var memory = world.Memory;
        memory.Prune(country, day);
        var pending = memory.PendingList(country);
        if (pending.Count == 0 || day - pending[0].Day < MemoryTable.JudgeAfterDays) return;

        var traits = pol.LeaderOf(country)!.Traits;
        while (pending.Count > 0 && day - pending[0].Day >= MemoryTable.JudgeAfterDays)
        {
            var d = pending[0];
            pending.RemoveAt(0);
            // it believed the effect was (1 + misjudged) times what it is; a clear gap is noticed
            double surprise = -d.Misjudged * EffectOf(world, country, d.Source);
            if (Math.Abs(surprise) >= Surprise)
                memory.Add(country, new Memory(MemoryKind.Lesson, d.Subject,
                    $"{d.LabelTr}: beklenenden {(surprise > 0 ? "iyi" : "kötü")}",
                    memory.Lesson(country, d.Subject, day) - d.Misjudged, day, LessonFade(traits)));
            if (!double.IsNaN(d.Loyalty) && Enum.TryParse<EliteKind>(d.Subject[(d.Subject.LastIndexOf(':') + 1)..], true, out var k)
                && pol.EliteLoyalty(country, k) < d.Loyalty - LetDown)
                memory.Add(country, new Memory(MemoryKind.Distrust, PoliticsDefinition.EliteKey(k), "ödüne rağmen sadakati düştü",
                    LetDownDistrust, day, DistrustFade(traits)));
        }
    }
}
