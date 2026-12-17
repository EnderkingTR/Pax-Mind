using PaxMind.Core.Map;

namespace PaxMind.Core.Commands;

/// <summary>
/// Developer command: gives military control of a province to a country. Not a game action;
/// it exists to test the command pipeline, the map view and determinism until real
/// mechanics (armies, occupation) arrive.
/// </summary>
public sealed record DebugSetController(int Province, int Controller) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        var map = world.Map;
        if (Province < 1 || Province > map.ProvinceCount)
            return CommandResult.Rejected("no such province");
        if (!map.Province(Province).Playable)
            return CommandResult.Rejected("province is off the map");
        if (Controller < 0 || Controller >= map.CountryCount || map.Countries[Controller].Kind == CountryKind.OffMap)
            return CommandResult.Rejected("no such country");
        if (world.Provinces.Controller(Province) == Controller)
            return CommandResult.Rejected("already controlled by that country");
        world.Provinces.SetControl(Province, Controller);
        return CommandResult.Ok;
    }
}
