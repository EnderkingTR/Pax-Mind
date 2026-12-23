using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Economy;
using PaxMind.Core.Systems;
using PaxMind.Core.Modifiers;

namespace PaxMind.Core.Tests;

public class EconomyTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim() => new(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false, KeepJournal = true, BlocBills = false });

    private static void Run(Simulation sim, int days)
    {
        for (int d = 0; d < days; d++) sim.Tick();
    }

    [Fact]
    public void Every_playable_country_starts_with_a_plausible_economy()
    {
        var w = TestMap.NewWorld();
        foreach (var c in TestMap.Get().Countries)
        {
            Assert.Equal(c.Playable, w.Economy.Has(c.Index));
            if (!c.Playable) continue;
            var e = w.Economy.Of(c.Index);
            Assert.InRange(e.Gdp, 0.03, 35000);
            Assert.InRange(e.Inflation, -7, 300); // Venezuela
            Assert.InRange(e.Unemployment, 0, 60);
            Assert.Equal(-w.Economy.Start(c.Index).Balance, e.Deficit, 9);
        }
        int tur = Country("TUR");
        Assert.True(w.Economy.Of(tur).Gdp > 1000, "Turkey's GDP is over a trillion dollars");
        Assert.True(w.Economy.Of(tur).Inflation > 20);
    }

    [Fact]
    public void Causes_and_outlook_add_up_to_what_the_model_does()
    {
        var sim = new Simulation(TestMap.NewWorld(), 7, new SimulationOptions { Parallel = false });
        for (int c = 0; c < sim.World.Map.CountryCount; c++)
            if (sim.World.Politics.Has(c)) sim.SetBrain(c, new LeaderBrain());
        Run(sim, 500);
        var w = sim.World;
        int changed = 0;
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable))
        {
            var (cost, growth) = EconomyModel.PolicyEffects(w, c.Index);
            var causes = EconomyModel.Causes(w, c.Index);
            changed += causes.Count;
            Assert.Equal(cost, causes.Sum(x => x.Cost), 9);
            Assert.Equal(growth, causes.Sum(x => x.Growth), 9);

            var now = w.Economy.Of(c.Index);
            var o = EconomyModel.Explain(w, c.Index);
            var next = EconomyModel.Next(w.Economy.Start(c.Index), now, cost, growth, o.BuildingInflation);
            Assert.Equal(o.Deficit, next.Deficit, 9);
            Assert.Equal(now.Growth + EconomyModel.Rate * (o.GrowthTarget - now.Growth), next.Growth, 9);
            Assert.Equal(now.Inflation + EconomyModel.Rate * (o.InflationTarget - now.Inflation), next.Inflation, 9);

            // one entry a month on top of the start
            Assert.InRange(w.Economy.Past(c.Index).Count, 16, 18);
            Assert.Equal(now, w.Economy.Past(c.Index)[^1]);
        }
        Assert.True(changed > 30, $"only {changed} causes in play");
    }

    [Fact]
    public void Left_alone_the_economy_keeps_its_prices_and_drifts_to_trend_growth()
    {
        int tur = Country("TUR");
        var sim = NewSim();
        var start = sim.World.Economy.Start(tur);
        Run(sim, 730);
        var e = sim.World.Economy.Of(tur);
        Assert.InRange(e.Inflation, start.Inflation - 0.5, start.Inflation + 0.5); // only extra interest on new debt moves it
        // trend growth, less what the protests cost
        Assert.Equal(start.Trend - Stability.ProtestDrag * sim.World.Society.MeanProtest(tur), e.Growth, 1);
        Assert.True(e.Gdp > start.Gdp * 1.07, "two years of growth");
        Assert.DoesNotContain(sim.World.Modifiers.Of(tur), m => m.Source == "economy:inflation");
    }

    [Fact]
    public void A_costly_policy_raises_the_deficit_prices_and_debt_and_people_feel_the_prices()
    {
        int tur = Country("TUR");
        var with = NewSim();
        var without = NewSim();
        with.Commands.Submit(tur, new SetPolicy("fuel_subsidy", true));
        with.Commands.Submit(tur, new SetPolicy("wage_support", true));
        Run(with, 365);
        Run(without, 365);
        var a = with.World.Economy.Of(tur);
        var b = without.World.Economy.Of(tur);
        Assert.Equal(1.5, a.PolicyCost, 9);
        Assert.True(a.Deficit > b.Deficit + 1.4);
        Assert.True(a.Inflation > b.Inflation + 1, $"inflation {a.Inflation:F1} vs {b.Inflation:F1}");
        Assert.True(a.Debt > b.Debt);
        var prices = with.World.Modifiers.Of(tur).Where(m => m.Source.StartsWith("economy:inflation")).ToList();
        Assert.NotEmpty(prices);
        Assert.All(prices, m => Assert.True(m.Value < 0));
        Assert.Contains(prices, m => m.Target != CellSelector.All); // the old and the less educated feel it more
    }

    [Fact]
    public void Budget_pressure_makes_leaders_count_the_cost()
    {
        var w = TestMap.NewWorld();
        int gulf = Country("ARE"), greece = Country("GRC");
        Assert.Equal(1, LeaderBrain.BudgetPressure(w, gulf), 9);
        Assert.True(LeaderBrain.BudgetPressure(w, greece) > 2, "Greek debt is high");
        var housing = w.Politics.Definition.FindPolicy("housing_support")!; // off everywhere at the start
        double Budget(int c) => LeaderBrain.Weigh(w, c, 0, [(housing, 1)], actions: false).Single().Budget;
        Assert.True(Budget(greece) < Budget(gulf) * 2, "the same subsidy weighs more on Greece");
    }

    [Fact]
    public void Felt_economy_is_zero_at_the_start()
    {
        var w = TestMap.NewWorld();
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable))
            Assert.Empty(EconomyModel.Felt(w, c.Index, w.Economy.Of(c.Index), 0));
    }
}
