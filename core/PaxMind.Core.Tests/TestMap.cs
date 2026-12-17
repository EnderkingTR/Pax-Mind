using PaxMind.Core.Map;

namespace PaxMind.Core.Tests;

/// <summary>The real map from game/assets/map, loaded once for all tests.</summary>
public static class TestMap
{
    private static readonly Lazy<MapDefinition> Map = new(() => MapDefinition.Load(FindFolder()));

    public static MapDefinition Get() => Map.Value;

    private static string FindFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "game", "assets", "map");
            if (File.Exists(Path.Combine(candidate, "provinces.json"))) return candidate;
        }
        throw new DirectoryNotFoundException("game/assets/map not found");
    }
}
