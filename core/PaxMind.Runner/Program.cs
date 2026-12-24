// Headless runner: runs the simulation without any UI, measures tick times and checks determinism.
//
//   dotnet run --project core/PaxMind.Runner -c Release -- [options]
//     --days N       days to simulate (default 3650)
//     --seed N       random seed (default 1)
//     --threads N    threads for the parallel phases (default: all cores; 1 = single thread)
//     --chaos        give every playable country the ChaosBrain test brain
//     --ai           give every playable country a LeaderBrain (AI leaders switching policies)
//     --verify       run again single-threaded and compare the final state hashes
//     --map DIR      folder with provinces.json and countries.json (default: game/assets/map)
//     --report       print every country's public opinion at the end (approval, trust, blocs)
//     --war T:X:K:k  start a war on day one, e.g. SRB:KOS:Recognise:kosovo, and trace it week by week
//     --replay DIR   play a bug report (bugs/<time>/ or its record.json) again: hash check, refused commands, audit
//     --after N      with --replay: let the AI play on N more days under the audit
//     --fuzz WHO     AI game where WHO (TAG,TAG / all / a number drawn per seed) presses random buttons; audit every day
//     --seeds N      with --fuzz: games to play, seeds from --seed on (default 1)
//     --trace        with --fuzz: list each game's war events
//     --savelab      play each game twice, once saved and opened again every 37 days; both must stay the same (--seeds, --days 365)
//     --century N    AI game of N years: every ten years, how far each system has drifted, with the audit (--seed)
//     --economy CUB,AFG  AI game: once a year, these countries' economy and what moves it (--days, --seed)
//     --weigh all    what leaders everywhere think of each policy on the start date, and why (a list of keys also works)
//     --goals        AI game: how many countries reach each national goal after 10 and 25 years (--days, --seed)
//     --approval     AI game: once a year, world mean approval and trust and what holds them there, by source (--days, --seed)
//     --warlab       war lab: per seed two random neighbours go to war, AI on both sides; measure (--seeds, --days 365)
//     --pairs land|sea  with --warlab: only neighbours by land, or only those across a sea crossing
//     --balance      with --fuzz: measure battles, sieges, wear and wars (TASARIM.md §6.16.1 targets)
using System.Diagnostics;
using System.Globalization;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;
using PaxMind.Core.Map;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

int days = 3650, threads = Environment.ProcessorCount;
ulong seed = 1;
bool chaos = false, ai = false, verify = false, report = false;
string? mapDir = null;
string? warArg = null, replayDir = null, fuzz = null, pairs = null;
int after = 0, seeds = 1;
bool daysGiven = false, trace = false, balance = false, warlab = false, saveLab = false, approvalLab = false, goalLab = false;
int centuryYears = 0;
string? economyOf = null, weigh = null;

for (int i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--days": days = int.Parse(args[++i], CultureInfo.InvariantCulture); daysGiven = true; break;
        case "--replay": replayDir = args[++i]; break;
        case "--after": after = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--fuzz": fuzz = args[++i]; break;
        case "--trace": trace = true; break;
        case "--balance": balance = true; break;
        case "--warlab": warlab = true; break;
        case "--savelab": saveLab = true; break;
        case "--goals": goalLab = true; break;
        case "--approval": approvalLab = true; break;
        case "--weigh": weigh = args[++i]; break;
        case "--economy": economyOf = args[++i]; break;
        case "--century": centuryYears = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--pairs": pairs = args[++i]; break;
        case "--seeds": seeds = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--seed": seed = ulong.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--threads": threads = int.Parse(args[++i], CultureInfo.InvariantCulture); break;
        case "--chaos": chaos = true; break;
        case "--ai": ai = true; break;
        case "--verify": verify = true; break;
        case "--report": report = true; break;
        case "--map": mapDir = args[++i]; break;
        case "--war": warArg = args[++i]; break;
        default:
            Console.Error.WriteLine($"unknown option {args[i]}");
            return 2;
    }
}

mapDir ??= FindMapFolder();
var load = Stopwatch.StartNew();
var map = MapDefinition.Load(mapDir);
var society = SocietyDefinition.Load(Path.Combine(mapDir, "..", "society", "society.json"), map);
var politics = PoliticsDefinition.Load(Path.Combine(mapDir, "..", "politics", "politics.json"), map, society);
var economy = EconomyDefinition.Load(Path.Combine(mapDir, "..", "economy", "economy.json"), map);
var diplomacy = DiplomacyDefinition.Load(Path.Combine(mapDir, "..", "diplomacy", "diplomacy.json"), map, society);
var military = PaxMind.Core.Military.MilitaryDefinition.Load(Path.Combine(mapDir, "..", "military", "military.json"), map);
var buildings = PaxMind.Core.Buildings.BuildingDefinition.Load(Path.Combine(mapDir, "..", "buildings", "buildings.json"), map);
Console.WriteLine($"map: {map.ProvinceCount} provinces, {map.CountryCount} countries, start {map.StartDate:yyyy-MM-dd}; " +
                  $"society: {society.Countries.Count()} countries, {society.Countries.Sum(c => c.Population) / 1e6:F1} M people " +
                  $"(loaded in {load.ElapsedMilliseconds} ms)");

var data = new GameData(map, society, politics, economy, diplomacy, military, buildings);
if (replayDir is not null) return Testing.Replay(data, replayDir, after, threads);
if (warlab) return Testing.WarLab(data, seeds, seed, daysGiven ? days : 365, threads, pairs);
if (saveLab) return Testing.SaveLab(data, seeds, seed, daysGiven ? days : 365, threads);
if (centuryYears > 0) return Testing.CenturyLab(data, seed, centuryYears, threads);
if (weigh is not null) return Testing.WeighLab(data, seed, weigh);
if (economyOf is not null) return Testing.EconomyLab(data, seed, economyOf, days, threads);
if (goalLab) return Testing.GoalLab(data, Path.Combine(mapDir, "..", "politics", "goals.json"), seed, daysGiven ? days : 3650, threads);
if (approvalLab) return Testing.ApprovalLab(data, seed, days, threads);
if (fuzz is not null) return Testing.Fuzz(data, fuzz, seeds, seed, daysGiven ? days : 730, threads, trace, balance);

var (hash, sim) = Run(map, society, politics, economy, diplomacy, military, buildings, seed, days, threads, chaos, ai, warArg);
var s = sim.Stats;
Console.WriteLine($"simulated {days} days to {sim.World.Today:yyyy-MM-dd} with {threads} thread(s){(chaos ? ", chaos brains" : "")}");
Console.WriteLine($"tick: avg {s.AverageMs:F3} ms, p99 {s.Percentile(0.99):F3} ms, max {s.MaxMs:F3} ms " +
                  $"(commands {s.CommandMs / s.Ticks:F3}, systems {s.SystemMs / s.Ticks:F3}, ai {s.AiMs / s.Ticks:F3})");
Console.WriteLine($"one game year: {s.AverageMs * 365 / 1000:F2} s");
Console.WriteLine($"commands: {s.CommandsAccepted} accepted, {s.CommandsRejected} rejected");
Console.WriteLine($"memory: {GC.GetTotalMemory(false) / 1e6:F1} MB");
if (s.Profile is { } prof)
    Console.WriteLine("work per tick over all threads: " + string.Join(", ", prof.OrderByDescending(x => x.Value).Select(x => $"{x.Key} {x.Value / s.Ticks:F3}")));
Console.WriteLine($"state hash: {hash:X16}");

if (report)
{
    var w = sim.World;
    Console.WriteLine($"{"tag",-4} {"approval",8} {"trust",6}  by identity group                          blocs");
    foreach (var c in map.Countries)
    {
        if (!w.Politics.Has(c.Index)) continue;
        var groups = society.For(c.Index)!.Identities;
        var by = new double[Cells.MaxIdentities];
        w.Society.MeanApprovalBy(c.Index, SocietyAxis.Identity, by);
        string ids = string.Join(" ", groups.Select((g, i) => $"{g.Key} {by[i]:F2}"));
        var blocs = politics.For(c.Index)!.Blocs;
        string bl = string.Join(" ", blocs.Select((b, i) => $"{b.Key} {w.Society.MeanSupport(c.Index, i):F2}"));
        Console.WriteLine($"{c.Tag,-4} {w.Society.MeanApproval(c.Index),8:F2} {w.Society.Mean(c.Index, Opinion.Trust),6:F2}  {ids,-42} {bl}");
        var on = politics.Policies.Where(p => w.Politics.PolicyLevel(c.Index, p.Index) != p.StartLevel(c.Index))
            .Select(p => $"{p.Key} {p.StartLevel(c.Index)}->{w.Politics.PolicyLevel(c.Index, p.Index)}");
        var leader = w.Politics.LeaderOf(c.Index)!;
        Console.WriteLine($"     conviction {leader.Conviction:F2}, coalition {w.Politics.Settings(c.Index).Coalition:F2}, changed policies: {string.Join(", ", on)}");
        var seats = w.Politics.Seats(c.Index);
        if (seats.Count > 0)
            Console.WriteLine($"     seats: {string.Join(" ", blocs.Select((b, i) => $"{b.Key}{(i == w.Politics.GovernmentBloc(c.Index) ? "*" : "")} {seats[i]}"))}; " +
                $"bills on the way {w.Politics.Bills(c.Index).Count}");
        var e = w.Economy.Of(c.Index);
        var s0 = w.Economy.Start(c.Index);
        var risk = PaxMind.Core.Systems.Stability.Current(w, c.Index);
        string elites = string.Join(" ", Enum.GetValues<PaxMind.Core.Politics.EliteKind>().Where(k => w.Politics.HasElite(c.Index, k))
            .Select(k => $"{PaxMind.Core.Politics.PoliticsDefinition.EliteKey(k)} {w.Politics.ElitePower(c.Index, k):F2}/{w.Politics.EliteLoyalty(c.Index, k):F2}"));
        var tr = leader.Traits;
        Console.WriteLine($"     {leader.Rise} leader: risk {tr.Risk:F2} populism {tr.Populism:F2} patience {tr.Patience:F2} thrift {tr.Thrift:F2} paranoia {tr.Paranoia:F2} grudge {tr.Grudge:F2}; " +
            $"remembers: {string.Join("; ", w.Memory.Of(c.Index).Select(m => $"{m.Kind} {m.Subject} {m.Value:+0.00;-0.00}"))}");
        Console.WriteLine($"     protest {w.Society.MeanProtest(c.Index) * 100:F1}%, coup {risk.Coup * 100:F1}%/y, revolution {risk.Revolution * 100:F1}%/y; elites {elites}");
        Console.WriteLine($"     growth {s0.Growth:F1}->{e.Growth:F1}, inflation {s0.Inflation:F1}->{e.Inflation:F1}, unemployment {s0.Unemployment:F1}->{e.Unemployment:F1}, deficit {-s0.Balance:F1}->{e.Deficit:F1}, debt {s0.Debt:F0}->{e.Debt:F0}");
    }
    Console.WriteLine("actions: " + string.Join(", ", w.Events.All.Where(e => e.Kind == EventKind.ActionTaken)
        .GroupBy(e => $"{map.Countries[e.Country].Tag} {e.Subject}").OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} x{g.Count()}")));
    var all = Enumerable.Range(0, map.CountryCount).SelectMany(c => w.Memory.Of(c)).ToList();
    Console.WriteLine($"policy changes: {w.Events.All.Count(e => e.Kind is EventKind.PolicyEnacted or EventKind.PolicyRepealed)}, " +
        $"by experience: {w.Events.All.Count(e => e.Motive == Motive.Experience)}; memories now: {all.Count(m => m.Kind == MemoryKind.Lesson)} lessons, " +
        $"{all.Count(m => m.Kind == MemoryKind.Distrust)} grudges");
    Console.WriteLine("decisions: " + string.Join(", ", Enum.GetValues<EventKind>()
        .Select(k => (k, n: w.Events.TotalOf(k))).Where(x => x.n > 0).Select(x => $"{x.k} {x.n}")) +
        $"; by blocs: {w.Events.All.Count(e => e.Kind is EventKind.BillSubmitted && e.Subject.Count(ch => ch == ':') == 2)}" +
        $" (last {w.Events.All.Count} of {w.Events.Total} events)");
    var dip = w.Diplomacy;
    Console.WriteLine("diplomacy (treaties, sanctions, aid, vetoes):");
    foreach (var e in w.Events.All.Where(e => e.Kind is EventKind.TreatySigned or EventKind.TreatyBroken or EventKind.SanctionImposed
                 or EventKind.SanctionLifted or EventKind.AidChanged or EventKind.EuVeto).Take(60))
        Console.WriteLine($"  {map.StartDate.AddDays(e.Day):yyyy-MM-dd} {map.Countries[e.Country].Tag} {e.Kind} {e.Subject} ({e.Motive})");
    var shifts = dip.Definition.Actors.SelectMany(a => dip.Definition.Actors.Where(b => b != a).Select(b => (a, b, d: dip.Opinion(a, b) - dip.StartOpinion(a, b))))
        .OrderByDescending(x => Math.Abs(x.d)).Take(12);
    Console.WriteLine("  largest opinion shifts: " + string.Join(", ", shifts.Select(x => $"{map.Countries[x.a].Tag}>{map.Countries[x.b].Tag} {x.d:+0.00;-0.00}")));
    Console.WriteLine($"  treaties now {dip.Treaties.Count} (start {dip.Definition.Treaties.Count}); new: " + string.Join(", ",
        dip.Treaties.Where(t => t.Day >= 0).Select(t => $"{(t.Kind == PaxMind.Core.Diplomacy.TreatyKind.Trade ? "T" : "S")} {map.Countries[t.A].Tag}-{map.Countries[t.B].Tag} {map.StartDate.AddDays(t.Day):yyyy}")));
    Console.WriteLine("  statements by issuer: " + string.Join(" ", w.Events.All.Where(e => e.Kind == EventKind.Statement)
        .GroupBy(e => map.Countries[e.Country].Tag).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
    var info = w.Information;
    Console.WriteLine("addresses, promises and operations:");
    var addresses = w.Events.All.Where(e => e.Kind == EventKind.Address).ToList();
    Console.WriteLine("  addresses by topic: " + string.Join(" ", addresses.GroupBy(e => e.Subject.Split(':')[0]).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
    Console.WriteLine("  tones: " + string.Join(" ", addresses.GroupBy(e => e.Subject.Split(':')[2]).Select(g => $"{g.Key} {g.Count()}"))
        + "; channels: " + string.Join(" ", addresses.GroupBy(e => e.Subject.Split(':')[4]).Select(g => $"{g.Key} {g.Count()}"))
        + $"; with a promise {addresses.Count(e => e.Subject.Split(':').Length > 5)}");
    Console.WriteLine("  credibility: " + string.Join(" ", map.Countries.Where(c => w.Politics.Has(c.Index)).Select(c => $"{c.Tag} {info.Credibility(c.Index):0.00}")));
    foreach (var e in w.Events.All.Where(e => e.Kind is EventKind.OperationExposed or EventKind.PromiseBroken).Take(20))
        Console.WriteLine($"  {map.StartDate.AddDays(e.Day):yyyy-MM-dd} {map.Countries[e.Country].Tag} {e.Kind} {e.Subject}");
    Console.WriteLine("  operations running: " + string.Join(", ", map.Countries.SelectMany(c => info.OperationsIn(c.Index))
        .Select(o => $"{map.Countries[o.Issuer].Tag}>{map.Countries[o.Target].Tag} ({info.Definition.Channels[o.Channel].Key})")));
    Console.WriteLine("crises:");
    var crises = w.Crises;
    foreach (var k in new[] { EventKind.CrisisStarted, EventKind.CrisisEscalated, EventKind.CrisisMobilised, EventKind.CrisisConceded,
                 EventKind.CrisisBackedDown, EventKind.Clash, EventKind.GuaranteeGiven, EventKind.GuaranteeRefused, EventKind.GuaranteeBroken })
        Console.Write($"  {k} {w.Events.TotalOf(k)}");
    Console.WriteLine();
    Console.WriteLine("  resolve: " + string.Join(" ", map.Countries.Where(c => w.Diplomacy.IsActor(c.Index)).Select(c => $"{c.Tag} {crises.Resolve(c.Index):0.00}")));
    Console.WriteLine("  claims: " + string.Join(", ", crises.Claims.Select(c => crises.IsOpened(c) ? $"{map.Countries[c.Claimant].Tag}>{map.Countries[c.Against].Tag} {c.NameTr} ({c.Kind}) {crises.Status(c.Index)}" : $"{c.Key} {crises.Status(c.Index)}")));
    foreach (var c in crises.All)
        Console.WriteLine($"  open: {map.Countries[c.Challenger].Tag} > {map.Countries[c.Target].Tag} {PaxMind.Core.Conflict.Crises.DemandKey(w, c.Demand)} {c.Stage}"
            + $" guarantees {string.Join(",", c.Guarantees.Select(g => $"{map.Countries[g.Guarantor].Tag}>{map.Countries[g.Side].Tag}"))}");
    foreach (var e in w.Events.All.Where(e => e.Kind is >= EventKind.CrisisStarted and < EventKind.WarDeclared).TakeLast(40))
        Console.WriteLine($"  {map.StartDate.AddDays(e.Day):yyyy-MM-dd} {map.Countries[e.Country].Tag} {e.Kind} {e.Subject}");
    Console.WriteLine("wars:");
    foreach (var k in new[] { EventKind.WarDeclared, EventKind.OperationStarted, EventKind.WarMotionSubmitted, EventKind.WarMotionFailed, EventKind.WarJoined, EventKind.WarCallRefused, EventKind.WarLeft, EventKind.ProvinceTaken,
                 EventKind.ProvinceCeded, EventKind.PeaceOffered, EventKind.PeaceRefused, EventKind.PeaceSigned, EventKind.MediationOffered, EventKind.MediationRefused, EventKind.MediationSucceeded })
        Console.Write($"  {k} {w.Events.TotalOf(k)}");
    Console.WriteLine();
    Console.WriteLine("  exhaustion: " + string.Join(" ", map.Countries.Where(c => w.Wars.Exhaustion(c.Index) > 0.005).Select(c => $"{c.Tag} {w.Wars.Exhaustion(c.Index):0.00}")));
    foreach (var war in w.Wars.All)
        Console.WriteLine($"  open: {map.Countries[war.Attacker].Tag} > {map.Countries[war.Defender].Tag} since {map.StartDate.AddDays(war.Start):yyyy-MM-dd}"
            + $" A {string.Join(",", war.SideA.Select(x => map.Countries[x].Tag))} B {string.Join(",", war.SideB.Select(x => map.Countries[x].Tag))}"
            + $" fronts {w.Wars.Fronts(war.Id).Count} taken {w.Wars.Taken(war.Id).Count} score {PaxMind.Core.Conflict.Wars.Score(w, war, war.Attacker):0.00}");
    foreach (var e in w.Events.All.Where(e => e.Kind is >= EventKind.WarDeclared and <= EventKind.MediationSucceeded and not EventKind.ProvinceTaken).TakeLast(40))
        Console.WriteLine($"  {map.StartDate.AddDays(e.Day):yyyy-MM-dd} {map.Countries[e.Country].Tag} {e.Kind} {e.Subject}");
    if (w.Army is { } army)
    {
        Console.WriteLine("armies (units, men against the start, power against the start, kit, training, morale, arms orders):");
        foreach (var k in new[] { EventKind.ProvinceTaken, EventKind.UnitDestroyed, EventKind.UnitRaised, EventKind.UnitDisbanded, EventKind.ArmsOrdered, EventKind.ArmsDelivered, EventKind.ArmsSaleHalted })
            Console.Write($"  {k} {w.Events.TotalOf(k)}");
        Console.WriteLine();
        foreach (var c in map.Countries.Where(c => army.Has(c.Index)))
        {
            var us = army.Of(c.Index);
            Console.WriteLine($"  {c.Tag} {us.Count,3} units  men {army.Men(c.Index) / Math.Max(1, army.StartMen(c.Index)):0.00}  power {PaxMind.Core.Military.Armies.Power(army, c.Index) / Math.Max(1e-9, army.StartPower(c.Index)):0.00}"
                + (us.Count == 0 ? "" : $"  kit {us.Average(u => u.Equipment):0.00}  train {us.Average(u => u.Training):0.00}  morale {us.Average(u => u.Morale):0.00}")
                + $"  manpower {army.Men(c.Index) / Math.Max(1, PaxMind.Core.Military.Armies.Manpower(w, c.Index)):0.00}  orders {army.Orders(c.Index).Count}"
                + $"  cost {PaxMind.Core.Military.Armies.CostOf(w, c.Index):0.00}%  growth {PaxMind.Core.Military.Armies.GrowthOf(w, c.Index):+0.00;-0.00}");
        }
    }
    if (w.Buildings is { } bld)
    {
        Console.WriteLine($"buildings: started {w.Events.TotalOf(EventKind.BuildingStarted)}, opened {w.Events.TotalOf(EventKind.BuildingFinished)}; levels against the start by type:");
        Console.WriteLine("       " + string.Join(" ", bld.Definition.Types.Select(t => $"{t.Key[..Math.Min(6, t.Key.Length)],6}")) + "  spending  cost growth inflation  markup");
        foreach (var c in map.Countries.Where(c => c.Playable))
        {
            var own = map.Provinces.Where(p => w.Provinces.Owner(p.Id) == c.Index).ToList();
            Console.WriteLine($"  {c.Tag,-4} " + string.Join(" ", bld.Definition.Types.Select(t => $"{own.Sum(p => bld.Level(p.Id, t.Index) - bld.Definition.StartLevel(p.Id, t.Index)),6}"))
                + $"  {PaxMind.Core.Buildings.Construction.Spending(w, c.Index),8:0.00} {PaxMind.Core.Buildings.Construction.CostOf(w, c.Index),5:0.00} {PaxMind.Core.Buildings.Construction.GrowthOf(w, c.Index),6:+0.00;-0.00}"
                + $" {PaxMind.Core.Buildings.Construction.InflationOf(w, c.Index),9:+0.00;-0.00} {PaxMind.Core.Buildings.Construction.Markup(w, c.Index),7:0.00}");
        }
    }
    Console.WriteLine("elections and changes of power:");
    foreach (var e in w.Events.All.Where(e => e.Kind is EventKind.Election or EventKind.GovernmentChanged or EventKind.Coup or EventKind.CoupFailed or EventKind.Revolution))
    {
        var r = e.Kind == EventKind.Election ? w.Politics.LastElection(e.Country) : null;
        Console.WriteLine($"  day {e.Day,4} {map.Countries[e.Country].Tag} {e.Kind} {e.Subject}");
    }
    foreach (var c in map.Countries.Where(c => c.Playable))
        if (w.Politics.LastElection(c.Index) is { } r)
        {
            var blocs = politics.For(c.Index)!.Blocs;
            string Shares(IReadOnlyList<double> v) => string.Join(" ", blocs.Select((b, i) => $"{b.Key} {v[i]:F2}"));
            Console.WriteLine($"  last {c.Tag} day {r.Day}: votes {Shares(r.Votes)} | announced {Shares(r.Announced)} | turnout {r.Turnout:F2}");
        }
    Console.WriteLine($"events: {w.Events.Total}; first ones:");
    foreach (var e in w.Events.All.Take(25))
        Console.WriteLine($"  day {e.Day,4} {map.Countries[e.Country].Tag} {e.Kind} {e.Subject} ({e.Motive})");
}

if (verify)
{
    var (single, _) = Run(map, society, politics, economy, diplomacy, military, buildings, seed, days, 1, chaos, ai, warArg);
    bool same = single == hash;
    Console.WriteLine($"single-thread hash: {single:X16} -> {(same ? "DETERMINISTIC" : "MISMATCH")}");
    if (!same) return 1;
}
return 0;

static (ulong Hash, Simulation Sim) Run(MapDefinition map, SocietyDefinition society, PoliticsDefinition politics, EconomyDefinition economy,
    DiplomacyDefinition diplomacy, PaxMind.Core.Military.MilitaryDefinition military, PaxMind.Core.Buildings.BuildingDefinition buildings, ulong seed, int days, int threads, bool chaos, bool ai, string? war = null)
{
    var sim = new Simulation(new WorldState(map, society, politics, economy, diplomacy, seed, military, buildings), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads });
    sim.Stats.StartProfile();
    if (chaos)
        foreach (var c in map.Countries)
            if (c.Playable) sim.SetBrain(c.Index, new ChaosBrain());
    if (ai)
        foreach (var c in map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
        }
    if (war is not null)
    {
        var v = war.Split(':');
        int me = map.CountryIndex(v[0]);
        sim.SetBrain(me, null);
        sim.Commands.Submit(me, new PaxMind.Core.Commands.DebugStartWar(v[1], Enum.Parse<PaxMind.Core.Conflict.DemandKind>(v[2]), v.Length > 3 ? v[3] : "", v.Length > 4 ? int.Parse(v[4]) : -1));
        if (ai) sim.SetBrain(me, new LeaderBrain());
    }
    for (int d = 0; d < days; d++)
    {
        sim.Tick();
        if (war is not null && threads > 1 && d % 7 == 1)
        {
            var w = sim.World;
            string T(int c) => map.Countries[c].Tag;
            foreach (var x in w.Wars.All)
                Console.WriteLine($"  {w.Today:yyyy-MM-dd} {T(x.Attacker)}>{T(x.Defender)} A[{string.Join(",", x.SideA.Select(T))}] B[{string.Join(",", x.SideB.Select(T))}] "
                    + $"score {PaxMind.Core.Conflict.Wars.Score(w, x, x.Attacker):+0.00;-0.00} taken {w.Wars.Taken(x.Id).Count} ex {w.Wars.Exhaustion(x.Attacker):0.00}/{w.Wars.Exhaustion(x.Defender):0.00} "
                    + string.Join(" ", w.Wars.Fronts(x.Id).Select(f => $"{T(f.A)}-{T(f.B)}x{f.Contacts} {w.Wars.Order(x.Id, f.A, f.B).Posture.ToString()[0]}{w.Wars.Order(x.Id, f.B, f.A).Posture.ToString()[0]}"))
                    + $" sieges {w.Wars.Sieges.Count}"
                    + (x.Offer is { } o ? $" offer {T(o.From)} {PaxMind.Core.Conflict.Peace.TermsKey(w, x, o.Terms)}" : ""));
            if (w.Army is { } army)
                foreach (var x in w.Wars.All)
                    foreach (int m in x.SideA.Concat(x.SideB).Where(army.Has))
                    {
                        var us = army.Of(m);
                        Console.WriteLine($"     army {T(m)}: {us.Count(u => u.InBattle)} in battle, {us.Count(u => u.Moving)} moving, {us.Count(u => u.War != 0)} on fronts, {us.Count(u => w.Provinces.Controller(u.Location) != m)} abroad; "
                            + $"men {army.Men(m):0}/{army.StartMen(m):0}, power {PaxMind.Core.Military.Armies.Power(army, m) / Math.Max(1e-9, army.StartPower(m)):0.00}, "
                            + $"morale {(us.Count > 0 ? us.Average(u => u.Morale) : 0):0.00}, kit {(us.Count > 0 ? us.Average(u => u.Equipment) : 0):0.00}");
                    }
            if (w.Army is { } army2 && w.Wars.All.Count > 0)
            {
                var here = Enumerable.Range(0, map.CountryCount).SelectMany(c => army2.Of(c))
                    .Where(u => u.InBattle || w.Wars.Sieges.ContainsKey(u.Location)).GroupBy(u => u.Location).OrderBy(g => g.Key);
                foreach (var g in here)
                    Console.WriteLine($"     at {map.Province(g.Key).Name} ({T(w.Provinces.Controller(g.Key))}){(w.Wars.Sieges.TryGetValue(g.Key, out var sg) ? $" siege {sg:0.00}" : " battle")}: "
                        + string.Join(", ", g.GroupBy(u => u.Country).Select(x => $"{T(x.Key)} {x.Count()} (morale {x.Average(u => u.Morale):0.00})")));
            }
            foreach (var e in w.Events.All.Where(e => e.Day >= w.Day - 7 && e.Kind is >= EventKind.WarDeclared))
                Console.WriteLine($"     {e.Kind} {T(e.Country)} {e.Subject}");
        }
    }
    return (sim.World.ComputeHash(), sim);
}

static string FindMapFolder()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
    {
        string candidate = Path.Combine(dir.FullName, "game", "assets", "map");
        if (File.Exists(Path.Combine(candidate, "provinces.json"))) return candidate;
    }
    throw new DirectoryNotFoundException("game/assets/map not found; pass --map");
}
