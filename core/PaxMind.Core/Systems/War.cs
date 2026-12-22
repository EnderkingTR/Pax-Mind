using PaxMind.Core.Conflict;

namespace PaxMind.Core.Systems;

/// <summary>
/// Daily upkeep of wars (§6.16). The day's battles and sieges; a war's week of fighting, a peace offer or a call that lapsed:
/// these touch both sides, so the attacker's phase defers them to the end of the phase, where
/// they run in country order. In peace, a country's own exhaustion fades.
/// </summary>
public sealed class WarSystem : ISystem
{
    public string Name => "war";

    public Schedule Schedule { get; } = Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (Wars.Settings(world) is not { } s) return;
        var wars = world.Wars;
        int day = ctx.Day;
        if (country == 0 && day % 30 == 0) world.Defer(country, wd => wd.Wars.PruneReparations(day));
        if (country == 0 && world.Army is not null)
        {
            // the day's battles and sieges, everywhere at once (§6.16)
            var battleRng = ctx.Random(0, 0xBA771E5UL);
            world.Defer(country, wd => Battles.Day(wd, day, battleRng));
        }
        if (wars.MotionOf(country) is { } motion && day >= motion.Due)
            world.Defer(country, wd => WarMotions.Step(wd, country, day));
        if (!wars.AtWar(country))
        {
            if (wars.Exhaustion(country) > 0 && (day + country) % 7 == 0) wars.Exhaust(country, -s.ExhaustionDecay);
            return;
        }
        foreach (var w in wars.All)
        {
            if (w.Attacker != country) continue;
            int id = w.Id;
            if (day > w.Start && (day - w.Start) % 7 == 0)
            {
                var rng = ctx.Random(country, (ulong)id);
                world.Defer(country, wd => { if (wd.Wars.Find(id) is { } still) Wars.Step(wd, still, day, rng); });
            }
            if (w.Offer is { } o && day - o.Day >= s.OfferDays)
                world.Defer(country, wd => { if (wd.Wars.Find(id) is { Offer: not null } still) wd.Wars.Replace(still with { Offer = null }); });
            if (w.Mediation is { } m && day - m.Day >= s.OfferDays)
                world.Defer(country, wd => { if (wd.Wars.Find(id) is { Mediation: not null } still) wd.Wars.Replace(still with { Mediation = null }); });
            foreach (var call in w.Calls)
                if (day - call.Day >= s.CallDays)
                {
                    int who = call.Country;
                    world.Defer(country, wd =>
                    {
                        if (wd.Wars.Find(id) is { } still && still.Calls.Any(c => c.Country == who)) Wars.Decline(wd, still, who, day, Motive.None);
                    });
                }
        }
    }
}
