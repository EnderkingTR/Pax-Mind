using PaxMind.Core.Politics;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Diplomacy;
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
            var next = EconomyModel.Next(w.Economy.Start(c.Index), now, cost, growth, o.BuildingInflation, EconomyModel.LastingOf(w, c.Index));
            Assert.Equal(now.Settled + (o.SteadyPolicy + o.SteadyBudget - now.Settled) / 36, next.Settled, 9);
            Assert.Equal(now.Unemployment + EconomyModel.Rate * (o.UnemploymentTarget - now.Unemployment), next.Unemployment, 9);
            Assert.Equal(now.Idle + (o.JobsPolicy - now.Idle) / 60, next.Idle, 9);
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
        // trend growth, a little slower as the country gets richer, less what the protests cost
        Assert.Equal(start.Trend + EconomyModel.CatchUp(e) - Stability.ProtestDrag * sim.World.Society.MeanProtest(tur), e.Growth, 1);
        Assert.InRange(EconomyModel.CatchUp(e), -0.3, -0.05);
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

    private static Indicators Settled(CountryEconomy s, int years, double cost, double steady, double jobs = 0)
    {
        var now = new Indicators(s.Gdp, s.Growth, s.Inflation, s.Unemployment, s.Debt, -s.Balance, 0, s.Gdp);
        for (int m = 0; m < years * 12; m++) now = EconomyModel.Next(s, now, cost, 0, 0, new(steady, jobs));
        return now;
    }

    [Fact]
    public void An_independent_bank_wears_high_inflation_down_for_good_and_costs_growth_first()
    {
        var s = TestMap.NewWorld().Economy.Start(Country("TUR"));
        var (left, bank) = (Settled(s, 1, 0, 0), Settled(s, 1, 0, 0.5));
        Assert.InRange(bank.Growth, left.Growth - 1.5, left.Growth - 0.3);
        Assert.InRange(bank.Inflation, s.Inflation - 7, s.Inflation - 2); // no miracle in a year
        Assert.InRange(Settled(s, 10, 0, 0.5).Inflation, s.Inflation * 0.5, s.Inflation * 0.65);
        Assert.InRange(Settled(s, 25, 0, 0.5).Growth - Settled(s, 25, 0, 0).Growth, -0.1, 0.1); // the cost passes, the gain stays
    }

    [Fact]
    public void A_tight_budget_lasts_only_if_it_is_kept_and_a_loose_one_costs_calm_prices()
    {
        var w = TestMap.NewWorld();
        var tur = w.Economy.Start(Country("TUR"));
        Assert.InRange(Settled(tur, 10, -2, 0).Inflation, tur.Inflation - 9, tur.Inflation - 5);
        var chl = w.Economy.Start(Country("CHL"));
        Assert.InRange(Settled(chl, 10, 0, -0.5).Inflation, chl.Inflation + 4, chl.Inflation + 6); // the bank under orders
        Assert.Equal(chl.Inflation, Settled(chl, 10, 0, 0).Inflation, 0);
        Assert.True(Settled(chl, 30, 0, 0.5).Inflation > 1, "calm prices do not fall further");
    }

    [Fact]
    public void Schools_and_labour_law_wear_unemployment_down_slowly_and_neglect_lifts_it()
    {
        var w = TestMap.NewWorld();
        var zaf = w.Economy.Start(Country("ZAF"));
        double Gain(CountryEconomy s, int years, double jobs) => Settled(s, years, 0, 0).Unemployment - Settled(s, years, 0, 0, jobs).Unemployment;
        Assert.InRange(Gain(zaf, 1, 0.4), 0.3, 2.5); // slower than prices
        Assert.InRange(Gain(zaf, 25, 0.4), 0.38 * (zaf.Unemployment - 4), 0.41 * (zaf.Unemployment - 4));
        var jpn = w.Economy.Start(Country("JPN"));
        Assert.Equal(0, Gain(jpn, 25, 0.4), 9); // everyone who looks finds work already
        Assert.InRange(Gain(jpn, 25, -0.2), -1.05, -0.9);
    }

    [Fact]
    public void Business_builds_when_courted_and_holds_back_when_hurt()
    {
        var w = TestMap.NewWorld();
        int c = Country("TUR");
        double usual = w.Politics.EliteBaseLoyalty(c, EliteKind.Business);
        Assert.Equal(0, EconomyModel.Investment(w, c), 9);
        double before = EconomyModel.Explain(w, c).GrowthTarget;
        w.Politics.SetLoyalty(c, EliteKind.Business, usual - 0.2);
        double hurt = EconomyModel.Investment(w, c);
        Assert.InRange(hurt, -0.8, -0.1);
        Assert.Equal(before + hurt, EconomyModel.Explain(w, c).GrowthTarget, 9);
        w.Politics.SetLoyalty(c, EliteKind.Business, usual + 0.2);
        Assert.Equal(-hurt, EconomyModel.Investment(w, c), 9);
    }

    [Theory] // a choice every leader makes the same way is no choice
    [InlineData("minimum_wage")]
    [InlineData("corporate_tax")]
    [InlineData("wealth_tax")]
    public void Leaders_disagree_about(string policy)
    {
        var w = TestMap.NewWorld();
        var p = w.Politics.Definition.FindPolicy(policy)!;
        int raise = 0, lower = 0, canLower = 0, all = 0;
        foreach (var c in w.Map.Countries.Where(c => w.Politics.Has(c.Index) && w.Society.Has(c.Index)))
        {
            int from = p.StartLevel(c.Index);
            double least = LeaderBrain.ThresholdFor(w.Politics.LeaderOf(c.Index)!);
            bool Wants(int to) => LeaderBrain.Weigh(w, c.Index, 0, [(p, to)], actions: false)[0].Utility > least;
            if (from + 1 < p.Levels.Count) { all++; if (Wants(from + 1)) raise++; }
            if (from > 0) { canLower++; if (Wants(from - 1)) lower++; }
        }
        Assert.True(raise > 0.08 * all && raise < 0.6 * all && lower > 0.02 * canLower, $"{raise} of {all} would raise it, {lower} of {canLower} would lower it");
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

    private static Indicators Years(CountryEconomy s, int years, double cost = 0, double growth = 0)
    {
        var now = new Indicators(s.Gdp, s.Growth, s.Inflation, s.Unemployment, s.Debt, -s.Balance, 0, s.Gdp);
        for (int m = 0; m < years * 12; m++) now = EconomyModel.Next(s, now, cost, growth);
        return now;
    }

    [Fact]
    public void No_economy_runs_away_in_three_hundred_years()
    {
        var w = TestMap.NewWorld();
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable))
        {
            var s = w.Economy.Start(c.Index);
            foreach (var (cost, growth) in new[] { (0.0, 0.0), (15.0, -10.0), (-15.0, 5.0) }) // idle, reckless in a siege, a miser
            {
                var e = Years(s, 300, cost, growth);
                Assert.True(double.IsFinite(e.Gdp) && e.Gdp > 0 && double.IsFinite(e.Inflation), c.Tag);
                Assert.InRange(e.Growth, -25, 25);
                Assert.True(e.Gdp < 100 * e.Norm, $"{c.Tag} is {e.Gdp / e.Norm:F0} times ahead of the world's pace");
                Assert.InRange(e.Debt, 0, 2 * EconomyModel.DefaultAt(s));
            }
        }
    }

    [Fact]
    public void A_spendthrift_first_cuts_then_defaults_and_nobody_lends_for_three_years()
    {
        int dza = Country("DZA");
        var s = TestMap.NewWorld().Economy.Start(dza);
        var now = new Indicators(s.Gdp, s.Growth, s.Inflation, s.Unemployment, s.Debt, -s.Balance, 0, s.Gdp);
        bool cutFirst = false;
        for (int m = 0; m < 600 && now.Closed == 0; m++)
        {
            cutFirst |= now.Cuts > 1;
            var next = EconomyModel.Next(s, now, 2, 0);
            if (next.Closed > 0) Assert.True(next.Debt < 0.6 * now.Debt, "half the debt is written off");
            now = next;
        }
        Assert.True(cutFirst);
        Assert.Equal(EconomyModel.ClosedMonths, now.Closed);
        for (int m = 0; m < 24; m++) now = EconomyModel.Next(s, now, 2, 0);
        Assert.True(now.Deficit < 3, $"with no lenders the budget is nearly balanced: {now.Deficit:F1}");
    }

    [Fact]
    public void Good_policy_makes_a_country_richer_but_not_faster_for_ever()
    {
        var s = TestMap.NewWorld().Economy.Start(Country("POL"));
        Assert.True(Years(s, 30, growth: 1).Gdp > 1.2 * Years(s, 30).Gdp);
        // debt comes to rest in long waves, so compare eighty years, not a day
        double Pace(double growth) => 100 * (Math.Pow(Years(s, 240, growth: growth).Gdp / Years(s, 160, growth: growth).Gdp, 1 / 80.0) - 1);
        Assert.InRange(Pace(1) - Pace(0), -0.05, 0.05);
    }

    [Fact]
    public void Many_sanctions_hurt_but_cannot_erase_an_economy()
    {
        var w = TestMap.NewWorld();
        int afg = Country("AFG");
        foreach (int x in w.Diplomacy.Definition.Actors)
            if (x != afg) w.Diplomacy.SetSanction(x, afg, true);
        Assert.InRange(w.Diplomacy.EconomicEffects(afg).Growth, -DiplomacyTable.SanctionMost, -2);
    }
}
