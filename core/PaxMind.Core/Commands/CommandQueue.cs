namespace PaxMind.Core.Commands;

/// <summary>
/// Commands waiting for the next tick. The player's UI may submit from another thread at any
/// time, so access is locked. Order of application: issuer, then sequence number.
/// </summary>
public sealed class CommandQueue
{
    private readonly object _lock = new();
    private readonly List<Entry> _pending = [];
    private long _nextSequence;

    internal readonly record struct Entry(int Issuer, long Sequence, Command Command);

    /// <summary>Queues a command; it is applied at the start of the next tick.</summary>
    public void Submit(int issuer, Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        lock (_lock) _pending.Add(new Entry(issuer, _nextSequence++, command));
        Watch?.Invoke(issuer, command);
    }

    /// <summary>Told of every submission (the game record).</summary>
    internal Action<int, Command>? Watch { get; set; }

    public int PendingCount
    {
        get { lock (_lock) return _pending.Count; }
    }

    /// <summary>What waits for the next tick, for a save.</summary>
    internal (long Next, List<Entry> Entries) Waiting()
    {
        lock (_lock) return (_nextSequence, [.. _pending]);
    }

    internal void Restore(long next, List<Entry> entries)
    {
        lock (_lock)
        {
            _nextSequence = next;
            _pending.Clear();
            _pending.AddRange(entries);
        }
    }

    /// <summary>Takes every pending command, sorted into application order.</summary>
    internal List<Entry> Drain()
    {
        List<Entry> taken;
        lock (_lock)
        {
            taken = [.. _pending];
            _pending.Clear();
        }
        taken.Sort(static (a, b) => a.Issuer != b.Issuer ? a.Issuer.CompareTo(b.Issuer) : a.Sequence.CompareTo(b.Sequence));
        return taken;
    }
}
