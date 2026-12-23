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

    /// <summary>
    /// What a leader who has just gone to war holds out for beyond the war's own sums: coming
    /// home with little so soon looks worse than fighting on. Fades over <see cref="LearnWeeks"/>.
    /// </summary>
    public const double Stubborn = 0.25;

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
    /// at home. A bold leader expects more; a worn-out country takes almost anything. No one
    /// holds out for more than the war could bring it. Before a mediator (<paramref name="mediator"/>,
    /// or -1) it trusts, a leader need not hold out for its face and comes down further (§6.16.5).
    /// </summary>
    public static double Reservation(WorldState world, War w, int side, int me, int mediator = -1)
    {
        var leader = world.Politics.LeaderOf(side);
        double risk = leader?.Traits.Risk ?? 0.5;
        double e = world.Wars.Exhaustion(side);
        double r = Wars.Score(world, w, side) + (Odds(world, w, side, me) - 0.5) * 0.8 * (0.5 + risk) - 0.6 * e - 0.05
            + Stubborn * (0.5 + risk) * Math.Max(0, 1 - (world.Day - w.Start) / 7.0 / LearnWeeks) * (mediator < 0 ? 1 : 1 - world.Diplomacy.Trust(side, mediator));
        if (mediator >= 0) r -= Mediations.Pull(world, side, mediator);
        if (e > 1.2) r -= 1; // the country cannot go on
        return r > 0.3 ? Math.Min(r, 0.95 * Peace.Potential(world, w, side)) : r;
    }

    /// <summary>
    /// The chance of winning a war over this crisis, as <paramref name="me"/> believes it. A war is decided
    /// more by strength than a skirmish is; but across the seas or over other countries' land it often
    /// goes nowhere (§6.16.6), and being the stronger wins less there.
    /// </summary>
    public static double WinChance(WorldState world, Crisis c, int me)
    {
        double p = Crises.Odds(world, c, me);
        double win = p * p / (p * p + (1 - p) * (1 - p));
        return win * CrisisMind.Carry(world, c);
    }

    /// <summary>What a second war with the same country costs a leader at home right after the first, and the years until that is forgotten.</summary>
    public const double AgainCost = 0.08, AgainYears = 30;

    /// <summary>
    /// How little a people wants to fight a country it has fought before: the last war settled
    /// nothing, and those who fought it still vote.
    /// </summary>
    public static double Again(WorldState world, int a, int b)
    {
        int truce = world.Wars.TruceUntil(a, b);
        if (truce <= 0) return 0;
        double years = (world.Day - (truce - Wars.Settings(world)!.TruceDays)) / 365.0;
        return AgainCost * Math.Clamp(1 - years / AgainYears, 0, 1);
    }

    /// <summary>What going to war over a crisis is worth to the challenger, against a clash or backing down.</summary>
    public static double DeclareValue(WorldState world, Crisis c, int me)
    {
        var s = Wars.Settings(world)!;
        var def = world.Crises.Definition;
        double pw = WinChance(world, c, me);
        var leader = world.Politics.LeaderOf(me);
        double bold = leader is null ? 1 : 0.5 + leader.Traits.Risk;
        double prize = CrisisMind.Gain(world, c, me) * 1.5 * bold;
        double years = 0.75;
        double v = pw * (prize + s.WinnerApproval) + (1 - pw) * s.LoserApproval;
        v += s.RallyAttacker * 0.5;
        // the farther the army must be carried, the dearer the war
        v += (s.Weariness * 0.4 + CrisisMind.GrowthWeight * s.Growth * years - LeaderBrain.BudgetWeight * s.Cost * years) / CrisisMind.Carry(world, c);
        v += CrisisMind.ReputationWeight * def.ResolveFought - Again(world, me, c.Target);
        if (def.CoercionOpinion < 0) v += CrisisMind.StandingCost(world, c) * s.React / def.CoercionOpinion;
        return v;
    }

    /// <summary>
    /// The best peace the other side would take, as <paramref name="me"/> (a main side) reads it,
    /// or null while fighting on looks better.
    /// </summary>
    public static PeaceTerms? BestOffer(WorldState world, War w, int me)
    {
        double limit = -Reservation(world, w, w.Enemy(me), me) - 0.02; // a little to spare: the reading may be wrong
        return Peace.Within(world, w, me, limit) is { } t && Peace.Check(world, w, me, t) is null
            && Peace.ValueFor(world, w, t, me) >= Reservation(world, w, me, me) ? t : null;
    }

    /// <summary>The leader's moves in its wars this month: postures, peace, calls to arms.</summary>
    public static void Think(WorldState world, int me, double threshold, List<Command> output)
    {
        if (Wars.Settings(world) is null) return;
        var wars = world.Wars;
        foreach (var w in wars.Of(me).ToList())
        {
            double e = wars.Exhaustion(me);
            foreach (int enemy in w.Members(w.Enemy(w.SideOf(me))))
            {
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
            int side = me;
            if (w.Mediation is { } med)
            {
                if (med.AnswerOf(w, me) == true) continue; // gave its word; waits for the other side
                bool take = Peace.Check(world, w, me, med.Terms) is null
                    && Peace.ValueFor(world, w, med.Terms, me) >= Reservation(world, w, me, me, med.By) - threshold;
                output.Add(new AnswerMediation(w.Id, take, Motive.Pressure));
                if (take) continue;
            }
            if (w.Offer is { } o && o.From != me)
            {
                bool yes = Peace.Check(world, w, o.From, o.Terms) is null
                    && Peace.ValueFor(world, w, o.Terms, me) >= Reservation(world, w, side, me) - threshold;
                output.Add(!yes && world.Day - w.Start >= 30 && BestOffer(world, w, me) is { } counter
                    ? ProposePeace.From(world, w, counter, Motive.Pressure) : new AnswerPeace(w.Id, yes, Motive.Pressure));
                continue;
            }
            if (w.Offer is not null || world.Day - w.Start < 30) continue;
            if (BestOffer(world, w, me) is { } best) output.Add(ProposePeace.From(world, w, best, Motive.Pressure));
        }
        foreach (var (w, call) in wars.CallsTo(me).ToList())
            output.Add(new AnswerCall(w.Id, JoinValue(world, w, me, call.Side) > threshold, Motive.Standing));
        if (Mediate(world, me) is { } mediate) output.Add(mediate);
    }

    /// <summary>
    /// How much a country wants to see this war end by its own hand (§6.16.5): it cares for the two
    /// sides, a neighbour's war is at its door, a friend is losing. One that likes the winner far
    /// better would rather let the war run, and a country of little weight leaves it to others.
    /// </summary>
    public static double MediationWish(WorldState world, War w, int me)
    {
        var dip = world.Diplomacy;
        double v = 0.5 * (dip.Definition.Interest(me, w.Attacker) + dip.Definition.Interest(me, w.Defender)) + 0.3 * dip.Definition.Strength(me);
        if (world.Contacts.Near(me, w.Attacker) || world.Contacts.Near(me, w.Defender)) v += 0.15;
        double score = Wars.Score(world, w, w.Attacker);
        int winning = score >= 0 ? w.Attacker : w.Defender;
        v += 0.6 * Math.Abs(score) * (dip.Opinion(me, w.Enemy(winning)) - dip.Opinion(me, winning));
        return v;
    }

    /// <summary>The least <see cref="MediationWish"/> at which a leader steps in.</summary>
    public const double MediateAbove = 0.6;

    /// <summary>The country's one offer to mediate this month, in the war it most wants ended, or null.</summary>
    public static Mediate? Mediate(WorldState world, int me)
    {
        War? pick = null;
        double most = MediateAbove;
        foreach (var w in world.Wars.All)
        {
            if (Mediations.Check(world, w, me, world.Day) is not null) continue;
            double wish = MediationWish(world, w, me);
            if (wish > most) (pick, most) = (w, wish);
        }
        return pick is not null && MediationTerms(world, pick, me) is { } t ? Commands.Mediate.From(world, pick, t, Motive.Standing) : null;
    }

    /// <summary>
    /// Terms both sides would take from this mediator, as it reads them: between the least each
    /// settles for, nearer to the wish of the side it likes better. Null while there is no such ground.
    /// </summary>
    public static PeaceTerms? MediationTerms(WorldState world, War w, int me)
    {
        double low = Reservation(world, w, w.Attacker, me, me), high = -Reservation(world, w, w.Defender, me, me);
        if (low > high) return null;
        var dip = world.Diplomacy;
        double lean = Math.Clamp(0.5 + 0.25 * (dip.Opinion(me, w.Attacker) - dip.Opinion(me, w.Defender)), 0.2, 0.8);
        foreach (double at in new[] { low + lean * (high - low), high })
        {
            if (Peace.Within(world, w, w.Attacker, at) is not { } t || Peace.Check(world, w, w.Attacker, t) is not null) continue;
            double v = Peace.ValueFor(world, w, t, w.Attacker);
            if (v >= low && v <= high) return t;
        }
        return null;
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
