namespace PaxMind.Core.Conflict;

/// <summary>A rung of the ladder (§6.15).</summary>
public enum Stage { Warning, Threat, Mobilised, Ultimatum }

/// <param name="Policy">For <see cref="DemandKind.Policy"/>: the policy index, with <paramref name="Level"/>.</param>
/// <param name="Third">For <see cref="DemandKind.Treaty"/>: the partner the target is to drop.</param>
/// <param name="Claim">For claims: the claim index.</param>
public sealed record Demand(DemandKind Kind, int Policy = -1, int Level = -1, int Third = -1, int Claim = -1);

/// <summary>A country that has publicly promised to stand by one side of a crisis.</summary>
/// <param name="Side">The country it stands by: the challenger or the target.</param>
public sealed record Guarantee(int Guarantor, int Side, int Day);

/// <summary>
/// A crisis between two countries (§6.15): the challenger demands something of the target and
/// climbs the ladder; the target gives in, holds out or mobilises; others may stand by either side.
/// </summary>
/// <param name="StageDay">Day the crisis reached its current rung.</param>
public sealed record Crisis(int Id, int Challenger, int Target, Demand Demand, Stage Stage, int Day, int StageDay, bool TargetMobilised,
    IReadOnlyList<Guarantee> Guarantees)
{
    public bool Involves(int country) => Challenger == country || Target == country;

    public int Other(int country) => country == Challenger ? Target : Challenger;

    /// <summary>The side a country is on: the challenger, the target, or -1 for neither.</summary>
    public int SideOf(int country)
        => country == Challenger || country == Target ? country : Guarantees.FirstOrDefault(g => g.Guarantor == country)?.Side ?? -1;

    public bool Mobilised(int side) => side == Challenger ? Stage >= Stage.Mobilised : TargetMobilised;
}

/// <summary>A side of a crisis asks a country to stand by it; the country answers within a month.</summary>
public sealed record GuaranteeRequest(int Id, int Crisis, int From, int Guarantor, int Day);

/// <summary>
/// A promise a country made under pressure (§6.15): no security treaty with <paramref name="About"/>
/// (Treaty), or no sanctions on it (Sanction), until a day. Made to <paramref name="To"/>.
/// </summary>
public sealed record Pledge(DemandKind Kind, int About, int To, int Until);

/// <summary>
/// Crises, territorial claims and reputations as they change in play (§6.15). Commands change it;
/// the crisis system, running per country, changes only the crises that country leads, the
/// requests it was asked, and its own reputation.
/// </summary>
public sealed class CrisisTable
{
    public CrisisDefinition Definition { get; }

    private readonly WorldState _world;
    private readonly int _n;
    private readonly List<Crisis>[] _byChallenger;
    private readonly List<GuaranteeRequest>[] _requests;  // by the country asked
    private readonly List<Pledge>[] _pledges;             // by the country that gave its word
    private readonly double[] _resolve;
    private readonly List<ClaimStatus> _claims;
    private readonly List<ClaimDef> _opened = []; // claims opened in play, numbered on from the data's
    private readonly int[] _lastPair, _lastStart, _lastClaim;
    private readonly List<(double Growth, int Until)>[] _shocks;
    private int _nextId = 1;

    internal CrisisTable(CrisisDefinition def, WorldState world)
    {
        Definition = def;
        _world = world;
        int n = _n = world.Map.CountryCount;
        _byChallenger = new List<Crisis>[n];
        _requests = new List<GuaranteeRequest>[n];
        _shocks = new List<(double, int)>[n];
        _pledges = new List<Pledge>[n];
        for (int c = 0; c < n; c++)
        {
            _byChallenger[c] = [];
            _requests[c] = [];
            _shocks[c] = [];
            _pledges[c] = [];
        }
        _resolve = new double[n];
        Array.Fill(_resolve, def.ResolveStart);
        _claims = [.. new ClaimStatus[def.Claims.Count]];
        _lastClaim = new int[n];
        Array.Fill(_lastClaim, int.MinValue / 2);
        _lastPair = new int[n * n];
        _lastStart = new int[n];
        Array.Fill(_lastPair, int.MinValue / 2);
        Array.Fill(_lastStart, int.MinValue / 2);
    }

    // ---- reading ----------------------------------------------------------------------------

    public IEnumerable<Crisis> All => _byChallenger.SelectMany(l => l);

    /// <summary>The crises this country leads.</summary>
    public IReadOnlyList<Crisis> LedBy(int challenger) => _byChallenger[challenger];

    public IEnumerable<Crisis> Against(int target) => All.Where(c => c.Target == target);

    /// <summary>Every crisis the country is in: as a side or a guarantor.</summary>
    public IEnumerable<Crisis> Involving(int country) => All.Where(c => c.SideOf(country) >= 0);

    public Crisis? Find(int id)
    {
        foreach (var list in _byChallenger)
            foreach (var c in list)
                if (c.Id == id) return c;
        return null;
    }

    public Crisis? Between(int a, int b) => All.FirstOrDefault(c => c.Involves(a) && c.Involves(b));

    public IReadOnlyList<GuaranteeRequest> RequestsTo(int guarantor) => _requests[guarantor];

    public IEnumerable<GuaranteeRequest> RequestsFor(int crisis) => _requests.SelectMany(r => r).Where(r => r.Crisis == crisis);

    public GuaranteeRequest? FindRequest(int id) => _requests.SelectMany(r => r).FirstOrDefault(r => r.Id == id);

    /// <summary>How seriously the country's threats and promises are taken, 0..1.</summary>
    public double Resolve(int country) => _resolve[country];

    public ClaimStatus Status(int claim) => _claims[claim];

    /// <summary>Every claim ever made: the data's, then those opened in play.</summary>
    public IEnumerable<ClaimDef> Claims => Definition.Claims.Concat(_opened);

    public int ClaimCount => _claims.Count;

    public ClaimDef Claim(int index) => index < Definition.Claims.Count ? Definition.Claims[index] : _opened[index - Definition.Claims.Count];

    public ClaimDef? FindClaim(string key) => Claims.FirstOrDefault(c => c.Key == key);

    /// <summary>True for a claim opened in play.</summary>
    public bool IsOpened(ClaimDef c) => c.Index >= Definition.Claims.Count;

    /// <summary>Day the country last opened a claim.</summary>
    public int LastClaim(int country) => _lastClaim[country];

    public IEnumerable<ClaimDef> ActiveClaims => Claims.Where(c => _claims[c.Index] == ClaimStatus.Active);

    /// <summary>Claims the country makes or that are made on it, of any status.</summary>
    public IEnumerable<ClaimDef> ClaimsOf(int country) => Claims.Where(c => c.Claimant == country || c.Against == country);

    /// <summary>
    /// The promise that keeps <paramref name="country"/> from a security treaty with, or sanctions on,
    /// <paramref name="about"/> today, or null. It binds no longer towards a country that itself
    /// makes war on it or puts sanctions on it.
    /// </summary>
    public Pledge? Bound(int country, DemandKind kind, int about)
    {
        foreach (var p in _pledges[country])
            if (p.Kind == kind && p.About == about && _world.Day < p.Until && !_world.Diplomacy.Sanctions(p.To, country) && _world.Wars.Between(p.To, country) is null)
                return p;
        return null;
    }

    public int LastPair(int challenger, int target) => _lastPair[challenger * _n + target];

    public int LastStart(int country) => _lastStart[country];

    /// <summary>Yearly cost of the country's mobilisations, % of GDP.</summary>
    public double CostOf(int country)
    {
        double cost = 0;
        foreach (var c in All)
            if (c.Involves(country) && c.Mobilised(country)) cost += Definition.MobilisationCost;
        return cost;
    }

    /// <summary>Growth points the country loses to clashes still being felt.</summary>
    public double GrowthOf(int country, int day)
    {
        double g = 0;
        foreach (var (growth, until) in _shocks[country])
            if (day < until) g += growth;
        return g;
    }

    // ---- changing (commands, and the crisis system for its own country) ---------------------

    internal int NewId() => _nextId++;

    internal Crisis Add(int challenger, int target, Demand demand, int day)
    {
        var c = new Crisis(_nextId++, challenger, target, demand, Stage.Warning, day, day, false, []);
        _byChallenger[challenger].Add(c);
        _lastStart[challenger] = day;
        return c;
    }

    internal void Replace(Crisis c)
    {
        var list = _byChallenger[c.Challenger];
        list[list.FindIndex(x => x.Id == c.Id)] = c;
    }

    /// <summary>Ends a crisis: its open requests lapse and the pair waits before another.</summary>
    internal void Remove(Crisis c, int day)
    {
        _byChallenger[c.Challenger].RemoveAll(x => x.Id == c.Id);
        _lastPair[c.Challenger * _n + c.Target] = day;
    }

    /// <summary>Gives a country's word. Others read it during a phase, so only commands and deferred steps call this.</summary>
    internal void AddPledge(int country, Pledge pledge)
    {
        int today = _world.Day;
        _pledges[country].RemoveAll(p => today >= p.Until || (p.Kind == pledge.Kind && p.About == pledge.About && p.To == pledge.To && p.Until <= pledge.Until));
        _pledges[country].Add(pledge);
    }

    /// <summary>The pair waits before another crisis: after a war, from its peace.</summary>
    internal void MarkPair(int challenger, int target, int day) => _lastPair[challenger * _n + target] = day;

    internal GuaranteeRequest AddRequest(int crisis, int from, int guarantor, int day)
    {
        var r = new GuaranteeRequest(_nextId++, crisis, from, guarantor, day);
        _requests[guarantor].Add(r);
        return r;
    }

    internal void RemoveRequest(GuaranteeRequest r) => _requests[r.Guarantor].RemoveAll(x => x.Id == r.Id);

    internal void ChangeResolve(int country, double delta) => _resolve[country] = Math.Clamp(_resolve[country] + delta, 0, 1);

    internal ClaimDef OpenClaim(int claimant, int against, int province, string name, ClaimKind kind, int day)
    {
        var c = new ClaimDef(_claims.Count, $"new-{_world.Map.Countries[claimant].Tag}-{province}-{_claims.Count}", name, claimant, against, kind, false, false, [province]);
        _opened.Add(c);
        _claims.Add(ClaimStatus.Active);
        _lastClaim[claimant] = day;
        return c;
    }

    internal void SetStatus(int claim, ClaimStatus s) => _claims[claim] = s;

    internal void AddShock(int country, double growth, int until) => _shocks[country].Add((growth, until));

    internal void Prune(int country, int day) => _shocks[country].RemoveAll(s => day >= s.Until);

    internal void HashInto(ref StateHasher h)
    {
        h.Add(_nextId);
        for (int c = 0; c < _n; c++)
        {
            h.Add(_resolve[c]);
            h.Add(_lastStart[c]);
            foreach (var x in _byChallenger[c])
            {
                h.Add(x.Id); h.Add(x.Target); h.Add((int)x.Demand.Kind); h.Add(x.Demand.Policy); h.Add(x.Demand.Level);
                h.Add(x.Demand.Third); h.Add(x.Demand.Claim); h.Add((int)x.Stage); h.Add(x.Day); h.Add(x.StageDay);
                h.Add(x.TargetMobilised ? 1 : 0);
                foreach (var g in x.Guarantees) { h.Add(g.Guarantor); h.Add(g.Side); h.Add(g.Day); }
            }
            foreach (var r in _requests[c]) { h.Add(r.Id); h.Add(r.Crisis); h.Add(r.From); h.Add(r.Day); }
            foreach (var (g, u) in _shocks[c]) { h.Add(g); h.Add(u); }
            foreach (var p in _pledges[c]) { h.Add((int)p.Kind); h.Add(p.About); h.Add(p.To); h.Add(p.Until); }
        }
        foreach (var s in _claims) h.Add((int)s);
        foreach (var c in _opened) { h.Add(c.Claimant); h.Add(c.Against); h.Add(c.Provinces[0]); h.Add((int)c.Kind); }
        for (int i = 0; i < _lastPair.Length; i++)
            if (_lastPair[i] > int.MinValue / 2) { h.Add(i); h.Add(_lastPair[i]); }
    }
}
