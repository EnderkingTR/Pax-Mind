using System.Diagnostics;

namespace PaxMind.PerfSpike;

/// <summary>
/// One day = one tick. Each tick runs in strict phases:
///   1. Apply   (sequential): yesterday's commands, in issuer then sequence order.
///   2. Local   (parallel):   country-local systems that are due today.
///   3. Relations (parallel): relation rows; reads other countries, writes only its own rows.
///   4. AI      (parallel):   read-only on the world; each country writes its own command buffer.
/// No phase writes what another thread in the same phase reads, so the world itself acts as
/// the immutable snapshot and results do not depend on thread count or timing.
/// </summary>
public sealed class Simulation
{
    public readonly World W;
    private readonly ulong _seed;
    private readonly bool _stagger;
    private readonly bool _parallel;
    private readonly int _horizon;
    private readonly List<Command>[] _buffers;
    private readonly ParallelOptions _opts;
    private readonly Action<int> _local, _relations, _ai;

    // timing (Stopwatch ticks)
    public long ApplyTime, LocalTime, RelationTime, AiTime;
    public long CommandsApplied, Thinks;
    public readonly long[] CommandsByType = new long[Enum.GetValues<CommandType>().Length];

    public Simulation(World world, ulong seed, bool stagger, bool parallel, int horizonMonths)
    {
        W = world;
        _seed = seed;
        _stagger = stagger;
        _parallel = parallel;
        _horizon = horizonMonths;
        _buffers = new List<Command>[world.CountryCount];
        for (int c = 0; c < _buffers.Length; c++) _buffers[c] = new List<Command>(32);
        _opts = new ParallelOptions { MaxDegreeOfParallelism = parallel ? Environment.ProcessorCount : 1 };
        _local = LocalPhase;
        _relations = RelationPhase;
        _ai = AiPhase;
    }

    /// <summary>
    /// Is a system with this period due for country c today? Staggered: every country gets its own
    /// day in the cycle (offsets use multipliers coprime with the period, so countries spread evenly).
    /// </summary>
    private bool Due(int period, int c, int multiplier, int offset)
        => _stagger ? (W.Day + c * multiplier + offset) % period == 0 : W.Day % period == 0;

    public void Tick()
    {
        long t0 = Stopwatch.GetTimestamp();
        for (int c = 0; c < _buffers.Length; c++)
        {
            var buf = _buffers[c];
            for (int i = 0; i < buf.Count; i++)
            {
                var cmd = buf[i];
                CommandApplier.Apply(W, _seed, in cmd);
                CommandsByType[(int)cmd.Type]++;
            }
            CommandsApplied += buf.Count;
            buf.Clear();
        }
        long t1 = Stopwatch.GetTimestamp();
        Run(_local);
        long t2 = Stopwatch.GetTimestamp();
        Run(_relations);
        long t3 = Stopwatch.GetTimestamp();
        Run(_ai);
        long t4 = Stopwatch.GetTimestamp();

        ApplyTime += t1 - t0;
        LocalTime += t2 - t1;
        RelationTime += t3 - t2;
        AiTime += t4 - t3;
        W.Day++;
    }

    private void Run(Action<int> phase)
    {
        if (_parallel) Parallel.For(0, W.CountryCount, _opts, phase);
        else for (int c = 0; c < W.CountryCount; c++) phase(c);
    }

    private void LocalPhase(int c)
    {
        if (Due(7, c, 1, 0)) LocalSystems.Opinion(W, c);
        if (Due(30, c, 7, 0)) { LocalSystems.Economy(W, c); LocalSystems.Unrest(W, c); }
        if (Due(365, c, 13, 0)) LocalSystems.Demography(W, c);
        LocalSystems.Military(W, _seed, c);
    }

    private void RelationPhase(int c)
    {
        if (Due(30, c, 17, 5)) RelationSystem.Update(W, _seed, c);
    }

    private void AiPhase(int c)
    {
        var buf = _buffers[c];
        int seq = 0;
        AiSystem.React(W, c, buf, ref seq);
        if (Due(30, c, 11, 3))
        {
            AiSystem.Think(W, _seed, c, _horizon, buf, ref seq);
            Interlocked.Increment(ref Thinks);
        }
    }
}
