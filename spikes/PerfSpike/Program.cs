using System.Diagnostics;
using PaxMind.PerfSpike;

// Pax Mind performance spike: a fake world at full scale, run headless, timed tick by tick.
// Usage: dotnet run -c Release [-- quick]

bool quick = args.Contains("quick");
int mainYears = quick ? 2 : 10;
int sideYears = quick ? 1 : 5;

Console.WriteLine($"CPU threads: {Environment.ProcessorCount}, .NET {Environment.Version}, Server GC: {System.Runtime.GCSettings.IsServerGC}");
Console.WriteLine();

var results = new List<(string Name, Report R)>
{
    ("A. World, parallel, staggered (target setup)", Bench(new WorldConfig(), stagger: true, parallel: true, horizon: 12, years: mainYears)),
    ("B. World, single thread, staggered (weak CPU proxy)", Bench(new WorldConfig(), stagger: true, parallel: false, horizon: 12, years: sideYears)),
    ("C. World, parallel, NOT staggered (everything on the same day)", Bench(new WorldConfig(), stagger: false, parallel: true, horizon: 12, years: sideYears)),
    ("D. Stress: 96 segments in every country, 24-month AI lookahead", Bench(new WorldConfig { IdentityMin = 4 }, stagger: true, parallel: true, horizon: 24, years: sideYears)),
};

Console.WriteLine("==================== SUMMARY ====================");
Console.WriteLine($"{"Scenario",-66} {"avg",7} {"p99",7} {"max",7} {"days/s",8} {"s/year",7}");
foreach (var (name, r) in results)
    Console.WriteLine($"{name,-66} {r.Avg,7:F3} {r.P99,7:F3} {r.Max,7:F3} {r.DaysPerSecond,8:F0} {r.SecondsPerYear,7:F2}");
Console.WriteLine("(tick times in ms)");
Console.WriteLine();

// Determinism: same seed must give bit-identical state, whatever the thread count.
Console.WriteLine("==================== DETERMINISM ====================");
int detDays = quick ? 200 : 730;
ulong h1 = RunHash(parallel: true, detDays);
ulong h2 = RunHash(parallel: true, detDays);
ulong h3 = RunHash(parallel: false, detDays);
Console.WriteLine($"parallel run 1 : {h1:X16}");
Console.WriteLine($"parallel run 2 : {h2:X16}");
Console.WriteLine($"single thread  : {h3:X16}");
Console.WriteLine(h1 == h2 && h2 == h3 ? $"OK: identical after {detDays} days" : "FAIL: runs diverged");

static ulong RunHash(bool parallel, int days)
{
    var cfg = new WorldConfig();
    var sim = new Simulation(World.Generate(cfg), cfg.Seed, stagger: true, parallel: parallel, horizonMonths: 12);
    for (int d = 0; d < days; d++) sim.Tick();
    return sim.W.StateHash();
}

static Report Bench(WorldConfig cfg, bool stagger, bool parallel, int horizon, int years)
{
    long memBefore = GC.GetTotalMemory(true);
    var gen = Stopwatch.StartNew();
    var world = World.Generate(cfg);
    gen.Stop();
    long memWorld = GC.GetTotalMemory(true) - memBefore;

    var sim = new Simulation(world, cfg.Seed, stagger, parallel, horizon);
    for (int d = 0; d < 60; d++) sim.Tick(); // warm-up: JIT, caches
    sim.ApplyTime = sim.LocalTime = sim.RelationTime = sim.AiTime = 0;
    sim.CommandsApplied = sim.Thinks = 0;
    Array.Clear(sim.CommandsByType);

    int days = years * 365;
    var tickMs = new double[days];
    int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
    long alloc0 = GC.GetTotalAllocatedBytes(true);
    var total = Stopwatch.StartNew();
    for (int d = 0; d < days; d++)
    {
        long t = Stopwatch.GetTimestamp();
        sim.Tick();
        tickMs[d] = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
    }
    total.Stop();
    long alloc = GC.GetTotalAllocatedBytes(true) - alloc0;

    var sorted = (double[])tickMs.Clone();
    Array.Sort(sorted);
    double Pct(double p) => sorted[Math.Min(sorted.Length - 1, (int)(p * sorted.Length))];
    double ToMs(long ticks) => ticks * 1000.0 / Stopwatch.Frequency / days;

    var r = new Report
    {
        Avg = tickMs.Average(),
        P50 = Pct(0.50),
        P95 = Pct(0.95),
        P99 = Pct(0.99),
        Max = sorted[^1],
        DaysPerSecond = days / total.Elapsed.TotalSeconds,
        SecondsPerYear = total.Elapsed.TotalSeconds / years,
    };

    Console.WriteLine($"--- {(parallel ? "parallel" : "single thread")}, {(stagger ? "staggered" : "not staggered")}, lookahead {horizon} months, {years} years");
    Console.WriteLine($"world: {world.CountryCount} countries, {world.SegmentCount} segments, {world.ProvinceCount} provinces, {world.RelationCount} relations, {world.ArmyCount} armies");
    Console.WriteLine($"world generation: {gen.ElapsedMilliseconds} ms, world memory: {memWorld / 1024.0 / 1024.0:F1} MB");
    Console.WriteLine($"tick ms  avg {r.Avg:F3} | p50 {r.P50:F3} | p95 {r.P95:F3} | p99 {r.P99:F3} | max {r.Max:F3}");
    Console.WriteLine($"phases ms/tick  apply {ToMs(sim.ApplyTime):F3} | local {ToMs(sim.LocalTime):F3} | relations {ToMs(sim.RelationTime):F3} | ai {ToMs(sim.AiTime):F3}");
    Console.WriteLine($"speed: {r.DaysPerSecond:F0} days/s, {r.SecondsPerYear:F2} s per game year");
    Console.WriteLine($"ai: {sim.Thinks} deliberations, {sim.CommandsApplied} commands applied ({sim.CommandsApplied / (double)days:F1}/day)");
    Console.WriteLine("    " + string.Join(", ", Enum.GetValues<CommandType>().Select(t => $"{t} {sim.CommandsByType[(int)t]}")));
    float avgApproval = world.Approval.Average();
    int wars = world.AtWar.Count(b => b == 1) / 2;
    Console.WriteLine($"    sanity: mean approval {avgApproval:F2}, mean stability {world.Stability.Average():F2}, wars {wars}");
    Console.WriteLine($"gc: gen0 {GC.CollectionCount(0) - gc0}, gen1 {GC.CollectionCount(1) - gc1}, gen2 {GC.CollectionCount(2) - gc2}, allocated {alloc / 1024.0 / days:F1} KB/tick");
    Console.WriteLine($"non-finite values: {world.CountNonFinite()}");
    Console.WriteLine();
    return r;
}

sealed class Report
{
    public double Avg, P50, P95, P99, Max, DaysPerSecond, SecondsPerYear;
}
