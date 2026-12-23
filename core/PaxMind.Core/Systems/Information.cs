using System.Globalization;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Information;
using PaxMind.Core.Modifiers;

namespace PaxMind.Core.Systems;

/// <summary>
/// Daily upkeep of a country's information space (§7, §8): a new ruler starts with a clean
/// slate, promises are judged as kept or broken, and the operations running in the country may
/// come to light, once a month each. Changes only the country's own data; an exposure, which
/// touches the issuer too, is deferred to the end of the phase.
/// </summary>
public sealed class InformationSystem : ISystem
{
    public string Name => "information";

    public Schedule Schedule { get; } = Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (!world.Politics.Has(country)) return;
        var info = world.Information;
        info.CheckLeader(country);
        // memories of words fade: credibility drifts back towards the start over a few years
        info.ChangeCredibility(country, (info.Definition.CredibilityStart - info.Credibility(country)) / 1095);
        var promises = info.Promises(country);
        for (int i = promises.Count - 1; i >= 0; i--)
        {
            var p = promises[i];
            int now = world.Politics.PolicyLevel(country, p.Policy);
            bool kept = p.Up ? now >= p.Level : now <= p.Level;
            if (!kept && ctx.Day < p.Deadline) continue;
            info.RemovePromise(country, p);
            Promises.Judge(world, country, p, kept, ctx.Day);
        }

        var ops = info.OperationsIn(country);
        for (int i = ops.Count - 1; i >= 0; i--)
        {
            var o = ops[i];
            int age = ctx.Day - o.Day;
            if (age <= 0 || age % 30 != 0) continue;
            var rng = ctx.Random(country, (ulong)o.Id);
            // the issuer's data changes too: done after the phase (WorldState.Defer)
            int day = ctx.Day;
            if (rng.Chance((float)info.ExposureChance(country))) world.Defer(country, w => Operations.Expose(w, o, day));
        }
    }
}

/// <summary>What a kept or broken promise does (§8).</summary>
public static class Promises
{
    internal static void Judge(WorldState world, int country, Promise p, bool kept, int day)
    {
        var info = world.Information;
        var outcome = kept ? info.Definition.Kept : info.Definition.Broken;
        info.ChangeCredibility(country, outcome.Credibility);
        var policy = world.Politics.Definition.Policies[p.Policy];
        if (Speeches.Selector(world, country, p.Audience) is { } who && world.Society.Has(country))
        {
            var issues = world.Society.Definition.For(country)!.Opinion.Issues;
            int issue = issues.ToList().FindIndex(x => x.Key == policy.Issue);
            world.Modifiers.Add(country, new Modifier($"promise:{p.Id}", kept ? $"Sözünü tuttu: {policy.NameTr}" : $"Sözünü tutmadı: {policy.NameTr}",
                Stat.Approval, outcome.Approval, Modifier.NoLean, issue, who, day, outcome.Fade, 0));
        }
        world.Events.Post(country, new WorldEvent(day, country, kept ? EventKind.PromiseKept : EventKind.PromiseBroken,
            $"{policy.Key}:{p.Level.ToString(CultureInfo.InvariantCulture)}", Motive.None));
    }
}

/// <summary>Ending and exposing propaganda operations (§7.2).</summary>
public static class Operations
{
    /// <summary>Takes an operation's effects out of its target. Changes only the target's data.</summary>
    internal static void End(WorldState world, Operation o)
    {
        string source = $"op:{o.Issuer}>{o.Target}";
        world.Modifiers.RemoveSource(o.Target, source);
        world.Diplomacy.RemoveSource(o.Target, source);
        world.Information.RemoveOperation(o);
    }

    /// <summary>
    /// The operation comes to light: it ends, the target's government and people turn against the
    /// issuer, and the people rally behind their government for a while.
    /// </summary>
    internal static void Expose(WorldState world, Operation o, int day)
    {
        End(world, o);
        var s = world.Information.Definition.Operations;
        string issuer = world.Map.Countries[o.Issuer].Tag;
        string source = $"exposed:{o.Issuer}>{o.Target}:{day}";
        string label = $"Propaganda ifşa oldu: {world.Map.Countries[o.Issuer].DisplayName}";
        var dip = world.Diplomacy;
        // the same country caught again is no new surprise: the outrage starts over instead of piling up
        dip.RemoveSources(o.Target, $"exposed:{o.Issuer}>{o.Target}:");
        dip.Add(o.Target, new RelationModifier(o.Issuer, RelationStat.Opinion, -1, source, label, s.ExposedOpinion, day, 730, 0.3));
        dip.Add(o.Target, new RelationModifier(o.Issuer, RelationStat.Trust, -1, source, label, s.ExposedTrust, day, 1095, 0.5));
        dip.Add(o.Target, new RelationModifier(o.Issuer, RelationStat.Public, -1, source, label, s.ExposedPublic, day, 730, 0.3));
        world.Modifiers.Add(o.Target, new Modifier(source, $"Yabancı müdahaleye tepki: {world.Map.Countries[o.Issuer].DisplayName}",
            Stat.Approval, s.ExposedRally, Modifier.NoLean, -1, CellSelector.All, day, 120, 0));
        world.Information.RecordExposure(o.Issuer, o.Target, day);
        world.Events.Post(o.Target, new WorldEvent(day, o.Target, EventKind.OperationExposed,
            $"{issuer}:{(o.Narrative == Narrative.Against ? "against" : "for")}", Motive.None));
    }
}
