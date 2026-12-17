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
public sealed record Leader(string Name, bool Female, int AgeAtStart, IReadOnlyList<double> Ideology, int Origin, double Conviction);

/// <summary>
/// Political state of every country during play: regime settings, elites and the leader.
/// Countries without politics (off-map) have empty slots.
/// </summary>
public sealed class PoliticsTable
{
    internal readonly double[] RegimeArr;      // country * 4: elections, press, courts, coalition
    internal readonly double[] ElitePowerArr;  // country * EliteKinds; negative = no weight there
    internal readonly double[] EliteLoyaltyArr;
    private readonly Leader?[] _leaders;
    private readonly bool[] _monarch;
    private readonly bool[] _has;
    private readonly bool[] _policyOn;     // country * policy count
    private readonly int[] _policyChanged; // country * policy count: day of the last change

    /// <summary>A policy cannot be switched again sooner than this (same rule for everyone).</summary>
    public const int PolicyCooldownDays = 90;

    /// <summary>The starting data, including the policies every government can use.</summary>
    public PoliticsDefinition Definition { get; }

    internal PoliticsTable(PoliticsDefinition def, ulong seed)
    {
        Definition = def;
        var map = def.Map;
        int n = map.CountryCount;
        _policyOn = new bool[n * def.Policies.Count];
        _policyChanged = new int[n * def.Policies.Count];
        Array.Fill(_policyChanged, -PolicyCooldownDays);
        RegimeArr = new double[n * 4];
        ElitePowerArr = new double[n * PoliticsDefinition.EliteKinds];
        EliteLoyaltyArr = new double[n * PoliticsDefinition.EliteKinds];
        Array.Fill(ElitePowerArr, -1);
        _leaders = new Leader?[n];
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
            }
            // one stream per country, so a country's leader does not depend on the others
            var rng = Rng.For(seed, 0, c, purpose);
            _leaders[c] = DrawLeader(p, ref rng);
        }
    }

    private static Leader DrawLeader(CountryPolitics p, ref Rng rng)
    {
        bool female = p.Names.Female.Count > 0 && rng.Chance((float)p.FemaleChance);
        var firsts = female ? p.Names.Female : p.Names.Male;
        string first = firsts[rng.Next(firsts.Count)];
        string last = p.Names.Last[rng.Next(p.Names.Last.Count)];
        int age = p.LeaderMinAge + rng.Next(p.LeaderMaxAge - p.LeaderMinAge + 1);
        double conviction = 0.2 + rng.Next(81) / 100.0; // 0.20..1.00, drawn last so names stay as before
        return new Leader(p.Monarch ? first : $"{first} {last}", female, age, p.LeaderIdeology, p.LeaderOrigin, conviction);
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

    /// <summary>True if the country has the policy (index into <see cref="PoliticsDefinition.Policies"/>) in force.</summary>
    public bool PolicyActive(int country, int policy) => _policyOn[country * Definition.Policies.Count + policy];

    /// <summary>Day the policy last changed; negative if never.</summary>
    public int PolicyChangedDay(int country, int policy) => _policyChanged[country * Definition.Policies.Count + policy];

    /// <summary>True if the cool-down since the last change is over.</summary>
    public bool CanChangePolicy(int country, int policy, int day) => day - PolicyChangedDay(country, policy) >= PolicyCooldownDays;

    internal void SetPolicy(int country, int policy, bool on, int day)
    {
        _policyOn[country * Definition.Policies.Count + policy] = on;
        _policyChanged[country * Definition.Policies.Count + policy] = day;
    }

    internal void HashInto(ref StateHasher h)
    {
        foreach (double v in RegimeArr) h.Add(v);
        foreach (double v in ElitePowerArr) h.Add(v);
        foreach (double v in EliteLoyaltyArr) h.Add(v);
        foreach (bool on in _policyOn) h.Add(on ? 1 : 0);
        foreach (int d in _policyChanged) h.Add(d);
        foreach (var l in _leaders)
        {
            if (l is null) { h.Add(0); continue; }
            h.Add(Rng.HashName(l.Name));
            h.Add(l.AgeAtStart);
            h.Add(l.Conviction);
        }
    }
}
