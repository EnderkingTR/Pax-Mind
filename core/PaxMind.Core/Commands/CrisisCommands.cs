using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;

namespace PaxMind.Core.Commands;

/// <summary>
/// The issuer demands something of another country and opens a crisis (§6.15).
/// <paramref name="Key"/> names what: a policy key (with <paramref name="Level"/>), the third
/// country of a treaty, or a claim key; nothing for sanctions.
/// </summary>
public sealed record MakeDemand(string Target, DemandKind Kind, string Key = "", int Level = -1, Motive Motive = Motive.None) : Command
{
    public static MakeDemand From(WorldState world, int target, Demand d, Motive motive = Motive.None) => new(
        world.Map.Countries[target].Tag, d.Kind, d.Kind switch
        {
            DemandKind.Policy => world.Politics.Definition.Policies[d.Policy].Key,
            DemandKind.Treaty => world.Map.Countries[d.Third].Tag,
            DemandKind.Sanction => "",
            _ => world.Crises.Claim(d.Claim).Key,
        }, d.Level, motive);

    /// <summary>The demand as indices, or null if a key is unknown.</summary>
    public Demand? Resolve(WorldState world)
    {
        switch (Kind)
        {
            case DemandKind.Policy:
                return world.Politics.Definition.FindPolicy(Key) is { } p ? new Demand(Kind, p.Index, Level) : null;
            case DemandKind.Treaty:
                return world.Map.TryGetCountry(Key, out var t) ? new Demand(Kind, Third: t.Index) : null;
            case DemandKind.Sanction:
                return new Demand(Kind);
            default:
                var claim = world.Crises.FindClaim(Key);
                return claim is null ? null : new Demand(Kind, Claim: claim.Index);
        }
    }

    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (!world.Map.TryGetCountry(Target, out var t)) return CommandResult.Rejected("no such target");
        if (Resolve(world) is not { } d) return CommandResult.Rejected("unknown policy, country or claim");
        if (Crises.CheckDemand(world, ctx.Issuer, t.Index, d, ctx.Day) is { } why) return CommandResult.Rejected(why);
        Crises.Start(world, ctx.Issuer, t.Index, d, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>The issuer claims a province of another country (§6.15.1), on whatever ground it has.</summary>
public sealed record OpenClaim(int Province, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (Claims.Check(world, ctx.Issuer, Province, ctx.Day) is { } why) return CommandResult.Rejected(why);
        Claims.Open(world, ctx.Issuer, Province, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>The challenger climbs a rung: an open threat, a mobilisation, an ultimatum.</summary>
public sealed record Escalate(int Crisis, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.Find(Crisis) is not { } c) return CommandResult.Rejected("no such crisis");
        if (Crises.CheckEscalate(world, c, ctx.Issuer, ctx.Day) is { } why) return CommandResult.Rejected(why);
        Crises.Escalate(world, c, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>The challenger drops its demand.</summary>
public sealed record BackDown(int Crisis, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.Find(Crisis) is not { } c || c.Challenger != ctx.Issuer) return CommandResult.Rejected("no such crisis");
        Crises.BackDown(world, c, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>The target gives in.</summary>
public sealed record Concede(int Crisis, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.Find(Crisis) is not { } c || c.Target != ctx.Issuer) return CommandResult.Rejected("no such crisis");
        Crises.Concede(world, c, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>The target mobilises against the threat.</summary>
public sealed record Mobilise(int Crisis, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.Find(Crisis) is not { } c) return CommandResult.Rejected("no such crisis");
        if (Crises.CheckMobilise(c, ctx.Issuer) is { } why) return CommandResult.Rejected(why);
        Crises.Mobilise(world, c, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>The challenger strikes after its ultimatum ran out: a border clash.</summary>
public sealed record Strike(int Crisis, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.Find(Crisis) is not { } c) return CommandResult.Rejected("no such crisis");
        if (Crises.CheckStrike(world, c, ctx.Issuer, ctx.Day) is { } why) return CommandResult.Rejected(why);
        Crises.Clash(world, c, ctx.Day, ctx.Random((ulong)c.Id), Motive);
        return CommandResult.Ok;
    }
}

/// <summary>A side asks another country to stand by it.</summary>
public sealed record AskGuarantee(int Crisis, string Guarantor, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.Find(Crisis) is not { } c) return CommandResult.Rejected("no such crisis");
        if (!world.Map.TryGetCountry(Guarantor, out var g)) return CommandResult.Rejected("no such guarantor");
        if (Crises.CheckRequest(world, c, ctx.Issuer, g.Index) is { } why) return CommandResult.Rejected(why);
        Crises.Ask(world, c, ctx.Issuer, g.Index, ctx.Day);
        return CommandResult.Ok;
    }
}

/// <summary>The country asked gives its word, or refuses.</summary>
public sealed record AnswerGuarantee(int Request, bool Yes, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.FindRequest(Request) is not { } r || r.Guarantor != ctx.Issuer) return CommandResult.Rejected("no such request");
        if (Yes && world.Crises.Find(r.Crisis) is { } c && Crises.CheckRequest(world, c, r.From, r.Guarantor) is { } why && why != "already asked")
            return CommandResult.Rejected(why);
        Crises.Answer(world, r, Yes, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>A guarantor goes back on its word.</summary>
public sealed record WithdrawGuarantee(int Crisis, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int issuer = ctx.Issuer;
        if (world.Crises.Find(Crisis) is not { } c || !c.Guarantees.Any(g => g.Guarantor == issuer)) return CommandResult.Rejected("no such guarantee");
        Crises.Withdraw(world, c, ctx.Issuer, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}
