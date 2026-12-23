using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Buildings;

/// <summary>What a level would cost: billion US$, % of the province's output, days, and % of GDP a year while it is built.</summary>
public readonly record struct Quote(double Price, double Share, int Days, double Rate);

/// <summary>
/// The rules of buildings (§6.18). A building works only for its owner, and only while the owner
/// holds the province: an occupied one serves neither side. Effects on the economy and on people
/// count from what worked at the start, because the starting data already holds the rest.
/// Civil buildings are priced and weighed by the province's share of the people, so the same
/// building means as much to a small country as to a large one.
/// </summary>
public static class Construction
{
    /// <summary>Source key prefix of the modifiers buildings add.</summary>
    public const string SourcePrefix = "build:";

    private const double Smallest = 0.002;

    public static bool Works(WorldState world, int province)
        => world.Provinces.Owner(province) >= 0 && world.Provinces.Owner(province) == world.Provinces.Controller(province);

    /// <summary>Levels that do their work today: 0 in an occupied province.</summary>
    public static int Working(WorldState world, int province, int type)
        => world.Buildings is { } b && Works(world, province) ? b.Level(province, type) : 0;

    /// <summary>Sum of an effect over the types, for the working levels of one province (military effects).</summary>
    public static double Local(WorldState world, int province, Func<BuildingType, double> effect)
    {
        if (world.Buildings is not { } b || !Works(world, province)) return 0;
        double v = 0;
        foreach (var t in b.Definition.Types)
        {
            double e = effect(t);
            if (e != 0) v += e * b.Level(province, t.Index);
        }
        return v;
    }

    /// <summary>The province keeps itself and its neighbours in supply by air: an airport that works, on a friendly side's land.</summary>
    public static bool Airlift(WorldState world, int province) => Local(world, province, t => t.Airlift ? 1 : 0) > 0;

    // ---- prices ----------------------------------------------------------------------------------

    /// <summary>What corruption adds to every price (0.2 = a fifth dearer), and what the contractors keep.</summary>
    public static double Markup(WorldState world, int country)
    {
        if (world.Buildings is not { } b || !world.Politics.Has(country)) return 0;
        var s = b.Definition.Settings;
        double m = s.Corruption * (1 - world.Politics.Settings(country).Courts);
        if (world.Politics.Definition.FindPolicy("anti_corruption") is { } p && world.Politics.PolicyLevel(country, p.Index) > 0) m *= s.CorruptionFight;
        return m;
    }

    private static double PeopleShare(WorldState world, int country, int province)
        => world.Society.Has(country) ? world.Society.ProvincePopulation(province) / Math.Max(1, world.Society.Population(country)) : 0;

    /// <summary>Price and time of one more level. A big project in a small economy takes longer, not more a year.</summary>
    public static Quote QuoteOf(WorldState world, int country, int province, BuildingType type)
    {
        var s = world.Buildings!.Definition.Settings;
        double gdp = Math.Max(1e-6, world.Economy.Of(country).Gdp);
        double output = gdp * PeopleShare(world, country, province);
        double price = type.PriceShare > 0 ? type.PriceShare / 100 * output
            : type.Price * (type.NeedsDeposit ? world.Buildings.Definition.DepositSize(province) : 1);
        price *= 1 + Markup(world, country);
        double days = Math.Max(type.Days, price / gdp * 100 / s.ProjectRate * 365);
        int d = (int)Math.Min(1e6, Math.Ceiling(days));
        return new Quote(price, output > 0 ? price / output * 100 : 0, d, price * 365 / d / gdp * 100);
    }

    /// <summary>
    /// Construction going on, % of GDP a year. Sites in occupied provinces spend nothing, but still
    /// take their share of the capacity (<paramref name="waiting"/>): they go on once the land is back.
    /// </summary>
    public static double Spending(WorldState world, int country, bool waiting = false)
    {
        if (world.Buildings is not { } b || !world.Economy.Has(country)) return 0;
        double sum = 0;
        foreach (var p in b.Projects(country))
            if (waiting || Works(world, p.Province)) sum += p.Yearly;
        return sum / Math.Max(1e-6, world.Economy.Of(country).Gdp) * 100;
    }

    public static string? Check(WorldState world, int country, BuildingType type, int province)
    {
        if (world.Buildings is not { } b || !world.Economy.Has(country) || !world.Society.Has(country)) return "no buildings";
        if (province < 1 || province > world.Map.ProvinceCount || world.Provinces.Owner(province) != country) return "not our province";
        if (!Works(world, province)) return "occupied";
        int most = b.Definition.Most(province, type);
        if (most == 0) return type.NeedsCoast ? "no coast" : "no deposit";
        if (b.Level(province, type.Index) >= most) return "highest level";
        if (b.Find(country, province, type.Index) is not null) return "under way";
        if (type.PriceShare > 0 && world.Society.ProvincePopulation(province) < 1) return "no people";
        var q = QuoteOf(world, country, province, type);
        if (q.Days > b.Definition.Settings.MaxDays) return "too big";
        if (Spending(world, country, waiting: true) + q.Rate > b.Definition.Settings.Capacity + 1e-9) return "no capacity";
        return null;
    }

    internal static void Start(WorldState world, int country, BuildingType type, int province, int day)
    {
        var q = QuoteOf(world, country, province, type);
        world.Buildings!.Add(country, new Project(province, type.Index, day, q.Days, q.Price, q.Share, q.Days));
    }

    // ---- what buildings do for the whole country ---------------------------------------------------

    /// <summary>A per-level effect weighed by where people live, against the start.</summary>
    private static double National(WorldState world, int country, Func<BuildingType, double> effect)
    {
        if (world.Buildings is not { } b || !world.Society.Has(country)) return 0;
        double sum = 0;
        foreach (int p in world.Contacts.Owned(country))
        {
            double people = world.Society.ProvincePopulation(p);
            if (people <= 0) continue;
            foreach (var t in b.Definition.Types)
            {
                double e = effect(t);
                if (e != 0) sum += e * (Working(world, p, t.Index) - b.BaseLevel(p, t.Index)) * people;
            }
        }
        return sum / Math.Max(1, world.Society.Population(country));
    }

    public static double GrowthOf(WorldState world, int country) => National(world, country, t => t.Growth);

    /// <summary>Inflation points against the start; negative = prices rise less.</summary>
    public static double InflationOf(WorldState world, int country) => National(world, country, t => t.Inflation);

    /// <summary>Inflation points that building everywhere to the highest level could still take off prices.</summary>
    public static double InflationRoom(WorldState world, int country)
    {
        if (world.Buildings is not { } b || !world.Society.Has(country)) return 0;
        double sum = 0;
        foreach (int p in world.Contacts.Owned(country))
            foreach (var t in b.Definition.Types)
                if (t.Inflation < 0) sum -= t.Inflation * (b.Definition.Most(p, t) - b.Level(p, t.Index)) * world.Society.ProvincePopulation(p);
        return sum / Math.Max(1, world.Society.Population(country));
    }

    /// <summary>
    /// Budget cost against the start, % of GDP a year: construction beyond what the budget already
    /// pays for, the running cost of new levels, less what new mines earn and plus what lost ones did.
    /// </summary>
    public static double CostOf(WorldState world, int country)
    {
        if (world.Buildings is not { } b || !world.Economy.Has(country) || !world.Society.Has(country)) return 0;
        var def = b.Definition;
        double gdp = Math.Max(1e-6, world.Economy.Of(country).Gdp);
        double cost = Math.Max(0, Spending(world, country) - def.Settings.Routine) + National(world, country, t => t.Upkeep * t.PriceShare);
        double bn = 0;
        foreach (int p in world.Contacts.Owned(country).Union(world.Contacts.OwnedAtStart(country)))
        {
            bool ours = world.Provinces.Owner(p) == country, before = b.StartOwner(p) == country;
            if (!ours && !before) continue;
            foreach (var t in def.Types)
            {
                if (t.Revenue == 0 && (t.PriceShare > 0 || t.Upkeep == 0)) continue;
                int more = (ours ? Working(world, p, t.Index) : 0) - (before ? b.BaseLevel(p, t.Index) : 0);
                if (more != 0) bn += more * (t.Upkeep * (t.PriceShare > 0 ? 0 : t.Price) - t.Revenue * def.DepositSize(p));
            }
        }
        return cost + bn / gdp * 100;
    }

    /// <summary>Billion US$ of army kit the country's factories can make in a year.</summary>
    public static double KitCapacity(WorldState world, int country)
    {
        if (world.Buildings is not { } b) return 0;
        double sum = 0;
        foreach (int p in world.Contacts.Owned(country))
            sum += Local(world, p, t => t.Kit);
        return sum;
    }

    // ---- how people take it ------------------------------------------------------------------------

    /// <summary>
    /// How much each part of the country (identity group × urban or rural) has seen invested where it
    /// lives lately, % of the region's yearly output, and its share of the people; and the country's
    /// average. People live in national cells (§6.1.1), so a province's people are found through its
    /// groups and its towns.
    /// </summary>
    public static (double[] Invested, double[] Share, double Mean) Regions(WorldState world, int country, int day)
    {
        var soc = world.Society;
        int groups = Math.Max(1, soc.IdentityCount(country));
        var invested = new double[groups * 2];
        var people = new double[groups * 2];
        double all = 0, sum = 0;
        foreach (int p in world.Contacts.Owned(country))
        {
            double inv = world.Buildings!.Invested(p, day);
            for (int g = 0; g < groups; g++)
            {
                double share = soc.ProvinceIdentityShare(p, g);
                for (int s = 0; s < 2; s++)
                {
                    double n = share * (s == 0 ? soc.ProvinceUrban(p) : soc.ProvinceRural(p));
                    people[g * 2 + s] += n;
                    invested[g * 2 + s] += n * inv;
                    all += n;
                    sum += n * inv;
                }
            }
        }
        for (int i = 0; i < people.Length; i++)
        {
            invested[i] = people[i] > 0 ? invested[i] / people[i] : 0;
            people[i] /= Math.Max(1, all);
        }
        return (invested, people, all > 0 ? sum / all : 0);
    }

    /// <summary>Approval a region gives for what it got, less what it resents if others got more.</summary>
    public static double Mood(BuildingSettings s, double invested, double mean)
        => Math.Min(s.InvestMax, s.Invest * invested) - Math.Min(s.InvestMax, s.Neglect * Math.Max(0, mean - invested));

    /// <summary>What buildings do to opinion, as modifiers: services, investment by region, and contracts for the business elite.</summary>
    public static List<Modifier> Felt(WorldState world, int country, int day)
    {
        var mods = new List<Modifier>();
        if (world.Buildings is not { } b || !world.Society.Has(country) || !world.Politics.Has(country)) return mods;
        var s = b.Definition.Settings;
        foreach (var t in b.Definition.Types)
        {
            if (t.Approval == 0) continue;
            double v = National(world, country, x => x == t ? x.Approval : 0);
            if (Math.Abs(v) >= Smallest)
                mods.Add(new Modifier(SourcePrefix + t.Key, t.NameTr, Stat.Approval, v, Modifier.NoLean, -1, t.Who, day, 0, 1));
        }

        var (invested, _, mean) = Regions(world, country, day);
        var groups = world.Society.Definition.For(country)!.Identities;
        for (int i = 0; i < invested.Length; i++)
        {
            double v = Mood(s, invested[i], mean);
            if (Math.Abs(v) < Smallest) continue;
            var who = CellSelector.All with { Settlement = (byte)(1 << (i % 2)) };
            string where = i % 2 == 0 ? "kent" : "kır";
            if (groups.Count > 0)
            {
                who = who with { Identity = (byte)(1 << (i / 2)) };
                where = $"{groups[i / 2].NameTr}, {where}";
            }
            string label = v >= 0 ? "Bölgeye yatırım" : "Yatırım başka bölgelere gitti";
            mods.Add(new Modifier($"{SourcePrefix}region:{i}", $"{label} ({where})", Stat.Approval, v, Modifier.NoLean, -1, who, day, 0, 1));
        }

        if (world.Politics.HasElite(country, EliteKind.Business))
        {
            double v = Math.Min(s.ContractsMax, s.Contracts * Spending(world, country) * (1 + Markup(world, country)));
            if (v >= Smallest) mods.Add(Modifier.OnElite(SourcePrefix + "contracts", "İnşaat ihaleleri", (int)EliteKind.Business, v, day, 0, 1));
        }
        return mods;
    }

    // ---- time (building system, the country's phase) -------------------------------------------------

    /// <summary>
    /// A day of work on every site whose province is held. Finished levels open after the parallel
    /// phase, because other countries read this one's roads and airports in it.
    /// </summary>
    internal static void Day(WorldState world, int country, int day)
    {
        var b = world.Buildings!;
        var list = b.Projects(country);
        for (int i = 0; i < list.Count; i++)
        {
            if (!Works(world, list[i].Province)) continue;
            if (list[i].Left > 0) b.Work(country, i);
            if (list[i].Left > 0) continue;
            var done = list[i];
            world.Defer(country, w =>
            {
                if (w.Provinces.Owner(done.Province) != country || w.Buildings!.Find(country, done.Province, done.Type) is null) return;
                w.Buildings.Finish(country, done, day);
                w.Events.Add(new WorldEvent(day, country, EventKind.BuildingFinished,
                    $"{done.Province}:{w.Buildings.Definition.Types[done.Type].Key}:{w.Buildings.Level(done.Province, done.Type)}", Motive.None));
            });
        }
    }

    internal static void Refresh(WorldState world, int country, int day)
    {
        var mods = world.Modifiers.ListOf(country);
        mods.RemoveAll(m => m.Source.StartsWith(SourcePrefix, StringComparison.Ordinal));
        mods.AddRange(Felt(world, country, day));
    }
}
