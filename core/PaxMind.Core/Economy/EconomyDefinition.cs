using System.Text.Json;
using PaxMind.Core.Map;

namespace PaxMind.Core.Economy;

/// <summary>
/// Starting economy of one country (§6.9). Percentages are in percent (3.5 = 3.5%); budget
/// figures are % of GDP.
/// </summary>
/// <param name="Gdp">Billion US$ at the data year's prices.</param>
/// <param name="Growth">Real GDP growth of the data year, %.</param>
/// <param name="Trend">Growth the economy returns to on its own, %.</param>
/// <param name="Spending">Government spending without the game's policies, interest included.</param>
public sealed record CountryEconomy(
    int Country, double Gdp, double Growth, double Trend, double Inflation, double Unemployment,
    double YouthUnemployment, double Revenue, double Spending, double Debt)
{
    /// <summary>Budget balance before any policy: revenue minus spending (negative = deficit).</summary>
    public double Balance => Revenue - Spending;
}

/// <summary>Starting economy of every playable country (game/assets/economy/economy.json).</summary>
public sealed class EconomyDefinition
{
    public MapDefinition Map { get; }

    private readonly CountryEconomy?[] _byCountry;

    private EconomyDefinition(MapDefinition map, CountryEconomy?[] byCountry)
    {
        Map = map;
        _byCountry = byCountry;
    }

    /// <summary>The country's starting economy, or null if it has none (off-map powers).</summary>
    public CountryEconomy? For(int country) => _byCountry[country];

    public IEnumerable<CountryEconomy> Countries => _byCountry.OfType<CountryEconomy>();

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record FileJson(List<CountryJson> Countries);
    private sealed record CountryJson(
        string Tag, double Gdp, double Growth, double Trend, double Inflation, double Unemployment,
        double YouthUnemployment, double Revenue, double Spending, double Debt);

    public static EconomyDefinition Parse(string json, MapDefinition map)
    {
        var file = JsonSerializer.Deserialize<FileJson>(json, Json) ?? throw new InvalidDataException("economy.json is empty");
        var byCountry = new CountryEconomy?[map.CountryCount];
        foreach (var c in file.Countries)
        {
            if (!map.TryGetCountry(c.Tag, out var country))
                throw new InvalidDataException($"economy: unknown country '{c.Tag}'");
            if (byCountry[country.Index] is not null)
                throw new InvalidDataException($"economy: {c.Tag} is listed twice");
            if (c.Gdp <= 0 || c.Revenue <= 0 || c.Spending <= 0 || c.Debt < 0 || c.Unemployment < 0)
                throw new InvalidDataException($"economy {c.Tag}: implausible values");
            byCountry[country.Index] = new CountryEconomy(country.Index, c.Gdp, c.Growth, c.Trend, c.Inflation,
                c.Unemployment, c.YouthUnemployment, c.Revenue, c.Spending, c.Debt);
        }
        foreach (var c in map.Countries)
            if (c.Playable && byCountry[c.Index] is null)
                throw new InvalidDataException($"economy: playable country {c.Tag} has no data");
        return new EconomyDefinition(map, byCountry);
    }

    public static EconomyDefinition Load(string path, MapDefinition map) => Parse(File.ReadAllText(path), map);
}
