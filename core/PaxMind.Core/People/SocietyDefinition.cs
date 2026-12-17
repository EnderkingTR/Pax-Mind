using System.Text.Json;
using PaxMind.Core.Map;

namespace PaxMind.Core.People;

public enum AgeBand { From18To29, From30To44, From45To64, Over65 }

public enum Education { Low, Mid, High }

public enum Settlement { Urban, Rural }

public enum SocietyAxis { Age, Education, Settlement, Identity }

/// <summary>
/// The adult population of a country is split into cells: identity x age x education x settlement
/// (TASARIM.md §6.1). Cell index = identity * 24 + (age * 3 + education) * 2 + settlement.
/// A country without identity groups has one implicit group, so 24 cells; with 4 groups, 96.
/// </summary>
public static class Cells
{
    public const int AgeBands = 4;
    public const int EducationLevels = 3;
    public const int Settlements = 2;
    /// <summary>Cells per identity group.</summary>
    public const int PerIdentity = AgeBands * EducationLevels * Settlements;
    public const int MaxIdentities = 4;

    public static int Index(AgeBand age, Education education, Settlement settlement, int identity = 0)
        => identity * PerIdentity + ((int)age * EducationLevels + (int)education) * Settlements + (int)settlement;

    public static int Identity(int cell) => cell / PerIdentity;
    public static AgeBand Age(int cell) => (AgeBand)(cell % PerIdentity / (EducationLevels * Settlements));
    public static Education EducationOf(int cell) => (Education)(cell / Settlements % EducationLevels);
    public static Settlement SettlementOf(int cell) => (Settlement)(cell % Settlements);

    /// <summary>Size of an axis that is the same for every country (not identity).</summary>
    public static int Size(SocietyAxis axis) => axis switch
    {
        SocietyAxis.Age => AgeBands,
        SocietyAxis.Education => EducationLevels,
        SocietyAxis.Settlement => Settlements,
        _ => throw new ArgumentException("identity groups differ by country; use SocietyTable.AxisSize", nameof(axis)),
    };

    /// <summary>The cell's position on one axis (e.g. 0..3 for age).</summary>
    public static int On(int cell, SocietyAxis axis) => axis switch
    {
        SocietyAxis.Age => (int)Age(cell),
        SocietyAxis.Education => (int)EducationOf(cell),
        SocietyAxis.Settlement => (int)SettlementOf(cell),
        _ => Identity(cell),
    };
}

/// <summary>An ethnic, sectarian or legal-status group of one country (TASARIM.md §6.1).</summary>
public sealed record IdentityGroup(string Key, string Name, string NameTr, string? Note);

/// <summary>A World Bank indicator value and the year it is from.</summary>
public readonly record struct Indicator(double Value, int Year);

/// <summary>
/// Starting population of one province, split into urban and rural people, and the share of each
/// identity group (empty when the country has no groups).
/// </summary>
public sealed record ProvincePopulation(int Province, double Urban, double Rural, IReadOnlyList<double> IdentityShares)
{
    public double Total => Urban + Rural;
}

/// <summary>Starting society of one country, as built by tools/society.</summary>
public sealed record CountrySociety(
    int Country,
    string Source,
    double Population,
    double Children,
    IReadOnlyList<IdentityGroup> Identities,
    string? IdentitySource,
    IReadOnlyList<double> CellShares,
    double UrbanShare,
    IReadOnlyList<ProvincePopulation> Provinces,
    CountryOpinion Opinion,
    IReadOnlyDictionary<string, double> Demography,
    IReadOnlyDictionary<string, Indicator> Economy,
    string EducationSource,
    string UrbanSource,
    string ProvinceSource)
{
    public double Adults => Population - Children;

    /// <summary>Number of identity groups; 1 for a country without groups.</summary>
    public int IdentityCount => Math.Max(1, Identities.Count);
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
    private sealed record IdentityJson(string Key, string Name, string NameTr, string? Note);
    private sealed record IssueJson(string Key, string Name, string NameTr);
    private sealed record OpinionJson(
        string Source, string? RegionDefault, List<IssueJson> Issues,
        double[] Ideology, double[] Trust, double[] Activism, double[] Media, double[] Demands);
    private sealed record CountryJson(
        string Tag, string Source, double Population, double Children,
        List<IdentityJson>? Identities, string? IdentitySource, double[] Cells, double UrbanShare,
        double[][] Provinces, OpinionJson? Opinion, Dictionary<string, double>? Demography, Dictionary<string, IndicatorJson?>? Economy,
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
            var identities = (c.Identities ?? []).Select(i => new IdentityGroup(i.Key, i.Name, i.NameTr, i.Note)).ToList();
            if (identities.Count == 1 || identities.Count > Cells.MaxIdentities)
                throw new InvalidDataException($"society {c.Tag}: {identities.Count} identity groups (0 or 2..{Cells.MaxIdentities})");
            int groups = Math.Max(1, identities.Count);
            if (c.Cells.Length != groups * Cells.PerIdentity)
                throw new InvalidDataException($"society {c.Tag}: {c.Cells.Length} cells, expected {groups * Cells.PerIdentity}");
            double sum = c.Cells.Sum();
            if (c.Cells.Any(x => x < 0 || double.IsNaN(x)) || Math.Abs(sum - 1) > 1e-3)
                throw new InvalidDataException($"society {c.Tag}: cell shares must be >= 0 and add up to 1 (sum {sum})");
            if (c.Population <= 0 || c.Children < 0 || c.Children >= c.Population)
                throw new InvalidDataException($"society {c.Tag}: bad population {c.Population} / children {c.Children}");

            var provinces = new List<ProvincePopulation>(c.Provinces.Length);
            foreach (var row in c.Provinces)
            {
                int expected = identities.Count == 0 ? 3 : 3 + identities.Count;
                if (row.Length != expected)
                    throw new InvalidDataException($"society {c.Tag}: province rows need {expected} numbers: [id, urban, rural, identity shares]");
                int id = (int)row[0];
                if (id < 1 || id > map.ProvinceCount || map.Province(id).StartOwner != country.Index)
                    throw new InvalidDataException($"society {c.Tag}: province {id} is not owned by {c.Tag}");
                if (row[1] < 0 || row[2] < 0)
                    throw new InvalidDataException($"society {c.Tag}: negative population in province {id}");
                var shares = row.Skip(3).ToArray();
                if (shares.Length > 0 && (shares.Any(x => x < 0) || Math.Abs(shares.Sum() - 1) > 1e-3))
                    throw new InvalidDataException($"society {c.Tag}: identity shares of province {id} must be >= 0 and add up to 1");
                provinces.Add(new ProvincePopulation(id, row[1], row[2], Array.AsReadOnly(shares)));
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

            var opinion = ParseOpinion(c.Tag, c.Opinion, c.Cells.Length);

            var economy = new Dictionary<string, Indicator>();
            foreach (var (k, v) in c.Economy ?? [])
                if (v is not null) economy[k] = new Indicator(v.Value, v.Year);

            byCountry[country.Index] = new CountrySociety(
                country.Index, c.Source, c.Population, c.Children, identities, c.IdentitySource,
                Array.AsReadOnly(c.Cells.Select(x => x / sum).ToArray()),
                c.UrbanShare, provinces, opinion, c.Demography ?? [], economy,
                c.EducationSource ?? "", c.UrbanSource ?? "", c.ProvinceSource ?? "");
        }

        foreach (var c in map.Countries)
            if (c.Playable && byCountry[c.Index] is null)
                throw new InvalidDataException($"society: playable country {c.Tag} is missing");

        var attribution = (file.Meta.Attribution ?? []).Select(a => new DataSource(a.Tag, a.Name, a.Licence)).ToList();
        return new SocietyDefinition(map, file.Meta.Year, attribution, byCountry);
    }

    public static SocietyDefinition Load(string path, MapDefinition map) => Parse(File.ReadAllText(path), map);

    private static CountryOpinion ParseOpinion(string tag, OpinionJson? o, int cells)
    {
        if (o is null) throw new InvalidDataException($"society {tag}: no opinion");
        void Check(string name, double[] values, int perCell, double min, double max)
        {
            if (values.Length != cells * perCell)
                throw new InvalidDataException($"society {tag}: opinion {name} has {values.Length} values, expected {cells * perCell}");
            if (values.Any(v => !(v >= min && v <= max)))
                throw new InvalidDataException($"society {tag}: opinion {name} outside {min}..{max}");
        }
        void CheckSums(string name, double[] values, int perCell)
        {
            for (int i = 0; i < cells; i++)
            {
                double sum = 0;
                for (int k = 0; k < perCell; k++) sum += values[i * perCell + k];
                if (Math.Abs(sum - 1) > 0.01)
                    throw new InvalidDataException($"society {tag}: opinion {name} of cell {i} adds up to {sum}, not 1");
            }
        }
        if (o.Issues.Count == 0 || o.Issues.Select(i => i.Key).Distinct().Count() != o.Issues.Count)
            throw new InvalidDataException($"society {tag}: opinion issues are empty or repeated");
        Check("ideology", o.Ideology, 3, -1, 1);
        Check("trust", o.Trust, 1, 0, 1);
        Check("activism", o.Activism, 1, 0, 1);
        Check("media", o.Media, CountryOpinion.ChannelCount, 0, 1);
        Check("demands", o.Demands, o.Issues.Count, 0, 1);
        CheckSums("media", o.Media, CountryOpinion.ChannelCount);
        CheckSums("demands", o.Demands, o.Issues.Count);

        var values = new double[cells * CountryOpinion.ValueCount];
        for (int i = 0; i < cells; i++)
        {
            int v = i * CountryOpinion.ValueCount;
            values[v + (int)Opinion.Economy] = o.Ideology[i * 3];
            values[v + (int)Opinion.Values] = o.Ideology[i * 3 + 1];
            values[v + (int)Opinion.Authority] = o.Ideology[i * 3 + 2];
            values[v + (int)Opinion.Trust] = o.Trust[i];
            values[v + (int)Opinion.Activism] = o.Activism[i];
        }
        return new CountryOpinion(
            o.Source, o.RegionDefault,
            o.Issues.Select(i => new Issue(i.Key, i.Name, i.NameTr)).ToList(),
            Array.AsReadOnly(values), Array.AsReadOnly(o.Media), Array.AsReadOnly(o.Demands));
    }
}
