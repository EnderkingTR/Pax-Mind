using PaxMind.Core.Commands;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Ai;

/// <summary>
/// Test brain: now and then grabs a random neighbouring province or flips a policy. Not an AI;
/// it only produces a steady stream of commands so the runner and the tests can check
/// performance and determinism before real brains exist.
/// </summary>
public sealed class ChaosBrain(float chance = 0.3f) : ICountryBrain
{
    public Schedule Schedule { get; } = Schedule.Weekly;

    public void Think(WorldState world, in BrainContext ctx, CommandBuffer output)
    {
        var rng = ctx.Random();
        var policies = world.Politics.Definition.Policies;
        if (world.Politics.Has(ctx.Country) && policies.Count > 0 && rng.Chance(0.1f))
        {
            var p = policies[rng.Next(policies.Count)];
            output.Add(new SetPolicy(p.Key, !world.Politics.PolicyActive(ctx.Country, p.Index)));
        }
        if (!rng.Chance(chance)) return;

        var provinces = world.Provinces;
        // pick one of our provinces, then one of its neighbours we do not control
        var own = new List<int>();
        for (int id = 1; id <= provinces.Count; id++)
            if (provinces.Controller(id) == ctx.Country) own.Add(id);
        if (own.Count == 0) return;

        var from = world.Map.Province(own[rng.Next(own.Count)]);
        if (from.Neighbors.Length == 0) return;
        int target = from.Neighbors[rng.Next(from.Neighbors.Length)];
        if (provinces.Controller(target) == ctx.Country) return;
        output.Add(new DebugSetController(target, ctx.Country));
    }
}
