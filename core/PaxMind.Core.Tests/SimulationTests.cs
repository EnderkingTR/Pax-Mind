using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Tests;

public class SimulationTests
{
    private static Simulation NewSim(bool parallel = true, ulong seed = 7, bool chaos = false)
    {
        var map = TestMap.Get();
        var sim = new Simulation(TestMap.NewWorld(), seed, new SimulationOptions { Parallel = parallel, KeepJournal = true });
        if (chaos)
            foreach (var c in map.Countries.Where(c => c.Playable))
                sim.SetBrain(c.Index, new ChaosBrain());
        return sim;
    }

    private static int Province(string name) => TestMap.Get().Provinces.Single(p => p.Name == name).Id;
    private static int Country(string tag) => TestMap.Get().CountryIndex(tag);

    [Fact]
    public void DayZeroIsTheStartDateAndTicksAdvanceIt()
    {
        var sim = NewSim();
        Assert.Equal(new DateOnly(2027, 1, 1), sim.World.Today);
        for (int i = 0; i < 365; i++) sim.Tick();
        Assert.Equal(new DateOnly(2028, 1, 1), sim.World.Today);
    }

    [Fact]
    public void ParallelAndSingleThreadRunsGiveTheSameState()
    {
        var a = NewSim(parallel: true, chaos: true);
        var b = NewSim(parallel: false, chaos: true);
        for (int i = 0; i < 730; i++) { a.Tick(); b.Tick(); }
        Assert.True(a.Stats.CommandsAccepted > 100, "chaos brains should change the map");
        Assert.Contains(a.Journal, r => r.Command is SetPolicy && r.Result.Accepted);
        Assert.Equal(a.World.ComputeHash(), b.World.ComputeHash());
    }

    [Fact]
    public void DifferentSeedsGiveDifferentHistories()
    {
        var a = NewSim(seed: 1, chaos: true);
        var b = NewSim(seed: 2, chaos: true);
        for (int i = 0; i < 365; i++) { a.Tick(); b.Tick(); }
        Assert.NotEqual(a.World.ComputeHash(), b.World.ComputeHash());
    }

    [Fact]
    public void CommandsApplyNextTickInIssuerThenSubmissionOrder()
    {
        var sim = NewSim();
        int ankara = Province("Ankara");
        // submitted out of issuer order: the lower country index must still go first,
        // so the higher one ends up in control
        int high = Math.Max(Country("GRC"), Country("BGR")), low = Math.Min(Country("GRC"), Country("BGR"));
        sim.Commands.Submit(high, new DebugSetController(ankara, high));
        sim.Commands.Submit(low, new DebugSetController(ankara, low));
        Assert.Equal(Country("TUR"), sim.World.Provinces.Controller(ankara));

        sim.Tick();
        Assert.Equal(high, sim.World.Provinces.Controller(ankara));
        Assert.Equal([low, high], sim.Journal.Select(r => r.Issuer));
    }

    [Fact]
    public void ControlChangeIsOccupationNotAnnexation()
    {
        var sim = NewSim();
        int ankara = Province("Ankara");
        sim.Commands.Submit(Country("GRC"), new DebugSetController(ankara, Country("GRC")));
        sim.Tick();
        var p = sim.World.Provinces;
        Assert.Equal(Country("TUR"), p.Owner(ankara));
        Assert.Equal(Country("GRC"), p.Occupier(ankara));
        Assert.Equal(1f, p.OccupiedShare(ankara));
        Assert.Equal([ankara], sim.World.DrainChangedProvinces());
        Assert.Empty(sim.World.DrainChangedProvinces());
    }

    [Fact]
    public void RejectedCommandsChangeNothing()
    {
        var sim = NewSim();
        var untouched = NewSim();
        int offMap = TestMap.Get().Provinces.First(p => !p.Playable).Id;
        sim.Commands.Submit(Country("TUR"), new DebugSetController(offMap, Country("TUR")));
        sim.Commands.Submit(Country("TUR"), new DebugSetController(Province("Ankara"), Country("TUR")));
        sim.Tick();
        untouched.Tick();
        Assert.Equal(2, sim.Journal.Count);
        Assert.All(sim.Journal, r => Assert.False(r.Result.Accepted));
        Assert.Equal(untouched.World.ComputeHash(), sim.World.ComputeHash());
    }

    [Fact]
    public void StaggeredMonthlyScheduleRunsEveryCountryOncePerCycleAndSpreadsThem()
    {
        var schedule = Schedule.Monthly;
        const int countries = 200;
        var perDay = new int[30];
        for (int c = 0; c < countries; c++)
        {
            int runs = 0;
            for (int day = 0; day < 30; day++)
                if (schedule.IsDue(day, c, salt: 12345)) { runs++; perDay[day]++; }
            Assert.Equal(1, runs);
        }
        Assert.True(perDay.Max() <= 2 * countries / 30, $"busiest day had {perDay.Max()} countries");
    }

    [Fact]
    public void SystemsRunOnlyWhenDue()
    {
        var sim = NewSim();
        var counter = new CountingSystem();
        sim.AddSystem(counter);
        for (int i = 0; i < 60; i++) sim.Tick();
        // weekly, staggered: every country runs 8 or 9 times in 60 days
        int n = TestMap.Get().CountryCount;
        Assert.All(counter.Runs.Take(n), r => Assert.InRange(r, 8, 9));
    }

    private sealed class CountingSystem : ISystem
    {
        public readonly int[] Runs = new int[512];
        public string Name => "test.counter";
        public Schedule Schedule => Schedule.Weekly;
        public void Update(WorldState world, in SystemContext ctx, int country) => Runs[country]++;
    }
}
