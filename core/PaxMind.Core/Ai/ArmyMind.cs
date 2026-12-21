using PaxMind.Core.Commands;
using PaxMind.Core.Military;

namespace PaxMind.Core.Ai;

/// <summary>
/// How a leader keeps its army (§6.17), once a month and by the same rules as the player: it
/// wants an army as strong as the danger it is in, raises units in the mix it started with,
/// orders the kit they lack (at home where its industry can make it, otherwise from the great
/// power that thinks best of it) and cuts units when peace and the budget call for it. Moving
/// units is left to the general staff (auto command).
/// </summary>
public static class ArmyMind
{
    /// <summary>The army's strength the leader wants, against the army it started with.</summary>
    public static double Target(WorldState world, int me)
    {
        double t = 1;
        foreach (var w in world.Wars.Of(me)) t = Math.Max(t, w.IsMain(me) ? 1.4 : 1.2);
        if (world.Crises.Involving(me).Any()) t = Math.Max(t, 1.15);
        if (t <= 1 && world.Economy.Has(me) && world.Economy.Of(me).Deficit > 6) t = 0.9;
        var leader = world.Politics.LeaderOf(me);
        if (leader is not null) t *= 0.95 + 0.1 * leader.Traits.Risk; // the bold arm a little more
        return t;
    }

    public static void Think(WorldState world, int me, List<Command> output)
    {
        if (world.Army is not { } a || !a.Has(me)) return;
        var def = a.Definition;
        if (a.Manual(me)) output.Add(new SetArmyCommand(false));
        double start = a.StartPower(me);
        if (start <= 0) return;
        double ratio = Armies.Power(a, me) / start;
        double target = Target(world, me);
        bool atWar = world.Wars.AtWar(me);

        // raise
        var raise = new List<UnitKind>();
        double available = Armies.Available(world, me);
        if (ratio < target - 0.05)
        {
            double planned = ratio;
            var start0 = def.For(me)!.Units;
            for (int i = 0; i < 2; i++)
            {
                UnitKind? best = null;
                double bestGap = double.MinValue;
                foreach (var k in def.Kinds)
                {
                    if (k.Men > available) continue;
                    double want = start0.Count(u => u.Kind == k.Kind) / (double)start0.Count;
                    double have = (a.UnitsOf(me, k.Kind) + raise.Count(r => r == k.Kind)) / (double)(a.Of(me).Count + raise.Count);
                    double gap = want - have;
                    if (want > 0 && gap > bestGap) { best = k.Kind; bestGap = gap; }
                }
                if (best is not { } kind) break;
                // a full new unit must not overshoot: a small army grows only when it needs a whole unit more
                var k0 = def.Kind(kind);
                double step = (k0.Attack + k0.Defence) / 2 * Armies.Quality(def.Army, new Unit(0, me, kind, 0, 0, k0.Men, 1, Armies.TrainingCap(world, me), Armies.MoraleCap(world, me), 0)) / start;
                if (planned + step > target + 0.15 && planned > target - step / 2) break;
                planned += step;
                raise.Add(kind);
                available -= def.Kind(kind).Men;
                output.Add(new RaiseUnit(kind, Motive.Security));
            }
        }
        else if (!atWar && ratio > target + 0.2 && world.Economy.Has(me) && world.Economy.Of(me).Deficit > 4)
        {
            var weakest = a.Of(me).Where(u => u.War == 0 && !u.InBattle).OrderBy(u => Armies.UnitPower(def, u)).ThenBy(u => u.Id).FirstOrDefault();
            // only if the army is still above what the leader wants without it
            if (weakest is not null && ratio - Armies.UnitPower(def, weakest) / start >= target + 0.05)
                output.Add(new DisbandUnit(weakest.Id, Motive.Budget));
        }

        // kit: what the units lack, plus the new units, against the store and what is on order
        if (!atWar && world.Economy.Has(me) && world.Economy.Of(me).Deficit > 8) return;
        foreach (var k in def.Kinds)
        {
            double need = raise.Count(r => r == k.Kind);
            foreach (var u in a.Of(me)) if (u.Kind == k.Kind) need += 1 - u.Equipment;
            double coming = a.Stock(me, k.Kind);
            foreach (var o in a.Orders(me)) if (o.Kind == k.Kind) coming += o.Sets;
            double short_ = need - coming;
            if (short_ < 0.5) continue;
            int sets = Math.Clamp((int)Math.Ceiling(short_), 1, 5);
            if (Armies.CheckOrder(world, me, k.Kind, sets, -1) is null)
            {
                output.Add(new OrderArms(k.Kind, sets, "", Motive.Security));
                continue;
            }
            int seller = -1;
            double bestOpinion = double.MinValue;
            foreach (int s in def.Sellers)
            {
                if (!Armies.Sells(world, s, me)) continue;
                double o = world.Diplomacy.Opinion(s, me);
                if (o > bestOpinion) { seller = s; bestOpinion = o; }
            }
            if (seller >= 0) output.Add(new OrderArms(k.Kind, sets, world.Map.Countries[seller].Tag, Motive.Security));
        }
    }
}
