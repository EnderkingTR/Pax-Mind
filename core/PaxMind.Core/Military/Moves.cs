using PaxMind.Core.Conflict;

namespace PaxMind.Core.Military;

/// <summary>
/// Where units stand and how they march (§6.16, §6.17). A unit stands in one province and moves
/// to a neighbouring one at a time, by road: the distance between the provinces' centres at the
/// army's speed, slower into land the enemy holds. Sea crossings (§6.16.3) link shores the same
/// way, with days to load and unload, and a landing on enemy land fights weakly at first. It may enter its own land, the land of those
/// fighting beside it or against it, and its security partners'. It cannot march on out of a
/// province the enemy still holds: the province must be taken first. In a battle it can only
/// fall back. The same for the player and the AI (rule 7).
/// </summary>
public static class Moves
{
    /// <summary>True if the two fight on opposite sides of some war.</summary>
    public static bool Hostile(WorldState world, int x, int y)
    {
        if (x == y || x < 0 || y < 0) return false;
        foreach (var w in world.Wars.All)
            if (w.Opposed(x, y)) return true;
        return false;
    }

    /// <summary>True if the two are one country or fight on the same side of some war.</summary>
    public static bool Friendly(WorldState world, int x, int y)
    {
        if (x == y) return x >= 0;
        if (x < 0 || y < 0) return false;
        foreach (var w in world.Wars.All)
            if (w.Involves(x) && w.Involves(y) && !w.Opposed(x, y)) return true;
        return false;
    }

    /// <summary>The countries whose land the country's units may enter.</summary>
    public static bool[] Entry(WorldState world, int x)
    {
        var ok = new bool[world.Map.CountryCount];
        ok[x] = true;
        foreach (var w in world.Wars.Of(x))
        {
            foreach (int m in w.SideA) ok[m] = true;
            foreach (int m in w.SideB) ok[m] = true;
        }
        foreach (int p in Crises.Partners(world, x)) ok[p] = true;
        return ok;
    }

    /// <summary>True if the province is land the unit may not be on.</summary>
    private static bool Withdrawing(WorldState world, bool[] entry, int province)
    {
        int c = world.Provinces.Controller(province);
        return c >= 0 && !entry[c];
    }

    /// <summary>The land a withdrawing unit may cross: its own entry and every country not at war with it.</summary>
    private static bool[] Passage(WorldState world, int country, bool[] entry)
    {
        var ok = (bool[])entry.Clone();
        for (int c = 0; c < ok.Length; c++)
            if (!ok[c] && !Hostile(world, country, c)) ok[c] = true;
        return ok;
    }

    private static bool Open(WorldState world, bool[] entry, int province)
    {
        if (!world.Map.Province(province).Playable) return false;
        int c = world.Provinces.Controller(province);
        return c >= 0 && entry[c];
    }

    /// <summary>Days a unit of <paramref name="country"/> needs from one province to its neighbour.</summary>
    public static int HopDays(WorldState world, int country, int from, int to)
    {
        var s = world.Army!.Definition.Army;
        var a = world.Map.Province(from);
        var b = world.Map.Province(to);
        double km = Math.Sqrt((a.CenterX - b.CenterX) * (a.CenterX - b.CenterX) + (a.CenterY - b.CenterY) * (a.CenterY - b.CenterY)) * s.KmPerPixel;
        double days = Math.Max(s.MinDays, km / s.SpeedKm);
        if (world.Map.Crossing(from, to) is not null) 
            days += s.SeaDays * (1 - Buildings.Construction.Local(world, from, t => t.Sea)); // a port loads faster (§6.18)
        if (Hostile(world, country, world.Provinces.Controller(to))) days *= s.EnemySlowdown;
        else days *= 1 - Buildings.Construction.Local(world, to, t => t.March);
        return Math.Max(1, (int)Math.Ceiling(days));
    }

    /// <summary>
    /// The quickest way for a unit of <paramref name="country"/> from one province to the first
    /// that <paramref name="goal"/> accepts, without the start; null if there is none. With
    /// <paramref name="friendlyOnly"/> it keeps to land its own side holds (a retreat).
    /// </summary>
    public static List<int>? FindPath(WorldState world, int country, int from, Func<int, bool> goal, bool friendlyOnly = false)
    {
        var map = world.Map;
        var entry = Entry(world, country);
        // a unit left on land it may no longer be on (the war that let it in is over) may cross
        // any land but an enemy's on its way out
        if (Withdrawing(world, entry, from)) entry = Passage(world, country, entry);
        int n = map.ProvinceCount + 1;
        var dist = new int[n];
        var prev = new int[n];
        Array.Fill(dist, int.MaxValue);
        dist[from] = 0;
        var queue = new PriorityQueue<int, (int Days, int Id)>();
        queue.Enqueue(from, (0, from));
        while (queue.TryDequeue(out int p, out var key))
        {
            if (key.Days > dist[p]) continue;
            if (p != from && goal(p))
            {
                var path = new List<int>();
                for (int q = p; q != from; q = prev[q]) path.Add(q);
                path.Reverse();
                return path;
            }
            // a road may run on through enemy land (the march takes each province before going on,
            // and enemy land is slower); only a retreat keeps to its own side's land
            foreach (int q in map.Province(p).Links)
            {
                if (!Open(world, entry, q)) continue;
                if (friendlyOnly && !Friendly(world, country, world.Provinces.Controller(q))) continue;
                int d = key.Days + HopDays(world, country, p, q);
                if (d < dist[q]) { dist[q] = d; prev[q] = p; queue.Enqueue(q, (d, q)); }
            }
        }
        return null;
    }

    /// <summary>Why the unit cannot be sent to the province, or null.</summary>
    public static string? CheckMove(WorldState world, Unit? u, int province)
    {
        if (u is null) return "no such unit";
        if (province <= 0 || province > world.Map.ProvinceCount) return "no such province";
        if (province == u.Location) return null;
        var entry = Entry(world, u.Country);
        if (!Open(world, entry, province)) return "may not enter";
        if (FindPath(world, u.Country, u.Location, p => p == province) is null) return "no way there";
        return null;
    }

    /// <summary>Sends the unit to the province; to where it stands, it stops.</summary>
    internal static bool Send(WorldState world, Unit u, int province, int day)
    {
        if (province == u.Location)
        {
            u.SetPath([], day);
            return true;
        }
        if (FindPath(world, u.Country, u.Location, p => p == province) is not { } path) return false;
        Follow(world, u, path, day);
        return true;
    }

    private static void Follow(WorldState world, Unit u, List<int> path, int day)
    {
        // on the same road: the march so far is not lost
        int next = u.Moving && u.Path[0] == path[0] ? u.NextHop : day + HopDays(world, u.Country, u.Location, path[0]);
        u.SetPath(path, next);
    }

    /// <summary>Back to the nearest land its side holds, keeping to such land; false if it is cut off.</summary>
    internal static bool Retreat(WorldState world, Unit u, int day, IReadOnlySet<int> battles)
    {
        if (u.Moving && Friendly(world, u.Country, world.Provinces.Controller(u.Path[0])) && !battles.Contains(u.Path[0])) return true;
        var path = FindPath(world, u.Country, u.Location,
            p => Friendly(world, u.Country, world.Provinces.Controller(p)) && !battles.Contains(p), friendlyOnly: true);
        if (path is null) return false;
        Follow(world, u, path, day);
        return true;
    }

    /// <summary>
    /// The country's units march on, each day (army system, the country's phase). A unit left on
    /// land it may no longer enter (the war that let it in is over) goes home by itself.
    /// </summary>
    internal static void March(WorldState world, int country, int day)
    {
        var a = world.Army!;
        bool[]? entry = null;
        List<Unit>? homeless = null;
        foreach (var u in a.Of(country))
        {
            entry ??= Entry(world, country);
            bool withdrawing = Withdrawing(world, entry, u.Location) || !world.Map.Province(u.Location).Playable;
            if (!u.Moving)
            {
                if (withdrawing)
                {
                    var home = FindPath(world, country, u.Location, p => world.Provinces.Controller(p) == country);
                    if (home is not null) Follow(world, u, home, day);
                    else if (Nearest(world, country, u.Location) is var to and > 0) u.Location = to; // an island, or hemmed in: shipped home
                    else (homeless ??= []).Add(u); // the country holds no land at all
                }
                continue;
            }
            if (day < u.NextHop) continue;
            int next = u.Path[0];
            int there = world.Provinces.Controller(next);
            if (!Open(world, withdrawing ? Passage(world, country, entry) : entry, next)) { u.SetPath([], day); continue; }
            bool ahead = !Friendly(world, country, there);
            if (ahead && (u.InBattle || Hostile(world, country, world.Provinces.Controller(u.Location))))
            {
                u.NextHop = day + 1; // take this province first
                continue;
            }
            bool landing = Hostile(world, country, there) && world.Map.Crossing(u.Location, next) is not null;
            u.Step();
            u.BeachUntil = landing ? day + a.Definition.Army.LandingDays : 0;
            if (u.Moving) u.NextHop = day + HopDays(world, country, u.Location, u.Path[0]);
        }
        // a unit with nowhere to go home to, on land it may not be on, breaks up
        if (homeless is not null)
            world.Defer(country, wd =>
            {
                foreach (var u in homeless)
                {
                    wd.Army!.Remove(u);
                    wd.Events.Add(new WorldEvent(day, u.Country, EventKind.UnitDestroyed, $"{wd.Army.Definition.Kind(u.Kind).Key}:{u.Number}:{u.Location}", Motive.None));
                }
            });
    }

    /// <summary>The country's own province nearest to <paramref name="from"/>, or 0 if it holds none.</summary>
    internal static int Nearest(WorldState world, int country, int from)
    {
        var a = world.Map.Province(from);
        int best = 0;
        double bestD = double.MaxValue;
        foreach (var p in world.Map.Provinces)
        {
            if (!p.Playable || world.Provinces.Controller(p.Id) != country) continue;
            double d = (p.CenterX - a.CenterX) * (p.CenterX - a.CenterX) + (p.CenterY - a.CenterY) * (p.CenterY - a.CenterY);
            if (d < bestD) { bestD = d; best = p.Id; }
        }
        return best;
    }

    // ---- where units start -----------------------------------------------------------------

    /// <summary>
    /// Provinces for the starting units: the capital first, then the most populous provinces the
    /// country holds, in turn.
    /// </summary>
    internal static int[] StartPosts(WorldState world, int country, int count)
    {
        var held = world.Map.Provinces
            .Where(p => p.Playable && world.Provinces.Controller(p.Id) == country)
            .OrderByDescending(p => world.Society.ProvincePopulation(p.Id)).ThenBy(p => p.Id)
            .Select(p => p.Id).ToList();
        int cap = world.Crises.Definition.Capital(country);
        if (cap > 0 && held.Remove(cap)) held.Insert(0, cap);
        if (held.Count == 0) return new int[count];
        int k = Math.Max(1, Math.Min(held.Count, (count + 1) / 2));
        var posts = new int[count];
        for (int i = 0; i < count; i++) posts[i] = held[i % k];
        return posts;
    }

    // ---- the general staff (auto command) -----------------------------------------------------

    private sealed record StaffFront(int War, int Enemy, PostureDef Posture, double Weight, List<int> Border, int Aim);

    /// <summary>
    /// Provinces <paramref name="me"/>'s side holds next to land <paramref name="enemy"/> holds,
    /// nearest to <paramref name="aim"/> first.
    /// </summary>
    public static List<int> Border(WorldState world, War w, int me, int enemy, int aim)
    {
        var prov = world.Provinces;
        int side = w.SideOf(me);
        var list = new List<int>();
        foreach (var p in world.Map.Provinces)
        {
            if (!p.Playable || w.SideOf(prov.Controller(p.Id)) != side) continue;
            foreach (int q in p.Links)
                if (prov.Controller(q) == enemy) { list.Add(p.Id); break; }
        }
        if (aim > 0)
        {
            var t = world.Map.Province(aim);
            list.Sort((x, y) =>
            {
                var a = world.Map.Province(x);
                var b = world.Map.Province(y);
                int c = Dist2(a.CenterX, a.CenterY, t.CenterX, t.CenterY).CompareTo(Dist2(b.CenterX, b.CenterY, t.CenterX, t.CenterY));
                return c != 0 ? c : x.CompareTo(y);
            });
        }
        return list;
    }

    private static double Dist2(float ax, float ay, float bx, float by) => (ax - bx) * (ax - bx) + (ay - by) * (ay - by);

    /// <summary>
    /// The enemy province the country's attack goes for: its ordered target if the enemy still
    /// holds it, else one next to its side's land: its side's own land first, then what it
    /// claims, then on the way to the enemy's capital; by land if it can, else across the sea.
    /// -1 if there is none.
    /// </summary>
    public static int Aim(WorldState world, War w, int me, int enemy)
    {
        var prov = world.Provinces;
        var map = world.Map;
        var (_, target) = world.Wars.Order(w.Id, me, enemy);
        if (target > 0 && prov.Controller(target) == enemy) return target;
        int side = w.SideOf(me);
        int cap = world.Crises.Definition.Capital(enemy);
        int best = -1;
        (int Rank, double Dist, int Id) bestKey = (int.MaxValue, double.MaxValue, int.MaxValue);
        foreach (var p in map.Provinces)
        {
            if (!p.Playable || prov.Controller(p.Id) != enemy) continue;
            bool touches = false, bySea = false;
            foreach (int q in p.Neighbors)
                if (w.SideOf(prov.Controller(q)) == side) { touches = true; break; }
            if (!touches)
                foreach (int q in p.SeaNeighbors)
                    if (w.SideOf(prov.Controller(q)) == side) { touches = bySea = true; break; }
            if (!touches) continue;
            int owner = prov.Owner(p.Id);
            int rank = w.SideOf(owner) == side ? 0 : Wars.ClaimOn(world, side, p.Id) is not null ? 1 : 2;
            if (bySea) rank += 3; // a landing only where there is nothing to attack by land
            double dist = cap > 0 ? Dist2(p.CenterX, p.CenterY, map.Province(cap).CenterX, map.Province(cap).CenterY) : 0;
            var key = (rank, dist, p.Id);
            if (key.CompareTo(bestKey) < 0) (best, bestKey) = (p.Id, key);
        }
        return best;
    }

    /// <summary>
    /// Auto command, each day: worn units fall back to the capital to rest; the rest are shared
    /// out over the fronts by their length and posture, a share kept back. On each front some
    /// units attack the province the posture aims at (none in defence, half pressing, all in an
    /// attack) and the others hold the border provinces nearest to it. Allies with no border of
    /// their own fight along their side's line.
    /// </summary>
    internal static void Staff(WorldState world, int me, int day)
    {
        var a = world.Army!;
        var def = a.Definition;
        var s = def.Army;
        var ws = Wars.Settings(world);
        var units = a.Of(me);
        var fronts = new List<StaffFront>();
        if (ws is not null)
            foreach (var w in world.Wars.Of(me))
                foreach (int e in w.Members(w.Enemy(w.SideOf(me))))
                {
                    if (!Armies.Has(world, e)) continue;
                    int aim = Aim(world, w, me, e);
                    var border = Border(world, w, me, e, aim);
                    if (border.Count == 0) continue;
                    var posture = ws.Postures[(int)world.Wars.Order(w.Id, me, e).Posture];
                    fronts.Add(new StaffFront(w.Id, e, posture, border.Count * posture.Weight, border, aim));
                }
        double moraleCap = Armies.MoraleCap(world, me);
        int cap = world.Crises.Definition.Capital(me);
        int rest = cap > 0 && world.Provinces.Controller(cap) == me ? cap : -1;

        foreach (var u in units)
            if (u.War != 0 && (Armies.Worn(s, u, moraleCap) || !fronts.Exists(f => f.War == u.War && f.Enemy == u.Enemy)))
            {
                u.War = 0;
                u.Enemy = -1;
            }

        if (fronts.Count > 0)
        {
            double total = 0, weights = 0;
            foreach (var u in units) total += Armies.UnitPower(def, u);
            foreach (var f in fronts) weights += f.Weight;
            double keep = s.ReserveShare * total;
            var have = new double[fronts.Count];
            double reserve = 0;
            foreach (var u in units)
            {
                double p = Armies.UnitPower(def, u);
                int i = u.War == 0 ? -1 : fronts.FindIndex(f => f.War == u.War && f.Enemy == u.Enemy);
                if (i >= 0) have[i] += p;
                else reserve += p;
            }
            var ready = units.Where(u => u.War == 0 && Armies.Ready(s, u, moraleCap))
                .OrderByDescending(u => Armies.UnitPower(def, u)).ThenBy(u => u.Id).ToList();
            foreach (var u in ready)
            {
                if (reserve <= keep || weights <= 0) break;
                double p = Armies.UnitPower(def, u);
                int best = -1;
                double bestGap = 0.5 * p;
                for (int i = 0; i < fronts.Count; i++)
                {
                    double gap = (total - keep) * fronts[i].Weight / weights - have[i];
                    if (gap > bestGap) { best = i; bestGap = gap; }
                }
                if (best < 0) break;
                u.War = fronts[best].War;
                u.Enemy = fronts[best].Enemy;
                have[best] += p;
                reserve -= p;
            }
        }

        // where each unit should be
        var goal = new Dictionary<int, int>();
        foreach (var f in fronts)
        {
            var mine = units.Where(u => u.War == f.War && u.Enemy == f.Enemy)
                .OrderByDescending(u => Armies.UnitPower(def, u)).ThenBy(u => u.Id).ToList();
            int attack = f.Aim > 0 && f.Posture.Attack > 0 ? (int)Math.Ceiling(mine.Count * f.Posture.Attack) : 0;
            for (int i = 0; i < mine.Count; i++)
                goal[mine[i].Id] = i < attack ? f.Aim : f.Border[(i - attack) % f.Border.Count];
        }
        foreach (var u in units)
        {
            if (goal.ContainsKey(u.Id)) continue;
            // at war, units that are not fit to fight, or stand outside the country, wait at the capital
            if (fronts.Count > 0 && rest > 0 && (!Armies.Ready(s, u, moraleCap) || world.Provinces.Controller(u.Goal) != me))
                goal[u.Id] = rest;
        }
        foreach (var u in units)
            if (goal.TryGetValue(u.Id, out int g) && g != u.Goal)
                Send(world, u, g, day);
    }
}
