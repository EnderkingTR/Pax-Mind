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
        for (int i = 0; i < Cells.PerIdentity * Cells.MaxIdentities; i++)
            Assert.Equal(i, Cells.Index(Cells.Age(i), Cells.EducationOf(i), Cells.SettlementOf(i), Cells.Identity(i)));
        Assert.Equal(23, Cells.Index(AgeBand.Over65, Education.High, Settlement.Rural));
        Assert.Equal(24 + 23, Cells.Index(AgeBand.Over65, Education.High, Settlement.Rural, identity: 1));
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
        int russia = Country("EUU");
        Assert.False(society.Has(russia));
        Assert.Equal(0, society.Population(russia));
    }

    [Fact]
    public void Every_view_adds_up_to_the_adults()
    {
        var society = TestMap.NewWorld().Society;
        int tur = Country("TUR");
        Span<double> sums = stackalloc double[4];
        foreach (var axis in Enum.GetValues<SocietyAxis>())
        {
            society.Aggregate(tur, axis, sums);
            double total = 0;
            for (int i = 0; i < society.AxisSize(tur, axis); i++) total += sums[i];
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
    public void Identity_groups_are_where_the_data_puts_them()
    {
        var society = TestMap.NewWorld().Society;
        var def = TestMap.Society();
        int tur = Country("TUR"), alb = Country("ALB");
        int kurd = def.For(tur)!.Identities.ToList().FindIndex(g => g.Key == "kurd");
        Assert.True(kurd > 0);
        Assert.Equal(3, society.IdentityCount(tur));
        Assert.Equal(3 * Cells.PerIdentity, society.CellsOf(tur));
        Assert.InRange(society.Share(tur, SocietyAxis.Identity, kurd), 0.10, 0.20);
        Assert.True(society.ProvinceIdentityShare(Province("TUR", "Diyarbakir"), kurd) > 0.5);
        Assert.True(society.ProvinceIdentityShare(Province("TUR", "Konya"), kurd) < 0.1);

        // a country without groups has one implicit group holding everyone
        int albanian = TestMap.Get().Provinces.First(p => p.StartOwner == alb).Id;
        Assert.Empty(def.For(alb)!.Identities);
        Assert.Equal(1, society.IdentityCount(alb));
        Assert.Equal(1.0, society.ProvinceIdentityShare(albanian, 0));

        // every province's identity shares add up to one
        foreach (var p in TestMap.Get().Provinces.Where(p => society.Has(p.StartOwner)))
        {
            double sum = 0;
            for (int g = 0; g < society.IdentityCount(p.StartOwner); g++) sum += society.ProvinceIdentityShare(p.Id, g);
            Assert.Equal(1.0, sum, 1e-3);
        }
    }

    [Fact]
    public void Identity_view_matches_the_province_shares()
    {
        // the group's people in the cells must equal its people across provinces (adults and children alike)
        var society = TestMap.NewWorld().Society;
        foreach (var def in TestMap.Society().Countries.Where(d => d.Identities.Count > 0))
        {
            var provinces = TestMap.Get().Provinces.Where(p => p.StartOwner == def.Country).ToList();
            double total = provinces.Sum(p => society.ProvincePopulation(p.Id));
            for (int g = 0; g < def.Identities.Count; g++)
            {
                double fromProvinces = provinces.Sum(p => society.ProvincePopulation(p.Id) * society.ProvinceIdentityShare(p.Id, g)) / total;
                Assert.InRange(society.Share(def.Country, SocietyAxis.Identity, g), fromProvinces - 0.005, fromProvinces + 0.005);
            }
        }
    }

    [Fact]
    public void Identity_shares_that_do_not_add_up_are_rejected()
    {
        var doc = JsonNode.Parse(TestMap.SocietyJson())!;
        var tur = doc["countries"]!.AsArray().First(c => (string?)c!["tag"] == "TUR")!;
        tur["provinces"]![0]![3] = 0.9;
        Assert.Throws<InvalidDataException>(() => SocietyDefinition.Parse(doc.ToJsonString(), TestMap.Get()));
    }

    [Fact]
    public void Opinions_are_in_range_and_weights_add_up()
    {
        var society = TestMap.NewWorld().Society;
        foreach (var def in TestMap.Society().Countries)
        {
            int c = def.Country;
            for (int cell = 0; cell < society.CellsOf(c); cell++)
            {
                foreach (var o in new[] { Opinion.Economy, Opinion.Values, Opinion.Authority })
                    Assert.InRange(society.Value(c, cell, o), -1, 1);
                Assert.InRange(society.Value(c, cell, Opinion.Trust), 0, 1);
                Assert.InRange(society.Value(c, cell, Opinion.Activism), 0, 1);
                double media = Enum.GetValues<MediaChannel>().Sum(ch => society.Media(c, cell, ch));
                Assert.Equal(1.0, media, 0.01);
                double demands = Enumerable.Range(0, society.IssueCount(c)).Sum(i => society.Demand(c, cell, i));
                Assert.Equal(1.0, demands, 0.01);
            }
        }
    }

    [Fact]
    public void Opinions_follow_the_data()
    {
        var society = TestMap.NewWorld().Society;
        var def = TestMap.Society();
        int tur = Country("TUR"), isr = Country("ISR"), egy = Country("EGY");
        int Group(int country, string key) => def.For(country)!.Identities.ToList().FindIndex(g => g.Key == key);
        Span<double> v = stackalloc double[4];

        // Kurds trust the Turkish government less than Turks do
        society.MeanBy(tur, SocietyAxis.Identity, Opinion.Trust, v);
        Assert.True(v[Group(tur, "kurd")] < v[Group(tur, "turk")] - 0.15);
        // ...and it shows in the provinces where they live
        Assert.True(society.ProvinceMean(Province("TUR", "Diyarbakir"), Opinion.Trust)
                    < society.ProvinceMean(Province("TUR", "Konya"), Opinion.Trust) - 0.1);

        // the common age gap: the young are more secular ...
        society.MeanBy(tur, SocietyAxis.Age, Opinion.Values, v);
        Assert.True(v[(int)AgeBand.From18To29] > v[(int)AgeBand.Over65] + 0.2);
        // ... except where a country overrides it
        society.MeanBy(isr, SocietyAxis.Age, Opinion.Values, v);
        Assert.True(v[(int)AgeBand.From18To29] < v[(int)AgeBand.Over65]);
        society.MeanBy(isr, SocietyAxis.Identity, Opinion.Values, v);
        Assert.True(v[Group(isr, "haredi")] < v[Group(isr, "jewish")] - 0.5);

        // the young follow social media, the old television
        Assert.True(society.Media(tur, Cells.Index(AgeBand.From18To29, Education.Mid, Settlement.Urban), MediaChannel.Social)
                    > society.Media(tur, Cells.Index(AgeBand.Over65, Education.Mid, Settlement.Urban), MediaChannel.Social) + 0.2);

        // country issues and regional defaults
        Assert.Contains(def.For(egy)!.Opinion.Issues, i => i.Key == "nile_water");
        Assert.Equal(8, society.IssueCount(tur));
        Assert.Null(def.For(tur)!.Opinion.RegionDefault);
        Assert.Equal("middle_east", def.For(Country("IRQ"))!.Opinion.RegionDefault);
        Assert.Equal("gulf", def.For(Country("QAT"))!.Opinion.RegionDefault);
        Assert.True(society.Mean(Country("QAT"), Opinion.Activism) < 0.1); // mostly foreign workers
    }

    [Fact]
    public void Broken_opinions_are_rejected()
    {
        var doc = JsonNode.Parse(TestMap.SocietyJson())!;
        var tur = doc["countries"]!.AsArray().First(c => (string?)c!["tag"] == "TUR")!;
        tur["opinion"]!["demands"]![0] = 0.9; // first cell's weights no longer add up to 1
        Assert.Throws<InvalidDataException>(() => SocietyDefinition.Parse(doc.ToJsonString(), TestMap.Get()));

        doc = JsonNode.Parse(TestMap.SocietyJson())!;
        doc["countries"]!.AsArray().First(c => (string?)c!["tag"] == "GRC")!.AsObject().Remove("opinion");
        var e = Assert.Throws<InvalidDataException>(() => SocietyDefinition.Parse(doc.ToJsonString(), TestMap.Get()));
        Assert.Contains("GRC", e.Message);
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
        Assert.Throws<ArgumentException>(() => new WorldState(otherMap, TestMap.Society(), TestMap.Politics(), TestMap.Economy(), TestMap.Diplomacy(), 1));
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
