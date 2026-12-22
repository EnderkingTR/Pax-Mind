using PaxMind.Core.Conflict;

namespace PaxMind.Core.Commands;

/// <summary>
/// The challenger goes to war (or starts an operation) when its ultimatum ran out, instead of a
/// border clash (§6.16). It takes the country's route (§6.16.2): the chamber may have to vote.
/// </summary>
public sealed record DeclareWar(int Crisis, bool Operation = false, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Crises.Find(Crisis) is not { } c) return CommandResult.Rejected("no such crisis");
        if (Wars.CheckDeclare(world, c, ctx.Issuer, ctx.Day) is { } why) return CommandResult.Rejected(why);
        if (WarMotions.Check(world, ctx.Issuer, c.Target, c.Demand, c.Id) is { } why2) return CommandResult.Rejected(why2);
        WarMotions.Propose(world, ctx.Issuer, c.Target, c.Demand, Operation, c.Id, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>
/// The issuer goes to war, or starts a military operation, against the target over a demand,
/// with no crisis before it (§6.16.2). It takes the country's route; the world reacts harder
/// than to a war after an ultimatum.
/// </summary>
public sealed record ProposeWar(string Target, DemandKind Kind, string Key = "", int Level = -1, bool Operation = false, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (!world.Map.TryGetCountry(Target, out var t)) return CommandResult.Rejected("no such target");
        if (new MakeDemand(Target, Kind, Key, Level).Resolve(world) is not { } d) return CommandResult.Rejected("unknown policy, country or claim");
        if (WarMotions.Check(world, ctx.Issuer, t.Index, d, 0) is { } why) return CommandResult.Rejected(why);
        WarMotions.Propose(world, ctx.Issuer, t.Index, d, Operation, 0, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>
/// How the issuer fights on its front with <paramref name="Enemy"/>: a posture, and optionally a
/// province of the enemy's to aim at (0 = let the front choose).
/// </summary>
public sealed record SetPosture(int War, string Enemy, Posture Posture, int Target = 0, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Wars.Find(War) is not { } w) return CommandResult.Rejected("no such war");
        if (!world.Map.TryGetCountry(Enemy, out var e)) return CommandResult.Rejected("no such country");
        if (Wars.CheckPosture(world, w, ctx.Issuer, e.Index, Target) is { } why) return CommandResult.Rejected(why);
        Wars.SetPosture(world, w, ctx.Issuer, e.Index, Posture, Target > 0 ? Target : -1);
        return CommandResult.Ok;
    }
}

/// <summary>
/// A main side puts a peace to the other (§6.16.4), article by article (<see cref="Peace.Key"/>);
/// none is a white peace. It replaces the issuer's earlier offer; if the other side's offer is
/// on the table, it turns that down and answers with this one.
/// </summary>
public sealed record ProposePeace(int War, string[] Articles, Motive Motive = Motive.None) : Command
{
    public static ProposePeace From(WorldState world, War w, PeaceTerms t, Motive motive = Motive.None)
        => new(w.Id, [.. t.Articles.Select(a => Peace.Key(world, w, a))], motive);

    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Wars.Find(War) is not { } w) return CommandResult.Rejected("no such war");
        if (Peace.Read(world, Articles) is not { } t) return CommandResult.Rejected("no such article");
        if (Peace.Check(world, w, ctx.Issuer, t) is { } why) return CommandResult.Rejected(why);
        if (w.Offer is { } o && o.From != ctx.Issuer)
        {
            Wars.Refuse(world, w, ctx.Issuer, ctx.Day, Motive);
            w = world.Wars.Find(War)!;
        }
        Wars.Offer(world, w, ctx.Issuer, t, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>The other main side accepts or turns down the peace on the table.</summary>
public sealed record AnswerPeace(int War, bool Accept, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Wars.Find(War) is not { } w || w.Offer is not { } o) return CommandResult.Rejected("no offer");
        if (!w.IsMain(ctx.Issuer) || o.From == ctx.Issuer) return CommandResult.Rejected("not yours to answer");
        // the map may have moved since: provinces no longer held cannot be handed over
        if (Accept && Peace.Check(world, w, o.From, o.Terms) is { } why) return CommandResult.Rejected(why);
        if (Accept) Wars.MakePeace(world, w, o.Terms, ctx.Day, Motive);
        else Wars.Refuse(world, w, ctx.Issuer, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>A country outside a war puts terms to both main sides (§6.16.5), as articles (<see cref="Peace.Key"/>).</summary>
public sealed record Mediate(int War, string[] Articles, Motive Motive = Motive.None) : Command
{
    public static Mediate From(WorldState world, War w, PeaceTerms t, Motive motive = Motive.None)
        => new(w.Id, [.. t.Articles.Select(a => Peace.Key(world, w, a))], motive);

    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Wars.Find(War) is not { } w) return CommandResult.Rejected("no such war");
        if (Mediations.Check(world, w, ctx.Issuer, ctx.Day) is { } why) return CommandResult.Rejected(why);
        if (Peace.Read(world, Articles) is not { } t) return CommandResult.Rejected("no such article");
        if (Peace.Check(world, w, w.Attacker, t) is { } why2) return CommandResult.Rejected(why2);
        Mediations.Propose(world, w, ctx.Issuer, t, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>A main side answers a mediator's terms; the war ends when both have said yes.</summary>
public sealed record AnswerMediation(int War, bool Accept, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Wars.Find(War) is not { } w || w.Mediation is not { } m) return CommandResult.Rejected("no mediation");
        if (!w.IsMain(ctx.Issuer)) return CommandResult.Rejected("not yours to answer");
        if (m.AnswerOf(w, ctx.Issuer) is not null) return CommandResult.Rejected("answered already");
        // the map may have moved since
        if (Accept && Peace.Check(world, w, w.Attacker, m.Terms) is { } why) return CommandResult.Rejected(why);
        Mediations.Answer(world, w, ctx.Issuer, Accept, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>A security partner answers a call to arms.</summary>
public sealed record AnswerCall(int War, bool Join, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int issuer = ctx.Issuer;
        if (world.Wars.Find(War) is not { } w || w.Calls.FirstOrDefault(c => c.Country == issuer) is not { } call)
            return CommandResult.Rejected("no call");
        if (Join) Wars.Join(world, w, ctx.Issuer, call.Side, ctx.Day, Motive);
        else Wars.Decline(world, w, ctx.Issuer, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>A country that joined a war leaves it on its own.</summary>
public sealed record LeaveWar(int War, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Wars.Find(War) is not { } w) return CommandResult.Rejected("no such war");
        if (Wars.CheckLeave(w, ctx.Issuer) is { } why) return CommandResult.Rejected(why);
        Wars.Leave(world, w, ctx.Issuer, ctx.Day, Motive);
        return CommandResult.Ok;
    }
}

/// <summary>
/// Developer command: opens a crisis with the issuer's demand and goes straight to war over it,
/// skipping the ladder. For tests and screenshots, not a game action.
/// </summary>
public sealed record DebugStartWar(string Target, Conflict.DemandKind Kind, string Key = "", int Level = -1) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (!world.Map.TryGetCountry(Target, out var t)) return CommandResult.Rejected("no such target");
        if (new MakeDemand(Target, Kind, Key, Level).Resolve(world) is not { } d) return CommandResult.Rejected("unknown demand");
        if (Crises.CheckDemand(world, ctx.Issuer, t.Index, d, ctx.Day) is { } why) return CommandResult.Rejected(why);
        Crises.Start(world, ctx.Issuer, t.Index, d, ctx.Day, Motive.None);
        var c = world.Crises.LedBy(ctx.Issuer)[^1];
        if (Wars.Settings(world) is null) return CommandResult.Rejected("no war in the data");
        var (a, b) = Wars.SidesOf(c);
        if (!Wars.Touch(world, a, b)) return CommandResult.Rejected("no border or sea crossing between the sides");
        Wars.Declare(world, c, ctx.Day, Motive.None);
        return CommandResult.Ok;
    }
}
