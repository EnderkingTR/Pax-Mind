using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;

namespace PaxMind.Core.Ai;

/// <summary>
/// How a leader wages war (§6.16), after Fearon: a war goes on while each side expects more
/// from fighting than from the peace on offer. Each leader starts from what it believed of the
/// other side's strength; the front reveals the truth week by week, beliefs converge, and a
/// bargain becomes possible. Weariness at home makes any peace look better.
/// </summary>
public static class WarMind
{
    /// <summary>Weeks of war after which a leader sees the enemy's strength as it is.</summary>
    public const double LearnWeeks = 26;

    /// <summary>How far the leader still misreads the enemy: its first belief, fading as the war shows the truth.</summary>
    public static double Belief(WorldState world, War w, int me, int enemy)
    {
        if (world.Politics.LeaderOf(me) is not { } leader) return 1;
        double weeks = (world.Day - w.Start) / 7.0;
        return 1 + (Crises.Misread(world, leader, enemy) - 1) * Math.Max(0, 1 - weeks / LearnWeeks);
    }

    /// <summary>The share of the war's strength on <paramref name="side"/>'s side, as <paramref name="me"/> believes it.</summary>
    public static double Odds(WorldState world, War w, int side, int me)
    {
        double Of(IEnumerable<int> members, bool mine)
        {
            double sum = 0;
            foreach (int m in members)
                sum += Wars.Force(world, m) * (mine ? 1 : Belief(world, w, me, m));
            return sum;
        }
        bool ours = w.SideOf(me) == side;
        double a = Of(w.Members(side), ours), b = Of(w.Members(w.Enemy(side)), !ours);
        return a / Math.Max(1e-9, a + b);
    }

    /// <summary>
    /// The least a main side takes to stop fighting, in the units of <see cref="Wars.Score"/>:
    /// what it holds now, plus what it expects the fighting to bring, less what the war costs it
    /// at home. A bold leader expects more; a worn-out country takes almost anything.
    /// </summary>
    public static double Reservation(WorldState world, War w, int side, int me)
    {
        var leader = world.Politics.LeaderOf(side);
        double risk = leader?.Traits.Risk ?? 0.5;
        double e = world.Wars.Exhaustion(side);
        double r = Wars.Score(world, w, side) + (Odds(world, w, side, me) - 0.5) * 0.8 * (0.5 + risk) - 0.6 * e - 0.05;
        if (e > 1.2) r -= 1; // the country cannot go on
        return r;
    }

    /// <summary>What going to war over a crisis is worth to the challenger, against a clash or backing down.</summary>
    public static double DeclareValue(WorldState world, Crisis c, int me)
    {
        var s = Wars.Settings(world)!;
        var def = world.Crises.Definition;
        double p = Crises.Odds(world, c, me);
        // a war is decided more by strength than a skirmish is
        double pw = p * p / (p * p + (1 - p) * (1 - p));
        var leader = world.Politics.LeaderOf(me);
        double bold = leader is null ? 1 : 0.5 + leader.Traits.Risk;
        double prize = CrisisMind.Gain(world, c, me) * 1.5 * bold;
        double years = 0.75;
        double v = pw * (prize + s.WinnerApproval) + (1 - pw) * s.LoserApproval;
        v += s.RallyAttacker * 0.5 + s.Weariness * 0.4;
        v += CrisisMind.GrowthWeight * s.Growth * years - LeaderBrain.BudgetWeight * s.Cost * years;
        v += CrisisMind.ReputationWeight * def.ResolveFought;
        if (def.CoercionOpinion < 0) v += CrisisMind.StandingCost(world, c) * s.React / def.CoercionOpinion;
        return v;
    }

    /// <summary>The leader's moves in its wars this month: postures, peace, calls to arms.</summary>
    public static void Think(WorldState world, int me, double threshold, List<Command> output)
    {
        if (Wars.Settings(world) is null) return;
        var wars = world.Wars;
        foreach (var w in wars.Of(me).ToList())
        {
            double e = wars.Exhaustion(me);
            foreach (var f in wars.FrontsOf(w.Id, me))
            {
                int enemy = f.Enemy(me);
                double ratio = Wars.Force(world, me) / Math.Max(1e-9, Wars.Force(world, enemy) * Belief(world, w, me, enemy));
                var posture = e > 0.9 ? Posture.Defend : ratio > 1.3 ? Posture.Attack : ratio > 0.8 ? Posture.Press : Posture.Defend;
                if (wars.Order(w.Id, me, enemy).Posture != posture)
                    output.Add(new SetPosture(w.Id, world.Map.Countries[enemy].Tag, posture, 0, Motive.Pressure));
            }
            if (!w.IsMain(me))
            {
                if (e > 0.8) output.Add(new LeaveWar(w.Id, Motive.Power));
                continue;
            }
            int side = me, enemySide = w.Enemy(me);
            if (w.Offer is { } o && o.From != me)
            {
                bool yes = Wars.ValueFor(world, w, o.Terms, me) >= Reservation(world, w, side, me) - threshold;
                output.Add(new AnswerPeace(w.Id, yes, Motive.Pressure));
                continue;
            }
            if (w.Offer is not null || world.Day - w.Start < 30) continue;
            // the best peace the other side would take, as the leader reads the other side
            double mine = Reservation(world, w, side, me), theirs = Reservation(world, w, enemySide, me);
            PeaceTerms? best = null;
            double bestValue = double.NegativeInfinity;
            foreach (var t in Wars.Presets(world, w, me))
            {
                double v = Wars.ValueFor(world, w, t, me);
                if (v < mine || Wars.ValueFor(world, w, t, enemySide) < theirs) continue;
                if (v > bestValue) (best, bestValue) = (t, v);
            }
            if (best is not null) output.Add(ProposePeace.From(world, w.Id, best, Motive.Pressure));
        }
        foreach (var (w, call) in wars.CallsTo(me).ToList())
            output.Add(new AnswerCall(w.Id, JoinValue(world, w, me, call.Side) > threshold, Motive.Standing));
    }

    /// <summary>
    /// What joining a partner's war is worth: backing a friend against a rival, its people's
    /// views, the word given in the treaty, against the cost and weariness of a war.
    /// </summary>
    public static double JoinValue(WorldState world, War w, int me, int side)
    {
        var s = Wars.Settings(world)!;
        var dip = world.Diplomacy;
        int enemy = w.Enemy(side);
        double v = 3 * LeaderBrain.ForeignBelief * (dip.Opinion(me, side) - dip.Opinion(me, enemy));
        if (world.Society.Has(me)) v += 0.01 * (dip.PublicView(me, side) - dip.PublicView(me, enemy));
        if (dip.TreatyBetween(TreatyKind.Security, me, side) is not null) v += CrisisMind.ReputationWeight * -world.Crises.Definition.Guarantee.RefusedTreaty;
        v -= CrisisMind.GrowthWeight * -s.Growth * 0.5 * 0.5 + LeaderBrain.BudgetWeight * s.AllyCost * 0.5 - s.Weariness * 0.1;
        return v;
    }

    /// <summary>A great power comes to a side it cares about and likes far better than the other (§9.2).</summary>
    public static bool PowerJoins(WorldState world, int power, War w, int side)
    {
        var dip = world.Diplomacy;
        int other = w.Enemy(side);
        return dip.Definition.Interest(power, side) >= 0.5 && dip.Opinion(power, side) > 0.3 && dip.Opinion(power, side) > dip.Opinion(power, other) + 0.4;
    }
}
