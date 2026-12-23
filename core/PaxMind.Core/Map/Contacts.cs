namespace PaxMind.Core.Map;

/// <summary>
/// Who holds what and which countries meet, as the map stands today: by land, across a sea zone both hold a coast
/// on, or not at all. Worked out again only when land has changed hands, so asking is cheap.
/// It is drawn from the provinces alone and is not part of the saved state.
/// </summary>
public sealed class Contacts
{
    /// <summary>The map as it stood at one <see cref="ProvinceTable.Version"/>.</summary>
    private sealed record Snapshot(int Version, byte[] Near, int[][] Owned, int[][] Held);

    private readonly WorldState _world;
    private readonly int _n;
    private readonly Lock _lock = new();
    private volatile Snapshot? _snapshot;

    private readonly int[][] _start;

    internal Contacts(WorldState world)
    {
        (_world, _n) = (world, world.Map.CountryCount);
        var start = world.Map.Provinces.ToLookup(p => p.StartOwner, p => p.Id);
        _start = [.. Enumerable.Range(0, _n).Select(c => start[c].ToArray())];
    }

    /// <summary>The provinces the country owned when the game began, by id.</summary>
    public int[] OwnedAtStart(int country) => _start[country];

    private Snapshot Now()
    {
        int version = _world.Provinces.Version;
        if (_snapshot is { } s && s.Version == version) return s;
        lock (_lock)
        {
            if (_snapshot is { } t && t.Version == version) return t;
            var near = new byte[_n * _n];
            var map = _world.Map;
            var prov = _world.Provinces;
            var on = new List<int>();
            foreach (var z in map.Seas)
            {
                on.Clear();
                foreach (int p in z.Coast)
                    if (prov.Controller(p) is var c and >= 0 && !on.Contains(c)) on.Add(c);
                foreach (int a in on)
                    foreach (int b in on)
                        if (a != b) near[a * _n + b] = 1;
            }
            var owned = new List<int>[_n];
            var held = new List<int>[_n];
            for (int c = 0; c < _n; c++) (owned[c], held[c]) = ([], []);
            foreach (var p in map.Provinces)
            {
                if (prov.Owner(p.Id) is var o and >= 0) owned[o].Add(p.Id);
                int a = prov.Controller(p.Id);
                if (a < 0) continue;
                held[a].Add(p.Id);
                foreach (int q in p.Neighbors)
                    if (prov.Controller(q) is var b and >= 0 && b != a) near[a * _n + b] = 2;
            }
            return _snapshot = new Snapshot(version, near, [.. owned.Select(l => l.ToArray())], [.. held.Select(l => l.ToArray())]);
        }
    }

    /// <summary>The provinces the country owns, by id.</summary>
    public int[] Owned(int country) => Now().Owned[country];

    /// <summary>The provinces the country holds, by id.</summary>
    public int[] Held(int country) => Now().Held[country];

    /// <summary>True if the two hold provinces that touch.</summary>
    public bool ByLand(int a, int b) => Now().Near[a * _n + b] == 2;

    /// <summary>True if the two touch by land or hold coasts on the same sea zone.</summary>
    public bool Near(int a, int b) => Now().Near[a * _n + b] > 0;

    /// <summary>
    /// The share of its strength a country can bring to bear on another's land (§6.16.6): all of
    /// it on a neighbour, less the farther it must carry it.
    /// </summary>
    public double Reach(int from, int to)
    {
        byte near = Now().Near[from * _n + to];
        if (near == 2) return 1;
        if (near == 1) return 0.9;
        var cr = _world.Crises.Definition;
        int a = cr.Capital(from), b = cr.Capital(to);
        double km = a > 0 && b > 0 ? _world.Map.Km(a, b) : 5000;
        return 0.9 - 0.4 * Math.Min(1, km / 8000);
    }
}
