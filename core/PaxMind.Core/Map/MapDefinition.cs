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
    float CenterX, float CenterY, float Lon, float Lat, int[] Neighbors,
    int StartOwner, int StartController, int StartOccupier, float StartOccupiedShare,
    string? OccupationNote, int PowerCenter)
{
    /// <summary>The sea zones the province has a coast on, as place ids (§6.16.6).</summary>
    public int[] Seas { get; internal set; } = [];
}

/// <summary>
/// A stretch of sea units cross on their way (§6.16.6). Its <paramref name="Id"/> is a place id:
/// places are the provinces, then the sea zones, numbered on from the last province.
/// </summary>
/// <param name="Neighbors">The zones next to it, as place ids; a canal or strait links two like any others.</param>
/// <param name="Coast">The provinces on its shores.</param>
public sealed record SeaZoneDef(int Id, string Name, float CenterX, float CenterY, float Lon, float Lat, float AreaKm2, int[] Neighbors, int[] Coast);

/// <summary>A canal or narrow strait between two zones (place ids).</summary>
public sealed record CanalDef(int A, int B, string Name);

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
    /// <summary>The sea zones, in id order: the first has the id <see cref="ProvinceCount"/> + 1.</summary>
    public IReadOnlyList<SeaZoneDef> Seas { get; }
    public IReadOnlyList<CanalDef> Canals { get; }

    private readonly ProvinceDef[] _provinces;   // index = id - 1
    private readonly Dictionary<string, int> _countryByTag;
    private readonly int[][] _links;             // by place id
    private readonly double[] _x, _y, _z;        // where each place lies on the globe, by place id

    public int CountryCount => Countries.Count;
    public int ProvinceCount => _provinces.Length;
    public IReadOnlyList<ProvinceDef> Provinces => _provinces;

    private MapDefinition(DateOnly start, int width, int height, List<CountryDef> countries,
                          List<PowerCenterDef> powerCenters, ProvinceDef[] provinces, List<string> attribution, List<SeaZoneDef> seas, List<CanalDef> canals)
    {
        StartDate = start;
        Width = width;
        Height = height;
        Countries = countries;
        PowerCenters = powerCenters;
        Attribution = attribution;
        Seas = seas;
        Canals = canals;
        _provinces = provinces;
        _countryByTag = countries.ToDictionary(c => c.Tag, c => c.Index);
        _links = new int[PlaceCount + 1][];
        _links[0] = [];
        (_x, _y, _z) = (new double[PlaceCount + 1], new double[PlaceCount + 1], new double[PlaceCount + 1]);
        void Put(int place, double lon, double lat)
        {
            (lon, lat) = (lon * Math.PI / 180, lat * Math.PI / 180);
            _x[place] = Math.Cos(lat) * Math.Cos(lon);
            _y[place] = Math.Cos(lat) * Math.Sin(lon);
            _z[place] = Math.Sin(lat);
        }
        foreach (var p in provinces)
        {
            _links[p.Id] = [.. p.Neighbors, .. p.Seas];
            Put(p.Id, p.Lon, p.Lat);
        }
        foreach (var z in seas)
        {
            _links[z.Id] = [.. z.Neighbors, .. z.Coast];
            Put(z.Id, z.Lon, z.Lat);
        }
    }

    /// <summary>Province by id (1..ProvinceCount).</summary>
    public ProvinceDef Province(int id) => _provinces[id - 1];

    /// <summary>Provinces and sea zones together: everywhere a unit can be has an id from 1 to this.</summary>
    public int PlaceCount => _provinces.Length + Seas.Count;

    public bool IsSea(int place) => place > _provinces.Length;

    /// <summary>The sea zone with this place id.</summary>
    public SeaZoneDef Sea(int place) => Seas[place - _provinces.Length - 1];

    /// <summary>Everywhere a unit can go next from a place: the neighbours by land and the seas, or the seas and the coast.</summary>
    public int[] Links(int place) => _links[place];

    /// <summary>Kilometres between the centres of two places, over the globe.</summary>
    public double Km(int a, int b)
    {
        double dx = _x[a] - _x[b], dy = _y[a] - _y[b], dz = _z[a] - _z[b];
        return 12742 * Math.Asin(Math.Min(1, 0.5 * Math.Sqrt(dx * dx + dy * dy + dz * dz)));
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

    private sealed record ProvinceFile(MetaJson Meta, List<ProvinceJson> Provinces, List<SeaJson>? Seas, List<CanalJson>? Canals);
    private sealed record SeaJson(int Id, string Name, float[] Center, float Lon, float Lat,
        [property: JsonPropertyName("area_km2")] float AreaKm2, int[] Neighbors, int[] Coast);
    private sealed record CanalJson(int A, int B, string Name);
    private sealed record MetaJson(string Scenario, int Width, int Height, List<PowerCenterJson>? PowerCenters, List<string>? Attribution);
    private sealed record PowerCenterJson(string Key, string Name, string Country, string Level);
    private sealed record ProvinceJson(
        int Id, string Key, string Name, string Owner, string Controller, string? Occupier,
        float OccupiedShare, string? OccupationNote, string? PowerCenter, bool Playable,
        [property: JsonPropertyName("area_km2")] float AreaKm2, float[] Center, float Lon, float Lat, int[] Neighbors);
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
                p.Center.Length == 2 ? p.Center[0] : 0, p.Center.Length == 2 ? p.Center[1] : 0, p.Lon, p.Lat, p.Neighbors,
                Country(p.Owner, p.Key), Country(p.Controller, p.Key),
                p.Occupier is null ? None : Country(p.Occupier, p.Key), p.OccupiedShare, p.OccupationNote,
                p.PowerCenter is null ? None : pcIndex.TryGetValue(p.PowerCenter, out int pci) ? pci
                    : throw new InvalidDataException($"{p.Key}: unknown power centre '{p.PowerCenter}'"));
        }
        foreach (var p in provinces)
            foreach (int n in p.Neighbors)
                if (n < 1 || n > provinces.Length || Array.IndexOf(provinces[n - 1].Neighbors, p.Id) < 0)
                    throw new InvalidDataException($"{p.Key}: neighbour {n} is missing or not mutual");

        int land = provinces.Length;
        var seas = new List<SeaZoneDef>();
        var zones = pf.Seas ?? [];
        foreach (var z in zones)
        {
            if (z.Id != seas.Count + 1 || z.Center.Length != 2) throw new InvalidDataException($"sea zone {z.Name}: ids must be 1..{zones.Count} in order");
            foreach (int n in z.Neighbors)
                if (n < 1 || n > zones.Count || Array.IndexOf(zones[n - 1].Neighbors, z.Id) < 0)
                    throw new InvalidDataException($"sea zone {z.Name}: neighbour {n} is missing or not mutual");
            foreach (int p in z.Coast)
                if (p < 1 || p > land) throw new InvalidDataException($"sea zone {z.Name}: no province {p}");
            // nobody lands on the coast of a country the game does not run
            var coast = z.Coast.Where(p => provinces[p - 1].Playable).ToArray();
            seas.Add(new SeaZoneDef(land + z.Id, z.Name, z.Center[0], z.Center[1], z.Lon, z.Lat, z.AreaKm2, z.Neighbors.Select(n => land + n).ToArray(), coast));
            foreach (int p in coast) provinces[p - 1].Seas = [.. provinces[p - 1].Seas, land + z.Id];
        }
        var canals = (pf.Canals ?? []).Select(c => new CanalDef(land + c.A, land + c.B, c.Name)).ToList();

        var start = DateOnly.ParseExact(pf.Meta.Scenario, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return new MapDefinition(start, pf.Meta.Width, pf.Meta.Height, countries, powerCenters, provinces, pf.Meta.Attribution ?? [], seas, canals);
    }

    /// <summary>Loads from a folder containing provinces.json and countries.json.</summary>
    public static MapDefinition Load(string folder)
        => Parse(File.ReadAllText(Path.Combine(folder, "provinces.json")), File.ReadAllText(Path.Combine(folder, "countries.json")));
}
