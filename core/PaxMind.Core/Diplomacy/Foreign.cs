using PaxMind.Core.Conflict;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Diplomacy;

/// <summary>One diplomatic step (§6.14).</summary>
public enum MoveKind
{
    Support,
    Condemn,
    /// <summary>Recall the ambassador: a sharper protest.</summary>
    Recall,
    /// <summary>Set yearly aid to an amount (0 stops it).</summary>
    Aid,
    Sanction,
    LiftSanction,
    ProposeTrade,
    ProposeSecurity,
    /// <summary>Accept an offer; <see cref="Move.Id"/> names it.</summary>
    Accept,
    Decline,
    /// <summary>Leave a treaty; <see cref="Move.Id"/> names it.</summary>
    Leave,
}

/// <param name="Amount">For <see cref="MoveKind.Aid"/>: billion US$ a year.</param>
/// <param name="Id">For answers and leaving: the offer or treaty.</param>
public sealed record Move(MoveKind Kind, int Target, double Amount = 0, int Id = -1);

/// <summary>
/// Everything a move would change, worked out before it is made: the command applies it, a
/// leader weighs it (§6.8). People, elites and governments react through modifiers with a
/// source, so the interface can say why.
/// </summary>
public sealed class ForeignPlan
{
    /// <summary>Why the move is not allowed, or null.</summary>
    public string? Rejected { get; internal set; }

    /// <summary>An EU member that blocks the move, or -1 (§6.14).</summary>
    public int EuBlocker { get; internal set; } = -1;

    public List<(int Holder, RelationModifier Mod)> Relations { get; } = [];
    public List<(int Holder, string Source)> RemoveRelations { get; } = [];
    public List<(int Country, Modifier Mod)> People { get; } = [];
    public List<(int Country, string Source)> RemovePeople { get; } = [];

    /// <summary>Change of the issuer's yearly cost (% of GDP) and growth (points).</summary>
    public double Cost { get; internal set; }

    public double Growth { get; internal set; }

    /// <summary>For an offer: the effects are those of the treaty if it is accepted; nothing happens now.</summary>
    public bool Hypothetical { get; internal set; }

    /// <summary>The issuer's people's modifiers after the move.</summary>
    public List<Modifier> PeopleOf(WorldState world, int country)
    {
        var removed = RemovePeople.Where(r => r.Country == country).Select(r => r.Source).ToHashSet();
        var list = world.Modifiers.Of(country).Where(m => !removed.Contains(m.Source)).ToList();
        list.AddRange(People.Where(p => p.Country == country).Select(p => p.Mod));
        return list;
    }
}

/// <summary>The rules of diplomacy: what each move does (§6.14). The same for the player, AI leaders and great powers.</summary>
public static class Foreign
{
    /// <summary>Most a map country may give in aid a year, share of its GDP.</summary>
    public const double MaxAidShare = 0.02;

    /// <summary>Largest change of opinion aid buys from its recipient, and its approach per share of the recipient's GDP.</summary>
    public const double AidOpinionMax = 0.35, AidOpinionPerShare = 20;

    public static string Name(WorldState world, int country) => world.Map.Countries[country].DisplayName;

    /// <summary>Works out a move of <paramref name="issuer"/> today.</summary>
    public static ForeignPlan Plan(WorldState world, int issuer, Move move, int day)
    {
        var plan = new ForeignPlan();
        var dip = world.Diplomacy;
        var def = dip.Definition;
        int t = move.Target;
        if (!def.IsActor(issuer)) return Reject(plan, "the issuer has no foreign policy");
        if (move.Kind is MoveKind.Accept or MoveKind.Decline)
        {
            var p = dip.FindProposal(move.Id);
            if (p is null || p.To != issuer) return Reject(plan, "no such offer");
            t = p.From;
        }
        else if (move.Kind == MoveKind.Leave)
        {
            var tr = dip.FindTreaty(move.Id);
            if (tr is null || !tr.Has(issuer)) return Reject(plan, "no such treaty");
            t = tr.Other(issuer);
        }
        if (!def.IsActor(t) || t == issuer) return Reject(plan, "no such partner");
        string them = Name(world, t), us = Name(world, issuer);

        switch (move.Kind)
        {
            case MoveKind.Support:
            case MoveKind.Condemn:
            case MoveKind.Recall:
            {
                if (!dip.CanStatement(issuer, t, day)) return Reject(plan, "spoke about them too recently");
                double s = move.Kind == MoveKind.Support ? 1 : -1, k = move.Kind == MoveKind.Recall ? 1.6 : 1;
                string label = move.Kind switch
                {
                    MoveKind.Support => $"Destek açıklaması: {us}",
                    MoveKind.Condemn => $"Kınama: {us}",
                    _ => $"Büyükelçi geri çağrıldı: {us}",
                };
                string src = $"statement:{issuer}>{t}:{day}";
                // words fade entirely: only deeds (aid, sanctions, treaties) leave a lasting mark
                Rel(plan, t, issuer, RelationStat.Opinion, -1, src, label, s * 0.08 * k, day, (int)(365 * k), 0);
                Rel(plan, t, issuer, RelationStat.Public, -1, src, label, s * 0.05 * k, day, (int)(365 * k), 0);
                if (move.Kind == MoveKind.Recall) Rel(plan, t, issuer, RelationStat.Trust, -1, src, label, -0.05, day, 730, 0);
                React(world, plan, issuer, t, s * 0.05 * k, src, label, day);
                Approval(world, plan, issuer, t, s * 0.03 * k, src, move.Kind switch
                {
                    MoveKind.Support => $"{them} için destek açıklaması",
                    MoveKind.Condemn => $"{them} kınandı",
                    _ => $"{them} büyükelçisi geri çağrıldı",
                }, day, (int)(120 * k), 0);
                break;
            }
            case MoveKind.Aid:
            {
                double now = dip.Aid(issuer, t), amount = move.Amount, start = dip.StartAid(issuer, t);
                if (amount < 0 || double.IsNaN(amount)) return Reject(plan, "no such amount");
                if (Math.Abs(amount - now) < 1e-9) return Reject(plan, "already at that amount");
                if (dip.Sanctions(issuer, t)) return Reject(plan, "sanctions them");
                if (!dip.CanChangeAid(issuer, t, day)) return Reject(plan, "changed too recently");
                if (def.Power(issuer) is { } power)
                {
                    if (dip.AidGiven(issuer) - now + amount > power.Budget + 1e-9) return Reject(plan, "over the aid budget");
                }
                else if (amount > MaxAidShare * dip.Gdp(issuer)) return Reject(plan, "more than the country can give");
                string src = $"aid:{issuer}>{t}";
                double opinion = AidOpinion(dip, t, amount) - AidOpinion(dip, t, start);
                plan.RemoveRelations.Add((t, src));
                if (opinion != 0)
                {
                    Rel(plan, t, issuer, RelationStat.Opinion, -1, src, $"Yardım: {us}", opinion, day, 0, 1);
                    Rel(plan, t, issuer, RelationStat.Public, -1, src, $"Yardım: {us}", 0.5 * opinion, day, 0, 1);
                }
                if (amount < now)
                    Rel(plan, t, issuer, RelationStat.Opinion, -1, $"aid-cut:{issuer}>{t}:{day}",
                        amount == 0 ? $"Yardım kesildi: {us}" : $"Yardım azaltıldı: {us}", amount == 0 ? -0.1 : -0.05, day, 365, 0);
                // a great power's money keeps the army and business on side (§6.14)
                plan.RemovePeople.Add((t, src));
                double loyalty = AidLoyalty(dip, t, amount) - AidLoyalty(dip, t, start);
                if (loyalty != 0) Elites(world, plan, t, src, $"Yardım: {us}", loyalty, day, 0, 1, EliteKind.Army, EliteKind.Business);
                double sign = Math.Sign(amount - now);
                Approval(world, plan, issuer, t, sign * 0.02, $"{src}:{day}", amount > now ? $"{them} için yardım" : $"{them} için yardım kesintisi", day, 180, 0);
                React(world, plan, issuer, t, sign * 0.05, $"{src}:{day}", $"Yardım: {us}", day);
                if (!def.IsBloc(issuer)) plan.Cost = (amount - now) / dip.Gdp(issuer) * 100;
                break;
            }
            case MoveKind.Sanction:
            case MoveKind.LiftSanction:
            {
                bool on = move.Kind == MoveKind.Sanction;
                if (dip.Sanctions(issuer, t) == on) return Reject(plan, on ? "already sanctions them" : "no sanctions to lift");
                if (on && dip.Aid(issuer, t) > 0) return Reject(plan, "gives them aid");
                if (on && world.Crises.Bound(issuer, DemandKind.Sanction, t) is not null) return Reject(plan, "gave its word");
                if (on && EuCheck(world, plan, issuer, t, against: true)) return plan;
                bool start = dip.StartSanctions(issuer, t);
                string src = $"sanction:{issuer}>{t}";
                double opinion = (on ? -0.4 : 0) - (start ? -0.4 : 0);
                plan.RemoveRelations.Add((t, src));
                plan.RemovePeople.Add((t, src));
                if (opinion != 0)
                {
                    // the anger over new sanctions settles in ten years and is then slowly forgotten (§6.19): without
                    // this two countries that sanction each other could never make up
                    var (fade, lasting) = on ? (3650, 0.5) : (0, 1.0);
                    Rel(plan, t, issuer, RelationStat.Opinion, -1, src, $"Yaptırım: {us}", opinion, day, fade, lasting);
                    Rel(plan, t, issuer, RelationStat.Public, -1, src, $"Yaptırım: {us}", 0.75 * opinion, day, fade, lasting);
                    Elites(world, plan, t, src, $"Yaptırım: {us}", opinion * 0.075, day, 0, 1, EliteKind.Business);
                }
                if (on && world.Society.Has(t))
                    plan.People.Add((t, new Modifier($"rally:{issuer}>{t}:{day}", $"{us} yaptırımına tepki", Stat.Approval, 0.03,
                        NoLean, -1, CellSelector.All, day, 180, 0)));
                if (!on) Rel(plan, t, issuer, RelationStat.Opinion, -1, $"{src}:{day}", $"Yaptırım kaldırıldı: {us}", 0.1, day, 365, 0);
                Approval(world, plan, issuer, t, on ? -0.04 : 0.02, $"{src}:{day}", on ? $"{them} için yaptırım" : $"{them} için yaptırım kaldırıldı", day, 180, 0);
                React(world, plan, issuer, t, on ? -0.12 : 0.05, $"{src}:{day}", on ? $"Yaptırım: {us}" : $"Yaptırım kaldırıldı: {us}", day);
                if (!def.IsBloc(issuer)) plan.Growth = (on ? -1 : 1) * DiplomacyTable.SanctionSelfGrowth * dip.Weight(issuer, t);
                break;
            }
            case MoveKind.ProposeTrade:
            case MoveKind.ProposeSecurity:
            {
                var kind = move.Kind == MoveKind.ProposeTrade ? TreatyKind.Trade : TreatyKind.Security;
                if (dip.TreatyBetween(kind, issuer, t) is not null) return Reject(plan, "already have that treaty");
                if (dip.ProposalsTo(t).Any(p => p.From == issuer && p.Kind == kind) || dip.ProposalsTo(issuer).Any(p => p.From == t && p.Kind == kind))
                    return Reject(plan, "an offer is waiting");
                if (dip.Sanctions(issuer, t) || dip.Sanctions(t, issuer)) return Reject(plan, "sanctions between them");
                if (dip.RecentlyRefused(issuer, t, day)) return Reject(plan, "refused too recently");
                if (!dip.CanOffer(issuer, day)) return Reject(plan, "made an offer too recently");
                // the single market and the EU's defence clause already bind its members (§6.14)
                if (def.InEu(issuer) && def.InEu(t)) return Reject(plan, "already bound in the EU");
                if (kind == TreatyKind.Security && Promised(world, issuer, t)) return Reject(plan, "gave its word");
                if (EuCheck(world, plan, issuer, t)) return plan;
                Signed(world, plan, kind, issuer, t, -1, day);
                plan.Hypothetical = true;
                break;
            }
            case MoveKind.Accept:
            {
                var p = dip.FindProposal(move.Id)!;
                if (p.Kind == TreatyKind.Security && Promised(world, issuer, t)) return Reject(plan, "gave its word");
                if (EuCheck(world, plan, issuer, t)) return plan;
                Signed(world, plan, p.Kind, t, issuer, p.Id, day);
                break;
            }
            case MoveKind.Decline:
                Rel(plan, t, issuer, RelationStat.Opinion, -1, $"refused:{issuer}>{t}:{day}", $"Teklif reddedildi: {us}", -0.05, day, 180, 0);
                break;
            case MoveKind.Leave:
            {
                var tr = dip.FindTreaty(move.Id)!;
                bool security = tr.Kind == TreatyKind.Security;
                string src = $"treaty:{tr.Id}";
                foreach (int side in (int[])[issuer, t])
                {
                    plan.RemoveRelations.Add((side, src));
                    plan.RemovePeople.Add((side, src));
                }
                string label = $"Antlaşmayı bozdu: {us}";
                Rel(plan, t, issuer, RelationStat.Opinion, -1, $"left:{tr.Id}", label, -0.3, day, 730, 0.3);
                Rel(plan, t, issuer, RelationStat.Trust, -1, $"left:{tr.Id}", label, -0.2, day, 1095, 0.3);
                foreach (int c in def.Actors)
                    if (c != issuer && c != t)
                        Rel(plan, c, issuer, RelationStat.Trust, -1, $"left:{tr.Id}", label, security ? -0.08 : -0.04, day, 1825, 0.3);
                if (security)
                    foreach (var (side, partner) in new[] { (issuer, t), (t, issuer) })
                        if (def.IsPower(partner))
                            Elites(world, plan, side, $"left:{tr.Id}", $"{Name(world, partner)} ile güvenlik anlaşması sona erdi", -0.03, day, 730, 0.5, EliteKind.Army);
                Approval(world, plan, issuer, t, security ? -0.04 : -0.02, $"left:{tr.Id}", $"{them} ile antlaşma bozuldu", day, 365, 0);
                if (tr.Kind == TreatyKind.Trade && !def.IsBloc(issuer)) plan.Growth = -DiplomacyTable.TradeGrowth * dip.Weight(issuer, t);
                break;
            }
        }
        return plan;
    }

    /// <summary>True if either side promised a third country, under pressure, to make no security treaty with the other (§6.15).</summary>
    private static bool Promised(WorldState world, int a, int b)
        => world.Crises.Bound(a, DemandKind.Treaty, b) is not null || world.Crises.Bound(b, DemandKind.Treaty, a) is not null;

    /// <summary>The least a government must think of its partner, the treaty itself aside, to renew it.</summary>
    public const double RenewTrade = 0, RenewSecurity = 0.2;

    /// <summary>True if a government would renew a treaty that ran out today.</summary>
    public static bool Renews(WorldState world, Treaty t, int side)
        => world.Diplomacy.OpinionWithout(side, t.Other(side), $"treaty:{t.Id}") >= (t.Kind == TreatyKind.Security ? RenewSecurity : RenewTrade);

    /// <summary>
    /// A treaty has run its term (§6.19). If both governments still think well enough of each other it goes
    /// on for another; if not it simply ends, and nobody broke a word.
    /// </summary>
    internal static void Renew(WorldState world, int id)
    {
        var dip = world.Diplomacy;
        if (dip.FindTreaty(id) is not { } t) return;
        int unwilling = !Renews(world, t, t.A) ? t.A : !Renews(world, t, t.B) ? t.B : -1;
        if (unwilling < 0) return;
        foreach (int side in (int[])[t.A, t.B])
        {
            dip.RemoveSource(side, $"treaty:{id}");
            world.Modifiers.RemoveSource(side, $"treaty:{id}");
        }
        dip.RemoveTreaty(t);
        string kind = t.Kind == TreatyKind.Security ? "security" : "trade";
        world.Events.Add(new WorldEvent(world.Day, unwilling, EventKind.TreatyLapsed, $"{kind}:{world.Map.Countries[t.Other(unwilling)].Tag}", Motive.Standing));
    }

    /// <summary>What a treaty between <paramref name="a"/> (who offered it) and <paramref name="b"/> brings.</summary>
    private static void Signed(WorldState world, ForeignPlan plan, TreatyKind kind, int a, int b, int id, int day)
    {
        var dip = world.Diplomacy;
        bool security = kind == TreatyKind.Security;
        string src = $"treaty:{id}";
        string what = security ? "Güvenlik anlaşması" : "Ticaret anlaşması";
        foreach (var (side, partner) in new[] { (a, b), (b, a) })
        {
            string label = $"{what}: {Name(world, partner)}";
            Rel(plan, side, partner, RelationStat.Opinion, -1, src, label, security ? 0.15 : 0.1, day, 0, 1);
            // trust grows if the treaty holds for a year
            Rel(plan, side, partner, RelationStat.Trust, -1, src, label, 0.1, day + 365, 0, 1);
            Approval(world, plan, side, partner, security ? 0.04 : 0.02, src, $"{Name(world, partner)} ile {what.ToLowerInvariant()}", day, 365, 0.3);
            React(world, plan, side, partner, security ? 0.12 : 0.04, $"treaty-react:{id}:{side}", label, day);
            if (security && dip.Definition.IsPower(partner))
                Elites(world, plan, side, src, label, 0.03, day, 0, 1, EliteKind.Army);
        }
        // the issuer's growth: the one who offers (a) when weighing an offer, the one who accepts (b) otherwise
        int me = id < 0 ? a : b;
        if (kind == TreatyKind.Trade && !dip.Definition.IsBloc(me)) plan.Growth = DiplomacyTable.TradeGrowth * dip.Weight(me, me == a ? b : a);
    }

    /// <summary>True (and the plan rejected) when the EU acts on a country an EU member's government cannot stand (§6.14).</summary>
    /// <summary>
    /// The EU acts only by unanimity (§6.14): a member that sees the other side badly blocks a
    /// treaty with it; one that sees it well (as badly, mirrored) blocks sanctions against it.
    /// </summary>
    private static bool EuCheck(WorldState world, ForeignPlan plan, int issuer, int about, bool against = false)
    {
        var def = world.Diplomacy.Definition;
        if (issuer != def.Eu || def.Eu < 0) return false;
        foreach (int m in def.EuMembers.Order())
            if (m != about && (against ? world.Diplomacy.Opinion(m, about) > -def.EuVetoBelow : world.Diplomacy.Opinion(m, about) < def.EuVetoBelow))
            {
                plan.EuBlocker = m;
                plan.Rejected = $"blocked in the EU by {world.Map.Countries[m].Tag}";
                return true;
            }
        return false;
    }

    /// <summary>Applies a plan's effects (not those of an offer, which wait for the answer).</summary>
    internal static void Apply(WorldState world, ForeignPlan plan)
    {
        var dip = world.Diplomacy;
        foreach (var (holder, source) in plan.RemoveRelations) dip.RemoveSource(holder, source);
        foreach (var (holder, m) in plan.Relations) dip.Add(holder, m);
        foreach (var (c, source) in plan.RemovePeople) world.Modifiers.RemoveSource(c, source);
        foreach (var (c, m) in plan.People) world.Modifiers.Add(c, m);
    }

    public static double AidOpinion(DiplomacyTable dip, int to, double amount)
        => amount > 0 ? Math.Min(AidOpinionMax, 0.05 + AidOpinionPerShare * amount / dip.Gdp(to)) : 0;

    public static double AidLoyalty(DiplomacyTable dip, int to, double amount) => Math.Min(0.04, 1.5 * amount / dip.Gdp(to));

    private static ForeignPlan Reject(ForeignPlan plan, string reason)
    {
        plan.Rejected = reason;
        return plan;
    }

    internal static void Rel(ForeignPlan plan, int holder, int target, RelationStat stat, int group, string source, string label,
        double value, int day, int fade, double lasting)
    {
        if (Math.Abs(value) < 1e-6) return;
        plan.Relations.Add((holder, new RelationModifier(target, stat, group, source, label, value, day, fade, lasting)));
    }

    /// <summary>
    /// Everyone else sees the move through how they see its target: a friend of the target
    /// warms to who backs it and cools on who hits it, the more the more it cares (§6.14).
    /// </summary>
    internal static void React(WorldState world, ForeignPlan plan, int issuer, int about, double weight, string source, string label, int day)
    {
        var dip = world.Diplomacy;
        foreach (int c in dip.Definition.Actors)
        {
            if (c == issuer || c == about) continue;
            double v = weight * dip.Opinion(c, about) * (0.5 + dip.Definition.Interest(c, about));
            if (Math.Abs(v) >= 0.01) Rel(plan, c, issuer, RelationStat.Opinion, -1, source, label, v, day, 365, 0);
        }
    }

    /// <summary>
    /// The issuer's people judge the move by how each group sees the other side: backing a
    /// country they like pleases them, backing one they dislike angers them.
    /// </summary>
    internal static void Approval(WorldState world, ForeignPlan plan, int country, int about, double weight, string source, string label,
        int day, int fade, double lasting)
    {
        if (!world.Society.Has(country) || !world.Politics.Has(country)) return;
        var dip = world.Diplomacy;
        int groups = world.Society.Definition.For(country)!.IdentityCount;
        for (int g = 0; g < groups; g++)
        {
            double v = weight * dip.PublicView(country, g, about);
            if (Math.Abs(v) < 0.002) continue;
            var target = groups > 1 ? CellSelector.Only(SocietyAxis.Identity, g) : CellSelector.All;
            plan.People.Add((country, new Modifier(source, label, Stat.Approval, v, NoLean, -1, target, day, fade, lasting)));
        }
    }

    internal static void Elites(WorldState world, ForeignPlan plan, int country, string source, string label, double value,
        int day, int fade, double lasting, params EliteKind[] kinds)
    {
        if (!world.Politics.Has(country)) return;
        foreach (var k in kinds)
            if (world.Politics.HasElite(country, k))
                plan.People.Add((country, Modifier.OnElite(source, label, (int)k, value, day, fade, lasting)));
    }

    private static readonly double[] NoLean = [0, 0, 0];
}
