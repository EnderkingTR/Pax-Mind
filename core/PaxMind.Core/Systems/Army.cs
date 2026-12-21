using PaxMind.Core.Military;

namespace PaxMind.Core.Systems;

/// <summary>
/// Daily upkeep of a country's army (§6.17): kit orders move on; once a week units train,
/// regain or lose morale and are refilled; in auto command the general staff gives its units
/// their goals, every day at war and once a week in peace; then the units march. Only the
/// country's own army changes; battles come after the parallel phase (§6.16).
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
        bool week = (day + country) % 7 == 0;
        if (week) Armies.Week(world, country, day, month: (day + country) / 7 % 4 == 0);
        if (!a.Manual(country) && (week || world.Wars.AtWar(country))) Moves.Staff(world, country, day);
        Moves.March(world, country, day);
    }
}
