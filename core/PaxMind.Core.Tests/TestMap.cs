using PaxMind.Core.Map;
using PaxMind.Core.People;

namespace PaxMind.Core.Tests;

/// <summary>The real map and society data from game/assets, loaded once for all tests.</summary>
public static class TestMap
{
    private static readonly Lazy<string> Assets = new(FindAssets);
    private static readonly Lazy<MapDefinition> Map = new(() => MapDefinition.Load(Path.Combine(Assets.Value, "map")));
    private static readonly Lazy<SocietyDefinition> SocietyDef =
        new(() => SocietyDefinition.Load(Path.Combine(Assets.Value, "society", "society.json"), Map.Value));

    public static MapDefinition Get() => Map.Value;

    public static SocietyDefinition Society() => SocietyDef.Value;

    public static string SocietyJson() => File.ReadAllText(Path.Combine(Assets.Value, "society", "society.json"));

    /// <summary>A fresh world in its starting state.</summary>
    public static WorldState NewWorld() => new(Map.Value, SocietyDef.Value);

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
