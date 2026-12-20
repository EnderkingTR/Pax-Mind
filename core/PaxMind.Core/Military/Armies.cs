using PaxMind.Core.Conflict;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Military;

/// <summary>What one country's units bring to one front this week, before supply and exhaustion.</summary>
public readonly record struct FrontForce(double Attack, double Defence, double UrbanAttack, double Cover)
{
    public static readonly FrontForce None = new(0, 0, 0, 0);
}

/// <summary>
/// The rules of armies (§6.17): manpower from the people, raising and disbanding units, sending
/// them to fronts, refilling them, their losses, and kit made at home or bought from a great
/// power. The war (§6.16) takes its forces at each front from the units there.
/// </summary>
public static class Armies
{
    public static ArmySettings? Settings(WorldState world) => world.Army?.Definition.Army;

    public static bool Has(WorldState world, int country) => world.Army is { } a && a.Has(country);

    internal static int Conscription(WorldState world, int country)
        => world.Politics.Has(country) && world.Politics.Definition.FindPolicy("conscription") is { } p
            ? world.Politics.PolicyLevel(country, p.Index) : 0;

    // ---- manpower ------------------------------------------------------------------------------

    /// <summary>The most men the country can keep under arms: a share of its adults aged 18-44, by conscription.</summary>
    public static double Manpower(WorldState world, int country)
    {
        var s = Settings(world);
        if (s is null || !world.Society.Has(country)) return 0;
        double young = 0;
        int cells = world.Society.CellsOf(country);
        for (int i = 0; i < cells; i++)
        {
            var age = Cells.Age(i);
            if (age is AgeBand.From18To29 or AgeBand.From30To44) young += world.Society.People(country, i);
        }
        return young * s.Manpower[Math.Min(s.Manpower.Count - 1, Conscription(world, country))];
    }

    /// <summary>Men the country can still call up.</summary>
    public static double Available(WorldState world, int country)
        => world.Army is { } a ? Math.Max(0, Manpower(world, country) - a.Men(country)) : 0;

    // ---- strength ------------------------------------------------------------------------------

    /// <summary>What a unit's state leaves of its fighting power, 0..1: kit, training and morale.</summary>
    public static double Quality(ArmySettings s, Unit u)
        => (s.QEquipment + (1 - s.QEquipment) * u.Equipment) * (s.QTraining + (1 - s.QTraining) * u.Training)
           * (s.QMorale + (1 - s.QMorale) * u.Morale);

    /// <summary>A unit's size against a full one of its kind.</summary>
    public static double Size(MilitaryDefinition def, Unit u) => u.Men / def.Kind(u.Kind).Men;

    /// <summary>One unit's fighting power, the mean of its attack and defence.</summary>
    public static double UnitPower(MilitaryDefinition def, Unit u)
    {
        var k = def.Kind(u.Kind);
        return Size(def, u) * (k.Attack + k.Defence) / 2 * Quality(def.Army, u);
    }

    /// <summary>Fighting power of the country's whole army, support counted only up to its cap.</summary>
    public static double Power(ArmyTable table, int country)
    {
        var def = table.Definition;
        double line = 0, support = 0;
        foreach (var u in table.Of(country))
        {
            if (def.Kind(u.Kind).Support) support += UnitPower(def, u);
            else line += UnitPower(def, u);
        }
        return line + Math.Min(support, def.Army.SupportCap * line);
    }

    /// <summary>
    /// The country's military weight as the crisis and war rules read it: its weight in the data,
    /// grown or shrunk with its army against the army it had at the start.
    /// </summary>
    public static double Weight(WorldState world, int country)
    {
        double w = world.Diplomacy.Definition.Strength(country);
        if (world.Army is not { } a || !a.Has(country) || a.StartPower(country) <= 0) return w;
        return w * Power(a, country) / a.StartPower(country);
    }

    /// <summary>
    /// What the country's units at one front bring this week, in the war's units of force: the
    /// starting army all on one front gives the country's whole weight. Border guards and militia
    /// hold a front even with no unit on it.
    /// </summary>
    public static FrontForce ForceAt(WorldState world, int country, int war, int enemy, double scale)
    {
        var a = world.Army!;
        var def = a.Definition;
        var s = def.Army;
        double start = a.StartPower(country);
        if (start <= 0) return FrontForce.None;
        double lineA = 0, lineD = 0, lineU = 0, supA = 0, supD = 0, supU = 0, cover = 0, linePower = 0;
        foreach (var u in a.Of(country))
        {
            if (u.War != war || u.Enemy != enemy || !u.AtFront(world.Day)) continue;
            var k = def.Kind(u.Kind);
            double q = Size(def, u) * Quality(s, u);
            if (k.Support) { supA += q * k.Attack; supD += q * k.Defence; supU += q * k.Attack * k.Urban; }
            else { lineA += q * k.Attack; lineD += q * k.Defence; lineU += q * k.Attack * k.Urban; linePower += q; }
            cover += q * k.AirCover;
        }
        double cap = s.SupportCap;
        double w = world.Diplomacy.Definition.Strength(country) * scale / start;
        double militia = world.Diplomacy.Definition.Strength(country) * scale * s.Militia;
        return new FrontForce(
            w * (lineA + Math.Min(supA, cap * lineA)),
            w * (lineD + Math.Min(supD, cap * lineD)) + militia,
            w * (lineU + Math.Min(supU, cap * lineU)),
            linePower > 0 ? Math.Min(s.MaxCover, cover / linePower) : 0);
    }

    // ---- where units are -------------------------------------------------------------------------

    /// <summary>Middle of the country's side of its front with <paramref name="enemy"/>; the capital if there is none.</summary>
    public static (double X, double Y) FrontPoint(WorldState world, int country, int enemy)
    {
        var map = world.Map;
        var prov = world.Provinces;
        double x = 0, y = 0;
        int n = 0;
        foreach (var p in map.Provinces)
        {
            if (prov.Controller(p.Id) != country) continue;
            foreach (int q in p.Neighbors)
                if (prov.Controller(q) == enemy) { x += p.CenterX; y += p.CenterY; n++; break; }
        }
        if (n > 0) return (x / n, y / n);
        return Home(world, country);
    }

    public static (double X, double Y) Home(WorldState world, int country)
    {
        int cap = world.Crises.Definition.Capital(country);
        if (cap > 0) { var c = world.Map.Province(cap); return (c.CenterX, c.CenterY); }
        return (0, 0);
    }

    /// <summary>Days a unit needs to reach the front against <paramref name="enemy"/> from where it is now.</summary>
    public static int TravelDays(WorldState world, Unit u, int enemy)
    {
        var s = Settings(world)!;
        var from = u.War == 0 ? Home(world, u.Country) : FrontPoint(world, u.Country, u.Enemy);
        var to = FrontPoint(world, u.Country, enemy);
        double km = Math.Sqrt((from.X - to.X) * (from.X - to.X) + (from.Y - to.Y) * (from.Y - to.Y)) * s.KmPerPixel;
        return Math.Max(s.MinDays, (int)Math.Ceiling(km / s.SpeedKm));
    }

    /// <summary>True when the country and <paramref name="enemy"/> face each other on a front of that war.</summary>
    public static bool HasFront(WorldState world, int war, int country, int enemy)
    {
        foreach (var f in world.Wars.Fronts(war))
            if ((f.A == country && f.B == enemy) || (f.B == country && f.A == enemy)) return true;
        return false;
    }

    // ---- checks ----------------------------------------------------------------------------------

    public static string? CheckRaise(WorldState world, int country, UnitKind kind)
    {
        if (!Has(world, country)) return "no army";
        int men = world.Army!.Definition.Kind(kind).Men;
        if (Available(world, country) < men) return "no manpower";
        return null;
    }

    public static string? CheckDisband(WorldState world, int country, Unit u)
    {
        if (world.Army!.Of(country).Count <= 1) return "last unit";
        if (!u.InReserve) return "not in reserve";
        return null;
    }

    public static string? CheckDeploy(WorldState world, int country, Unit? u, int war, int enemy)
    {
        if (u is null) return "no such unit";
        if (war == 0) return u.War == 0 ? "already in reserve" : null;
        if (world.Wars.Find(war) is not { } w || !w.Involves(country)) return "not in that war";
        if (!w.Opposed(country, enemy)) return "not an enemy";
        if (!HasFront(world, war, country, enemy)) return "no front";
        if (u.War == war && u.Enemy == enemy) return "already there";
        return null;
    }

    /// <summary>Whether a great power sells arms to the buyer: it must think well enough of it, not sanction it, not fight it.</summary>
    public static bool Sells(WorldState world, int seller, int buyer)
    {
        var s = Settings(world);
        if (s is null || !world.Army!.Definition.IsSeller(seller)) return false;
        if (world.Diplomacy.Opinion(seller, buyer) < s.ArmsOpinion || world.Diplomacy.Sanctions(seller, buyer)) return false;
        foreach (var w in world.Wars.Of(buyer))
            if (w.Involves(seller) && w.Opposed(seller, buyer)) return false;
        return true;
    }

    public static string? CheckOrder(WorldState world, int country, UnitKind kind, int sets, int seller)
    {
        if (!Has(world, country)) return "no army";
        if (sets is < 1 or > 20) return "bad amount";
        var def = world.Army!.Definition;
        if (seller < 0)
        {
            if (def.For(country)!.Industry < def.Kind(kind).Tech) return "industry too weak";
            return null;
        }
        if (!def.IsSeller(seller)) return "not a seller";
        if (!Sells(world, seller, country)) return "will not sell";
        return null;
    }

    // ---- effects (commands) ----------------------------------------------------------------------

    internal static Unit Raise(WorldState world, int country, UnitKind kind, int day)
    {
        var a = world.Army!;
        var def = a.Definition;
        var s = def.Army;
        var k = def.Kind(kind);
        double kit = Math.Min(1, a.Stock(country, kind));
        a.AddStock(country, kind, -kit);
        var u = new Unit(a.NewUnitId(), country, kind, a.NextNumber(country, kind), day, k.Men, kit, s.TrainingNew, s.Morale);
        a.Add(u);
        if (world.Politics.Has(country) && world.Politics.HasElite(country, EliteKind.Army))
            world.Modifiers.Add(country, Modifier.OnElite($"army:raise:{u.Id}", $"Yeni birlik: {Name(world, u)}", (int)EliteKind.Army, s.RaiseLoyalty, day, 365, 0));
        return u;
    }

    internal static void Disband(WorldState world, Unit u, int day)
    {
        var a = world.Army!;
        var s = a.Definition.Army;
        a.AddStock(u.Country, u.Kind, u.Equipment);
        a.Remove(u);
        if (world.Politics.Has(u.Country) && world.Politics.HasElite(u.Country, EliteKind.Army))
            world.Modifiers.Add(u.Country, Modifier.OnElite($"army:disband:{u.Id}", $"Birlik dağıtıldı: {Name(world, u)}", (int)EliteKind.Army, s.DisbandLoyalty, day, 365, 0));
    }

    internal static void Send(WorldState world, Unit u, int war, int enemy, int day)
    {
        if (war == 0) { u.War = 0; u.Enemy = -1; u.Arrive = day; return; }
        int days = TravelDays(world, u, enemy);
        u.War = war;
        u.Enemy = enemy;
        u.Arrive = day + days;
    }

    internal static ArmsOrder Order(WorldState world, int country, UnitKind kind, int sets, int seller, int day)
    {
        var a = world.Army!;
        var def = a.Definition;
        double price = def.Kind(kind).Price * (seller < 0 ? 1 : def.Army.ForeignMarkup);
        var o = new ArmsOrder(a.NewOrderId(), country, kind, sets, seller, day, seller < 0 ? -1 : day + def.Army.DeliveryDays, price, 0);
        a.AddOrder(o);
        return o;
    }

    public static string Name(WorldState world, Unit u)
        => $"{u.Number}. {world.Army!.Definition.Kind(u.Kind).NameTr} Tümeni";

    // ---- the army's own week (army system, the country's phase) --------------------------------

    /// <summary>
    /// The training the country's units can reach: what its army had at the start, moved by the
    /// difference conscription makes (a professional army trains better than a conscript one).
    /// </summary>
    public static double TrainingCap(WorldState world, int country)
    {
        var a = world.Army!;
        var s = a.Definition.Army;
        int now = Math.Min(s.TrainingCap.Count - 1, Conscription(world, country));
        int then = Math.Min(s.TrainingCap.Count - 1, a.StartLevel(country));
        return Math.Clamp(a.Definition.For(country)!.Training + s.TrainingCap[now] - s.TrainingCap[then], 0.1, 1);
    }

    /// <summary>The morale the country's units can hold: higher the more the army stands by the leader.</summary>
    public static double MoraleCap(WorldState world, int country)
    {
        var s = Settings(world)!;
        return world.Politics.Has(country) && world.Politics.HasElite(country, EliteKind.Army)
            ? s.MoraleCap + (1 - s.MoraleCap) * world.Politics.EliteLoyalty(country, EliteKind.Army) : 1;
    }

    /// <summary>
    /// The country's army this week: training, morale, men and kit refilled, and in auto command
    /// the general staff sends units where the fronts need them.
    /// </summary>
    internal static void Week(WorldState world, int country, int day, bool month)
    {
        var a = world.Army!;
        var def = a.Definition;
        var s = def.Army;
        double cap = TrainingCap(world, country);
        double moraleCap = MoraleCap(world, country);
        double available = Available(world, country);
        var supply = new Dictionary<int, double>();
        foreach (var u in a.Of(country))
        {
            bool front = u.AtFront(day);
            if (month && u.Training < cap) u.Training = Math.Min(cap, u.Training + s.TrainingMonth * (front ? 0.5 : 1));
            if (front && world.Wars.Find(u.War) is { } w)
            {
                if (!supply.TryGetValue(w.Id, out double sup)) supply[w.Id] = sup = Wars.Supply(world, w, country);
                var posture = Wars.Settings(world)!.Postures[(int)world.Wars.Order(w.Id, country, u.Enemy).Posture];
                u.Morale -= s.MoraleFront * posture.Wear + s.MoraleSupply * (1 - sup);
            }
            else if (u.War == 0) u.Morale += s.MoraleWeek;
            u.Morale = Math.Clamp(u.Morale, 0, moraleCap);
            // refill: men from manpower, kit from the store
            var k = def.Kind(u.Kind);
            double missing = u.Full - u.Men;
            if (missing > 0 && available > 0)
            {
                double add = Math.Min(Math.Min(missing, k.Men * s.Reinforce), available);
                // new men dilute training a little
                u.Training = (u.Training * u.Men + s.TrainingNew * add) / (u.Men + add);
                u.Men += add;
                available -= add;
            }
            double gap = 1 - u.Equipment;
            if (gap > 0)
            {
                double take = Math.Min(Math.Min(gap, s.Reinforce), a.Stock(country, u.Kind));
                if (take > 0) { u.Equipment += take; a.AddStock(country, u.Kind, -take); }
            }
        }
        if (!a.Manual(country)) Deploy(world, country, day);
    }

    /// <summary>Too few men or too little heart left to stay at the front: the staff pulls it back.</summary>
    public static bool Worn(ArmySettings s, Unit u) => u.Men < s.Broken * u.Full || u.Morale < s.Broken;

    /// <summary>Fit to be sent: enough men and morale regained in reserve.</summary>
    public static bool Ready(ArmySettings s, Unit u) => u.Men >= s.Broken * u.Full && u.Morale >= 2 * s.Broken;

    /// <summary>
    /// Auto command: units at fronts that no longer exist, or worn out, come back to reserve; the
    /// reserve goes to the fronts that most lack strength, by their length and posture. A share
    /// of the army stays in reserve.
    /// </summary>
    internal static void Deploy(WorldState world, int country, int day)
    {
        var a = world.Army!;
        var def = a.Definition;
        var s = def.Army;
        var ws = Wars.Settings(world);
        var units = a.Of(country);
        // the fronts this country holds, with how much of the army each should get
        var fronts = new List<(int War, int Enemy, double Weight)>();
        if (ws is not null)
            foreach (var w in world.Wars.Of(country))
                foreach (var f in world.Wars.Fronts(w.Id))
                {
                    if (!f.Has(country)) continue;
                    int enemy = f.Enemy(country);
                    double weight = f.Contacts * ws.Postures[(int)world.Wars.Order(w.Id, country, enemy).Posture].Weight;
                    fronts.Add((w.Id, enemy, weight));
                }
        foreach (var u in units)
        {
            if (u.War == 0) continue;
            bool exists = fronts.Exists(f => f.War == u.War && f.Enemy == u.Enemy);
            if (!exists || Worn(s, u)) Send(world, u, 0, -1, day);
        }
        if (fronts.Count == 0) return;
        double total = 0, weights = 0;
        foreach (var u in units) total += UnitPower(def, u);
        foreach (var f in fronts) weights += f.Weight;
        if (total <= 0 || weights <= 0) return;
        double keep = s.ReserveShare * total;
        var have = new double[fronts.Count];
        double reserve = 0;
        foreach (var u in units)
        {
            double p = UnitPower(def, u);
            if (u.War == 0) { reserve += p; continue; }
            int i = fronts.FindIndex(f => f.War == u.War && f.Enemy == u.Enemy);
            if (i >= 0) have[i] += p;
        }
        var ready = units.Where(u => u.War == 0 && Ready(s, u))
            .OrderByDescending(u => UnitPower(def, u)).ThenBy(u => u.Id).ToList();
        foreach (var u in ready)
        {
            if (reserve <= keep) break;
            double p = UnitPower(def, u);
            int best = -1;
            double bestGap = 0.5 * p;
            for (int i = 0; i < fronts.Count; i++)
            {
                double gap = (total - keep) * fronts[i].Weight / weights - have[i];
                if (gap > bestGap) { best = i; bestGap = gap; }
            }
            if (best < 0) break;
            Send(world, u, fronts[best].War, fronts[best].Enemy, day);
            have[best] += p;
            reserve -= p;
        }
    }

    /// <summary>
    /// Kit orders, each day: the home industry works through its orders in turn at its yearly
    /// rate; foreign orders arrive when due, unless the seller has stopped selling.
    /// </summary>
    internal static void Production(WorldState world, int country, int day, Action<WorldEvent> post)
    {
        var a = world.Army!;
        var def = a.Definition;
        var orders = a.Orders(country);
        if (orders.Count == 0) return;
        double capacity = def.Army.Industry[def.For(country)!.Industry] / 365.0;
        foreach (var o in orders.ToArray())
        {
            if (o.AtHome)
            {
                if (capacity <= 0) continue;
                double work = Math.Min(capacity, o.Total - o.Done);
                capacity -= work;
                var next = o with { Done = o.Done + work };
                if (next.Done >= next.Total - 1e-9) Deliver(world, next, day, post);
                else a.ReplaceOrder(next);
                continue;
            }
            bool sells = Sells(world, o.Seller, country);
            if (!sells)
            {
                a.RemoveOrder(o);
                post(new WorldEvent(day, country, EventKind.ArmsSaleHalted, $"{world.Map.Countries[o.Seller].Tag}:{def.Kind(o.Kind).Key}:{o.Sets}", Motive.None));
            }
            else if (day >= o.Due) Deliver(world, o, day, post);
        }
    }

    private static void Deliver(WorldState world, ArmsOrder o, int day, Action<WorldEvent> post)
    {
        var a = world.Army!;
        a.RemoveOrder(o);
        a.AddStock(o.Buyer, o.Kind, o.Sets);
        string from = o.AtHome ? "" : world.Map.Countries[o.Seller].Tag;
        post(new WorldEvent(day, o.Buyer, EventKind.ArmsDelivered, $"{from}:{a.Definition.Kind(o.Kind).Key}:{o.Sets}", Motive.None));
    }

    // ---- losses (the war's weekly step, after the parallel phase) ---------------------------------

    /// <summary>
    /// The country's units at one front lose men and kit this week, by the posture's wear and the
    /// pressure of the enemy; the dead leave the people. Returns the men lost.
    /// </summary>
    internal static double Losses(WorldState world, int country, int war, int enemy, double wear, double own, double hostile)
    {
        var a = world.Army!;
        var s = a.Definition.Army;
        double pressure = Math.Min(2, 2 * hostile / Math.Max(1e-9, hostile + own));
        double rate = s.Casualties * wear * pressure;
        double lost = 0;
        foreach (var u in a.Of(country))
        {
            if (u.War != war || u.Enemy != enemy || !u.AtFront(world.Day)) continue;
            double l = u.Men * rate;
            u.Men -= l;
            u.Equipment *= 1 - rate;
            lost += l;
        }
        if (lost > 0) world.Society.Bury(country, lost * s.Killed);
        return lost;
    }

    // ---- economy ---------------------------------------------------------------------------------

    /// <summary>
    /// Yearly cost of the army beyond what the 2027 budget already pays, % of GDP: soldiers beyond
    /// the starting army, and kit being made or bought.
    /// </summary>
    public static double CostOf(WorldState world, int country)
    {
        if (world.Army is not { } a || !a.Has(country) || !world.Economy.Has(country)) return 0;
        var s = a.Definition.Army;
        double gdp = world.Economy.Start(country).Gdp;
        double people = Math.Max(1, world.Society.Population(country));
        double cost = (a.Men(country) - a.StartMen(country)) / people * s.Upkeep * 100;
        double home = 0, abroad = 0;
        foreach (var o in a.Orders(country))
            if (o.AtHome) home += o.Total - o.Done;
            else abroad += o.Total * 365.0 / s.DeliveryDays;
        home = Math.Min(home * 12, s.Industry[a.Definition.For(country)!.Industry]); // what the industry spends in a year at most
        return cost + (home + abroad) / Math.Max(1e-9, gdp) * 100;
    }

    /// <summary>Growth points the economy gains or loses as men leave or join the labour force.</summary>
    public static double GrowthOf(WorldState world, int country)
    {
        if (world.Army is not { } a || !a.Has(country) || !world.Society.Has(country)) return 0;
        var s = a.Definition.Army;
        double labour = Math.Max(1, world.Society.Adults(country) * s.LabourForce);
        return Math.Clamp(s.Labour * (a.Men(country) - a.StartMen(country)) / labour, -5, 0.5);
    }
}
