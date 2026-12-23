using System.Text.Json;
using PaxMind.Core.Buildings;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Goals;

namespace PaxMind.Core.Tests;

public class GoalTests
{
    private static readonly GoalDefinition Defs = GoalDefinition.Load(TestMap.GoalFile());

    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static (GoalDef Def, Goal Goal) Offered(WorldState w, string tag, GoalKind kind, int years = 10)
        => National.Offer(w, Defs, C(tag), years).Where(x => x.Def.Kind == kind).Select(x => (x.Def, x.Goal)).Single();

    [Fact]
    public void Every_playable_country_has_goals_of_three_kinds_to_choose_from()
    {
        var w = TestMap.NewWorld();
        foreach (var c in w.Map.Countries.Where(c => c.Playable))
            foreach (int years in new[] { 0, 10, 25 })
            {
                var offer = National.Offer(w, Defs, c.Index, years);
                Assert.True(offer.Count > National.Chosen, $"{c.Tag}: {offer.Count} goals");
                Assert.Equal(National.Chosen, offer.Take(National.Chosen).Select(x => x.Def.Area).Distinct().Count());
                Assert.All(offer, x => Assert.True(double.IsFinite(x.Goal.Start) && double.IsFinite(x.Goal.Target), $"{c.Tag} {x.Def.Key}"));
            }
    }

    [Fact]
    public void Goals_fit_the_country()
    {
        var w = TestMap.NewWorld();
        Assert.Equal(GoalKind.Borders, National.Offer(w, Defs, C("UKR"), 10)[0].Def.Kind);
        Assert.Contains(National.Offer(w, Defs, C("GRC"), 10).Take(2), x => x.Def.Kind == GoalKind.Debt);
        Assert.DoesNotContain(National.Offer(w, Defs, C("TUR"), 10), x => x.Def.Kind is GoalKind.Neutral or GoalKind.Debt); // in NATO, owes little
        Assert.DoesNotContain(National.Offer(w, Defs, C("LUX"), 10), x => x.Def.Kind is GoalKind.Land or GoalKind.Prices);
    }

    [Fact]
    public void Nothing_is_reached_by_standing_still()
    {
        var w = TestMap.NewWorld();
        var past = Chronicle.Begin(w);
        foreach (var c in w.Map.Countries.Where(c => c.Playable))
            foreach (var (def, goal, _) in National.Offer(w, Defs, c.Index, 10))
                if (def.Kind is not (GoalKind.Peace or GoalKind.Borders or GoalKind.Neutral or GoalKind.Support))
                    Assert.True(National.Of(w, past, def, goal, c.Index, rank: false).Grade == Grade.Missed, $"{c.Tag} {def.Key}");
    }

    [Fact]
    public void Keeping_score_does_not_change_the_world()
    {
        ulong Play(bool score)
        {
            var w = TestMap.NewWorld();
            var sim = new Simulation(w, 1);
            var past = Chronicle.Begin(w);
            for (int d = 1; d <= 60; d++)
            {
                sim.Tick();
                if (!score || d % 7 != 0) continue;
                past.Note(w);
                foreach (var (def, goal, _) in National.Offer(w, Defs, C("TUR"), 10)) National.Of(w, past, def, goal, C("TUR"));
            }
            return w.ComputeHash();
        }
        Assert.Equal(Play(false), Play(true));
    }

    [Fact]
    public void A_recognised_claim_wins_the_sea_and_half_the_land()
    {
        var w = TestMap.NewWorld();
        var past = Chronicle.Begin(w);
        var (sea, atSea) = Offered(w, "TUR", GoalKind.Land);
        w.Crises.SetStatus(atSea.About, ClaimStatus.Recognised);
        Assert.Equal(Grade.Met, National.Of(w, past, sea, atSea, C("TUR")).Grade);

        var (land, ashore) = Offered(w, "SRB", GoalKind.Land);
        Assert.Equal(Grade.Missed, National.Of(w, past, land, ashore, C("SRB")).Grade);
        w.Crises.SetStatus(ashore.About, ClaimStatus.Recognised);
        Assert.Equal(Grade.Partly, National.Of(w, past, land, ashore, C("SRB")).Grade);
        foreach (int p in National.LandOf(w, w.Crises.Claim(ashore.About))) w.Provinces.SetOwner(p, C("SRB"));
        Assert.Equal(Grade.Met, National.Of(w, past, land, ashore, C("SRB")).Grade);
    }

    [Fact]
    public void Lost_land_breaks_the_borders()
    {
        var w = TestMap.NewWorld();
        var past = Chronicle.Begin(w);
        var (def, goal) = Offered(w, "TUR", GoalKind.Borders);
        Assert.Equal(Grade.Met, National.Of(w, past, def, goal, C("TUR")).Grade);
        w.Provinces.SetOwner(National.Home(w, C("TUR"))[0], C("SYR"));
        Assert.Equal(Grade.Missed, National.Of(w, past, def, goal, C("TUR")).Grade);
    }

    [Fact]
    public void Approval_is_judged_over_the_whole_term()
    {
        var w = TestMap.NewWorld();
        var past = Chronicle.Begin(w);
        int c = C("TUR");
        var (def, goal) = Offered(w, "TUR", GoalKind.Support);
        (past.Weeks, past.Approval[c]) = (10, 10 * (goal.Target + 0.01));
        Assert.Equal(Grade.Met, National.Of(w, past, def, goal, c).Grade);
        past.Approval[c] = 10 * (goal.Target - def["partly"] / 2);
        Assert.Equal(Grade.Partly, National.Of(w, past, def, goal, c).Grade);
        past.Approval[c] = 1;
        Assert.Equal(Grade.Missed, National.Of(w, past, def, goal, c).Grade);
    }

    /// <summary>Whoever does what the hint says gets there, and what the hint does not say is not asked.</summary>
    [Fact]
    public void Prices_come_down_for_a_player_who_builds_power_plants()
    {
        var w = TestMap.NewWorld();
        var sim = new Simulation(w, 1);
        var past = Chronicle.Begin(w);
        int c = C("EGY");
        Assert.DoesNotContain(National.Offer(w, Defs, C("TUR"), 10), x => x.Def.Kind == GoalKind.Prices); // too much to bring down this way
        var (def, goal) = Offered(w, "EGY", GoalKind.Prices);
        var power = w.Buildings!.Definition.Types.Single(t => t.Key == "power");
        for (int d = 0; d < 3650; d++)
        {
            if (d % 30 == 0)
                foreach (int p in w.Contacts.Owned(c).OrderByDescending(w.Society.ProvincePopulation).ToList())
                    if (Construction.Check(w, c, power, p) is null) { sim.Commands.Submit(c, new Build("power", p)); break; }
            sim.Tick();
        }
        var at = National.Of(w, past, def, goal, c);
        Assert.True(at.Grade == Grade.Met, $"{goal.Start:0.0} -> {goal.Target:0.0}, got {at.Value:0.0}");
    }

    [Fact]
    public void The_score_survives_being_saved()
    {
        var w = TestMap.NewWorld();
        var past = Chronicle.Begin(w);
        var sim = new Simulation(w, 1);
        for (int d = 0; d < 7; d++) sim.Tick();
        past.Note(w);
        var back = JsonSerializer.Deserialize<Chronicle>(JsonSerializer.Serialize(past))!;
        foreach (var kind in Enum.GetValues<GoalKind>().Where(Chronicle.Ranked))
            Assert.Equal(National.Rank(w, past, kind, C("TUR")), National.Rank(w, back, kind, C("TUR")));
        Assert.Equal(1, back.Weeks);
    }
}
