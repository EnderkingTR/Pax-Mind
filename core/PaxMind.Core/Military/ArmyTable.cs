namespace PaxMind.Core.Military;

/// <summary>
/// One division (§6.17). <see cref="War"/> is 0 for a unit in reserve; otherwise it is sent to
/// the front against <see cref="Enemy"/> in that war and fights there from <see cref="Arrive"/>.
/// </summary>
public sealed class Unit
{
    public int Id { get; }
    public int Country { get; }
    public UnitKind Kind { get; }
    /// <summary>Its number among the country's units of its kind ("3. Zırhlı Tümeni").</summary>
    public int Number { get; }
    public int Raised { get; }
    /// <summary>Men on its establishment: what refilling brings it back to. A starting unit may be smaller than a full one.</summary>
    public double Full { get; }
    public double Men { get; internal set; }
    public double Equipment { get; internal set; }
    public double Training { get; internal set; }
    public double Morale { get; internal set; }
    public int War { get; internal set; }
    public int Enemy { get; internal set; } = -1;
    public int Arrive { get; internal set; }

    internal Unit(int id, int country, UnitKind kind, int number, int raised, double men, double equipment, double training, double morale)
    {
        Id = id;
        Country = country;
        Kind = kind;
        Number = number;
        Raised = raised;
        Men = men;
        Full = men;
        Equipment = equipment;
        Training = training;
        Morale = morale;
    }

    public bool InReserve => War == 0;
    public bool AtFront(int day) => War != 0 && day >= Arrive;
    public bool OnTheWay(int day) => War != 0 && day < Arrive;
}

/// <summary>
/// An order for kit (§6.17): made at home by the country's arms industry, or bought from a great
/// power and delivered on <see cref="Due"/>. <see cref="Seller"/> is -1 for the home industry.
/// </summary>
public sealed record ArmsOrder(int Id, int Buyer, UnitKind Kind, int Sets, int Seller, int Placed, int Due, double Price, double Done)
{
    public bool AtHome => Seller < 0;
    /// <summary>Billion US$ the whole order costs.</summary>
    public double Total => Sets * Price;
}

/// <summary>
/// Armies, kit in store and arms orders of every country (§6.17). Units change in commands and
/// in their own country's phase of the army system; casualties come in the war's weekly step,
/// which runs after the parallel phase.
/// </summary>
public sealed class ArmyTable
{
    public MilitaryDefinition Definition { get; }
    private readonly int _n;
    private readonly List<Unit>[] _units;
    private readonly List<ArmsOrder>[] _orders;
    private readonly double[] _stock;     // country * kinds + kind: sets in store
    private readonly int[] _numbers;      // country * kinds + kind: last number given
    private readonly bool[] _manual;
    private readonly int[] _startLevel;
    private readonly double[] _startMen, _startPower;
    private int _nextUnit = 1, _nextOrder = 1;

    internal ArmyTable(MilitaryDefinition def, WorldState world)
    {
        Definition = def;
        int n = _n = world.Map.CountryCount;
        _units = new List<Unit>[n];
        _orders = new List<ArmsOrder>[n];
        _stock = new double[n * MilitaryDefinition.KindCount];
        _numbers = new int[n * MilitaryDefinition.KindCount];
        _manual = new bool[n];
        _startLevel = new int[n];
        _startMen = new double[n];
        _startPower = new double[n];
        var s = def.Army;
        for (int c = 0; c < n; c++)
        {
            _units[c] = [];
            _orders[c] = [];
            if (def.For(c) is not { } army) continue;
            _startLevel[c] = Armies.Conscription(world, c);
            // units start with the morale the army's loyalty allows, so nothing drifts in the first months
            double morale = world.Politics.Has(c) && world.Politics.HasElite(c, Politics.EliteKind.Army)
                ? s.MoraleCap + (1 - s.MoraleCap) * world.Politics.EliteLoyalty(c, Politics.EliteKind.Army) : s.Morale;
            foreach (var u in army.Units)
                Add(new Unit(_nextUnit++, c, u.Kind, NextNumber(c, u.Kind), 0, u.Men, army.Equipment, army.Training, morale));
            for (int k = 0; k < MilitaryDefinition.KindCount; k++) _stock[c * MilitaryDefinition.KindCount + k] = army.Spare[k];
            _startMen[c] = Men(c);
            _startPower[c] = Armies.Power(this, c);
        }
    }

    public bool Has(int country) => Definition.For(country) is not null;

    public IReadOnlyList<Unit> Of(int country) => _units[country];

    public Unit? Find(int country, int id)
    {
        foreach (var u in _units[country]) if (u.Id == id) return u;
        return null;
    }

    public IReadOnlyList<ArmsOrder> Orders(int country) => _orders[country];

    public double Stock(int country, UnitKind kind) => _stock[country * MilitaryDefinition.KindCount + (int)kind];

    /// <summary>True when the player or leader moves units by hand; otherwise the general staff does (auto command).</summary>
    public bool Manual(int country) => _manual[country];

    /// <summary>Soldiers under arms now.</summary>
    public double Men(int country)
    {
        double m = 0;
        foreach (var u in _units[country]) m += u.Men;
        return m;
    }

    public double StartMen(int country) => _startMen[country];

    /// <summary>The country's conscription level at the start, the baseline of its training.</summary>
    public int StartLevel(int country) => _startLevel[country];

    /// <summary>Fighting power of the starting army, the yardstick that turns units into the war's forces.</summary>
    public double StartPower(int country) => _startPower[country];

    public int UnitsOf(int country, UnitKind kind) => _units[country].Count(u => u.Kind == kind);

    // ---- changing --------------------------------------------------------------------------

    internal int NextNumber(int country, UnitKind kind) => ++_numbers[country * MilitaryDefinition.KindCount + (int)kind];

    internal int NewUnitId() => _nextUnit++;

    internal int NewOrderId() => _nextOrder++;

    internal void Add(Unit u) => _units[u.Country].Add(u);

    internal void Remove(Unit u) => _units[u.Country].Remove(u);

    internal void AddStock(int country, UnitKind kind, double sets)
        => _stock[country * MilitaryDefinition.KindCount + (int)kind] = Math.Max(0, Stock(country, kind) + sets);

    internal void SetManual(int country, bool manual) => _manual[country] = manual;

    internal void AddOrder(ArmsOrder o) => _orders[o.Buyer].Add(o);

    internal void ReplaceOrder(ArmsOrder o)
    {
        var list = _orders[o.Buyer];
        int i = list.FindIndex(x => x.Id == o.Id);
        if (i >= 0) list[i] = o;
    }

    internal void RemoveOrder(ArmsOrder o) => _orders[o.Buyer].RemoveAll(x => x.Id == o.Id);

    internal void HashInto(ref StateHasher h)
    {
        h.Add(_nextUnit);
        h.Add(_nextOrder);
        for (int c = 0; c < _n; c++)
        {
            h.Add(_manual[c] ? 1 : 0);
            foreach (var u in _units[c])
            {
                h.Add(u.Id); h.Add((int)u.Kind); h.Add(u.Men); h.Add(u.Equipment); h.Add(u.Training); h.Add(u.Morale);
                h.Add(u.War); h.Add(u.Enemy); h.Add(u.Arrive);
            }
            foreach (var o in _orders[c])
            {
                h.Add(o.Id); h.Add((int)o.Kind); h.Add(o.Sets); h.Add(o.Seller); h.Add(o.Due); h.Add(o.Done);
            }
        }
        foreach (double v in _stock) h.Add(v);
    }
}
