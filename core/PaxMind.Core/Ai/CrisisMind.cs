using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Ai;

/// <summary>
/// How a leader handles crises (§6.15), after Fearon: a crisis is a bargain under uncertainty.
/// Each side values giving in, backing down and fighting in the same units as every other
/// decision (approval among the coalition), with the odds as it believes them: it misreads the
/// other side's strength, doubts guarantors by their reputation, and guesses whether the other
/// side will really strike from its reputation for resolve. Bluffs and wars of misperception
/// follow from that, not from a script.
/// </summary>
public static class CrisisMind
{
    /// <summary>Utility of one point (0..1) of reputation for resolve.</summary>
    public const double ReputationWeight = 0.1;

    /// <summary>Utility of a growth point lost for a year.</summary>
    public const double GrowthWeight = 0.02;

    /// <summary>A new crisis must be worth this many of the leader's thresholds: it is a gamble.</summary>
    public const double StartMargin = 4;

    /// <summary>Utility of a sizeable piece of land to a middling leader (§6.15.1).</summary>
    public const double LandWeight = 0.03;

    /// <summary>The least share of the tie between the two economies (<see cref="DiplomacyTable.Weight"/>) at which another's sanctions matter.</summary>
    public const double SanctionMatters = 0.1;

    /// <summary>How likely the target believes a strike is, by rung, before the ultimatum.</summary>
    private static readonly double[] StageWeight = [0.25, 0.45, 0.7, 1];

    private static CrisisDefinition Def(WorldState world) => world.Crises.Definition;

    /// <summary>What a clash is worth to <paramref name="x"/>, given its side wins with <paramref name="win"/>.</summary>
    public static double ClashValue(WorldState world, Crisis c, int x, double win)
    {
        var def = Def(world);
        var s = def.Clash;
        double stake = Crises.Stake(world, c.Demand);
        double v = win * s.WinnerApproval + (1 - win) * s.LoserApproval + s.Casualties;
        // the challenger wins its demand; the target, if it loses, must give it
        if (Claims.LandOf(world, c.Demand) == 0) // a skirmish takes no land
            v += x == c.Challenger ? win * Gain(world, c, x) : (1 - win) * def.ConcedeApproval * stake;
        v += GrowthWeight * (s.Growth + (1 - win) * s.LoserGrowth);
        v += ArmyValue(world, x, win * s.ArmyWinner + (1 - win) * s.ArmyLoser);
        v += ReputationWeight * def.ResolveFought;
        return v;
    }

    /// <summary>What getting the demand is worth to the challenger: approval, and its leader's conviction on top.</summary>
    public static double Gain(WorldState world, Crisis c, int challenger)
    {
        double g = Def(world).ConcedeWinnerApproval * Crises.Stake(world, c.Demand) + (Claims.LandOf(world, c.Demand) > 0 ? LandWeight / 2 : 0);
        var leader = world.Politics.LeaderOf(challenger);
        return leader is null ? g : g * (1 + leader.Conviction);
    }

    /// <summary>What giving in costs the target: approval and reputation.</summary>
    public static double Loss(WorldState world, Crisis c)
    {
        double loss = -Def(world).ConcedeApproval * Crises.Stake(world, c.Demand) * Claims.GivingFactor(world, c.Demand) - ReputationWeight * Def(world).ResolveConceded;
        // dropping a partner costs what the partner is worth: the more it is liked and the stronger it is
        if (c.Demand.Kind == DemandKind.Treaty)
            loss += 0.1 * Math.Max(0, world.Diplomacy.Opinion(c.Target, c.Demand.Third)) * world.Diplomacy.Definition.Strength(c.Demand.Third) / 0.5;
        var leader = world.Politics.LeaderOf(c.Target);
        return leader is null ? loss : loss * (1 + 0.5 * leader.Conviction);
    }

    /// <summary>What backing down from the current rung costs the challenger (negative).</summary>
    public static double BackDownValue(WorldState world, Stage stage)
    {
        var s = Def(world).Stages[(int)stage];
        return s.BackDownApproval + ReputationWeight * s.BackDownResolve;
    }

    private static double ArmyValue(WorldState world, int x, double loyalty)
    {
        if (!world.Politics.Has(x) || !world.Politics.HasElite(x, EliteKind.Army)) return 0;
        return LeaderBrain.EliteWeight * world.Politics.ElitePower(x, EliteKind.Army) * loyalty * (1 - world.Politics.Settings(x).Coalition);
    }

    /// <summary>
    /// How much of its advantage the challenger can bring to a fight on the target's land: all of it on a
    /// neighbour; across the seas or over other countries' land a strike or a war often goes nowhere (§6.16.6).
    /// </summary>
    public static double Carry(WorldState world, Crisis c)
        => world.Contacts.Near(c.Challenger, c.Target) ? 1 : world.Contacts.Reach(c.Challenger, c.Target);

    /// <summary>The chance the challenger wins a clash, as <paramref name="observer"/> weighs it before deciding.</summary>
    public static double Hope(WorldState world, Crisis c, int observer) => Crises.Odds(world, c, observer) * Carry(world, c);

    /// <summary>How likely <paramref name="observer"/> believes the challenger is to strike when the ultimatum runs out.</summary>
    public static double StrikeBelief(WorldState world, Crisis c, int observer)
    {
        double p = Hope(world, c, observer);
        bool worth = ClashValue(world, c, c.Challenger, p) > BackDownValue(world, Stage.Ultimatum);
        return Math.Clamp(world.Crises.Resolve(c.Challenger) + (worth ? 0.25 : -0.25), 0.05, 0.95);
    }

    /// <summary>
    /// What holding out is worth to the target against giving in now, as it sees it: positive
    /// means hold out. Before the ultimatum, a strike is only a possibility.
    /// </summary>
    public static double HoldOut(WorldState world, Crisis c)
    {
        double q = StrikeBelief(world, c, c.Target) * StageWeight[(int)c.Stage];
        double fight = ClashValue(world, c, c.Target, 1 - Hope(world, c, c.Target));
        return q * Math.Min(0, fight) + Loss(world, c);
    }

    /// <summary>
    /// What pressing on to the end is worth to the challenger, as it sees it: the target may give in;
    /// if not, it strikes or backs down at the ultimatum, whichever is better.
    /// </summary>
    public static double PressOn(WorldState world, Crisis c)
    {
        int me = c.Challenger;
        double p = Hope(world, c, me);
        double fight = ClashValue(world, c, me, p);
        double end = Math.Max(fight, BackDownValue(world, Stage.Ultimatum));
        // will the target give in? the challenger puts itself in its shoes, with its own odds
        double q = Math.Clamp(world.Crises.Resolve(me) + (fight > BackDownValue(world, Stage.Ultimatum) ? 0.25 : -0.25), 0.05, 0.95);
        double margin = q * -Math.Min(0, ClashValue(world, c, c.Target, 1 - p)) - Loss(world, c);
        double gives = Math.Clamp(0.5 + margin / 0.03, 0.05, 0.95);
        var leader = world.Politics.LeaderOf(me);
        double bold = leader is null ? 1 : 0.5 + leader.Traits.Risk;
        double cost = c.Stage < Stage.Mobilised ? LeaderBrain.BudgetWeight * Def(world).MobilisationCost * 0.25 : 0;
        // every rung still to climb cools those who like the target
        cost += (Stage.Ultimatum - c.Stage) * StandingCost(world, c);
        return gives * Gain(world, c, me) * bold + (1 - gives) * end - cost;
    }

    /// <summary>What one rung costs the challenger abroad: friends of the target cool on it, weighted by their strength.</summary>
    public static double StandingCost(WorldState world, Crisis c)
    {
        var dip = world.Diplomacy;
        double sum = 0;
        foreach (int x in dip.Definition.Actors)
        {
            if (x == c.Challenger || x == c.Target) continue;
            sum += dip.Opinion(x, c.Target) * (0.5 + dip.Definition.Interest(x, c.Target)) * dip.Definition.Strength(x);
        }
        return -LeaderBrain.StandingWeight * Def(world).CoercionOpinion * sum;
    }

    /// <summary>The leader's moves in its crises this month: as challenger, target and guarantor.</summary>
    public static void Think(WorldState world, int me, double threshold, List<Command> output)
    {
        var cr = world.Crises;
        int day = world.Day;
        foreach (var c in cr.LedBy(me).ToList())
        {
            if (c.Stage == Stage.Ultimatum)
            {
                if (day < Crises.Deadline(world, c) || world.Wars.MotionOf(me) is not null) continue;
                double clash = ClashValue(world, c, me, Hope(world, c, me)), back = BackDownValue(world, Stage.Ultimatum);
                // a war (§6.16) only if it is clearly better than a skirmish or a climb-down, and
                // only if the chamber would let it through; if not, an operation where that is
                // the executive's to start (§6.16.2)
                bool can = Wars.CheckDeclare(world, c, me, day) is null;
                bool war = can && WarMotions.WouldPass(world, me, c.Target, c.Demand, false);
                bool op = can && !war && Claims.LandOf(world, c.Demand) == 0 && WarMotions.WouldPass(world, me, c.Target, c.Demand, true);
                double value = war || op ? WarMind.DeclareValue(world, c, me) : double.NegativeInfinity;
                output.Add(value > Math.Max(clash, back) + StartMargin * threshold ? new DeclareWar(c.Id, op, Motive.Pressure)
                    : clash > back ? new Strike(c.Id, Motive.Pressure) : new BackDown(c.Id, Motive.Pressure));
                continue;
            }
            double on = PressOn(world, c), off = BackDownValue(world, c.Stage);
            if (on < off - threshold) output.Add(new BackDown(c.Id, Motive.Pressure));
            else if (on > off + threshold && Crises.CheckEscalate(world, c, me, day) is null) output.Add(new Escalate(c.Id, Motive.Pressure));
            else if (c.Stage >= Stage.Threat) Ask(world, c, me, output);
        }
        foreach (var c in cr.Against(me).ToList())
        {
            if (HoldOut(world, c) < -threshold)
            {
                output.Add(new Concede(c.Id, Motive.Pressure));
                continue;
            }
            if (Crises.CheckMobilise(c, me) is null)
            {
                // does standing ready change the odds enough to be worth its cost?
                double q = StrikeBelief(world, c, me) * StageWeight[(int)c.Stage];
                double now = ClashValue(world, c, me, 1 - Hope(world, c, me));
                double ready = ClashValue(world, c, me, 1 - Hope(world, c with { TargetMobilised = true }, me));
                if (q * (ready - now) > LeaderBrain.BudgetWeight * Def(world).MobilisationCost * 0.5 + threshold)
                {
                    output.Add(new Mobilise(c.Id, Motive.Pressure));
                    continue;
                }
            }
            if (c.Stage >= Stage.Threat) Ask(world, c, me, output);
        }
        foreach (var r in cr.RequestsTo(me))
            if (cr.Find(r.Crisis) is { } c)
                output.Add(new AnswerGuarantee(r.Id, GuaranteeValue(world, c, me, r.From) > threshold, Motive.Standing));
        foreach (var c in cr.Involving(me).ToList())
            if (c.Guarantees.FirstOrDefault(g => g.Guarantor == me) is { } g && GuaranteeValue(world, c, me, g.Side, kept: true) < -3 * threshold)
                output.Add(new WithdrawGuarantee(c.Id, Motive.Standing));
    }

    /// <summary>Asks the country most likely to help, if there is one and nobody is being asked.</summary>
    private static void Ask(WorldState world, Crisis c, int me, List<Command> output)
    {
        if (world.Crises.RequestsFor(c.Id).Any(r => r.From == me)) return;
        var dip = world.Diplomacy;
        int other = c.Other(me), best = -1;
        double bestScore = 0.5;
        foreach (int g in dip.Definition.Actors)
        {
            if (Crises.CheckRequest(world, c, me, g) is not null || dip.Opinion(g, me) < 0.2) continue;
            double score = dip.Opinion(g, me) - dip.Opinion(g, other)
                + (dip.TreatyBetween(TreatyKind.Security, me, g) is not null ? 0.5 : 0) + (dip.Definition.IsPower(g) ? 0.2 : 0);
            if (score > bestScore) (best, bestScore) = (g, score);
        }
        if (best >= 0) output.Add(new AskGuarantee(c.Id, world.Map.Countries[best].Tag, Motive.Standing));
    }

    /// <summary>
    /// What standing by <paramref name="side"/> is worth to a guarantor: backing a friend against a
    /// rival, what its people think of both, a security partner's claim on it, against the risk
    /// of being drawn into a clash.
    /// </summary>
    public static double GuaranteeValue(WorldState world, Crisis c, int me, int side, bool kept = false)
    {
        var dip = world.Diplomacy;
        int other = c.Other(side);
        double v = 3 * LeaderBrain.ForeignBelief * (dip.Opinion(me, side) - dip.Opinion(me, other));
        if (world.Society.Has(me)) v += 0.01 * (dip.PublicView(me, side) - dip.PublicView(me, other));
        if (dip.TreatyBetween(TreatyKind.Security, me, side) is not null) v += 0.01;
        // going back on one's word costs more than never giving it
        if (kept) v += ReputationWeight * -Def(world).Guarantee.BrokenResolve;
        double clash = 0.5 * ((int)c.Stage + 1) / 4.0;
        v -= clash * (GrowthWeight * 0.3 * -Def(world).Clash.Growth - Def(world).Clash.Casualties);
        return v;
    }

    /// <summary>
    /// The demands a leader considers making this month (§6.15): its territorial claims, its kin
    /// abroad, a rival's arms or walls, sanctions on it, a neighbour's pact with its enemy.
    /// </summary>
    public static IEnumerable<(int Target, Demand Demand)> Candidates(WorldState world, int me)
    {
        var cr = world.Crises;
        var def = cr.Definition;
        var dip = world.Diplomacy;
        foreach (var claim in cr.ActiveClaims)
        {
            if (claim.Claimant == me && dip.Opinion(me, claim.Against) < 0) yield return (claim.Against, new Demand(DemandKind.Recognise, Claim: claim.Index));
            if (claim.Against == me && dip.Opinion(me, claim.Claimant) < 0) yield return (claim.Claimant, new Demand(DemandKind.Renounce, Claim: claim.Index));
        }
        foreach (int t in dip.Definition.Actors)
        {
            if (t == me || !world.Politics.Has(t)) continue;
            double o = dip.Opinion(me, t);
            bool near = dip.Definition.Region(t) >= 0 && dip.Definition.Region(t) == dip.Definition.Region(me);
            foreach (var dp in def.Policies)
            {
                bool wanted = dp.Kin ? o < 0.3 && HasKin(world, t, me) : o < -0.5 && near;
                if (!wanted) continue;
                int now = world.Politics.PolicyLevel(t, dp.Policy), to = now + (dp.Up ? 1 : -1);
                var p = world.Politics.Definition.Policies[dp.Policy];
                if (to >= 0 && to < p.Levels.Count) yield return (t, new Demand(DemandKind.Policy, dp.Policy, to));
            }
            // sanctions that hardly hurt are not worth a crisis
            if (dip.Sanctions(t, me) && dip.Weight(me, t) >= SanctionMatters) yield return (t, new Demand(DemandKind.Sanction));
            if (near && o < 0)
                foreach (var tr in dip.TreatiesOf(t))
                    if (tr.Kind == TreatyKind.Security && tr.Other(t) != me && dip.Opinion(me, tr.Other(t)) < -0.5)
                        yield return (t, new Demand(DemandKind.Treaty, Third: tr.Other(t)));
        }
    }

    /// <summary>True if a group in <paramref name="country"/> looks to <paramref name="kin"/> as its own (§6.14 public views).</summary>
    public static bool HasKin(WorldState world, int country, int kin)
    {
        if (!world.Society.Has(country)) return false;
        int groups = world.Society.Definition.For(country)!.IdentityCount;
        for (int g = 0; g < groups; g++)
            if (world.Diplomacy.PublicView(country, g, kin) >= 0.5 && world.Diplomacy.PublicView(country, kin) < 0.3) return true;
        return false;
    }

    /// <summary>The best demand to open a crisis with, if any is worth the gamble.</summary>
    public static Command? Start(WorldState world, int me, double threshold)
    {
        var cr = world.Crises;
        int day = world.Day;
        if (cr.Definition.MaxAsChallenger <= 0 || cr.LedBy(me).Count > 0 || day - cr.LastStart(me) < cr.Definition.StartCooldown) return null;
        (int Target, Demand Demand)? best = null;
        double bestValue = StartMargin * threshold;
        foreach (var (t, d) in Candidates(world, me))
        {
            if (Crises.CheckDemand(world, me, t, d, day) is not null) continue;
            var c = new Crisis(0, me, t, d, Stage.Warning, day, day, false, []);
            double v = PressOn(world, c);
            if (v > bestValue) (best, bestValue) = ((t, d), v);
        }
        return best is { } b ? MakeDemand.From(world, b.Target, b.Demand, Motive.Pressure) : null;
    }

    /// <summary>
    /// The claim a leader opens this month (§6.15.1), or null. In a war it is winning it claims
    /// what it holds; in peace a province of a rival no stronger than itself, one claim per rival.
    /// It weighs what the land is worth to it, more to a nationalist and a bold leader, against
    /// what the world would think.
    /// </summary>
    public static Command? OpenClaim(WorldState world, int me, double threshold)
    {
        var cr = world.Crises;
        int day = world.Day;
        if (cr.Definition.Opening is not { } s || world.Politics.LeaderOf(me) is not { } leader || day - cr.LastClaim(me) < s.WarCooldown) return null;
        var war = world.Wars.Of(me).FirstOrDefault(w => w.IsMain(me) && !w.Operation);
        if (war is null && (world.Wars.AtWar(me) || day - cr.LastClaim(me) < s.Cooldown)) return null;
        if (war is not null && Wars.Score(world, war, me) < 0.1) return null;

        var dip = world.Diplomacy;
        double hawk = 0.5 + (-leader.Ideology[2] - 0.5 * leader.Ideology[1]) / 1.5;
        double eager = Math.Max(0, hawk) * (0.5 + leader.Traits.Risk) * (1 + leader.Conviction);
        double world1 = 0; // what a claim without any ground costs abroad
        foreach (int x in dip.Definition.Actors)
            if (x != me) world1 += dip.Definition.Strength(x);
        world1 *= LeaderBrain.StandingWeight * -s.WorldOpinion;

        int best = -1;
        double bestValue = StartMargin * threshold, bestPeople = 0;
        var seen = new HashSet<int>();
        void Look(int p)
        {
            if (!seen.Add(p) || Claims.Check(world, me, p, day) is not null) return;
            int owner = world.Provinces.Owner(p);
            if (war is null)
            {
                if (dip.Opinion(me, owner) > -0.3 || world.Contacts.Reach(me, owner) * Military.Armies.Weight(world, me) < Military.Armies.Weight(world, owner)) return;
                foreach (var c in cr.ActiveClaims)
                    if (c.Claimant == me && c.Against == owner) return;
            }
            double offence = Claims.Offence(world, me, p);
            double stake = cr.Definition.ClaimStake(new ClaimDef(-1, "", "", me, owner, Claims.Ground(world, me, p), false, false, []));
            double people = world.Society.ProvincePopulation(p);
            // the land itself counts beside the cheers: all of it from a twentieth of our own people up
            double land = LandWeight * Math.Min(1, 20 * people / Math.Max(1, world.Society.Population(me)));
            double v = (cr.Definition.ConcedeWinnerApproval * stake + land) * eager * (war is null ? 1 : 1.5) - offence * world1;
            if (v > bestValue + 1e-12 || (best >= 0 && Math.Abs(v - bestValue) <= 1e-12 && people > bestPeople)) (best, bestValue, bestPeople) = (p, v, people);
        }
        if (war is not null)
        {
            foreach (int p in world.Contacts.Held(me))
                if (Claims.Held(world, me, p)) Look(p);
        }
        else
            foreach (int q in world.Contacts.Owned(me))
                foreach (int p in world.Map.Province(q).Neighbors)
                    if (world.Provinces.Owner(p) != me) Look(p);
        return best < 0 ? null : new OpenClaim(best, Motive.Conviction);
    }

    /// <summary>A great power stands by a side it cares about and likes better than the other (§9.2).</summary>
    public static bool PowerGuarantees(WorldState world, int power, Crisis c, int side)
    {
        var dip = world.Diplomacy;
        int other = c.Other(side);
        return dip.Definition.Interest(power, side) >= 0.4 && dip.Opinion(power, side) > 0.2 && dip.Opinion(power, side) > dip.Opinion(power, other) + 0.3;
    }
}
