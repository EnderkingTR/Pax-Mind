using PaxMind.Core.Buildings;

namespace PaxMind.Core.Systems;

/// <summary>Construction (§6.18): a day of work on every site, and once a week how people and contractors take it.</summary>
public sealed class BuildingSystem : ISystem
{
    public string Name => "building";

    public Schedule Schedule { get; } = Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (world.Buildings is null || !world.Economy.Has(country)) return;
        Construction.Day(world, country, ctx.Day);
        if ((ctx.Day + country) % 7 == 3) Construction.Refresh(world, country, ctx.Day);
    }
}
