namespace PaxMind.Core.Politics;

/// <summary>How a leader came to power; it narrows the personality drawn (§6.12).</summary>
public enum Rise { Start, Election, Coup, Revolution, Succession }

/// <summary>
/// A leader's personality (§6.12), each 0..1, drawn from the seed within ranges the data sets.
/// </summary>
/// <param name="Risk">Appetite for risk: acts on smaller gains, fears losing power less.</param>
/// <param name="Populism">Weighs the public over the elites.</param>
/// <param name="Patience">How far ahead it looks (6 to 18 months), and how long lessons last.</param>
/// <param name="Thrift">How much the budget matters.</param>
/// <param name="Paranoia">Fear of coups and betrayal.</param>
/// <param name="Grudge">How long it remembers who betrayed or let it down.</param>
public readonly record struct LeaderTraits(double Risk, double Populism, double Patience, double Thrift, double Paranoia, double Grudge)
{
    public const int Count = 6;

    /// <summary>Every trait at the middle: a leader who leans no way.</summary>
    public static readonly LeaderTraits Neutral = new(0.5, 0.5, 0.5, 0.5, 0.5, 0.5);

    public double this[int i] => i switch
    {
        0 => Risk,
        1 => Populism,
        2 => Patience,
        3 => Thrift,
        4 => Paranoia,
        _ => Grudge,
    };

    /// <summary>Days the leader looks ahead: 180 to 540, in whole months.</summary>
    public int HorizonDays => 30 * (int)Math.Round(6 + 12 * Patience);
}

public enum MemoryKind
{
    /// <summary>The leader distrusts an elite (Subject = elite key): it betrayed it or let it down.</summary>
    Distrust,
    /// <summary>
    /// The leader learned it misjudged a policy or action (Subject = <see cref="Decisions"/> key):
    /// Value is the correction to its judgement, a share of the effect (-0.3 = it had overrated it by 30%).
    /// </summary>
    Lesson,
}

/// <summary>
/// Something a leader remembers (§6.12). Like a modifier it has a cause and fades, so the
/// interface can say why a leader behaves as it does.
/// </summary>
/// <param name="Value">Distrust 0..1, or a lesson's correction of the leader's judgement (see <see cref="MemoryKind.Lesson"/>).</param>
/// <param name="Fade">Days until it is forgotten.</param>
public sealed record Memory(MemoryKind Kind, string Subject, string LabelTr, double Value, int StartDay, int Fade)
{
    public double Strength(int day) => Math.Max(0, 1 - (day - StartDay) / (double)Fade);

    public bool Spent(int day) => day - StartDay >= Fade;
}

/// <summary>A decision waiting to be judged: how the leader misjudged it.</summary>
/// <param name="Source">Source key of the modifiers through which the decision reaches people; the leader watches those.</param>
/// <param name="Misjudged">Share by which the leader over- (positive) or underrated the effect, lessons included.</param>
/// <param name="Loyalty">For a concession: the elite's loyalty when it was made; otherwise NaN.</param>
public sealed record PendingDecision(string Subject, string LabelTr, int Day, string Source, double Misjudged, double Loyalty);

/// <summary>Keys of decisions, as memories name them.</summary>
public static class Decisions
{
    /// <summary>A policy: one key for enacting and repealing, since both misjudge the same effect.</summary>
    public static string Policy(string key) => "policy:" + key;

    public static string Action(string key, int elite)
        => elite >= 0 ? $"action:{key}:{PoliticsDefinition.EliteKey((EliteKind)elite)}" : "action:" + key;
}

/// <summary>
/// What each country's leader remembers. Only the country's own phase, or a command it issued,
/// changes its lists. A new leader forgets the old one's grudges and pending decisions; the
/// state keeps half of what it learned.
/// </summary>
public sealed class MemoryTable
{
    /// <summary>A decision is judged this many days after it was taken.</summary>
    public const int JudgeAfterDays = 90;

    private readonly List<Memory>[] _memories;
    private readonly List<PendingDecision>[] _pending;

    internal MemoryTable(int countries)
    {
        _memories = new List<Memory>[countries];
        _pending = new List<PendingDecision>[countries];
        for (int c = 0; c < countries; c++)
        {
            _memories[c] = [];
            _pending[c] = [];
        }
    }

    /// <summary>What the country's leader remembers, oldest first.</summary>
    public IReadOnlyList<Memory> Of(int country) => _memories[country];

    /// <summary>Decisions waiting to be judged, oldest first.</summary>
    public IReadOnlyList<PendingDecision> PendingOf(int country) => _pending[country];

    /// <summary>
    /// Adds a memory. A newer lesson about the same subject replaces the old one; a new grudge
    /// replaces an old one only if it is stronger than what is left of it.
    /// </summary>
    internal void Add(int country, Memory m)
    {
        var list = _memories[country];
        int i = list.FindIndex(x => x.Kind == m.Kind && x.Subject == m.Subject);
        if (i < 0) list.Add(m);
        else if (m.Kind == MemoryKind.Lesson || m.Value >= list[i].Value * list[i].Strength(m.StartDay)) list[i] = m;
    }

    internal void AddPending(int country, PendingDecision d) => _pending[country].Add(d);

    internal List<PendingDecision> PendingList(int country) => _pending[country];

    internal void Prune(int country, int day) => _memories[country].RemoveAll(m => m.Spent(day));

    /// <summary>A new leader: grudges and pending decisions go, the state keeps half of each lesson.</summary>
    internal void NewLeader(int country, int day)
    {
        _pending[country].Clear();
        var list = _memories[country];
        list.RemoveAll(m => m.Kind == MemoryKind.Distrust);
        for (int i = 0; i < list.Count; i++)
            list[i] = list[i] with { Value = list[i].Value * list[i].Strength(day) / 2, StartDay = day };
    }

    /// <summary>How much the leader distrusts an elite now (0 = not at all).</summary>
    public double Distrust(int country, EliteKind kind, int day)
    {
        string key = PoliticsDefinition.EliteKey(kind);
        double sum = 0;
        foreach (var m in _memories[country])
            if (m.Kind == MemoryKind.Distrust && m.Subject == key) sum += m.Value * m.Strength(day);
        return Math.Min(1, sum);
    }

    /// <summary>How the leader corrects its judgement of a decision now (a share of the effect; 0 = no lesson).</summary>
    public double Lesson(int country, string subject, int day)
    {
        double sum = 0;
        foreach (var m in _memories[country])
            if (m.Kind == MemoryKind.Lesson && m.Subject == subject) sum += m.Value * m.Strength(day);
        return sum;
    }

    internal void HashInto(ref StateHasher h)
    {
        for (int c = 0; c < _memories.Length; c++)
        {
            h.Add(_memories[c].Count);
            foreach (var m in _memories[c])
            {
                h.Add((int)m.Kind);
                h.Add(Rng.HashName(m.Subject));
                h.Add(m.Value);
                h.Add(m.StartDay);
                h.Add(m.Fade);
            }
            h.Add(_pending[c].Count);
            foreach (var d in _pending[c])
            {
                h.Add(Rng.HashName(d.Subject));
                h.Add(d.Day);
                h.Add(d.Misjudged);
            }
        }
    }
}
