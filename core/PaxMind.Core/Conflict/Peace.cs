using System.Globalization;
using PaxMind.Core.Commands;

namespace PaxMind.Core.Conflict;

/// <summary>What one article of a peace is about (§6.16.4).</summary>
public enum ArticleKind
{
    /// <summary>The giver gives way on what the war is about: the defender meets the demand, the attacker drops it.</summary>
    Goal,
    /// <summary>The giver hands over a province: held by the other side and claimed by it.</summary>
    Cede,
    /// <summary>The giver pays reparations, 1..3 steps of its GDP a year.</summary>
    Pay,
    /// <summary>The giver meets a further demand, of the kinds a crisis knows.</summary>
    Demand,
}

/// <summary>One article of a peace: what <paramref name="Giver"/> (a main side) gives the other.</summary>
/// <param name="Value">The province, or the step of the reparations.</param>
public sealed record PeaceArticle(int Giver, ArticleKind Kind, int Value = 0, Demand? Demand = null);

/// <summary>The articles of a peace; either side may give. None at all is a white peace.</summary>
public sealed record PeaceTerms(IReadOnlyList<PeaceArticle> Articles)
{
    public static readonly PeaceTerms White = new([]);

    public bool IsWhite => Articles.Count == 0;
}

/// <summary>
/// The peace table (§6.16.4): which articles may be put on it, what each is worth, and what an
/// offer adds up to. The same for the player and the AI (rule 7).
/// </summary>
public static class Peace
{
    /// <summary>Below this, a peace has no winner.</summary>
    public const double Even = 0.03;

    private static WarSettings S(WorldState world) => world.Crises.Definition.War!;

    // ---- what may be on the table --------------------------------------------------------------

    /// <summary>Every article <paramref name="giver"/> could be asked for today: the goal, provinces, reparations, further demands.</summary>
    public static List<PeaceArticle> Options(WorldState world, War w, int giver)
    {
        int taker = w.Enemy(giver);
        var list = new List<PeaceArticle> { new(giver, ArticleKind.Goal) };
        if (!w.Operation)
            foreach (int p in Wars.Cedable(world, w, taker))
                if (p != GoalLand(world, w)) list.Add(new(giver, ArticleKind.Cede, p));
        for (int i = 1; i <= 3; i++) list.Add(new(giver, ArticleKind.Pay, i));
        foreach (var d in Crises.DemandsOn(world, taker, giver))
            if (!IsGoal(w, giver, d) && Claims.LandOf(world, d) == 0 && Crises.CheckDemandKind(world, taker, giver, d) is null)
                list.Add(new(giver, ArticleKind.Demand, 0, d));
        return list;
    }

    /// <summary>The province the war itself is about, or 0: it goes with the goal article.</summary>
    private static int GoalLand(WorldState world, War w)
        => Claims.LandOf(world, w.Demand.Kind == DemandKind.Renounce ? w.Demand with { Kind = DemandKind.Recognise } : w.Demand);

    /// <summary>True if the demand is what the war is about already: that is the goal article.</summary>
    private static bool IsGoal(War w, int giver, Demand d)
        => d.Claim >= 0 ? d.Claim == w.Demand.Claim
            : giver == w.Defender && d.Kind == w.Demand.Kind && d.Policy == w.Demand.Policy && d.Third == w.Demand.Third;

    /// <summary>Why these terms may not be put on the table by <paramref name="from"/>, or null.</summary>
    public static string? Check(WorldState world, War w, int from, PeaceTerms t)
    {
        if (!w.IsMain(from)) return "only the main sides make peace";
        int payers = 0, goals = 0;
        var seen = new HashSet<(ArticleKind, int, int, int, int)>();
        foreach (var a in t.Articles)
        {
            if (!w.IsMain(a.Giver)) return "only the main sides give";
            int taker = w.Enemy(a.Giver);
            switch (a.Kind)
            {
                case ArticleKind.Goal:
                    if (++goals > 1) return "only one side gives way on the goal";
                    break;
                case ArticleKind.Cede:
                    if (w.Operation) return "an operation takes no land";
                    if (a.Value == GoalLand(world, w) || !Wars.Cedable(world, w, taker).Contains(a.Value)) return "that province may not be handed over";
                    if (!seen.Add((a.Kind, a.Value, 0, 0, 0))) return "the same article twice";
                    break;
                case ArticleKind.Pay:
                    if (a.Value is < 1 or > 3) return "reparations are 1 to 3";
                    if (++payers > 1) return "only one side pays";
                    break;
                default:
                    if (a.Demand is not { } d) return "no such demand";
                    if (Claims.LandOf(world, d) > 0) return "land is asked for as a province, once held";
                    if (IsGoal(w, a.Giver, d)) return "that is what the war is about";
                    if (Crises.CheckDemandKind(world, taker, a.Giver, d) is { } why) return why;
                    // a claim is settled once, whoever gives way on it
                    if (!seen.Add((a.Kind, d.Claim >= 0 ? -1 : a.Giver, d.Policy, d.Third, d.Claim))) return "the same article twice";
                    break;
            }
        }
        foreach (int side in new[] { w.Attacker, w.Defender })
            if (t.Articles.Count(a => a.Kind == ArticleKind.Demand && a.Giver == side) > S(world).PeaceExtra) return "too many further demands";
        return null;
    }

    // ---- what it is worth ----------------------------------------------------------------------

    /// <summary>What an article is worth to the side that gets it, in the units of <see cref="Wars.Score"/>.</summary>
    public static double Worth(WorldState world, War w, PeaceArticle a)
    {
        switch (a.Kind)
        {
            case ArticleKind.Goal:
            {
                int land = w.Operation ? 0 : GoalLand(world, w);
                if (land > 0 && world.Provinces.Owner(land) == a.Giver)
                    return 0.4 * Crises.Stake(world, w.Demand) + Worth(world, w, new(a.Giver, ArticleKind.Cede, land));
                return a.Giver == w.Defender || w.Demand.Kind is DemandKind.Recognise or DemandKind.Renounce
                    ? 0.4 * Crises.Stake(world, w.Demand) : 0.05;
            }
            case ArticleKind.Cede:
            {
                double pop = 0;
                foreach (int p in world.Contacts.Owned(a.Giver)) pop += world.Society.ProvincePopulation(p);
                return 0.1 + 3 * world.Society.ProvincePopulation(a.Value) / Math.Max(1, pop);
            }
            case ArticleKind.Pay:
                return 0.08 * a.Value;
            default:
                return 0.4 * Crises.Stake(world, a.Demand!);
        }
    }

    /// <summary>What the terms are worth to <paramref name="country"/>'s side: what it gets less what it gives.</summary>
    public static double ValueFor(WorldState world, War w, PeaceTerms t, int country)
    {
        int side = w.SideOf(country);
        double v = 0;
        foreach (var a in t.Articles) v += a.Giver == side ? -Worth(world, w, a) : Worth(world, w, a);
        return v;
    }

    /// <summary>The main side that comes out ahead, or -1 for an even peace.</summary>
    public static int Winner(WorldState world, War w, PeaceTerms t)
    {
        double v = ValueFor(world, w, t, w.Attacker);
        return v > Even ? w.Attacker : v < -Even ? w.Defender : -1;
    }

    /// <summary>
    /// The most <paramref name="side"/> could ever get from this war: the goal, all the land it
    /// claims whether held yet or not, full reparations and the weightiest further demands.
    /// Fighting on past this brings nothing.
    /// </summary>
    public static double Potential(WorldState world, War w, int side)
    {
        int giver = w.Enemy(side);
        double v = Worth(world, w, new(giver, ArticleKind.Goal)) + Worth(world, w, new(giver, ArticleKind.Pay, 3));
        if (!w.Operation)
        {
            double pop = 0, claimed = 0;
            int count = 0;
            foreach (var p in world.Contacts.Owned(giver).Select(world.Map.Province))
            {
                double people = world.Society.ProvincePopulation(p.Id);
                pop += people;
                if (!p.Playable || p.Id == world.Crises.Definition.Capital(giver) || Wars.ClaimOn(world, side, p.Id) is not { Cede: true }) continue;
                claimed += people;
                count++;
            }
            v += 0.1 * count + 3 * claimed / Math.Max(1, pop);
        }
        return v + Options(world, w, giver).Where(a => a.Kind == ArticleKind.Demand).Select(a => Worth(world, w, a))
            .OrderDescending().Take(S(world).PeaceExtra).Sum();
    }

    /// <summary>
    /// The best terms for <paramref name="me"/> that are worth no more to it than
    /// <paramref name="limit"/>, the most the other side is thought to grant: the goal first, then
    /// land, money and further demands. Below zero it is <paramref name="me"/> that gives, as
    /// little as covers it. Null if nothing it could give is enough.
    /// </summary>
    public static PeaceTerms? Within(WorldState world, War w, int me, double limit)
    {
        int giver = limit >= 0 ? w.Enemy(me) : me;
        double left = Math.Abs(limit);
        var options = Options(world, w, giver).Select((a, i) => (A: a, V: Worth(world, w, a), I: i))
            .OrderBy(x => x.A.Kind).ThenByDescending(x => x.V).ThenBy(x => x.I).ToList();
        if (limit < 0)
        {
            // one article that covers it, the cheapest; otherwise the weightiest until it is covered
            var one = options.Where(x => x.V >= left).OrderBy(x => x.V).ThenBy(x => x.I).FirstOrDefault();
            if (one.A is not null) return new([one.A]);
            options = [.. options.OrderByDescending(x => x.V).ThenBy(x => x.I)];
        }
        var terms = new List<PeaceArticle>();
        int extra = 0;
        bool paid = false;
        foreach (var (a, v, _) in options)
        {
            if (limit < 0 ? left <= 0 : v > left) continue;
            if (a.Kind == ArticleKind.Pay && paid) continue;
            if (a.Kind == ArticleKind.Demand && extra >= S(world).PeaceExtra) continue;
            terms.Add(a);
            left -= v;
            if (a.Kind == ArticleKind.Pay) paid = true;
            if (a.Kind == ArticleKind.Demand) extra++;
        }
        return limit < 0 && left > 1e-9 ? null : new(terms);
    }

    // ---- as text, for commands and news ----------------------------------------------------------

    /// <summary>"KOS:goal", "KOS:cede:12", "KOS:pay:2" or "KOS:do:Policy:defence_spending:1".</summary>
    public static string Key(WorldState world, War w, PeaceArticle a)
    {
        string giver = world.Map.Countries[a.Giver].Tag;
        switch (a.Kind)
        {
            case ArticleKind.Goal: return $"{giver}:goal";
            case ArticleKind.Cede: return string.Create(CultureInfo.InvariantCulture, $"{giver}:cede:{a.Value}");
            case ArticleKind.Pay: return string.Create(CultureInfo.InvariantCulture, $"{giver}:pay:{a.Value}");
            default:
                var m = MakeDemand.From(world, a.Giver, a.Demand!);
                return string.Create(CultureInfo.InvariantCulture, $"{giver}:do:{m.Kind}:{m.Key}:{m.Level}");
        }
    }

    /// <summary>Reads <see cref="Key"/> back; null if it makes no sense.</summary>
    public static PeaceArticle? Parse(WorldState world, string? key)
    {
        var p = (key ?? "").Split(':');
        if (p.Length < 2 || !world.Map.TryGetCountry(p[0], out var giver)) return null;
        int Int(int i) => p.Length > i && int.TryParse(p[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : -1;
        return p[1] switch
        {
            "goal" => new(giver.Index, ArticleKind.Goal),
            "cede" => new(giver.Index, ArticleKind.Cede, Int(2)),
            "pay" => new(giver.Index, ArticleKind.Pay, Int(2)),
            "do" when p.Length == 5 && Enum.TryParse<DemandKind>(p[2], out var kind) && Enum.IsDefined(kind)
                && new MakeDemand(p[0], kind, p[3], Int(4)).Resolve(world) is { } d => new(giver.Index, ArticleKind.Demand, 0, d),
            _ => null,
        };
    }

    /// <summary>A whole peace from its keys, or null if one makes no sense.</summary>
    public static PeaceTerms? Read(WorldState world, IReadOnlyList<string>? keys)
    {
        var list = new List<PeaceArticle>();
        foreach (var key in keys ?? [])
        {
            if (Parse(world, key) is not { } a) return null;
            list.Add(a);
        }
        return new(list);
    }

    /// <summary>"white" or "WINNER:goal:provinces:reparations:demands", for news; "-" where no one comes out ahead.</summary>
    public static string TermsKey(WorldState world, War w, PeaceTerms t)
    {
        if (t.IsWhite) return "white";
        int winner = Winner(world, w, t);
        int N(ArticleKind k) => t.Articles.Count(a => a.Kind == k);
        return $"{(winner < 0 ? "-" : world.Map.Countries[winner].Tag)}:{N(ArticleKind.Goal)}:{N(ArticleKind.Cede)}:{N(ArticleKind.Pay)}:{N(ArticleKind.Demand)}";
    }
}
