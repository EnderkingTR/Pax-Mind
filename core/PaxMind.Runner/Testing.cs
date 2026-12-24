using System.Globalization;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Diagnostics;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;
using PaxMind.Core.Map;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Replay;
using PaxMind.Core.Goals;
using PaxMind.Core.Systems;

/// <summary>The game's data, loaded once.</summary>
sealed record GameData(MapDefinition Map, SocietyDefinition Society, PoliticsDefinition Politics, EconomyDefinition Economy,
    DiplomacyDefinition Diplomacy, PaxMind.Core.Military.MilitaryDefinition Military, PaxMind.Core.Buildings.BuildingDefinition Buildings)
{
    public WorldState NewWorld(ulong seed) => new(Map, Society, Politics, Economy, Diplomacy, seed, Military, Buildings);
}

/// <summary>Bug hunting in the headless runner (TASARIM.md §10.6): replays of bug reports, and fuzzing with the audit.</summary>
static class Testing
{
    /// <summary>
    /// Plays a bug report again (record.json in <paramref name="dir"/>), checks the state hash on
    /// the day it was saved, lists the player's refused commands and what the audit finds, then
    /// lets the game run on for <paramref name="after"/> days under the AI.
    /// </summary>
    public static int Replay(GameData data, string dir, int after, int threads)
    {
        string file = Directory.Exists(dir) ? Path.Combine(dir, "record.json") : dir;
        var record = GameRecord.FromJson(File.ReadAllText(file));
        var map = data.Map;
        Console.WriteLine($"replay {file}: seed {record.Seed}, player {record.Player}, {record.EndDay} days, {record.Steps.Count} steps");
        if (record.Note != "") Console.WriteLine($"note: {record.Note}");
        var sim = new Simulation(data.NewWorld(record.Seed), record.Seed,
            new SimulationOptions { Parallel = threads > 1, MaxThreads = threads, KeepJournal = true });
        var audit = new Audit();
        ulong hash = Replayer.Run(sim, record, s => audit.Day(s.World));
        bool same = hash.ToString("X16") == record.EndHash;
        Console.WriteLine($"hash on day {record.EndDay}: {hash:X16}, saved {record.EndHash} -> {(same ? "SAME" : "DIFFERENT (the replay is not exact; findings may not match the game)")}");

        int player = record.Player == "" ? -1 : map.CountryIndex(record.Player);
        var refused = sim.Journal.Where(r => r.Issuer == player && !r.Result.Accepted).ToList();
        Console.WriteLine($"player's commands: {sim.Journal.Count(r => r.Issuer == player)}, refused {refused.Count}");
        foreach (var r in refused.TakeLast(30))
            Console.WriteLine($"  day {r.Day,4} {r.Command.GetType().Name}: {r.Result.Reason}  {GameRecord.Encode(r.Command).Json.ReplaceLineEndings(" ")}");

        if (after > 0)
        {
            Console.WriteLine($"running on {after} days");
            for (int d = 0; d < after; d++)
            {
                sim.Tick();
                audit.Day(sim.World);
            }
        }
        Print(audit.Findings.Select(f => (f, "")), map);
        return audit.Findings.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// Plays <paramref name="seeds"/> games of <paramref name="days"/> days with AI leaders, where
    /// the given countries (or a few drawn per seed) are run by the careless <see cref="FuzzPlayer"/>,
    /// and reports every rule the audit finds broken, with the seed to reproduce it.
    /// </summary>
    public static int Fuzz(GameData data, string who, int seeds, ulong firstSeed, int days, int threads, bool trace = false, bool balance = false)
    {
        var bal = new Balance();
        int warsStarted = 0;
        var map = data.Map;
        var all = new List<(Finding F, string Where)>();
        var refused = new Dictionary<string, int>();
        int sent = 0;
        var playable = map.Countries.Where(c => c.Playable).Select(c => c.Index).ToList();
        for (ulong seed = firstSeed; seed < firstSeed + (ulong)seeds; seed++)
        {
            var sim = new Simulation(data.NewWorld(seed), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads, KeepJournal = true });
            foreach (var c in map.Countries)
            {
                if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
                if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
            }
            List<int> fuzzed;
            if (who == "all") fuzzed = playable;
            else if (int.TryParse(who, NumberStyles.Integer, CultureInfo.InvariantCulture, out int k))
            {
                var rng = Rng.For(seed, 0, 0, 0xF022);
                fuzzed = playable.OrderBy(_ => rng.NextU64()).Take(k).Order().ToList();
            }
            else fuzzed = who.Split(',').Select(map.CountryIndex).ToList();
            foreach (int c in fuzzed) sim.SetBrain(c, new FuzzPlayer(moveUnits: !balance));
            bal.NewGame();
            var audit = new Audit();
            string tags = string.Join(",", fuzzed.Select(c => map.Countries[c].Tag));
            void Tally()
            {
                foreach (var r in sim.Journal)
                {
                    if (!fuzzed.Contains(r.Issuer)) continue;
                    sent++;
                    if (r.Result.Accepted) continue;
                    string key = $"{r.Command.GetType().Name}: {r.Result.Reason}";
                    refused[key] = refused.GetValueOrDefault(key) + 1;
                }
            }
            try
            {
                for (int d = 0; d < days; d++)
                {
                    sim.Tick();
                    audit.Day(sim.World);
                    if (balance) bal.Day(sim.World);
                }
            }
            catch (Exception e)
            {
                var inner = e is AggregateException a ? a.Flatten().InnerExceptions[0] : e;
                string at = inner.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "";
                var bad = sim.World.Army is { } ar
                    ? string.Join(", ", map.Countries.SelectMany(c => ar.Of(c.Index))
                        .Where(u => u.Location <= 0 || u.Location > map.PlaceCount || (!map.IsSea(u.Location) && sim.World.Provinces.Controller(u.Location) < 0))
                        .Select(u => $"{map.Countries[u.Country].Tag} unit {u.Id} at {u.Location} (raised day {u.Raised}, path {string.Join(",", u.Path)})"))
                    : "";
                audit.Findings.Add(new Finding("crash", sim.World.Day, $"{inner.GetType().Name}: {inner.Message} {at}{(bad == "" ? "" : $"; units in bad places: {bad}")}"));
            }
            var w = sim.World;
            Console.WriteLine($"seed {seed}: fuzz {tags}; wars {w.Events.TotalOf(EventKind.WarDeclared)}+{w.Events.TotalOf(EventKind.OperationStarted)} ops, "
                + $"provinces taken {w.Events.TotalOf(EventKind.ProvinceTaken)}, peace {w.Events.TotalOf(EventKind.PeaceSigned)}, "
                + $"units destroyed {w.Events.TotalOf(EventKind.UnitDestroyed)}; findings {audit.Findings.Count}");
            Tally();
            warsStarted += (int)(w.Events.TotalOf(EventKind.WarDeclared) + w.Events.TotalOf(EventKind.OperationStarted));
            all.AddRange(audit.Findings.Select(f => (f, $"--fuzz {tags} --seed {seed} --days {f.Day + 1}")));
            if (trace)
                foreach (var e in w.Events.All.Where(e => e.Kind is >= EventKind.WarDeclared and <= EventKind.MediationSucceeded || e.Kind == EventKind.UnitDestroyed))
                    Console.WriteLine($"  {map.StartDate.AddDays(e.Day):yyyy-MM-dd} {map.Countries[e.Country].Tag} {e.Kind} {e.Subject}");
        }
        // what the careless player was refused, and why: a common odd reason is worth a look
        Console.WriteLine($"random player: {sent} commands, refused {refused.Values.Sum()}; most common reasons:");
        foreach (var (k, n) in refused.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Take(25))
            Console.WriteLine($"  {n,6}  {k}");
        if (balance)
        {
            Console.WriteLine("balance:");
            foreach (var line in bal.Report(warsStarted)) Console.WriteLine("  " + line);
        }
        Print(all, map);
        return all.Count == 0 ? 0 : 1;
    }

    /// <summary>
    /// What holds approval and trust where they are (§6.7): an AI game, measured once a year over
    /// every country, with the share of each cause. The means should not wander off.
    /// </summary>
    public static int ApprovalLab(GameData data, ulong seed, int days, int threads)
    {
        var sim = new Simulation(data.NewWorld(seed), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads });
        foreach (var c in data.Map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
        }
        var w = sim.World;
        var who = data.Map.Countries.Where(c => w.Politics.Has(c.Index) && w.Society.Has(c.Index)).Select(c => c.Index).ToList();
        Dictionary<string, double> Causes(Stat stat)
        {
            var sums = new Dictionary<string, double>();
            foreach (int c in who)
                foreach (var r in PublicOpinion.Reasons(w, c, stat, CellSelector.All))
                    sums[r.Source] = sums.GetValueOrDefault(r.Source) + r.Effect / who.Count;
            return sums;
        }
        string Group(string source) => source.Split(':', '-')[0];
        for (int d = 0; d <= days; d++)
        {
            if (d % 365 == 0)
            {
                var a = who.Select(c => w.Society.MeanApproval(c)).Order().ToList();
                Console.WriteLine($"year {d / 365}: approval mean {a.Average():0.000} (tenth {a[a.Count / 10]:0.00}, median {a[a.Count / 2]:0.00}, ninth tenth {a[a.Count * 9 / 10]:0.00}), "
                    + $"trust {who.Average(c => w.Society.Mean(c, Opinion.Trust)):0.000}, elections {w.Events.TotalOf(EventKind.Election)}, changed hands {w.Events.TotalOf(EventKind.GovernmentChanged)}");
                foreach (var stat in new[] { Stat.Approval, Stat.Trust })
                {
                    var by = Causes(stat);
                    Console.WriteLine($"  {stat,-8} by kind: " + string.Join("  ", by.GroupBy(x => Group(x.Key)).Select(g => (g.Key, V: g.Sum(x => x.Value)))
                        .Where(x => Math.Abs(x.V) >= 0.001).OrderByDescending(x => Math.Abs(x.V)).Select(x => $"{x.Key} {x.V * 100:+0.0;-0.0}")));
                    Console.WriteLine($"  {"",-8} largest: " + string.Join("  ", by.OrderByDescending(x => Math.Abs(x.Value)).Take(14)
                        .Where(x => Math.Abs(x.Value) >= 0.001).Select(x => $"{x.Key} {x.Value * 100:+0.0;-0.0}")));
                }
            }
            if (d < days) sim.Tick();
        }
        return 0;
    }

    /// <summary>
    /// How hard the national goals are (§5.3): an AI game in which every country is given every goal
    /// that suits it, although no leader knows of them. Prints how many reach each after 10 and 25
    /// years, and how what it measures moved. A player who aims for a goal should do better than this.
    /// </summary>
    public static int GoalLab(GameData data, string goalFile, ulong seed, int days, int threads)
    {
        var sim = new Simulation(data.NewWorld(seed), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads });
        foreach (var c in data.Map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
        }
        var w = sim.World;
        var defs = GoalDefinition.Load(goalFile);
        var past = Chronicle.Begin(w);
        var who = data.Map.Countries.Where(c => National.Counts(w, c.Index)).Select(c => c.Index).ToList();
        var terms = new[] { 10, 25 }.ToDictionary(y => y, y => who.ToDictionary(c => c, c => National.Offer(w, defs, c, y)));
        Console.WriteLine($"goals offered to a country: {terms[10].Values.Average(l => l.Count):0.0}, fewest {terms[10].Values.Min(l => l.Count)}; among its first three: "
            + string.Join(", ", terms[10].Values.SelectMany(l => l.Take(National.Chosen)).GroupBy(x => x.Def.Key).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} {g.Count()}")));
        foreach (string tag in new[] { "TUR", "USA", "UKR", "GRC", "CHN", "LUX", "NER" })
            Console.WriteLine($"  {tag}: " + string.Join("; ", terms[10][data.Map.CountryIndex(tag)].Take(6).Select(x => string.Create(CultureInfo.InvariantCulture,
                $"{x.Def.Key} {x.Suit:0.00} {x.Goal.Start:0.###}->{x.Goal.Target:0.###}{(x.Goal.About < 0 ? "" : x.Def.Kind == GoalKind.Land ? " " + w.Crises.Claim(x.Goal.About).Key : " " + data.Map.Countries[x.Goal.About].Tag)}"))));
        for (int d = 1; d <= days; d++)
        {
            sim.Tick();
            if (d % 7 == 0) past.Note(w);
            if (d % 365 != 0 || !terms.TryGetValue(d / 365, out var set)) continue;
            Console.WriteLine($"after {d / 365} years:   set   met partly  way to the target (tenth, median, ninth tenth), beyond it too");
            foreach (var def in defs.Goals)
            {
                var got = who.SelectMany(c => set[c].Where(x => x.Def == def).Select(x => (x.Goal, P: National.Of(w, past, def, x.Goal, c, rank: false)))).ToList();
                if (got.Count == 0) continue;
                var way = got.Select(x => x.Goal.Target == x.Goal.Start ? x.P.Value : (x.P.Value - x.Goal.Start) / (x.Goal.Target - x.Goal.Start)).Order().ToList();
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {def.Key,-18} {got.Count,5} {100.0 * got.Count(x => x.P.Grade == Grade.Met) / got.Count,4:0}% {100.0 * got.Count(x => x.P.Grade == Grade.Partly) / got.Count,5:0}%  {way[way.Count / 10]:0.00} {way[way.Count / 2]:0.00} {way[way.Count * 9 / 10]:0.00}"));
            }
        }
        return 0;
    }

    /// <summary>
    /// What leaders everywhere think of moving a policy one step, on the start date: how many would do
    /// it if it were on the agenda, and the average reasons in approval points (all policies: "all").
    /// </summary>
    public static int WeighLab(GameData data, ulong seed, string keys)
    {
        var w = data.NewWorld(seed);
        var who = data.Map.Countries.Where(c => w.Politics.Has(c.Index) && w.Society.Has(c.Index)).Select(c => c.Index).ToList();
        var list = keys.Split(',');
        foreach (var p in w.Politics.Definition.Policies.Where(p => keys == "all" || list.Contains(p.Key)))
        {
            foreach (int step in (int[])[-1, 1])
            {
                var o = who.Where(c => w.Politics.PolicyLevel(c, p.Index) + step is >= 0 and var to && to < p.Levels.Count)
                    .Select(c => (C: c, O: LeaderBrain.Weigh(w, c, 0, [(p, w.Politics.PolicyLevel(c, p.Index) + step)], actions: false)[0])).ToList();
                if (o.Count == 0) continue;
                int yes = o.Count(x => x.O.Utility > LeaderBrain.ThresholdFor(w.Politics.LeaderOf(x.C)!));
                double Mean(Func<LeaderBrain.Option, double> f) => 100 * o.Average(x => f(x.O));
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{p.Key,-28}{(step > 0 ? "up  " : "down")} {100 * yes / o.Count,3}% of {o.Count,3} | public {Mean(x => x.Support):+0.00;-0.00} budget {Mean(x => x.Budget):+0.00;-0.00} power {Mean(x => x.Power):+0.00;-0.00} all {Mean(x => x.Utility):+0.00;-0.00}"));
            }
        }
        return 0;
    }

    /// <summary>The economy of a few countries in an AI game, once a year, cause by cause (§6.9).</summary>
    public static int EconomyLab(GameData data, ulong seed, string tags, int days, int threads)
    {
        var sim = new Simulation(data.NewWorld(seed), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads });
        foreach (var c in data.Map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
        }
        var w = sim.World;
        var who = tags.Split(',').Select(t => data.Map.TryGetCountry(t, out var c) ? c.Index : throw new ArgumentException($"no country {t}")).ToList();
        for (int d = 0; d <= days; d++)
        {
            if (d % 365 == 0)
                foreach (int c in who)
                {
                    var e = w.Economy.Of(c);
                    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{d / 365,3} {data.Map.Countries[c].Tag} GDP x{e.Gdp / w.Economy.Start(c).Gdp:0.00} growth {e.Growth:0.0} inflation {e.Inflation:0.0} (settled {e.Settled:+0.0;-0.0}, steady {EconomyModel.LastingOf(w, c).Steady:+0.0;-0.0}) unemployed {e.Unemployment:0.0} (settled {e.Idle:+0.0;-0.0}, jobs {EconomyModel.LastingOf(w, c).Jobs:+0.00;-0.00}) deficit {e.Deficit:0.0} debt {e.Debt:0} approval {w.Society.MeanApproval(c):0.00} | ")
                        + string.Join(" ", EconomyModel.Causes(w, c).Where(x => Math.Abs(x.Cost) >= 0.3 || Math.Abs(x.Growth) >= 0.2)
                            .Select(x => string.Create(CultureInfo.InvariantCulture, $"{x.Key} {x.Cost:0.0}/{x.Growth:0.0}"))));
                }
            if (d < days) sim.Tick();
        }
        return 0;
    }

    /// <summary>
    /// A very long AI game (§10.6): every ten years, how far each system has drifted from 2027, what
    /// happened in those years, and what the audit finds. Nothing should run away, freeze or slow down.
    /// </summary>
    public static int CenturyLab(GameData data, ulong seed, int years, int threads)
    {
        var sim = new Simulation(data.NewWorld(seed), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads });
        foreach (var c in data.Map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
        }
        var w = sim.World;
        var audit = new Audit();
        var who = data.Map.Countries.Where(c => w.Politics.Has(c.Index) && w.Society.Has(c.Index)).Select(c => c.Index).ToList();
        string Tag(int c) => data.Map.Countries[c].Tag;
        var before = new long[Enum.GetValues<EventKind>().Length];
        var changed = new int[data.Map.CountryCount];
        var last = who.ToDictionary(c => c, c => w.Politics.LeaderOf(c));
        var views0 = who.SelectMany(c => Enum.GetValues<Opinion>().Select(a => (c, a))).ToDictionary(x => x, x => w.Society.Mean(x.c, x.a));
        double gdp0 = who.Sum(c => w.Economy.Of(c).Gdp);
        double Rank(List<double> sorted, double share) => sorted[(int)Math.Min(sorted.Count - 1, sorted.Count * share)];
        // tenth, median, ninth tenth, and the two extremes by name
        string Spread(Func<int, double> of, string format = "0.00")
        {
            var by = who.Where(c => w.Contacts.Owned(c).Any()).Select(c => (Country: c, V: of(c))).OrderBy(x => x.V).ToList();
            var v = by.Select(x => x.V).ToList();
            string F(double x) => x.ToString(format, CultureInfo.InvariantCulture);
            return $"{F(Rank(v, 0.1))} / {F(Rank(v, 0.5))} / {F(Rank(v, 0.9))}  (least {Tag(by[0].Country)} {F(v[0])}, most {Tag(by[^1].Country)} {F(v[^1])})";
        }
        var crises = new CrisisCount(w);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double took = 0;
        for (int d = 0; d <= years * 365; d++)
        {
            if (d % 3650 == 0)
            {
                Console.WriteLine($"== {data.Map.StartDate.AddDays(d):yyyy}, {d / 365} years; {(d == 0 ? 0 : (clock.Elapsed.TotalSeconds - took) / 10):0.00} s a year, {GC.GetTotalMemory(true) / 1e6:0} MB");
                took = clock.Elapsed.TotalSeconds;
                Console.WriteLine($"  approval     {Spread(c => w.Society.MeanApproval(c))}");
                Console.WriteLine($"  trust        {Spread(c => w.Society.Mean(c, Opinion.Trust))}");
                Console.WriteLine($"  protest      {Spread(c => w.Society.MeanProtest(c), "0.000")}");
                Console.WriteLine($"  growth %     {Spread(c => w.Economy.Of(c).Growth)}");
                Console.WriteLine($"  inflation %  {Spread(c => w.Economy.Of(c).Inflation, "0.0")}");
                var steady = who.ToDictionary(c => c, c => EconomyModel.LastingOf(w, c).Steady);
                Console.WriteLine($"  settled, pts {Spread(c => w.Economy.Of(c).Settled, "0.0")}; steadier policies in {steady.Values.Count(v => v > 0)} countries, looser in {steady.Values.Count(v => v < 0)}: {string.Join(" ", steady.Where(x => x.Value != 0).OrderBy(x => x.Value).Take(80).Select(x => (x.Value < 0 ? "-" : "") + Tag(x.Key)))}");
                Console.WriteLine($"  unemployed % {Spread(c => w.Economy.Of(c).Unemployment, "0.0")}");
                var jobs = who.ToDictionary(c => c, c => EconomyModel.LastingOf(w, c).Jobs);
                Console.WriteLine($"  settled jobless, pts {Spread(c => w.Economy.Of(c).Idle, "0.0")}; policies easier on jobs in {jobs.Values.Count(v => v > 0.01)} countries, harder in {jobs.Values.Count(v => v < -0.01)}, mean {jobs.Values.Average():+0.00;-0.00}");
                // a policy nearly every country moves the same way is too good (or too bad) a deal
                var shifted = w.Politics.Definition.Policies.Select(p => (p.Key,
                    Up: 100 * who.Count(c => w.Politics.PolicyLevel(c, p.Index) > p.StartLevel(c)) / who.Count,
                    Down: 100 * who.Count(c => w.Politics.PolicyLevel(c, p.Index) < p.StartLevel(c)) / who.Count));
                Console.WriteLine($"  policies raised/lowered, % of countries: {string.Join(", ", shifted.Where(m => Math.Max(m.Up, m.Down) >= 20).OrderByDescending(m => Math.Max(m.Up, m.Down)).Select(m => $"{m.Key} {m.Up}/{m.Down}"))}");
                Console.WriteLine($"  debt %       {Spread(c => w.Economy.Of(c).Debt, "0")}");
                Console.WriteLine($"  GDP x 2027   {Spread(c => w.Economy.Of(c).Gdp / w.Economy.Start(c).Gdp, "0.0")}");
                Console.WriteLine($"  army x 2027  {Spread(c => w.Army is { } a && a.StartMen(c) > 0 ? a.Men(c) / a.StartMen(c) : 1)}");
                Console.WriteLine($"  people x 2027 {Spread(c => w.Society.Population(c) / w.Society.Definition.For(c)!.Population, "0.000")}");
                foreach (var a in (Opinion[])[Opinion.Economy, Opinion.Values, Opinion.Authority])
                    Console.WriteLine($"  {a,-12} {Spread(c => w.Society.Mean(c, a))}; moved {Spread(c => Math.Abs(w.Society.Mean(c, a) - views0[(c, a)]))}");
                Console.WriteLine($"  schooled     {Spread(c => w.Society.Share(c, SocietyAxis.Education, 2))}");
                double opinion = who.Average(a => who.Where(b => b != a).Average(b => w.Diplomacy.Opinion(a, b)));
                double trust = who.Average(a => who.Where(b => b != a).Average(b => w.Diplomacy.Trust(a, b)));
                var views = who.SelectMany(a => LeaderBrain.Relevant(w, a).Select(b => w.Diplomacy.Opinion(a, b))).ToList();
                Console.WriteLine($"  between those who matter to each other: {views.Count} views, warm (over 0.2) {views.Count(v => v > 0.2) / (double)views.Count:0.00}, cold (under -0.3) {views.Count(v => v < -0.3) / (double)views.Count:0.00}, "
                    + $"spread {Math.Sqrt(views.Average(v => v * v) - Math.Pow(views.Average(), 2)):0.000}");
                var held = who.SelectMany(a => LeaderBrain.Relevant(w, a).Select(b => (a, b))).ToHashSet();
                Console.WriteLine($"  leaders apart: {held.Where(p => w.Politics.Has(p.b)).Average(p => { var (x, y) = (w.Politics.LeaderOf(p.a)!.Ideology, w.Politics.LeaderOf(p.b)!.Ideology); return Math.Sqrt(Enumerable.Range(0, 3).Sum(k => (x[k] - y[k]) * (x[k] - y[k]))); }):0.00}");
                Console.WriteLine($"  opinion held by: start {held.Average(p => Math.Abs(w.Diplomacy.StartOpinion(p.a, p.b))):0.000}; "
                    + string.Join(", ", who.SelectMany(a => w.Diplomacy.ModifiersOf(a).Where(m => m.Stat == PaxMind.Core.Diplomacy.RelationStat.Opinion && held.Contains((a, m.Target)))
                        .Select(m => (Kind: m.Source.Split(':')[0], V: m.Value * m.Strength(d), Old: d - m.StartDay > 3650))).GroupBy(x => x.Kind)
                        .OrderByDescending(g => g.Sum(x => Math.Abs(x.V))).Take(9).Select(g => $"{g.Key} {g.Sum(x => x.V) / held.Count:+0.000;-0.000} ({g.Count()}, old {g.Count(x => x.Old)})")));
                int sanctions = who.Sum(a => who.Count(b => b != a && w.Diplomacy.Sanctions(a, b)));
                int moved = Enumerable.Range(1, data.Map.ProvinceCount).Count(p => w.Provinces.Owner(p) != data.Map.Province(p).StartOwner);
                var gone = who.Where(c => !w.Contacts.Owned(c).Any()).Select(Tag).ToList();
                int levels = w.Buildings is { } b2 ? Enumerable.Range(1, data.Map.ProvinceCount).Sum(p => b2.Definition.Types.Sum(t => b2.Level(p, t.Index))) : 0;
                Console.WriteLine($"  world: GDP x{who.Sum(c => w.Economy.Of(c).Gdp) / gdp0:0.0}; opinion {opinion:0.000}, trust {trust:0.000}; "
                    + $"{w.Diplomacy.Treaties.Count} treaties, {sanctions} sanctions, {w.Crises.ActiveClaims.Count()} claims, {w.Wars.All.Count} wars; "
                    + $"{moved} provinces moved; gone: {(gone.Count == 0 ? "-" : string.Join(" ", gone))}; {levels} building levels; "
                    + $"modifiers {who.Sum(c => w.Modifiers.Of(c).Count)}, relation {who.Sum(c => w.Diplomacy.ModifiersOf(c).Count)}");
                Console.WriteLine($"  leaders: {who.Count(c => changed[c] == 0)} of {who.Count} countries never changed theirs, oldest {who.Max(c => w.Politics.LeaderOf(c) is { } l ? l.AgeAtStart + d / 365 : 0)} years");
                Console.WriteLine("  events: " + string.Join(", ", Enum.GetValues<EventKind>().Select(k => (k, N: w.Events.TotalOf(k) - before[(int)k])).Where(x => x.N > 0).Select(x => $"{x.k} {x.N}")));
                foreach (var k in Enum.GetValues<EventKind>()) before[(int)k] = w.Events.TotalOf(k);
                crises.Report();
                Console.WriteLine($"  audit: {audit.Findings.Count} ({string.Join(", ", audit.Findings.GroupBy(f => f.Code).Select(g => $"{g.Key} {g.Count()}, first day {g.First().Day} {g.First().Detail}"))})");
                Console.Out.Flush();
            }
            if (d == years * 365) break;
            try
            {
                sim.Tick();
                crises.Day();
                audit.Day(w);
            }
            catch (Exception e)
            {
                Console.WriteLine($"CRASH on day {d} (year {d / 365}): {e}");
                return 1;
            }
            foreach (int c in who)
                if (!ReferenceEquals(w.Politics.LeaderOf(c)?.Name, last[c]?.Name))
                {
                    last[c] = w.Politics.LeaderOf(c);
                    changed[c]++;
                }
        }
        return 0;
    }

    /// <summary>
    /// Plays each game twice with the same careless players: once straight through, once saved and
    /// opened again every few weeks. The two must stay the same to the last bit (§10.7).
    /// </summary>
    public static int SaveLab(GameData data, int seeds, ulong firstSeed, int days, int threads)
    {
        int apart = 0;
        double wrote = 0, opened = 0;
        long bytes = 0;
        int count = 0;
        for (ulong seed = firstSeed; seed < firstSeed + (ulong)seeds; seed++)
        {
            Simulation New() => new(data.NewWorld(seed), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads });
            var straight = New();
            var saved = New();
            foreach (var sim in new[] { straight, saved })
            {
                var rng = Rng.For(seed, 0, 0, 0xF022);
                sim.StartRecording();
                foreach (var c in data.Map.Countries)
                {
                    if (c.Playable) sim.SetBrain(c.Index, rng.NextU64() % 4 == 0 ? new FuzzPlayer() : new LeaderBrain());
                    if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
                }
            }
            bool same = true;
            for (int d = 0; d < days && same; d++)
            {
                if (d % 37 == 0)
                {
                    var file = new MemoryStream();
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    PaxMind.Core.Saves.SaveGame.Write(file, saved, new(0, 0, "", 0, "", "", "", false, ""));
                    wrote += clock.Elapsed.TotalMilliseconds;
                    bytes = Math.Max(bytes, file.Length);
                    count++;
                    file.Position = 0;
                    var fresh = New();
                    clock.Restart();
                    PaxMind.Core.Saves.SaveGame.Read(file, fresh);
                    opened += clock.Elapsed.TotalMilliseconds;
                    saved = fresh;
                }
                straight.Tick();
                saved.Tick();
                same = straight.World.ComputeHash() == saved.World.ComputeHash();
                if (!same) Console.WriteLine($"seed {seed}: apart on day {d}");
            }
            if (!same) apart++;
            else Console.WriteLine($"seed {seed}: the same for {days} days");
        }
        Console.WriteLine($"{count} saves: write {wrote / count:0.0} ms, open {opened / count:0.0} ms (a new world not counted), largest {bytes / 1024} KB; games apart: {apart}");
        return apart == 0 ? 0 : 1;
    }

    /// <summary>
    /// The war lab: in each game two neighbours with armies go to war on the first day, both run by
    /// AI leaders, and the fighting is measured (battles, wear, sieges, provinces, length).
    /// </summary>
    public static int WarLab(GameData data, int seeds, ulong firstSeed, int days, int threads, string? kind = null)
    {
        var map = data.Map;
        var bal = new Balance();
        var pairs = new List<(int A, int B, string Key)>();
        {
            var w0 = data.NewWorld(1);
            foreach (var a in map.Countries.Where(c => c.Playable && PaxMind.Core.Military.Armies.Has(w0, c.Index)))
                foreach (var b in map.Countries.Where(c => c.Index > a.Index && c.Playable && PaxMind.Core.Military.Armies.Has(w0, c.Index)))
                {
                    if (!w0.Contacts.Near(a.Index, b.Index) && kind != "far") continue;
                    // land: they share a border; sea: they only share a sea; far: neither
                    bool land = w0.Contacts.ByLand(a.Index, b.Index);
                    if (kind == "far" ? w0.Contacts.Near(a.Index, b.Index) : kind is not null && land != (kind == "land")) continue;
                    var d = FuzzPlayer.Demands(w0, a.Index, b.Index).FirstOrDefault(x => x.Kind == PaxMind.Core.Conflict.DemandKind.Policy);
                    if (d is not null || FuzzPlayer.Demands(w0, a.Index, b.Index).Count > 0)
                        pairs.Add((a.Index, b.Index, ""));
                }
        }
        int started = 0; // with the wars the AI leaders start on their own
        int offered = 0, mediated = 0;
        int wars = 0, taken = 0, ceded = 0, white = 0, won = 0;
        for (ulong seed = firstSeed; seed < firstSeed + (ulong)seeds; seed++)
        {
            var sim = new Simulation(data.NewWorld(seed), seed, new SimulationOptions { Parallel = threads > 1, MaxThreads = threads });
            foreach (var c in map.Countries)
            {
                if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
                if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
            }
            bal.NewGame();
            var rng = Rng.For(seed, 0, 0, 0x1AB);
            var (a, b, _) = pairs[rng.Next(pairs.Count)];
            if (rng.Chance(0.5f)) (a, b) = (b, a);
            var demand = FuzzPlayer.Demands(sim.World, a, b).First();
            var m = PaxMind.Core.Commands.MakeDemand.From(sim.World, b, demand);
            sim.Commands.Submit(a, new PaxMind.Core.Commands.DebugStartWar(m.Target, m.Kind, m.Key, m.Level));
            for (int d = 0; d < days; d++)
            {
                sim.Tick();
                bal.Day(sim.World);
            }
            var w = sim.World;
            wars++;
            started += (int)(w.Events.TotalOf(EventKind.WarDeclared) + w.Events.TotalOf(EventKind.OperationStarted));
            offered += (int)w.Events.TotalOf(EventKind.MediationOffered);
            mediated += (int)w.Events.TotalOf(EventKind.MediationSucceeded);
            string by = string.Join(",", w.Events.All.Where(e => e.Kind == EventKind.MediationOffered && e.Subject.StartsWith(map.Countries[a].Tag + ":" + map.Countries[b].Tag)).Select(e => map.Countries[e.Country].Tag + "@" + e.Day));
            int t = w.Events.All.Count(e => e.Kind == EventKind.ProvinceTaken && (e.Country == a || e.Country == b));
            int c2 = w.Events.All.Count(e => e.Kind == EventKind.ProvinceCeded && (e.Country == a || e.Country == b));
            taken += t;
            ceded += c2;
            // this war's peace: signed by its attacker against its defender
            string bt = map.Countries[b].Tag;
            var peace = w.Events.All.FirstOrDefault(e => e.Kind == EventKind.PeaceSigned && e.Country == a && e.Subject.StartsWith(bt + ":"));
            if (peace is not null && peace.Subject.EndsWith(":white")) white++;
            else if (peace is not null) won++;
            Console.WriteLine($"seed {seed}: {map.Countries[a].Tag} > {map.Countries[b].Tag} ({PaxMind.Core.Conflict.Crises.DemandKey(w, demand)}): "
                + $"provinces taken {t}, ceded {c2}, {(peace is null ? "still at war" : $"peace on day {peace.Day}: {peace.Subject}")}{(by == "" ? "" : $"; mediation {by}")}");
        }
        Console.WriteLine($"war lab: {wars} wars, {taken} provinces taken, {ceded} ceded; peace with a winner {won}, white {white}, unfinished {wars - won - white}");
        Console.WriteLine($"mediation: {offered} offers, {mediated} led to peace");
        Console.WriteLine("balance:");
        foreach (var line in bal.Report(started)) Console.WriteLine("  " + line);
        return 0;
    }

    private static void Print(IEnumerable<(Finding F, string Where)> findings, MapDefinition map)
    {
        var list = findings.ToList();
        if (list.Count == 0)
        {
            Console.WriteLine("audit: nothing found");
            return;
        }
        Console.WriteLine($"audit: {list.Count} findings");
        foreach (var g in list.GroupBy(x => x.F.Code).OrderByDescending(g => g.Count()))
        {
            Console.WriteLine($"  {g.Key}: {g.Count()}");
            foreach (var (f, where) in g.Take(4))
                Console.WriteLine($"    {map.StartDate.AddDays(f.Day):yyyy-MM-dd} (day {f.Day}) {f.Detail}{(where == "" ? "" : $"   [{where}]")}");
        }
    }
}
