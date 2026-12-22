using System.Text.Json;
using PaxMind.Core.Map;
using PaxMind.Core.Modifiers;

namespace PaxMind.Core.Buildings;

/// <summary>A kind of building (§6.18). Each does one main thing; the numbers are per level.</summary>
/// <param name="PriceShare">Price of a level, % of the province's own yearly output; 0 if <paramref name="Price"/> is set.</param>
/// <param name="Price">Price of a level, billion US$.</param>
/// <param name="Jobs">People see it as investment in their region.</param>
/// <param name="Growth">Growth points for the province's share of the people.</param>
/// <param name="Revenue">Billion US$ a year to the budget, times the size of the deposit.</param>
/// <param name="Kit">Billion US$ of army kit a year.</param>
/// <param name="March">Share of marching days saved into the province.</param>
/// <param name="Sea">Share of sea crossing days saved for units leaving the province.</param>
/// <param name="Airlift">Units in and next to it stay in supply when cut off.</param>
/// <param name="Who">Whom <paramref name="Approval"/> reaches.</param>
public sealed record BuildingType(int Index, string Key, string NameTr, string Group, double PriceShare, double Price, int Days,
    double Upkeep, bool NeedsCoast, bool NeedsDeposit, bool Jobs, double Growth, double Inflation, double Revenue, double Kit,
    double March, double Sea, bool Airlift, double Refill, double Siege, double Defence, double Approval, CellSelector Who);

/// <summary>Construction settings (§6.18); see buildings_2027.toml for what each means.</summary>
public sealed record BuildingSettings
{
    public double Capacity { get; init; }
    public double ProjectRate { get; init; }
    public double MaxDays { get; init; }
    public double Routine { get; init; }
    public double Corruption { get; init; }
    public double CorruptionFight { get; init; }
    public double Contracts { get; init; }
    public double ContractsMax { get; init; }
    public double Invest { get; init; }
    public double InvestMax { get; init; }
    public double Neglect { get; init; }
    public double InvestDays { get; init; }
    public double InvestCap { get; init; }
}

/// <summary>Building types, and what each province has at the start: levels, a coast, a deposit.</summary>
public sealed class BuildingDefinition
{
    public MapDefinition Map { get; }
    public BuildingSettings Settings { get; }
    public IReadOnlyList<BuildingType> Types { get; }
    public int MaxLevel { get; }

    private readonly int[] _start;       // province * types + type
    private readonly bool[] _coast;
    private readonly int[] _deposit;     // most levels the deposit carries, 0 = none
    private readonly double[] _size;

    private BuildingDefinition(MapDefinition map, BuildingSettings settings, IReadOnlyList<BuildingType> types, int maxLevel)
    {
        Map = map;
        Settings = settings;
        Types = types;
        MaxLevel = maxLevel;
        int n = map.ProvinceCount + 1;
        _start = new int[n * types.Count];
        _coast = new bool[n];
        _deposit = new int[n];
        _size = new double[n];
    }

    public BuildingType? Find(string key) => Types.FirstOrDefault(t => t.Key == key);

    public int StartLevel(int province, int type) => _start[province * Types.Count + type];

    public bool Coastal(int province) => _coast[province];

    /// <summary>Size of the province's deposit: scales a mine's price and revenue; 0 = no deposit.</summary>
    public double DepositSize(int province) => _size[province];

    /// <summary>Most levels of a type the province can hold; 0 = it cannot be built there.</summary>
    public int Most(int province, BuildingType type)
        => type.NeedsDeposit ? _deposit[province] : type.NeedsCoast && !_coast[province] ? 0 : MaxLevel;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record FileJson(int MaxLevel, BuildingSettings Settings, List<TypeJson> Types, List<ProvinceJson> Provinces);
    private sealed record TypeJson(string Key, string NameTr, string Group, double PriceShare, double Price, int Days, double Upkeep,
        string Needs, bool Jobs, double Growth, double Inflation, double Revenue, double Kit, double March, double Sea, bool Airlift,
        double Refill, double Siege, double Defence, double Approval, int AgeMask, int EducationMask, int SettlementMask);
    private sealed record ProvinceJson(int Id, bool Coast, int Deposit, double DepositSize, List<int> Levels);

    public static BuildingDefinition Parse(string json, MapDefinition map)
    {
        var f = JsonSerializer.Deserialize<FileJson>(json, Json) ?? throw new InvalidDataException("buildings.json is empty");
        var s = f.Settings;
        if (f.MaxLevel < 1 || s.Capacity <= 0 || s.ProjectRate <= 0 || s.MaxDays <= 0 || s.InvestDays <= 0)
            throw new InvalidDataException("buildings: settings are incomplete");
        var types = f.Types.Select((t, i) => new BuildingType(i, t.Key, t.NameTr, t.Group, t.PriceShare, t.Price, t.Days, t.Upkeep,
            t.Needs == "coast", t.Needs == "deposit", t.Jobs, t.Growth, t.Inflation, t.Revenue, t.Kit, t.March, t.Sea, t.Airlift,
            t.Refill, t.Siege, t.Defence, t.Approval, new CellSelector((byte)t.AgeMask, (byte)t.EducationMask, (byte)t.SettlementMask, 0xFF))).ToArray();
        var def = new BuildingDefinition(map, s, types, f.MaxLevel);
        foreach (var p in f.Provinces)
        {
            if (p.Id < 1 || p.Id > map.ProvinceCount || !map.Province(p.Id).Playable || p.Levels.Count != types.Length)
                throw new InvalidDataException($"buildings: bad province {p.Id}; run tools/buildings/build.py after the map");
            def._coast[p.Id] = p.Coast;
            def._deposit[p.Id] = p.Deposit;
            def._size[p.Id] = p.DepositSize;
            for (int t = 0; t < types.Length; t++)
            {
                if (p.Levels[t] < 0 || p.Levels[t] > def.Most(p.Id, types[t]))
                    throw new InvalidDataException($"buildings: province {p.Id} starts with too many levels of {types[t].Key}");
                def._start[p.Id * types.Length + t] = p.Levels[t];
            }
        }
        return def;
    }

    public static BuildingDefinition Load(string path, MapDefinition map) => Parse(File.ReadAllText(path), map);
}
