namespace PaxMind.Core.Politics;

/// <summary>Names for a set of <see cref="RegimeSettings"/>; for the interface only, rules read the settings.</summary>
public enum RegimeLabel
{
    Democracy,
    FlawedDemocracy,
    CompetitiveAuthoritarian,
    ClosedAuthoritarian,
    MilitaryAuthoritarian,
    TheocraticAuthoritarian,
    ConstitutionalMonarchy,
    LimitedMonarchy,
    AbsoluteMonarchy,
}

public static class Regime
{
    /// <summary>
    /// The label a country's settings and elites add up to (§6.6). Monarchy comes from the
    /// country's data; army or clergy rule from the power of those elites.
    /// </summary>
    public static RegimeLabel Label(RegimeSettings r, bool monarch, double armyPower, double clergyPower)
    {
        if (monarch)
            return r.Elections >= 0.6 ? RegimeLabel.ConstitutionalMonarchy
                 : r.Elections >= 0.3 ? RegimeLabel.LimitedMonarchy
                 : RegimeLabel.AbsoluteMonarchy;
        if (r.Elections < 0.5 && clergyPower >= 0.7) return RegimeLabel.TheocraticAuthoritarian;
        if (r.Elections < 0.3 && armyPower >= 0.9) return RegimeLabel.MilitaryAuthoritarian;
        if (r.Elections >= 0.8 && r.Press >= 0.55 && r.Courts >= 0.55) return RegimeLabel.Democracy;
        if (r.Elections >= 0.6) return RegimeLabel.FlawedDemocracy;
        if (r.Elections >= 0.3) return RegimeLabel.CompetitiveAuthoritarian;
        return RegimeLabel.ClosedAuthoritarian;
    }
}

/// <summary>A fictional leader drawn at game start (§6.6, rule 5: never a living real leader).</summary>
/// <param name="Name">Full name, or the first name alone for a monarch (shown after the title).</param>
/// <param name="AgeAtStart">Age on the scenario start date.</param>
/// <param name="Origin">Identity group the leader comes from, or -1.</param>
/// <param name="Conviction">0..1: how much the leader acts on its own views rather than on what is popular.</param>
/// <param name="Traits">Personality (§6.12).</param>
/// <param name="Rise">How the leader came to power.</param>
/// <param name="Perception">Seed of the leader's misjudgements: how it over- or underrates each decision (§6.12).</param>
/// <param name="Since">Day the leader took office; 0 for those who ruled at the start.</param>
public sealed record Leader(string Name, bool Female, int AgeAtStart, IReadOnlyList<double> Ideology, int Origin, double Conviction,
    LeaderTraits Traits, Rise Rise = Rise.Start, ulong Perception = 0, int Since = 0);

/// <summary>Outcome of one election (§6.10). Shares are per bloc and add up to 1.</summary>
/// <param name="Votes">What people voted.</param>
/// <param name="Announced">The official result: the votes, bent towards the government where elections are not free.</param>
/// <param name="Turnout">Share of adults who voted.</param>
/// <param name="Changed">True if the government changed hands.</param>
public sealed record ElectionResult(int Day, IReadOnlyList<double> Votes, IReadOnlyList<double> Announced, double Turnout,
    int Winner, int GovernmentBefore, bool Changed);

/// <summary>
/// Political state of every country during play: regime settings, elites and the leader.
/// Countries without politics (off-map) have empty slots.
/// </summary>
public sealed class PoliticsTable
{
    internal readonly double[] RegimeArr;      // country * 4: elections, press, courts, coalition
    internal readonly double[] ElitePowerArr;  // country * EliteKinds; negative = no weight there
    internal readonly double[] EliteLoyaltyArr;
    internal readonly double[] EliteBaseArr;   // loyalty without modifiers; where loyalty returns to
    private readonly int[] _actionDay;          // (country * actions + action) * (EliteKinds + 1) + elite, or slot EliteKinds when untargeted
    private readonly Leader?[] _leaders;
    private readonly bool[] _monarch;
    private readonly bool[] _has;
    private readonly int[] _policyLevel;   // country * policy count
    private readonly int[][] _seats;        // per country, per bloc
    private readonly List<Bill>[] _bills;   // per country, by id
    private readonly int[] _nextBill;
    private readonly int[] _policyChanged; // country * policy count: day of the last change
    private readonly int[] _policyLocked;  // country * policy count: day until which a commitment holds it (§6.15)
    private readonly int[] _government;    // bloc in power, or -1 where no blocs are modelled
    internal readonly double[][][] BlocViewArr;  // [country][bloc]: where the bloc stands now, three axes (§6.19)
    internal readonly double[][][] BlocShiftArr; // how far lost elections have moved it; wears off
    private readonly int[] _nextElection;  // day, or int.MaxValue
    private readonly ElectionResult?[] _lastElection;

    /// <summary>A policy cannot be switched again sooner than this (same rule for everyone).</summary>
    public const int PolicyCooldownDays = 90;

    /// <summary>The starting data, including the policies every government can use.</summary>
    public PoliticsDefinition Definition { get; }

    internal PoliticsTable(PoliticsDefinition def, ulong seed)
    {
        Definition = def;
        var map = def.Map;
        int n = map.CountryCount;
        _policyLevel = new int[n * def.Policies.Count];
        for (int c = 0; c < n; c++)
            foreach (var p in def.Policies) _policyLevel[c * def.Policies.Count + p.Index] = p.StartLevel(c);
        _seats = new int[n][];
        BlocViewArr = new double[n][][];
        BlocShiftArr = new double[n][][];
        for (int c = 0; c < n; c++)
        {
            BlocViewArr[c] = def.For(c)?.Blocs.Select(b => b.Ideology.ToArray()).ToArray() ?? [];
            BlocShiftArr[c] = BlocViewArr[c].Select(_ => new double[3]).ToArray();
        }
        _bills = new List<Bill>[n];
        _nextBill = new int[n];
        for (int c = 0; c < n; c++)
        {
            _seats[c] = new int[def.For(c)?.Blocs.Count ?? 0];
            _bills[c] = [];
        }
        _policyChanged = new int[n * def.Policies.Count];
        Array.Fill(_policyChanged, -PolicyCooldownDays);
        _policyLocked = new int[n * def.Policies.Count];
        RegimeArr = new double[n * 4];
        ElitePowerArr = new double[n * PoliticsDefinition.EliteKinds];
        EliteLoyaltyArr = new double[n * PoliticsDefinition.EliteKinds];
        EliteBaseArr = new double[n * PoliticsDefinition.EliteKinds];
        Array.Fill(ElitePowerArr, -1);
        _actionDay = new int[n * def.Actions.Count * (PoliticsDefinition.EliteKinds + 1)];
        Array.Fill(_actionDay, int.MinValue / 2);
        _leaders = new Leader?[n];
        _government = new int[n];
        Array.Fill(_government, -1);
        _nextElection = new int[n];
        Array.Fill(_nextElection, int.MaxValue);
        _lastElection = new ElectionResult?[n];
        _monarch = new bool[n];
        _has = new bool[n];
        ulong purpose = Rng.HashName("leader");
        foreach (var p in def.Countries)
        {
            int c = p.Country;
            _has[c] = true;
            _monarch[c] = p.Monarch;
            RegimeArr[c * 4] = p.Regime.Elections;
            RegimeArr[c * 4 + 1] = p.Regime.Press;
            RegimeArr[c * 4 + 2] = p.Regime.Courts;
            RegimeArr[c * 4 + 3] = p.Regime.Coalition;
            for (int k = 0; k < PoliticsDefinition.EliteKinds; k++)
            {
                ElitePowerArr[c * PoliticsDefinition.EliteKinds + k] = p.ElitePower[k];
                EliteLoyaltyArr[c * PoliticsDefinition.EliteKinds + k] = p.EliteLoyalty[k];
                EliteBaseArr[c * PoliticsDefinition.EliteKinds + k] = p.EliteLoyalty[k];
            }
            // one stream per country, so a country's leader does not depend on the others
            var rng = Rng.For(seed, 0, c, purpose);
            _leaders[c] = DrawLeader(def, p, p.LeaderIdeology, p.LeaderOrigin, Rise.Start, ref rng);
            for (int b = 0; b < p.Blocs.Count; b++)
                if (p.Blocs[b].Role == BlocRole.Government) _government[c] = b;
            if (p.Election is { } e) _nextElection[c] = e.Next.DayNumber - map.StartDate.DayNumber;
        }
    }

    internal static Leader DrawLeader(PoliticsDefinition def, CountryPolitics p, IReadOnlyList<double> ideology, int origin, Rise rise, ref Rng rng)
    {
        bool female = p.Names.Female.Count > 0 && rng.Chance((float)p.FemaleChance);
        var firsts = female ? p.Names.Female : p.Names.Male;
        string first = firsts[rng.Next(firsts.Count)];
        string last = p.Names.Last[rng.Next(p.Names.Last.Count)];
        int age = p.LeaderMinAge + rng.Next(p.LeaderMaxAge - p.LeaderMinAge + 1);
        double conviction = 0.2 + rng.Next(81) / 100.0; // 0.20..1.00, drawn last so names stay as before
        // traits after conviction, so names and conviction stay as before
        var ranges = def.TraitRanges(rise, p.Monarch);
        Span<double> t = stackalloc double[LeaderTraits.Count];
        for (int i = 0; i < t.Length; i++) t[i] = ranges[i][0] + (ranges[i][1] - ranges[i][0]) * rng.Next(101) / 100.0;
        var traits = new LeaderTraits(t[0], t[1], t[2], t[3], t[4], t[5]);
        return new Leader(p.Monarch ? first : $"{first} {last}", female, age, ideology, origin, conviction, traits, rise, rng.NextU64());
    }

    public bool Has(int country) => _has[country];

    public bool Monarch(int country) => _monarch[country];

    public RegimeSettings Settings(int country)
        => new(RegimeArr[country * 4], RegimeArr[country * 4 + 1], RegimeArr[country * 4 + 2], RegimeArr[country * 4 + 3]);

    public RegimeLabel Label(int country)
        => Regime.Label(Settings(country), _monarch[country], ElitePower(country, EliteKind.Army), ElitePower(country, EliteKind.Clergy));

    /// <summary>True if this kind of elite has political weight in the country.</summary>
    public bool HasElite(int country, EliteKind kind) => ElitePowerArr[country * PoliticsDefinition.EliteKinds + (int)kind] >= 0;

    /// <summary>Power 0..1 of an elite; 0 where it has no weight.</summary>
    public double ElitePower(int country, EliteKind kind)
        => Math.Max(0, ElitePowerArr[country * PoliticsDefinition.EliteKinds + (int)kind]);

    /// <summary>Loyalty 0..1 of an elite to the ruler; 0 where it has no weight.</summary>
    public double EliteLoyalty(int country, EliteKind kind)
        => HasElite(country, kind) ? EliteLoyaltyArr[country * PoliticsDefinition.EliteKinds + (int)kind] : 0;

    public Leader? LeaderOf(int country) => _leaders[country];

    /// <summary>Loyalty an elite returns to when nothing pushes it.</summary>
    public double EliteBaseLoyalty(int country, EliteKind kind) => EliteBaseArr[country * PoliticsDefinition.EliteKinds + (int)kind];

    internal void SetElite(int country, EliteKind kind, double power, double loyalty, double baseLoyalty)
    {
        int i = country * PoliticsDefinition.EliteKinds + (int)kind;
        if (ElitePowerArr[i] < 0) return;
        ElitePowerArr[i] = Math.Clamp(power, 0.02, 1);
        EliteLoyaltyArr[i] = Math.Clamp(loyalty, 0, 1);
        EliteBaseArr[i] = Math.Clamp(baseLoyalty, 0, 1);
    }

    internal void SetLoyalty(int country, EliteKind kind, double loyalty)
        => EliteLoyaltyArr[country * PoliticsDefinition.EliteKinds + (int)kind] = Math.Clamp(loyalty, 0, 1);

    internal void SetRegime(int country, RegimeSettings r)
    {
        RegimeArr[country * 4] = Math.Clamp(r.Elections, 0, 1);
        RegimeArr[country * 4 + 1] = Math.Clamp(r.Press, 0, 1);
        RegimeArr[country * 4 + 2] = Math.Clamp(r.Courts, 0, 1);
        RegimeArr[country * 4 + 3] = Math.Clamp(r.Coalition, 0.02, 1);
    }

    private int ActionSlot(int country, int action, int elite)
        => (country * Definition.Actions.Count + action) * (PoliticsDefinition.EliteKinds + 1) + (elite < 0 ? PoliticsDefinition.EliteKinds : elite);

    /// <summary>Day the action (on this elite, or -1) was last taken; far in the past if never.</summary>
    public int ActionDay(int country, int action, int elite) => _actionDay[ActionSlot(country, action, elite)];

    /// <summary>True if the cool-down since the action was last taken (on the same elite) is over.</summary>
    public bool CanTakeAction(int country, int action, int elite, int day)
        => day - ActionDay(country, action, elite) >= Definition.Actions[action].Cooldown;

    internal void RecordAction(int country, int action, int elite, int day) => _actionDay[ActionSlot(country, action, elite)] = day;

    /// <summary>Yearly cost (% of GDP) of the actions still being paid for: each costs for one year.</summary>
    public double ActionCost(int country, int day)
    {
        double cost = 0;
        foreach (var a in Definition.Actions)
            for (int e = -1; e < PoliticsDefinition.EliteKinds; e++)
                if (day - ActionDay(country, a.Index, e) < 365) cost += a.Cost;
        return cost;
    }

    /// <summary>What a bloc stands for today (economy, values, authority); it follows its voters over the years.</summary>
    public IReadOnlyList<double> BlocViews(int country, int bloc) => BlocViewArr[country][bloc];

    /// <summary>A new ruler; see <see cref="Systems.Rulers.Install"/>. Bloc -1 = none (rule by the army).</summary>
    internal void ReplaceRuler(int country, int bloc, Leader leader)
    {
        _government[country] = bloc;
        _leaders[country] = leader;
    }

    /// <summary>Moves the next election (a junta suspends it, a revolution calls one).</summary>
    internal void SetNextElection(int country, int day) => _nextElection[country] = day;

    /// <summary>Index of the bloc in power, or -1 where no blocs are modelled.</summary>
    public int GovernmentBloc(int country) => _government[country];

    /// <summary>Day of the next election, or int.MaxValue if the country holds none.</summary>
    public int NextElectionDay(int country) => _nextElection[country];

    public ElectionResult? LastElection(int country) => _lastElection[country];

    internal void RecordElection(int country, ElectionResult result, int nextDay)
    {
        _lastElection[country] = result;
        _nextElection[country] = nextDay;
    }

    /// <summary>The level a policy (index into <see cref="PoliticsDefinition.Policies"/>) is at in a country.</summary>
    public int PolicyLevel(int country, int policy) => _policyLevel[country * Definition.Policies.Count + policy];

    /// <summary>True if the policy is above its lowest level: a switch that is on.</summary>
    public bool PolicyActive(int country, int policy) => PolicyLevel(country, policy) > 0;

    /// <summary>Seats per bloc in the legislature (§6.13); empty where no blocs are modelled.</summary>
    public IReadOnlyList<int> Seats(int country) => _seats[country];

    internal void SetSeats(int country, int[] seats) => _seats[country] = seats;

    /// <summary>Bills and decrees on their way, oldest first.</summary>
    public IReadOnlyList<Bill> Bills(int country) => _bills[country];

    /// <summary>The bill on a policy that is on its way, if any: one at a time per policy.</summary>
    public Bill? PendingBill(int country, int policy) => _bills[country].Find(b => b.Policy == policy);

    internal Bill AddBill(int country, int policy, int level, int proposer, Route route, int day, int due, Motive motive, double misjudged)
    {
        var bill = new Bill(++_nextBill[country], policy, level, proposer, route, day, due, BillStage.Pending, motive, misjudged);
        _bills[country].Add(bill);
        return bill;
    }

    internal void ReplaceBill(int country, Bill bill) => _bills[country][_bills[country].FindIndex(b => b.Id == bill.Id)] = bill;

    internal void RemoveBill(int country, int id) => _bills[country].RemoveAll(b => b.Id == id);

    /// <summary>Day the policy last changed; negative if never.</summary>
    public int PolicyChangedDay(int country, int policy) => _policyChanged[country * Definition.Policies.Count + policy];

    /// <summary>True if the cool-down since the last change is over.</summary>
    public bool CanChangePolicy(int country, int policy, int day)
        => day - PolicyChangedDay(country, policy) >= PolicyCooldownDays && day >= PolicyLockedUntil(country, policy);

    /// <summary>Day until which the country is bound to keep the policy where it is: a demand it gave in to (§6.15), or 0.</summary>
    public int PolicyLockedUntil(int country, int policy) => _policyLocked[country * Definition.Policies.Count + policy];

    internal void LockPolicy(int country, int policy, int until) => _policyLocked[country * Definition.Policies.Count + policy] = until;

    internal void SetPolicy(int country, int policy, int level, int day)
    {
        _policyLevel[country * Definition.Policies.Count + policy] = level;
        _policyChanged[country * Definition.Policies.Count + policy] = day;
    }

    internal void HashInto(ref StateHasher h)
    {
        foreach (double v in RegimeArr) h.Add(v);
        foreach (double v in ElitePowerArr) h.Add(v);
        foreach (double v in EliteLoyaltyArr) h.Add(v);
        foreach (double v in EliteBaseArr) h.Add(v);
        foreach (int d in _actionDay) h.Add(d);
        foreach (int l in _policyLevel) h.Add(l);
        foreach (var seats in _seats)
            foreach (int s in seats) h.Add(s);
        foreach (var bills in _bills)
        {
            h.Add(bills.Count);
            foreach (var b in bills)
            {
                h.Add(b.Id);
                h.Add(b.Policy);
                h.Add(b.Level);
                h.Add(b.Proposer);
                h.Add(b.Due);
                h.Add((int)b.Stage);
            }
        }
        foreach (int d in _policyChanged) h.Add(d);
        foreach (int d in _policyLocked) h.Add(d);
        foreach (int g in _government) h.Add(g);
        foreach (var arr in (double[][][][])[BlocViewArr, BlocShiftArr])
            foreach (var blocs in arr)
                foreach (var b in blocs)
                    foreach (double v in b) h.Add(v);
        foreach (int d in _nextElection) h.Add(d);
        foreach (var r in _lastElection)
        {
            if (r is null) { h.Add(-1); continue; }
            h.Add(r.Day);
            h.Add(r.Winner);
            foreach (double v in r.Announced) h.Add(v);
        }
        foreach (var l in _leaders)
        {
            if (l is null) { h.Add(0); continue; }
            h.Add(Rng.HashName(l.Name));
            h.Add(l.AgeAtStart);
            h.Add(l.Conviction);
            foreach (double v in l.Ideology) h.Add(v);
            for (int i = 0; i < LeaderTraits.Count; i++) h.Add(l.Traits[i]);
            h.Add(l.Perception);
        }
    }
}
