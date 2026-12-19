using System.Globalization;
using PaxMind.Core.Diplomacy;

namespace PaxMind.Core.Commands;

/// <summary>
/// A diplomatic step of the issuer (§6.14): a statement, aid, sanctions, an offer of a treaty,
/// an answer to one, leaving one. <see cref="Foreign.Plan"/> works out its effects; this applies them.
/// </summary>
/// <param name="Target">The other side's tag; ignored for answers and leaving, where <paramref name="Id"/> names the offer or treaty.</param>
public sealed record ForeignMove(MoveKind Kind, string Target = "", double Amount = 0, int Id = -1, Motive Motive = Motive.None) : Command
{
    internal override CommandResult Apply(WorldState world, in CommandContext ctx)
    {
        int issuer = ctx.Issuer;
        var dip = world.Diplomacy;
        int target = -1;
        if (Kind is not (MoveKind.Accept or MoveKind.Decline or MoveKind.Leave))
        {
            if (!world.Map.TryGetCountry(Target, out var c)) return CommandResult.Rejected("no such partner");
            target = c.Index;
        }
        var move = new Move(Kind, target, Amount, Id);
        var plan = Foreign.Plan(world, issuer, move, ctx.Day);
        if (plan.EuBlocker >= 0)
        {
            // the veto is news, and the EU does not ask again for a while
            string kind = Kind switch { MoveKind.Sanction => "sanction", MoveKind.ProposeSecurity => "security", _ => "trade" };
            int about = target >= 0 ? target : dip.FindProposal(Id)!.From;
            world.Events.Add(new WorldEvent(ctx.Day, plan.EuBlocker, EventKind.EuVeto, $"{kind}:{world.Map.Countries[about].Tag}", Motive.None));
            dip.RecordRefusal(issuer, about, ctx.Day);
        }
        if (plan.Rejected is { } reason) return CommandResult.Rejected(reason);

        if (!plan.Hypothetical)
        {
            foreach (var (holder, source) in plan.RemoveRelations) dip.RemoveSource(holder, source);
            foreach (var (holder, m) in plan.Relations) dip.Add(holder, m);
            foreach (var (c, source) in plan.RemovePeople) world.Modifiers.RemoveSource(c, source);
            foreach (var (c, m) in plan.People) world.Modifiers.Add(c, m);
        }

        string Tag(int c) => world.Map.Countries[c].Tag;
        static string KindKey(TreatyKind k) => k == TreatyKind.Trade ? "trade" : "security";
        EventKind news;
        string subject;
        int country = issuer;
        switch (Kind)
        {
            case MoveKind.Support:
            case MoveKind.Condemn:
            case MoveKind.Recall:
                dip.RecordStatement(issuer, target, ctx.Day);
                news = EventKind.Statement;
                subject = $"{Kind.ToString().ToLowerInvariant()}:{Tag(target)}";
                break;
            case MoveKind.Aid:
                dip.SetAid(issuer, target, Amount, ctx.Day);
                news = EventKind.AidChanged;
                subject = $"{Tag(target)}:{Amount.ToString("0.###", CultureInfo.InvariantCulture)}";
                break;
            case MoveKind.Sanction:
            case MoveKind.LiftSanction:
                dip.SetSanction(issuer, target, Kind == MoveKind.Sanction);
                news = Kind == MoveKind.Sanction ? EventKind.SanctionImposed : EventKind.SanctionLifted;
                subject = Tag(target);
                break;
            case MoveKind.ProposeTrade:
            case MoveKind.ProposeSecurity:
            {
                var kind = Kind == MoveKind.ProposeTrade ? TreatyKind.Trade : TreatyKind.Security;
                dip.AddProposal(kind, issuer, target, ctx.Day);
                dip.RecordOffer(issuer, ctx.Day);
                news = EventKind.TreatyProposed;
                subject = $"{KindKey(kind)}:{Tag(target)}";
                break;
            }
            case MoveKind.Accept:
            {
                var p = dip.FindProposal(Id)!;
                dip.RemoveProposal(p);
                dip.AddTreaty(p.Kind, p.From, p.To, ctx.Day, p.Id);
                news = EventKind.TreatySigned;
                subject = $"{KindKey(p.Kind)}:{Tag(p.From)}";
                break;
            }
            case MoveKind.Decline:
            {
                var p = dip.FindProposal(Id)!;
                dip.RemoveProposal(p);
                dip.RecordRefusal(p.From, p.To, ctx.Day);
                news = EventKind.TreatyRefused;
                subject = $"{KindKey(p.Kind)}:{Tag(p.From)}";
                break;
            }
            default:
            {
                var t = dip.FindTreaty(Id)!;
                dip.RemoveTreaty(t);
                news = EventKind.TreatyBroken;
                subject = $"{KindKey(t.Kind)}:{Tag(t.Other(issuer))}";
                break;
            }
        }
        world.Events.Add(new WorldEvent(ctx.Day, country, news, subject, Motive));
        return CommandResult.Ok;
    }
}
