using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Information;

/// <summary>A promise made in an address (§8): a policy at a level by a day.</summary>
/// <param name="Up">True if the level must rise to <paramref name="Level"/>, false if it must fall to it.</param>
/// <param name="Audience">The audience of the address; it feels the promise kept or broken.</param>
public sealed record Promise(int Id, int Policy, int Level, bool Up, int Day, int Deadline, string Audience, int Topic);

public enum Narrative
{
    /// <summary>Turns the audience against its government.</summary>
    Against,
    /// <summary>Wins the audience over to the country behind it.</summary>
    For,
}

/// <summary>A propaganda operation of <paramref name="Issuer"/> in <paramref name="Target"/>, secret until exposed (§7.2).</summary>
public sealed record Operation(int Id, int Issuer, int Target, int Channel, string Audience, Narrative Narrative, int Day);

/// <summary>
/// What changes about addresses and the information space during play: each leader's
/// credibility, its open promises, the days of its last addresses, and the operations running
/// in each country. A country's own phase changes only its own entries; operations are kept by
/// their target, so the target's phase can expose them.
/// </summary>
public sealed class InformationTable
{
    private readonly WorldState _world;
    private readonly int _n;
    private readonly double[] _credibility;
    private readonly Leader?[] _leaderOf; // whose credibility it is: a new leader starts afresh
    private readonly int[] _lastAddress;
    private readonly int[] _lastTopic;    // [country * topics + topic]
    private readonly List<Promise>[] _promises;
    private readonly List<Operation>[] _operations; // by target
    private readonly int[] _lastExposure;           // [issuer * n + target]
    private int _nextId = 1;

    public SpeechDefinition Definition { get; }

    internal InformationTable(WorldState world)
    {
        _world = world;
        _n = world.Map.CountryCount;
        Definition = world.Politics.Definition.Speech;
        _credibility = new double[_n];
        _leaderOf = new Leader?[_n];
        _lastAddress = new int[_n];
        _lastTopic = new int[_n * Math.Max(1, Definition.Topics.Count)];
        _promises = new List<Promise>[_n];
        _operations = new List<Operation>[_n];
        _lastExposure = new int[_n * _n];
        Array.Fill(_lastAddress, int.MinValue / 2);
        Array.Fill(_lastTopic, int.MinValue / 2);
        Array.Fill(_lastExposure, int.MinValue / 2);
        for (int c = 0; c < _n; c++)
        {
            _promises[c] = [];
            _operations[c] = [];
            _credibility[c] = Definition.CredibilityStart;
            _leaderOf[c] = world.Politics.Has(c) ? world.Politics.LeaderOf(c) : null;
        }
    }

    /// <summary>How far people believe the leader, 0..1. It multiplies every address.</summary>
    public double Credibility(int country) => _credibility[country];

    public IReadOnlyList<Promise> Promises(int country) => _promises[country];

    public int LastAddress(int country) => _lastAddress[country];

    public bool CanAddress(int country, int day) => day - _lastAddress[country] >= Definition.Cooldown;

    /// <summary>Day of the last address on a topic, or long before the start.</summary>
    public int LastTopic(int country, int topic) => _lastTopic[country * Definition.Topics.Count + topic];

    /// <summary>Operations running in a country. The interface shows them to their issuer only: they are secret.</summary>
    public IReadOnlyList<Operation> OperationsIn(int target) => _operations[target];

    public IEnumerable<Operation> OperationsBy(int issuer) => _operations.SelectMany(l => l).Where(o => o.Issuer == issuer);

    public Operation? FindOperation(int id) => _operations.SelectMany(l => l).FirstOrDefault(o => o.Id == id);

    public int LastExposure(int issuer, int target) => _lastExposure[issuer * _n + target];

    /// <summary>Yearly cost of a map country's operations, % of GDP; great powers pay from their own means.</summary>
    public double CostOf(int country)
        => _world.Diplomacy.Definition.IsPower(country) ? 0 : OperationsBy(country).Count() * Definition.Operations.Cost;

    // ---- the information space (§7.1) -----------------------------------------------------

    /// <summary>
    /// How tightly the state holds a channel, 0..1: from press freedom and the media policies.
    /// A held channel carries the government further and keeps foreign voices out.
    /// </summary>
    public double Control(int country, int channel)
    {
        if (!_world.Politics.Has(country)) return 0;
        var pol = _world.Politics;
        double sum = 0;
        foreach (var (policy, weight) in Definition.Channels[channel].Control)
            sum += weight * (policy < 0 ? 1 - pol.Settings(country).Press : LevelShare(country, policy));
        return Math.Clamp(sum, 0, 1);
    }

    /// <summary>Share of a channel's reach left: internet shutdowns cut social media for everyone.</summary>
    public double Availability(int country, int channel)
    {
        var ch = Definition.Channels[channel];
        if (ch.ShutdownCut <= 0 || !_world.Politics.Has(country)) return 1;
        var shutdown = _world.Politics.Definition.FindPolicy("internet_shutdowns");
        return shutdown is null ? 1 : 1 - ch.ShutdownCut * LevelShare(country, shutdown.Index);
    }

    private double LevelShare(int country, int policy)
    {
        var p = _world.Politics.Definition.Policies[policy];
        return p.Levels.Count <= 1 ? 0 : _world.Politics.PolicyLevel(country, policy) / (double)(p.Levels.Count - 1);
    }

    /// <summary>The target's counter-intelligence, 0..1: military strength and a closed press help.</summary>
    public double Counter(int target)
    {
        var o = Definition.Operations;
        double press = _world.Politics.Has(target) ? _world.Politics.Settings(target).Press : 1;
        return Math.Clamp(o.CounterStrength * _world.Diplomacy.Definition.Strength(target) + o.CounterPressClosed * (1 - press), 0, 1);
    }

    /// <summary>Monthly chance an operation in this country comes to light.</summary>
    public double ExposureChance(int target) => Definition.Operations.ExposureBase + Definition.Operations.ExposureCounter * Counter(target);

    // ---- changes --------------------------------------------------------------------------

    internal int NewId() => _nextId++;

    internal void RecordAddress(int country, int topic, int day)
    {
        _lastAddress[country] = day;
        _lastTopic[country * Definition.Topics.Count + topic] = day;
    }

    internal void AddPromise(int country, Promise p) => _promises[country].Add(p);

    internal void RemovePromise(int country, Promise p) => _promises[country].Remove(p);

    internal void ChangeCredibility(int country, double by) => _credibility[country] = Math.Clamp(_credibility[country] + by, 0, 1);

    /// <summary>A new ruler starts with a clean slate: the old one's promises and credibility go with it.</summary>
    internal bool CheckLeader(int country)
    {
        var now = _world.Politics.LeaderOf(country);
        if (ReferenceEquals(now, _leaderOf[country])) return false;
        _leaderOf[country] = now;
        _credibility[country] = Definition.CredibilityStart;
        _promises[country].Clear();
        return true;
    }

    internal void AddOperation(Operation o) => _operations[o.Target].Add(o);

    internal void RemoveOperation(Operation o) => _operations[o.Target].Remove(o);

    internal void RecordExposure(int issuer, int target, int day) => _lastExposure[issuer * _n + target] = day;

    internal void HashInto(ref StateHasher h)
    {
        h.Add(_nextId);
        for (int c = 0; c < _n; c++)
        {
            h.Add(_credibility[c]);
            h.Add(_lastAddress[c]);
            h.Add(_promises[c].Count);
            foreach (var p in _promises[c])
            {
                h.Add(p.Id);
                h.Add(p.Policy);
                h.Add(p.Level);
                h.Add(p.Deadline);
            }
            h.Add(_operations[c].Count);
            foreach (var o in _operations[c])
            {
                h.Add(o.Id);
                h.Add(o.Issuer);
                h.Add(o.Channel);
                h.Add((int)o.Narrative);
            }
        }
        foreach (int d in _lastTopic) h.Add(d);
        foreach (int d in _lastExposure) h.Add(d);
    }
}
