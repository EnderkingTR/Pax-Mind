using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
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
///   extra deficit (against the start) pushes inflation up, more so with high debt, and lifts growth a little
///   growth       drifts to trend + stimulus + policy effects - drag from debt and inflation above the start
///   unemployment follows growth (Okun's law)
///   debt         grows with the deficit, shrinks as GDP grows and prices rise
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
    private const double DebtDrag = 0.03, DebtDragFrom = 60;          // growth points lost per debt point above max(start, 60)
    private const double InflationDrag = 0.05, InflationDragFrom = 5; // per inflation point above max(start, 5)
    private const double Okun = 0.4;                    // unemployment points per growth point below trend
    private const double ExtraInterest = 0.05;          // yearly interest on debt added since the start
    private const double ErodingInflationCap = 8;       // much of a high-inflation country's debt is in dollars

    // What people feel, per point of change against the start (approval on the 0..1 scale).
    private const double FeltInflation = -0.008, FeltUnemployment = -0.015, FeltGrowth = 0.008;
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
            + Buildings.Construction.GrowthOf(world, country));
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
        return causes;
    }

    /// <summary>What the economy itself adds on top of <see cref="Causes"/>, and where all of it leads.</summary>
    /// <param name="Interest">Interest on debt added since the start, % of GDP.</param>
    /// <param name="Deficit">Next month's deficit, % of GDP.</param>
    /// <param name="GrowthTarget">Growth the economy is moving towards; <paramref name="Stimulus"/> and the drags are parts of it.</param>
    public readonly record struct Outlook(double Interest, double Deficit, double Stimulus, double DebtDrag, double InflationDrag,
        double GrowthTarget, double DeficitInflation, double BuildingInflation, double InflationTarget);

    /// <summary>The same sums as <see cref="Next"/>, taken apart for the player.</summary>
    public static Outlook Explain(WorldState world, int country)
    {
        var s = world.Economy.Start(country);
        var now = world.Economy.Of(country);
        var (cost, growth) = PolicyEffects(world, country);
        double interest = ExtraInterest * Math.Max(0, now.Debt - s.Debt);
        double deficit = s.Spending + cost + interest - s.Revenue, extra = deficit + s.Balance;
        double stimulus = StimulusGrowth * extra;
        double debt = -DebtDrag * Math.Max(0, now.Debt - Math.Max(s.Debt, DebtDragFrom));
        double prices = -InflationDrag * Math.Max(0, now.Inflation - Math.Max(s.Inflation, InflationDragFrom));
        double fromDeficit = (StimulusInflation + StimulusInflationDebt * now.Debt / 100) * extra;
        double fromBuildings = Buildings.Construction.InflationOf(world, country);
        return new Outlook(interest, deficit, stimulus, debt, prices, s.Trend + stimulus + growth + debt + prices,
            fromDeficit, fromBuildings, Math.Max(-1, s.Inflation + fromBuildings + fromDeficit));
    }

    /// <summary>The economy one month on. <paramref name="policyInflation"/>: points buildings add to prices (§6.18).</summary>
    public static Indicators Next(CountryEconomy s, Indicators now, double policyCost, double policyGrowth, double policyInflation = 0)
    {
        double deficit = s.Spending + policyCost + ExtraInterest * Math.Max(0, now.Debt - s.Debt) - s.Revenue;
        double stimulus = deficit + s.Balance; // extra deficit against the start
        double inflationTarget = Math.Max(-1, s.Inflation + policyInflation + (StimulusInflation + StimulusInflationDebt * now.Debt / 100) * stimulus);
        double growthTarget = s.Trend + StimulusGrowth * stimulus + policyGrowth
            - DebtDrag * Math.Max(0, now.Debt - Math.Max(s.Debt, DebtDragFrom))
            - InflationDrag * Math.Max(0, now.Inflation - Math.Max(s.Inflation, InflationDragFrom));

        double growth = now.Growth + Rate * (growthTarget - now.Growth);
        double inflation = now.Inflation + Rate * (inflationTarget - now.Inflation);
        double unemploymentTarget = Math.Max(0.5, s.Unemployment - Okun * (growth - s.Trend));
        double unemployment = now.Unemployment + Rate * (unemploymentTarget - now.Unemployment);
        double nominal = Math.Max(-10, growth + Math.Min(inflation, ErodingInflationCap));
        double debt = Math.Max(0, now.Debt + deficit / 12 - now.Debt * nominal / 1200);
        return new Indicators(now.Gdp * (1 + growth / 1200), growth, inflation, unemployment, debt, deficit, policyCost);
    }

    /// <summary>Moves a country's economy one month and refreshes what people feel of it.</summary>
    internal static void Step(WorldState world, int country)
    {
        var eco = world.Economy;
        if (!eco.Has(country) || !world.Politics.Has(country)) return;
        var (cost, growth) = PolicyEffects(world, country);
        eco.Now[country] = Next(eco.Start(country), eco.Now[country], cost, growth, Buildings.Construction.InflationOf(world, country));
        eco.Record(country);

        var mods = world.Modifiers.ListOf(country);
        mods.RemoveAll(m => m.Source.StartsWith(SourcePrefix, StringComparison.Ordinal));
        mods.AddRange(Felt(world, country, eco.Now[country], world.Day));
    }

    /// <summary>
    /// Average indicators over the next <paramref name="months"/> months if the policies in force
    /// cost <paramref name="cost"/> and change growth by <paramref name="growth"/>: a leader's forecast.
    /// </summary>
    public static Indicators Forecast(WorldState world, int country, double cost, double growth, int months)
    {
        var s = world.Economy.Start(country);
        var now = world.Economy.Of(country);
        double cheaper = Buildings.Construction.InflationOf(world, country);
        double g = 0, infl = 0, unemp = 0, debt = 0, deficit = 0;
        for (int m = 0; m < months; m++)
        {
            now = Next(s, now, cost, growth, cheaper);
            g += now.Growth;
            infl += now.Inflation;
            unemp += now.Unemployment;
            debt += now.Debt;
            deficit += now.Deficit;
        }
        return new Indicators(now.Gdp, g / months, infl / months, unemp / months, debt / months, deficit / months, cost);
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

        Add("growth", "Büyüme", Math.Clamp(FeltGrowth * (now.Growth - s.Growth), -0.06, 0.06), CellSelector.All);
        return mods;
    }

    private static readonly double[] NoLean = [0, 0, 0];
}
