using System;
using System.Collections.Generic;
using System.Linq;
using PaxMind.Core;
using PaxMind.Core.Economy;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>The player's economy (TASARIM.md §12.13): how the numbers moved, and what moves them.</summary>
public partial class Main
{
    private const int TrendMonths = 60;

    /// <summary>
    /// At the left the numbers over time and what people feel of them; at the right the budget,
    /// growth and prices as accounts, cause by cause.
    /// </summary>
    private void DescribeOwnEconomy(Sheet sb, int country)
    {
        Sheet left = new(), right = new();
        EconomyPast(left, country);
        JobsAccount(left, country);
        EconomyAccounts(right, country);
        sb.Add(new SplitBlock(left, right, HalfText, HalfText));
    }

    /// <summary>Another country's economy, for the right panel: the same numbers, one under another.</summary>
    private void DescribeTheirEconomy(Sheet sb, int country)
    {
        EconomyPast(sb, country);
        EconomyAccounts(sb, country);
        JobsAccount(sb, country);
    }

    /// <summary>The numbers over time and what people feel of them.</summary>
    private void EconomyPast(Sheet left, int country)
    {
        var eco = World.Economy;
        var (e, s) = (eco.Of(country), eco.Start(country));
        var past = eco.Past(country).TakeLast(TrendMonths + 1).ToList();
        string faint = InkFaint.ToHtml(false);

        string gdp = e.Gdp >= 1000 ? $"{Dec(e.Gdp / 1000)} trilyon $" : $"{Thousands(e.Gdp)} milyar $";
        double perPerson = World.Society.Has(country) ? eco.GdpPerPerson(country, World.Society.Population(country)) : 0;
        left.Stats(2, new Figure("money", "GSYH", gdp, Tip("gdp")), new Figure("people", "Kişi başı", $"{Thousands(perPerson)} $", Tip("gdp")));
        Trend Line(string label, string tip, Func<Indicators, double> of, double start, double span, int mood, string more = "")
            => new(label, $"%{Dec(of(e))}", $"başta %{Dec(start)}{more}", Tip(tip), [.. past.Select(of)], start, span, mood);
        left.Head("Gidişat", null, past.Count > TrendMonths ? "son beş yıl" : "2027'den beri");
        left.Add(new TrendsBlock([
            Line("Büyüme", "growth", i => i.Growth, s.Growth, 2, Level(e.Growth - s.Growth, -0.3, 0.3)),
            Line("Enflasyon", "inflation", i => i.Inflation, s.Inflation, 4, Level(s.Inflation - e.Inflation, -0.5, 0.5)),
            Line("İşsizlik", "unemployment", i => i.Unemployment, s.Unemployment, 2, Level(s.Unemployment - e.Unemployment, -0.3, 0.3)),
            Line("Borç", "debt", i => i.Debt, s.Debt, 10, Level(s.Debt - e.Debt, -3, 3)),
        ]));

        var felt = EconomyModel.Felt(World, country, e, World.Day).Where(m => Math.Abs(m.Value) >= 0.0005).ToList();
        left.Head("Halk ne hissediyor", null, "onay, puan");
        if (felt.Count == 0) left.Append($"[color=#{faint}]2027 başına göre hissedilir bir değişiklik yok.[/color]");
        else left.Add(new EffectsBlock([.. felt.Select(m => new Effect(m.LabelTr, InPoints(m.Value * 100), Math.Sign(m.Value)))]));
    }

    /// <summary>The budget, growth and prices as accounts, cause by cause.</summary>
    private void EconomyAccounts(Sheet right, int country)
    {
        string faint = InkFaint.ToHtml(false);
        var (e, s) = (World.Economy.Of(country), World.Economy.Start(country));
        var causes = EconomyModel.Causes(World, country);
        var o = EconomyModel.Explain(World, country);
        // under this much an entry reads 0,0; such entries go together
        const double Small = 0.05;
        List<Entry> Entries(Func<(string Key, double Cost, double Growth), double> of, int good)
        {
            var big = causes.Where(c => Math.Abs(of(c)) >= Small).OrderByDescending(c => Math.Abs(of(c)))
                .Select(c => new Entry(CauseName(country, c.Key), InPoints(of(c)), good * Math.Sign(of(c)), CauseTip(c.Key))).ToList();
            double rest = causes.Where(c => Math.Abs(of(c)) < Small).Sum(of);
            if (Math.Abs(rest) >= Small) big.Add(new Entry("Küçük kalemler", InPoints(rest), good * Math.Sign(rest)));
            return big;
        }
        void AddIf(List<Entry> to, string label, double v, int good, string? tip = null)
        {
            if (Math.Abs(v) >= Small) to.Add(new Entry(label, InPoints(v), good * Math.Sign(v), tip));
        }

        right.Head("Bütçe", Tip("budget"), "GSYH'ye oranla, yıllık");
        List<Entry> budget = [new("Gelir", $"%{Dec(s.Revenue)}"), new("Olağan harcama", $"%{Dec(s.Spending)}"), .. Entries(c => c.Cost, -1)];
        AddIf(budget, "Yeni borcun faizi", o.Interest, -1, Tip("debt"));
        AddIf(budget, "Kemer sıkma", -o.Cuts, -1, Tip("austerity"));
        right.Add(new LedgerBlock(budget, new Entry(o.Deficit >= 0 ? "Açık" : "Fazla", $"%{Dec(Math.Abs(o.Deficit))}", Level(-o.Deficit, -4, 0), Tip("deficit"))));
        double pressure = PaxMind.Core.Ai.LeaderBrain.BudgetPressure(World, country);
        right.Append($"[color=#{faint}]{T("budget_pressure", "Bütçe baskısı")}: {(pressure < 1.3 ? "düşük" : pressure < 2 ? "orta" : "yüksek")}[/color]");

        // how far the debt is from the two marks that matter (§6.9.1)
        double cutsFrom = EconomyModel.CutsFrom(s), defaultAt = EconomyModel.DefaultAt(s);
        if (e.Closed > 0) right.Append($"\n[color=#{Look.Now.Bad.ToHtml(false)}]{T("default", "Ödenmeyen borç")}: {e.Closed} ay daha kimse borç vermiyor.[/color]");
        else if (e.Debt > cutsFrom - 20) right.Append($"\n[color=#{faint}]{T("austerity", "Kemer sıkma")} %{cutsFrom:0} borçta başlar, %{defaultAt:0} üstünde borç {T("default", "ödenemez")}.[/color]");

        right.Head("Büyüme nereye gidiyor", Tip("growth"), "puan");
        List<Entry> growth = [new("Ülkenin olağan büyümesi", $"%{Dec(s.Trend)}"), .. Entries(c => c.Growth, 1)];
        AddIf(growth, "Bütçedeki değişim", o.Stimulus, 1, Tip("deficit"));
        AddIf(growth, o.CatchUp < 0 ? "Zenginleştikçe yavaşlama" : "Geri kalanın toparlanması", o.CatchUp, 1, Tip("catch_up"));
        AddIf(growth, "Ödenmeyen borç", o.Default, 1, Tip("default"));
        AddIf(growth, "Borç yükü", o.DebtDrag, 1, Tip("debt"));
        AddIf(growth, "Yüksek enflasyon", o.InflationDrag, 1, Tip("inflation"));
        AddIf(growth, o.Disinflation < 0 ? "Fiyatları dizginlemenin bedeli" : "Bol paranın itişi", o.Disinflation, 1, Tip("settled_inflation"));
        right.Add(new LedgerBlock(growth, new Entry("Varacağı yer", $"%{Dec(o.GrowthTarget)}", Level(o.GrowthTarget - e.Growth, -0.3, 0.3))));

        right.Head("Fiyatlar nereye gidiyor", Tip("inflation"), "puan");
        List<Entry> prices = [new("Başlangıç enflasyonu", $"%{Dec(s.Inflation)}")];
        AddIf(prices, "Yerleşik enflasyondaki değişim", e.Settled, -1, Tip("settled_inflation"));
        AddIf(prices, "Bütçedeki değişim", o.DeficitInflation, -1, Tip("deficit"));
        AddIf(prices, "Binalar", o.BuildingInflation, -1, Tip("buildings"));
        right.Add(new LedgerBlock(prices, new Entry("Varacağı yer", $"%{Dec(o.InflationTarget)}", Level(e.Inflation - o.InflationTarget, -0.5, 0.5))));
        double settles = o.SteadyPolicy + o.SteadyBudget;
        Settling(right, "settled_inflation", "Yerleşik enflasyon", s.Inflation + e.Settled, s.Inflation + settles, 0.5, SteadyCauses(o), "birkaç yılda");
    }

    /// <summary>Unemployment as an account: the settled rate and what growth does to it now.</summary>
    private void JobsAccount(Sheet sb, int country)
    {
        var (e, s) = (World.Economy.Of(country), World.Economy.Start(country));
        var o = EconomyModel.Explain(World, country);
        sb.Head("İşsizlik nereye gidiyor", Tip("unemployment"), "puan");
        List<Entry> jobs = [new("Başlangıç işsizliği", $"%{Dec(s.Unemployment)}")];
        if (Math.Abs(e.Idle) >= 0.05) jobs.Add(new Entry("Yerleşik işsizlikteki değişim", InPoints(e.Idle), -Math.Sign(e.Idle), Tip("settled_unemployment")));
        if (Math.Abs(o.JobsGrowth) >= 0.05) jobs.Add(new Entry(o.JobsGrowth > 0 ? "Olağandan yavaş büyüme" : "Olağandan hızlı büyüme", InPoints(o.JobsGrowth), -Math.Sign(o.JobsGrowth), Tip("growth")));
        sb.Add(new LedgerBlock(jobs, new Entry("Varacağı yer", $"%{Dec(o.UnemploymentTarget)}", Level(e.Unemployment - o.UnemploymentTarget, -0.3, 0.3))));
        Settling(sb, "settled_unemployment", "Yerleşik işsizlik", s.Unemployment + e.Idle, s.Unemployment + o.JobsPolicy, 0.2, "Eğitim ve çalışma hayatı politikaları", "on yılda");
    }

    /// <summary>Where a settled rate stands, and where it is being taken.</summary>
    private void Settling(Sheet sb, string term, string name, double now, double to, double least, string who, string when)
        => sb.Append($"[color=#{InkFaint.ToHtml(false)}]{T(term, name)} %{Dec(now)}" + (Math.Abs(to - now) < least ? ", yerinde duruyor.[/color]"
            : $". {who} onu {when} %{Dec(to)} dolayına {(to < now ? "indirir" : "çıkarır")}.[/color]"));

    /// <summary>Who moves the settled inflation: the central bank, the budget people have got used to, or both.</summary>
    private static string SteadyCauses(EconomyModel.Outlook o)
    {
        bool bank = Math.Abs(o.SteadyPolicy) >= 0.5, budget = Math.Abs(o.SteadyBudget) >= 0.5;
        return bank && budget ? "Merkez bankası ve alışılmış bütçe" : bank ? "Merkez bankasının durumu" : budget ? "Alışılmış bütçe" : "Bugünkü politikalar";
    }

    private static string InPoints(double v) => (v >= 0 ? "+" : "−") + Dec(Math.Abs(v));

    private string CauseName(int country, string key)
    {
        if (key.StartsWith("policy:") && _politics.Policies.FirstOrDefault(p => p.Key == key[7..]) is { } policy)
            return $"{policy.NameTr}: {LevelName(policy, World.Politics.PolicyLevel(country, policy.Index)).ToLower(new System.Globalization.CultureInfo("tr-TR"))}";
        return key switch
        {
            "actions" => "Ödünler ve bastırma",
            "protest" => "Protestolar",
            "foreign" => "Ticaret, yardım ve yaptırımlar",
            "operations" => "Gizli operasyonlar",
            "crises" => "Krizler",
            "wars" => "Savaş",
            "army" => "Ordunun büyümesi",
            "buildings" => "Binalar",
            "investment" => "İş dünyasının yatırımı",
            _ => key,
        };
    }

    private string? CauseTip(string key) => key.StartsWith("policy:") ? key : key switch { "protest" => Tip("protest"), "buildings" => Tip("construction"), "investment" => Tip("investment"), _ => null };
}
