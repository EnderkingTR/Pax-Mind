using PaxMind.Core.Buildings;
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
    /// What a group of units brings to a battle (§6.16): each unit by its size, quality and kind,
    /// attacking or holding, with the urban factor of its kind in a crowded province; support
    /// units count only up to a share of the line units. Cover is the share of outside help the
    /// group's air defence stops.
    /// </summary>
    public static FrontForce ForceOf(MilitaryDefinition def, IEnumerable<Unit> units, Func<Unit, double> factor)
    {
        var s = def.Army;
        double lineA = 0, lineD = 0, lineU = 0, supA = 0, supD = 0, supU = 0, cover = 0, linePower = 0;
        foreach (var u in units)
        {
            var k = def.Kind(u.Kind);
            double q = Size(def, u) * Quality(s, u) * factor(u);
            if (k.Support) { supA += q * k.Attack; supD += q * k.Defence; supU += q * k.Attack * k.Urban; }
            else { lineA += q * k.Attack; lineD += q * k.Defence; lineU += q * k.Attack * k.Urban; linePower += q; }
            cover += q * k.AirCover;
        }
        double cap = s.SupportCap;
        return new FrontForce(
            lineA + Math.Min(supA, cap * lineA),
            lineD + Math.Min(supD, cap * lineD),
            lineU + Math.Min(supU, cap * lineU),
            linePower > 0 ? Math.Min(s.MaxCover, cover / linePower) : 0);
    }

    // ---- checks ----------------------------------------------------------------------------------

    public static string? CheckRaise(WorldState world, int country, UnitKind kind)
    {
        if (!Has(world, country)) return "no army";
        if (Moves.StartPosts(world, country, 1)[0] <= 0) return "no land";
        int men = world.Army!.Definition.Kind(kind).Men;
        if (Available(world, country) < men) return "no manpower";
        return null;
    }

    public static string? CheckDisband(WorldState world, int country, Unit u)
    {
        if (world.Army!.Of(country).Count <= 1) return "last unit";
        if (u.InBattle) return "in battle";
        if (world.Provinces.Controller(u.Location) != country) return "not at home";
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
            if (def.For(country)!.Industry < def.Kind(kind).Tech) return "industry too weak"; // what it knows how to make
            if (Construction.KitCapacity(world, country) <= 0) return "no factory"; // how much, its factories decide (§6.18)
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
        var u = new Unit(a.NewUnitId(), country, kind, a.NextNumber(country, kind), day, k.Men, kit, s.TrainingNew, s.Morale,
            Moves.StartPosts(world, country, 1)[0]);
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
    /// The country's army this week: training, morale, men and kit refilled. Units out of a
    /// battle regain morale on their own side's land; cut off from the capital they lose it.
    /// Refilling reaches only units out of battle and in reach of supply.
    /// </summary>
    internal static void Week(WorldState world, int country, int day, bool month)
    {
        var a = world.Army!;
        var def = a.Definition;
        var s = def.Army;
        double cap = TrainingCap(world, country);
        double moraleCap = MoraleCap(world, country);
        double available = Available(world, country);
        var supplied = Supplied(world, country);
        foreach (var u in a.Of(country))
        {
            bool fed = supplied[u.Location];
            // a base on our side's land refills and rests its units faster (§6.18)
            double care = 1 + (Moves.Friendly(world, country, world.Provinces.Controller(u.Location)) ? Construction.Local(world, u.Location, t => t.Refill) : 0);
            if (month && u.Training < cap) u.Training = Math.Min(cap, u.Training + s.TrainingMonth * (u.InBattle ? 0.5 : 1));
            if (!fed) u.Morale -= s.MoraleSupply;
            else if (!u.InBattle)
                u.Morale += s.MoraleWeek * (Moves.Friendly(world, country, world.Provinces.Controller(u.Location)) ? care : s.MoraleAbroad);
            u.Morale = Math.Clamp(u.Morale, 0, moraleCap);
            if (u.InBattle || !fed) continue;
            // refill: men from manpower, kit from the store
            var k = def.Kind(u.Kind);
            double missing = u.Full - u.Men;
            if (missing > 0 && available > 0)
            {
                double add = Math.Min(Math.Min(missing, k.Men * s.Reinforce * care), available);
                // new men dilute training a little
                u.Training = (u.Training * u.Men + s.TrainingNew * add) / (u.Men + add);
                u.Men += add;
                available -= add;
            }
            double gap = 1 - u.Equipment;
            if (gap > 0)
            {
                double take = Math.Min(Math.Min(gap, s.Reinforce * care), a.Stock(country, u.Kind));
                if (take > 0) { u.Equipment += take; a.AddStock(country, u.Kind, -take); }
            }
        }
    }

    /// <summary>
    /// Places where the country's units are in supply, by place id: joined to its capital over land
    /// its side holds and over sea (§6.16.6), or next to such land. No supply passes a sea zone whose
    /// coast is mostly the enemy's. A country with no capital on the map is supplied everywhere, and
    /// so is one at peace: nobody is there to cut its roads.
    /// </summary>
    /// <param name="near">Count the places next to supplied ones too.</param>
    public static bool[] Supplied(WorldState world, int country, bool near = true)
    {
        var map = world.Map;
        var prov = world.Provinces;
        var reached = new bool[map.PlaceCount + 1];
        int cap = world.Crises.Definition.Capital(country);
        if (cap <= 0 || !world.Wars.AtWar(country)) { Array.Fill(reached, true); return reached; }
        double control = world.Army?.Definition.Army.SeaControl ?? 1;
        var stand = Moves.Standings(world, country);
        bool Friend(int p) { int c = prov.Controller(p); return c >= 0 && stand[c] == Standing.Friend; }
        bool Pass(int p)
        {
            if (!map.IsSea(p)) return Friend(p);
            var coast = map.Sea(p).Coast;
            int hostile = 0;
            foreach (int q in coast)
                if (prov.Controller(q) is var c and >= 0 && stand[c] == Standing.Enemy) hostile++;
            return hostile <= control * coast.Length;
        }
        if (Friend(cap))
        {
            var queue = new Queue<int>();
            queue.Enqueue(cap);
            reached[cap] = true;
            while (queue.Count > 0)
                foreach (int q in map.Links(queue.Dequeue()))
                    if (!reached[q] && Pass(q)) { reached[q] = true; queue.Enqueue(q); }
        }
        // airports keep the land around them in supply by air (§6.18)
        for (int c = 0; c < stand.Length; c++)
            if (stand[c] == Standing.Friend)
                foreach (int p in world.Contacts.Held(c))
                    if (!reached[p] && map.Province(p).Playable && Construction.Airlift(world, p)) reached[p] = true;
        if (!near) return reached;
        var fed = (bool[])reached.Clone();
        for (int p = 1; p <= map.PlaceCount; p++)
            if (reached[p])
                foreach (int q in map.Links(p)) fed[q] = true;
        return fed;
    }

    /// <summary>
    /// Too few men or too little heart left to fight on: the unit falls back. Morale counts
    /// against what the army's loyalty lets it reach, so a disloyal army is not always worn.
    /// </summary>
    public static bool Worn(ArmySettings s, Unit u, double moraleCap)
        => u.Men < s.Broken * u.Full || u.Morale < Math.Min(s.Broken, 0.5 * moraleCap);

    /// <summary>Fit to be sent: enough men, and morale back to twice the breaking point or near its cap.</summary>
    public static bool Ready(ArmySettings s, Unit u, double moraleCap)
        => u.Men >= s.Broken * u.Full && u.Morale >= Math.Min(2 * s.Broken, 0.8 * moraleCap);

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
        double capacity = Construction.KitCapacity(world, country) / 365.0;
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
        home = Math.Min(home * 12, home > 0 ? Construction.KitCapacity(world, country) : 0); // what the industry spends in a year at most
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
