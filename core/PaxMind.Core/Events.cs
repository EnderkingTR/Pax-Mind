namespace PaxMind.Core;

public enum EventKind
{
    /// <summary>A policy went up a level (a switch went on). Subject: see <see cref="Commands.PolicyChanges.Subject"/>.</summary>
    PolicyEnacted,
    /// <summary>A policy went down a level (a switch went off).</summary>
    PolicyRepealed,
    /// <summary>A bill went to the legislature, or a policy to an advisory chamber for a hearing (§6.13).</summary>
    BillSubmitted,
    /// <summary>The legislature voted a bill down.</summary>
    BillRejected,
    /// <summary>The legislature passed a bill the executive did not propose; it waits for signature.</summary>
    BillPassed,
    /// <summary>The executive vetoed a bill.</summary>
    BillVetoed,
    /// <summary>A council (Iran's Guardian Council) blocked a law.</summary>
    BillBlocked,
    /// <summary>The courts annulled a change that cut rights.</summary>
    CourtAnnulled,
    /// <summary>An election was held; Subject is the winning bloc's key.</summary>
    Election,
    /// <summary>The government changed hands; Subject is the new government bloc's key.</summary>
    GovernmentChanged,
    /// <summary>A ruler took an action (§6.11); Subject is the action key, then ":" and the elite key if it has one.</summary>
    ActionTaken,
    /// <summary>A coup failed; Subject is the elite key of the plotters.</summary>
    CoupFailed,
    /// <summary>A coup took power; Subject is the elite key.</summary>
    Coup,
    /// <summary>Protests brought the ruler down; Subject is the new government bloc's key, or empty.</summary>
    Revolution,
    /// <summary>A statement about another country (§6.14). Subject: "support:TAG", "condemn:TAG" or "recall:TAG".</summary>
    Statement,
    /// <summary>Aid changed. Subject: "TAG:amount" (billion US$ a year, invariant culture).</summary>
    AidChanged,
    /// <summary>Subject: the target's tag.</summary>
    SanctionImposed,
    SanctionLifted,
    /// <summary>An offer of a treaty. Subject: "trade:TAG" or "security:TAG", the country asked.</summary>
    TreatyProposed,
    /// <summary>A treaty was signed; Country accepted it. Subject: "kind:TAG" of the side that offered it.</summary>
    TreatySigned,
    /// <summary>An offer was refused; Country refused it. Subject: "kind:TAG" of the side that offered it.</summary>
    TreatyRefused,
    /// <summary>A country left a treaty. Subject: "kind:TAG" of the partner.</summary>
    TreatyBroken,
    /// <summary>An EU member blocked the EU's step; Country is the member. Subject: "sanction:TAG", "trade:TAG" or "security:TAG".</summary>
    EuVeto,
    /// <summary>An address to the nation (§8). Subject: "topic:stance:tone:audience:channel" and, with a promise, ":policy:level".</summary>
    Address,
    /// <summary>A promise was kept or broken. Subject: "policy:level".</summary>
    PromiseKept,
    PromiseBroken,
    /// <summary>A propaganda operation in Country came to light (§7.2). Subject: "TAG:against" or "TAG:for", the issuer.</summary>
    OperationExposed,
}

/// <summary>Why a government did something, as far as the decision maker says. The player gives none.</summary>
public enum Motive
{
    None,
    Support,
    Conviction,
    Budget,
    /// <summary>To stay in power: the elites' loyalty, the risk of a coup or of the streets.</summary>
    Power,
    /// <summary>What the same decision taught the leader before (§6.12).</summary>
    Experience,
    /// <summary>Standing abroad: how other governments, above all the strong, will see the country (§6.14).</summary>
    Standing,
    /// <summary>A promise made in an address (§8): keeping it, or not breaking it.</summary>
    Promise,
}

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
    private readonly List<WorldEvent>[] _pending; // per country, from the parallel phases

    internal EventLog(int countries)
    {
        _pending = new List<WorldEvent>[countries];
        for (int c = 0; c < countries; c++) _pending[c] = [];
    }

    /// <summary>Events ever recorded, including dropped ones.</summary>
    public long Total { get; private set; }

    private readonly long[] _byKind = new long[Enum.GetValues<EventKind>().Length];

    /// <summary>Events of one kind ever recorded, including dropped ones.</summary>
    public long TotalOf(EventKind kind) => _byKind[(int)kind];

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
        _byKind[(int)e.Kind]++;
    }

    /// <summary>Records an event from a per-country phase. It joins the log at <see cref="Flush"/>.</summary>
    internal void Post(int country, WorldEvent e) => _pending[country].Add(e);

    /// <summary>Moves posted events into the log in country order, so the order never depends on threads.</summary>
    internal void Flush()
    {
        foreach (var list in _pending)
        {
            foreach (var e in list) Add(e);
            list.Clear();
        }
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
