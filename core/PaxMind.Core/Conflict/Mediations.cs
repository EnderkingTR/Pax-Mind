using PaxMind.Core.Diplomacy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;

namespace PaxMind.Core.Conflict;

/// <summary>
/// Terms a third country put to both main sides of a war (§6.16.5). Peace comes only if both
/// say yes; null while a side has not answered.
/// </summary>
public sealed record Mediation(int By, PeaceTerms Terms, int Day, bool? Attacker = null, bool? Defender = null)
{
    public bool? AnswerOf(War w, int side) => side == w.Attacker ? Attacker : Defender;
}

/// <summary>
/// Mediation (§6.16.5): a country outside a war puts terms to both sides at once. A side gives way
/// more easily before a mediator it trusts than before its enemy, so a peace the two could not
/// reach alone may be reached. The same for the player and the AI (rule 7).
/// </summary>
public static class Mediations
{
    private static WarSettings S(WorldState world) => world.Crises.Definition.War!;

    private static string Tag(WorldState world, int c) => world.Map.Countries[c].Tag;

    private static string Name(WorldState world, int c) => world.Map.Countries[c].DisplayName;

    /// <summary>Why the country may not step in as a mediator in this war today, or null.</summary>
    public static string? Check(WorldState world, War w, int by, int day)
    {
        var s = S(world);
        var dip = world.Diplomacy;
        if (!dip.IsActor(by)) return "no such mediator";
        if (w.Involves(by)) return "a side cannot mediate";
        if (world.Wars.Between(by, w.Attacker) is not null || world.Wars.Between(by, w.Defender) is not null) return "at war with one of them";
        if (w.Mediation is not null) return "someone is mediating already";
        if (day - w.Start < s.MediateStart) return "the war is too young";
        if (world.Wars.LastMediation(w.Id, by) is { } last && day - last < s.MediateCooldown) return "mediated too recently";
        foreach (int side in new[] { w.Attacker, w.Defender })
            if (dip.Opinion(side, by) < s.MediateOpinion || dip.Trust(side, by) < s.MediateTrustMin) return "a side does not accept us";
        return null;
    }

    /// <summary>
    /// How much a side comes down for this mediator, in the units of <see cref="Wars.Score"/>:
    /// trust lets a leader climb down without losing face, and a strong mediator's word stands for more.
    /// </summary>
    public static double Pull(WorldState world, int side, int by)
        => S(world).MediatePull * world.Diplomacy.Trust(side, by) * (0.5 + world.Diplomacy.Definition.Strength(by));

    internal static void Propose(WorldState world, War w, int by, PeaceTerms t, int day, Motive motive)
    {
        world.Wars.Replace(w with { Mediation = new Mediation(by, t, day) });
        world.Wars.MarkMediation(w.Id, by, day);
        world.Events.Add(new WorldEvent(day, by, EventKind.MediationOffered, $"{Tag(world, w.Attacker)}:{Tag(world, w.Defender)}:{Peace.TermsKey(world, w, t)}", motive));
    }

    internal static void Answer(WorldState world, War w, int side, bool accept, int day, Motive motive)
    {
        var s = S(world);
        var m = w.Mediation!;
        var plan = new ForeignPlan();
        string src = $"mediation:{w.Id}:{day}";
        if (!accept)
        {
            world.Wars.Replace(w with { Mediation = null });
            Foreign.Rel(plan, m.By, side, RelationStat.Opinion, -1, src, $"Arabuluculuğumuzu reddetti: {Name(world, side)}", s.MediateRefused, day, 365, 0);
            Foreign.Apply(world, plan);
            world.Events.Add(new WorldEvent(day, side, EventKind.MediationRefused, $"{Tag(world, m.By)}:{Tag(world, w.Enemy(side))}", motive));
            return;
        }
        m = side == w.Attacker ? m with { Attacker = true } : m with { Defender = true };
        w = w with { Mediation = m };
        world.Wars.Replace(w);
        if (m.Attacker != true || m.Defender != true) return;
        foreach (int x in new[] { w.Attacker, w.Defender })
        {
            string label = $"Barışa aracılık etti: {Name(world, m.By)}";
            Foreign.Rel(plan, x, m.By, RelationStat.Opinion, -1, src, label, s.MediateThanks, day, 1825, 1.0 / 3);
            Foreign.Rel(plan, x, m.By, RelationStat.Trust, -1, src, label, s.MediateThanks, day, 1825, 1.0 / 3);
        }
        if (world.Society.Has(m.By))
            plan.People.Add((m.By, new Modifier(src, $"{Name(world, w.Attacker)}–{Name(world, w.Defender)} barışına aracılık", Stat.Approval,
                s.MediateApproval, Modifier.NoLean, -1, CellSelector.All, day, 365, 0)));
        Foreign.Apply(world, plan);
        world.Events.Add(new WorldEvent(day, m.By, EventKind.MediationSucceeded, $"{Tag(world, w.Attacker)}:{Tag(world, w.Defender)}", motive));
        Wars.MakePeace(world, w, m.Terms, day, motive);
    }
}
