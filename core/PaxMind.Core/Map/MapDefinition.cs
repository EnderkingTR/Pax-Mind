using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PaxMind.Core.Map;

public enum CountryKind
{
    State,      // recognised state
    DeFacto,    // unrecognised de facto state (Northern Cyprus, Transnistria, Sanaa Authority...)
    OffMap,     // shown on the map for context, not simulated
    Power,      // a great power (§9.2): not playable, acts through diplomacy; may have no provinces
}

public enum PowerCenterLevel
{
    WeakAutonomy,
    StrongAutonomy,
    SemiIndependent,
}

/// <param name="Index">Dense country index used by every array in the simulation.</param>
public sealed record CountryDef(int Index, string Tag, string Name, string? NameTr, CountryKind Kind, bool Playable, string Color)
{
    public string DisplayName => NameTr ?? Name;
}

public sealed record PowerCenterDef(int Index, string Key, string Name, int Country, PowerCenterLevel Level);

/// <summary>Starting data of one province. What can change during play lives in <see cref="WorldState"/>.</summary>
/// <param name="Id">Province id, as stored in the id map (1..N; 0 is sea).</param>
public sealed record ProvinceDef(
    int Id, string Key, string Name, bool Playable, float AreaKm2,
    float CenterX, float CenterY, int[] Neighbors,
    int StartOwner, int StartController, int StartOccupier, float StartOccupiedShare,
    string? OccupationNote, int PowerCenter)
{
    /// <summary>Provinces across a strait or a narrow sea units can cross (§6.16.3).</summary>
    public int[] SeaNeighbors { get; internal set; } = [];

    /// <summary>Everywhere a unit can go next: the neighbours by land, then those by sea.</summary>
    public int[] Links { get; internal set; } = Neighbors;
}

/// <summary>A sea crossing between two provinces (§6.16.3), with the shortest water gap and its two shores in map pixels.</summary>
public sealed record SeaCrossing(int A, int B, string Name, float Km, float FromX, float FromY, float ToX, float ToY);

/// <summary>
/// Static map data produced by tools/mapgen: provinces, countries and power centres.
/// Read-only after loading; safe to share between threads.
/// </summary>
public sealed class MapDefinition
{
    public const int None = -1;

    public DateOnly StartDate { get; }
    public int Width { get; }
    public int Height { get; }
    public IReadOnlyList<CountryDef> Countries { get; }
    public IReadOnlyList<PowerCenterDef> PowerCenters { get; }
    public IReadOnlyList<string> Attribution { get; }
    public IReadOnlyList<SeaCrossing> Crossings { get; }

    private readonly ProvinceDef[] _provinces;   // index = id - 1
    private readonly Dictionary<string, int> _countryByTag;

    public int CountryCount => Countries.Count;
    public int ProvinceCount => _provinces.Length;
    public IReadOnlyList<ProvinceDef> Provinces => _provinces;

    private MapDefinition(DateOnly start, int width, int height, List<CountryDef> countries,
                          List<PowerCenterDef> powerCenters, ProvinceDef[] provinces, List<string> attribution, List<SeaCrossing> crossings)
    {
        StartDate = start;
        Width = width;
        Height = height;
        Countries = countries;
        PowerCenters = powerCenters;
        Attribution = attribution;
        Crossings = crossings;
        _provinces = provinces;
        _countryByTag = countries.ToDictionary(c => c.Tag, c => c.Index);
    }

    /// <summary>Province by id (1..ProvinceCount).</summary>
    public ProvinceDef Province(int id) => _provinces[id - 1];

    /// <summary>The sea crossing between two provinces, or null if they touch by land or not at all.</summary>
    public SeaCrossing? Crossing(int from, int to)
    {
        if (Array.IndexOf(Province(from).SeaNeighbors, to) < 0) return null;
        foreach (var c in Crossings)
            if ((c.A == from && c.B == to) || (c.A == to && c.B == from)) return c;
        return null;
    }

    public int CountryIndex(string tag)
        => _countryByTag.TryGetValue(tag, out int i) ? i : throw new KeyNotFoundException($"unknown country tag '{tag}'");

    public bool TryGetCountry(string tag, out CountryDef country)
    {
        bool found = _countryByTag.TryGetValue(tag, out int i);
        country = found ? Countries[i] : null!;
        return found;
    }

    // ---- loading -------------------------------------------------------------------------

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record ProvinceFile(MetaJson Meta, List<ProvinceJson> Provinces, List<CrossingJson>? Crossings);
    private sealed record CrossingJson(int A, int B, string Name, float Km, float[] From, float[] To);
    private sealed record MetaJson(string Scenario, int Width, int Height, List<PowerCenterJson>? PowerCenters, List<string>? Attribution);
    private sealed record PowerCenterJson(string Key, string Name, string Country, string Level);
    private sealed record ProvinceJson(
        int Id, string Key, string Name, string Owner, string Controller, string? Occupier,
        float OccupiedShare, string? OccupationNote, string? PowerCenter, bool Playable,
        [property: JsonPropertyName("area_km2")] float AreaKm2, float[] Center, int[] Neighbors);
    private sealed record CountryFile(List<CountryJson> Countries);
    private sealed record CountryJson(string Tag, string Name, string? NameTr, string Kind, bool Playable, string Color);

    /// <summary>Parses provinces.json and countries.json and checks that they fit together.</summary>
    public static MapDefinition Parse(string provincesJson, string countriesJson)
    {
        var pf = JsonSerializer.Deserialize<ProvinceFile>(provincesJson, Json) ?? throw new InvalidDataException("provinces.json is empty");
        var cf = JsonSerializer.Deserialize<CountryFile>(countriesJson, Json) ?? throw new InvalidDataException("countries.json is empty");

        var countries = new List<CountryDef>(cf.Countries.Count);
        foreach (var c in cf.Countries)
        {
            var kind = c.Kind switch
            {
                "state" => CountryKind.State,
                "defacto" => CountryKind.DeFacto,
                "offmap" => CountryKind.OffMap,
                "power" => CountryKind.Power,
                _ => throw new InvalidDataException($"country {c.Tag}: unknown kind '{c.Kind}'"),
            };
            countries.Add(new CountryDef(countries.Count, c.Tag, c.Name, c.NameTr, kind, c.Playable, c.Color));
        }
        var tagIndex = countries.ToDictionary(c => c.Tag, c => c.Index);
        int Country(string tag, string where)
            => tagIndex.TryGetValue(tag, out int i) ? i : throw new InvalidDataException($"{where}: unknown country '{tag}'");

        var powerCenters = new List<PowerCenterDef>();
        foreach (var pc in pf.Meta.PowerCenters ?? [])
        {
            var level = pc.Level switch
            {
                "weak_autonomy" => PowerCenterLevel.WeakAutonomy,
                "strong_autonomy" => PowerCenterLevel.StrongAutonomy,
                "semi_independent" => PowerCenterLevel.SemiIndependent,
                _ => throw new InvalidDataException($"power centre {pc.Key}: unknown level '{pc.Level}'"),
            };
            powerCenters.Add(new PowerCenterDef(powerCenters.Count, pc.Key, pc.Name, Country(pc.Country, pc.Key), level));
        }
        var pcIndex = powerCenters.ToDictionary(p => p.Key, p => p.Index);

        var provinces = new ProvinceDef[pf.Provinces.Count];
        foreach (var p in pf.Provinces)
        {
            if (p.Id < 1 || p.Id > provinces.Length || provinces[p.Id - 1] is not null)
                throw new InvalidDataException($"province ids must be 1..{provinces.Length} without gaps (bad id {p.Id})");
            provinces[p.Id - 1] = new ProvinceDef(
                p.Id, p.Key, p.Name, p.Playable, p.AreaKm2,
                p.Center.Length == 2 ? p.Center[0] : 0, p.Center.Length == 2 ? p.Center[1] : 0, p.Neighbors,
                Country(p.Owner, p.Key), Country(p.Controller, p.Key),
                p.Occupier is null ? None : Country(p.Occupier, p.Key), p.OccupiedShare, p.OccupationNote,
                p.PowerCenter is null ? None : pcIndex.TryGetValue(p.PowerCenter, out int pci) ? pci
                    : throw new InvalidDataException($"{p.Key}: unknown power centre '{p.PowerCenter}'"));
        }
        foreach (var p in provinces)
            foreach (int n in p.Neighbors)
                if (n < 1 || n > provinces.Length || Array.IndexOf(provinces[n - 1].Neighbors, p.Id) < 0)
                    throw new InvalidDataException($"{p.Key}: neighbour {n} is missing or not mutual");

        var crossings = new List<SeaCrossing>();
        foreach (var c in pf.Crossings ?? [])
        {
            if (c.A < 1 || c.B < 1 || c.A > provinces.Length || c.B > provinces.Length || c.A == c.B || c.From.Length != 2 || c.To.Length != 2)
                throw new InvalidDataException($"sea crossing {c.Name}: bad provinces or shores");
            var (a, b) = (provinces[c.A - 1], provinces[c.B - 1]);
            if (Array.IndexOf(a.Links, b.Id) >= 0 || !a.Playable || !b.Playable)
                throw new InvalidDataException($"sea crossing {c.Name}: {a.Key} and {b.Key} are linked already or not playable");
            a.SeaNeighbors = [.. a.SeaNeighbors, b.Id];
            b.SeaNeighbors = [.. b.SeaNeighbors, a.Id];
            a.Links = [.. a.Links, b.Id];
            b.Links = [.. b.Links, a.Id];
            crossings.Add(new SeaCrossing(c.A, c.B, c.Name, c.Km, c.From[0], c.From[1], c.To[0], c.To[1]));
        }

        var start = DateOnly.ParseExact(pf.Meta.Scenario, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new MapDefinition(start, pf.Meta.Width, pf.Meta.Height, countries, powerCenters, provinces, pf.Meta.Attribution ?? [], crossings);
    }

    /// <summary>Loads from a folder containing provinces.json and countries.json.</summary>
    public static MapDefinition Load(string folder)
        => Parse(File.ReadAllText(Path.Combine(folder, "provinces.json")), File.ReadAllText(Path.Combine(folder, "countries.json")));
}
