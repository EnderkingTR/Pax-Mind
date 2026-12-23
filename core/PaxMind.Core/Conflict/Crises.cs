using System.Globalization;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Conflict;

/// <summary>
/// The rules of crises (§6.15): what may be demanded, the ladder, the odds of a border clash as
/// they are and as a leader believes them, and what giving in, backing down and fighting do.
/// The same for the player and the AI (rule 7). Effects are modifiers with a source.
/// </summary>
public static class Crises
{
    // ---- what may be done -------------------------------------------------------------------

    /// <summary>Why the challenger may not make this demand today, or null.</summary>
    public static string? CheckDemand(WorldState world, int challenger, int target, Demand d, int day)
    {
        var cr = world.Crises;
        var def = cr.Definition;
        var dip = world.Diplomacy;
        if (def.MaxAsChallenger <= 0) return "no crises in the data";
        if (challenger == target || !world.Politics.Has(challenger) || !world.Politics.Has(target)) return "only between countries on the map";
        if (world.Wars.Between(challenger, target) is not null) return "at war with them";
        if (world.Wars.AtWar(challenger)) return "at war";
        if (cr.LedBy(challenger).Count >= def.MaxAsChallenger) return "already leads a crisis";
        if (cr.Against(target).Count() >= def.MaxAsTarget) return "the target is in too many crises";
        if (cr.Between(challenger, target) is not null) return "already in a crisis with them";
        if (day - cr.LastPair(challenger, target) < def.PairCooldown) return "a crisis with them ended too recently";
        if (day - cr.LastStart(challenger) < def.StartCooldown) return "started a crisis too recently";
        return CheckDemandKind(world, challenger, target, d);
    }

    /// <summary>Whether the demand itself can be made of the target: the policy, treaty, sanctions or claim exists.</summary>
    public static string? CheckDemandKind(WorldState world, int challenger, int target, Demand d)
    {
        var cr = world.Crises;
        var def = cr.Definition;
        var dip = world.Diplomacy;
        switch (d.Kind)
        {
            case DemandKind.Policy:
            {
                if (def.DemandPolicy(d.Policy) is not { } dp) return "not a policy others may demand";
                var p = world.Politics.Definition.Policies[d.Policy];
                if (d.Level < 0 || d.Level >= p.Levels.Count) return "no such level";
                int now = world.Politics.PolicyLevel(target, d.Policy);
                if (d.Level == now) return "already at that level";
                if (dp.Up ? d.Level < now : d.Level > now) return "the wrong way";
                break;
            }
            case DemandKind.Treaty:
                if (d.Third == challenger || d.Third < 0 || dip.TreatyBetween(TreatyKind.Security, target, d.Third) is null) return "no such treaty";
                break;
            case DemandKind.Sanction:
                if (!dip.Sanctions(target, challenger)) return "no sanctions to lift";
                break;
            default:
            {
                if ((uint)d.Claim >= (uint)cr.ClaimCount || cr.Status(d.Claim) != ClaimStatus.Active) return "no such claim";
                var c = cr.Claim(d.Claim);
                bool ok = d.Kind == DemandKind.Recognise ? c.Claimant == challenger && c.Against == target : c.Claimant == target && c.Against == challenger;
                if (!ok) return "no such claim";
                break;
            }
        }
        return null;
    }

    public static string? CheckEscalate(WorldState world, Crisis c, int country, int day)
    {
        if (country != c.Challenger) return "only the challenger";
        if (c.Stage == Stage.Ultimatum) return "already an ultimatum";
        if (day - c.StageDay < world.Crises.Definition.StageDays) return "too soon";
        return null;
    }

    public static string? CheckStrike(WorldState world, Crisis c, int country, int day)
    {
        if (country != c.Challenger) return "only the challenger";
        if (c.Stage != Stage.Ultimatum) return "no ultimatum yet";
        if (day < Deadline(world, c)) return "the ultimatum has not run out";
        return null;
    }

    public static string? CheckMobilise(Crisis c, int country)
    {
        if (country != c.Target) return "only the target; the challenger mobilises by escalating";
        if (c.TargetMobilised) return "already mobilised";
        if (c.Stage < Stage.Threat) return "not before an open threat";
        return null;
    }

    public static string? CheckRequest(WorldState world, Crisis c, int from, int guarantor)
    {
        var dip = world.Diplomacy;
        if (!c.Involves(from)) return "not a side";
        if (!dip.IsActor(guarantor) || c.SideOf(guarantor) >= 0) return "no such guarantor";
        if (c.Guarantees.Count(g => g.Side == from) >= 2) return "two guarantors already";
        if (world.Crises.RequestsFor(c.Id).Any(r => r.Guarantor == guarantor)) return "already asked";
        return null;
    }

    /// <summary>Day the ultimatum runs out.</summary>
    public static int Deadline(WorldState world, Crisis c) => c.StageDay + world.Crises.Definition.UltimatumDays;

    /// <summary>The demands <paramref name="me"/> could make of <paramref name="t"/>: claims, policies one level on, treaties, sanctions.</summary>
    public static List<Demand> DemandsOn(WorldState world, int me, int t)
    {
        var cr = world.Crises;
        var list = new List<Demand>();
        foreach (var c in cr.ActiveClaims)
        {
            if (c.Claimant == me && c.Against == t) list.Add(new Demand(DemandKind.Recognise, Claim: c.Index));
            if (c.Against == me && c.Claimant == t) list.Add(new Demand(DemandKind.Renounce, Claim: c.Index));
        }
        foreach (var dp in cr.Definition.Policies)
        {
            int to = world.Politics.PolicyLevel(t, dp.Policy) + (dp.Up ? 1 : -1);
            if (to >= 0 && to < world.Politics.Definition.Policies[dp.Policy].Levels.Count) list.Add(new Demand(DemandKind.Policy, dp.Policy, to));
        }
        foreach (var tr in world.Diplomacy.TreatiesOf(t))
            if (tr.Kind == TreatyKind.Security && tr.Other(t) != me) list.Add(new Demand(DemandKind.Treaty, Third: tr.Other(t)));
        if (world.Diplomacy.Sanctions(t, me)) list.Add(new Demand(DemandKind.Sanction));
        return list;
    }

    // ---- stakes and odds ---------------------------------------------------------------------

    /// <summary>How much giving in costs the target, 0..1.5: the weight of the demand.</summary>
    public static double Stake(WorldState world, Demand d)
    {
        var def = world.Crises.Definition;
        return d.Kind switch
        {
            DemandKind.Policy => def.PolicyStake,
            DemandKind.Treaty => def.TreatyStake,
            DemandKind.Sanction => def.SanctionStake,
            _ => def.ClaimStake(world.Crises.Claim(d.Claim)),
        };
    }

    /// <summary>The weight a side's own forces bring to a border clash.</summary>
    public static double Power(WorldState world, Crisis c, int side)
    {
        var def = world.Crises.Definition;
        double s = Military.Armies.Weight(world, side) * (c.Mobilised(side) ? def.MobilisationStrength : 1);
        if (world.Politics.HasElite(side, EliteKind.Army)) s *= 0.5 + 0.5 * world.Politics.EliteLoyalty(side, EliteKind.Army);
        if (side == c.Target) s *= def.Clash.Defender;
        else s *= world.Contacts.Reach(side, c.Target); // far from home (§6.16.6)
        return s;
    }

    /// <summary>What a guarantor brings: a share of its strength, less for a great power far away.</summary>
    public static double Help(WorldState world, int guarantor)
    {
        var dip = world.Diplomacy.Definition;
        var s = world.Crises.Definition.Clash;
        return Military.Armies.Weight(world, guarantor) * (dip.IsPower(guarantor) ? s.PowerShare : s.GuarantorShare);
    }

    /// <summary>The chance the challenger wins a clash today, with every guarantee honoured.</summary>
    public static double Odds(WorldState world, Crisis c)
    {
        double a = Power(world, c, c.Challenger), b = Power(world, c, c.Target);
        foreach (var g in c.Guarantees)
            if (g.Side == c.Challenger) a += Help(world, g.Guarantor);
            else b += Help(world, g.Guarantor);
        return a / Math.Max(1e-9, a + b);
    }

    /// <summary>
    /// The chance the challenger wins, as <paramref name="observer"/>'s leader believes it (§6.15):
    /// it misreads the other side's strength by its own measure, doubts guarantees by the
    /// guarantor's reputation, and expects some help from either side's security partners.
    /// </summary>
    public static double Odds(WorldState world, Crisis c, int observer)
    {
        if (!world.Politics.Has(observer)) return Odds(world, c);
        var leader = world.Politics.LeaderOf(observer)!;
        var cr = world.Crises;
        int mine = c.SideOf(observer);
        double Side(int side)
        {
            double s = Power(world, c, side) * (side == mine ? 1 : Misread(world, leader, side));
            foreach (var g in c.Guarantees)
                if (g.Side == side) s += Help(world, g.Guarantor) * (g.Guarantor == observer ? 1 : 0.5 + 0.5 * cr.Resolve(g.Guarantor));
            foreach (int p in Partners(world, side))
                if (c.SideOf(p) < 0) s += Help(world, p) * cr.Definition.Guarantee.TreatyExpect * cr.Resolve(p) * 0.5;
            return s;
        }
        double a = Side(c.Challenger), b = Side(c.Target);
        return a / Math.Max(1e-9, a + b);
    }

    /// <summary>Who a country may expect to stand by it unasked: its security partners, and the EU for a member.</summary>
    public static IEnumerable<int> Partners(WorldState world, int country)
    {
        var dip = world.Diplomacy;
        foreach (var t in dip.TreatiesOf(country))
            if (t.Kind == TreatyKind.Security) yield return t.Other(country);
        if (dip.Definition.Eu >= 0 && dip.Definition.EuMembers.Contains(country)) yield return dip.Definition.Eu;
    }

    /// <summary>
    /// How far a leader over- (above 1) or underrates a country's strength: fixed per leader and
    /// country, drawn from its perception seed, smaller for patient leaders (§6.12).
    /// </summary>
    public static double Misread(WorldState world, Leader leader, int country)
    {
        var rng = new Rng(Rng.Mix(leader.Perception, Rng.HashName("strength:" + world.Map.Countries[country].Tag)));
        double noise = world.Crises.Definition.BeliefNoise * (1.25 - 0.5 * leader.Traits.Patience) / 1.25;
        return Math.Max(0.2, 1 + (2 * rng.NextFloat() - 1) * noise);
    }

    // ---- what happens ------------------------------------------------------------------------

    public static string Tag(WorldState world, int c) => world.Map.Countries[c].Tag;

    private static string Name(WorldState world, int c) => world.Map.Countries[c].DisplayName;

    /// <summary>"policy:key:level", "treaty:TAG", "sanction", "recognise:claim" or "renounce:claim": for news.</summary>
    public static string DemandKey(WorldState world, Demand d) => d.Kind switch
    {
        DemandKind.Policy => $"policy:{world.Politics.Definition.Policies[d.Policy].Key}:{d.Level.ToString(CultureInfo.InvariantCulture)}",
        DemandKind.Treaty => $"treaty:{Tag(world, d.Third)}",
        DemandKind.Sanction => "sanction",
        DemandKind.Recognise => $"recognise:{world.Crises.Claim(d.Claim).Key}",
        _ => $"renounce:{world.Crises.Claim(d.Claim).Key}",
    };

    /// <summary>
    /// The target does what was demanded. What it changes under pressure is a promise too, and
    /// holds for years: longer if it was made in a peace treaty.
    /// </summary>
    internal static void Fulfil(WorldState world, Crisis c, int day, bool peace = false)
    {
        int until = day + (peace ? world.Crises.Definition.CommitmentPeaceDays : world.Crises.Definition.CommitmentDays);
        var d = c.Demand;
        var dip = world.Diplomacy;
        switch (d.Kind)
        {
            case DemandKind.Policy:
            {
                var p = world.Politics.Definition.Policies[d.Policy];
                Commands.PolicyChanges.Enact(world, c.Target, p, d.Level, day, Motive.Pressure, double.NaN, $"{p.Key}:{d.Level}", post: false);
                world.Politics.LockPolicy(c.Target, d.Policy, until);
                break;
            }
            case DemandKind.Treaty:
                if (dip.TreatyBetween(TreatyKind.Security, c.Target, d.Third) is { } tr)
                {
                    var plan = Foreign.Plan(world, c.Target, new Move(MoveKind.Leave, -1, Id: tr.Id), day);
                    if (plan.Rejected is null) Foreign.Apply(world, plan);
                    dip.RemoveTreaty(tr);
                    world.Events.Add(new WorldEvent(day, c.Target, EventKind.TreatyBroken, $"security:{Tag(world, d.Third)}", Motive.Pressure));
                }
                world.Crises.AddPledge(c.Target, new Pledge(DemandKind.Treaty, d.Third, c.Challenger, until));
                break;
            case DemandKind.Sanction:
                if (dip.Sanctions(c.Target, c.Challenger))
                {
                    var plan = Foreign.Plan(world, c.Target, new Move(MoveKind.LiftSanction, c.Challenger), day);
                    if (plan.Rejected is null) Foreign.Apply(world, plan);
                    dip.SetSanction(c.Target, c.Challenger, false);
                    world.Events.Add(new WorldEvent(day, c.Target, EventKind.SanctionLifted, Tag(world, c.Challenger), Motive.Pressure));
                }
                world.Crises.AddPledge(c.Target, new Pledge(DemandKind.Sanction, c.Challenger, c.Challenger, until));
                break;
            case DemandKind.Recognise:
                if (Claims.LandOf(world, d) is > 0 and var land) Claims.HandOver(world, land, c.Target, c.Challenger, day);
                world.Crises.SetStatus(d.Claim, ClaimStatus.Recognised);
                break;
            default:
                world.Crises.SetStatus(d.Claim, ClaimStatus.Renounced);
                break;
        }
    }

    /// <summary>The crisis ends; the requests about it lapse.</summary>
    internal static void End(WorldState world, Crisis c, int day)
    {
        foreach (var r in world.Crises.RequestsFor(c.Id).ToList()) world.Crises.RemoveRequest(r);
        world.Crises.Remove(c, day);
    }

    internal static void Start(WorldState world, int challenger, int target, Demand d, int day, Motive motive)
    {
        world.Crises.Add(challenger, target, d, day);
        var plan = new ForeignPlan();
        string label = $"Talep: {Name(world, challenger)}";
        Foreign.Rel(plan, target, challenger, RelationStat.Opinion, -1, $"crisis-start:{challenger}>{target}:{day}", label, -0.05, day, 365, 0);
        Foreign.React(world, plan, challenger, target, world.Crises.Definition.CoercionOpinion, $"crisis-start:{challenger}>{target}:{day}",
            $"Baskı: {Name(world, challenger)}", day);
        Foreign.Apply(world, plan);
        world.Events.Add(new WorldEvent(day, challenger, EventKind.CrisisStarted, $"{Tag(world, target)}:{DemandKey(world, d)}", motive));
    }

    internal static void Escalate(WorldState world, Crisis c, int day, Motive motive)
    {
        var def = world.Crises.Definition;
        var next = c with { Stage = c.Stage + 1, StageDay = day };
        world.Crises.Replace(next);
        var stage = def.Stages[(int)next.Stage];
        string src = $"crisis:{c.Id}:{stage.Key}";
        var plan = new ForeignPlan();
        if (stage.Rally > 0 && world.Society.Has(c.Challenger))
            plan.People.Add((c.Challenger, new Modifier(src, $"{Name(world, c.Target)} ile kriz: {stage.NameTr}", Stat.Approval, stage.Rally,
                Modifier.NoLean, -1, CellSelector.All, day, 120, 0)));
        if (next.Stage == Stage.Mobilised)
            Foreign.Elites(world, plan, c.Challenger, src, $"Askerî yığınak: {Name(world, c.Target)}", def.MobilisationArmy, day, 180, 0, EliteKind.Army);
        string label = $"Tehdit: {Name(world, c.Challenger)}";
        Foreign.Rel(plan, c.Target, c.Challenger, RelationStat.Opinion, -1, src, label, -0.05, day, 365, 0);
        Foreign.Rel(plan, c.Target, c.Challenger, RelationStat.Public, -1, src, label, -0.05, day, 365, 0);
        Foreign.React(world, plan, c.Challenger, c.Target, def.CoercionOpinion, src, $"Baskı: {Name(world, c.Challenger)}", day);
        Foreign.Apply(world, plan);
        world.Events.Add(new WorldEvent(day, c.Challenger, EventKind.CrisisEscalated, $"{Tag(world, c.Target)}:{stage.Key}", motive));
    }

    internal static void Mobilise(WorldState world, Crisis c, int day, Motive motive)
    {
        var def = world.Crises.Definition;
        world.Crises.Replace(c with { TargetMobilised = true });
        var plan = new ForeignPlan();
        string src = $"crisis:{c.Id}:mobilised";
        Foreign.Elites(world, plan, c.Target, src, $"Askerî yığınak: {Name(world, c.Challenger)}", def.MobilisationArmy, day, 180, 0, EliteKind.Army);
        if (world.Society.Has(c.Target))
            plan.People.Add((c.Target, new Modifier(src, $"{Name(world, c.Challenger)} tehdidine karşı yığınak", Stat.Approval, 0.01,
                Modifier.NoLean, -1, CellSelector.All, day, 120, 0)));
        Foreign.Apply(world, plan);
        world.Events.Add(new WorldEvent(day, c.Target, EventKind.CrisisMobilised, Tag(world, c.Challenger), motive));
    }

    /// <summary>The target gives in: it does what was demanded and pays for it at home.</summary>
    internal static void Concede(WorldState world, Crisis c, int day, Motive motive)
    {
        var def = world.Crises.Definition;
        double stake = Stake(world, c.Demand), giving = Claims.GivingFactor(world, c.Demand); // read before the land moves
        Fulfil(world, c, day);
        var plan = new ForeignPlan();
        string src = $"crisis:{c.Id}:conceded";
        if (world.Society.Has(c.Target))
            plan.People.Add((c.Target, new Modifier(src, $"{Name(world, c.Challenger)} talebine boyun eğildi", Stat.Approval, def.ConcedeApproval * stake * giving,
                Modifier.NoLean, -1, CellSelector.All, day, 730, 0.3)));
        if (world.Society.Has(c.Challenger))
            plan.People.Add((c.Challenger, new Modifier(src, $"{Name(world, c.Target)} talebimizi kabul etti", Stat.Approval, def.ConcedeWinnerApproval * stake,
                Modifier.NoLean, -1, CellSelector.All, day, 365, 0)));
        Foreign.Rel(plan, c.Target, c.Challenger, RelationStat.Opinion, -1, src, $"Baskıyla talep: {Name(world, c.Challenger)}", def.ConcedeOpinion, day, 1095, 0.5);
        Foreign.Apply(world, plan);
        world.Crises.ChangeResolve(c.Target, def.ResolveConceded);
        End(world, c, day);
        world.Events.Add(new WorldEvent(day, c.Target, EventKind.CrisisConceded, $"{Tag(world, c.Challenger)}:{DemandKey(world, c.Demand)}", motive));
    }

    /// <summary>The challenger backs down: the higher it had climbed, the more it costs it at home and in reputation.</summary>
    internal static void BackDown(WorldState world, Crisis c, int day, Motive motive)
    {
        var def = world.Crises.Definition;
        var stage = def.Stages[(int)c.Stage];
        if (stage.BackDownApproval < 0 && world.Society.Has(c.Challenger))
            world.Modifiers.Add(c.Challenger, new Modifier($"crisis:{c.Id}:backed", $"{Name(world, c.Target)} karşısında geri adım", Stat.Approval,
                stage.BackDownApproval, Modifier.NoLean, -1, CellSelector.All, day, 365, 0));
        world.Crises.ChangeResolve(c.Challenger, stage.BackDownResolve);
        End(world, c, day);
        world.Events.Add(new WorldEvent(day, c.Challenger, EventKind.CrisisBackedDown, $"{Tag(world, c.Target)}:{stage.Key}", motive));
    }

    /// <summary>
    /// The challenger strikes after the ultimatum ran out: a border clash, decided by the odds.
    /// If the challenger wins, the target must do what was demanded. Both pay in growth and blood;
    /// the loser's army turns on its leader; guarantors who stood by either side are counted in.
    /// </summary>
    /// <returns>True if the challenger won.</returns>
    internal static bool Clash(WorldState world, Crisis c, int day, Rng rng, Motive motive)
    {
        var cr = world.Crises;
        var def = cr.Definition;
        var s = def.Clash;
        bool won = rng.NextFloat() < Odds(world, c);
        int winner = won ? c.Challenger : c.Target, loser = won ? c.Target : c.Challenger;
        string src = $"clash:{c.Id}";
        var plan = new ForeignPlan();
        string vs(int x) => Name(world, c.Other(x));
        foreach (var (side, win) in new[] { (winner, true), (loser, false) })
        {
            if (world.Society.Has(side))
                plan.People.Add((side, new Modifier(src, win ? $"{vs(side)} ile çatışma: zafer" : $"{vs(side)} ile çatışma: yenilgi", Stat.Approval,
                    win ? s.WinnerApproval : s.LoserApproval, Modifier.NoLean, -1, CellSelector.All, day, win ? 365 : 730, win ? 0 : 0.2)));
            if (world.Society.Has(side))
                plan.People.Add((side, new Modifier($"{src}:dead", $"{vs(side)} ile çatışmada kayıplar", Stat.Approval, s.Casualties,
                    Modifier.NoLean, -1, CellSelector.All, day, 365, 0)));
            Foreign.Elites(world, plan, side, src, win ? $"Çatışmada zafer: {vs(side)}" : $"Çatışmada yenilgi: {vs(side)}",
                win ? s.ArmyWinner : s.ArmyLoser, day, 730, win ? 0 : 0.3, EliteKind.Army);
            int other = c.Other(side);
            string label = $"Çatışma: {Name(world, other)}";
            Foreign.Rel(plan, side, other, RelationStat.Opinion, -1, src, label, s.Opinion, day, 1825, 1.0 / 3);
            Foreign.Rel(plan, side, other, RelationStat.Trust, -1, src, label, s.Trust, day, 1825, 1.0 / 3);
            Foreign.Rel(plan, side, other, RelationStat.Public, -1, src, label, s.Public, day, 1825, 1.0 / 3);
            if (!world.Diplomacy.Definition.IsBloc(side))
                cr.AddShock(side, s.Growth + (win ? 0 : s.LoserGrowth), day + 365);
            cr.ChangeResolve(side, def.ResolveFought);
        }
        foreach (var g in c.Guarantees)
        {
            int against = c.Other(g.Side);
            Foreign.Rel(plan, against, g.Guarantor, RelationStat.Opinion, -1, src, $"Karşı tarafı destekledi: {Name(world, g.Guarantor)}",
                s.GuarantorOpinion, day, 1825, 1.0 / 3);
            Foreign.Approval(world, plan, g.Guarantor, g.Side, 0.03, src, $"{Name(world, g.Side)} yanında çatışmaya girildi", day, 365, 0);
            if (world.Politics.Has(g.Guarantor)) cr.AddShock(g.Guarantor, 0.3 * s.Growth, day + 365);
            cr.ChangeResolve(g.Guarantor, def.ResolveFought / 3);
        }
        // the rest of the world judges who struck first by how it sees the one struck
        Foreign.React(world, plan, c.Challenger, c.Target, -0.15, src, $"Saldırı: {Name(world, c.Challenger)}", day);
        Foreign.Apply(world, plan);
        if (won && Claims.LandOf(world, c.Demand) == 0) Fulfil(world, c, day); // a skirmish takes no land
        End(world, c, day);
        world.Events.Add(new WorldEvent(day, c.Challenger, EventKind.Clash, $"{Tag(world, c.Target)}:{(won ? "won" : "lost")}", motive));
        return won;
    }

    internal static void Ask(WorldState world, Crisis c, int from, int guarantor, int day)
        => world.Crises.AddRequest(c.Id, from, guarantor, day);

    internal static void Answer(WorldState world, GuaranteeRequest r, bool yes, int day, Motive motive)
    {
        var cr = world.Crises;
        var g = cr.Definition.Guarantee;
        cr.RemoveRequest(r);
        var c = cr.Find(r.Crisis);
        if (c is null) return;
        var plan = new ForeignPlan();
        string src = $"guarantee:{c.Id}:{r.Guarantor}";
        if (yes)
        {
            cr.Replace(c with { Guarantees = [.. c.Guarantees, new Guarantee(r.Guarantor, r.From, day)] });
            Foreign.Rel(plan, r.From, r.Guarantor, RelationStat.Opinion, -1, src, $"Krizde destek: {Name(world, r.Guarantor)}", g.GivenOpinion, day, 730, 0.3);
            Foreign.Rel(plan, c.Other(r.From), r.Guarantor, RelationStat.Opinion, -1, src, $"Karşı tarafa destek: {Name(world, r.Guarantor)}", g.OpposingOpinion, day, 730, 0.3);
            Foreign.Approval(world, plan, r.Guarantor, r.From, 0.02, src, $"{Name(world, r.From)} için güvence", day, 365, 0);
            world.Events.Add(new WorldEvent(day, r.Guarantor, EventKind.GuaranteeGiven, $"{Tag(world, r.From)}:{Tag(world, c.Other(r.From))}", motive));
        }
        else
        {
            if (world.Diplomacy.TreatyBetween(TreatyKind.Security, r.From, r.Guarantor) is not null)
                Foreign.Rel(plan, r.From, r.Guarantor, RelationStat.Trust, -1, src, $"Krizde yalnız bıraktı: {Name(world, r.Guarantor)}", g.RefusedTreaty, day, 1095, 0.3);
            world.Events.Add(new WorldEvent(day, r.Guarantor, EventKind.GuaranteeRefused, Tag(world, r.From), motive));
        }
        Foreign.Apply(world, plan);
    }

    /// <summary>A guarantor goes back on its word: the side it left and everyone else trust it less.</summary>
    internal static void Withdraw(WorldState world, Crisis c, int guarantor, int day, Motive motive)
    {
        var cr = world.Crises;
        var g = cr.Definition.Guarantee;
        var given = c.Guarantees.First(x => x.Guarantor == guarantor);
        cr.Replace(c with { Guarantees = c.Guarantees.Where(x => x.Guarantor != guarantor).ToArray() });
        var plan = new ForeignPlan();
        string src = $"guarantee-broken:{c.Id}:{guarantor}";
        string label = $"Güvenceden döndü: {Name(world, guarantor)}";
        plan.RemoveRelations.Add((given.Side, $"guarantee:{c.Id}:{guarantor}"));
        Foreign.Rel(plan, given.Side, guarantor, RelationStat.Trust, -1, src, label, g.BrokenTrust, day, 1825, 0.3);
        foreach (int x in world.Diplomacy.Definition.Actors)
            if (x != guarantor && x != given.Side)
                Foreign.Rel(plan, x, guarantor, RelationStat.Trust, -1, src, label, g.BrokenOthers, day, 1095, 0);
        Foreign.Apply(world, plan);
        cr.ChangeResolve(guarantor, g.BrokenResolve);
        world.Events.Add(new WorldEvent(day, guarantor, EventKind.GuaranteeBroken, Tag(world, given.Side), motive));
    }
}
