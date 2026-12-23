using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Military;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Diagnostics;

/// <summary>
/// A careless player for headless testing (§10.6): every day, now and then, it presses a random
/// button a player could press. It marches units anywhere, starts wars and operations over any
/// demand, offers and takes peace, pushes crises, flips policies. The rules must hold whatever it
/// does; the audit checks that they do. Not an AI, and never given to a country in the game.
/// </summary>
/// <param name="moveUnits">False: it leaves its army to the general staff (to measure the fighting, not the player).</param>
public sealed class FuzzPlayer(float chance = 0.5f, bool moveUnits = true) : ICountryBrain
{
    public Schedule Schedule { get; } = Schedule.Daily;

    public void Think(WorldState world, in BrainContext ctx, CommandBuffer output)
    {
        var rng = ctx.Random();
        int me = ctx.Country;
        if (!rng.Chance(chance)) return;
        var map = world.Map;
        int roll = rng.Next(100);
        var units = world.Army?.Of(me) ?? [];

        if (roll < 40 && !moveUnits) roll = 40 + rng.Next(60);
        if (roll < 40 && units.Count > 0)
        {
            // a unit somewhere: often next door, sometimes far off
            var u = units[rng.Next(units.Count)];
            int to = u.Location;
            for (int hops = 1 + rng.Next(4); hops > 0 && to > 0; hops--)
            {
                var n = map.Links(to);
                if (n.Length == 0) break;
                to = n[rng.Next(n.Length)];
            }
            if (rng.Chance(0.15f)) to = 1 + rng.Next(map.PlaceCount);
            output.Add(new MoveUnit(u.Id, to));
            return;
        }
        if (roll < 55 && world.Wars.Of(me).FirstOrDefault() is { } war)
        {
            int side = war.SideOf(me), enemy = war.Enemy(side);
            switch (rng.Next(4))
            {
                case 0:
                    output.Add(new SetPosture(war.Id, map.Countries[enemy].Tag, (Posture)rng.Next(3)));
                    break;
                case 1 when war.IsMain(me):
                    var options = Peace.Options(world, war, enemy).Concat(Peace.Options(world, war, me)).ToList();
                    var articles = new List<PeaceArticle>();
                    for (int k = rng.Next(4); k > 0; k--) articles.Add(options[rng.Next(options.Count)]);
                    output.Add(ProposePeace.From(world, war, new(articles)));
                    break;
                case 2 when war.Offer is { } o && o.From != me:
                    output.Add(new AnswerPeace(war.Id, rng.Chance(0.6f)));
                    break;
                default:
                    if (!war.IsMain(me)) output.Add(new LeaveWar(war.Id));
                    break;
            }
            return;
        }
        if (roll < 62)
        {
            foreach (var (w, _) in world.Wars.CallsTo(me)) { output.Add(new AnswerCall(w.Id, rng.Chance(0.5f))); return; }
            foreach (var w in world.Wars.All)
            {
                if (w.IsMain(me) && w.Mediation is not null) { output.Add(new AnswerMediation(w.Id, rng.Chance(0.7f))); return; }
                if (w.Involves(me) || rng.Chance(0.5f)) continue;
                var options = Peace.Options(world, w, w.Attacker).Concat(Peace.Options(world, w, w.Defender)).ToList();
                output.Add(Mediate.From(world, w, new([options[rng.Next(options.Count)]])));
                return;
            }
        }
        if (roll < 72)
        {
            if (rng.Chance(0.3f)) // land: what it holds abroad, or something next to its own
            {
                var held = world.Contacts.Held(me).Where(p => world.Provinces.Owner(p) != me).ToArray();
                var own = world.Contacts.Owned(me);
                if (held.Length == 0 && own.Length == 0) return;
                int at = held.Length > 0 ? held[rng.Next(held.Length)] : own[rng.Next(own.Length)];
                if (held.Length == 0 && map.Province(at).Neighbors is { Length: > 0 } near) at = near[rng.Next(near.Length)];
                output.Add(new OpenClaim(at));
                return;
            }
            // a war, an operation or a crisis over something we could demand of a neighbour
            int t = Neighbour(world, me, rng);
            if (t < 0) return;
            var demands = Demands(world, me, t);
            if (demands.Count == 0) return;
            var d = demands[rng.Next(demands.Count)];
            var m = MakeDemand.From(world, t, d);
            output.Add(rng.Next(3) switch
            {
                0 => m,
                1 => new ProposeWar(m.Target, m.Kind, m.Key, m.Level, Operation: false),
                _ => new ProposeWar(m.Target, m.Kind, m.Key, m.Level, Operation: true),
            });
            return;
        }
        if (roll < 80)
        {
            foreach (var c in world.Crises.LedBy(me))
            {
                output.Add(rng.Next(3) switch
                {
                    0 => new Escalate(c.Id),
                    1 => new DeclareWar(c.Id, rng.Chance(0.5f)),
                    _ => new Strike(c.Id),
                });
                return;
            }
            foreach (var c in world.Crises.Against(me))
            {
                output.Add(rng.Chance(0.5f) ? new Mobilise(c.Id) : new Concede(c.Id));
                return;
            }
        }
        if (roll < 88 && world.Diplomacy.Definition.Actors.Count > 1)
        {
            var actors = world.Diplomacy.Definition.Actors;
            int t = actors[rng.Next(actors.Count)];
            if (t == me) return;
            var kinds = Enum.GetValues<MoveKind>();
            output.Add(new ForeignMove(kinds[rng.Next(kinds.Length)], map.Countries[t].Tag, rng.Next(3) * 0.5, -1));
            return;
        }
        if (roll < 95 && world.Politics.Has(me))
        {
            var policies = world.Politics.Definition.Policies;
            var p = policies[rng.Next(policies.Count)];
            output.Add(new SetPolicy(p.Key, rng.Next(p.Levels.Count)));
            return;
        }
        if (world.Buildings is { } bt && rng.Chance(0.5f))
        {
            var types = bt.Definition.Types;
            if (rng.Chance(0.1f) && bt.Projects(me).Count > 0)
            {
                var stop = bt.Projects(me)[rng.Next(bt.Projects(me).Count)];
                output.Add(new CancelBuild(types[stop.Type].Key, stop.Province));
                return;
            }
            var own = world.Map.Provinces.Where(x => world.Provinces.Owner(x.Id) == me).ToList();
            for (int i = 0; i < 5 && own.Count > 0; i++) output.Add(new Build(types[rng.Next(types.Count)].Key, own[rng.Next(own.Count)].Id));
            return;
        }
        if (world.Army is not null && moveUnits)
        {
            if (rng.Chance(0.5f)) output.Add(new RaiseUnit((UnitKind)rng.Next(Enum.GetValues<UnitKind>().Length)));
            else if (units.Count > 0) output.Add(new DisbandUnit(units[rng.Next(units.Count)].Id));
        }
    }

    /// <summary>A country next to ours by land or sea, now and then any country at all; -1 if there is none.</summary>
    private static int Neighbour(WorldState world, int me, Rng rng)
    {
        bool far = rng.Chance(0.2f); // wars reach across the world (§6.16.6)
        var near = new List<int>();
        for (int c = 0; c < world.Map.CountryCount; c++)
            if (c != me && world.Politics.Has(c) && (far || world.Contacts.Near(me, c))) near.Add(c);
        return near.Count == 0 ? -1 : near[rng.Next(near.Count)];
    }

    /// <summary>The demands a country could make of another.</summary>
    public static List<Demand> Demands(WorldState world, int me, int t) => Crises.DemandsOn(world, me, t);
}
