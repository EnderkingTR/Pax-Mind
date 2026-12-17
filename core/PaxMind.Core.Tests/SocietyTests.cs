using System.Text.Json.Nodes;
using PaxMind.Core.Map;
using PaxMind.Core.People;

namespace PaxMind.Core.Tests;

public class SocietyTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);
    private static int Province(string tag, string name) => TestMap.Get().Provinces.Single(p => p.Key == $"{tag}:{name}").Id;

    [Fact]
    public void Cell_index_round_trips_through_its_axes()
    {
        for (int i = 0; i < Cells.Count; i++)
            Assert.Equal(i, Cells.Index(Cells.Age(i), Cells.EducationOf(i), Cells.SettlementOf(i)));
        Assert.Equal(23, Cells.Index(AgeBand.Over65, Education.High, Settlement.Rural));
    }

    [Fact]
    public void Every_playable_country_has_people_that_match_its_provinces()
    {
        var world = TestMap.NewWorld();
        var society = world.Society;
        foreach (var c in TestMap.Get().Countries.Where(c => c.Playable))
        {
            Assert.True(society.Has(c.Index), c.Tag);
            var def = TestMap.Society().For(c.Index)!;
            Assert.Equal(def.Population, society.Population(c.Index), def.Population * 1e-9);
            double provinces = TestMap.Get().Provinces.Where(p => p.StartOwner == c.Index)
                .Sum(p => society.ProvincePopulation(p.Id));
            Assert.InRange(provinces / society.Population(c.Index), 0.995, 1.005);
        }
    }

    [Fact]
    public void Off_map_countries_have_no_society()
    {
        var society = TestMap.NewWorld().Society;
        int russia = Country("RUS");
        Assert.False(society.Has(russia));
        Assert.Equal(0, society.Population(russia));
    }

    [Fact]
    public void Every_view_adds_up_to_the_adults()
    {
        var society = TestMap.NewWorld().Society;
        int tur = Country("TUR");
        Span<double> sums = stackalloc double[4];
        foreach (var axis in new[] { SocietyAxis.Age, SocietyAxis.Education, SocietyAxis.Settlement })
        {
            society.Aggregate(tur, axis, sums);
            double total = 0;
            for (int i = 0; i < Cells.Size(axis); i++) total += sums[i];
            Assert.Equal(society.Adults(tur), total, society.Adults(tur) * 1e-9);
        }
    }

    [Fact]
    public void Urban_view_matches_the_national_urban_share()
    {
        var society = TestMap.NewWorld().Society;
        foreach (var def in TestMap.Society().Countries)
            Assert.InRange(society.Share(def.Country, SocietyAxis.Settlement, (int)Settlement.Urban),
                def.UrbanShare - 0.01, def.UrbanShare + 0.01);
    }

    [Fact]
    public void Numbers_are_plausible()
    {
        var society = TestMap.NewWorld().Society;
        int tur = Country("TUR"), egy = Country("EGY");
        Assert.InRange(society.Population(tur), 80e6, 95e6);
        Assert.True(society.Population(egy) > society.Population(tur));
        Assert.True(society.Population(Country("CYN")) < 1e6);
        Assert.True(society.ProvincePopulation(Province("TUR", "Istanbul")) > society.ProvincePopulation(Province("TUR", "Ankara")));

        // younger cohorts are more educated
        double Higher(AgeBand age)
        {
            double high = society.People(tur, Cells.Index(age, Education.High, Settlement.Urban))
                        + society.People(tur, Cells.Index(age, Education.High, Settlement.Rural));
            double all = 0;
            for (int e = 0; e < Cells.EducationLevels; e++)
                for (int s = 0; s < Cells.Settlements; s++)
                    all += society.People(tur, Cells.Index(age, (Education)e, (Settlement)s));
            return high / all;
        }
        Assert.True(Higher(AgeBand.From18To29) > Higher(AgeBand.Over65));
    }

    [Fact]
    public void Missing_playable_country_is_rejected()
    {
        var doc = JsonNode.Parse(TestMap.SocietyJson())!;
        var countries = doc["countries"]!.AsArray();
        countries.Remove(countries.First(c => (string?)c!["tag"] == "TUR"));
        var e = Assert.Throws<InvalidDataException>(() => SocietyDefinition.Parse(doc.ToJsonString(), TestMap.Get()));
        Assert.Contains("TUR", e.Message);
    }

    [Fact]
    public void Province_of_another_country_is_rejected()
    {
        var doc = JsonNode.Parse(TestMap.SocietyJson())!;
        var tur = doc["countries"]!.AsArray().First(c => (string?)c!["tag"] == "TUR")!;
        tur["provinces"]![0]![0] = Province("GRC", "Attiki");
        Assert.Throws<InvalidDataException>(() => SocietyDefinition.Parse(doc.ToJsonString(), TestMap.Get()));
    }

    [Fact]
    public void Society_must_belong_to_the_same_map()
    {
        var otherMap = MapDefinition.Parse(
            File.ReadAllText(Path.Combine(AssetsMap(), "provinces.json")),
            File.ReadAllText(Path.Combine(AssetsMap(), "countries.json")));
        Assert.Throws<ArgumentException>(() => new WorldState(otherMap, TestMap.Society()));
    }

    private static string AssetsMap()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string candidate = Path.Combine(dir.FullName, "game", "assets", "map");
            if (File.Exists(Path.Combine(candidate, "provinces.json"))) return candidate;
        }
        throw new DirectoryNotFoundException();
    }
}
