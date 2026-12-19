using System.Globalization;
using PaxMind.Core.Information;

namespace PaxMind.Core.Commands;

/// <summary>
/// The issuer's leader addresses the nation (§8). Keys name the topic, stance, tone and channel
/// as the data does; <paramref name="Audience"/> is "all", a data audience or "group:KEY".
/// </summary>
/// <param name="Promise">A policy key to promise, or null.</param>
public sealed record GiveAddress(string Topic, string Stance, string Tone, string Audience, string Channel,
    string? Promise = null, int PromiseLevel = -1, Motive Motive = Motive.None) : Command
{
    /// <summary>The address as indices, or null if a key is unknown.</summary>
    public Address? Resolve(WorldState world)
    {
        var def = world.Information.Definition;
        int topic = def.TopicIndex(Topic);
        if (topic < 0) return null;
        int stance = def.Topics[topic].Stances.ToList().FindIndex(s => s.Key == Stance);
        int tone = def.ToneIndex(Tone), channel = def.ChannelIndex(Channel);
        int policy = Promise is null ? -1 : world.Politics.Definition.FindPolicy(Promise)?.Index ?? -2;
        if (stance < 0 || tone < 0 || channel < 0 || policy == -2) return null;
        return new Address(topic, stance, tone, Audience, channel, policy, PromiseLevel);
    }

    /// <summary>The command for an address given as indices.</summary>
    public static GiveAddress From(WorldState world, Address a, Motive motive = Motive.None)
    {
        var def = world.Information.Definition;
        var topic = def.Topics[a.Topic];
        string? promise = a.PromisePolicy >= 0 ? world.Politics.Definition.Policies[a.PromisePolicy].Key : null;
        return new GiveAddress(topic.Key, topic.Stances[a.Stance].Key, def.Tones[a.Tone].Key, a.Audience, def.Channels[a.Channel].Key,
            promise, a.PromiseLevel, motive);
    }

    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (Resolve(world) is not { } a) return CommandResult.Rejected("unknown topic, stance, tone, channel or policy");
        var plan = Speeches.Plan(world, ctx.Issuer, a, ctx.Day);
        if (plan.Rejected is { } why) return CommandResult.Rejected(why);
        var info = world.Information;
        foreach (var m in plan.People) world.Modifiers.Add(ctx.Issuer, m);
        info.RecordAddress(ctx.Issuer, a.Topic, ctx.Day);
        if (plan.Promise is { } p) info.AddPromise(ctx.Issuer, p with { Id = info.NewId() });
        string subject = $"{Topic}:{Stance}:{Tone}:{Audience}:{Channel}";
        if (Promise is not null) subject += $":{Promise}:{PromiseLevel.ToString(CultureInfo.InvariantCulture)}";
        world.Events.Add(new WorldEvent(ctx.Day, ctx.Issuer, EventKind.Address, subject, Motive));
        return CommandResult.Ok;
    }
}

/// <summary>Starts a secret propaganda operation in another country (§7.2). No news: it is secret until exposed.</summary>
public sealed record LaunchOperation(string Target, string Channel, string Audience, Narrative Narrative, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (!world.Map.TryGetCountry(Target, out var t)) return CommandResult.Rejected("no such target");
        int channel = world.Information.Definition.ChannelIndex(Channel);
        var plan = Speeches.PlanOperation(world, ctx.Issuer, t.Index, channel, Audience, Narrative, ctx.Day);
        if (plan.Rejected is { } why) return CommandResult.Rejected(why);
        var info = world.Information;
        info.AddOperation(new Operation(info.NewId(), ctx.Issuer, t.Index, channel, Audience, Narrative, ctx.Day));
        foreach (var m in plan.People) world.Modifiers.Add(t.Index, m);
        foreach (var v in plan.Views) world.Diplomacy.Add(t.Index, v);
        return CommandResult.Ok;
    }
}

/// <summary>Ends one of the issuer's operations quietly.</summary>
public sealed record StopOperation(int Id, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        var info = world.Information;
        if (info.FindOperation(Id) is not { } o || o.Issuer != ctx.Issuer) return CommandResult.Rejected("no such operation");
        Systems.Operations.End(world, o);
        return CommandResult.Ok;
    }
}
