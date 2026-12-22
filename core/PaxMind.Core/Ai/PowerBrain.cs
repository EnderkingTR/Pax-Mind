using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Information;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Ai;

/// <summary>
/// The brain of a great power (TASARIM.md §9.2): monthly and simple. A great power has no
/// society, so it does not weigh approval; it follows its interests and how it sees each
/// country. It answers every offer, then takes at most one step: sanctions, aid, a treaty, a
/// statement, in that order. Its commands obey the same rules as everyone's (rule 7).
/// </summary>
public sealed class PowerBrain : ICountryBrain
{
    /// <summary>Lowest opinion at which a power accepts a trade and a security treaty.</summary>
    public const double AcceptTrade = 0.0, AcceptSecurity = 0.35;

    /// <summary>Least trust in the asker a power accepts a treaty with.</summary>
    public const double AcceptTrust = 0.3;

    /// <summary>A power sanctions a country it cares about below this opinion, and lifts them above <see cref="LiftAbove"/>.</summary>
    public const double SanctionBelow = -0.6, LiftAbove = -0.25;

    /// <summary>A power speaks up once its view of a country has moved this far from where it started.</summary>
    public const double SpeakAfter = 0.15;

    /// <summary>Days between two statements of a power about the same country.</summary>
    public const int SpeakEvery = 365;

    /// <summary>A power offers a treaty only to a country that sees it at least this well: it expects a yes.</summary>
    public const double OfferIfSeen = 0.15;

    public Schedule Schedule { get; } = Schedule.Monthly;

    public void Think(WorldState world, in BrainContext ctx, CommandBuffer output)
    {
        foreach (var c in Decide(world, ctx.Country, world.Day)) output.Add(c);
    }

    /// <summary>The power's commands this month, for the brain and for tests.</summary>
    public static List<Command> Decide(WorldState world, int me, int day)
    {
        var dip = world.Diplomacy;
        var def = dip.Definition;
        var commands = new List<Command>();
        if (def.Power(me) is not { } power) return commands;
        string Tag(int c) => world.Map.Countries[c].Tag;
        bool Allowed(Move m) => Foreign.Plan(world, me, m, day).Rejected is null;

        foreach (var p in dip.ProposalsTo(me))
        {
            double bar = p.Kind == TreatyKind.Trade ? AcceptTrade : AcceptSecurity;
            bool yes = dip.Opinion(me, p.From) > bar && dip.Trust(me, p.From) > AcceptTrust;
            commands.Add(new ForeignMove(yes ? MoveKind.Accept : MoveKind.Decline, Id: p.Id, Motive: Motive.Standing));
        }
        // a side of a crisis asks it to stand by it (§6.15)
        foreach (var r in world.Crises.RequestsTo(me))
            if (world.Crises.Find(r.Crisis) is { } crisis)
                commands.Add(new AnswerGuarantee(r.Id, CrisisMind.PowerGuarantees(world, me, crisis, r.From), Motive.Standing));
        // a side of a war calls it in (§6.16)
        foreach (var (war, call) in world.Wars.CallsTo(me).ToList())
            commands.Add(new AnswerCall(war.Id, WarMind.PowerJoins(world, me, war, call.Side), Motive.Standing));

        // a war it wants ended: it puts terms to both sides (§6.16.5)
        if (Wars.Settings(world) is not null && WarMind.Mediate(world, me) is { } mediate) commands.Add(mediate);

        // the countries it cares about, the most important first
        var cared = power.Interests.Where(kv => def.IsActor(kv.Key)).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).ToList();
        foreach (var (c, interest) in cared)
        {
            double o = dip.Opinion(me, c);
            if (!dip.Sanctions(me, c) && o < SanctionBelow && interest >= 0.4 && Allowed(new Move(MoveKind.Sanction, c)))
                return Add(commands, new ForeignMove(MoveKind.Sanction, Tag(c), Motive: Motive.Standing));
            if (dip.Sanctions(me, c) && o > LiftAbove && Allowed(new Move(MoveKind.LiftSanction, c)))
                return Add(commands, new ForeignMove(MoveKind.LiftSanction, Tag(c), Motive: Motive.Standing));
        }

        // aid: stopped for a country it has turned against, started for a friend it cares about while the budget allows
        double left = power.Budget * power.Will * 2 - dip.AidGiven(me);
        foreach (var (c, interest) in cared)
        {
            double o = dip.Opinion(me, c), now = dip.Aid(me, c);
            if (now > 0 && o < 0 && Allowed(new Move(MoveKind.Aid, c, 0)))
                return Add(commands, new ForeignMove(MoveKind.Aid, Tag(c), 0, Motive: Motive.Standing));
            double amount = Math.Round(Math.Min(left, 0.5 * interest), 2);
            if (now == 0 && o >= 0.4 && interest >= 0.5 && amount >= 0.1 && Allowed(new Move(MoveKind.Aid, c, amount)))
                return Add(commands, new ForeignMove(MoveKind.Aid, Tag(c), amount, Motive: Motive.Standing));
        }

        // treaties: leave one with a country it has turned against; offer one to a close friend it cares about
        foreach (var t in dip.TreatiesOf(me).OrderBy(t => t.Id))
            if (dip.Opinion(me, t.Other(me)) < -0.3)
                return Add(commands, new ForeignMove(MoveKind.Leave, Id: t.Id, Motive: Motive.Standing));
        foreach (var (c, interest) in cared)
        {
            double o = dip.Opinion(me, c);
            if (dip.Opinion(c, me) < OfferIfSeen) continue;
            if (interest >= 0.5 && o >= 0.5 && dip.Trust(me, c) >= 0.45 && Allowed(new Move(MoveKind.ProposeSecurity, c)))
                return Add(commands, new ForeignMove(MoveKind.ProposeSecurity, Tag(c), Motive: Motive.Standing));
            if (interest >= 0.3 && o >= 0.25 && Allowed(new Move(MoveKind.ProposeTrade, c)))
                return Add(commands, new ForeignMove(MoveKind.ProposeTrade, Tag(c), Motive: Motive.Standing));
        }

        // secret operations (§7.2): ended where relations mend, started against a hostile government it cares about
        foreach (var op in world.Information.OperationsBy(me).OrderBy(o => o.Id))
            if (dip.Opinion(me, op.Target) > -0.2) return Add(commands, new StopOperation(op.Id, Motive.Standing));
        foreach (var (c, interest) in cared)
        {
            if (interest < 0.5 || dip.Opinion(me, c) > -0.4 || !world.Society.Has(c)) continue;
            int channel = LeaderBrain.BestChannel(world, c, null, foreign: true);
            var plan = Speeches.PlanOperation(world, me, c, channel, Speeches.All, Narrative.Against, day);
            if (plan.Rejected is null && plan.Strength >= 0.1)
                return Add(commands, new LaunchOperation(Tag(c), world.Information.Definition.Channels[channel].Key, Speeches.All, Narrative.Against, Motive.Standing));
        }

        // a statement when its view of a country has clearly moved since the start
        foreach (var (c, _) in cared)
        {
            double moved = dip.Opinion(me, c) - dip.StartOpinion(me, c);
            if (Math.Abs(moved) < SpeakAfter || day - dip.LastStatement(me, c) < SpeakEvery) continue;
            var kind = moved > 0 ? MoveKind.Support : MoveKind.Condemn;
            return Add(commands, new ForeignMove(kind, Tag(c), Motive: Motive.Standing));
        }
        return commands;
    }

    private static List<Command> Add(List<Command> commands, Command c)
    {
        commands.Add(c);
        return commands;
    }
}
