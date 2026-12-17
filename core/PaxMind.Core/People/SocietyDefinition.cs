using System.Text.Json;
using PaxMind.Core.Map;

namespace PaxMind.Core.People;

public enum AgeBand { From18To29, From30To44, From45To64, Over65 }

public enum Education { Low, Mid, High }

public enum Settlement { Urban, Rural }

public enum SocietyAxis { Age, Education, Settlement }

/// <summary>
/// The adult population of a country is split into cells: age x education x settlement
/// (TASARIM.md §6.1). Cell index = (age * 3 + education) * 2 + settlement.
/// Identity groups will later multiply this: identity * 24 + cell.
/// </summary>
public static class Cells
{
    public const int AgeBands = 4;
    public const int EducationLevels = 3;
    public const int Settlements = 2;
    public const int Count = AgeBands * EducationLevels * Settlements;

    public static int Index(AgeBand age, Education education, Settlement settlement)
        => ((int)age * EducationLevels + (int)education) * Settlements + (int)settlement;

    public static AgeBand Age(int cell) => (AgeBand)(cell / (EducationLevels * Settlements));
    public static Education EducationOf(int cell) => (Education)(cell / Settlements % EducationLevels);
    public static Settlement SettlementOf(int cell) => (Settlement)(cell % Settlements);

    public static int Size(SocietyAxis axis) => axis switch
    {
        SocietyAxis.Age => AgeBands,
        SocietyAxis.Education => EducationLevels,
        _ => Settlements,
    };

    /// <summary>The cell's position on one axis (e.g. 0..3 for age).</summary>
    public static int On(int cell, SocietyAxis axis) => axis switch
    {
        SocietyAxis.Age => (int)Age(cell),
        SocietyAxis.Education => (int)EducationOf(cell),
        _ => (int)SettlementOf(cell),
    };
}

/// <summary>A World Bank indicator value and the year it is from.</summary>
public readonly record struct Indicator(double Value, int Year);

/// <summary>Starting population of one province, split into urban and rural people.</summary>
public readonly record struct ProvincePopulation(int Province, double Urban, double Rural)
{
    public double Total => Urban + Rural;
}

/// <summary>Starting society of one country, as built by tools/society.</summary>
public sealed record CountrySociety(
    int Country,
    string Source,
    double Population,
    double Children,
    IReadOnlyList<double> CellShares,
    double UrbanShare,
    IReadOnlyList<ProvincePopulation> Provinces,
    IReadOnlyDictionary<string, double> Demography,
    IReadOnlyDictionary<string, Indicator> Economy,
    string EducationSource,
    string UrbanSource,
    string ProvinceSource)
{
    public double Adults => Population - Children;
}

public sealed record DataSource(string Tag, string Name, string Licence);

/// <summary>
/// Starting society data for every playable country (game/assets/society/society.json).
/// Read-only; what changes during play lives in <see cref="SocietyTable"/>.
/// </summary>
public sealed class SocietyDefinition
{
    public MapDefinition Map { get; }
    public int Year { get; }
    public IReadOnlyList<DataSource> Attribution { get; }
    private readonly CountrySociety?[] _byCountry;

    private SocietyDefinition(MapDefinition map, int year, IReadOnlyList<DataSource> attribution, CountrySociety?[] byCountry)
    {
        Map = map;
        Year = year;
        Attribution = attribution;
        _byCountry = byCountry;
    }

    /// <summary>Starting society of a country, or null for countries without one (off-map).</summary>
    public CountrySociety? For(int country) => _byCountry[country];

    public IEnumerable<CountrySociety> Countries => _byCountry.OfType<CountrySociety>();

    // ---- loading -------------------------------------------------------------------------

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record FileJson(MetaJson Meta, List<CountryJson> Countries);
    private sealed record MetaJson(int Year, List<SourceJson>? Attribution);
    private sealed record SourceJson(string Tag, string Name, string Licence);
    private sealed record IndicatorJson(double Value, int Year);
    private sealed record CountryJson(
        string Tag, string Source, double Population, double Children, double[] Cells, double UrbanShare,
        double[][] Provinces, Dictionary<string, double>? Demography, Dictionary<string, IndicatorJson?>? Economy,
        string? EducationSource, string? UrbanSource, string? ProvinceSource);

    /// <summary>Parses society.json and checks that it fits the map.</summary>
    public static SocietyDefinition Parse(string json, MapDefinition map)
    {
        var file = JsonSerializer.Deserialize<FileJson>(json, Json) ?? throw new InvalidDataException("society.json is empty");
        var byCountry = new CountrySociety?[map.CountryCount];

        foreach (var c in file.Countries)
        {
            if (!map.TryGetCountry(c.Tag, out var country))
                throw new InvalidDataException($"society: unknown country '{c.Tag}'");
            if (byCountry[country.Index] is not null)
                throw new InvalidDataException($"society: {c.Tag} is listed twice");
            if (c.Cells.Length != Cells.Count)
                throw new InvalidDataException($"society {c.Tag}: {c.Cells.Length} cells, expected {Cells.Count}");
            double sum = c.Cells.Sum();
            if (c.Cells.Any(x => x < 0 || double.IsNaN(x)) || Math.Abs(sum - 1) > 1e-3)
                throw new InvalidDataException($"society {c.Tag}: cell shares must be >= 0 and add up to 1 (sum {sum})");
            if (c.Population <= 0 || c.Children < 0 || c.Children >= c.Population)
                throw new InvalidDataException($"society {c.Tag}: bad population {c.Population} / children {c.Children}");

            var provinces = new List<ProvincePopulation>(c.Provinces.Length);
            foreach (var row in c.Provinces)
            {
                if (row.Length != 3)
                    throw new InvalidDataException($"society {c.Tag}: province rows are [id, urban, rural]");
                int id = (int)row[0];
                if (id < 1 || id > map.ProvinceCount || map.Province(id).StartOwner != country.Index)
                    throw new InvalidDataException($"society {c.Tag}: province {id} is not owned by {c.Tag}");
                if (row[1] < 0 || row[2] < 0)
                    throw new InvalidDataException($"society {c.Tag}: negative population in province {id}");
                provinces.Add(new ProvincePopulation(id, row[1], row[2]));
            }
            var listed = provinces.Select(p => p.Province).ToHashSet();
            if (listed.Count != provinces.Count)
                throw new InvalidDataException($"society {c.Tag}: a province is listed twice");
            foreach (var p in map.Provinces)
                if (p.StartOwner == country.Index && !listed.Contains(p.Id))
                    throw new InvalidDataException($"society {c.Tag}: province {p.Key} has no population");
            double provinceSum = provinces.Sum(p => p.Total);
            if (Math.Abs(provinceSum - c.Population) > c.Population * 0.005)
                throw new InvalidDataException($"society {c.Tag}: provinces add up to {provinceSum:F0}, country has {c.Population:F0}");

            var economy = new Dictionary<string, Indicator>();
            foreach (var (k, v) in c.Economy ?? [])
                if (v is not null) economy[k] = new Indicator(v.Value, v.Year);

            byCountry[country.Index] = new CountrySociety(
                country.Index, c.Source, c.Population, c.Children, Array.AsReadOnly(c.Cells.Select(x => x / sum).ToArray()),
                c.UrbanShare, provinces, c.Demography ?? [], economy,
                c.EducationSource ?? "", c.UrbanSource ?? "", c.ProvinceSource ?? "");
        }

        foreach (var c in map.Countries)
            if (c.Playable && byCountry[c.Index] is null)
                throw new InvalidDataException($"society: playable country {c.Tag} is missing");

        var attribution = (file.Meta.Attribution ?? []).Select(a => new DataSource(a.Tag, a.Name, a.Licence)).ToList();
        return new SocietyDefinition(map, file.Meta.Year, attribution, byCountry);
    }

    public static SocietyDefinition Load(string path, MapDefinition map) => Parse(File.ReadAllText(path), map);
}
