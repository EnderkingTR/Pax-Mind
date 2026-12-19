using System.Text.Json;
using PaxMind.Core.Map;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;

namespace PaxMind.Core.Politics;

/// <summary>Groups that can hold up or bring down a ruler (TASARIM.md §6.6, §4.1).</summary>
public enum EliteKind { Army, Security, Business, Clergy, Party, Tribes, Unions }

public enum BlocRole { Government, Opposition }

/// <summary>
/// How a country is ruled, as four 0..1 settings (§6.6). Labels such as "democracy" are derived
/// from these by <see cref="Regime.Label"/>; the settings can move during play.
/// </summary>
/// <param name="Elections">How free and fair elections are.</param>
/// <param name="Press">Press freedom.</param>
/// <param name="Courts">Independence of the courts.</param>
/// <param name="Coalition">Width of the winning coalition: 1 = the voters, 0 = a few families.</param>
public readonly record struct RegimeSettings(double Elections, double Press, double Courts, double Coalition);

/// <summary>A political camp: government or opposition (§6.6). Names describe, never copy real parties.</summary>
/// <param name="Ideology">Economy, values, authority on the scales of §6.2 (-1..1).</param>
/// <param name="Appeal">Identity groups (indices into the country's groups) the camp speaks to.</param>
public sealed record Bloc(string Key, string Name, string NameTr, BlocRole Role, IReadOnlyList<double> Ideology, IReadOnlyList<int> Appeal)
{
    /// <summary><see cref="Appeal"/> as one bit per identity group; 0 = the bloc speaks to everyone.</summary>
    public int AppealMask { get; } = Appeal.Aggregate(0, (m, g) => m | 1 << g);
}

/// <summary>When a country votes (§6.10).</summary>
/// <param name="Next">Date of the first election after the start.</param>
/// <param name="TermYears">Years until the following one.</param>
/// <param name="Decides">True if the vote decides who leads; false for a parliament that does not choose the leader.</param>
public sealed record ElectionRule(DateOnly Next, int TermYears, bool Decides);

/// <summary>
/// Something a ruler can do once (§6.11): a concession to an elite, a crackdown. Its effects fade;
/// it can be repeated after <see cref="Cooldown"/> days.
/// </summary>
/// <param name="Issue">Key of a common issue, or null.</param>
/// <param name="Cost">% of GDP a year, paid for one year.</param>
/// <param name="TargetsElite">True: the ruler picks an elite, and effects on <see cref="EffectSpec.TargetElite"/> reach it.</param>
/// <param name="Power">Permanent change of elite power, per <see cref="EliteKind"/>; index <see cref="PoliticsDefinition.EliteKinds"/> = the target.</param>
public sealed record ActionDef(
    int Index, string Key, string Name, string NameTr, string NoteTr, string? Issue, double Cost, int Cooldown,
    bool TargetsElite, IReadOnlyList<EffectSpec> Effects, IReadOnlyList<double> Power)
{
    /// <summary>Source key of the modifiers the action adds; with the target elite where it has one.</summary>
    public string Source(int elite) => elite >= 0 ? $"action:{Key}:{elite}" : "action:" + Key;
}

public sealed record NameSet(IReadOnlyList<string> Male, IReadOnlyList<string> Female, IReadOnlyList<string> Last);

/// <summary>Starting political structure of one country.</summary>
/// <param name="ElitePower">Per <see cref="EliteKind"/>: power 0..1, or a negative number when the kind has no weight there.</param>
/// <param name="LeaderOrigin">Identity group the leader comes from, or -1.</param>
public sealed record CountryPolitics(
    int Country,
    string Source,
    string Title,
    string TitleTr,
    bool Monarch,
    RegimeSettings Regime,
    IReadOnlyList<double> ElitePower,
    IReadOnlyList<double> EliteLoyalty,
    IReadOnlyList<double> LeaderIdeology,
    int LeaderMinAge,
    int LeaderMaxAge,
    int LeaderOrigin,
    NameSet Names,
    double FemaleChance,
    IReadOnlyList<Bloc> Blocs,
    ElectionRule? Election);

/// <summary>A decision a government can switch on or off (§6.7). Its effects become modifiers.</summary>
/// <param name="Issue">Key of a common issue (§6.2); the effects are stronger where people rank it high.</param>
/// <param name="OnRemove">Effects added once when the policy is switched off.</param>
/// <param name="Cost">Yearly cost while in force, % of GDP (§6.9).</param>
/// <param name="Growth">Change of GDP growth while in force, points.</param>
public sealed record Policy(
    int Index, string Key, string Name, string NameTr, string NoteTr, string Issue,
    IReadOnlyList<EffectSpec> Effects, IReadOnlyList<EffectSpec> OnRemove, double Cost, double Growth)
{
    /// <summary>Source key of the modifiers the policy adds.</summary>
    public string Source => "policy:" + Key;

    public string RemovedSource => "policy-removed:" + Key;
}

/// <summary>
/// Starting political structure of every playable country (game/assets/politics/politics.json).
/// Read-only; what changes during play lives in <see cref="PoliticsTable"/>.
/// </summary>
public sealed class PoliticsDefinition
{
    public const int EliteKinds = 7;

    public MapDefinition Map { get; }
    private readonly CountryPolitics?[] _byCountry;

    private readonly Dictionary<string, double[][]> _traitRanges;

    private PoliticsDefinition(MapDefinition map, CountryPolitics?[] byCountry, IReadOnlyList<Policy> policies, IReadOnlyList<ActionDef> actions,
        Dictionary<string, double[][]> traitRanges)
    {
        Map = map;
        _byCountry = byCountry;
        Policies = policies;
        Actions = actions;
        _traitRanges = traitRanges;
    }

    private static readonly string[] TraitKeys = ["risk", "populism", "patience", "thrift", "paranoia", "grudge"];

    /// <summary>
    /// The [low, high] range of each trait (in <see cref="LeaderTraits"/> order) for a leader who
    /// rose this way: the default, narrowed for a monarch, then for the way to power (§6.12).
    /// </summary>
    public double[][] TraitRanges(Rise rise, bool monarch)
    {
        var ranges = _traitRanges["default"].Select(r => r.ToArray()).ToArray();
        void Apply(string table)
        {
            if (!_traitRanges.TryGetValue(table, out var t)) return;
            for (int i = 0; i < ranges.Length; i++)
                if (t[i] is { Length: 2 } r) ranges[i] = r;
        }
        if (monarch) Apply("monarch");
        if (rise != Rise.Start) Apply(rise.ToString().ToLowerInvariant());
        return ranges;
    }

    /// <summary>One-off actions every ruler can take (§6.11), in data order.</summary>
    public IReadOnlyList<ActionDef> Actions { get; }

    public ActionDef? FindAction(string key) => Actions.FirstOrDefault(a => a.Key == key);

    /// <summary>An elite's name in Turkish, as the interface and memories write it.</summary>
    public static string EliteNameTr(EliteKind kind) => kind switch
    {
        EliteKind.Army => "Ordu",
        EliteKind.Security => "Güvenlik",
        EliteKind.Business => "İş dünyası",
        EliteKind.Clergy => "Din kurumu",
        EliteKind.Party => "İktidar partisi",
        EliteKind.Tribes => "Aşiretler",
        _ => "Sendikalar",
    };

    /// <summary>The data key of an elite kind, e.g. "army".</summary>
    public static string EliteKey(EliteKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>Policies every government can use, in data order.</summary>
    public IReadOnlyList<Policy> Policies { get; }

    public Policy? FindPolicy(string key) => Policies.FirstOrDefault(p => p.Key == key);

    public CountryPolitics? For(int country) => _byCountry[country];

    public IEnumerable<CountryPolitics> Countries => _byCountry.OfType<CountryPolitics>();

    // ---- loading -------------------------------------------------------------------------

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record FileJson(Dictionary<string, NameSetJson> Names, List<CountryJson> Countries, List<PolicyJson>? Policies, List<ActionJson>? Actions,
        Dictionary<string, Dictionary<string, double[]>>? LeaderTraits);
    private sealed record EffectJson(string Stat, double Value, double[]? Lean, Dictionary<string, List<string>>? Target, int Fade, double Lasting, string? Elite);
    private sealed record ActionJson(string Key, string Name, string NameTr, string NoteTr, string? Issue, double Cost, int Cooldown,
        bool TargetElite, Dictionary<string, double>? Power, List<EffectJson> Effects);
    private sealed record PolicyJson(string Key, string Name, string NameTr, string NoteTr, string Issue, List<EffectJson> Effects, List<EffectJson>? OnRemove, double Cost, double Growth);
    private sealed record NameSetJson(List<string> Male, List<string>? Female, List<string> Last);
    private sealed record EliteJson(double Power, double Loyalty);
    private sealed record LeaderJson(double[] Ideology, int[] Age, string? Origin);
    private sealed record BlocJson(string Key, string Name, string NameTr, string Role, double[] Ideology, List<string>? Appeal);
    private sealed record ElectionJson(string Next, int Term, bool Decides);
    private sealed record CountryJson(
        string Tag, string Source, string Title, string TitleTr, bool Monarch,
        Dictionary<string, double> Regime, Dictionary<string, EliteJson> Elites, LeaderJson Leader,
        string Names, double Female, List<BlocJson>? Blocs, ElectionJson? Election);

    /// <summary>Parses politics.json and checks it against the map and the society (identity groups).</summary>
    public static PoliticsDefinition Parse(string json, MapDefinition map, SocietyDefinition society)
    {
        if (!ReferenceEquals(society.Map, map))
            throw new ArgumentException("the society data was loaded for a different map", nameof(society));
        var file = JsonSerializer.Deserialize<FileJson>(json, Json) ?? throw new InvalidDataException("politics.json is empty");
        var byCountry = new CountryPolitics?[map.CountryCount];

        foreach (var c in file.Countries)
        {
            if (!map.TryGetCountry(c.Tag, out var country))
                throw new InvalidDataException($"politics: unknown country '{c.Tag}'");
            if (byCountry[country.Index] is not null)
                throw new InvalidDataException($"politics: {c.Tag} is listed twice");
            var groups = society.For(country.Index)?.Identities
                ?? throw new InvalidDataException($"politics {c.Tag}: the country has no society");
            int Group(string key)
            {
                int i = groups.ToList().FindIndex(g => g.Key == key);
                return i >= 0 ? i : throw new InvalidDataException($"politics {c.Tag}: unknown identity group '{key}'");
            }
            double Unit(string what, double v, double lo = 0, double hi = 1)
                => v >= lo && v <= hi ? v : throw new InvalidDataException($"politics {c.Tag}: {what} {v} outside {lo}..{hi}");
            IReadOnlyList<double> Ideology(string what, double[] v)
                => v.Length == 3 ? v.Select(x => Unit(what, x, -1, 1)).ToArray() : throw new InvalidDataException($"politics {c.Tag}: {what} needs 3 values");

            double R(string k) => c.Regime.TryGetValue(k, out var v) ? Unit($"regime {k}", v)
                : throw new InvalidDataException($"politics {c.Tag}: regime has no '{k}'");
            var regime = new RegimeSettings(R("elections"), R("press"), R("courts"), R("coalition"));

            var power = Enumerable.Repeat(-1.0, EliteKinds).ToArray();
            var loyalty = new double[EliteKinds];
            foreach (var (key, e) in c.Elites)
            {
                if (!Enum.TryParse<EliteKind>(key, ignoreCase: true, out var kind))
                    throw new InvalidDataException($"politics {c.Tag}: unknown elite '{key}'");
                power[(int)kind] = Unit($"{key} power", e.Power);
                loyalty[(int)kind] = Unit($"{key} loyalty", e.Loyalty);
            }
            if (power.All(p => p < 0)) throw new InvalidDataException($"politics {c.Tag}: no elites");

            if (c.Leader.Age.Length != 2 || c.Leader.Age[0] > c.Leader.Age[1] || c.Leader.Age[0] < 18)
                throw new InvalidDataException($"politics {c.Tag}: bad leader age range");
            if (!file.Names.TryGetValue(c.Names, out var names) || names.Male.Count == 0 || names.Last.Count == 0)
                throw new InvalidDataException($"politics {c.Tag}: unknown or empty name set '{c.Names}'");

            var blocs = (c.Blocs ?? []).Select(b => new Bloc(
                b.Key, b.Name, b.NameTr,
                b.Role switch
                {
                    "government" => BlocRole.Government,
                    "opposition" => BlocRole.Opposition,
                    _ => throw new InvalidDataException($"politics {c.Tag}: bloc {b.Key} has unknown role '{b.Role}'"),
                },
                Ideology($"bloc {b.Key}", b.Ideology),
                (b.Appeal ?? []).Select(Group).ToArray())).ToList();
            if (blocs.Count > 0 && blocs.Count(b => b.Role == BlocRole.Government) != 1)
                throw new InvalidDataException($"politics {c.Tag}: needs exactly one government bloc");
            ElectionRule? election = null;
            if (c.Election is { } el)
            {
                if (!DateOnly.TryParse(el.Next, System.Globalization.CultureInfo.InvariantCulture, out var next) || next < map.StartDate)
                    throw new InvalidDataException($"politics {c.Tag}: bad election date '{el.Next}'");
                if (el.Term < 2 || el.Term > 7) throw new InvalidDataException($"politics {c.Tag}: election term {el.Term}");
                if (blocs.Count < 2) throw new InvalidDataException($"politics {c.Tag}: an election needs at least two blocs");
                election = new ElectionRule(next, el.Term, el.Decides);
            }

            byCountry[country.Index] = new CountryPolitics(
                country.Index, c.Source, c.Title, c.TitleTr, c.Monarch, regime,
                Array.AsReadOnly(power), Array.AsReadOnly(loyalty),
                Ideology("leader ideology", c.Leader.Ideology), c.Leader.Age[0], c.Leader.Age[1],
                c.Leader.Origin is null ? -1 : Group(c.Leader.Origin),
                new NameSet(names.Male, names.Female ?? [], names.Last),
                Unit("female", c.Female), blocs, election);
        }

        foreach (var c in map.Countries)
            if (c.Playable && byCountry[c.Index] is null)
                throw new InvalidDataException($"politics: playable country {c.Tag} is missing");

        var policies = new List<Policy>();
        foreach (var p in file.Policies ?? [])
        {
            if (policies.Any(q => q.Key == p.Key)) throw new InvalidDataException($"policy {p.Key} is listed twice");
            foreach (var s in society.Countries)
                if (!s.Opinion.Issues.Any(i => i.Key == p.Issue))
                    throw new InvalidDataException($"policy {p.Key}: issue '{p.Issue}' is missing in {map.Countries[s.Country].Tag}");
            if (p.Effects.Count == 0) throw new InvalidDataException($"policy {p.Key} has no effects");
            policies.Add(new Policy(policies.Count, p.Key, p.Name, p.NameTr, p.NoteTr, p.Issue,
                p.Effects.Select(e => Effect($"policy {p.Key}", e)).ToArray(),
                (p.OnRemove ?? []).Select(e => Effect($"policy {p.Key}", e)).ToArray(), p.Cost, p.Growth));
        }
        var actions = new List<ActionDef>();
        foreach (var a in file.Actions ?? [])
        {
            if (actions.Any(q => q.Key == a.Key)) throw new InvalidDataException($"action {a.Key} is listed twice");
            if (a.Issue is not null)
                foreach (var s in society.Countries)
                    if (!s.Opinion.Issues.Any(i => i.Key == a.Issue))
                        throw new InvalidDataException($"action {a.Key}: issue '{a.Issue}' is missing in {map.Countries[s.Country].Tag}");
            var power = new double[EliteKinds + 1];
            foreach (var (k, v) in a.Power ?? [])
                power[k == "target" && a.TargetElite ? EliteKinds : (int)ParseElite($"action {a.Key}", k)] = v;
            var effects = a.Effects.Select(e => Effect($"action {a.Key}", e, a.TargetElite)).ToArray();
            if (effects.Length == 0 || a.Cooldown < 1) throw new InvalidDataException($"action {a.Key}: no effects or no cool-down");
            actions.Add(new ActionDef(actions.Count, a.Key, a.Name, a.NameTr, a.NoteTr, a.Issue, a.Cost, a.Cooldown, a.TargetElite, effects, power));
        }
        var traits = new Dictionary<string, double[][]>();
        var tables = file.LeaderTraits ?? new() { ["default"] = TraitKeys.ToDictionary(k => k, _ => new[] { 0.5, 0.5 }) };
        foreach (var (table, ranges) in tables)
        {
            var row = new double[TraitKeys.Length][];
            for (int i = 0; i < TraitKeys.Length; i++) row[i] = [];
            foreach (var (k, r) in ranges)
            {
                int i = Array.IndexOf(TraitKeys, k);
                if (i < 0 || r.Length != 2 || r[0] < 0 || r[0] > r[1] || r[1] > 1)
                    throw new InvalidDataException($"leader traits {table}: bad trait '{k}'");
                row[i] = r;
            }
            traits[table] = row;
        }
        if (!traits.TryGetValue("default", out var def) || def.Any(r => r.Length != 2))
            throw new InvalidDataException("leader traits: the default table needs every trait");
        return new PoliticsDefinition(map, byCountry, policies, actions, traits);
    }

    private static readonly Dictionary<string, string[]> AxisKeys = new()
    {
        ["age"] = ["18-29", "30-44", "45-64", "65+"],
        ["education"] = ["low", "mid", "high"],
        ["settlement"] = ["urban", "rural"],
    };

    private static EliteKind ParseElite(string where, string key)
        => Enum.TryParse<EliteKind>(key, ignoreCase: true, out var kind) && key == EliteKey(kind) ? kind
            : throw new InvalidDataException($"{where}: unknown elite '{key}'");

    private static EffectSpec Effect(string where, EffectJson e, bool targetAllowed = false)
    {
        var stat = e.Stat switch
        {
            "approval" => Stat.Approval,
            "trust" => Stat.Trust,
            "unrest" => Stat.Unrest,
            "loyalty" => Stat.Loyalty,
            _ => throw new InvalidDataException($"{where}: unknown stat '{e.Stat}'"),
        };
        int elite = -1;
        if (stat == Stat.Loyalty)
            elite = e.Elite == "target" && targetAllowed ? EffectSpec.TargetElite
                : e.Elite is null ? throw new InvalidDataException($"{where}: a loyalty effect needs an elite")
                : (int)ParseElite(where, e.Elite);
        else if (e.Elite is not null) throw new InvalidDataException($"{where}: only loyalty effects name an elite");
        var lean = e.Lean ?? [0, 0, 0];
        if (lean.Length != 3 || lean.Any(x => x < -1 || x > 1) || e.Value < -1 || e.Value > 1)
            throw new InvalidDataException($"{where}: value or lean out of range");
        if (e.Fade < 0 || e.Lasting < 0 || e.Lasting > 1) throw new InvalidDataException($"{where}: bad fade or lasting");
        byte Mask(string axis)
        {
            if (e.Target is null || !e.Target.TryGetValue(axis, out var keys)) return 0xFF;
            byte m = 0;
            foreach (var k in keys)
            {
                int i = Array.IndexOf(AxisKeys[axis], k);
                if (i < 0) throw new InvalidDataException($"{where}: unknown {axis} '{k}'");
                m |= (byte)(1 << i);
            }
            return m;
        }
        if (e.Target is not null && e.Target.Keys.Except([.. AxisKeys.Keys, "identity"]).FirstOrDefault() is { } bad)
            throw new InvalidDataException($"{where}: unknown target axis '{bad}'");
        List<string>? identities = null;
        e.Target?.TryGetValue("identity", out identities);
        return new EffectSpec(stat, e.Value, lean, Mask("age"), Mask("education"), Mask("settlement"), identities, e.Fade, e.Lasting, elite);
    }

    public static PoliticsDefinition Load(string path, MapDefinition map, SocietyDefinition society)
        => Parse(File.ReadAllText(path), map, society);
}
