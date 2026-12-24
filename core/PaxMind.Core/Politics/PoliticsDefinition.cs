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
    /// <summary>Seats held at the start (§6.13), or -1 where the chamber starts from vote intention.</summary>
    public int StartSeats { get; init; } = -1;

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
    ElectionRule? Election,
    Institutions Institutions);

/// <summary>What a legislature can do (§6.13).</summary>
public enum LegislatureRole
{
    /// <summary>A policy that needs a law must pass a vote here.</summary>
    Full,
    /// <summary>The chamber is heard, which takes time, but it cannot block.</summary>
    Advisory,
    /// <summary>No working chamber: everything is decided by decree.</summary>
    None,
}

/// <summary>How votes become seats.</summary>
public enum ElectoralSystem
{
    /// <summary>Seats in proportion to votes (d'Hondt), above a threshold.</summary>
    Proportional,
    /// <summary>A bonus for the winner: shares by the cube rule.</summary>
    Majoritarian,
    /// <summary>Half of the seats each way.</summary>
    Mixed,
}

/// <summary>The chamber that passes laws (§6.13).</summary>
/// <param name="Threshold">Share of the vote a bloc needs for any seat under proportional rules.</param>
/// <param name="Debate">Days from a bill's submission to its vote, or to its enactment where the chamber is only heard.</param>
public sealed record Legislature(string Name, string NameTr, int Seats, ElectoralSystem System, double Threshold, LegislatureRole Role, int Debate);

/// <summary>A body that checks laws against its own views, such as Iran's Guardian Council.</summary>
public sealed record Council(string Name, string NameTr, IReadOnlyList<double> Ideology);

/// <summary>
/// Who takes a country to war (§6.16.2): the route a declared war and a military operation take,
/// and the share of the seats either needs where it is a law.
/// </summary>
public sealed record WarPowers(Route Declare, Route Operation, double Majority)
{
    public static readonly WarPowers Executive = new(Route.Decree, Route.Decree, 0.5);
}

/// <summary>How a country makes decisions (§6.13).</summary>
/// <param name="VetoOverride">The executive may refuse a bill it did not propose; this share of seats passes it anyway. Null: no veto.</param>
public sealed record Institutions(Legislature Legislature, double? VetoOverride, Council? Council)
{
    /// <summary>A country with no working chamber: everything by decree.</summary>
    public static readonly Institutions Decree = new(new Legislature("", "", 10, ElectoralSystem.Proportional, 0, LegislatureRole.None, 30), null, null);

    public WarPowers War { get; init; } = WarPowers.Executive;
}

/// <summary>One setting of a policy: none, partial, full; low, mid, high.</summary>
/// <param name="Cost">Yearly cost at this level, % of GDP (§6.9); negative = revenue.</param>
/// <param name="Growth">Change of GDP growth at this level, points.</param>
/// <param name="Steady">How steady it keeps the money: share of the inflation above normal that wears off over years (§6.9.2).</param>
/// <param name="Jobs">The same for the unemployment above normal (§6.9.3); negative = it makes work harder to find.</param>
public sealed record PolicyLevel(string NameTr, double Cost, double Growth, IReadOnlyList<EffectSpec> Effects, double Steady = 0, double Jobs = 0);

/// <summary>A group of policies in the interface: economy, taxes, media...</summary>
public sealed record PolicyArea(string Key, string NameTr);

/// <summary>
/// A decision a government can change (§6.7, §6.13): a switch (two levels, off and on) or a
/// setting with levels. Each country starts at a level, which is the status quo; the effects of
/// another level work relative to it, so the start costs nothing and moves no one.
/// </summary>
/// <param name="Issue">Key of a common issue (§6.2); the effects are stronger where people rank it high.</param>
/// <param name="Law">True: needs a law where the legislature has full powers; false: a decree.</param>
/// <param name="Rights">0..1: how much raising it cuts rights; the courts may annul such a change.</param>
/// <param name="OnRemove">Effects added once when the level goes down: taking a benefit away hurts.</param>
/// <param name="StartIn">Start level per country index, where it differs from <paramref name="Start"/>.</param>
public sealed record Policy(
    int Index, string Key, string Name, string NameTr, string NoteTr, string Area, string Issue, bool Law, double Rights,
    IReadOnlyList<PolicyLevel> Levels, IReadOnlyList<EffectSpec> OnRemove, int Start, IReadOnlyDictionary<int, int> StartIn)
{
    /// <summary>Source key of the modifiers the policy adds.</summary>
    public string Source => "policy:" + Key;

    public string RemovedSource => "policy-removed:" + Key;

    /// <summary>True for an off/on policy.</summary>
    public bool IsSwitch => Levels.Count == 2;

    /// <summary>The level a country starts at: its status quo.</summary>
    public int StartLevel(int country) => StartIn.TryGetValue(country, out int l) ? l : Start;

    /// <summary>"Akaryakıt sübvansiyonu" for a switch, "Asgari ücret: Yüksek" for a level.</summary>
    public string LabelTr(int level) => IsSwitch ? NameTr : $"{NameTr}: {Levels[level].NameTr}";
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

    private PoliticsDefinition(MapDefinition map, CountryPolitics?[] byCountry, IReadOnlyList<Policy> policies, IReadOnlyList<PolicyArea> areas,
        IReadOnlyList<ActionDef> actions, Dictionary<string, double[][]> traitRanges, Information.SpeechDefinition speech)
    {
        Map = map;
        Speech = speech;
        _byCountry = byCountry;
        Policies = policies;
        Areas = areas;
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

    /// <summary>Addresses to the nation, channels and propaganda (§7, §8).</summary>
    public Information.SpeechDefinition Speech { get; }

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

    /// <summary>Groups of policies, in data order.</summary>
    public IReadOnlyList<PolicyArea> Areas { get; }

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
        Dictionary<string, Dictionary<string, double[]>>? LeaderTraits, List<AreaJson>? Areas, JsonElement? Speech);
    private sealed record AreaJson(string Key, string NameTr);
    private sealed record LevelJson(string NameTr, double Cost, double Growth, List<EffectJson>? Effects, double Steady = 0, double Jobs = 0);
    private sealed record LegislatureJson(string Name, string NameTr, int Seats, string System, double Threshold, string Role, int Debate);
    private sealed record VetoJson(double Override);
    private sealed record CouncilJson(string Name, string NameTr, double[] Ideology);
    private sealed record WarJson(string Declare, string Operation, double Majority);
    private sealed record InstitutionsJson(LegislatureJson Legislature, VetoJson? Veto, CouncilJson? Council, WarJson? War = null);
    private sealed record EffectJson(string Stat, double Value, double[]? Lean, Dictionary<string, List<string>>? Target, int Fade, double Lasting, string? Elite);
    private sealed record ActionJson(string Key, string Name, string NameTr, string NoteTr, string? Issue, double Cost, int Cooldown,
        bool TargetElite, Dictionary<string, double>? Power, List<EffectJson> Effects);
    private sealed record PolicyJson(string Key, string Name, string NameTr, string NoteTr, string Area, string Issue, bool Law, double Rights,
        List<LevelJson> Levels, List<EffectJson>? OnRemove, int Start, Dictionary<string, int>? StartIn);
    private sealed record NameSetJson(List<string> Male, List<string>? Female, List<string> Last);
    private sealed record EliteJson(double Power, double Loyalty);
    private sealed record LeaderJson(double[] Ideology, int[] Age, string? Origin);
    private sealed record BlocJson(string Key, string Name, string NameTr, string Role, double[] Ideology, List<string>? Appeal, int? Seats = null);
    private sealed record ElectionJson(string Next, int Term, bool Decides);
    private sealed record CountryJson(
        string Tag, string Source, string Title, string TitleTr, bool Monarch,
        Dictionary<string, double> Regime, Dictionary<string, EliteJson> Elites, LeaderJson Leader,
        string Names, double Female, List<BlocJson>? Blocs, ElectionJson? Election, InstitutionsJson? Institutions);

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
                (b.Appeal ?? []).Select(Group).ToArray()) { StartSeats = b.Seats ?? -1 }).ToList();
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

            var institutions = Institutions.Decree;
            if (c.Institutions is { } inst)
            {
                var l = inst.Legislature;
                var leg = new Legislature(l.Name, l.NameTr, l.Seats,
                    l.System switch
                    {
                        "pr" => ElectoralSystem.Proportional,
                        "majoritarian" => ElectoralSystem.Majoritarian,
                        "mixed" => ElectoralSystem.Mixed,
                        _ => throw new InvalidDataException($"politics {c.Tag}: unknown electoral system '{l.System}'"),
                    },
                    Unit("threshold", l.Threshold, 0, 0.2),
                    l.Role switch
                    {
                        "full" => LegislatureRole.Full,
                        "advisory" => LegislatureRole.Advisory,
                        "none" => LegislatureRole.None,
                        _ => throw new InvalidDataException($"politics {c.Tag}: unknown legislature role '{l.Role}'"),
                    },
                    l.Debate);
                if (leg.Seats < 10 || leg.Debate < 1) throw new InvalidDataException($"politics {c.Tag}: bad legislature");
                // a chamber with full powers needs blocs to vote; without them it can only be heard
                if (leg.Role == LegislatureRole.Full && blocs.Count < 2) leg = leg with { Role = LegislatureRole.Advisory };
                Route WarRoute(string r) => r switch
                {
                    "law" => Route.Law,
                    "consultation" => Route.Consultation,
                    "decree" => Route.Decree,
                    _ => throw new InvalidDataException($"politics {c.Tag}: unknown war route '{r}'"),
                };
                // a law needs a chamber that votes; one that is only heard is consulted instead
                Route Fit(Route r) => r == Route.Law && leg.Role != LegislatureRole.Full
                    ? leg.Role == LegislatureRole.Advisory ? Route.Consultation : Route.Decree
                    : r == Route.Consultation && leg.Role == LegislatureRole.None ? Route.Decree : r;
                institutions = new Institutions(leg, inst.Veto is { } v ? Unit("veto override", v.Override, 0.5, 1) : null,
                    inst.Council is { } k ? new Council(k.Name, k.NameTr, Ideology("council", k.Ideology)) : null)
                {
                    War = inst.War is { } wj
                        ? new WarPowers(Fit(WarRoute(wj.Declare)), Fit(WarRoute(wj.Operation)), Unit("war majority", wj.Majority, 0.5, 1))
                        : WarPowers.Executive,
                };
            }

            if (blocs.Any(b => b.StartSeats >= 0)
                && (blocs.Any(b => b.StartSeats < 0) || blocs.Sum(b => b.StartSeats) != institutions.Legislature.Seats))
                throw new InvalidDataException($"politics {c.Tag}: the camps' seats must be given for all and add up to the chamber's");

            byCountry[country.Index] = new CountryPolitics(
                country.Index, c.Source, c.Title, c.TitleTr, c.Monarch, regime,
                Array.AsReadOnly(power), Array.AsReadOnly(loyalty),
                Ideology("leader ideology", c.Leader.Ideology), c.Leader.Age[0], c.Leader.Age[1],
                c.Leader.Origin is null ? -1 : Group(c.Leader.Origin),
                new NameSet(names.Male, names.Female ?? [], names.Last),
                Unit("female", c.Female), blocs, election, institutions);
        }

        foreach (var c in map.Countries)
            if (c.Playable && byCountry[c.Index] is null)
                throw new InvalidDataException($"politics: playable country {c.Tag} is missing");

        var areas = (file.Areas ?? []).Select(a => new PolicyArea(a.Key, a.NameTr)).ToList();
        if ((file.Policies?.Count ?? 0) > 0 && areas.Count == 0) throw new InvalidDataException("politics: policies but no areas");
        static double Unit01(string what, double v) => v is >= 0 and <= 1 ? v : throw new InvalidDataException($"{what} {v} outside 0..1");
        var policies = new List<Policy>();
        foreach (var p in file.Policies ?? [])
        {
            if (policies.Any(q => q.Key == p.Key)) throw new InvalidDataException($"policy {p.Key} is listed twice");
            foreach (var s in society.Countries)
                if (!s.Opinion.Issues.Any(i => i.Key == p.Issue))
                    throw new InvalidDataException($"policy {p.Key}: issue '{p.Issue}' is missing in {map.Countries[s.Country].Tag}");
            if (p.Levels.Count < 2) throw new InvalidDataException($"policy {p.Key} needs at least two levels");
            if (areas.All(a => a.Key != p.Area)) throw new InvalidDataException($"policy {p.Key}: unknown area '{p.Area}'");
            var levels = p.Levels.Select(l => new PolicyLevel(l.NameTr, l.Cost, l.Growth,
                (l.Effects ?? []).Select(e => Effect($"policy {p.Key}", e)).ToArray(), l.Steady, l.Jobs)).ToArray();
            var startIn = new Dictionary<int, int>();
            foreach (var (tag, level) in p.StartIn ?? [])
            {
                if (!map.TryGetCountry(tag, out var sc)) throw new InvalidDataException($"policy {p.Key}: unknown country '{tag}'");
                if (level < 0 || level >= levels.Length) throw new InvalidDataException($"policy {p.Key}: no level {level}");
                startIn[sc.Index] = level;
            }
            if (p.Start < 0 || p.Start >= levels.Length) throw new InvalidDataException($"policy {p.Key}: no level {p.Start}");
            policies.Add(new Policy(policies.Count, p.Key, p.Name, p.NameTr, p.NoteTr, p.Area, p.Issue, p.Law, Unit01($"policy {p.Key} rights", p.Rights),
                levels, (p.OnRemove ?? []).Select(e => Effect($"policy {p.Key}", e)).ToArray(), p.Start, startIn));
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
        var societies = society.Countries.ToList();
        var common = societies.Count == 0 ? [] : societies[0].Opinion.Issues.Where(i => societies.All(s => s.Opinion.Issues.Any(x => x.Key == i.Key))).ToList();
        var speech = file.Speech is { ValueKind: JsonValueKind.Object } sp
            ? Information.SpeechDefinition.Parse(sp, Json, policies, common) : Information.SpeechDefinition.None;
        return new PoliticsDefinition(map, byCountry, policies, areas, actions, traits, speech);
    }

    internal static readonly Dictionary<string, string[]> AxisKeys = new()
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
