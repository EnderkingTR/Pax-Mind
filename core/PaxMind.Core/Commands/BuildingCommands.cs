using PaxMind.Core.Buildings;

namespace PaxMind.Core.Commands;

/// <summary>The issuer starts one more level of a building in one of its provinces (§6.18).</summary>
public sealed record Build(string Type, int Province, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Buildings?.Definition.Find(Type) is not { } type) return CommandResult.Rejected("no such building");
        if (Construction.Check(world, ctx.Issuer, type, Province) is { } why) return CommandResult.Rejected(why);
        Construction.Start(world, ctx.Issuer, type, Province, ctx.Day);
        world.Events.Add(new WorldEvent(ctx.Day, ctx.Issuer, EventKind.BuildingStarted, $"{Province}:{Type}:{world.Buildings.Level(Province, type.Index) + 1}", Motive));
        return CommandResult.Ok;
    }
}

/// <summary>The issuer gives up a building under construction; what was spent is gone.</summary>
public sealed record CancelBuild(string Type, int Province) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        if (world.Buildings?.Definition.Find(Type) is not { } type) return CommandResult.Rejected("no such building");
        if (!world.Buildings.Remove(ctx.Issuer, Province, type.Index)) return CommandResult.Rejected("not under way");
        world.Events.Add(new WorldEvent(ctx.Day, ctx.Issuer, EventKind.BuildingCancelled, $"{Province}:{Type}:0", Motive.None));
        return CommandResult.Ok;
    }
}
