using System.Text.Json;
using System.Text.Json.Serialization;
using PaxMind.Core.Map;
using PaxMind.Core.People;

namespace PaxMind.Core.Diplomacy;

public enum TreatyKind
{
    /// <summary>A trade agreement or customs union: growth on both sides.</summary>
    Trade,
    /// <summary>Security cooperation or a defence pact: the armed forces like a great power's backing.</summary>
    Security,
}

/// <summary>
/// A great power without a society (TASARIM.md §9.2): the United States, Russia, the EU, China.
/// It acts through the same commands as every country, with a simple monthly brain.
/// </summary>
/// <param name="Gdp">Billion US$.</param>
/// <param name="Will">0..1: how ready it is to spend on outside affairs.</param>
/// <param name="Budget">Yearly aid for this map, billion US$.</param>
/// <param name="Interests">Per country index, 0..1: how much it matters which side the country is on.</param>
public sealed record PowerDef(int Country, double Gdp, double Strength, double Will, double Budget,
    IReadOnlyList<double> Ideology, IReadOnlyDictionary<int, double> Interests);

public sealed record StartTreaty(TreatyKind Kind, int A, int B);

public sealed record StartAid(int From, int To, double Amount);

/// <summary>
/// Starting relations between countries and great powers (game/assets/diplomacy/diplomacy.json,
/// TASARIM.md §6.14). Read-only; what changes during play lives in <see cref="DiplomacyTable"/>.
/// The actors are the playable countries and the great powers.
/// </summary>
public sealed class DiplomacyDefinition
{
    public MapDefinition Map { get; }

    /// <summary>Country indices of every actor, playable countries first, in index order.</summary>
    public IReadOnlyList<int> Actors { get; }

    public double DefaultOpinion { get; }
    public double DefaultTrust { get; }
    public double RegionBonus { get; }
    public double IdeologyWeight { get; }

    public IReadOnlyList<StartTreaty> Treaties { get; }
    public IReadOnlyList<StartAid> Aid { get; }
    public IReadOnlyList<(int From, int To)> Sanctions { get; }

    /// <summary>Index of the European Union, or -1.</summary>
    public int Eu { get; }

    public IReadOnlySet<int> EuMembers { get; }
    public IReadOnlySet<int> EuCandidates { get; }

    /// <summary>True for an EU member and for the EU itself: inside the single market and the EU's mutual defence clause.</summary>
    public bool InEu(int country) => country == Eu || EuMembers.Contains(country);

    /// <summary>A member whose government sees a country below this blocks the EU's deals and sanctions on it.</summary>
    public double EuVetoBelow { get; }

    private readonly bool[] _actor;
    private readonly PowerDef?[] _powers;
    private readonly double[] _strength;
    private readonly int[] _region;
    private readonly double[] _opinion;   // from * n + to; NaN where not written
    private readonly double[] _trust;
    private readonly Dictionary<(int Country, int Group, int Actor), double> _public = [];

    private readonly JsonElement? _crisisJson;
    private Conflict.CrisisDefinition? _crisis;

    /// <summary>The rules of crises and the territorial claims (§6.15), read once with the policies they name.</summary>
    public Conflict.CrisisDefinition Crisis(Politics.PoliticsDefinition politics)
    {
        if (_crisis is null)
        {
            var parsed = _crisisJson is { } j ? Conflict.CrisisDefinition.Parse(j, Map, politics) : Conflict.CrisisDefinition.None;
            Interlocked.CompareExchange(ref _crisis, parsed, null);
        }
        return _crisis;
    }

    private DiplomacyDefinition(MapDefinition map, DiplomacyFile f, SocietyDefinition society)
    {
        Map = map;
        _crisisJson = f.Crisis is { ValueKind: JsonValueKind.Object } cj ? cj.Clone() : null;
        int n = map.CountryCount;
        int Tag(string tag, string where) => map.TryGetCountry(tag, out var c)
            ? c.Index : throw new InvalidDataException($"{where}: unknown country '{tag}'");

        _actor = new bool[n];
        _powers = new PowerDef?[n];
        foreach (var c in map.Countries)
            _actor[c.Index] = c.Playable || c.Kind == CountryKind.Power;
        Actors = map.Countries.Where(c => _actor[c.Index]).OrderBy(c => c.Kind == CountryKind.Power).ThenBy(c => c.Index).Select(c => c.Index).ToArray();
        int Actor(string tag, string where) => _actor[Tag(tag, where)] ? Tag(tag, where)
            : throw new InvalidDataException($"{where}: '{tag}' is not a playable country or a great power");

        DefaultOpinion = f.Defaults.Opinion;
        DefaultTrust = f.Defaults.Trust;
        RegionBonus = f.Defaults.RegionBonus;
        IdeologyWeight = f.Defaults.IdeologyWeight;

        _strength = new double[n];
        Array.Fill(_strength, 0.1);
        foreach (var p in f.Powers)
        {
            int c = Actor(p.Tag, "powers");
            _powers[c] = new PowerDef(c, p.Gdp, p.Strength, p.Will, p.Budget, p.Ideology,
                p.Interests.ToDictionary(kv => Actor(kv.Key, $"powers.{p.Tag}"), kv => kv.Value));
            _strength[c] = p.Strength;
        }
        foreach (var c in map.Countries)
            if (c.Kind == CountryKind.Power && _powers[c.Index] is null)
                throw new InvalidDataException($"powers: no data for {c.Tag}");
        foreach (var (tag, s) in f.Strength) _strength[Actor(tag, "strength")] = s;

        _region = new int[n];
        Array.Fill(_region, -1);
        var regionKeys = f.Regions.Values.Distinct().Order(StringComparer.Ordinal).ToList();
        Regions = regionKeys;
        foreach (var (tag, region) in f.Regions) _region[Actor(tag, "regions")] = regionKeys.IndexOf(region);

        _opinion = new double[n * n];
        _trust = new double[n * n];
        Array.Fill(_opinion, double.NaN);
        Array.Fill(_trust, double.NaN);
        foreach (var r in f.Relations)
        {
            int a = Actor(r.From, "relations"), b = Actor(r.To, "relations");
            _opinion[a * n + b] = r.Opinion;
            _trust[a * n + b] = r.Trust;
        }

        Treaties = f.Treaties.Select(t => new StartTreaty(t.Kind switch
        {
            "trade" => TreatyKind.Trade,
            "security" => TreatyKind.Security,
            _ => throw new InvalidDataException($"treaties: unknown kind '{t.Kind}'"),
        }, Actor(t.A, "treaties"), Actor(t.B, "treaties"))).ToArray();
        Aid = f.Aid.Select(a => new StartAid(Actor(a.From, "aid"), Actor(a.To, "aid"), a.Amount)).ToArray();
        Sanctions = f.Sanctions.Select(s => (Actor(s.From, "sanctions"), Actor(s.To, "sanctions"))).ToArray();

        Eu = map.TryGetCountry("EUU", out var eu) ? eu.Index : -1;
        EuMembers = f.Eu.Members.Select(t => Actor(t, "eu.members")).ToHashSet();
        EuCandidates = f.Eu.Candidates.Select(t => Actor(t, "eu.candidates")).ToHashSet();
        EuVetoBelow = f.Eu.VetoBelow;

        foreach (var p in f.Public)
        {
            int c = Actor(p.Country, "public");
            var groups = society.For(c)?.Identities ?? throw new InvalidDataException($"public: no society data for {p.Country}");
            int g = -1;
            if (p.Group is not null)
            {
                g = groups.ToList().FindIndex(x => x.Key == p.Group);
                if (g < 0) throw new InvalidDataException($"public.{p.Country}: no identity group '{p.Group}'");
            }
            _public[(c, g, Actor(p.Actor, $"public.{p.Country}"))] = p.Value;
        }
    }

    public bool IsActor(int country) => (uint)country < (uint)_actor.Length && _actor[country];

    /// <summary>The great power's data (the USA, Russia, China, the EU), or null.</summary>
    public PowerDef? Power(int country) => _powers[country];

    public bool IsPower(int country) => _powers[country] is not null;

    /// <summary>A power that is no country on the map (the EU): no people, economy or army of its own; a <c>PowerBrain</c> runs it.</summary>
    public bool IsBloc(int country) => Map.Countries[country].Kind == CountryKind.Power;

    /// <summary>Military and political weight, 0..1.</summary>
    public double Strength(int country) => _strength[country];

    /// <summary>Keys of the regions; <see cref="Region"/> gives an index into them.</summary>
    public IReadOnlyList<string> Regions { get; }

    /// <summary>Index of the country's region (Balkans, eastern Mediterranean, Gulf), or -1.</summary>
    public int Region(int country) => _region[country];

    /// <summary>
    /// How much an actor cares what happens to another: a great power by its data; a country
    /// cares more about its own region and about the great powers.
    /// </summary>
    public double Interest(int who, int about)
    {
        if (_powers[who] is { } p) return p.Interests.TryGetValue(about, out double w) ? w : IsPower(about) ? 0.6 : 0.1;
        if (IsPower(about)) return 0.5;
        return _region[who] >= 0 && _region[who] == _region[about] ? 0.4 : 0.15;
    }

    /// <summary>The written starting opinion of one government of another, or NaN.</summary>
    public double WrittenOpinion(int from, int to) => _opinion[from * Map.CountryCount + to];

    public double WrittenTrust(int from, int to) => _trust[from * Map.CountryCount + to];

    /// <summary>The written starting view of a group (or -1: the whole country) of an actor, or NaN.</summary>
    public double WrittenPublic(int country, int group, int actor)
        => _public.TryGetValue((country, group, actor), out double v) ? v : double.NaN;

    public static DiplomacyDefinition Load(string path, MapDefinition map, SocietyDefinition society)
        => Parse(File.ReadAllText(path), map, society);

    public static DiplomacyDefinition Parse(string json, MapDefinition map, SocietyDefinition society)
    {
        var f = JsonSerializer.Deserialize<DiplomacyFile>(json, Json) ?? throw new InvalidDataException("diplomacy.json is empty");
        return new DiplomacyDefinition(map, f, society);
    }

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private sealed record DefaultsJson(double Opinion, double Trust, double RegionBonus, double IdeologyWeight);
    private sealed record PowerJson(string Tag, double Gdp, double Strength, double Will, double Budget, double[] Ideology, Dictionary<string, double> Interests);
    private sealed record EuJson(string[] Members, string[] Candidates, double VetoBelow);
    private sealed record RelationJson(string From, string To, double Opinion, double Trust);
    private sealed record TreatyJson(string Kind, string A, string B);
    private sealed record AidJson(string From, string To, double Amount);
    private sealed record SanctionJson(string From, string To);
    private sealed record PublicJson(string Country, string? Group, string Actor, double Value);

    private sealed record DiplomacyFile(
        DefaultsJson Defaults, Dictionary<string, string> Regions, List<PowerJson> Powers, Dictionary<string, double> Strength, EuJson Eu,
        List<RelationJson> Relations, List<TreatyJson> Treaties, List<AidJson> Aid, List<SanctionJson> Sanctions, List<PublicJson> Public,
        JsonElement? Crisis = null);
}
