using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;
using PaxMind.Core.Map;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Tests;

/// <summary>The real map and society data from game/assets, loaded once for all tests.</summary>
public static class TestMap
{
    private static readonly Lazy<string> Assets = new(FindAssets);
    private static readonly Lazy<MapDefinition> Map = new(() => MapDefinition.Load(Path.Combine(Assets.Value, "map")));
    private static readonly Lazy<SocietyDefinition> SocietyDef =
        new(() => SocietyDefinition.Load(Path.Combine(Assets.Value, "society", "society.json"), Map.Value));

    public static MapDefinition Get() => Map.Value;

    private static readonly Lazy<PoliticsDefinition> PoliticsDef =
        new(() => PoliticsDefinition.Load(Path.Combine(Assets.Value, "politics", "politics.json"), Map.Value, SocietyDef.Value));

    private static readonly Lazy<EconomyDefinition> EconomyDef =
        new(() => EconomyDefinition.Load(Path.Combine(Assets.Value, "economy", "economy.json"), Map.Value));

    private static readonly Lazy<DiplomacyDefinition> DiplomacyDef =
        new(() => DiplomacyDefinition.Load(Path.Combine(Assets.Value, "diplomacy", "diplomacy.json"), Map.Value, SocietyDef.Value));

    private static readonly Lazy<PaxMind.Core.Military.MilitaryDefinition> MilitaryDef =
        new(() => PaxMind.Core.Military.MilitaryDefinition.Load(Path.Combine(Assets.Value, "military", "military.json"), Map.Value));

    private static readonly Lazy<PaxMind.Core.Buildings.BuildingDefinition> BuildingDef =
        new(() => PaxMind.Core.Buildings.BuildingDefinition.Load(Path.Combine(Assets.Value, "buildings", "buildings.json"), Map.Value));

    public static PaxMind.Core.Military.MilitaryDefinition Military() => MilitaryDef.Value;

    public static DiplomacyDefinition Diplomacy() => DiplomacyDef.Value;

    public static SocietyDefinition Society() => SocietyDef.Value;

    public static EconomyDefinition Economy() => EconomyDef.Value;

    public static PoliticsDefinition Politics() => PoliticsDef.Value;

    public static string GoalFile() => Path.Combine(Assets.Value, "politics", "goals.json");

    public static string PoliticsJson() => File.ReadAllText(Path.Combine(Assets.Value, "politics", "politics.json"));

    public static string SocietyJson() => File.ReadAllText(Path.Combine(Assets.Value, "society", "society.json"));

    /// <summary>A fresh world in its starting state.</summary>
    public static WorldState NewWorld(ulong seed = 1, bool army = true)
        => new(Map.Value, SocietyDef.Value, PoliticsDef.Value, EconomyDef.Value, DiplomacyDef.Value, seed, army ? MilitaryDef.Value : null, army ? BuildingDef.Value : null);

    private static string FindAssets()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "game", "assets");
            if (File.Exists(Path.Combine(candidate, "map", "provinces.json"))) return candidate;
        }
        throw new DirectoryNotFoundException("game/assets not found");
    }
}
