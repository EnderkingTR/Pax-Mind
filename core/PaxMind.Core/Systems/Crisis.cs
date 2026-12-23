using PaxMind.Core.Conflict;

namespace PaxMind.Core.Systems;

/// <summary>
/// Daily upkeep of a country's crises (§6.15): its reputation for resolve drifts back, requests
/// it did not answer lapse, and a crisis it leads ends when it lets an ultimatum run out
/// without striking or lets the crisis sit too long. Changes only the country's own data; the end
/// of a crisis, which touches others, is deferred to the end of the phase.
/// </summary>
public sealed class CrisisSystem : ISystem
{
    public string Name => "crisis";

    public Schedule Schedule { get; } = Schedule.Daily;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        var cr = world.Crises;
        var def = cr.Definition;
        if (def.MaxAsChallenger <= 0 || !world.Diplomacy.IsActor(country)) return;
        cr.ChangeResolve(country, (def.ResolveStart - cr.Resolve(country)) / def.ResolveDriftDays);
        if ((ctx.Day + country) % 30 == 0) cr.Prune(country, ctx.Day);

        var requests = cr.RequestsTo(country);
        for (int i = requests.Count - 1; i >= 0; i--)
        {
            var r = requests[i];
            if (cr.Find(r.Crisis) is null || ctx.Day - r.Day >= def.Guarantee.RequestDays) cr.RemoveRequest(r);
        }

        var led = cr.LedBy(country);
        for (int i = led.Count - 1; i >= 0; i--)
        {
            var c = led[i];
            bool lapsed = c.Stage == Stage.Ultimatum
                ? ctx.Day > Crises.Deadline(world, c) + def.GraceDays
                : ctx.Day - c.StageDay > def.ExpireDays;
            // the leader has decided on war and waits for the chamber: that is not backing down (§6.16.2)
            if (world.Wars.MotionOf(country) is { } motion && motion.Crisis == c.Id) lapsed = false;
            int day = ctx.Day;
            // ending a crisis touches the target and the guarantors: done after the phase (WorldState.Defer)
            if (lapsed) world.Defer(country, w => { if (w.Crises.Find(c.Id) is { } still) Crises.BackDown(w, still, day, Motive.None); });
        }
    }
}
