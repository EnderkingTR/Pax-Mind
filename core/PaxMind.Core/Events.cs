namespace PaxMind.Core;

public enum EventKind { PolicyEnacted, PolicyRepealed }

/// <summary>Why a government did something, as far as the decision maker says. The player gives none.</summary>
public enum Motive { None, Support, Conviction, Budget }

/// <summary>Something that happened in a country, for the news line of the interface and for replays.</summary>
/// <param name="Subject">What it was about, e.g. a policy key.</param>
public sealed record WorldEvent(int Day, int Country, EventKind Kind, string Subject, Motive Motive);

/// <summary>
/// The recent history of the world. Only commands (the sequential phase) add to it. It keeps the
/// latest <see cref="Capacity"/> events; older ones are dropped.
/// </summary>
public sealed class EventLog
{
    public const int Capacity = 1000;

    private readonly List<WorldEvent> _events = [];

    /// <summary>Events ever recorded, including dropped ones.</summary>
    public long Total { get; private set; }

    /// <summary>Kept events, oldest first.</summary>
    public IReadOnlyList<WorldEvent> All => _events;

    /// <summary>The latest events, newest first.</summary>
    public IEnumerable<WorldEvent> Recent(int count)
    {
        for (int i = _events.Count - 1; i >= 0 && count > 0; i--, count--) yield return _events[i];
    }

    internal void Add(WorldEvent e)
    {
        if (_events.Count == Capacity) _events.RemoveAt(0);
        _events.Add(e);
        Total++;
    }

    internal void HashInto(ref StateHasher h)
    {
        h.Add((ulong)Total);
        foreach (var e in _events)
        {
            h.Add(e.Day);
            h.Add(e.Country);
            h.Add((int)e.Kind);
            h.Add(Rng.HashName(e.Subject));
            h.Add((int)e.Motive);
        }
    }
}
