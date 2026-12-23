using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;
using PaxMind.Core.Map;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;

namespace PaxMind.Core;

/// <summary>
/// Everything that changes during play. Data is kept in flat arrays (structure of arrays)
/// indexed by province id or country index, so hot loops stay cache friendly.
///
/// Only commands and systems inside the core change it. Everyone else (UI, AI brains)
/// reads it through the public getters.
/// </summary>
public sealed class WorldState
{
    public MapDefinition Map { get; }

    /// <summary>Days since the scenario start. Day 0 is the start date.</summary>
    public int Day { get; internal set; }

    public DateOnly Today => Map.StartDate.AddDays(Day);

    public ProvinceTable Provinces { get; }

    /// <summary>Which countries meet by land or across a sea zone, as the map stands.</summary>
    public Contacts Contacts { get; }

    /// <summary>The people of every country, split into cells (TASARIM.md §6.1).</summary>
    public SocietyTable Society { get; }

    /// <summary>What the years leave in those who grow up in them (§6.19).</summary>
    public GenerationTable Generations { get; }

    /// <summary>Regimes, elites and leaders (TASARIM.md §6.6).</summary>
    public PoliticsTable Politics { get; }

    /// <summary>Growth, prices, jobs, budget and debt of every country (TASARIM.md §6.9).</summary>
    public EconomyTable Economy { get; }

    /// <summary>Everything that pushes on people's opinion, with its cause (§10.2).</summary>
    public ModifierTable Modifiers { get; }

    /// <summary>What has happened lately: policies enacted and repealed...</summary>
    public EventLog Events { get; }

    /// <summary>What each leader remembers: grudges and lessons (§6.12).</summary>
    public MemoryTable Memory { get; }

    /// <summary>Relations between countries and great powers: opinions, treaties, aid, sanctions (§6.14).</summary>
    public DiplomacyTable Diplomacy { get; }

    /// <summary>Credibility, promises and propaganda operations (§7, §8).</summary>
    public Information.InformationTable Information { get; }

    /// <summary>Crises, territorial claims and reputations for resolve (§6.15).</summary>
    public Conflict.CrisisTable Crises { get; }

    /// <summary>Wars: fronts, provinces taken, war exhaustion, reparations (§6.16).</summary>
    public Conflict.WarTable Wars { get; }

    /// <summary>Armies, kit and arms orders (§6.17); null when the game runs without army data.</summary>
    public Military.ArmyTable? Army { get; }

    /// <summary>Buildings in every province and what is being built (§6.18); null when the game runs without building data.</summary>
    public Buildings.BuildingTable? Buildings { get; }

    // what a country's phase decided that changes other countries: applied after the phase, in country order
    private readonly List<Action<WorldState>>[] _deferred;

    private readonly bool[] _changed;
    private readonly List<int> _changedList = [];

    /// <param name="seed">Draws what the data leaves open at game start, such as the leaders' names.</param>
    public WorldState(MapDefinition map, SocietyDefinition society, PoliticsDefinition politics, EconomyDefinition economy,
        DiplomacyDefinition diplomacy, ulong seed, Military.MilitaryDefinition? military = null, Buildings.BuildingDefinition? buildings = null)
    {
        if (!ReferenceEquals(society.Map, map))
            throw new ArgumentException("the society data was loaded for a different map", nameof(society));
        if (!ReferenceEquals(politics.Map, map))
            throw new ArgumentException("the politics data was loaded for a different map", nameof(politics));
        if (!ReferenceEquals(economy.Map, map))
            throw new ArgumentException("the economy data was loaded for a different map", nameof(economy));
        if (!ReferenceEquals(diplomacy.Map, map))
            throw new ArgumentException("the diplomacy data was loaded for a different map", nameof(diplomacy));
        if (military is not null && !ReferenceEquals(military.Map, map))
            throw new ArgumentException("the military data was loaded for a different map", nameof(military));
        if (buildings is not null && !ReferenceEquals(buildings.Map, map))
            throw new ArgumentException("the building data was loaded for a different map", nameof(buildings));
        Map = map;
        _deferred = new List<Action<WorldState>>[map.CountryCount];
        for (int c = 0; c < map.CountryCount; c++) _deferred[c] = [];
        Provinces = new ProvinceTable(map, this);
        Contacts = new Contacts(this);
        Society = new SocietyTable(society, politics);
        Politics = new PoliticsTable(politics, seed);
        Modifiers = new ModifierTable(map.CountryCount);
        Events = new EventLog(map.CountryCount);
        Memory = new MemoryTable(map.CountryCount);
        Economy = new EconomyTable(economy);
        Diplomacy = new DiplomacyTable(diplomacy, this); // after politics and economy: it reads leaders' views and GDP
        Information = new Information.InformationTable(this);
        Crises = new Conflict.CrisisTable(diplomacy.Crisis(politics), this);
        Wars = new Conflict.WarTable(map.CountryCount);
        if (buildings is not null) Buildings = new Buildings.BuildingTable(buildings, this);
        if (military is not null) Army = new Military.ArmyTable(military, this);
        // approval and bloc support start where views and trust put them
        for (int c = 0; c < map.CountryCount; c++) PublicOpinion.Step(this, c, settle: true);
        Generations = new GenerationTable(Society, Politics, map.CountryCount);
        BlocBills.Seat(this); // the legislature as an election today would fill it (§6.13)
        _changed = new bool[map.ProvinceCount + 1];
    }

    internal void MarkChanged(int provinceId)
    {
        Provinces.Version++;
        if (_changed[provinceId]) return;
        _changed[provinceId] = true;
        _changedList.Add(provinceId);
    }

    /// <summary>
    /// Province ids whose state changed since the last call. The view uses it to redraw only
    /// what changed. Must not be called while a tick is running.
    /// </summary>
    public int[] DrainChangedProvinces()
    {
        var result = _changedList.ToArray();
        foreach (int id in _changedList) _changed[id] = false;
        _changedList.Clear();
        return result;
    }

    /// <summary>
    /// A system running for <paramref name="country"/> may decide something that changes other
    /// countries' data (an operation exposed, a crisis that lapses). It cannot do it in the
    /// parallel phase, where others read that data; it defers it to the end of the phase, where
    /// the simulation applies every deferred change in country order.
    /// </summary>
    internal void Defer(int country, Action<WorldState> change) => _deferred[country].Add(change);

    internal void RunDeferred()
    {
        foreach (var list in _deferred)
        {
            foreach (var change in list) change(this);
            list.Clear();
        }
    }

    /// <summary>The tables of the state, in the order a save holds them (§10.7).</summary>
    private object[] Tables() => [Provinces, Society, Politics, Economy, Modifiers, Events, Memory, Diplomacy, Information, Crises, Wars, Generations,
        .. Army is null ? Array.Empty<object>() : [Army], .. Buildings is null ? Array.Empty<object>() : [Buildings]];

    internal void Write(Saves.StateWriter w)
    {
        w.Write(Day, typeof(int));
        foreach (var t in Tables()) w.Fill(t);
    }

    internal void Read(Saves.StateReader r)
    {
        Day = (int)r.Read(typeof(int))!;
        foreach (var t in Tables()) r.Fill(t);
        Provinces.Version++; // whatever was worked out from the old map is out of date
        Diplomacy.Reindex();
    }

    /// <summary>Hash of the whole simulated state, for determinism checks (FNV-1a, 64 bit).</summary>
    public ulong ComputeHash()
    {
        var h = new StateHasher();
        h.Add(Day);
        Provinces.HashInto(ref h);
        Society.HashInto(ref h);
        Politics.HashInto(ref h);
        Economy.HashInto(ref h);
        Modifiers.HashInto(ref h);
        Events.HashInto(ref h);
        Memory.HashInto(ref h);
        Diplomacy.HashInto(ref h);
        Information.HashInto(ref h);
        Crises.HashInto(ref h);
        Wars.HashInto(ref h);
        Generations.HashInto(ref h);
        Army?.HashInto(ref h);
        Buildings?.HashInto(ref h);
        return h.Value;
    }
}

/// <summary>Province state, indexed by province id (slot 0 is the sea and unused).</summary>
public sealed class ProvinceTable
{
    private readonly WorldState _world;
    internal readonly int[] OwnerArr;
    internal readonly int[] ControllerArr;
    internal readonly int[] OccupierArr;
    internal readonly float[] OccupiedShareArr;

    internal ProvinceTable(MapDefinition map, WorldState world)
    {
        _world = world;
        int n = map.ProvinceCount + 1;
        OwnerArr = new int[n];
        ControllerArr = new int[n];
        OccupierArr = new int[n];
        OccupiedShareArr = new float[n];
        OwnerArr[0] = ControllerArr[0] = OccupierArr[0] = MapDefinition.None;
        foreach (var p in map.Provinces)
        {
            OwnerArr[p.Id] = p.StartOwner;
            ControllerArr[p.Id] = p.StartController;
            OccupierArr[p.Id] = p.StartOccupier;
            OccupiedShareArr[p.Id] = p.StartOccupiedShare;
        }
    }

    public int Count => OwnerArr.Length - 1;

    /// <summary>Country the province legally belongs to. Occupation never changes it.</summary>
    public int Owner(int id) => OwnerArr[id];

    /// <summary>Country in military control of the whole province.</summary>
    /// <remarks>Nobody (<see cref="MapDefinition.None"/>) holds a sea zone.</remarks>
    public int Controller(int id) => id < ControllerArr.Length ? ControllerArr[id] : MapDefinition.None;

    /// <summary>Goes up whenever a province changes hands.</summary>
    public int Version { get; internal set; }

    /// <summary>Country holding part of the province, or <see cref="MapDefinition.None"/>.</summary>
    public int Occupier(int id) => OccupierArr[id];

    /// <summary>Share of the province held by <see cref="Occupier"/> (0..1).</summary>
    public float OccupiedShare(int id) => OccupiedShareArr[id];

    /// <summary>Puts a province back as it was held before (§6.16): a peace or a counter-attack.</summary>
    internal void Restore(int id, int controller, int occupier, float share)
    {
        ControllerArr[id] = controller;
        OccupierArr[id] = occupier;
        OccupiedShareArr[id] = share;
        _world.MarkChanged(id);
    }

    /// <summary>The province is handed over in a peace (§6.16): its new owner holds all of it.</summary>
    internal void SetOwner(int id, int owner)
    {
        OwnerArr[id] = owner;
        ControllerArr[id] = owner;
        OccupierArr[id] = MapDefinition.None;
        OccupiedShareArr[id] = 0;
        _world.MarkChanged(id);
    }

    internal void SetControl(int id, int controller)
    {
        ControllerArr[id] = controller;
        bool foreign = controller != OwnerArr[id];
        OccupierArr[id] = foreign ? controller : MapDefinition.None;
        OccupiedShareArr[id] = foreign ? 1f : 0f;
        _world.MarkChanged(id);
    }

    internal void HashInto(ref StateHasher h)
    {
        for (int i = 1; i < OwnerArr.Length; i++)
        {
            h.Add(OwnerArr[i]);
            h.Add(ControllerArr[i]);
            h.Add(OccupierArr[i]);
            h.Add(OccupiedShareArr[i]);
        }
    }
}

internal struct StateHasher
{
    public ulong Value;

    public StateHasher() => Value = 0xCBF29CE484222325UL;

    public void Add(int v) => Add((ulong)(uint)v);
    public void Add(float v) => Add((ulong)BitConverter.SingleToUInt32Bits(v));
    public void Add(double v) => Add(BitConverter.DoubleToUInt64Bits(v));

    public void Add(ulong v)
    {
        for (int i = 0; i < 8; i++)
        {
            Value ^= (byte)(v >> (8 * i));
            Value *= 0x100000001B3UL;
        }
    }
}
