using PaxMind.Core.Diplomacy;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class GenerationTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static double[] ByAge(WorldState w, int c, Opinion o)
    {
        var v = new double[Cells.AgeBands];
        w.Society.MeanBy(c, SocietyAxis.Age, o, v);
        return v;
    }

    [Fact]
    public void People_keep_their_views_as_they_grow_old()
    {
        var w = TestMap.NewWorld();
        int c = C("TUR");
        var soc = w.Society;
        for (int i = 0; i < soc.CellsOf(c); i++)
            if (Cells.Age(i) == AgeBand.From18To29) soc.ValueArr[(soc.Offset[c] + i) * CountryOpinion.ValueCount + (int)Opinion.Values] = 1;
        var before = ByAge(w, c, Opinion.Values);
        var people = new double[Cells.AgeBands];
        soc.Aggregate(c, SocietyAxis.Age, people);
        for (int y = 0; y < 8; y++) Generations.Age(w, c);
        var after = ByAge(w, c, Opinion.Values);
        Assert.True(after[0] < before[0] - 0.1, "new adults who did not live it join the youngest");
        Assert.True(after[1] > before[1] + 0.2, "those who did are in the next band now");
        Assert.True(after[1] - before[1] > after[2] - before[2] && after[2] > before[2], "and it reaches the older ones later");
        var now = new double[Cells.AgeBands];
        soc.Aggregate(c, SocietyAxis.Age, now);
        for (int b = 0; b < now.Length; b++) Assert.Equal(people[b], now[b], people[b] * 1e-9);
    }

    [Fact]
    public void Those_who_grow_up_in_war_want_order()
    {
        double Young(double war)
        {
            var w = TestMap.NewWorld();
            int c = C("POL");
            for (int y = 0; y < 10; y++)
            {
                w.Generations.TimesArr[c * GenerationTable.Times] = war;
                Generations.Age(w, c);
            }
            return ByAge(w, c, Opinion.Authority)[0];
        }
        Assert.True(Young(1) < Young(0) - 0.1);
    }

    [Fact]
    public void Views_stay_within_bounds_for_centuries()
    {
        var w = TestMap.NewWorld();
        foreach (var c in TestMap.Get().Countries.Where(c => w.Society.Has(c.Index) && w.Politics.Has(c.Index)))
        {
            double high = w.Society.Share(c.Index, SocietyAxis.Education, 2);
            for (int y = 0; y < 300; y++)
            {
                Generations.Age(w, c.Index);
                Generations.MoveBlocs(w, c.Index);
            }
            foreach (var o in Enum.GetValues<Opinion>())
                foreach (double v in ByAge(w, c.Index, o)) Assert.InRange(v, -1, 1);
            Assert.InRange(w.Society.Share(c.Index, SocietyAxis.Education, 2), high - 0.1, 0.95);
        }
    }

    [Fact]
    public void A_party_follows_its_voters_and_a_loser_comes_closer_to_the_people()
    {
        var w = TestMap.NewWorld();
        int c = C("DEU");
        var blocs = w.Politics.Definition.For(c)!.Blocs;
        Generations.MoveBlocs(w, c);
        Assert.Equal(blocs[0].Ideology[1], w.Politics.BlocViews(c, 0)[1], 6); // nobody has changed yet

        double Far(int b) => Enumerable.Range(0, 3).Sum(a => Math.Abs(w.Politics.BlocViews(c, b)[a] - w.Society.Mean(c, (Opinion)a)));
        int winner = w.Politics.GovernmentBloc(c), loser = Enumerable.Range(0, blocs.Count).Where(b => b != winner && blocs[b].AppealMask == 0).OrderByDescending(Far).First();
        double was = Far(loser);
        Generations.Learn(w, c, winner);
        for (int y = 0; y < 4; y++) Generations.MoveBlocs(w, c);
        Assert.True(Far(loser) < was - 0.03, $"{was:F3} -> {Far(loser):F3}");
    }

    [Fact]
    public void A_dead_leader_is_followed_from_within_and_a_strongman_leaves_unsure_elites()
    {
        Assert.InRange(Succession.DeathChanceYearly(60), 0.009, 0.011);
        Assert.True(Succession.DeathChanceYearly(85) > 0.08);
        var w = TestMap.NewWorld();
        int egy = C("EGY");
        var old = w.Politics.LeaderOf(egy)!;
        int bloc = w.Politics.GovernmentBloc(egy);
        double army = w.Politics.EliteLoyalty(egy, EliteKind.Army);
        var rng = Rng.For(1, 1, egy, 1);
        Succession.Die(w, egy, ref rng);
        w.RunDeferred();
        w.Events.Flush();
        Assert.NotSame(old, w.Politics.LeaderOf(egy));
        Assert.Equal(bloc, w.Politics.GovernmentBloc(egy));
        Assert.True(w.Politics.EliteLoyalty(egy, EliteKind.Army) < army - 0.1);
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.LeaderDied && e.Country == egy && e.Subject == old.Name);

        int sau = C("SAU");
        int king = Succession.AgeOf(w.Politics.LeaderOf(sau)!, 0);
        Succession.Die(w, sau, ref rng);
        Assert.True(Succession.AgeOf(w.Politics.LeaderOf(sau)!, 0) <= king - 22 || king < 42);
    }

    [Fact]
    public void A_treaty_that_runs_out_is_renewed_only_between_friends()
    {
        var w = TestMap.NewWorld();
        var dip = w.Diplomacy;
        var t = dip.Treaties.First(x => Foreign.Renews(w, x, x.A) && Foreign.Renews(w, x, x.B));
        int end = dip.TermEnd(t, 0);
        Assert.InRange(end, 1, DiplomacyTable.TreatyTerm);
        Assert.True(dip.RunsOut(t, end));
        Assert.Equal(end + DiplomacyTable.TreatyTerm, dip.TermEnd(t, end + 1));
        Foreign.Renew(w, t.Id);
        Assert.NotNull(dip.FindTreaty(t.Id));
        dip.Add(t.B, new RelationModifier(t.A, RelationStat.Opinion, -1, "test", "test", -1, 0, 0, 1));
        Foreign.Renew(w, t.Id);
        Assert.Null(dip.FindTreaty(t.Id));
        Assert.Contains(w.Events.All, e => e.Kind == EventKind.TreatyLapsed && e.Country == t.B);
    }

    [Fact]
    public void Being_far_apart_is_measured_against_the_world_of_the_day()
    {
        var w = TestMap.NewWorld();
        Assert.InRange(w.Diplomacy.Nearness(), 0.97, 1);
        foreach (var c in TestMap.Get().Countries.Where(c => w.Politics.Has(c.Index)))
        {
            var l = w.Politics.LeaderOf(c.Index)!;
            double side = c.Index % 2 == 0 ? 0.9 : -0.9;
            w.Politics.ReplaceRuler(c.Index, w.Politics.GovernmentBloc(c.Index), l with { Ideology = [side, side, side] });
        }
        Assert.InRange(w.Diplomacy.Nearness(), 0.2, 0.6);
    }

    [Fact]
    public void Old_quarrels_are_forgotten()
    {
        var m = new RelationModifier(0, RelationStat.Opinion, -1, "x", "x", -0.3, 0, 730, 0.3);
        Assert.Equal(1, m.Strength(0), 6);
        Assert.Equal(0.3, m.Strength(730), 6);
        Assert.Equal(0.15, m.Strength(730 + RelationModifier.HalfForgotten), 6);
        Assert.False(m.Spent(1000));
        Assert.True(m.Spent(100 * 365));
    }
}
