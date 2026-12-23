using PaxMind.Core.Economy;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Diplomacy;

/// <summary>What a relation modifier pushes on (§6.14).</summary>
public enum RelationStat
{
    /// <summary>How the holder's government sees the target, -1..1.</summary>
    Opinion,
    /// <summary>How far the holder's government trusts the target's word, 0..1.</summary>
    Trust,
    /// <summary>How the holder's people (or one identity group) see the target, -1..1.</summary>
    Public,
}

/// <summary>
/// One cause of a change in how a country sees another, with its source, like a
/// <see cref="Modifiers.Modifier"/> on the people: the interface can always say why.
/// </summary>
/// <param name="Group">For <see cref="RelationStat.Public"/>: the identity group, or -1 for everyone.</param>
/// <param name="StartDay">Day it takes effect; before that it has no strength (trust built over a year).</param>
/// <param name="Fade">Days until it settles at <paramref name="Lasting"/>; 0 = it never fades.</param>
public sealed record RelationModifier(int Target, RelationStat Stat, int Group, string Source, string LabelTr,
    double Value, int StartDay, int Fade, double Lasting)
{
    public double Strength(int day)
    {
        if (day < StartDay) return 0;
        if (Fade <= 0) return 1;
        double left = Math.Max(0, 1 - (day - StartDay) / (double)Fade);
        return Lasting + (1 - Lasting) * left;
    }

    public bool Spent(int day) => Fade > 0 && Lasting <= 0 && day - StartDay >= Fade;

    /// <summary>Average strength over <paramref name="days"/> days from <paramref name="from"/>, sampled monthly.</summary>
    public double AverageStrength(int from, int days)
    {
        int samples = Math.Max(1, days / 30);
        double sum = 0;
        for (int k = 0; k < samples; k++) sum += Strength(from + (int)((k + 0.5) * days / samples));
        return sum / samples;
    }
}

/// <param name="A">The side that proposed it (or the first one in the data).</param>
public sealed record Treaty(int Id, TreatyKind Kind, int A, int B, int Day)
{
    public bool Has(int country) => A == country || B == country;

    public int Other(int country) => A == country ? B : A;
}

/// <summary>A treaty one side has offered and the other has not answered yet.</summary>
public sealed record Proposal(int Id, TreatyKind Kind, int From, int To, int Day);

/// <summary>
/// Relations between countries and great powers as they change in play (§6.14): opinions and
/// trust with their causes, treaties, offers, aid and sanctions. Commands change it; the
/// diplomacy system, running per country, changes only that country's own lists.
/// </summary>
public sealed class DiplomacyTable
{
    /// <summary>Days an offer waits for an answer.</summary>
    public const int ProposalDays = 30;

    /// <summary>Days between two statements of one country about another, and between two refused offers.</summary>
    public const int StatementCooldown = 365, RefusalCooldown = 365;

    /// <summary>Days between two offers of treaties by the same country to anyone: treaties take time to negotiate.</summary>
    public const int OfferCooldown = 365;

    /// <summary>Days before aid to the same country can change again.</summary>
    public const int AidCooldown = 180;

    public DiplomacyDefinition Definition { get; }

    private readonly WorldState _world;
    private readonly int _n;
    private readonly double[] _opinion0, _trust0;
    private readonly double[] _opinionNow, _trustNow;
    private int _cacheDay = -1;
    private bool _dirty = true;
    private readonly double[]?[] _public0;           // [country][group * n + actor]
    private readonly List<RelationModifier>[] _mods;  // by holder
    private readonly List<Treaty> _treaties = [];
    private readonly List<Proposal>[] _proposals;     // by the country asked
    private readonly double[] _aid, _aid0;            // from * n + to, billion US$ a year
    private readonly bool[] _sanction, _sanction0;
    private readonly int[] _lastStatement, _lastAid, _lastRefusal, _lastOffer;
    private readonly double[] _startCost, _startGrowth;
    private int _nextId = 1;

    internal DiplomacyTable(DiplomacyDefinition def, WorldState world)
    {
        Definition = def;
        _world = world;
        int n = _n = world.Map.CountryCount;
        _opinion0 = new double[n * n];
        _trust0 = new double[n * n];
        _opinionNow = new double[n * n];
        _trustNow = new double[n * n];
        foreach (int a in def.Actors)
            foreach (int b in def.Actors)
            {
                if (a == b) continue;
                double written = def.WrittenOpinion(a, b);
                _opinion0[a * n + b] = double.IsNaN(written) ? Derived(a, b) : written;
                double trust = def.WrittenTrust(a, b);
                _trust0[a * n + b] = double.IsNaN(trust) ? def.DefaultTrust : trust;
            }

        _public0 = new double[n][];
        foreach (int c in def.Actors)
        {
            if (!world.Society.Has(c)) continue;
            int groups = world.Society.Definition.For(c)!.IdentityCount;
            var views = _public0[c] = new double[groups * n];
            foreach (int x in def.Actors)
            {
                if (x == c) continue;
                double country = def.WrittenPublic(c, -1, x);
                if (double.IsNaN(country)) country = 0.5 * _opinion0[c * n + x];
                for (int g = 0; g < groups; g++)
                {
                    double v = def.WrittenPublic(c, g, x);
                    views[g * n + x] = double.IsNaN(v) ? country : v;
                }
            }
        }

        _mods = new List<RelationModifier>[n];
        _proposals = new List<Proposal>[n];
        for (int c = 0; c < n; c++)
        {
            _mods[c] = [];
            _proposals[c] = [];
        }
        _aid = new double[n * n];
        _sanction = new bool[n * n];
        _lastStatement = new int[n * n];
        _lastAid = new int[n * n];
        _lastRefusal = new int[n * n];
        _lastOffer = new int[n];
        Array.Fill(_lastOffer, int.MinValue / 2);
        Array.Fill(_lastStatement, int.MinValue / 2);
        Array.Fill(_lastAid, int.MinValue / 2);
        Array.Fill(_lastRefusal, int.MinValue / 2);
        foreach (var t in def.Treaties) _treaties.Add(new Treaty(_nextId++, t.Kind, t.A, t.B, int.MinValue / 2));
        foreach (var a in def.Aid) _aid[a.From * n + a.To] += a.Amount;
        foreach (var (from, to) in def.Sanctions) _sanction[from * n + to] = true;
        _aid0 = (double[])_aid.Clone();
        _sanction0 = (bool[])_sanction.Clone();

        // what the starting relations do to each economy is already in its data (§6.14)
        _startCost = new double[n];
        _startGrowth = new double[n];
        for (int c = 0; c < n; c++) (_startCost[c], _startGrowth[c]) = EconomyNow(c);
    }

    /// <summary>
    /// A starting opinion the data does not give: the same region brings countries a little
    /// closer, the distance between their leaders' views pushes them apart.
    /// </summary>
    private double Derived(int a, int b)
    {
        var def = Definition;
        double v = def.DefaultOpinion;
        if (def.Region(a) >= 0 && def.Region(a) == def.Region(b)) v += def.RegionBonus;
        var ia = Ideology(a);
        var ib = Ideology(b);
        if (ia is not null && ib is not null)
        {
            double d = 0;
            for (int k = 0; k < 3; k++) d += (ia[k] - ib[k]) * (ia[k] - ib[k]);
            v -= def.IdeologyWeight * Math.Sqrt(d);
        }
        return Math.Clamp(v, -1, 1);
    }

    private IReadOnlyList<double>? Ideology(int c)
        => Definition.Power(c) is { } p ? p.Ideology : _world.Politics.Has(c) ? _world.Politics.LeaderOf(c)!.Ideology : null;

    // ---- reading ----------------------------------------------------------------------------

    public bool IsActor(int country) => Definition.IsActor(country);

    /// <summary>
    /// Rebuilds the daily O(1) opinion and trust cache between parallel phases.
    /// Must be called sequentially (not while threads are mutating <see cref="_mods"/>).
    /// </summary>
    internal void RefreshCache()
    {
        int day = _world.Day;
        if (!_dirty && _cacheDay == day) return;
        Array.Copy(_opinion0, _opinionNow, _opinion0.Length);
        Array.Copy(_trust0, _trustNow, _trust0.Length);
        for (int h = 0; h < _n; h++)
        {
            int row = h * _n;
            var list = _mods[h];
            for (int k = 0; k < list.Count; k++)
            {
                var m = list[k];
                if (m.Stat == RelationStat.Opinion) _opinionNow[row + m.Target] += m.Value * m.Strength(day);
                else if (m.Stat == RelationStat.Trust) _trustNow[row + m.Target] += m.Value * m.Strength(day);
            }
        }
        for (int i = 0; i < _opinionNow.Length; i++)
        {
            _opinionNow[i] = Math.Clamp(_opinionNow[i], -1, 1);
            _trustNow[i] = Math.Clamp(_trustNow[i], 0, 1);
        }
        _cacheDay = day;
        _dirty = false;
    }

    /// <summary>How the government of <paramref name="from"/> sees <paramref name="to"/> today, -1..1.</summary>
    public double Opinion(int from, int to)
    {
        if (from == to) return 1;
        int idx = from * _n + to;
        if (!_dirty && _cacheDay == _world.Day) return _opinionNow[idx];
        return Math.Clamp(_opinion0[idx] + Sum(from, to, RelationStat.Opinion, -1), -1, 1);
    }

    /// <summary>How far the government of <paramref name="from"/> trusts <paramref name="to"/>, 0..1.</summary>
    public double Trust(int from, int to)
    {
        if (from == to) return 1;
        int idx = from * _n + to;
        if (!_dirty && _cacheDay == _world.Day) return _trustNow[idx];
        return Math.Clamp(_trust0[idx] + Sum(from, to, RelationStat.Trust, -1), 0, 1);
    }

    /// <summary>How one identity group of a country sees an actor today, -1..1.</summary>
    public double PublicView(int country, int group, int actor)
    {
        if (_public0[country] is not { } views || country == actor) return 0;
        return Math.Clamp(views[group * _n + actor] + Sum(country, actor, RelationStat.Public, group), -1, 1);
    }

    /// <summary>How a country's adults see an actor, weighted by group size.</summary>
    public double PublicView(int country, int actor)
    {
        if (_public0[country] is null) return 0;
        var soc = _world.Society;
        int groups = soc.Definition.For(country)!.IdentityCount;
        double sum = 0, people = 0;
        for (int g = 0; g < groups; g++)
        {
            double p = 0;
            for (int i = g * Cells.PerIdentity; i < (g + 1) * Cells.PerIdentity; i++) p += soc.People(country, i);
            sum += p * PublicView(country, g, actor);
            people += p;
        }
        return people > 0 ? sum / people : 0;
    }

    private double Sum(int holder, int target, RelationStat stat, int group)
    {
        double sum = 0;
        int day = _world.Day;
        foreach (var m in _mods[holder])
            if (m.Target == target && m.Stat == stat && (stat != RelationStat.Public || m.Group < 0 || m.Group == group))
                sum += m.Value * m.Strength(day);
        return sum;
    }

    /// <summary>The causes behind how <paramref name="holder"/> sees <paramref name="target"/>, strongest first.</summary>
    public IEnumerable<(string Source, string LabelTr, double Effect)> Reasons(int holder, int target, RelationStat stat)
    {
        int day = _world.Day;
        return _mods[holder].Where(m => m.Target == target && m.Stat == stat)
            .GroupBy(m => m.Source)
            .Select(g => (g.Key, g.First().LabelTr, g.Sum(m => m.Value * m.Strength(day))))
            .Where(x => Math.Abs(x.Item3) >= 0.005)
            .OrderByDescending(x => Math.Abs(x.Item3));
    }

    /// <summary>The opinion the data starts with, before any cause.</summary>
    public double StartOpinion(int from, int to) => _opinion0[from * _n + to];

    public IReadOnlyList<RelationModifier> ModifiersOf(int holder) => _mods[holder];

    public IReadOnlyList<Treaty> Treaties => _treaties;

    /// <summary>The treaties by country, in the order they were signed; worked out again when one is signed or ends.</summary>
    [Saves.Derived]
    private sealed class TreatyIndex(List<Treaty> all, int countries)
    {
        private readonly ILookup<int, Treaty> _by = all.SelectMany(t => new[] { (t.A, t), (t.B, t) }).Where(x => x.Item1 < countries).ToLookup(x => x.Item1, x => x.t);

        public IEnumerable<Treaty> Of(int country) => _by[country];
    }

    private TreatyIndex? _treatyIndex;

    internal void Reindex() => _treatyIndex = null;

    public IEnumerable<Treaty> TreatiesOf(int country) => (_treatyIndex ??= new TreatyIndex(_treaties, _n)).Of(country);

    public Treaty? TreatyBetween(TreatyKind kind, int a, int b) => TreatiesOf(a).FirstOrDefault(t => t.Kind == kind && t.Other(a) == b);

    public Treaty? FindTreaty(int id) => _treaties.FirstOrDefault(t => t.Id == id);

    /// <summary>Offers waiting for this country's answer.</summary>
    public IReadOnlyList<Proposal> ProposalsTo(int country) => _proposals[country];

    public IEnumerable<Proposal> ProposalsFrom(int country) => _proposals.SelectMany(p => p).Where(p => p.From == country);

    public Proposal? FindProposal(int id) => _proposals.SelectMany(p => p).FirstOrDefault(p => p.Id == id);

    /// <summary>Yearly aid, billion US$.</summary>
    public double Aid(int from, int to) => _aid[from * _n + to];

    public double StartAid(int from, int to) => _aid0[from * _n + to];

    public bool Sanctions(int from, int to) => _sanction[from * _n + to];

    public bool StartSanctions(int from, int to) => _sanction0[from * _n + to];

    public double AidGiven(int country)
    {
        double sum = 0;
        for (int to = 0; to < _n; to++) sum += _aid[country * _n + to];
        return sum;
    }

    public double AidReceived(int country)
    {
        double sum = 0;
        for (int from = 0; from < _n; from++) sum += _aid[from * _n + country];
        return sum;
    }

    public bool CanStatement(int from, int to, int day) => day - _lastStatement[from * _n + to] >= StatementCooldown;

    public bool CanOffer(int from, int day) => day - _lastOffer[from] >= OfferCooldown;

    /// <summary>Day of the last statement of <paramref name="from"/> about <paramref name="to"/>, or a day long before the start.</summary>
    public int LastStatement(int from, int to) => _lastStatement[from * _n + to];

    public bool CanChangeAid(int from, int to, int day) => day - _lastAid[from * _n + to] >= AidCooldown;

    /// <summary>True while a refusal (or an EU veto) keeps <paramref name="from"/> from offering <paramref name="to"/> again.</summary>
    public bool RecentlyRefused(int from, int to, int day) => day - _lastRefusal[from * _n + to] < RefusalCooldown;

    /// <summary>Economic size, billion US$: the great power's data or the country's GDP at the start.</summary>
    public double Gdp(int country)
        => _world.Economy.Has(country) ? _world.Economy.Start(country).Gdp : Definition.Power(country)?.Gdp ?? 10;

    /// <summary>How much of the economic tie between two countries is the other's: 0..1.</summary>
    public double Weight(int country, int other) => Gdp(other) / (Gdp(other) + Gdp(country));

    /// <summary>Growth points a trade treaty brings, per unit of the partner's weight.</summary>
    public const double TradeGrowth = 0.1;

    /// <summary>The most all trade treaties together can add, and all sanctions together can take, in growth points.</summary>
    public const double TradeMost = 3, SanctionMost = 4;

    /// <summary>Growth points lost to a great power's sanctions per unit of its weight; a country's sanctions do half.</summary>
    public const double SanctionGrowth = 1.5;

    /// <summary>Growth points a sanctioning country loses per unit of the target's weight.</summary>
    public const double SanctionSelfGrowth = 0.2;

    /// <summary>
    /// What a country's relations do to its economy today, against what they did at the start:
    /// cost in % of GDP (aid given minus aid received) and growth points (trade, sanctions).
    /// </summary>
    public (double Cost, double Growth) EconomicEffects(int country)
    {
        var (cost, growth) = EconomyNow(country);
        return (cost - _startCost[country], growth - _startGrowth[country]);
    }

    private (double Cost, double Growth) EconomyNow(int c)
    {
        if (!Definition.IsActor(c) || Definition.IsBloc(c)) return (0, 0);
        double gdp = Gdp(c);
        double cost = (AidGiven(c) - AidReceived(c)) / gdp * 100;
        double trade = 0, sanctions = 0;
        foreach (var t in TreatiesOf(c))
            if (t.Kind == TreatyKind.Trade) trade += TradeGrowth * Weight(c, t.Other(c));
        foreach (int x in Definition.Actors)
        {
            if (_sanction[x * _n + c]) sanctions += SanctionGrowth * Weight(c, x) * (Definition.IsPower(x) ? 1 : 0.5);
            if (_sanction[c * _n + x]) sanctions += SanctionSelfGrowth * Weight(c, x);
        }
        // the first partners matter most: what is closed by many was mostly closed by the first few
        static double Most(double sum, double most) => most * (1 - Math.Exp(-sum / most));
        return (cost, Most(trade, TradeMost) - Most(sanctions, SanctionMost));
    }

    // ---- changing (commands, and the diplomacy system for its own country) ------------------

    internal void Add(int holder, RelationModifier m)
    {
        _mods[holder].Add(m);
        _dirty = true;
    }

    internal int RemoveSource(int holder, string source)
    {
        int removed = _mods[holder].RemoveAll(m => m.Source == source);
        if (removed > 0) _dirty = true;
        return removed;
    }

    internal void Prune(int holder, int day) => _mods[holder].RemoveAll(m => m.Spent(day));

    internal int NewId() => _nextId++;

    /// <param name="id">The offer's id: the treaty keeps it, so the offer's effects carry its name.</param>
    internal Treaty AddTreaty(TreatyKind kind, int a, int b, int day, int id)
    {
        var t = new Treaty(id, kind, a, b, day);
        _treaties.Add(t);
        Reindex();
        return t;
    }

    internal void RemoveTreaty(Treaty t)
    {
        _treaties.Remove(t);
        Reindex();
    }

    internal Proposal AddProposal(TreatyKind kind, int from, int to, int day)
    {
        var p = new Proposal(_nextId++, kind, from, to, day);
        _proposals[to].Add(p);
        return p;
    }

    internal void RemoveProposal(Proposal p) => _proposals[p.To].Remove(p);

    internal void SetAid(int from, int to, double amount, int day)
    {
        _aid[from * _n + to] = amount;
        _lastAid[from * _n + to] = day;
    }

    internal void SetSanction(int from, int to, bool on) => _sanction[from * _n + to] = on;

    internal void RecordStatement(int from, int to, int day) => _lastStatement[from * _n + to] = day;

    internal void RecordRefusal(int from, int to, int day) => _lastRefusal[from * _n + to] = day;

    internal void RecordOffer(int from, int day) => _lastOffer[from] = day;

    internal void HashInto(ref StateHasher h)
    {
        h.Add(_nextId);
        for (int c = 0; c < _n; c++)
        {
            h.Add(_mods[c].Count);
            foreach (var m in _mods[c])
            {
                h.Add(m.Target); h.Add((int)m.Stat); h.Add(m.Group); h.Add(Rng.HashName(m.Source));
                h.Add(m.Value); h.Add(m.StartDay); h.Add(m.Fade); h.Add(m.Lasting);
            }
            h.Add(_proposals[c].Count);
            foreach (var p in _proposals[c]) { h.Add(p.Id); h.Add((int)p.Kind); h.Add(p.From); h.Add(p.Day); }
        }
        foreach (int d in _lastOffer) h.Add(d);
        h.Add(_treaties.Count);
        foreach (var t in _treaties) { h.Add(t.Id); h.Add((int)t.Kind); h.Add(t.A); h.Add(t.B); h.Add(t.Day); }
        for (int i = 0; i < _aid.Length; i++)
        {
            if (_aid[i] != 0) { h.Add(i); h.Add(_aid[i]); }
            if (_sanction[i]) h.Add(-i - 1);
            h.Add(_lastStatement[i]); h.Add(_lastAid[i]); h.Add(_lastRefusal[i]);
        }
    }
}
