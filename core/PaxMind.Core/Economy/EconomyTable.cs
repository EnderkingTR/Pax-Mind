namespace PaxMind.Core.Economy;

/// <summary>A country's economy at one moment: what the monthly system moves and leaders forecast.</summary>
/// <param name="Deficit">Budget deficit, % of GDP (negative = surplus), policies included.</param>
/// <param name="PolicyCost">Yearly cost of the policies in force, % of GDP.</param>
public readonly record struct Indicators(
    double Gdp, double Growth, double Inflation, double Unemployment, double Debt, double Deficit, double PolicyCost);

/// <summary>Economy of every country during play (§6.9), indexed by country.</summary>
public sealed class EconomyTable
{
    public EconomyDefinition Definition { get; }

    internal readonly Indicators[] Now;
    private readonly bool[] _has;
    private readonly List<Indicators>[] _past;

    internal EconomyTable(EconomyDefinition def)
    {
        Definition = def;
        Now = new Indicators[def.Map.CountryCount];
        _has = new bool[def.Map.CountryCount];
        _past = new List<Indicators>[def.Map.CountryCount];
        foreach (var c in def.Countries)
        {
            _has[c.Country] = true;
            Now[c.Country] = new Indicators(c.Gdp, c.Growth, c.Inflation, c.Unemployment, c.Debt, -c.Balance, 0);
            _past[c.Country] = [Now[c.Country]];
        }
    }

    public bool Has(int country) => _has[country];

    /// <summary>A share of one country's output goes with a province to another (§6.16).</summary>
    internal void MoveGdp(int from, int to, double share)
    {
        if (!_has[from] || share <= 0) return;
        double g = Now[from].Gdp * share;
        Now[from] = Now[from] with { Gdp = Now[from].Gdp - g };
        if (_has[to]) Now[to] = Now[to] with { Gdp = Now[to].Gdp + g };
    }

    public Indicators Of(int country) => Now[country];

    /// <summary>Month by month since the start, for graphs. Nothing in the simulation reads it, so it is not hashed.</summary>
    public IReadOnlyList<Indicators> Past(int country) => _past[country];

    internal void Record(int country) => _past[country].Add(Now[country]);

    /// <summary>Starting values, the yardstick people judge the economy by (§6.9).</summary>
    public CountryEconomy Start(int country) => Definition.For(country)!;

    /// <summary>Youth unemployment, moving with the total: same ratio as at the start.</summary>
    public double YouthUnemployment(int country)
    {
        var s = Start(country);
        return s.Unemployment <= 0 ? s.YouthUnemployment : s.YouthUnemployment * Now[country].Unemployment / s.Unemployment;
    }

    /// <summary>GDP per person, US$.</summary>
    public double GdpPerPerson(int country, double population) => population <= 0 ? 0 : Now[country].Gdp * 1e9 / population;

    internal void HashInto(ref StateHasher h)
    {
        for (int c = 0; c < Now.Length; c++)
        {
            if (!_has[c]) continue;
            var i = Now[c];
            h.Add(i.Gdp);
            h.Add(i.Growth);
            h.Add(i.Inflation);
            h.Add(i.Unemployment);
            h.Add(i.Debt);
            h.Add(i.Deficit);
            h.Add(i.PolicyCost);
        }
    }
}
