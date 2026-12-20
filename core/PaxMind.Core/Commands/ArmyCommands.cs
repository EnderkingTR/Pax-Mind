using PaxMind.Core.Military;

namespace PaxMind.Core.Commands;

/// <summary>The issuer raises a new division (§6.17): men from its manpower, kit from its store.</summary>
public sealed record RaiseUnit(UnitKind Kind, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (Armies.CheckRaise(world, ctx.Issuer, Kind) is { } why) return CommandResult.Rejected(why);
        var u = Armies.Raise(world, ctx.Issuer, Kind, ctx.Day);
        world.Events.Add(new WorldEvent(ctx.Day, ctx.Issuer, EventKind.UnitRaised, $"{world.Army!.Definition.Kind(Kind).Key}:{u.Number}", Motive));
        return CommandResult.Ok;
    }
}

/// <summary>The issuer disbands one of its divisions: the men go home, the kit goes to the store.</summary>
public sealed record DisbandUnit(int Unit, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Army?.Find(ctx.Issuer, Unit) is not { } u) return CommandResult.Rejected("no such unit");
        if (Armies.CheckDisband(world, ctx.Issuer, u) is { } why) return CommandResult.Rejected(why);
        Armies.Disband(world, u, ctx.Day);
        world.Events.Add(new WorldEvent(ctx.Day, ctx.Issuer, EventKind.UnitDisbanded, $"{world.Army!.Definition.Kind(u.Kind).Key}:{u.Number}", Motive));
        return CommandResult.Ok;
    }
}

/// <summary>
/// The issuer sends a unit to its front with <paramref name="Enemy"/> in a war, or back to the
/// reserve (War 0). Moving a unit by hand takes the army out of auto command.
/// </summary>
public sealed record DeployUnit(int Unit, int War, string Enemy = "", Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Army is not { } a) return CommandResult.Rejected("no army");
        int enemy = -1;
        if (War != 0)
        {
            if (!world.Map.TryGetCountry(Enemy, out var e)) return CommandResult.Rejected("no such country");
            enemy = e.Index;
        }
        var u = a.Find(ctx.Issuer, Unit);
        if (Armies.CheckDeploy(world, ctx.Issuer, u, War, enemy) is { } why) return CommandResult.Rejected(why);
        Armies.Send(world, u!, War, enemy, ctx.Day);
        a.SetManual(ctx.Issuer, true);
        return CommandResult.Ok;
    }
}

/// <summary>The issuer moves its units itself (manual) or leaves it to the general staff (auto).</summary>
public sealed record SetArmyCommand(bool Manual) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (!Armies.Has(world, ctx.Issuer)) return CommandResult.Rejected("no army");
        world.Army!.SetManual(ctx.Issuer, Manual);
        return CommandResult.Ok;
    }
}

/// <summary>
/// The issuer orders sets of kit: from its own arms industry (Seller "") or from a great power
/// that sells to it. Paid for as it is made or shipped.
/// </summary>
public sealed record OrderArms(UnitKind Kind, int Sets, string Seller = "", Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int seller = -1;
        if (Seller != "")
        {
            if (!world.Map.TryGetCountry(Seller, out var s)) return CommandResult.Rejected("no such country");
            seller = s.Index;
        }
        if (Armies.CheckOrder(world, ctx.Issuer, Kind, Sets, seller) is { } why) return CommandResult.Rejected(why);
        Armies.Order(world, ctx.Issuer, Kind, Sets, seller, ctx.Day);
        world.Events.Add(new WorldEvent(ctx.Day, ctx.Issuer, EventKind.ArmsOrdered, $"{Seller}:{world.Army!.Definition.Kind(Kind).Key}:{Sets}", Motive));
        return CommandResult.Ok;
    }
}
