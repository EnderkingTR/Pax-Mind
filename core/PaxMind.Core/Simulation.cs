using System.Diagnostics;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Economy;
using PaxMind.Core.Systems;

namespace PaxMind.Core;

public sealed record SimulationOptions
{
    /// <summary>Run the per-country phases on several threads. Results are identical either way.</summary>
    public bool Parallel { get; init; } = true;

    public int MaxThreads { get; init; } = Environment.ProcessorCount;

    /// <summary>Keep every applied or rejected command (for tests, replays and debugging).</summary>
    public bool KeepJournal { get; init; }

    /// <summary>Start with the game's systems (public opinion...). Tests of the pipeline itself turn it off.</summary>
    public bool StandardSystems { get; init; } = true;

    /// <summary>Blocs in the legislature submit bills of their own (§6.13). Tests that need a country left alone turn it off.</summary>
    public bool BlocBills { get; init; } = true;
}

/// <summary>
/// The simulation core. One tick is one day and runs in strict phases:
///   1. Commands (sequential): everything submitted since the last tick, in issuer then sequence order.
///   2. Systems  (parallel per country): each system that is due for that country today.
///   3. AI       (parallel per country): brains read the world and write commands to their own
///               buffer; the buffers reach the queue in country order and apply next tick.
/// Within a phase nobody writes what another thread reads, so the world itself is the
/// unchanging snapshot, and the result never depends on thread count or timing.
/// Nothing here knows about real time: the view decides how fast to call <see cref="Tick"/>.
/// </summary>
public sealed class Simulation
{
    public WorldState World { get; }
    public ulong Seed { get; }
    public CommandQueue Commands { get; } = new();
    public TickStats Stats { get; } = new();

    private readonly SimulationOptions _options;
    private readonly ParallelOptions _parallel;
    private readonly List<(ISystem System, ulong Salt)> _systems = [];
    private readonly ICountryBrain?[] _brains;
    private readonly CommandBuffer[] _buffers;
    private readonly List<CommandRecord> _journal = [];
    private readonly int[] _due;
    private readonly Action<int> _systemPhase;

    public Simulation(WorldState world, ulong seed, SimulationOptions? options = null)
    {
        World = world;
        Seed = seed;
        _options = options ?? new SimulationOptions();
        _parallel = new ParallelOptions { MaxDegreeOfParallelism = _options.Parallel ? Math.Max(1, _options.MaxThreads) : 1 };
        int n = world.Map.CountryCount;
        _brains = new ICountryBrain?[n];
        _buffers = new CommandBuffer[n];
        _due = new int[n];
        for (int c = 0; c < n; c++) _buffers[c] = new CommandBuffer();
        _systemPhase = SystemPhase;
        if (_options.StandardSystems)
        {
            AddSystem(new PublicOpinionSystem());
            AddSystem(new EconomySystem());
            AddSystem(new ElectionSystem());
            AddSystem(new StabilitySystem());
            AddSystem(new MemorySystem());
            AddSystem(new LegislatureSystem(_options.BlocBills));
            AddSystem(new DiplomacySystem());
            AddSystem(new InformationSystem());
            AddSystem(new CrisisSystem());
            AddSystem(new WarSystem());
            AddSystem(new ArmySystem());
            AddSystem(new BuildingSystem());
            AddSystem(new GenerationSystem());
            AddSystem(new SuccessionSystem());
        }
    }

    /// <summary>Applied and rejected commands, oldest first (only with <see cref="SimulationOptions.KeepJournal"/>).</summary>
    public IReadOnlyList<CommandRecord> Journal => _journal;

    /// <summary>Adds a system to the end of the pipeline.</summary>
    public void AddSystem(ISystem system)
    {
        if (_systems.Any(s => s.System.Name == system.Name))
            throw new ArgumentException($"system '{system.Name}' already added");
        _systems.Add((system, Rng.HashName(system.Name)));
    }

    /// <summary>Puts a country under AI control, or takes it away (null) for the player.</summary>
    public void SetBrain(int country, ICountryBrain? brain)
    {
        _brains[country] = brain;
        Record?.Steps.Add(new Replay.RecordStep(World.Day, Replay.RecordKind.Brain, country, brain?.GetType().Name ?? ""));
    }

    /// <summary>The class of each country's brain, "" for none (saves).</summary>
    internal IEnumerable<string> BrainNames() => _brains.Select(b => b?.GetType().Name ?? "");

    /// <summary>Sets a brain from a save: nothing new happened, so it is not recorded.</summary>
    internal void PutBrain(int country, ICountryBrain? brain) => _brains[country] = brain;

    /// <summary>The game so far, if <see cref="StartRecording"/> was called (§10.6).</summary>
    public Replay.GameRecord? Record { get; private set; }

    private bool _ticking;

    /// <summary>
    /// Keeps every brain change and every command submitted from outside a tick (the player, debug
    /// options), so the game can be played again. Call it before setting any brain.
    /// </summary>
    /// <param name="earlier">The record of a reopened game, to go on with.</param>
    public void StartRecording(Replay.GameRecord? earlier = null)
    {
        Record = earlier ?? new Replay.GameRecord { Seed = Seed };
        Commands.Watch = (issuer, command) =>
        {
            if (_ticking) return; // the AI's own commands come back by themselves in a replay
            var (type, json) = Replay.GameRecord.Encode(command);
            lock (Record) Record.Steps.Add(new Replay.RecordStep(World.Day, Replay.RecordKind.Command, issuer, type, json));
        };
    }

    /// <summary>Simulates one day.</summary>
    public void Tick()
    {
        _ticking = true;
        try { TickInner(); }
        finally { _ticking = false; }
    }

    private void TickInner()
    {
        long t0 = Stopwatch.GetTimestamp();
        ApplyCommands();
        long t1 = Stopwatch.GetTimestamp();
        World.Diplomacy.RefreshCache();
        if (_systems.Count > 0) RunPerCountry(_systemPhase);
        long td = Stopwatch.GetTimestamp();
        World.RunDeferred();
        Stats.Spent("(deferred)", td);
        World.Events.Flush();
        long t2 = Stopwatch.GetTimestamp();
        World.Diplomacy.RefreshCache();
        RunDueAi();
        CollectAiCommands();
        long t3 = Stopwatch.GetTimestamp();
        World.Day++;
        Stats.Record(t1 - t0, t2 - t1, t3 - t2);
    }

    private void ApplyCommands()
    {
        foreach (var e in Commands.Drain())
        {
            var ctx = new CommandContext(e.Issuer, World.Day, Seed, e.Sequence);
            var result = e.Command.Apply(World, ctx);
            if (result.Accepted) Stats.CommandsAccepted++;
            else Stats.CommandsRejected++;
            if (_options.KeepJournal) _journal.Add(new CommandRecord(World.Day, e.Issuer, e.Sequence, e.Command, result));
        }
    }

    private void RunPerCountry(Action<int> phase)
    {
        int n = World.Map.CountryCount;
        if (_options.Parallel) Parallel.For(0, n, _parallel, phase);
        else for (int c = 0; c < n; c++) phase(c);
    }

    private void SystemPhase(int country)
    {
        foreach (var (system, salt) in _systems)
        {
            if (!system.Schedule.IsDue(World.Day, country, salt)) continue;
            long t = Stats.Profile is null ? 0 : Stopwatch.GetTimestamp();
            system.Update(World, new SystemContext(World.Day, Seed, salt), country);
            Stats.Spent(system.Name, t);
        }
    }

    private void RunDueAi()
    {
        int count = 0;
        for (int c = 0; c < _brains.Length; c++)
        {
            var brain = _brains[c];
            if (brain is not null && brain.Schedule.IsDue(World.Day, c, 0xB4A1))
                _due[count++] = c;
        }
        if (count == 0) return;
        if (count == 1 || !_options.Parallel)
        {
            for (int i = 0; i < count; i++) AiPhase(_due[i]);
            return;
        }
        Parallel.For(0, count, _parallel, i => AiPhase(_due[i]));
    }

    private void AiPhase(int country)
    {
        _brains[country]!.Think(World, new BrainContext(country, World.Day, Seed), _buffers[country]);
    }

    private void CollectAiCommands()
    {
        for (int c = 0; c < _buffers.Length; c++)
        {
            var items = _buffers[c].Items;
            foreach (var cmd in items) Commands.Submit(c, cmd);
            items.Clear();
        }
    }
}

/// <summary>Timing of the ticks so far, for the runner and an in-game debug overlay.</summary>
public sealed class TickStats
{
    private static readonly double MsPerTick = 1000.0 / Stopwatch.Frequency;

    public long Ticks { get; private set; }
    public long CommandsAccepted { get; internal set; }
    public long CommandsRejected { get; internal set; }
    public double LastMs { get; private set; }
    public double MaxMs { get; private set; }
    public double TotalMs { get; private set; }
    public double CommandMs { get; private set; }
    public double SystemMs { get; private set; }
    public double AiMs { get; private set; }
    public double AverageMs => Ticks == 0 ? 0 : TotalMs / Ticks;

    private readonly List<double> _samples = [];

    /// <summary>Milliseconds of work by part of the tick, over all threads; null unless <see cref="StartProfile"/> was called.</summary>
    public System.Collections.Concurrent.ConcurrentDictionary<string, double>? Profile { get; private set; }

    public void StartProfile() => Profile = new();

    internal void Spent(string part, long since)
        => Profile?.AddOrUpdate(part, (Stopwatch.GetTimestamp() - since) * MsPerTick, (_, v) => v + (Stopwatch.GetTimestamp() - since) * MsPerTick);

    internal void Record(long commands, long systems, long ai)
    {
        double c = commands * MsPerTick, s = systems * MsPerTick, a = ai * MsPerTick;
        LastMs = c + s + a;
        MaxMs = Math.Max(MaxMs, LastMs);
        TotalMs += LastMs;
        CommandMs += c;
        SystemMs += s;
        AiMs += a;
        Ticks++;
        _samples.Add(LastMs);
    }

    /// <summary>Tick time below which the given share of ticks fell (0.99 = p99).</summary>
    public double Percentile(double p)
    {
        if (_samples.Count == 0) return 0;
        var sorted = _samples.ToArray();
        Array.Sort(sorted);
        return sorted[Math.Min(sorted.Length - 1, (int)(p * sorted.Length))];
    }
}
