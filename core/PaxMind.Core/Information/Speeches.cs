using PaxMind.Core.Diplomacy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;

namespace PaxMind.Core.Information;

/// <summary>
/// An address to the nation (§8): indices into <see cref="SpeechDefinition"/>, the audience's key
/// ("all", a data audience, or "group:KEY" for an identity group) and an optional promise.
/// </summary>
/// <param name="PromisePolicy">A policy whose issue is the topic, or -1 for no promise.</param>
/// <param name="PromiseLevel">The level promised within the promise period.</param>
public sealed record Address(int Topic, int Stance, int Tone, string Audience, int Channel, int PromisePolicy = -1, int PromiseLevel = -1);

/// <summary>What an address would do, worked out before it is given; the leader weighs it, the command applies it.</summary>
public sealed class AddressPlan
{
    public string? Rejected { get; internal set; }

    /// <summary>The approval modifiers on the country's people.</summary>
    public List<Modifier> People { get; } = [];

    /// <summary>The promise the address makes, or null.</summary>
    public Promise? Promise { get; internal set; }

    /// <summary>The multiplier all effects carry: credibility, channel, repetition, promise.</summary>
    public double Strength { get; internal set; }
}

/// <summary>What a propaganda operation would do in its target.</summary>
public sealed class OperationPlan
{
    public string? Rejected { get; internal set; }

    public List<Modifier> People { get; } = [];

    public List<RelationModifier> Views { get; } = [];

    /// <summary>The share of the narrative that gets through: channel, censorship, counter-intelligence.</summary>
    public double Strength { get; internal set; }
}

/// <summary>The rules of addresses and propaganda (§7, §8): the same for the player and the AI (rule 7).</summary>
public static class Speeches
{
    public const string All = "all";
    public const string GroupPrefix = "group.";

    /// <summary>The audiences of a country: everyone, the data's audiences and its identity groups.</summary>
    public static IEnumerable<(string Key, string NameTr)> Audiences(WorldState world, int country)
    {
        yield return (All, "bütün halk");
        foreach (var a in world.Politics.Definition.Speech.Audiences) yield return (a.Key, a.NameTr);
        if (world.Society.Definition.For(country) is { } s)
            foreach (var g in s.Identities) yield return (GroupPrefix + g.Key, g.NameTr);
    }

    /// <summary>The cells of an audience, or null if the country has no such audience.</summary>
    public static CellSelector? Selector(WorldState world, int country, string audience)
    {
        if (audience == All) return CellSelector.All;
        if (audience.StartsWith(GroupPrefix))
        {
            var groups = world.Society.Definition.For(country)?.Identities;
            if (groups is null) return null;
            for (int g = 0; g < groups.Count; g++)
                if (groups[g].Key == audience[GroupPrefix.Length..]) return CellSelector.Only(SocietyAxis.Identity, g);
            return null;
        }
        var a = world.Politics.Definition.Speech.Audiences.FirstOrDefault(x => x.Key == audience);
        return a?.Target;
    }

    /// <summary>Everyone outside an audience that restricts one axis.</summary>
    public static CellSelector Outside(CellSelector s)
    {
        static byte Flip(byte m) => m == 0xFF ? (byte)0xFF : (byte)~m;
        if (s == CellSelector.All) return CellSelector.None;
        return new CellSelector(Flip(s.Age), Flip(s.Education), Flip(s.Settlement), Flip(s.Identity));
    }

    private static int IssueIndex(WorldState world, int country, string key)
    {
        var issues = world.Society.Definition.For(country)!.Opinion.Issues;
        for (int i = 0; i < issues.Count; i++)
            if (issues[i].Key == key) return i;
        return -1;
    }

    /// <summary>The effects of an address; <see cref="AddressPlan.Rejected"/> says why it cannot be given.</summary>
    public static AddressPlan Plan(WorldState world, int country, Address a, int day)
    {
        var plan = new AddressPlan();
        var info = world.Information;
        var def = info.Definition;
        if (!world.Politics.Has(country) || !world.Society.Has(country)) return Reject(plan, "no people to address");
        if (a.Topic < 0 || a.Topic >= def.Topics.Count) return Reject(plan, "no such topic");
        var topic = def.Topics[a.Topic];
        if (a.Stance < 0 || a.Stance >= topic.Stances.Count) return Reject(plan, "no such stance");
        if (a.Tone < 0 || a.Tone >= def.Tones.Count) return Reject(plan, "no such tone");
        if (a.Channel < 0 || a.Channel >= def.Channels.Count) return Reject(plan, "no such channel");
        if (Selector(world, country, a.Audience) is not { } audience) return Reject(plan, "no such audience");
        if (!info.CanAddress(country, day)) return Reject(plan, "spoke too recently");

        double strength = (0.4 + info.Credibility(country))
            * info.Availability(country, a.Channel) * (0.8 + 0.4 * info.Control(country, a.Channel));
        if (day - info.LastTopic(country, a.Topic) < def.RepeatDays) strength *= 0.5;
        if (a.PromisePolicy >= 0)
        {
            var policies = world.Politics.Definition.Policies;
            if (a.PromisePolicy >= policies.Count) return Reject(plan, "no such policy");
            var p = policies[a.PromisePolicy];
            if (p.Issue != topic.Key) return Reject(plan, "the promise is off the topic");
            int now = world.Politics.PolicyLevel(country, p.Index);
            if (a.PromiseLevel < 0 || a.PromiseLevel >= p.Levels.Count || a.PromiseLevel == now) return Reject(plan, "nothing to promise");
            var open = info.Promises(country);
            if (open.Count >= def.PromiseMax) return Reject(plan, "too many open promises");
            if (open.Any(x => x.Policy == p.Index)) return Reject(plan, "already promised");
            plan.Promise = new Promise(0, p.Index, a.PromiseLevel, a.PromiseLevel > now, day, day + def.PromiseDays, a.Audience, a.Topic);
            strength *= def.PromiseBoost;
        }
        plan.Strength = strength;

        var tone = def.Tones[a.Tone];
        var stance = topic.Stances[a.Stance];
        int issue = IssueIndex(world, country, topic.Key);
        string source = $"address:{day}";
        string label = $"Ulusa sesleniş: {topic.NameTr.ToLowerInvariant()}, {stance.NameTr}";
        var lean = stance.Lean.Select(x => x * tone.LeanScale * strength).ToArray();
        plan.People.Add(new Modifier(source, label, Stat.Approval, tone.Value * strength, lean, issue, audience,
            day, def.Fade, 0, -1, a.Channel));
        if (tone.Outsiders != 0 && audience != CellSelector.All)
            plan.People.Add(new Modifier(source, $"{label} (dışarıda kalanlar)", Stat.Approval, tone.Outsiders * strength,
                Modifier.NoLean, issue, Outside(audience), day, def.Fade, 0, -1, a.Channel));
        return plan;
    }

    private static AddressPlan Reject(AddressPlan plan, string why)
    {
        plan.Rejected = why;
        return plan;
    }

    /// <summary>The effects of an operation in its target, and whether the rules allow it.</summary>
    public static OperationPlan PlanOperation(WorldState world, int issuer, int target, int channel, string audience, Narrative narrative, int day)
    {
        var plan = new OperationPlan();
        var info = world.Information;
        var o = info.Definition.Operations;
        var dip = world.Diplomacy;
        if (o is null) return RejectOp(plan, "no operations in the data");
        if (!dip.Definition.IsActor(issuer)) return RejectOp(plan, "the issuer has no foreign policy");
        if (issuer == target || !world.Society.Has(target) || !world.Politics.Has(target)) return RejectOp(plan, "no such target");
        if (channel < 0 || channel >= info.Definition.Channels.Count) return RejectOp(plan, "no such channel");
        if (Selector(world, target, audience) is not { } cells) return RejectOp(plan, "no such audience");
        if (narrative == Narrative.For && audience != All && !audience.StartsWith(GroupPrefix)) return RejectOp(plan, "views of countries are held by groups");
        if (info.OperationsIn(target).Any(x => x.Issuer == issuer)) return RejectOp(plan, "already running there");
        if (info.OperationsBy(issuer).Count() >= o.MaxPerIssuer) return RejectOp(plan, "too many operations");
        if (day - info.LastExposure(issuer, target) < o.Cooldown) return RejectOp(plan, "exposed there too recently");

        double strength = info.Availability(target, channel) * (1 - info.Control(target, channel)) * (1 - info.Counter(target))
            * info.Definition.Channels[channel].Foreign;
        plan.Strength = strength;
        string source = $"op:{issuer}>{target}";
        if (narrative == Narrative.Against)
        {
            for (int e = 0; e < 3; e++)
            {
                byte edu = (byte)(cells.Education & (1 << e));
                if (edu == 0) continue;
                // the label is the effect as the people see it: an unexplained mood; the source stays hidden in play
                plan.People.Add(new Modifier(source, $"Hükümet karşıtı yayınlar ({info.Definition.Channels[channel].NameTr})", Stat.Approval,
                    o.Approval * strength * o.Education[e], Modifier.NoLean, -1, cells with { Education = edu }, day, 0, 1, -1, channel));
            }
        }
        else
        {
            int group = -1;
            if (audience.StartsWith(GroupPrefix))
            {
                var groups = world.Society.Definition.For(target)!.Identities;
                for (int g = 0; g < groups.Count; g++)
                    if (groups[g].Key == audience[GroupPrefix.Length..]) group = g;
            }
            plan.Views.Add(new RelationModifier(issuer, RelationStat.Public, group, source, "Lehte yayınlar", o.PublicView * strength, day, 0, 1));
        }
        return plan;
    }

    private static OperationPlan RejectOp(OperationPlan plan, string why)
    {
        plan.Rejected = why;
        return plan;
    }
}
