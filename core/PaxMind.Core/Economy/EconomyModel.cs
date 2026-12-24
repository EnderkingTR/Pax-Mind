using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Economy;

/// <summary>
/// The monthly economy system (§6.9): moves growth, inflation, unemployment, the budget and debt,
/// then turns what people feel (prices, jobs, growth) into opinion modifiers.
/// </summary>
public sealed class EconomySystem : ISystem
{
    public string Name => "economy";

    public Schedule Schedule => Schedule.Monthly;

    public void Update(WorldState world, in SystemContext ctx, int country) => EconomyModel.Step(world, country);
}

/// <summary>
/// The economy model. Deliberately small: a handful of numbers per country and a few links
/// between them, so a player can follow cause and effect. All numbers are a draft.
///
///   deficit      = spending + policy costs + extra interest - revenue
///   extra deficit (against the start) pushes inflation up, more so with high debt, and lifts growth a little,
///                until the economy gets used to it
///   settled      the inflation prices go back to is no fixed fate: an independent central bank and a budget
///                kept tighter than at the start wear it down over years, the opposite lifts it (§6.9.2)
///   growth       drifts to trend + stimulus + policy effects - drag from debt and inflation above the start
///   unemployment follows growth (Okun's law) around a settled rate, which schools and labour law move
///                over years (§6.9.3)
///   debt         grows with the deficit, shrinks as GDP grows and prices rise
///   cuts         high debt forces spending down; too high and the country stops paying (§6.9.1)
///   investment   business that is more loyal than usual builds more, business that is hurt holds back (§6.9.4)
///   catching up  growth slows as a country gets rich, so policies and buildings lift how rich it
///                ends up, not how fast it grows for ever
///
/// People judge the economy against how it was at the start: worse prices, fewer jobs, slower
/// growth than in 2027 lower approval. Who feels what: prices hit the less educated and the old
/// hardest, lost jobs the young.
/// </summary>
public static class EconomyModel
{
    /// <summary>Share of the gap to the target closed in a month.</summary>
    public const double Rate = 1 / 6.0;

    private const double StimulusGrowth = 0.3;          // growth points per point of GDP of extra deficit
    private const double StimulusInflation = 0.8;       // inflation points per point of extra deficit...
    private const double StimulusInflationDebt = 1.0;   // ...plus this per 100% of GDP of debt
    private const double UsualRate = 1 / 36.0;          // how fast the economy gets used to a new budget
    private const double DebtDrag = 0.02, DebtDragFrom = 60;          // growth points lost per debt point above max(start, 60)
    private const double InflationDrag = 0.05, InflationDragFrom = 5; // per inflation point above max(start, 5)
    private const double Okun = 0.4;                    // unemployment points per growth point below trend
    private const double ExtraInterest = 0.05;          // yearly interest on debt added since the start
    private const double ErodingInflationCap = 8;       // much of a high-inflation country's debt is in dollars

    // Growth slows as a country gets rich (§6.9.1): points per e-fold of output above the pace of the world.
    public const double WorldPace = 1.2;                // % a year
    public const double CatchUpPull = 3;
    private const double MostRecovery = 8, MostSlowing = 20;

    // The inflation prices go back to (§6.9.2) moves with what people have learnt to expect.
    private const double NormalInflation = 3;           // what a trusted money still loses a year
    private const double SettleRate = 1 / 36.0;         // how fast people change their minds
    private const double BudgetSteady = 0.12;           // steadiness per point of GDP the usual budget is tighter than at the start
    private const double MostSteady = 0.9, LeastSteady = -1; // share of the inflation above normal that can go, or come
    private const double LoosePrices = 10;              // where prices were calm, losing all steadiness costs this many points
    private const double DisinflationGrowth = 0.15, MostDisinflation = 1.5; // growth points lost per point a year the settled inflation falls

    // So does the unemployment the country goes back to (§6.9.3), more slowly: skills and habits of hiring.
    private const double NormalIdle = 4;                // % between jobs even where work is easy to find
    private const double JobsRate = 1 / 60.0;
    private const double MostJobs = 0.7;                // share of the unemployment above normal that can go
    private const double LooseJobs = 5;                 // where few were out of work, the worst policies cost this many points

    // Owners who trust the government build; owners who feel robbed wait, or take their money abroad (§6.9.4).
    private const double InvestGrowth = 4;              // growth points per point of loyalty (0..1), times the weight of business
    private const double MostInvestment = 1;

    // Debt has an end (§6.9.1): first cuts, then default.
    private const double CutsFromDebt = 90, CutsAboveStart = 30, CutsPerDebt = 0.1, CutsRate = 1 / 24.0, MostCuts = 15;
    private const double DefaultAbove = 100, Haircut = 0.5, DefaultGrowth = -4, ClosedDeficit = 1;
    public const int ClosedMonths = 36;

    // What people feel, per point of change against the start (approval on the 0..1 scale).
    private const double FeltInflation = -0.008, FeltUnemployment = -0.015, FeltGrowth = 0.008, FeltCuts = -0.01, FeltDefault = -0.08;
    private const double Hardest = 0.5, YoungJobs = 0.6, Smallest = 0.002;

    /// <summary>Source key prefix of the modifiers the economy adds.</summary>
    public const string SourcePrefix = "economy:";

    /// <summary>
    /// Yearly cost (% of GDP) and growth effect (points) of what the government does: the policies
    /// in force and the actions still being paid for (§6.11). Protests cost growth too.
    /// </summary>
    public static (double Cost, double Growth) PolicyEffects(WorldState world, int country)
    {
        double cost = world.Politics.ActionCost(country, world.Day);
        double growth = world.Society.Has(country) ? -Systems.Stability.ProtestDrag * world.Society.MeanProtest(country) : 0;
        // relative to the start: the budget data already pays for the status quo (§6.13)
        foreach (var p in world.Politics.Definition.Policies)
        {
            int level = world.Politics.PolicyLevel(country, p.Index), start = p.StartLevel(country);
            if (level == start) continue;
            cost += p.Levels[level].Cost - p.Levels[start].Cost;
            growth += p.Levels[level].Growth - p.Levels[start].Growth;
        }
        // aid, trade and sanctions, also against the start (§6.14)
        var (foreignCost, foreignGrowth) = world.Diplomacy.EconomicEffects(country);
        // secret operations abroad are paid from the budget too (§7.2), mobilisations and clashes (§6.15)
        // and wars, with their reparations (§6.16)
        return (cost + foreignCost + world.Information.CostOf(country) + world.Crises.CostOf(country) + Conflict.Wars.CostOf(world, country)
            + Military.Armies.CostOf(world, country) + Buildings.Construction.CostOf(world, country), // and construction (§6.18)
            growth + foreignGrowth + world.Crises.GrowthOf(country, world.Day) + Conflict.Wars.GrowthOf(world, country) + Military.Armies.GrowthOf(world, country)
            + Buildings.Construction.GrowthOf(world, country) + Investment(world, country));
    }

    /// <summary>
    /// Growth points business adds by investing more than usual, or takes away by holding back (§6.9.4):
    /// its loyalty against where it settles when nothing pushes it, times its weight in the country.
    /// </summary>
    public static double Investment(WorldState world, int country)
        => world.Politics.HasElite(country, EliteKind.Business)
            ? InvestmentFor(world, country, world.Politics.EliteLoyalty(country, EliteKind.Business) - world.Politics.EliteBaseLoyalty(country, EliteKind.Business)) : 0;

    /// <summary>The same for a given distance from the usual loyalty.</summary>
    public static double InvestmentFor(WorldState world, int country, double loyalty)
        => Math.Clamp(InvestGrowth * world.Politics.ElitePower(country, EliteKind.Business) * loyalty, -MostInvestment, MostInvestment);

    /// <summary>
    /// What policies do that builds up over years, against the start: how much steadier they made the money
    /// (§6.9.2) and how much easier they made finding work (§6.9.3). Each is the share of what is above
    /// normal that wears off because of them; negative = it gets worse.
    /// </summary>
    public readonly record struct Lasting(double Steady, double Jobs)
    {
        public static Lasting operator +(Lasting a, Lasting b) => new(a.Steady + b.Steady, a.Jobs + b.Jobs);
    }

    /// <summary>What moving a policy from one level to another adds to <see cref="Lasting"/>.</summary>
    public static Lasting Change(Policy p, int from, int to) => new(p.Levels[to].Steady - p.Levels[from].Steady, p.Levels[to].Jobs - p.Levels[from].Jobs);

    public static Lasting LastingOf(WorldState world, int country)
    {
        var sum = new Lasting();
        foreach (var p in world.Politics.Definition.Policies) sum += Change(p, p.StartLevel(country), world.Politics.PolicyLevel(country, p.Index));
        return sum;
    }

    /// <summary>Where the settled inflation is heading, in points against the start, by its two causes.</summary>
    private static (double Policy, double Budget) SettlesAt(CountryEconomy s, double steady, double usual)
    {
        double budget = -BudgetSteady * usual, sum = steady + budget;
        if (sum == 0) return (0, 0); // they cancel out
        double move = Worn(s.Inflation, NormalInflation, LoosePrices, Math.Clamp(sum, LeastSteady, MostSteady));
        return (move * steady / sum, move * budget / sum);
    }

    /// <summary>Where the settled unemployment is heading, in points against the start.</summary>
    private static double JobsSettleAt(CountryEconomy s, double jobs) => Worn(s.Unemployment, NormalIdle, LooseJobs, Math.Clamp(jobs, LeastSteady, MostJobs));

    /// <summary>Points off a rate if this share of what is above normal goes; if negative, points on top, <paramref name="loose"/> at least for the whole share.</summary>
    private static double Worn(double start, double normal, double loose, double share)
    {
        double above = Math.Max(0, start - normal);
        return share >= 0 ? -share * above : -share * Math.Max(above, loose);
    }

    /// <summary>
    /// Points of settled inflation the country could shed in this many years with the steadiest policies
    /// and a budget <paramref name="tighter"/> points of GDP tighter: what a goal may ask for (§5.3).
    /// </summary>
    public static double SettledRoom(WorldState world, int country, double years, double tighter)
    {
        double steady = world.Politics.Definition.Policies.Sum(p => p.Levels.Max(l => l.Steady) - p.Levels[p.StartLevel(country)].Steady);
        var (policy, budget) = SettlesAt(world.Economy.Start(country), steady, -tighter);
        return Math.Max(0, world.Economy.Of(country).Settled - policy - budget) * (1 - Math.Pow(1 - SettleRate, years * 12));
    }

    /// <summary>The same for the settled unemployment, with every policy that makes work easier to find.</summary>
    public static double JobsRoom(WorldState world, int country, double years)
    {
        double jobs = world.Politics.Definition.Policies.Sum(p => p.Levels.Max(l => l.Jobs) - p.Levels[p.StartLevel(country)].Jobs);
        return Math.Max(0, world.Economy.Of(country).Idle - JobsSettleAt(world.Economy.Start(country), jobs)) * (1 - Math.Pow(1 - JobsRate, years * 12));
    }

    /// <summary>
    /// <see cref="PolicyEffects"/> cause by cause, for the player: "policy:KEY" for each policy changed since
    /// the start, then actions, protest, foreign, operations, crises, wars, army and buildings.
    /// Slower, so leaders use the sum.
    /// </summary>
    public static List<(string Key, double Cost, double Growth)> Causes(WorldState world, int country)
    {
        var causes = new List<(string, double, double)>();
        void Add(string key, double cost, double growth)
        {
            if (cost != 0 || growth != 0) causes.Add((key, cost, growth));
        }
        foreach (var p in world.Politics.Definition.Policies)
        {
            var (now, start) = (p.Levels[world.Politics.PolicyLevel(country, p.Index)], p.Levels[p.StartLevel(country)]);
            Add($"policy:{p.Key}", now.Cost - start.Cost, now.Growth - start.Growth);
        }
        Add("actions", world.Politics.ActionCost(country, world.Day), 0);
        Add("protest", 0, world.Society.Has(country) ? -Systems.Stability.ProtestDrag * world.Society.MeanProtest(country) : 0);
        var (foreignCost, foreignGrowth) = world.Diplomacy.EconomicEffects(country);
        Add("foreign", foreignCost, foreignGrowth);
        Add("operations", world.Information.CostOf(country), 0);
        Add("crises", world.Crises.CostOf(country), world.Crises.GrowthOf(country, world.Day));
        Add("wars", Conflict.Wars.CostOf(world, country), Conflict.Wars.GrowthOf(world, country));
        Add("army", Military.Armies.CostOf(world, country), Military.Armies.GrowthOf(world, country));
        Add("buildings", Buildings.Construction.CostOf(world, country), Buildings.Construction.GrowthOf(world, country));
        Add("investment", 0, Investment(world, country));
        return causes;
    }

    /// <summary>What the economy itself adds on top of <see cref="Causes"/>, and where all of it leads.</summary>
    /// <param name="Interest">Interest on debt added since the start, % of GDP.</param>
    /// <param name="Cuts">Spending cut because of the debt next month, % of GDP.</param>
    /// <param name="Deficit">Next month's deficit, % of GDP.</param>
    /// <param name="CatchUp">Growth lost by getting rich, or won back by a country that fell behind.</param>
    /// <param name="Default">Growth lost in the year after the country stopped paying its debt.</param>
    /// <param name="Extra">The deficit against the start, without the interest.</param>
    /// <param name="Disinflation">Growth lost while the settled inflation is being worn down, or won while it is let go.</param>
    /// <param name="SteadyPolicy">Where policies are taking the settled inflation, points against the start; <paramref name="SteadyBudget"/> likewise.</param>
    /// <param name="JobsPolicy">Where policies are taking the settled unemployment, points against the start.</param>
    /// <param name="JobsGrowth">Points of unemployment growth adds now, being slower (or faster) than usual.</param>
    /// <param name="GrowthTarget">Growth the economy is moving towards; <paramref name="Stimulus"/> and the drags are parts of it.</param>
    public readonly record struct Outlook(double Interest, double Cuts, double Deficit, double Stimulus, double CatchUp, double Default,
        double DebtDrag, double InflationDrag, double GrowthTarget, double DeficitInflation, double BuildingInflation, double InflationTarget, double Extra,
        double Disinflation, double SteadyPolicy, double SteadyBudget, double JobsPolicy,
        double JobsGrowth, double UnemploymentTarget);

    /// <summary>The sums behind <see cref="Next"/>, taken apart for the player.</summary>
    public static Outlook Explain(WorldState world, int country)
    {
        var (cost, growth) = PolicyEffects(world, country);
        return Look(world.Economy.Start(country), world.Economy.Of(country), cost, growth, Buildings.Construction.InflationOf(world, country), LastingOf(world, country));
    }

    /// <summary>Debt from which the government has to cut spending, % of GDP.</summary>
    public static double CutsFrom(CountryEconomy s) => Math.Max(CutsFromDebt, s.Debt + CutsAboveStart);

    /// <summary>Debt the country can no longer pay, % of GDP.</summary>
    public static double DefaultAt(CountryEconomy s) => CutsFrom(s) + DefaultAbove;

    /// <summary>
    /// Growth points for being behind or ahead of the pace of the world (§6.9.1): a country that has
    /// grown much faster than it slows down, one that fell far behind recovers.
    /// </summary>
    public static double CatchUp(Indicators now) => now.Norm <= 0 || now.Gdp <= 0 ? 0 : Math.Clamp(CatchUpPull * Math.Log(now.Norm / now.Gdp), -MostSlowing, MostRecovery);

    private static Outlook Look(CountryEconomy s, Indicators now, double policyCost, double policyGrowth, double policyInflation, Lasting lasting)
    {
        double interest = ExtraInterest * Math.Max(0, now.Debt - s.Debt);
        double wanted = s.Spending + policyCost + interest - s.Revenue; // before cuts
        // lenders grow wary as the debt climbs; after a default nobody lends
        double must = now.Closed > 0 ? wanted - ClosedDeficit : Math.Min(CutsPerDebt * (now.Debt - CutsFrom(s)), wanted);
        double cuts = now.Cuts + (now.Closed > 0 ? Rate : CutsRate) * (Math.Clamp(must, 0, MostCuts) - now.Cuts);
        double deficit = wanted - cuts;
        double fresh = deficit - interest + s.Balance; // against the start; interest goes to lenders, not to shops
        double extra = fresh - now.Usual;
        double stimulus = StimulusGrowth * extra, catchUp = CatchUp(now), closed = now.Closed > ClosedMonths - 12 ? DefaultGrowth : 0;
        double debt = -DebtDrag * Math.Max(0, now.Debt - Math.Max(s.Debt, DebtDragFrom));
        double prices = -InflationDrag * Math.Max(0, now.Inflation - Math.Max(s.Inflation, InflationDragFrom));
        double fromDeficit = (StimulusInflation + StimulusInflationDebt * Math.Min(now.Debt, 200) / 100) * extra;
        // workers and shops that expect high prices raise theirs; teaching them otherwise costs work for a while
        var (byPolicy, byBudget) = SettlesAt(s, lasting.Steady, now.Usual);
        double teaching = Math.Clamp(DisinflationGrowth * 12 * SettleRate * (byPolicy + byBudget - now.Settled), -MostDisinflation, MostDisinflation);
        double target = Math.Clamp(s.Trend + stimulus + policyGrowth + catchUp + closed + debt + prices + teaching, -25, 25);
        // jobs follow growth against what is usual for a country this rich
        double slack = -Okun * (now.Growth + Rate * (target - now.Growth) - s.Trend - catchUp);
        return new Outlook(interest, cuts, deficit, stimulus, catchUp, closed, debt, prices, target,
            fromDeficit, policyInflation, Math.Max(Math.Min(-1, s.Inflation), s.Inflation + now.Settled + policyInflation + fromDeficit), fresh,
            teaching, byPolicy, byBudget, JobsSettleAt(s, lasting.Jobs),
            slack, Math.Clamp(s.Unemployment + now.Idle + slack, 0.5, Math.Max(60, s.Unemployment)));
    }

    /// <summary>
    /// The economy one month on. <paramref name="policyInflation"/>: points buildings add to prices (§6.18);
    /// <paramref name="lasting"/>: see <see cref="LastingOf"/>.
    /// </summary>
    public static Indicators Next(CountryEconomy s, Indicators now, double policyCost, double policyGrowth, double policyInflation = 0, Lasting lasting = default)
    {
        var o = Look(s, now, policyCost, policyGrowth, policyInflation, lasting);
        double growth = now.Growth + Rate * (o.GrowthTarget - now.Growth);
        double inflation = now.Inflation + Rate * (o.InflationTarget - now.Inflation);
        double unemployment = now.Unemployment + Rate * (o.UnemploymentTarget - now.Unemployment);
        double nominal = Math.Max(-10, growth + Math.Min(inflation, ErodingInflationCap));
        double debt = Math.Max(0, now.Debt + o.Deficit / 12 - now.Debt * nominal / 1200);
        int closed = Math.Max(0, now.Closed - 1);
        if (closed == 0 && debt > DefaultAt(s))
        {
            debt *= 1 - Haircut;
            closed = ClosedMonths;
        }
        return new Indicators(now.Gdp * (1 + growth / 1200), growth, inflation, unemployment, debt, o.Deficit, policyCost,
            now.Norm * (1 + WorldPace / 1200), o.Cuts, closed, now.Usual + UsualRate * (o.Extra - now.Usual),
            now.Settled + SettleRate * (o.SteadyPolicy + o.SteadyBudget - now.Settled),
            now.Idle + JobsRate * (o.JobsPolicy - now.Idle));
    }

    /// <summary>Moves a country's economy one month and refreshes what people feel of it.</summary>
    internal static void Step(WorldState world, int country)
    {
        var eco = world.Economy;
        if (!eco.Has(country) || !world.Politics.Has(country)) return;
        var (cost, growth) = PolicyEffects(world, country);
        int closed = eco.Now[country].Closed;
        eco.Now[country] = Next(eco.Start(country), eco.Now[country], cost, growth, Buildings.Construction.InflationOf(world, country), LastingOf(world, country));
        eco.Record(country);
        if (eco.Now[country].Closed > closed)
            world.Events.Post(country, new WorldEvent(world.Day, country, EventKind.DebtDefault, "", Motive.Budget));

        var mods = world.Modifiers.ListOf(country);
        mods.RemoveAll(m => m.Source.StartsWith(SourcePrefix, StringComparison.Ordinal));
        mods.AddRange(Felt(world, country, eco.Now[country], world.Day));
    }

    /// <summary>
    /// Average indicators over the next <paramref name="months"/> months if the policies in force
    /// cost <paramref name="cost"/> and change growth by <paramref name="growth"/>: a leader's forecast. <paramref name="more"/>:
    /// what a new policy would add to <see cref="LastingOf"/>.
    /// </summary>
    public static Indicators Forecast(WorldState world, int country, double cost, double growth, int months, Lasting more = default)
    {
        var s = world.Economy.Start(country);
        var now = world.Economy.Of(country);
        double cheaper = Buildings.Construction.InflationOf(world, country);
        var lasting = LastingOf(world, country) + more;
        double g = 0, infl = 0, unemp = 0, debt = 0, deficit = 0, cuts = 0;
        for (int m = 0; m < months; m++)
        {
            now = Next(s, now, cost, growth, cheaper, lasting);
            g += now.Growth;
            infl += now.Inflation;
            unemp += now.Unemployment;
            debt += now.Debt;
            deficit += now.Deficit;
            cuts += now.Cuts;
        }
        return new Indicators(now.Gdp, g / months, infl / months, unemp / months, debt / months, deficit / months, cost, now.Norm, cuts / months, now.Closed, now.Usual, now.Settled, now.Idle);
    }

    /// <summary>The economy as people feel it, as modifiers: change against the start in prices, jobs and growth.</summary>
    public static List<Modifier> Felt(WorldState world, int country, Indicators now, int day)
    {
        var s = world.Economy.Start(country);
        var issues = world.Society.Definition.For(country)!.Opinion.Issues;
        int issue = -1;
        for (int i = 0; i < issues.Count; i++)
            if (issues[i].Key == "economy") issue = i;
        var mods = new List<Modifier>();

        void Add(string key, string label, double value, CellSelector who)
        {
            if (Math.Abs(value) < Smallest) return;
            mods.Add(new Modifier(SourcePrefix + key, label, Stat.Approval, value, NoLean, issue, who, day, 0, 1));
        }

        double prices = Math.Clamp(FeltInflation * (now.Inflation - s.Inflation), -0.12, 0.08);
        Add("inflation", "Enflasyon", prices, CellSelector.All);
        Add("inflation-low-education", "Enflasyon (düşük eğitimliler)", prices * Hardest, CellSelector.Only(SocietyAxis.Education, (int)Education.Low));
        Add("inflation-old", "Enflasyon (65 yaş üstü)", prices * Hardest, CellSelector.Only(SocietyAxis.Age, (int)AgeBand.Over65));

        double jobs = Math.Clamp(FeltUnemployment * (now.Unemployment - s.Unemployment), -0.10, 0.06);
        Add("unemployment", "İşsizlik", jobs, CellSelector.All);
        Add("unemployment-young", "İşsizlik (gençler)", jobs * YoungJobs, CellSelector.Only(SocietyAxis.Age, (int)AgeBand.From18To29));

        // nobody blames the leader because a rich country grows slower than a poor one
        Add("growth", "Büyüme", Math.Clamp(FeltGrowth * (now.Growth - s.Growth - Math.Min(0, CatchUp(now))), -0.06, 0.06), CellSelector.All);

        double cut = Math.Clamp(FeltCuts * now.Cuts, -0.1, 0);
        Add("cuts", "Kemer sıkma", cut, CellSelector.All);
        Add("cuts-low-education", "Kemer sıkma (düşük eğitimliler)", cut * Hardest, CellSelector.Only(SocietyAxis.Education, (int)Education.Low));
        Add("default", "Ödenmeyen borç", FeltDefault * now.Closed / ClosedMonths, CellSelector.All);
        return mods;
    }

    private static readonly double[] NoLean = [0, 0, 0];
}
