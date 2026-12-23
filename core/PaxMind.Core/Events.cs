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
    /// <summary>A crisis began (§6.15); Country is the challenger. Subject: "TAG:demand" (see <see cref="Conflict.Crises.DemandKey"/>).</summary>
    CrisisStarted,
    /// <summary>The challenger climbed a rung. Subject: "TAG:stage" (threat, mobilised, ultimatum).</summary>
    CrisisEscalated,
    /// <summary>The target mobilised. Subject: the challenger's tag.</summary>
    CrisisMobilised,
    /// <summary>The target gave in; Country is the target. Subject: "TAG:demand", the challenger.</summary>
    CrisisConceded,
    /// <summary>The challenger backed down. Subject: "TAG:stage", the target and the rung it backed down from.</summary>
    CrisisBackedDown,
    /// <summary>A border clash; Country is the challenger. Subject: "TAG:won" or "TAG:lost", the target.</summary>
    Clash,
    /// <summary>Country stood by a side. Subject: "SIDE:OTHER".</summary>
    GuaranteeGiven,
    /// <summary>Country refused to stand by a side. Subject: the side's tag.</summary>
    GuaranteeRefused,
    /// <summary>Country went back on its guarantee. Subject: the side's tag.</summary>
    GuaranteeBroken,
    /// <summary>A war began (§6.16); Country is the attacker. Subject: "TAG:demand", the defender.</summary>
    WarDeclared,
    /// <summary>Country began a military operation, not a declared war (§6.16.2). Subject as for WarDeclared.</summary>
    OperationStarted,
    /// <summary>Country's government put a war or an operation to its chamber. Subject: "TAG:war|op:route".</summary>
    WarMotionSubmitted,
    /// <summary>Country's chamber turned down a war or an operation. Subject: "TAG:war|op:yes share in percent".</summary>
    WarMotionFailed,
    /// <summary>Country joined a war. Subject: the tag of the main side it fights on.</summary>
    WarJoined,
    /// <summary>Country did not answer a call to arms. Subject: the tag of the side that called.</summary>
    WarCallRefused,
    /// <summary>Country left a war on its own. Subject: the tag of the side it left.</summary>
    WarLeft,
    /// <summary>Country took a province. Subject: "id:TAG", the province and who held it.</summary>
    ProvinceTaken,
    /// <summary>A province changed owner in a peace; Country is the new owner. Subject: "id:TAG", the old one.</summary>
    ProvinceCeded,
    /// <summary>Country offered a peace. Subject: "TAG:terms" (see <see cref="Conflict.Wars.TermsKey"/>).</summary>
    PeaceOffered,
    /// <summary>Country turned a peace down. Subject: "TAG:terms", the one who offered.</summary>
    PeaceRefused,
    /// <summary>A war ended; Country is the attacker. Subject: "TAG:terms", the defender.</summary>
    PeaceSigned,
    /// <summary>Country put terms to both sides of a war (§6.16.5). Subject: "ATTACKER:DEFENDER:terms".</summary>
    MediationOffered,
    /// <summary>Country, a side, turned a mediator's terms down. Subject: "MEDIATOR:ENEMY".</summary>
    MediationRefused,
    /// <summary>Country brought a war to a peace. Subject: "ATTACKER:DEFENDER".</summary>
    MediationSucceeded,
    /// <summary>Country raised a unit. Subject: "kind:number".</summary>
    UnitRaised,
    /// <summary>Country disbanded a unit. Subject: "kind:number".</summary>
    UnitDisbanded,
    /// <summary>One of Country's units was cut off and destroyed. Subject: "kind:number:province".</summary>
    UnitDestroyed,
    /// <summary>Country ordered kit. Subject: "SELLER:kind:sets", seller empty for its own industry.</summary>
    ArmsOrdered,
    /// <summary>Kit arrived. Subject: "SELLER:kind:sets".</summary>
    ArmsDelivered,
    /// <summary>A great power stopped an arms sale. Subject: "SELLER:kind:sets".</summary>
    ArmsSaleHalted,
    /// <summary>Country started a building. Subject: "province:type:level".</summary>
    BuildingStarted,
    /// <summary>A building opened. Subject: "province:type:level".</summary>
    BuildingFinished,
    /// <summary>Country gave up a building under construction. Subject: "province:type:0".</summary>
    BuildingCancelled,
    /// <summary>Country claimed a province (§6.15.1). Subject: "id:TAG:kind", its owner and the ground in lower case.</summary>
    ClaimOpened,

    /// <summary>The country stopped paying its debt (§6.9.1).</summary>
    DebtDefault,
    /// <summary>The leader died in office (§6.19). Subject: the dead leader's name.</summary>
    LeaderDied,
    /// <summary>The ruling bloc won again and put someone else at its head. Subject: the former leader's name.</summary>
    LeaderRetired,
    /// <summary>A treaty ran out and Country did not renew it (§6.19). Subject: "kind:TAG" of the partner.</summary>
    TreatyLapsed,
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
    /// <summary>Pressure from abroad: a demand given in to, or a crisis (§6.15).</summary>
    Pressure,
    /// <summary>Danger: a war or a crisis the army must be ready for (§6.17).</summary>
    Security,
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
    /// <summary>The log keeps at least this many events, a few years of a world of 195 countries.</summary>
    public const int Capacity = 10000;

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
        if (_events.Count == Capacity + Capacity / 10) _events.RemoveRange(0, Capacity / 10);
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
