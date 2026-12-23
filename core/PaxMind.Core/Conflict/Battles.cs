using PaxMind.Core.Military;

namespace PaxMind.Core.Conflict;

/// <summary>
/// The fighting of each day (§6.16), after the parallel phase. Where units of two sides at war
/// stand in one province, they fight: each side's force by its units, supply, the ground and
/// outside help; both bleed by the other's pressure, and a worn unit falls back to its side's
/// land, or is lost if it is cut off. Where only the enemy of the province's holder stands, it
/// besieges the province and takes it in time. The same for the player and the AI (rule 7).
/// </summary>
public static class Battles
{
    internal static void Day(WorldState world, int day, Rng rng)
    {
        if (world.Army is not { } army || Wars.Settings(world) is not { } ws) return;
        var s = army.Definition.Army;
        var prov = world.Provinces;
        var wars = world.Wars;
        var at = new SortedDictionary<int, List<Unit>>();
        for (int c = 0; c < world.Map.CountryCount; c++)
            foreach (var u in army.Of(c))
            {
                u.InBattle = false;
                if (!at.TryGetValue(u.Location, out var list)) at[u.Location] = list = [];
                list.Add(u);
            }
        army.SetManned(at.Where(x => prov.Controller(x.Key) is >= 0 and var c && x.Value.Exists(u => !Moves.Hostile(world, u.Country, c))).Select(x => x.Key));
        if (wars.All.Count == 0)
        {
            wars.ClearSieges([]);
            return;
        }
        var supplied = new Dictionary<int, bool[]>();
        bool Fed(Unit u)
        {
            if (!supplied.TryGetValue(u.Country, out var f)) supplied[u.Country] = f = Armies.Supplied(world, u.Country);
            return f[u.Location];
        }
        var lost = new SortedDictionary<int, double>();
        var sieged = new List<int>();
        var battles = new SortedSet<int>();
        var fights = new List<(int Province, int Holder, List<Unit> Hostile, List<Unit> Friendly)>();
        foreach (var (p, list) in at)
        {
            if (world.Map.IsSea(p))
            {
                AtSea(world, p, list, lost);
                continue;
            }
            int holder = prov.Controller(p);
            if (holder < 0) continue;
            var hostile = list.Where(u => Moves.Hostile(world, u.Country, holder)).ToList();
            if (hostile.Count == 0) continue;
            var friendly = list.Where(u => Moves.Friendly(world, u.Country, holder)
                && hostile.Exists(h => Moves.Hostile(world, h.Country, u.Country))).ToList();
            if (friendly.Count > 0)
            {
                fights.Add((p, holder, hostile, friendly));
                battles.Add(p);
            }
            else sieged.Add(p);
        }
        foreach (var (p, holder, hostile, friendly) in fights)
            Fight(world, p, holder, hostile, friendly, Fed, day, lost, rng);
        // the worn fall back, or are lost if cut off
        foreach (var (p, _, hostile, friendly) in fights)
            foreach (var u in hostile.Concat(friendly))
            {
                if (!Armies.Worn(s, u, Armies.MoraleCap(world, u.Country))) continue;
                if (!Moves.Retreat(world, u, day, battles)) Destroy(world, u, p, day, lost);
            }
        foreach (var (c, men) in lost)
        {
            if (men <= 0) continue;
            world.Society.Bury(c, men * s.Killed);
            wars.Exhaust(c, s.CasualtyExhaustion * men / Math.Max(1, army.Men(c) + men));
        }
        bool moved = false;
        foreach (int p in sieged) moved |= Siege(world, p, at[p], Fed, day);
        wars.ClearSieges(sieged);
        if (moved)
            foreach (var w in wars.All) wars.SetFronts(w.Id, Wars.BuildFronts(world, w));
    }

    /// <summary>
    /// Units at sea cannot fight back (§6.16.6): off a coast the enemy holds they lose men and
    /// heart every day, the more of that coast is the enemy's.
    /// </summary>
    private static void AtSea(WorldState world, int zone, List<Unit> list, SortedDictionary<int, double> lost)
    {
        var s = world.Army!.Definition.Army;
        var coast = world.Map.Sea(zone).Coast;
        if (coast.Length == 0) return;
        foreach (var u in list)
        {
            if (!world.Wars.AtWar(u.Country)) continue;
            int hostile = coast.Count(q => Moves.Hostile(world, u.Country, world.Provinces.Controller(q)));
            if (hostile == 0) continue;
            double loss = u.Men * s.SeaLoss * hostile / coast.Length;
            u.Men -= loss;
            u.Morale = Math.Max(0, u.Morale - s.SeaLoss * hostile / coast.Length);
            lost[u.Country] = lost.GetValueOrDefault(u.Country) + loss;
        }
    }

    /// <summary>The war in which <paramref name="x"/> fights <paramref name="y"/>, the oldest first.</summary>
    private static War? WarOf(WorldState world, int x, int y)
    {
        foreach (var w in world.Wars.All)
            if (w.Opposed(x, y)) return w;
        return null;
    }

    /// <summary>The country with the most units' strength in a group, ties to the lower index.</summary>
    private static int Lead(WorldState world, List<Unit> units)
    {
        var def = world.Army!.Definition;
        return units.GroupBy(u => u.Country)
            .Select(g => (Country: g.Key, Power: g.Sum(u => Armies.UnitPower(def, u))))
            .OrderByDescending(x => x.Power).ThenBy(x => x.Country).First().Country;
    }

    /// <summary>
    /// What outside help adds to a side in a battle: members of the war with no army of their own
    /// (the great powers), as a share of the side's main country's strength, less what the other
    /// side's air defence stops; at most <see cref="ArmySettings.HelpCap"/>.
    /// </summary>
    public static double Help(WorldState world, War w, int side, double enemyCover)
    {
        var s = world.Army!.Definition.Army;
        var ws = Wars.Settings(world)!;
        double help = 0;
        foreach (int m in w.Members(side))
            if (!Armies.Has(world, m)) help += Crises.Help(world, m) * (1 - ws.Weakness * Math.Min(1, world.Wars.Exhaustion(m)));
        double own = Math.Max(1e-9, world.Diplomacy.Definition.Strength(side));
        return Math.Min(s.HelpCap, help / own) * (1 - enemyCover);
    }

    /// <summary>What is left of a unit's attack in the first days after a landing (§6.16.3).</summary>
    private static double Beach(ArmySettings s, Unit u, int day) => day < u.BeachUntil ? s.LandingForce : 1;

    private static void Fight(WorldState world, int p, int holder, List<Unit> hostile, List<Unit> friendly,
        Func<Unit, bool> fed, int day, SortedDictionary<int, double> lost, Rng rng)
    {
        var def = world.Army!.Definition;
        var s = def.Army;
        var ws = Wars.Settings(world)!;
        var wars = world.Wars;
        int attacker = Lead(world, hostile), defender = Lead(world, friendly);
        if (WarOf(world, attacker, defender) is not { } w)
        {
            // two wars meet here and the strongest of each side are not at war with each other:
            // the strongest pair that is fights today, with those on their sides
            var pairs = from a in hostile.Select(u => u.Country).Distinct()
                        from d in friendly.Select(u => u.Country).Distinct()
                        where WarOf(world, a, d) is not null
                        orderby hostile.Where(u => u.Country == a).Sum(u => Armies.UnitPower(def, u))
                            + friendly.Where(u => u.Country == d).Sum(u => Armies.UnitPower(def, u)) descending, a, d
                        select (a, d);
            (attacker, defender) = pairs.First(); // Resolve only pairs units that have an enemy here
            w = WarOf(world, attacker, defender)!;
            int one = w.SideOf(attacker), two = w.SideOf(defender);
            hostile = hostile.Where(u => w.SideOf(u.Country) == one).ToList();
            friendly = friendly.Where(u => w.SideOf(u.Country) == two).ToList();
        }
        double Factor(Unit u) => (fed(u) ? 1 : ws.OutOfSupply) * (1 - ws.Weakness * Math.Min(1, wars.Exhaustion(u.Country)));
        var att = Armies.ForceOf(def, hostile, u => Factor(u) * Beach(s, u, day)); // a landing starts weak
        var dfn = Armies.ForceOf(def, friendly, Factor);
        bool urban = Wars.Ground(world, p) < 1;
        double push = urban ? att.UrbanAttack : att.Attack;
        double hold = dfn.Defence; // the garrison counts only where no unit holds the province (a siege)
        if (w.SideOf(world.Provinces.Owner(p)) == w.SideOf(defender)) hold *= ws.OwnGround * (1 + Buildings.Construction.Local(world, p, t => t.Defence));
        hold *= ws.Postures[(int)wars.Order(w.Id, defender, attacker).Posture].Defence;
        push *= 1 + Help(world, w, w.SideOf(attacker), dfn.Cover);
        hold *= 1 + Help(world, w, w.SideOf(defender), att.Cover);
        push *= 1 + ws.Noise * (2 * rng.NextFloat() - 1);
        hold *= 1 + ws.Noise * (2 * rng.NextFloat() - 1);
        double onAttacker = Math.Min(2, 2 * hold / Math.Max(1e-9, push + hold));
        double onDefender = Math.Min(2, 2 * push / Math.Max(1e-9, push + hold));
        // morale follows the odds more steeply than losses do: the weaker side breaks, the stronger holds
        Bleed(s, hostile, onAttacker, Math.Min(2, Math.Pow(onAttacker, s.MoraleSteep)), lost);
        Bleed(s, friendly, onDefender, Math.Min(2, Math.Pow(onDefender, s.MoraleSteep)), lost);
    }

    private static void Bleed(ArmySettings s, List<Unit> units, double pressure, double moralePressure, SortedDictionary<int, double> lost)
    {
        double rate = s.Casualties * pressure;
        foreach (var u in units)
        {
            u.InBattle = true;
            double l = u.Men * rate;
            u.Men -= l;
            u.Equipment *= 1 - rate;
            u.Morale = Math.Max(0, u.Morale - s.MoraleFront * moralePressure);
            lost[u.Country] = lost.GetValueOrDefault(u.Country) + l;
        }
    }

    /// <summary>A unit cut off with no way back gives up: its men are lost to the army, its kit to the enemy.</summary>
    private static void Destroy(WorldState world, Unit u, int p, int day, SortedDictionary<int, double> lost)
    {
        var a = world.Army!;
        lost[u.Country] = lost.GetValueOrDefault(u.Country) + u.Men;
        a.Remove(u);
        world.Events.Add(new WorldEvent(day, u.Country, EventKind.UnitDestroyed, $"{a.Definition.Kind(u.Kind).Key}:{u.Number}:{p}", Motive.None));
    }

    /// <summary>
    /// Units besiege a province their side does not hold and no enemy unit defends. Returns true
    /// if it changed hands.
    /// </summary>
    private static bool Siege(WorldState world, int p, List<Unit> here, Func<Unit, bool> fed, int day)
    {
        var def = world.Army!.Definition;
        var s = def.Army;
        var ws = Wars.Settings(world)!;
        var wars = world.Wars;
        int holder = world.Provinces.Controller(p);
        var besiegers = here.Where(u => Moves.Hostile(world, u.Country, holder)).ToList();
        if (besiegers.Count == 0)
        {
            wars.ClearSiege(p);
            return false;
        }
        double force = Armies.ForceOf(def, besiegers, u => Beach(s, u, day) * (fed(u) ? 1 : ws.OutOfSupply) * (1 - ws.Weakness * Math.Min(1, wars.Exhaustion(u.Country)))).Attack;
        bool urban = Wars.Ground(world, p) < 1;
        double garrison = s.Garrison * (urban ? 2 : 1);
        double progress = wars.Siege(p) + force / Math.Max(1e-9, force + garrison) / s.SiegeDays * Wars.Ground(world, p)
            / (1 + Buildings.Construction.Local(world, p, t => t.Siege)); // a line of defence (§6.18)
        if (progress < 1)
        {
            wars.SetSiege(p, progress);
            return false;
        }
        wars.ClearSiege(p);
        int taker = Lead(world, besiegers);
        if (WarOf(world, taker, holder) is not { } w) return false;
        Wars.Take(world, w, p, taker, day);
        return true;
    }
}
