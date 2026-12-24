using PaxMind.Core.Commands;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;
using PaxMind.Core.Information;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Ai;

/// <summary>
/// Who keeps a leader in power (selectorate theory, TASARIM.md §4.1). Each cell gets a weight:
/// part by its share of the people, part by how firmly it backs the leader. The coalition setting
/// of the regime decides the mix: a democracy counts every voter, a narrow regime its base.
/// </summary>
public static class Coalition
{
    /// <summary>Weights of the country's cells (sum 1). <paramref name="into"/> needs one slot per cell.</summary>
    public static void Weights(WorldState world, int country, Span<double> into)
    {
        var soc = world.Society;
        var pol = world.Politics;
        int n = soc.CellsOf(country);
        double width = pol.Settings(country).Coalition;
        var leader = pol.LeaderOf(country)!;
        int government = pol.GovernmentBloc(country);

        double people = 0, backing = 0;
        for (int i = 0; i < n; i++) people += soc.People(country, i);
        Span<double> base_ = n <= 128 ? stackalloc double[n] : new double[n];
        for (int i = 0; i < n; i++)
        {
            double affinity;
            if (government >= 0) affinity = soc.Support(country, i, government);
            else
            {
                // no blocs modelled: closeness of views to the leader, and the leader's own group
                double d = (Math.Abs(soc.Value(country, i, Opinion.Economy) - leader.Ideology[0])
                          + Math.Abs(soc.Value(country, i, Opinion.Values) - leader.Ideology[1])
                          + Math.Abs(soc.Value(country, i, Opinion.Authority) - leader.Ideology[2])) / 3;
                double close = Math.Clamp(1 - d, 0, 1);
                affinity = close * close * (Cells.Identity(i) == leader.Origin ? 2 : 1);
            }
            base_[i] = soc.People(country, i) * affinity;
            backing += base_[i];
        }
        for (int i = 0; i < n; i++)
            into[i] = width * soc.People(country, i) / people + (1 - width) * (backing > 0 ? base_[i] / backing : 0);
    }
}

/// <summary>
/// A leader that switches policies and takes actions (§6.7, §6.11, §4.1). Once a month it weighs
/// every policy it could switch and every action it could take: the change in approval among its
/// coalition over the next year, a little for trust, and, by the leader's conviction, whether the
/// policy fits its own views. The forecast includes what the cost does to prices, jobs and growth
/// (§6.9), so a leader with an empty treasury thinks twice about a popular subsidy. Money also
/// matters directly: what goes to the public cannot go to the coalition, and a large deficit or
/// debt makes every point of GDP dearer (budget pressure). Staying in power weighs too: the
/// chance of a coup or a revolution within a year, and, the narrower the coalition, the loyalty
/// of the elites themselves. It acts on the best option if that is worth it. It uses the same
/// models the player sees and the same commands the player uses (rule 7). One decision a month
/// keeps leaders from lurching.
/// </summary>
public sealed class LeaderBrain : ICountryBrain
{
    /// <summary>Smallest gain worth a change, in approval points among the coalition (0.004 = 0.4), for a leader of middling risk.</summary>
    public const double Threshold = 0.004;

    private static readonly EliteKind[] EliteKinds = Enum.GetValues<EliteKind>();

    /// <summary>Largest share by which the least patient leader over- or underrates a decision's effect on approval.</summary>
    public const double MisjudgeMax = 0.6;

    /// <summary>
    /// The share by which this leader over- (positive) or underrates what a decision does for its
    /// approval (§6.12): fixed per leader and decision, drawn from the leader's perception seed.
    /// Patient leaders misjudge less. A decision with no effect is not misjudged. Experience
    /// corrects it through lessons.
    /// </summary>
    public static double Misjudgement(Leader leader, string subject)
    {
        var rng = new Rng(Rng.Mix(leader.Perception, Rng.HashName(subject)));
        return (2 * rng.NextFloat() - 1) * MisjudgeMax * (1.25 - 0.5 * leader.Traits.Patience) / 1.25;
    }

    // Traits scale the weights around 1 (§6.12): a trait of 0.5 leaves a weight as it was.
    private static double More(double trait) => 0.5 + trait;
    private static double Less(double trait) => 1.5 - trait;

    /// <summary>The smallest gain this leader acts on: bold leaders act on less.</summary>
    public static double ThresholdFor(Leader leader) => Threshold * Less(leader.Traits.Risk);

    /// <summary>Least trust in the asker a leader accepts a treaty with (§6.14).</summary>
    public const double AcceptTrust = 0.25;

    /// <summary>
    /// How likely <paramref name="to"/> is to accept a treaty from <paramref name="from"/>, as far as
    /// the asker can tell: the EU's bar is known; a leader weighs the treaty in ways the asker
    /// cannot see, so its opinion of the asker stands in for that, and too little trust means no.
    /// The same guess AI leaders make before they offer (rule 7).
    /// </summary>
    public static double AcceptChance(WorldState world, int from, int to, TreatyKind kind)
    {
        var dip = world.Diplomacy;
        double opinion = dip.Opinion(to, from), trust = dip.Trust(to, from);
        if (dip.Definition.IsBloc(to))
            return opinion > (kind == TreatyKind.Trade ? PowerBrain.AcceptTrade : PowerBrain.AcceptSecurity) && trust > PowerBrain.AcceptTrust ? 0.9 : 0.05;
        return trust <= AcceptTrust ? 0.05 : Math.Clamp(0.5 + opinion, 0.05, 1);
    }

    private const double TrustWeight = 0.3, ConvictionWeight = 0.5;

    /// <summary>Utility of one point of GDP a year, at no budget pressure.</summary>
    public const double BudgetWeight = 0.008;

    /// <summary>Utility of a lower yearly risk of losing power: 1% less risk is worth one approval point among the coalition.</summary>
    public const double SafetyWeight = 1.0;

    /// <summary>Utility of elite loyalty for a ruler of a narrow coalition: power · loyalty change · (1 - coalition width) · this.</summary>
    public const double EliteWeight = 0.15;

    public Schedule Schedule { get; } = Schedule.Monthly;

    /// <summary>Policies a leader considers in a month, besides the bills waiting for its signature (rule 8: thinking is spread over time).</summary>
    public const int Agenda = 8;

    /// <summary>Countries and powers a leader looks at in a month, besides the offers it must answer (rule 8).</summary>
    public const int ForeignAgenda = 2;

    /// <summary>Utility of one point of opinion of the country, per point of the other side's weight (§6.14).</summary>
    public const double StandingWeight = 0.03;

    /// <summary>Belief per point of the leader's own opinion of the other side: leaders like to back friends and hit rivals.</summary>
    public const double ForeignBelief = 0.01;

    /// <summary>Utility of keeping a promise, and twice that lost by moving away from it (§8).</summary>
    public const double PromiseWeight = 0.02;

    /// <summary>Belief per point of how well a stance fits the leader's views: words cost less than laws.</summary>
    public const double AddressBelief = 0.2;

    public void Think(WorldState world, in BrainContext ctx, CommandBuffer output)
    {
        int country = ctx.Country;
        if (!world.Politics.Has(country)) return;
        var leader = world.Politics.LeaderOf(country)!;
        // bills the legislature passed without it: sign them, or veto those it would not have made (§6.13)
        foreach (var bill in world.Politics.Bills(country))
        {
            if (bill.Stage != BillStage.Assent) continue;
            var policy = world.Politics.Definition.Policies[bill.Policy];
            if (Weigh(world, country, world.Day, [(policy, bill.Level)], actions: false).FirstOrDefault() is { } o && o.Utility < -ThresholdFor(leader))
                output.Add(new VetoBill(bill.Id, o.Motive));
        }
        // offers of treaties: answered every time, yes if the treaty is worth having and the other side is trusted
        // operations against a government it no longer minds are not worth the risk (§7.2)
        foreach (var op in world.Information.OperationsBy(country).ToList())
            if (world.Diplomacy.Opinion(country, op.Target) > -0.3) output.Add(new StopOperation(op.Id, Motive.Standing));
        foreach (var p in world.Diplomacy.ProposalsTo(country))
        {
            var o = Weigh(world, country, world.Day, [], actions: false, [new Move(MoveKind.Accept, p.From, Id: p.Id)]).FirstOrDefault();
            bool yes = o is not null && o.Utility > ThresholdFor(leader) && world.Diplomacy.Trust(country, p.From) > AcceptTrust;
            output.Add(new ForeignMove(yes ? MoveKind.Accept : MoveKind.Decline, Id: p.Id, Motive: o?.Motive ?? Motive.Standing));
        }
        // crises (§6.15): answered every month, and a new one only if it is worth the gamble
        var crisisMoves = new List<Command>();
        CrisisMind.Think(world, country, ThresholdFor(leader), crisisMoves);
        // wars (§6.16): fronts, peace and calls to arms
        WarMind.Think(world, country, ThresholdFor(leader), crisisMoves);
        ArmyMind.Think(world, country, crisisMoves);
        BuildMind.Think(world, country, crisisMoves); // §6.18
        foreach (var m in crisisMoves) output.Add(m);
        if (CrisisMind.Start(world, country, ThresholdFor(leader)) is { } demand) output.Add(demand);
        if (CrisisMind.OpenClaim(world, country, ThresholdFor(leader)) is { } claim) output.Add(claim); // §6.15.1
        // a decision, and separately an address: speaking does not take the place of governing
        var options = Options(world, country, world.Day);
        if (options.FirstOrDefault(o => o.Custom is not GiveAddress) is { } choice && choice.Utility > ThresholdFor(leader))
            output.Add(choice.ToCommand());
        if (options.FirstOrDefault(o => o.Custom is GiveAddress) is { } speech && speech.Utility > ThresholdFor(leader))
            output.Add(speech.ToCommand());
    }

    /// <summary>The countries on a leader's foreign agenda, see <see cref="ForeignMoves"/>.</summary>
    public static List<int> Relevant(WorldState world, int country)
    {
        var dip = world.Diplomacy;
        var def = dip.Definition;
        return def.Actors.Where(x => x != country && (def.IsPower(x)
            || (def.Region(x) >= 0 && def.Region(x) == def.Region(country))
            || dip.TreatiesOf(country).Any(t => t.Has(x)) || dip.Aid(x, country) > 0 || dip.Aid(country, x) > 0
            || dip.Sanctions(x, country) || dip.Sanctions(country, x) || Math.Abs(dip.Opinion(country, x)) > 0.5)).ToList();
    }

    /// <summary>
    /// The diplomatic steps a leader considers this month (§6.14): toward the few countries on its
    /// foreign agenda, which turns over month by month. The great powers, its own region and the
    /// countries it is tied to or feels strongly about are on it; the rest of the world is not.
    /// </summary>
    public static List<Move> ForeignMoves(WorldState world, int country, int day)
    {
        var dip = world.Diplomacy;
        var def = dip.Definition;
        var moves = new List<Move>();
        if (!def.IsActor(country)) return moves;
        var relevant = Relevant(world, country);
        if (relevant.Count == 0) return moves;
        int first = (day / 30 * ForeignAgenda + country * 5) % relevant.Count;
        bool rich = BudgetPressure(world, country) <= 1;
        for (int i = 0; i < Math.Min(ForeignAgenda, relevant.Count); i++)
        {
            int t = relevant[(first + i) % relevant.Count];
            double o = dip.Opinion(country, t);
            // statements only where the leader feels strongly
            if (dip.CanStatement(country, t, day))
            {
                if (o > 0.6) moves.Add(new Move(MoveKind.Support, t));
                if (o < -0.6) moves.Add(new Move(MoveKind.Condemn, t));
                if (o < -0.75) moves.Add(new Move(MoveKind.Recall, t));
            }
            // trade with a partner big enough to matter; security with a great power or a close neighbour it trusts
            // no offers to who sees us badly: a refusal is likely
            bool welcome = dip.Opinion(t, country) >= 0;
            if (welcome && o > 0.2 && dip.Weight(country, t) >= 0.1 && dip.TreatyBetween(TreatyKind.Trade, country, t) is null)
                moves.Add(new Move(MoveKind.ProposeTrade, t));
            if (welcome && o > 0.5 && dip.Trust(country, t) > 0.5 && (def.IsPower(t) || def.Region(t) == def.Region(country))
                && dip.TreatyBetween(TreatyKind.Security, country, t) is null)
                moves.Add(new Move(MoveKind.ProposeSecurity, t));
            foreach (var tr in dip.TreatiesOf(country).Where(tr => tr.Has(t)))
                if (o < -0.3) moves.Add(new Move(MoveKind.Leave, t, Id: tr.Id));
            if (!dip.Sanctions(country, t) && o < -0.5) moves.Add(new Move(MoveKind.Sanction, t));
            if (dip.Sanctions(country, t) && o > -0.2) moves.Add(new Move(MoveKind.LiftSanction, t));
            double aid = dip.Aid(country, t);
            if (aid == 0 && rich && o > 0.3 && dip.Gdp(country) > 3 * dip.Gdp(t))
                moves.Add(new Move(MoveKind.Aid, t, Math.Round(0.002 * dip.Gdp(country), 2)));
            if (aid > 0 && o < 0) moves.Add(new Move(MoveKind.Aid, t, 0));
        }
        return moves;
    }

    /// <summary>
    /// The policy changes a leader considers this month: one level up or down on the policies of
    /// its agenda, which turns over month by month. A change that cannot pass the legislature is
    /// left out; the leader counts the votes before it submits a bill.
    /// </summary>
    public static IEnumerable<(Policy Policy, int Level)> AgendaChanges(WorldState world, int country, int day)
    {
        var pol = world.Politics;
        var def = pol.Definition.For(country)!;
        var policies = pol.Definition.Policies;
        var groups = world.Society.Definition.For(country)!.Identities;
        int first = (day / 30 * Agenda + country * 7) % Math.Max(1, policies.Count);
        for (int i = 0; i < Math.Min(Agenda, policies.Count); i++)
        {
            var p = policies[(first + i) % policies.Count];
            if (!pol.CanChangePolicy(country, p.Index, day) || pol.PendingBill(country, p.Index) is not null) continue;
            int from = pol.PolicyLevel(country, p.Index);
            foreach (int to in (int[])[from - 1, from + 1])
            {
                if (to < 0 || to >= p.Levels.Count) continue;
                var route = Legislatures.RouteOf(def, p);
                if (route == Route.Law && Legislatures.YesShare(world, country, p, from, to, -1) <= 0.5) continue;
                if (route != Route.Decree && def.Institutions.Council is { } council && Legislatures.CouncilBlocks(council, p, from, to, groups)) continue;
                yield return (p, to);
            }
        }
    }

    /// <summary>One option the leader weighed: a policy to switch or an action to take.</summary>
    /// <param name="Elite">The elite an action is aimed at, or -1.</param>
    /// <param name="Support">Change in coalition approval (plus a share for trust).</param>
    /// <param name="Belief">How much the leader's own views favour the change, before conviction.</param>
    /// <param name="Budget">Utility of the money the change saves (positive) or spends (negative).</param>
    /// <param name="Power">Utility of a firmer hold on power: less risk, more loyal elites.</param>
    /// <param name="Memory">Utility of what the leader learned from the same decision before (§6.12).</param>
    /// <param name="Misjudged">Share by which the leader over- or underrates the change's effect on approval; it learns the truth later.</param>
    /// <param name="Level">The level a policy would move to.</param>
    /// <param name="Foreign">A diplomatic step (§6.14), or null.</param>
    /// <param name="Standing">Utility of how other governments will see the country after the step.</param>
    public sealed record Option(Policy? Policy, ActionDef? Action, int Elite, int Level, bool Enact,
        double Support, double Belief, double Budget, double Power, double Memory, double Utility, Motive Motive, double Misjudged,
        Move? Foreign = null, double Standing = 0, string ForeignTag = "", Command? Custom = null, string? CustomKey = null)
    {
        public string Key => CustomKey ?? Policy?.Key ?? Action?.Key ?? $"foreign:{Foreign!.Kind}:{ForeignTag}";

        /// <summary>The decision's key as memories name it.</summary>
        public string Subject => Policy is { } p ? Decisions.Policy(p.Key) : Action is not null ? Decisions.Action(Action.Key, Elite) : Key;

        public Command ToCommand() => Custom is not null ? Custom : Policy is { } p
            ? new SetPolicy(p.Key, Level, Motive, Misjudged)
            : Action is not null
                ? new TakeAction(Action.Key, Elite >= 0 ? (EliteKind)Elite : null, Motive, Misjudged)
                : new ForeignMove(Foreign!.Kind, ForeignTag, Foreign.Amount, Foreign.Id, Motive);
    }

    /// <summary>
    /// How dear money is to a government: 1 when the budget is sound, more with a deficit above
    /// 3% of GDP or debt above 60% (the usual warning lines).
    /// </summary>
    public static double BudgetPressure(WorldState world, int country)
    {
        if (!world.Economy.Has(country)) return 1;
        var e = world.Economy.Of(country);
        return 1 + Math.Max(0, e.Deficit - 3) / 3 + Math.Max(0, e.Debt - 60) / 60;
    }

    /// <summary>The policy changes on the leader's agenda and every action it could take today, best first. For the brain, tests and a future "advisor" view.</summary>
    public static List<Option> Options(WorldState world, int country, int day)
        => world.Politics.Has(country) && world.Society.Has(country)
            ? Weigh(world, country, day, AgendaChanges(world, country, day).ToList(), actions: true, ForeignMoves(world, country, day)) : [];

    /// <summary>Weighs the given policy changes and diplomatic steps, and the actions if asked; best first.</summary>
    public static List<Option> Weigh(WorldState world, int country, int day, IReadOnlyList<(Policy Policy, int Level)> changes, bool actions,
        IReadOnlyList<Move>? moves = null)
    {
        var pol = world.Politics;
        var options = new List<Option>();
        if (!pol.Has(country) || !world.Society.Has(country)) return options;
        var leader = pol.LeaderOf(country)!;
        var t = leader.Traits;
        int horizon = t.HorizonDays;
        var distrust = new double[PoliticsDefinition.EliteKinds];
        foreach (var k in EliteKinds) distrust[(int)k] = world.Memory.Distrust(country, k, day);
        var weights = new double[world.Society.CellsOf(country)];
        Coalition.Weights(world, country, weights);
        var (cost, growth) = EconomyModel.PolicyEffects(world, country);
        double pressure = BudgetPressure(world, country);
        double narrow = 1 - pol.Settings(country).Coalition;
        var baseline = PublicOpinion.BuildBaseline(world, country, day, horizon);
        var ecoCache = new Dictionary<(double, double, EconomyModel.Lasting), (Indicators? Eco, List<Modifier>? Felt)>();
        (Indicators? Eco, List<Modifier>? Felt) GetEco(double extraCost, double extraGrowth, EconomyModel.Lasting lasting = default)
        {
            if (ecoCache.TryGetValue((extraCost, extraGrowth, lasting), out var cached)) return cached;
            Indicators? eco = null;
            List<Modifier>? felt = null;
            if (world.Economy.Has(country))
            {
                var forecast = EconomyModel.Forecast(world, country, cost + extraCost, growth + extraGrowth, horizon / 30, lasting);
                eco = forecast;
                felt = EconomyModel.Felt(world, country, forecast, day);
            }
            cached = (eco, felt);
            ecoCache[(extraCost, extraGrowth, lasting)] = cached;
            return cached;
        }
        var (baseEco, baseEcoFelt) = GetEco(0, 0);
        var now = PublicOpinion.ForecastDelta(world, country, weights, baseline, [], null, baseEcoFelt, day, horizon);
        var safeNow = Stability.AssessDelta(world, country, baseline, [], null, now, baseEco, day, horizon, distrust);

        // options that only move elites (concessions) share one opinion forecast per cost
        var onlyElites = new Dictionary<(double, double), Outlook>();
        void Weigh(Policy? policy, ActionDef? action, int elite, int level, bool enact,
            ReadOnlySpan<string> removeSources, IReadOnlyList<Modifier>? addedMods,
            double extraCost, double extraGrowth, double belief,
            bool peopleUnchanged = false, Move? move = null, double standing = 0, double chance = 1, double promise = 0,
            Command? custom = null, string? customKey = null, EconomyModel.Lasting lasting = default)
        {
            // business holds back when it is hurt and builds when it is courted (§6.9.4)
            extraGrowth += EconomyModel.InvestmentFor(world, country, Stability.LoyaltyShift(world, country, EliteKind.Business, removeSources, addedMods, day, horizon));
            var (eco, ecoFelt) = GetEco(extraCost, extraGrowth, lasting);
            Outlook after;
            if (!peopleUnchanged || !onlyElites.TryGetValue((extraCost, extraGrowth), out after))
            {
                after = PublicOpinion.ForecastDelta(world, country, weights, baseline, removeSources, addedMods, ecoFelt, day, horizon);
                if (peopleUnchanged) onlyElites[(extraCost, extraGrowth)] = after;
            }
            var safe = Stability.AssessDelta(world, country, baseline, removeSources, addedMods, after, eco, day, horizon, distrust);
            // personality (§6.12): the populist weighs the public, the thrifty the budget, the bold fears less,
            // the paranoid fears the armed forces most
            // what the leader believes, not what the model says; lessons correct it (§6.12)
            string tag = move is null ? "" : world.Map.Countries[move.Target].Tag;
            string subject = customKey ?? (policy is not null ? Decisions.Policy(policy.Key) : action is not null ? Decisions.Action(action.Key, elite) : $"foreign:{move!.Kind}:{tag}");
            double raw = Misjudgement(leader, subject), learned = world.Memory.Lesson(country, subject, day);
            double misjudged = raw + learned;
            double delta = after.Approval - now.Approval;
            double support = More(t.Populism) * (delta * (1 + raw) + TrustWeight * (after.Trust - now.Trust));
            double lesson = More(t.Populism) * delta * learned;
            double conviction = ConvictionWeight * leader.Conviction * belief;
            double budget = More(t.Thrift) * -extraCost * BudgetWeight * pressure;
            double elites = 0;
            foreach (var k in EliteKinds)
                if (pol.HasElite(country, k)) elites += pol.ElitePower(country, k) * (safe.Loyalty[(int)k] - safeNow.Loyalty[(int)k]);
            double safety = More(t.Paranoia) * (safeNow.Risk.Coup - safe.Risk.Coup) + (safeNow.Risk.Revolution - safe.Risk.Revolution);
            double power = Less(t.Risk) * SafetyWeight * safety + Less(t.Populism) * EliteWeight * narrow * elites;
            // memory (§6.12): no favours for an elite it distrusts; lessons from the same decision before
            if (elite >= 0) power *= 1 - distrust[elite];
            // the motive is the biggest reason for the change
            var motive = Motive.Support;
            double best = support;
            if (conviction > best) { motive = Motive.Conviction; best = conviction; }
            if (budget > best) { motive = Motive.Budget; best = budget; }
            if (power > best) { motive = Motive.Power; best = power; }
            if (lesson > best) { motive = Motive.Experience; best = lesson; }
            if (standing > best) { motive = Motive.Standing; best = standing; }
            if (promise > best) motive = Motive.Promise;
            options.Add(new Option(policy, action, elite, level, enact, support, belief, budget, power, lesson,
                chance * (support + conviction + budget + power + lesson + standing + promise), motive, misjudged, move, standing, tag, custom, customKey));
        }

        // diplomatic steps (§6.14): the same weighing, plus how other governments will see the country
        var dip = world.Diplomacy;
        double StandingOf(int holder) => dip.Definition.Strength(holder) + 20 * dip.Aid(holder, country) / dip.Gdp(country)
            + (dip.TreatyBetween(TreatyKind.Security, holder, country) is not null ? 0.3 : 0);
        foreach (var move in moves ?? [])
        {
            var plan = Foreign.Plan(world, country, move, day);
            if (plan.Rejected is not null) continue;
            double standing = 0;
            foreach (var (holder, m) in plan.Relations)
                if (m.Target == country && m.Stat == RelationStat.Opinion) standing += m.Value * m.AverageStrength(day, horizon) * StandingOf(holder);
            foreach (var (holder, source) in plan.RemoveRelations)
                foreach (var m in dip.ModifiersOf(holder))
                    if (m.Source == source && m.Target == country && m.Stat == RelationStat.Opinion)
                        standing -= m.Value * m.AverageStrength(day, horizon) * StandingOf(holder);
            int other = move.Kind is MoveKind.Accept or MoveKind.Decline ? dip.FindProposal(move.Id)!.From
                : move.Kind == MoveKind.Leave ? dip.FindTreaty(move.Id)!.Other(country) : move.Target;
            double o = dip.Opinion(country, other);
            double belief = ForeignBelief * move.Kind switch
            {
                MoveKind.Support or MoveKind.ProposeTrade or MoveKind.ProposeSecurity or MoveKind.Accept => o,
                MoveKind.Condemn or MoveKind.Decline => -o,
                MoveKind.Recall => -o - 0.3,
                MoveKind.Sanction => -o - 0.4,
                MoveKind.LiftSanction => o + 0.2,
                MoveKind.Leave => -o - 0.2,
                _ => move.Amount > dip.Aid(country, other) ? o : -o,
            };
            // an offer counts as much as the other side is likely to accept it
            double chance = plan.Hypothetical ? Math.Clamp(0.5 + dip.Opinion(other, country), 0.05, 1) : 1;
            string[]? removeRel = null;
            List<string>? removeList = null;
            foreach (var r in plan.RemovePeople)
                if (r.Country == country) (removeList ??= []).Add(r.Source);
            if (removeList is not null) removeRel = removeList.ToArray();
            List<Modifier>? addedPeople = null;
            foreach (var p in plan.People)
                if (p.Country == country) (addedPeople ??= []).Add(p.Mod);
            Weigh(null, null, -1, 0, true, removeRel, addedPeople, plan.Cost, plan.Growth, belief, false,
                move with { Target = other }, StandingWeight * standing, chance);
        }

        foreach (var (p, to) in changes)
        {
            int from = pol.PolicyLevel(country, p.Index);
            string[] remove = [p.Source, p.RemovedSource];
            Weigh(p, null, -1, to, to > from, remove, SetPolicy.AddedModifiers(world, country, p, to, day),
                p.Levels[to].Cost - p.Levels[from].Cost, p.Levels[to].Growth - p.Levels[from].Growth, Fit(p, from, to, leader.Ideology),
                promise: PromiseValue(world, country, p.Index, from, to), lasting: EconomyModel.Change(p, from, to));
        }
        if (!actions) return options;

        // an address to the nation (§8): the topics its coalition cares most about, in the words it believes
        var info = world.Information;
        if (info.CanAddress(country, day))
            foreach (var a in AddressCandidates(world, country, weights, leader))
            {
                var ap = Speeches.Plan(world, country, a, day);
                if (ap.Rejected is not null) continue;
                var stance = info.Definition.Topics[a.Topic].Stances[a.Stance];
                double norm = Math.Sqrt(stance.Lean.Sum(x => x * x));
                double fit = norm > 0 ? stance.Lean.Select((x, i) => x * leader.Ideology[i]).Sum() / norm : 0;
                // a promise is worth making on a bill the government has already put forward: it is likely kept
                double promise = a.PromisePolicy >= 0 ? PromiseWeight * 0.5 : 0;
                Weigh(null, null, -1, 0, true, [], ap.People, 0, 0, AddressBelief * fit, promise: promise,
                    custom: GiveAddress.From(world, a), customKey: $"address:{info.Definition.Topics[a.Topic].Key}");
            }

        // secret operations against hostile governments (§7.2): what it believes against the risk of exposure
        foreach (var (target, o) in OperationTargets(world, country))
        {
            int channel = BestChannel(world, target, null, foreign: true);
            var op = Speeches.PlanOperation(world, country, target, channel, Speeches.All, Narrative.Against, day);
            if (op.Rejected is not null || op.Strength < 0.1) continue;
            double p = info.ExposureChance(target), yearly = 1 - Math.Pow(1 - p, 12);
            double risk = Less(t.Risk) * StandingWeight * yearly * info.Definition.Operations.ExposedOpinion * 0.6 * StandingOf(target);
            Weigh(null, null, -1, 0, true, [], null, info.Definition.Operations.Cost, 0, 3 * ForeignBelief * -o,
                peopleUnchanged: true, standing: risk, custom: new LaunchOperation(world.Map.Countries[target].Tag, info.Definition.Channels[channel].Key, Speeches.All, Narrative.Against),
                customKey: $"op:{world.Map.Countries[target].Tag}");
        }
        foreach (var a in pol.Definition.Actions)
        {
            if (!a.TargetsElite)
            {
                if (pol.CanTakeAction(country, a.Index, -1, day))
                    Weigh(null, a, -1, 0, true, [], TakeAction.AddedModifiers(world, country, a, -1, day), a.Cost, 0, 0); // actions are tools: taken for what they do, not on principle
                continue;
            }
            bool peopleUnchanged = a.Effects.All(e => e.Stat == Stat.Loyalty);
            foreach (var k in EliteKinds)
                if (pol.HasElite(country, k) && pol.CanTakeAction(country, a.Index, (int)k, day))
                    Weigh(null, a, (int)k, 0, true, [], TakeAction.AddedModifiers(world, country, a, (int)k, day), a.Cost, 0, 0, peopleUnchanged);
        }
        options.Sort((x, y) => y.Utility != x.Utility ? y.Utility.CompareTo(x.Utility)
            : string.CompareOrdinal(x.Key, y.Key) != 0 ? string.CompareOrdinal(x.Key, y.Key) : x.Elite.CompareTo(y.Elite));
        return options;
    }

    /// <summary>The best decision other than an address.</summary>
    public static Option? Best(WorldState world, int country, int day) => Options(world, country, day).FirstOrDefault(o => o.Custom is not GiveAddress);

    /// <summary>What a policy change does for the leader's open promises: keeping one is worth something, moving away costs twice.</summary>
    public static double PromiseValue(WorldState world, int country, int policy, int from, int to)
    {
        double v = 0;
        foreach (var p in world.Information.Promises(country))
        {
            if (p.Policy != policy) continue;
            bool toward = p.Up ? to > from : to < from;
            v += toward ? PromiseWeight : -2 * PromiseWeight;
        }
        return v;
    }

    /// <summary>
    /// The addresses a leader considers: the two topics its coalition cares most about, each
    /// stance, both tones, to everyone and (polarising) to its strongest group, on the channel
    /// that carries it furthest; with a promise if the government has a bill on the topic.
    /// </summary>
    public static IEnumerable<Address> AddressCandidates(WorldState world, int country, double[] weights, Leader leader)
    {
        var def = world.Information.Definition;
        var soc = world.Society;
        var sdef = soc.Definition.For(country)!;
        var issues = sdef.Opinion.Issues;
        var scored = new List<(int Topic, double Score)>();
        for (int k = 0; k < def.Topics.Count; k++)
        {
            int issue = -1;
            string key = def.Topics[k].Key;
            for (int j = 0; j < issues.Count; j++)
                if (issues[j].Key == key) { issue = j; break; }
            if (issue < 0) continue;
            double s = 0;
            for (int i = 0; i < weights.Length; i++) s += weights[i] * soc.Demand(country, i, issue);
            scored.Add((k, s));
        }
        int channel = BestChannel(world, country, weights, foreign: false);
        // the group that backs the leader most, for a polarising address to the base
        string? baseGroup = null;
        if (sdef.Identities.Count > 1)
        {
            var by = new double[Cells.MaxIdentities];
            soc.MeanApprovalBy(country, SocietyAxis.Identity, by);
            int g = Enumerable.Range(0, sdef.Identities.Count).OrderByDescending(x => by[x]).First();
            baseGroup = Speeches.GroupPrefix + sdef.Identities[g].Key;
        }
        int unifying = def.ToneIndex("unifying"), polarising = def.ToneIndex("polarising");
        foreach (var (topic, _) in scored.OrderByDescending(x => x.Score).ThenBy(x => x.Topic).Take(2))
        {
            var bill = world.Politics.Bills(country).FirstOrDefault(b => b.Proposer < 0
                && world.Politics.Definition.Policies[b.Policy].Issue == def.Topics[topic].Key
                && !world.Information.Promises(country).Any(p => p.Policy == b.Policy));
            // the stance the leader believes in; the others it would not say (rule 8: few options, weighed well)
            var stances = def.Topics[topic].Stances;
            int s = Enumerable.Range(0, stances.Count).OrderByDescending(x => stances[x].Lean.Select((l, i) => l * leader.Ideology[i]).Sum()).First();
            if (unifying >= 0) yield return new Address(topic, s, unifying, Speeches.All, channel);
            if (polarising >= 0) yield return new Address(topic, s, polarising, baseGroup ?? Speeches.All, channel);
            if (bill is not null && unifying >= 0) yield return new Address(topic, s, unifying, Speeches.All, channel, bill.Policy, bill.Level);
        }
    }

    /// <summary>
    /// The channel that carries a message furthest in a country: its reach among the given cells
    /// (or all adults), what is left of it, and the state's grip, which helps the government and
    /// keeps foreign voices out.
    /// </summary>
    public static int BestChannel(WorldState world, int country, double[]? weights, bool foreign)
    {
        var info = world.Information;
        var soc = world.Society;
        int best = 0;
        double top = double.MinValue;
        for (int ch = 0; ch < info.Definition.Channels.Count; ch++)
        {
            double reach = 0, total = 0;
            for (int i = 0; i < soc.CellsOf(country); i++)
            {
                double w = weights?[i] ?? soc.People(country, i);
                reach += w * PublicOpinion.Reach(soc, country, i, (MediaChannel)ch);
                total += w;
            }
            double ctrl = info.Control(country, ch);
            double v = (total > 0 ? reach / total : 0) * info.Availability(country, ch)
                * (foreign ? (1 - ctrl) * info.Definition.Channels[ch].Foreign : 0.8 + 0.4 * ctrl);
            if (v > top) { top = v; best = ch; }
        }
        return best;
    }

    /// <summary>Governments a leader dislikes enough to work against in secret: the two it sees worst, if below −0.5.</summary>
    public static IEnumerable<(int Target, double Opinion)> OperationTargets(WorldState world, int country)
    {
        var dip = world.Diplomacy;
        if (!dip.Definition.IsActor(country)) return [];
        return dip.Definition.Actors.Where(x => x != country && world.Society.Has(x) && world.Politics.Has(x))
            .Select(x => (x, dip.Opinion(country, x))).Where(x => x.Item2 < -0.5)
            .OrderBy(x => x.Item2).ThenBy(x => x.x).Take(2).ToList();
    }

    /// <summary>
    /// How well a policy or action suits these views: what its approval effects would do to a
    /// person who thinks like the leader. Uses the data's own effects, nothing extra.
    /// </summary>
    public static double Fit(IEnumerable<EffectSpec> effects, IReadOnlyList<double> ideology)
    {
        double fit = 0;
        foreach (var e in effects)
            if (e.Stat == Stat.Approval)
                fit += e.Lean[0] * ideology[0] + e.Lean[1] * ideology[1] + e.Lean[2] * ideology[2];
        return fit;
    }

    /// <summary>How well moving a policy from one level to another suits these views.</summary>
    public static double Fit(Policy policy, int from, int to, IReadOnlyList<double> ideology)
        => Fit(policy.Levels[to].Effects, ideology) - Fit(policy.Levels[from].Effects, ideology);
}
