using System.Text.Json;
using PaxMind.Core.Map;

namespace PaxMind.Core.Military;

/// <summary>The five kinds of division (§6.17). The order is the data's order.</summary>
public enum UnitKind { Infantry, Mechanized, Armour, Artillery, AirDefence }

/// <summary>One kind of division: its full strength, how it fights and what its kit costs.</summary>
public sealed record KindDef(
    UnitKind Kind, string Key, string NameTr, int Men, double Attack, double Defence, double Urban,
    bool Support, double AirCover, double Price, int Tech);

/// <summary>The numbers of the army layer (tools/military/military_2027.toml, [army]).</summary>
public sealed record ArmySettings
{
    public IReadOnlyList<double> Manpower { get; init; } = [];
    public IReadOnlyList<double> TrainingCap { get; init; } = [];
    public double Morale { get; init; }
    public double TrainingNew { get; init; }
    public double TrainingMonth { get; init; }
    public double MoraleCap { get; init; }
    public double MoraleWeek { get; init; }
    public double MoraleFront { get; init; }
    /// <summary>How steeply morale loss follows the odds: pressure = min(2, (2 x enemy share)^steep).</summary>
    public double MoraleSteep { get; init; }
    /// <summary>Share of the weekly morale regained out of battle on land not one's side's (a siege).</summary>
    public double MoraleAbroad { get; init; }
    public double MoraleSupply { get; init; }
    public double QEquipment { get; init; }
    public double QTraining { get; init; }
    public double QMorale { get; init; }
    public double SupportCap { get; init; }
    public double MaxCover { get; init; }
    /// <summary>Local defence of a province with no units in it, in units' strength; twice in a crowded one.</summary>
    public double Garrison { get; init; }
    /// <summary>Days a siege takes when the besiegers far outweigh the garrison.</summary>
    public int SiegeDays { get; init; }
    /// <summary>A march into land the enemy holds takes this many times longer.</summary>
    public double EnemySlowdown { get; init; }
    /// <summary>Days to load and unload at a sea crossing, on top of the way (§6.16.3).</summary>
    public int SeaDays { get; init; }
    /// <summary>What is left of a unit's attack while it fights from the beach.</summary>
    public double LandingForce { get; init; }
    /// <summary>Days after a landing on enemy land that a unit fights from the beach.</summary>
    public int LandingDays { get; init; }
    /// <summary>Outside help (great powers, allies without units) adds at most this share to a side's force in a battle.</summary>
    public double HelpCap { get; init; }
    public double Casualties { get; init; }
    public double Killed { get; init; }
    public double CasualtyExhaustion { get; init; }
    public double Reinforce { get; init; }
    public double Broken { get; init; }
    public int SpeedKm { get; init; }
    public int MinDays { get; init; }
    public double ReserveShare { get; init; }
    public double Upkeep { get; init; }
    public double Labour { get; init; }
    public double LabourForce { get; init; }
    public double ForeignMarkup { get; init; }
    public int DeliveryDays { get; init; }
    public double ArmsOpinion { get; init; }
    public double RaiseLoyalty { get; init; }
    public double DisbandLoyalty { get; init; }
    /// <summary>Kilometres a day at sea (§6.16.6).</summary>
    public int SeaSpeedKm { get; init; }
    /// <summary>Share of its men a unit loses a day at sea off a coast the enemy holds all of.</summary>
    public double SeaLoss { get; init; }
    /// <summary>No supply passes a sea zone where the enemy holds more than this share of the coast.</summary>
    public double SeaControl { get; init; }
    /// <summary>How much longer the march through a country that is not in the war takes.</summary>
    public double TransitSlowdown { get; init; }
    /// <summary>What such a country thinks of having foreign soldiers cross its land.</summary>
    public double TransitOpinion { get; init; }
}

/// <summary>A unit of the starting army.</summary>
public readonly record struct StartUnit(UnitKind Kind, int Men);

/// <summary>A country's army at the start of 2027.</summary>
public sealed record StartArmy(int Country, double Personnel, int Industry, double Training, double Equipment,
    IReadOnlyList<StartUnit> Units, IReadOnlyList<double> Spare);

/// <summary>Armies, kinds of unit and arms sellers (game/assets/military/military.json).</summary>
public sealed class MilitaryDefinition
{
    public const int KindCount = 5;

    public MapDefinition Map { get; }
    public IReadOnlyList<KindDef> Kinds { get; }
    public ArmySettings Army { get; }
    /// <summary>Great powers that sell arms.</summary>
    public IReadOnlyList<int> Sellers { get; }
    private readonly StartArmy?[] _armies;

    private MilitaryDefinition(MapDefinition map, IReadOnlyList<KindDef> kinds, ArmySettings army, IReadOnlyList<int> sellers, StartArmy?[] armies)
    {
        Map = map;
        Kinds = kinds;
        Army = army;
        Sellers = sellers;
        _armies = armies;
    }

    public KindDef Kind(UnitKind k) => Kinds[(int)k];

    /// <summary>The country's starting army, or null (great powers and off-map countries have none).</summary>
    public StartArmy? For(int country) => _armies[country];

    public bool IsSeller(int country) => Sellers.Contains(country);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record FileJson(List<KindJson> Kinds, ArmySettings Army, List<string> Sellers, List<CountryJson> Countries);
    private sealed record KindJson(string Key, string NameTr, int Men, double Attack, double Defence, double Urban,
        bool Support, double AirCover, double Price, int Tech);
    private sealed record UnitJson(string Kind, int Men);
    private sealed record CountryJson(string Tag, double Personnel, int Industry, double Training, double Equipment,
        List<UnitJson> Units, Dictionary<string, double> Spare);

    private static readonly string[] Keys = ["infantry", "mechanized", "armour", "artillery", "air_defence"];

    public static MilitaryDefinition Parse(string json, MapDefinition map)
    {
        var file = JsonSerializer.Deserialize<FileJson>(json, Json) ?? throw new InvalidDataException("military.json is empty");
        if (file.Kinds.Count != KindCount || !file.Kinds.Select(k => k.Key).SequenceEqual(Keys))
            throw new InvalidDataException($"military: kinds must be {string.Join(", ", Keys)}");
        var kinds = file.Kinds.Select((k, i) => new KindDef((UnitKind)i, k.Key, k.NameTr, k.Men, k.Attack, k.Defence, k.Urban,
            k.Support, k.AirCover, k.Price, k.Tech)).ToArray();
        var a = file.Army;
        if (a.Manpower.Count == 0 || a.Manpower.Count != a.TrainingCap.Count || a.SeaSpeedKm <= 0 || a.TransitSlowdown < 1 || a.SeaControl is <= 0 or > 1 || a.SeaLoss is < 0 or >= 1 || a.SpeedKm <= 0 || a.SiegeDays <= 0 || a.EnemySlowdown < 1
            || a.SeaDays < 0 || a.LandingDays < 0 || a.LandingForce is <= 0 or > 1)
            throw new InvalidDataException("military: army settings are incomplete");
        UnitKind KindOf(string key, string tag)
        {
            int i = Array.IndexOf(Keys, key);
            return i >= 0 ? (UnitKind)i : throw new InvalidDataException($"military {tag}: unknown unit kind '{key}'");
        }
        var sellers = file.Sellers.Select(t => map.TryGetCountry(t, out var c) ? c.Index
            : throw new InvalidDataException($"military: unknown seller '{t}'")).ToArray();
        var armies = new StartArmy?[map.CountryCount];
        foreach (var c in file.Countries)
        {
            if (!map.TryGetCountry(c.Tag, out var country))
                throw new InvalidDataException($"military: unknown country '{c.Tag}'");
            if (armies[country.Index] is not null)
                throw new InvalidDataException($"military: {c.Tag} is listed twice");
            if (c.Units.Count == 0 || c.Industry is < 0 or > 3)
                throw new InvalidDataException($"military {c.Tag}: no units or a bad industry level");
            var spare = Keys.Select(k => c.Spare.GetValueOrDefault(k)).ToArray();
            armies[country.Index] = new StartArmy(country.Index, c.Personnel, c.Industry, c.Training, c.Equipment,
                c.Units.Select(u => new StartUnit(KindOf(u.Kind, c.Tag), u.Men)).ToArray(), spare);
        }
        foreach (var c in map.Countries)
            if (c.Playable && armies[c.Index] is null)
                throw new InvalidDataException($"military: playable country {c.Tag} has no army");
        return new MilitaryDefinition(map, kinds, a, sellers, armies);
    }

    public static MilitaryDefinition Load(string path, MapDefinition map) => Parse(File.ReadAllText(path), map);
}
