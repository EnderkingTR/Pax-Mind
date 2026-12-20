using PaxMind.Core.Military;

namespace PaxMind.Core.Systems;

/// <summary>
/// Daily upkeep of a country's army (§6.17): kit orders move on; once a week units train,
/// regain or lose morale and are refilled; in auto command the general staff moves units to
/// the fronts, every day while the country is at war. Only the country's own army changes.
/// </summary>
public sealed class ArmySystem : ISystem
{
    public string Name => "army";

    public Schedule Schedule { get; } = Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (world.Army is not { } a || !a.Has(country)) return;
        int day = ctx.Day;
        Armies.Production(world, country, day, e => world.Events.Post(country, e));
        if ((day + country) % 7 == 0)
            Armies.Week(world, country, day, month: (day + country) / 7 % 4 == 0);
        else if (!a.Manual(country) && world.Wars.AtWar(country))
            Armies.Deploy(world, country, day);
    }
}
