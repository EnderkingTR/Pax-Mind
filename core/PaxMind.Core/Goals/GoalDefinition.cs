using System.Text.Json;

namespace PaxMind.Core.Goals;

/// <summary>What a national goal measures (TASARIM.md §5.3).</summary>
public enum GoalKind
{
    /// <summary>Output per person, above where the country was heading anyway.</summary>
    Income,
    /// <summary>A larger economy than a named country that is ahead today.</summary>
    Rival,
    Debt,
    Jobs,
    Prices,
    /// <summary>Approval, averaged over the whole term.</summary>
    Support,
    Trust,
    /// <summary>One of the country's claims: its provinces held, or the claim recognised where it has no line on the map.</summary>
    Land,
    /// <summary>All the land the country owned at the start, under its own control.</summary>
    Borders,
    /// <summary>A stronger army than a named country that is ahead today.</summary>
    Army,
    /// <summary>How the governments of the region and the great powers see the country.</summary>
    Respect,
    Treaties,
    /// <summary>Weeks at war.</summary>
    Peace,
    /// <summary>No war, no security pact with a great power, and none of them hostile.</summary>
    Neutral,
    /// <summary>What the country's arms factories can make in a year.</summary>
    Arms,
    /// <summary>Hospitals and universities where people live.</summary>
    Services,
}

/// <summary>A goal as the data writes it (tools/politics/goals_2027.toml).</summary>
/// <param name="Area">"economy", "people", "abroad" or "defence".</param>
/// <param name="NameTr">Short name; {0} is what the goal is about: a country or a claim.</param>
/// <param name="TextTr">What has to be so at the end; {0} as above.</param>
/// <param name="HelpTr">What moves it.</param>
/// <param name="TextSeaTr">For a claim with no line on the map, as is <paramref name="HelpSeaTr"/>.</param>
/// <param name="Numbers">The thresholds its measure uses.</param>
public sealed record GoalDef(int Index, string Key, GoalKind Kind, string Area, string Icon, string Tip, string NameTr, string TextTr, string HelpTr, IReadOnlyDictionary<string, double> Numbers,
    string TextSeaTr = "", string HelpSeaTr = "")
{
    public double this[string number] => Numbers[number];
}

public sealed class GoalDefinition
{
    public IReadOnlyList<GoalDef> Goals { get; }

    private GoalDefinition(IReadOnlyList<GoalDef> goals) => Goals = goals;

    public GoalDef? Find(string key) => Goals.FirstOrDefault(g => g.Key == key);

    /// <summary>The numbers each measure needs in the data.</summary>
    public static IReadOnlyList<string> NumbersOf(GoalKind kind) => kind switch
    {
        GoalKind.Income => ["suit", "margin"],
        GoalKind.Rival => ["suit", "margin", "least", "most"],
        GoalKind.Debt => ["suit", "from", "steep", "cut", "floor"],
        GoalKind.Jobs => ["suit", "from", "steep", "reach", "least"],
        GoalKind.Prices => ["suit", "from", "steep", "reach", "tighter", "least"],
        GoalKind.Support => ["suit", "low", "steep", "rise", "least", "most", "partly"],
        GoalKind.Trust => ["suit", "low", "steep", "rise"],
        GoalKind.Land => ["core", "historic", "symbolic"],
        GoalKind.Borders => ["suit", "occupied"],
        GoalKind.Army => ["suit", "least", "most"],
        GoalKind.Respect => ["suit", "steep", "rise"],
        GoalKind.Treaties => ["suit", "few", "rise", "share"],
        GoalKind.Peace => ["suit", "hostile", "partly"],
        GoalKind.Neutral => ["suit", "hostile", "partly", "cold"],
        GoalKind.Arms => ["suit", "rise", "least"],
        GoalKind.Services => ["suit", "low", "steep", "rise"],
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private sealed record GoalJson(string Key, string Measure, string Area, string Icon, string Tip, string NameTr, string TextTr, string HelpTr, Dictionary<string, double> Numbers, string? TextSeaTr = null, string? HelpSeaTr = null);

    private sealed record FileJson(List<GoalJson> Goals);

    public static GoalDefinition Parse(string json)
    {
        var file = JsonSerializer.Deserialize<FileJson>(json, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower })
            ?? throw new InvalidDataException("goals: empty");
        var goals = new List<GoalDef>();
        foreach (var g in file.Goals)
        {
            if (!Enum.TryParse<GoalKind>(g.Measure, true, out var kind)) throw new InvalidDataException($"goal {g.Key}: unknown measure '{g.Measure}'");
            if (goals.Any(x => x.Key == g.Key || x.Kind == kind)) throw new InvalidDataException($"goal {g.Key}: listed twice");
            foreach (string n in NumbersOf(kind))
                if (!g.Numbers.ContainsKey(n)) throw new InvalidDataException($"goal {g.Key}: missing number '{n}'");
            goals.Add(new GoalDef(goals.Count, g.Key, kind, g.Area, g.Icon, g.Tip, g.NameTr, g.TextTr, g.HelpTr, g.Numbers, g.TextSeaTr ?? "", g.HelpSeaTr ?? ""));
        }
        return new GoalDefinition(goals);
    }

    public static GoalDefinition Load(string path) => Parse(File.ReadAllText(path));
}
