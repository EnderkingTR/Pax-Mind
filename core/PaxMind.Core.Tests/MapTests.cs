using PaxMind.Core.Map;

namespace PaxMind.Core.Tests;

public class MapTests
{
    [Fact]
    public void LoadsTheScenario()
    {
        var map = TestMap.Get();
        Assert.Equal(new DateOnly(2027, 1, 1), map.StartDate);
        Assert.True(map.ProvinceCount > 500);
        Assert.Equal(195, map.Countries.Count(c => c.Playable));
    }

    [Fact]
    public void ProvinceIdsMatchTheirPosition()
    {
        var map = TestMap.Get();
        for (int id = 1; id <= map.ProvinceCount; id++)
            Assert.Equal(id, map.Province(id).Id);
    }

    [Fact]
    public void OccupationKeepsOwnership()
    {
        var map = TestMap.Get();
        var golan = map.Provinces.Single(p => p.Name == "Golan Heights");
        Assert.Equal("SYR", map.Countries[golan.StartOwner].Tag);
        Assert.Equal("ISR", map.Countries[golan.StartController].Tag);
    }

    [Fact]
    public void PlayableProvincesBelongToPlayableCountries()
    {
        var map = TestMap.Get();
        foreach (var p in map.Provinces.Where(p => p.Playable))
            Assert.NotEqual(CountryKind.OffMap, map.Countries[p.StartOwner].Kind);
    }
}
