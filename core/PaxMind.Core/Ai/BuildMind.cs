using PaxMind.Core.Buildings;
using PaxMind.Core.Commands;
using PaxMind.Core.Economy;
using PaxMind.Core.Military;

namespace PaxMind.Core.Ai;

/// <summary>
/// What a leader builds (§6.18), once a month and by the same rules as the player. It keeps
/// construction near what the budget already pays for, more when growth is poor or an election is
/// near, less in debt. Among all provinces and types it starts what returns most for the money:
/// growth, cheaper prices, revenue, and the approval of the people its power rests on, so a narrow
/// regime builds where its base lives. In danger it builds defences on the border and factories.
/// </summary>
public static class BuildMind
{
    /// <summary>Value of a lasting point of growth, of inflation, and of one point of GDP a year to the budget, in approval among the coalition.</summary>
    private const double GrowthValue = 0.04, InflationValue = 0.01;

    /// <summary>Years over which a price is spread when weighed against what the building does.</summary>
    private const double Years = 6;

    /// <summary>Value of the first level of defences on a threatened border, and of a base; and of a billion of missing kit a year.</summary>
    private const double FortValue = 0.004, BaseValue = 0.0004, KitValue = 0.003;

    /// <summary>How much a leader's own guess moves a site's value, either way: no two leaders build alike.</summary>
    private const double Quirk = 0.25;

    /// <summary>Construction the leader wants, % of GDP a year.</summary>
    public static double Target(WorldState world, int me)
    {
        var s = world.Buildings!.Definition.Settings;
        var e = world.Economy.Of(me);
        double t = s.Routine;
        if (e.Growth < world.Economy.Start(me).Growth - 1) t += 0.2;
        if (world.Politics.Definition.For(me)?.Election is not null)
        {
            int left = world.Politics.NextElectionDay(me) - world.Day;
            if (left is > 360 and < 800) t += 0.3; // what opens before the vote is remembered at it
        }
        double pressure = LeaderBrain.BudgetPressure(world, me);
        if (pressure > 1.5) t = Math.Min(t, s.Routine);
        if (pressure > 2.5) t = s.Routine / 2;
        return Math.Min(s.Capacity, t);
    }

    public static void Think(WorldState world, int me, List<Command> output)
    {
        if (world.Buildings is null || !world.Economy.Has(me) || !world.Society.Has(me)) return;
        double room = Target(world, me) - Construction.Spending(world, me);
        if (room <= 0.02) return;
        if (Best(world, me, room) is { } best) output.Add(new Build(best.Type.Key, best.Province, best.Motive));
    }

    public readonly record struct Site(BuildingType Type, int Province, double Value, Motive Motive);

    /// <summary>The site that returns most for its price among those that fit in the room left (% of GDP a year); null if none is worth it.</summary>
    public static Site? Best(WorldState world, int me, double room)
    {
        var b = world.Buildings!;
        var def = b.Definition;
        var soc = world.Society;
        var leader = world.Politics.LeaderOf(me)!;
        double gdp = Math.Max(1e-6, world.Economy.Of(me).Gdp), people = Math.Max(1, soc.Population(me));
        double pressure = LeaderBrain.BudgetPressure(world, me) * (0.5 + leader.Traits.Thrift);
        bool war = world.Wars.AtWar(me);

        // how much each part of the country counts to this ruler, against its share of the people
        int n = soc.CellsOf(me), groups = Math.Max(1, soc.IdentityCount(me));
        Span<double> cells = n <= 256 ? stackalloc double[n] : new double[n];
        Coalition.Weights(world, me, cells);
        var weight = new double[groups * 2];
        for (int i = 0; i < n; i++) weight[People.Cells.Identity(i) * 2 + (int)People.Cells.SettlementOf(i)] += cells[i];
        var (invested, share, mean) = Construction.Regions(world, me, world.Day);

        // the army's needs
        double lack = 0;
        if (world.Army is { } a && a.Has(me))
        {
            foreach (var u in a.Of(me)) lack += (1 - u.Equipment) * a.Definition.Kind(u.Kind).Price;
            lack = Math.Max(0, lack - Construction.KitCapacity(world, me));
        }
        var threats = Threats(world, me);

        // cheaper prices matter most where they rise fastest
        double prices = InflationValue * Math.Clamp(0.5 + world.Economy.Of(me).Inflation / 10, 0.5, 2.5);
        // a small country's first site may take more than its share of the budget: it has no smaller ones
        double most = room + 0.05;
        if (b.Projects(me).Count == 0 && LeaderBrain.BudgetPressure(world, me) < 1.6) most = Math.Max(most, def.Settings.ProjectRate + 1e-6);
        var busy = new int[def.Types.Count];
        foreach (var pr in b.Projects(me)) busy[pr.Type]++;

        Site? best = null;
        double bestRatio = 1;
        foreach (int p in world.Contacts.Owned(me))
        {
            if (!Construction.Works(world, p)) continue;
            double here = soc.ProvincePopulation(p) / people;
            bool border = threats.Count > 0 && (world.Map.Province(p).Neighbors.Any(q => threats.Contains(world.Provinces.Controller(q)))
                || world.Map.Province(p).Seas.Any(z => world.Map.Sea(z).Coast.Any(q => threats.Contains(world.Provinces.Controller(q)))));
            // approval per 1% of the province's output invested there
            double pleased = 0;
            for (int i = 0; i < weight.Length; i++)
            {
                if (share[i] <= 0) continue;
                double lives = soc.ProvinceIdentityShare(p, i / 2) * (i % 2 == 0 ? soc.ProvinceUrban(p) : soc.ProvinceRural(p)) / people;
                double rate = def.Settings.Invest * (def.Settings.Invest * invested[i] < def.Settings.InvestMax ? 1 : 0)
                    + (invested[i] < mean ? def.Settings.Neglect : 0);
                pleased += weight[i] * lives / share[i] * rate;
            }
            pleased *= Math.Max(0, 1 - b.Invested(p, world.Day) / def.Settings.InvestCap); // it has had its turn
            foreach (var t in def.Types)
            {
                if (war && t.Kit == 0 && t.Siege == 0) continue;
                if (Construction.Check(world, me, t, p) is not null) continue;
                var q = Construction.QuoteOf(world, me, p, t);
                if (q.Rate > most) continue;
                double percent = q.Price / gdp * 100;
                int level = b.Level(p, t.Index);
                double use = here * (GrowthValue * t.Growth - prices * t.Inflation + t.Approval)
                    + t.Revenue * def.DepositSize(p) / gdp * 100 * LeaderBrain.BudgetWeight * pressure;
                use /= (1 + 0.5 * level) * (1 + 0.25 * busy[t.Index]); // leaders spread things out
                double security = border ? FortValue * (t.Siege > 0 ? 1.0 / (1 + level) : 0) : 0;
                if (t.Refill > 0 && level == 0 && border) security += BaseValue;
                if (t.Kit > 0) security += KitValue * Math.Min(1, lack / 3) * (world.Army!.Definition.For(me)!.Industry > 0 ? 1 : 0);
                double support = t.Jobs ? pleased * Math.Min(q.Share, def.Settings.InvestCap) / 2 : 0; // it fades
                double upkeep = t.Upkeep * percent;
                double cost = (percent / Years + upkeep) * LeaderBrain.BudgetWeight * pressure;
                var rng = new Rng(Rng.Mix(leader.Perception, (ulong)(p * 64 + t.Index)));
                double value = (use + security + support) * (1 + Quirk * (2 * rng.NextFloat() - 1));
                double ratio = value / Math.Max(1e-9, cost);
                if (ratio <= bestRatio) continue;
                bestRatio = ratio;
                best = new Site(t, p, value - cost, security > use && security > support ? Motive.Security : support > use ? Motive.Support : Motive.Conviction);
            }
        }
        return best;
    }

    /// <summary>Countries it fears an attack from: at war or in a crisis with it, claiming its land, or hostile.</summary>
    private static HashSet<int> Threats(WorldState world, int me)
    {
        var set = new HashSet<int>();
        foreach (var w in world.Wars.Of(me))
            foreach (var c in world.Map.Countries)
                if (c.Playable && w.Involves(c.Index) && w.Opposed(me, c.Index)) set.Add(c.Index);
        foreach (var c in world.Crises.Involving(me)) set.Add(c.Challenger == me ? c.Target : c.Challenger);
        foreach (var c in world.Map.Countries)
            if (c.Playable && c.Index != me && world.Diplomacy.IsActor(c.Index) && world.Diplomacy.IsActor(me) && world.Diplomacy.Opinion(me, c.Index) < -0.5) set.Add(c.Index);
        return set;
    }
}
