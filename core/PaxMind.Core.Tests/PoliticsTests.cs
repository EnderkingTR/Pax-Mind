using System.Text.Json.Nodes;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Tests;

public class PoliticsTests
{
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    [Fact]
    public void Every_playable_country_has_a_regime_elites_and_a_leader()
    {
        var politics = TestMap.NewWorld().Politics;
        foreach (var c in TestMap.Get().Countries)
        {
            Assert.Equal(c.Playable, politics.Has(c.Index));
            if (!c.Playable) continue;
            Assert.NotNull(politics.LeaderOf(c.Index));
            Assert.Contains(Enum.GetValues<EliteKind>(), k => politics.HasElite(c.Index, k));
        }
        Assert.False(politics.HasElite(Country("SAU"), EliteKind.Unions));
        Assert.Equal(0, politics.ElitePower(Country("SAU"), EliteKind.Unions));
    }

    [Theory]
    [InlineData("GRC", RegimeLabel.Democracy)]
    [InlineData("HRV", RegimeLabel.FlawedDemocracy)]
    [InlineData("TUR", RegimeLabel.CompetitiveAuthoritarian)]
    [InlineData("SYR", RegimeLabel.ClosedAuthoritarian)]
    [InlineData("EGY", RegimeLabel.MilitaryAuthoritarian)]
    [InlineData("IRN", RegimeLabel.TheocraticAuthoritarian)]
    [InlineData("JOR", RegimeLabel.LimitedMonarchy)]
    [InlineData("SAU", RegimeLabel.AbsoluteMonarchy)]
    public void Regime_labels_follow_from_the_settings(string tag, RegimeLabel expected)
        => Assert.Equal(expected, TestMap.NewWorld().Politics.Label(Country(tag)));

    [Fact]
    public void Leaders_are_drawn_from_the_seed()
    {
        var def = TestMap.Politics();
        var a = TestMap.NewWorld(seed: 1).Politics;
        var b = TestMap.NewWorld(seed: 1).Politics;
        var other = TestMap.NewWorld(seed: 2).Politics;
        int differ = 0;
        foreach (var p in def.Countries)
        {
            var leader = a.LeaderOf(p.Country)!;
            Assert.Equal(leader, b.LeaderOf(p.Country));
            if (other.LeaderOf(p.Country)!.Name != leader.Name) differ++;
            Assert.InRange(leader.AgeAtStart, p.LeaderMinAge, p.LeaderMaxAge);
            Assert.Equal(p.LeaderOrigin, leader.Origin);
            var firsts = leader.Female ? p.Names.Female : p.Names.Male;
            if (p.Monarch) Assert.Contains(leader.Name, firsts); // "Kral Faysal": the title comes from the data
            else Assert.Contains(firsts, f => leader.Name.StartsWith(f + " "));
        }
        Assert.True(differ > def.Countries.Count() / 2);
        Assert.NotEqual(TestMap.NewWorld(seed: 1).ComputeHash(), TestMap.NewWorld(seed: 2).ComputeHash());
    }

    [Fact]
    public void Blocs_point_at_the_country_s_identity_groups()
    {
        var def = TestMap.Politics();
        var tur = def.For(Country("TUR"))!;
        var kurdish = tur.Blocs.Single(b => b.Key == "kurdish");
        int kurd = TestMap.Society().For(Country("TUR"))!.Identities.ToList().FindIndex(g => g.Key == "kurd");
        Assert.Equal([kurd], kurdish.Appeal);
        Assert.Single(tur.Blocs, b => b.Role == BlocRole.Government);
        Assert.Empty(def.For(Country("SAU"))!.Blocs);
    }

    [Theory]
    [InlineData("elite")]
    [InlineData("government")]
    [InlineData("appeal")]
    [InlineData("missing")]
    [InlineData("policy_issue")]
    [InlineData("policy_target")]
    public void Broken_politics_are_rejected(string broken)
    {
        var doc = JsonNode.Parse(TestMap.PoliticsJson())!;
        var countries = doc["countries"]!.AsArray();
        var tur = countries.First(c => (string?)c!["tag"] == "TUR")!;
        switch (broken)
        {
            case "elite": tur["elites"]!["navy"] = new JsonObject { ["power"] = 0.5, ["loyalty"] = 0.5 }; break;
            case "government": tur["blocs"]![1]!["role"] = "government"; break;
            case "appeal": tur["blocs"]![0]!["appeal"] = new JsonArray("martian"); break;
            case "missing": countries.Remove(tur); break;
            case "policy_issue": doc["policies"]![0]!["issue"] = "nile_water"; break; // not every country has it
            case "policy_target": doc["policies"]![0]!["levels"]![1]!["effects"]![0]!["target"] = new JsonObject { ["age"] = new JsonArray("12-17") }; break;
        }
        Assert.Throws<InvalidDataException>(() => PoliticsDefinition.Parse(doc.ToJsonString(), TestMap.Get(), TestMap.Society()));
    }
}
