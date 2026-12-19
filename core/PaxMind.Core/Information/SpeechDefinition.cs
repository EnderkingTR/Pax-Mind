using System.Text.Json;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Information;

/// <summary>A news channel (§7.1), in <see cref="MediaChannel"/> order.</summary>
/// <param name="Control">How the state's grip on it is made up: press freedom (policy -1) and media policies, weights adding to 1.</param>
/// <param name="ShutdownCut">Share of its reach lost while internet shutdowns are in force.</param>
/// <param name="Foreign">How well a foreign operation can use it, 0..1: face-to-face networks are hard to build from abroad.</param>
public sealed record ChannelDef(string Key, string NameTr, IReadOnlyList<(int Policy, double Weight)> Control, double ShutdownCut, double Foreign);

/// <summary>The tone of an address (§8): unifying speaks to everyone a little, polarising rallies the base and costs elsewhere.</summary>
public sealed record ToneDef(string Key, string NameTr, double Value, double LeanScale, double Outsiders);

/// <summary>Who an address is for; identity groups are added per country.</summary>
public sealed record AudienceDef(string Key, string NameTr, CellSelector Target);

/// <summary>What the leader says about a topic, and which way the ideology axes take it.</summary>
public sealed record StanceDef(string Key, string NameTr, string TextTr, IReadOnlyList<double> Lean);

/// <summary>A topic of an address: one of the common issues.</summary>
public sealed record TopicDef(string Key, string NameTr, IReadOnlyList<StanceDef> Stances);

/// <param name="Credibility">Change of credibility.</param>
/// <param name="Approval">Approval among the audience of the address.</param>
public sealed record PromiseOutcome(double Credibility, double Approval, int Fade);

/// <summary>Propaganda operations (§7.2).</summary>
public sealed record OperationSettings(
    int MaxPerIssuer, double Cost, double Approval, double PublicView, double[] Education,
    double CounterStrength, double CounterPressClosed, double ExposureBase, double ExposureCounter, int Cooldown,
    double ExposedOpinion, double ExposedTrust, double ExposedPublic, double ExposedRally);

/// <summary>Addresses to the nation, channels and propaganda as the data defines them (speech_2027.toml).</summary>
public sealed class SpeechDefinition
{
    public int Cooldown { get; private init; } = 30;
    public int RepeatDays { get; private init; } = 180;
    public int Fade { get; private init; } = 120;
    public double CredibilityStart { get; private init; } = 0.6;
    public double PromiseBoost { get; private init; } = 1.4;
    public int PromiseDays { get; private init; } = 365;
    public int PromiseMax { get; private init; } = 3;
    public PromiseOutcome Kept { get; private init; } = new(0.08, 0.02, 180);
    public PromiseOutcome Broken { get; private init; } = new(-0.15, -0.035, 365);

    public IReadOnlyList<ChannelDef> Channels { get; private init; } = [];
    public IReadOnlyList<ToneDef> Tones { get; private init; } = [];
    public IReadOnlyList<AudienceDef> Audiences { get; private init; } = [];
    public IReadOnlyList<TopicDef> Topics { get; private init; } = [];
    public OperationSettings Operations { get; private init; } = null!;

    public int TopicIndex(string key) => IndexOf(Topics, t => t.Key == key);

    public int ToneIndex(string key) => IndexOf(Tones, t => t.Key == key);

    public int ChannelIndex(string key) => IndexOf(Channels, c => c.Key == key);

    private static int IndexOf<T>(IReadOnlyList<T> list, Func<T, bool> match)
    {
        for (int i = 0; i < list.Count; i++)
            if (match(list[i])) return i;
        return -1;
    }

    /// <summary>An empty definition for data without addresses (old files, tests of other parts).</summary>
    public static readonly SpeechDefinition None = new();

    // ---- loading -------------------------------------------------------------------------

    private sealed record OutcomeJson(double Credibility, double Approval, int Fade);
    private sealed record SettingsJson(int Cooldown, int RepeatDays, int Fade, double CredibilityStart, double PromiseBoost, int PromiseDays,
        int PromiseMax, OutcomeJson Kept, OutcomeJson Broken);
    private sealed record ChannelJson(string Key, string NameTr, Dictionary<string, double>? Control, double ShutdownCut, double Foreign);
    private sealed record ToneJson(string Key, string NameTr, double Value, double LeanScale, double Outsiders);
    private sealed record AudienceJson(string Key, string NameTr, Dictionary<string, List<string>>? Target);
    private sealed record StanceJson(string Key, string NameTr, string TextTr, double[] Lean);
    private sealed record TopicJson(string Key, string NameTr, List<StanceJson> Stances);
    private sealed record OperationsJson(int MaxPerIssuer, double Cost, double Approval, double PublicView, Dictionary<string, double> Education,
        Dictionary<string, double> Counter, Dictionary<string, double> Exposure, int Cooldown, Dictionary<string, double> Exposed);
    private sealed record FileJson(SettingsJson Settings, List<ChannelJson> Channels, List<ToneJson> Tones, List<AudienceJson> Audiences,
        List<TopicJson> Topics, OperationsJson Operations);

    internal static SpeechDefinition Parse(JsonElement element, JsonSerializerOptions options, IReadOnlyList<Policy> policies, IReadOnlyList<Issue> commonIssues)
    {
        var f = element.Deserialize<FileJson>(options) ?? throw new InvalidDataException("speech: empty");
        if (f.Channels.Count != CountryOpinion.ChannelCount)
            throw new InvalidDataException($"speech: needs {CountryOpinion.ChannelCount} channels");
        var channels = f.Channels.Select(c => new ChannelDef(c.Key, c.NameTr,
            (c.Control ?? []).Select(kv => (kv.Key == "press" ? -1
                : policies.FirstOrDefault(p => p.Key == kv.Key)?.Index ?? throw new InvalidDataException($"speech channel {c.Key}: unknown policy '{kv.Key}'"),
                kv.Value)).ToArray(), c.ShutdownCut, c.Foreign)).ToArray();
        var audiences = f.Audiences.Select(a => new AudienceDef(a.Key, a.NameTr, Selector($"audience {a.Key}", a.Target))).ToArray();
        var topics = f.Topics.Select(t =>
        {
            if (!commonIssues.Any(i => i.Key == t.Key)) throw new InvalidDataException($"speech topic {t.Key}: not a common issue");
            if (t.Stances.Count < 2 || t.Stances.Any(s => s.Lean.Length != 3)) throw new InvalidDataException($"speech topic {t.Key}: bad stances");
            return new TopicDef(t.Key, t.NameTr, t.Stances.Select(s => new StanceDef(s.Key, s.NameTr, s.TextTr, s.Lean)).ToArray());
        }).ToArray();
        var o = f.Operations;
        double Get(Dictionary<string, double> d, string k, string where)
            => d.TryGetValue(k, out var v) ? v : throw new InvalidDataException($"speech operations.{where}: missing {k}");
        var s = f.Settings;
        return new SpeechDefinition
        {
            Cooldown = s.Cooldown,
            RepeatDays = s.RepeatDays,
            Fade = s.Fade,
            CredibilityStart = s.CredibilityStart,
            PromiseBoost = s.PromiseBoost,
            PromiseDays = s.PromiseDays,
            PromiseMax = s.PromiseMax,
            Kept = new PromiseOutcome(s.Kept.Credibility, s.Kept.Approval, s.Kept.Fade),
            Broken = new PromiseOutcome(s.Broken.Credibility, s.Broken.Approval, s.Broken.Fade),
            Channels = channels,
            Tones = f.Tones.Select(t => new ToneDef(t.Key, t.NameTr, t.Value, t.LeanScale, t.Outsiders)).ToArray(),
            Audiences = audiences,
            Topics = topics,
            Operations = new OperationSettings(o.MaxPerIssuer, o.Cost, o.Approval, o.PublicView,
                [Get(o.Education, "low", "education"), Get(o.Education, "mid", "education"), Get(o.Education, "high", "education")],
                Get(o.Counter, "strength", "counter"), Get(o.Counter, "press_closed", "counter"),
                Get(o.Exposure, "base", "exposure"), Get(o.Exposure, "counter", "exposure"), o.Cooldown,
                Get(o.Exposed, "opinion", "exposed"), Get(o.Exposed, "trust", "exposed"), Get(o.Exposed, "public", "exposed"), Get(o.Exposed, "rally", "exposed")),
        };
    }

    private static CellSelector Selector(string where, Dictionary<string, List<string>>? target)
    {
        byte Mask(string axis)
        {
            if (target is null || !target.TryGetValue(axis, out var keys)) return 0xFF;
            byte m = 0;
            foreach (var k in keys)
            {
                int i = Array.IndexOf(PoliticsDefinition.AxisKeys[axis], k);
                if (i < 0) throw new InvalidDataException($"{where}: unknown {axis} '{k}'");
                m |= (byte)(1 << i);
            }
            return m;
        }
        return new CellSelector(Mask("age"), Mask("education"), Mask("settlement"), 0xFF);
    }
}
