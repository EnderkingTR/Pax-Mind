namespace PaxMind.Core.Buildings;

/// <summary>One level of a building under construction.</summary>
/// <param name="Price">What it costs in all, billion US$, the markup of corruption included; fixed when it starts.</param>
/// <param name="Share">The same against the province's yearly output, %: how big an investment its people see.</param>
/// <param name="Left">Days of work left; no work is done while the province is occupied.</param>
public sealed record Project(int Province, int Type, int Start, int Days, double Price, double Share, int Left)
{
    /// <summary>What it spends in a year, billion US$.</summary>
    public double Yearly => Price * 365 / Days;
}

/// <summary>Buildings of every province, and what is being built (§6.18).</summary>
public sealed class BuildingTable
{
    public BuildingDefinition Definition { get; }

    private readonly int _types;
    private readonly int[] _levels;             // province * types + type
    private readonly int[] _base;               // levels that worked at the start: what the economy data already counts
    private readonly int[] _startOwner;         // per province
    private readonly double[] _invested;        // per province: % of its output invested there, as of _investedDay
    private readonly int[] _investedDay;
    private readonly List<Project>[] _projects; // per country

    internal BuildingTable(BuildingDefinition def, WorldState world)
    {
        Definition = def;
        _types = def.Types.Count;
        int n = def.Map.ProvinceCount + 1;
        _levels = new int[n * _types];
        _base = new int[n * _types];
        _startOwner = new int[n];
        _invested = new double[n];
        _investedDay = new int[n];
        _projects = new List<Project>[def.Map.CountryCount];
        for (int c = 0; c < _projects.Length; c++) _projects[c] = [];
        for (int p = 1; p < n; p++)
        {
            _startOwner[p] = world.Provinces.Owner(p);
            bool works = _startOwner[p] == world.Provinces.Controller(p);
            for (int t = 0; t < _types; t++)
            {
                int lv = def.StartLevel(p, t);
                _levels[p * _types + t] = lv;
                _base[p * _types + t] = works ? lv : 0;
            }
        }
    }

    /// <summary>Levels standing in the province, working or not.</summary>
    public int Level(int province, int type) => _levels[province * _types + type];

    /// <summary>Levels that worked there at the start.</summary>
    public int BaseLevel(int province, int type) => _base[province * _types + type];

    public int StartOwner(int province) => _startOwner[province];

    public IReadOnlyList<Project> Projects(int country) => _projects[country];

    public Project? Find(int country, int province, int type)
    {
        foreach (var p in _projects[country])
            if (p.Province == province && p.Type == type) return p;
        return null;
    }

    /// <summary>What people of the province remember being invested there, % of its yearly output.</summary>
    public double Invested(int province, int day)
        => _invested[province] * Math.Max(0, 1 - (day - _investedDay[province]) / Definition.Settings.InvestDays);

    internal void Add(int country, Project p) => _projects[country].Add(p);

    internal bool Remove(int country, int province, int type) => _projects[country].RemoveAll(p => p.Province == province && p.Type == type) > 0;

    /// <summary>The land has a new owner: what was being built there stops for good.</summary>
    internal void Lose(int country, int province) => _projects[country].RemoveAll(p => p.Province == province);

    internal void Work(int country, int index) => _projects[country][index] = _projects[country][index] with { Left = _projects[country][index].Left - 1 };

    internal void Finish(int country, Project p, int day)
    {
        if (!Remove(country, p.Province, p.Type)) return;
        _levels[p.Province * _types + p.Type]++;
        if (!Definition.Types[p.Type].Jobs) return;
        _invested[p.Province] = Math.Min(Definition.Settings.InvestCap, Invested(p.Province, day) + p.Share);
        _investedDay[p.Province] = day;
    }

    internal void HashInto(ref StateHasher h)
    {
        foreach (int lv in _levels) h.Add(lv);
        for (int p = 0; p < _invested.Length; p++)
        {
            h.Add(_invested[p]);
            h.Add(_investedDay[p]);
        }
        foreach (var list in _projects)
        {
            h.Add(list.Count);
            foreach (var p in list)
            {
                h.Add(p.Province);
                h.Add(p.Type);
                h.Add(p.Left);
                h.Add(p.Price);
            }
        }
    }
}
