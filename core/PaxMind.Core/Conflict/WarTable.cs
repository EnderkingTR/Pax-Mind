namespace PaxMind.Core.Conflict;

/// <summary>How a country fights on one front (§6.16): hold, keep up the pressure, or attack.</summary>
public enum Posture { Defend, Press, Attack }

/// <summary>
/// A front: where the land held by one country of a side touches the land held by one country
/// of the other. Rebuilt every week from who controls which province.
/// </summary>
/// <param name="Contacts">Pairs of neighbouring provinces across the line: the front's length.</param>
/// <param name="ContestA">The province <paramref name="A"/> is pushing into (held by <paramref name="B"/>), or -1.</param>
/// <param name="ProgressA">How far that push has gone, 0..1; at 1 the province changes hands.</param>
public sealed record Front(int A, int B, int Contacts, int ContestA, int ContestB, double ProgressA, double ProgressB)
{
    public bool Has(int country) => A == country || B == country;

    public int Enemy(int country) => country == A ? B : A;

    /// <summary>The province <paramref name="country"/> is pushing into.</summary>
    public int ContestOf(int country) => country == A ? ContestA : ContestB;

    public double ProgressOf(int country) => country == A ? ProgressA : ProgressB;
}

/// <summary>
/// What a peace gives the side of <paramref name="Winner"/> (the attacker or the defender; -1 for
/// a white peace): the demand of the crisis met (or, for the defender, given up), claimed
/// provinces it holds, and reparations for some years.
/// </summary>
/// <param name="Cede">Province ids the loser hands over: held by the winner's side, claimed by the winner.</param>
/// <param name="Reparations">0..3: the loser pays that many steps of its GDP each year.</param>
public sealed record PeaceTerms(int Winner, bool Demand, IReadOnlyList<int> Cede, int Reparations)
{
    public static readonly PeaceTerms White = new(-1, false, [], 0);

    public bool IsWhite => Winner < 0 || (!Demand && Cede.Count == 0 && Reparations == 0);
}

/// <summary>A peace one main side put to the other; it lapses after a month.</summary>
public sealed record PeaceOffer(int From, PeaceTerms Terms, int Day);

/// <summary>A main side called a security partner to the war; the partner answers within a month.</summary>
/// <param name="Side">The main country that called: the attacker or the defender.</param>
public sealed record CallToArms(int Country, int Side, int Day);

/// <summary>
/// A war (§6.16). It starts only from a crisis whose ultimatum ran out; the crisis' demand is
/// what it is about. <see cref="SideA"/> starts with the attacker, <see cref="SideB"/> with the defender.
/// </summary>
public sealed record War(int Id, int Attacker, int Defender, Demand Demand, int Start,
    IReadOnlyList<int> SideA, IReadOnlyList<int> SideB, PeaceOffer? Offer, IReadOnlyList<CallToArms> Calls)
{
    /// <summary>A military operation, not a declared war (§6.16.2): no partners are called and no land changes owner in the peace.</summary>
    public bool Operation { get; init; }

    /// <summary>The main country of the side <paramref name="country"/> fights on, or -1.</summary>
    public int SideOf(int country) => SideA.Contains(country) ? Attacker : SideB.Contains(country) ? Defender : -1;

    public bool Involves(int country) => SideOf(country) >= 0;

    public bool IsMain(int country) => country == Attacker || country == Defender;

    /// <summary>The other main country.</summary>
    public int Enemy(int side) => side == Attacker ? Defender : Attacker;

    public IReadOnlyList<int> Members(int side) => side == Attacker ? SideA : SideB;

    /// <summary>True if the two fight on opposite sides.</summary>
    public bool Opposed(int a, int b) => SideOf(a) >= 0 && SideOf(b) >= 0 && SideOf(a) != SideOf(b);
}

/// <summary>What a province looked like before a war took it, to give it back at the peace.</summary>
public readonly record struct HeldBefore(int Controller, int Occupier, float Share);

/// <summary>
/// Wars as they are in play (§6.16): fronts, orders, provinces taken, war exhaustion and
/// reparations. Commands change it; the war system changes it only through deferred steps,
/// which run in country order after the parallel phase, and a country's own exhaustion in peace.
/// </summary>
/// <summary>
/// A country's proposal to go to war or start an operation (§6.16.2), on its way through the
/// route its constitution sets. <paramref name="Crisis"/> is the crisis it comes from, or 0.
/// </summary>
public sealed record WarMotion(int Id, int Country, int Target, Demand Demand, bool Operation, int Crisis, Politics.Route Route, int Day, int Due, Motive Motive);

public sealed class WarTable
{
    private readonly int _n;
    private readonly List<War> _wars = [];
    private readonly Dictionary<int, List<Front>> _fronts = [];
    private readonly SortedDictionary<(int War, int Country, int Enemy), (Posture Posture, int Target)> _orders = [];
    private readonly Dictionary<int, SortedDictionary<int, HeldBefore>> _taken = [];
    private readonly double[] _exhaustion;
    private readonly List<(int Payer, int Payee, double Share, int Until)> _reparations = [];
    private readonly SortedDictionary<int, double> _siege = [];
    private readonly List<WarMotion> _motions = [];
    private int _nextMotion = 1;
    private int _nextId = 1;

    internal WarTable(int countries)
    {
        _n = countries;
        _exhaustion = new double[countries];
    }

    // ---- reading ----------------------------------------------------------------------------

    public IReadOnlyList<War> All => _wars;

    public War? Find(int id) => _wars.Find(w => w.Id == id);

    /// <summary>The wars a country fights in.</summary>
    public IEnumerable<War> Of(int country) => _wars.Where(w => w.Involves(country));

    public bool AtWar(int country) => _wars.Exists(w => w.Involves(country));

    /// <summary>A war in which the two fight on opposite sides.</summary>
    public War? Between(int a, int b) => _wars.Find(w => w.Opposed(a, b));

    /// <summary>The calls to arms the country has not answered.</summary>
    public IEnumerable<(War War, CallToArms Call)> CallsTo(int country)
    {
        foreach (var w in _wars)
            foreach (var c in w.Calls)
                if (c.Country == country) yield return (w, c);
    }

    public IReadOnlyList<Front> Fronts(int war) => _fronts.TryGetValue(war, out var f) ? f : [];

    /// <summary>The fronts of one country in a war.</summary>
    public IEnumerable<Front> FrontsOf(int war, int country) => Fronts(war).Where(f => f.Has(country));

    /// <summary>What a country ordered on its front against <paramref name="enemy"/>; it presses on the nearest line unless told otherwise.</summary>
    public (Posture Posture, int Target) Order(int war, int country, int enemy)
        => _orders.TryGetValue((war, country, enemy), out var o) ? o : (Posture.Press, -1);

    /// <summary>Provinces the war took, with what they were before.</summary>
    public IReadOnlyDictionary<int, HeldBefore> Taken(int war)
        => _taken.TryGetValue(war, out var t) ? t : (IReadOnlyDictionary<int, HeldBefore>)EmptyTaken;

    private static readonly SortedDictionary<int, HeldBefore> EmptyTaken = [];

    /// <summary>True if some war now going on took this province.</summary>
    public bool TakenInWar(int province)
    {
        foreach (var t in _taken.Values)
            if (t.ContainsKey(province)) return true;
        return false;
    }

    /// <summary>Motions for war or an operation on their way.</summary>
    public IReadOnlyList<WarMotion> Motions => _motions;

    public WarMotion? MotionOf(int country) => _motions.Find(m => m.Country == country);

    /// <summary>How far the units besieging a province have got, 0..1; at 1 it changes hands (§6.16).</summary>
    public double Siege(int province) => _siege.GetValueOrDefault(province);

    /// <summary>Provinces under siege now, with their progress.</summary>
    public IReadOnlyDictionary<int, double> Sieges => _siege;

    /// <summary>War exhaustion, 0 and up: losses, occupation and time at war weigh on the people (§6.16).</summary>
    public double Exhaustion(int country) => _exhaustion[country];

    /// <summary>Reparations the country pays or gets: (payer, payee, yearly share of the payer's GDP, last day).</summary>
    public IEnumerable<(int Payer, int Payee, double Share, int Until)> ReparationsOf(int country)
        => _reparations.Where(r => r.Payer == country || r.Payee == country);

    // ---- changing ---------------------------------------------------------------------------

    internal War Add(int attacker, int defender, Demand demand, int day, IReadOnlyList<int> a, IReadOnlyList<int> b, IReadOnlyList<CallToArms> calls, bool operation = false)
    {
        var w = new War(_nextId++, attacker, defender, demand, day, a, b, null, calls) { Operation = operation };
        _wars.Add(w);
        _fronts[w.Id] = [];
        _taken[w.Id] = [];
        return w;
    }

    internal void Replace(War w) => _wars[_wars.FindIndex(x => x.Id == w.Id)] = w;

    internal void Remove(War w)
    {
        _wars.RemoveAll(x => x.Id == w.Id);
        _fronts.Remove(w.Id);
        _taken.Remove(w.Id);
        foreach (var k in _orders.Keys.Where(k => k.War == w.Id).ToList()) _orders.Remove(k);
    }

    internal void SetFronts(int war, List<Front> fronts) => _fronts[war] = fronts;

    internal void SetOrder(int war, int country, int enemy, Posture posture, int target) => _orders[(war, country, enemy)] = (posture, target);

    internal void ClearOrders(int war, int country)
    {
        foreach (var k in _orders.Keys.Where(k => k.War == war && k.Country == country).ToList()) _orders.Remove(k);
    }

    /// <summary>Remembers how a province was held before this war first took it.</summary>
    internal void RecordTaken(int war, int province, HeldBefore before) => _taken[war].TryAdd(province, before);

    internal void Forget(int war, int province) => _taken[war].Remove(province);

    internal WarMotion AddMotion(int country, int target, Demand demand, bool operation, int crisis, Politics.Route route, int day, int due, Motive motive)
    {
        var m = new WarMotion(_nextMotion++, country, target, demand, operation, crisis, route, day, due, motive);
        _motions.Add(m);
        return m;
    }

    internal void RemoveMotion(WarMotion m) => _motions.RemoveAll(x => x.Id == m.Id);

    internal void SetSiege(int province, double progress) => _siege[province] = progress;

    internal void ClearSiege(int province) => _siege.Remove(province);

    internal void ClearSieges(IEnumerable<int> keep)
    {
        var set = new HashSet<int>(keep);
        foreach (int p in _siege.Keys.Where(p => !set.Contains(p)).ToList()) _siege.Remove(p);
    }

    internal void Exhaust(int country, double delta) => _exhaustion[country] = Math.Max(0, _exhaustion[country] + delta);

    internal void AddReparation(int payer, int payee, double share, int until) => _reparations.Add((payer, payee, share, until));

    internal void PruneReparations(int day) => _reparations.RemoveAll(r => day > r.Until);

    internal void HashInto(ref StateHasher h)
    {
        h.Add(_nextId);
        foreach (var (p, v) in _siege) { h.Add(p); h.Add(v); }
        h.Add(_nextMotion);
        foreach (var m in _motions)
        {
            h.Add(m.Id); h.Add(m.Country); h.Add(m.Target); h.Add(m.Operation ? 1 : 0); h.Add(m.Crisis); h.Add(m.Due);
            h.Add((int)m.Demand.Kind); h.Add(m.Demand.Policy); h.Add(m.Demand.Level); h.Add(m.Demand.Third); h.Add(m.Demand.Claim);
        }
        foreach (var w in _wars)
        {
            h.Add(w.Id); h.Add(w.Attacker); h.Add(w.Defender); h.Add(w.Start); h.Add(w.Operation ? 1 : 0);
            h.Add((int)w.Demand.Kind); h.Add(w.Demand.Policy); h.Add(w.Demand.Level); h.Add(w.Demand.Third); h.Add(w.Demand.Claim);
            foreach (int x in w.SideA) h.Add(x);
            h.Add(-1);
            foreach (int x in w.SideB) h.Add(x);
            if (w.Offer is { } o)
            {
                h.Add(o.From); h.Add(o.Day); h.Add(o.Terms.Winner); h.Add(o.Terms.Demand ? 1 : 0); h.Add(o.Terms.Reparations);
                foreach (int p in o.Terms.Cede) h.Add(p);
            }
            foreach (var c in w.Calls) { h.Add(c.Country); h.Add(c.Side); h.Add(c.Day); }
            foreach (var f in Fronts(w.Id))
            {
                h.Add(f.A); h.Add(f.B); h.Add(f.Contacts); h.Add(f.ContestA); h.Add(f.ContestB); h.Add(f.ProgressA); h.Add(f.ProgressB);
            }
            foreach (var (p, b) in Taken(w.Id)) { h.Add(p); h.Add(b.Controller); h.Add(b.Occupier); h.Add(b.Share); }
        }
        foreach (var ((war, c, e), (p, t)) in _orders) { h.Add(war); h.Add(c); h.Add(e); h.Add((int)p); h.Add(t); }
        for (int c = 0; c < _n; c++) h.Add(_exhaustion[c]);
        foreach (var r in _reparations) { h.Add(r.Payer); h.Add(r.Payee); h.Add(r.Share); h.Add(r.Until); }
    }
}
