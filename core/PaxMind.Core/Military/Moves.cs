using PaxMind.Core.Conflict;

namespace PaxMind.Core.Military;

/// <summary>What another country is to a unit's: decides where the unit may go.</summary>
public enum Standing : byte
{
    /// <summary>Neither friend nor foe: crossed only in a war, slowly, and it resents it (§6.16.6).</summary>
    Neutral,
    /// <summary>Not even that: a security partner of an enemy, or no war to excuse it.</summary>
    Barred,
    /// <summary>A security partner's land.</summary>
    Partner,
    /// <summary>One's own land, or that of a country fighting beside it.</summary>
    Friend,
    Enemy,
}

/// <summary>
/// Where units stand and how they march (§6.16, §6.17). A unit is in one place, a province or a
/// sea zone, and moves to the next one at a time: by road at the army's speed, slower into land
/// the enemy holds, or by sea (§6.16.6) with days to load and unload. A landing on enemy land
/// fights weakly at first. A unit may enter its own land, the land of those fighting beside it or
/// against it, and its security partners'; on the way to a war it may cross neutral land, which
/// takes longer and angers the country crossed. It cannot march on out of a province the enemy
/// still holds: the province must be taken first. In a battle it can only fall back. The same for
/// the player and the AI (rule 7).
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

    /// <summary>What every country is to <paramref name="x"/> today. With <paramref name="leaving"/> all land but an enemy's lets it out.</summary>
    internal static Standing[] Standings(WorldState world, int x, bool leaving = false)
    {
        var st = new Standing[world.Map.CountryCount];
        bool war = false;
        foreach (var w in world.Wars.Of(x))
        {
            war = true;
            foreach (int m in w.Members(w.SideOf(x))) if (st[m] != Standing.Enemy) st[m] = Standing.Friend;
            foreach (int m in w.Members(w.Enemy(w.SideOf(x)))) st[m] = Standing.Enemy;
        }
        st[x] = Standing.Friend;
        foreach (int p in Crises.Partners(world, x)) if (st[p] == Standing.Neutral) st[p] = Standing.Partner;
        if (leaving) return st;
        for (int c = 0; c < st.Length; c++)
        {
            if (st[c] != Standing.Neutral) continue;
            if (!war) { st[c] = Standing.Barred; continue; }
            foreach (int p in Crises.Partners(world, c))
                if (st[p] == Standing.Enemy) { st[c] = Standing.Barred; break; }
        }
        return st;
    }

    /// <summary>True if the place is land the unit may not stay on.</summary>
    private static bool Withdrawing(WorldState world, bool[] entry, int place)
    {
        int c = world.Provinces.Controller(place);
        return c >= 0 && !entry[c];
    }

    private static bool Open(WorldState world, bool[] entry, int place)
    {
        if (world.Map.IsSea(place)) return true;
        if (!world.Map.Province(place).Playable) return false;
        int c = world.Provinces.Controller(place);
        return c >= 0 && entry[c];
    }

    private static bool Passable(WorldState world, Standing[] standing, int place)
    {
        if (world.Map.IsSea(place)) return true;
        if (!world.Map.Province(place).Playable) return false;
        int c = world.Provinces.Controller(place);
        return c >= 0 && standing[c] != Standing.Barred;
    }

    /// <summary>Days a unit of <paramref name="country"/> needs from one place to the next.</summary>
    public static int HopDays(WorldState world, int country, int from, int to)
    {
        int c = world.Provinces.Controller(to);
        var st = c < 0 ? Standing.Friend
            : Hostile(world, country, c) ? Standing.Enemy
            : Friendly(world, country, c) || Crises.Partners(world, country).Contains(c) ? Standing.Friend : Standing.Neutral;
        return HopDays(world, st, from, to);
    }

    private static int HopDays(WorldState world, Standing there, int from, int to)
    {
        var s = world.Army!.Definition.Army;
        var map = world.Map;
        double days;
        if (map.IsSea(to))
        {
            if (map.IsSea(from)) return Math.Max(1, (int)Math.Round(map.Km(from, to) / s.SeaSpeedKm));
            days = 0.5 * s.SeaDays * (1 - Buildings.Construction.Local(world, from, t => t.Sea)); // a port loads faster (§6.18)
            return Math.Max(1, (int)Math.Ceiling(days));
        }
        if (map.IsSea(from))
        {
            // the last stretch to the shore, then ashore: quicker into a port that is open to us
            double port = there == Standing.Enemy ? 0 : Buildings.Construction.Local(world, to, t => t.Sea);
            days = 0.5 * Math.Sqrt(map.Sea(from).AreaKm2) / s.SeaSpeedKm + 0.5 * s.SeaDays * (1 - port);
        }
        else days = Math.Max(s.MinDays, map.Km(from, to) / s.SpeedKm);
        if (there == Standing.Enemy) days *= s.EnemySlowdown;
        else if (there is Standing.Neutral or Standing.Barred) days *= s.TransitSlowdown;
        else if (!map.IsSea(from)) days *= 1 - Buildings.Construction.Local(world, to, t => t.March);
        return Math.Max(1, (int)Math.Ceiling(days));
    }

    /// <summary>Days a planner adds for every neutral province on the way: it goes round if it can.</summary>
    private const int TransitDetour = 10;

    /// <summary>
    /// The quickest way for a unit of <paramref name="country"/> from one place to the first that
    /// <paramref name="goal"/> accepts, without the start; null if there is none. With
    /// <paramref name="friendlyOnly"/> it keeps to the sea and to land its own side holds (a retreat).
    /// </summary>
    public static List<int>? FindPath(WorldState world, int country, int from, Func<int, bool> goal, bool friendlyOnly = false)
    {
        var map = world.Map;
        // a unit left on land it may no longer be on (the war that let it in is over) may cross
        // any land but an enemy's on its way out
        var standing = Standings(world, country);
        int here = world.Provinces.Controller(from);
        if (here >= 0 && standing[here] is Standing.Barred or Standing.Neutral) standing = Standings(world, country, leaving: true);
        int n = map.PlaceCount + 1;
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
            foreach (int q in map.Links(p))
            {
                if (dist[q] <= key.Days || !Passable(world, standing, q)) continue;
                int c = world.Provinces.Controller(q);
                var there = c < 0 ? Standing.Friend : standing[c];
                if (friendlyOnly && there != Standing.Friend) continue;
                int d = key.Days + HopDays(world, there, p, q) + (there == Standing.Neutral ? TransitDetour : 0);
                if (d < dist[q]) { dist[q] = d; prev[q] = p; queue.Enqueue(q, (d, q)); }
            }
        }
        return null;
    }

    /// <summary>Why the unit cannot be sent to the province, or null.</summary>
    public static string? CheckMove(WorldState world, Unit? u, int province)
    {
        if (u is null) return "no such unit";
        if (province <= 0 || province > world.Map.PlaceCount) return "no such place";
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
        var map = world.Map;
        bool[]? entry = null;
        Standing[]? standing = null;
        List<Unit>? homeless = null;
        void Home(Unit u)
        {
            var home = FindPath(world, country, u.Location, p => world.Provinces.Controller(p) == country);
            if (home is not null) Follow(world, u, home, day);
            else if (Nearest(world, country, u.Location) is var to and > 0) u.Location = to; // hemmed in: brought home
            else (homeless ??= []).Add(u); // the country holds no land at all
        }
        foreach (var u in a.Of(country))
        {
            if (!u.Moving && world.Provinces.Controller(u.Location) == country) continue;
            entry ??= Entry(world, country);
            bool withdrawing = Withdrawing(world, entry, u.Location) || (!map.IsSea(u.Location) && !map.Province(u.Location).Playable);
            if (!u.Moving)
            {
                if (withdrawing) Home(u);
                continue;
            }
            if (day < u.NextHop) continue;
            int next = u.Path[0];
            int there = world.Provinces.Controller(next);
            if (!Passable(world, withdrawing ? Standings(world, country, leaving: true) : standing ??= Standings(world, country), next)
                || (u.Path.Count == 1 && !Open(world, entry, next)))
            {
                u.SetPath([], day);
                if (withdrawing || map.IsSea(u.Location)) Home(u); // the war is over, or the shore is closed to it
                continue;
            }
            bool ahead = there >= 0 && !Friendly(world, country, there);
            if (ahead && (u.InBattle || Hostile(world, country, world.Provinces.Controller(u.Location))))
            {
                u.NextHop = day + 1; // take this province first
                continue;
            }
            bool landing = Hostile(world, country, there) && map.IsSea(u.Location);
            if (!withdrawing && there >= 0 && !entry[there]) Resent(world, country, there, day);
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

    /// <summary>A country not in the war thinks worse of one whose soldiers cross its land; once, however many they are.</summary>
    private static void Resent(WorldState world, int country, int crossed, int day)
    {
        string src = $"transit:{country}>{crossed}";
        var name = world.Map.Countries[country].DisplayName;
        double value = world.Army!.Definition.Army.TransitOpinion;
        world.Defer(country, wd =>
        {
            wd.Diplomacy.RemoveSource(crossed, src);
            foreach (var stat in new[] { Diplomacy.RelationStat.Opinion, Diplomacy.RelationStat.Public })
                wd.Diplomacy.Add(crossed, new Diplomacy.RelationModifier(country, stat, -1, src, $"Topraklarından asker geçirdi: {name}", value, day, 730, 0));
        });
    }

    /// <summary>The country's own province nearest to <paramref name="from"/>, or 0 if it holds none.</summary>
    internal static int Nearest(WorldState world, int country, int from)
    {
        int best = 0;
        double bestD = double.MaxValue;
        foreach (var p in world.Contacts.Held(country).Select(world.Map.Province))
        {
            if (!p.Playable) continue;
            double d = world.Map.Km(p.Id, from);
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
        var held = world.Contacts.Held(country).Select(world.Map.Province)
            .Where(p => p.Playable)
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

    /// <param name="Far">No land where the sides meet: the way there is by sea or across neutral land.</param>
    private sealed record StaffFront(int War, int Enemy, PostureDef Posture, double Weight, List<int> Border, int Aim, bool Far);

    /// <summary>The most provinces of a shore the staff watches when the enemy is not next to its land.</summary>
    private const int ShorePosts = 4;

    /// <summary>Roads the staff looks for in a day.</summary>
    private const int RoadsADay = 12;

    /// <summary>
    /// Provinces <paramref name="me"/>'s side holds next to land <paramref name="enemy"/> holds, nearest to
    /// <paramref name="aim"/> first. If they meet nowhere by land, the country's own coast instead: where the
    /// enemy's is on the same sea, or else nearest its capital, which is what is left to a landlocked country.
    /// </summary>
    public static List<int> Border(WorldState world, War w, int me, int enemy, int aim)
    {
        var prov = world.Provinces;
        var map = world.Map;
        int side = w.SideOf(me);
        var list = new List<int>();
        foreach (var p in w.Members(side).SelectMany(world.Contacts.Held).Select(map.Province))
        {
            if (!p.Playable) continue;
            foreach (int q in p.Neighbors)
                if (prov.Controller(q) == enemy) { list.Add(p.Id); break; }
        }
        void Sort(int to) => list.Sort((x, y) => map.Km(x, to).CompareTo(map.Km(y, to)) is var c and not 0 ? c : x.CompareTo(y));
        if (list.Count > 0)
        {
            if (aim > 0) Sort(aim);
            return list;
        }
        int cap = world.Crises.Definition.Capital(me);
        var coast = world.Contacts.Held(me).Select(map.Province).Where(p => p.Playable && p.Seas.Length > 0).ToList();
        list.AddRange(coast.Where(p => p.Seas.Any(z => map.Sea(z).Coast.Any(q => prov.Controller(q) == enemy))).Select(p => p.Id));
        if (list.Count == 0) list.AddRange(coast.Select(p => p.Id));
        if (cap > 0) Sort(cap);
        if (list.Count > ShorePosts) list.RemoveRange(ShorePosts, list.Count - ShorePosts);
        if (list.Count == 0 && cap > 0 && prov.Controller(cap) == me) list.Add(cap);
        return list;
    }

    /// <summary>
    /// The enemy province the country's attack goes for: its ordered target if the enemy still
    /// holds it, else one next to its side's land: its side's own land first, then what it
    /// claims, then on the way to the enemy's capital. Where the sides do not meet by land, a
    /// province on the enemy's coast, on a sea they share if there is one, where no soldiers stood
    /// last night if there is such a place; the capital of an
    /// enemy with no coast. -1 if there is none.
    /// </summary>
    public static int Aim(WorldState world, War w, int me, int enemy)
    {
        var prov = world.Provinces;
        var map = world.Map;
        var (_, target) = world.Wars.Order(w.Id, me, enemy);
        if (target > 0 && prov.Controller(target) == enemy) return target;
        int side = w.SideOf(me);
        int cap = world.Crises.Definition.Capital(enemy);
        var ashore = world.Army!.Of(me).Select(u => u.Location).ToHashSet(); // where we have landed already, we go on
        int best = -1;
        (int Rank, int Held, double Dist, int Id) bestKey = (int.MaxValue, int.MaxValue, double.MaxValue, int.MaxValue);
        foreach (var p in world.Contacts.Held(enemy).Select(map.Province))
        {
            if (!p.Playable) continue;
            bool touches = false;
            foreach (int q in p.Neighbors)
                if (w.SideOf(prov.Controller(q)) == side) { touches = true; break; }
            // a landing only where there is nothing to attack by land
            int rank = touches ? 0 : p.Seas.Length == 0 ? 9 : p.Seas.Any(z => map.Sea(z).Coast.Any(q => w.SideOf(prov.Controller(q)) == side)) ? 3 : 6;
            if (rank > bestKey.Rank) continue;
            rank += w.SideOf(prov.Owner(p.Id)) == side ? 0 : Wars.ClaimOn(world, side, p.Id) is not null ? 1 : 2;
            var key = (rank, touches ? 0 : ashore.Contains(p.Id) ? 0 : world.Army!.Manned(p.Id) ? 2 : 1, cap > 0 ? map.Km(p.Id, cap) : 0, p.Id);
            if (key.CompareTo(bestKey) < 0) (best, bestKey) = (p.Id, key);
        }
        return best;
    }

    /// <summary>
    /// Auto command, each day: worn units fall back to the capital to rest; the rest are shared
    /// out over the fronts by their length and posture, a share kept back. On each front some
    /// units attack the province the posture aims at (none in defence, half pressing, all in an
    /// attack) and the others hold the border provinces nearest to it, those the enemy has entered first. Allies with no border of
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
                    bool far = aim > 0 && !world.Map.Province(aim).Neighbors.Any(q => w.SideOf(world.Provinces.Controller(q)) == w.SideOf(me));
                    // a province of ours the enemy is in is held before any other (as of last night: other countries march at the same time)
                    var entered = world.Wars.Sieges.Keys.Where(p => world.Provinces.Controller(p) == me)
                        .Concat(units.Where(u => u.InBattle && world.Provinces.Controller(u.Location) == me).Select(u => u.Location)).Distinct().Order().ToList();
                    if (entered.Count > 0) border = [.. entered, .. border.Except(entered)];
                    fronts.Add(new StaffFront(w.Id, e, posture, border.Count * posture.Weight, border, aim, far));
                }
        double moraleCap = Armies.MoraleCap(world, me);
        int cap = world.Crises.Definition.Capital(me);
        // no place to rest while the enemy is in it
        bool contested = cap > 0 && (world.Wars.Sieges.ContainsKey(cap) || units.Any(u => u.InBattle && u.Location == cap));
        int rest = cap > 0 && !contested && world.Provinces.Controller(cap) == me ? cap : -1;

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
            // overseas, those already on the way there go on: losses at sea must not swap them with units at home
            bool Out(Unit u) => f.Far && world.Provinces.Controller(u.Goal) is >= 0 and var there && Hostile(world, me, there);
            var mine = units.Where(u => u.War == f.War && u.Enemy == f.Enemy)
                .OrderByDescending(Out).ThenByDescending(u => Armies.UnitPower(def, u)).ThenBy(u => u.Id).ToList();
            int attack = f.Aim > 0 && f.Posture.Attack > 0 ? (int)Math.Ceiling(mine.Count * f.Posture.Attack) : 0;
            // who has landed takes the place it stands in before it goes on
            bool Landed(Unit u) => f.Far && !world.Map.IsSea(u.Location) && world.Provinces.Controller(u.Location) is >= 0 and var there && Hostile(world, me, there);
            for (int i = 0; i < attack; i++) goal[mine[i].Id] = Landed(mine[i]) ? mine[i].Location : f.Aim;
            // the rest are spread over the border, the nearest to the aim first; who already holds a post keeps it
            int watch = mine.Count - attack, posts = f.Border.Count;
            var room = f.Border.Select((_, i) => watch / posts + (i < watch % posts ? 1 : 0)).ToArray();
            var loose = new List<Unit>();
            foreach (var u in mine.Skip(attack))
            {
                int at = f.Border.IndexOf(u.Goal);
                if (at >= 0 && room[at] > 0) { room[at]--; goal[u.Id] = u.Goal; }
                else loose.Add(u);
            }
            int next = 0;
            foreach (var u in loose)
            {
                while (room[next] == 0) next++;
                room[next]--;
                goal[u.Id] = f.Border[next];
            }
        }
        foreach (var u in units)
        {
            if (goal.ContainsKey(u.Id)) continue;
            if (!u.Moving && rest > 0 && world.Map.IsSea(u.Location)) goal[u.Id] = rest; // nothing left to do out there
            // at war, units that are not fit to fight, or stand outside the country, wait at the capital
            if (fronts.Count > 0 && rest > 0 && (!Armies.Ready(s, u, moraleCap) || world.Provinces.Controller(u.Goal) != me))
                goal[u.Id] = rest;
        }
        var overseas = fronts.Where(f => f.Far).Select(f => f.Aim).ToHashSet();
        // units that go the same way share the road found for the first; a big army's orders take a few days to go out
        var roads = new Dictionary<(int From, int To), List<int>?>();
        foreach (var u in units)
        {
            if (!goal.TryGetValue(u.Id, out int g) || g == u.Goal) continue;
            if (u.InBattle && u.Moving && Armies.Worn(s, u, moraleCap)) continue; // falling back: let it get away
            if (overseas.Contains(g) && ((day + me) % 3 != 0 || u.Moving && world.Map.IsSea(u.Location) && world.Provinces.Controller(u.Goal) == world.Provinces.Controller(g))) continue; // expeditions are not turned round every day
            if (g == u.Location) { u.SetPath([], day); continue; }
            if (!roads.TryGetValue((u.Location, g), out var road))
            {
                if (roads.Count >= RoadsADay) continue;
                roads[(u.Location, g)] = road = FindPath(world, me, u.Location, p => p == g);
            }
            if (road is not null) Follow(world, u, [.. road], day);
        }
    }
}
