using PaxMind.Core.Diplomacy;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;

namespace PaxMind.Core.Conflict;

/// <summary>
/// The rules of war (§6.16). A war starts only from a crisis whose ultimatum ran out; it is
/// fought on fronts, not with armies: where the land of the two sides touches, each country
/// chooses a posture and a target, and every week the line moves by the forces, supply and
/// ground. Each side's people tire by who they are. A war ends only by a peace both main sides
/// accept; a peace may hand over provinces that are both claimed and held. The same for the
/// player and the AI (rule 7).
/// </summary>
public static class Wars
{
    public static WarSettings? Settings(WorldState world) => world.Crises.Definition.War;

    private static WarSettings S(WorldState world) => world.Crises.Definition.War!;

    private static string Tag(WorldState world, int c) => world.Map.Countries[c].Tag;

    private static string Name(WorldState world, int c) => world.Map.Countries[c].DisplayName;

    // ---- what may be done -------------------------------------------------------------------

    /// <summary>Why the challenger may not go to war over this crisis today, or null.</summary>
    public static string? CheckDeclare(WorldState world, Crisis c, int country, int day)
    {
        if (Settings(world) is null) return "no war in the data";
        if (Crises.CheckStrike(world, c, country, day) is { } why) return why;
        var (a, b) = SidesOf(c);
        if (!Touch(world, a, b)) return "no land border between the sides";
        return null;
    }

    /// <summary>The two sides a war over this crisis would have: each main country and those who stand by it.</summary>
    public static (int[] A, int[] B) SidesOf(Crisis c)
        => ([c.Challenger, .. c.Guarantees.Where(g => g.Side == c.Challenger).Select(g => g.Guarantor)],
            [c.Target, .. c.Guarantees.Where(g => g.Side == c.Target).Select(g => g.Guarantor)]);

    public static string? CheckPosture(WorldState world, War w, int country, int enemy, int target)
    {
        if (!w.Opposed(country, enemy)) return "not at war with them";
        if (!world.Wars.FrontsOf(w.Id, country).Any(f => f.Enemy(country) == enemy)) return "no front with them";
        if (target > 0 && (target > world.Map.ProvinceCount || world.Provinces.Controller(target) != enemy)) return "they do not hold that province";
        return null;
    }

    public static string? CheckTerms(WorldState world, War w, int from, PeaceTerms t)
    {
        if (!w.IsMain(from)) return "only the main sides make peace";
        if (t.Winner >= 0 && !w.IsMain(t.Winner)) return "the winner must be a main side";
        if (t.Reparations is < 0 or > 3) return "reparations are 0 to 3";
        if (t.Winner < 0) return t.Demand || t.Cede.Count > 0 || t.Reparations > 0 ? "a white peace gives nothing" : null;
        if (t.Cede.Distinct().Count() != t.Cede.Count) return "a province twice";
        var ok = Cedable(world, w, t.Winner);
        foreach (int p in t.Cede)
            if (!ok.Contains(p)) return $"province {p} may not be handed over";
        return null;
    }

    public static string? CheckLeave(War w, int country)
        => !w.Involves(country) ? "not in the war" : w.IsMain(country) ? "a main side ends the war only by a peace" : null;

    /// <summary>
    /// Provinces the loser could hand to <paramref name="winner"/>: claimed by it (and not given
    /// up), held by its side, and not the loser's capital.
    /// </summary>
    public static List<int> Cedable(WorldState world, War w, int winner)
    {
        int loser = w.Enemy(winner);
        var prov = world.Provinces;
        var list = new List<int>();
        foreach (var p in world.Map.Provinces)
        {
            if (!p.Playable || prov.Owner(p.Id) != loser || p.Id == world.Crises.Definition.Capital(loser)) continue;
            if (w.SideOf(prov.Controller(p.Id)) != winner) continue;
            if (ClaimOn(world, winner, p.Id) is { Cede: true }) list.Add(p.Id);
        }
        return list;
    }

    /// <summary>A claim of <paramref name="claimant"/> on a province, not given up, or null.</summary>
    public static ClaimDef? ClaimOn(WorldState world, int claimant, int province)
    {
        int owner = world.Provinces.Owner(province);
        foreach (var c in world.Crises.Definition.Claims)
            if (c.Claimant == claimant && c.Against == owner && world.Crises.Status(c.Index) != ClaimStatus.Renounced
                && (c.Whole || c.Provinces.Contains(province)))
                return c;
        return null;
    }

    // ---- the map of the war -----------------------------------------------------------------

    /// <summary>1 for side A, 2 for side B, 0 for neither, per country.</summary>
    private static int[] Sides(WorldState world, IEnumerable<int> a, IEnumerable<int> b)
    {
        var side = new int[world.Map.CountryCount];
        foreach (int x in a) side[x] = 1;
        foreach (int x in b) side[x] = 2;
        return side;
    }

    private static int[] Sides(WorldState world, War w) => Sides(world, w.SideA, w.SideB);

    /// <summary>True if land held by one side touches land held by the other.</summary>
    public static bool Touch(WorldState world, IEnumerable<int> a, IEnumerable<int> b)
    {
        var side = Sides(world, a, b);
        var prov = world.Provinces;
        foreach (var p in world.Map.Provinces)
        {
            int x = prov.Controller(p.Id);
            if (x < 0 || side[x] != 1) continue;
            foreach (int q in p.Neighbors)
            {
                int y = prov.Controller(q);
                if (y >= 0 && side[y] == 2) return true;
            }
        }
        return false;
    }

    /// <summary>The fronts as the map stands, keeping each push's progress while it aims at the same province.</summary>
    internal static List<Front> BuildFronts(WorldState world, War w)
    {
        var side = Sides(world, w);
        var prov = world.Provinces;
        var contacts = new SortedDictionary<(int A, int B), int>();
        foreach (var p in world.Map.Provinces)
        {
            int x = prov.Controller(p.Id);
            if (x < 0 || side[x] != 1) continue;
            foreach (int q in p.Neighbors)
            {
                int y = prov.Controller(q);
                if (y >= 0 && side[y] == 2) contacts[(x, y)] = contacts.GetValueOrDefault((x, y)) + 1;
            }
        }
        var old = world.Wars.Fronts(w.Id);
        var list = new List<Front>(contacts.Count);
        foreach (var ((a, b), n) in contacts)
        {
            var prev = old.FirstOrDefault(f => f.A == a && f.B == b);
            int ca = Contest(world, w, a, b), cb = Contest(world, w, b, a);
            list.Add(new Front(a, b, n, ca, cb,
                prev is not null && prev.ContestA == ca ? prev.ProgressA : 0,
                prev is not null && prev.ContestB == cb ? prev.ProgressB : 0));
        }
        return list;
    }

    /// <summary>
    /// The province <paramref name="me"/> pushes into on its front with <paramref name="enemy"/>:
    /// the one nearest its ordered target, or else its own side's land first, then what it
    /// claims, then the way to the enemy's capital.
    /// </summary>
    public static int Contest(WorldState world, War w, int me, int enemy)
    {
        var prov = world.Provinces;
        var map = world.Map;
        var (_, target) = world.Wars.Order(w.Id, me, enemy);
        if (target > 0 && prov.Controller(target) != enemy) target = -1;
        int aim = target > 0 ? target : world.Crises.Definition.Capital(enemy);
        int mySide = w.SideOf(me), best = -1;
        (int Rank, double Dist) bestKey = (int.MaxValue, double.MaxValue);
        foreach (var p in map.Provinces)
        {
            if (prov.Controller(p.Id) != enemy) continue;
            bool touches = false;
            foreach (int q in p.Neighbors)
                if (prov.Controller(q) == me) { touches = true; break; }
            if (!touches) continue;
            int owner = prov.Owner(p.Id);
            int rank = target > 0 ? 0 : w.SideOf(owner) == mySide ? 0 : ClaimOn(world, mySide, p.Id) is not null ? 1 : 2;
            double dist = 0;
            if (aim > 0)
            {
                var t = map.Province(aim);
                dist = (p.CenterX - t.CenterX) * (p.CenterX - t.CenterX) + (p.CenterY - t.CenterY) * (p.CenterY - t.CenterY);
            }
            if (rank < bestKey.Rank || (rank == bestKey.Rank && dist < bestKey.Dist)) (best, bestKey) = (p.Id, (rank, dist));
        }
        return best;
    }

    // ---- forces --------------------------------------------------------------------------------

    /// <summary>
    /// The forces a country can put into the war: its military weight, all of it mobilised, less
    /// as its army turns from the leader and as its people tire; conscription adds men.
    /// </summary>
    public static double Force(WorldState world, int x)
    {
        var s = S(world);
        if (Military.Armies.Has(world, x)) // the army carries loyalty and conscription itself (§6.17)
            return Military.Armies.Weight(world, x) * s.Strength * (1 - s.Weakness * Math.Min(1, world.Wars.Exhaustion(x)));
        double f = world.Diplomacy.Definition.Strength(x) * s.Strength;
        if (world.Politics.Has(x))
        {
            if (world.Politics.HasElite(x, EliteKind.Army)) f *= 0.5 + 0.5 * world.Politics.EliteLoyalty(x, EliteKind.Army);
            if (world.Politics.Definition.FindPolicy("conscription") is { } p)
                f *= s.Conscription[Math.Min(s.Conscription.Count - 1, world.Politics.PolicyLevel(x, p.Index))];
        }
        return f * (1 - s.Weakness * Math.Min(1, world.Wars.Exhaustion(x)));
    }

    /// <summary>
    /// Share of a country's front line still joined to its capital over land its side holds;
    /// 1 for a country with no capital on the map.
    /// </summary>
    public static double Supply(WorldState world, War w, int x)
    {
        int cap = world.Crises.Definition.Capital(x);
        if (cap < 0) return 1;
        var side = Sides(world, w);
        var prov = world.Provinces;
        var map = world.Map;
        int mine = side[x];
        bool Ours(int p) { int c = prov.Controller(p); return c >= 0 && side[c] == mine; }
        var reached = new bool[map.ProvinceCount + 1];
        if (Ours(cap))
        {
            var queue = new Queue<int>();
            queue.Enqueue(cap);
            reached[cap] = true;
            while (queue.Count > 0)
                foreach (int q in map.Province(queue.Dequeue()).Neighbors)
                    if (!reached[q] && Ours(q)) { reached[q] = true; queue.Enqueue(q); }
        }
        int line = 0, fed = 0;
        foreach (var p in map.Provinces)
        {
            if (prov.Controller(p.Id) != x) continue;
            bool front = false;
            foreach (int q in p.Neighbors)
            {
                int c = prov.Controller(q);
                if (c >= 0 && side[c] != 0 && side[c] != mine) { front = true; break; }
            }
            if (!front) continue;
            line++;
            if (reached[p.Id]) fed++;
        }
        return line == 0 ? 1 : fed / (double)line;
    }

    /// <summary>Kept as the factor it is in battle: what supply leaves of a country's forces.</summary>
    public static double SupplyFactor(WorldState world, War w, int x)
    {
        var s = S(world);
        return s.OutOfSupply + (1 - s.OutOfSupply) * Supply(world, w, x);
    }

    /// <summary>
    /// The forces each country and each side's helpers bring to each front this week. With
    /// armies (§6.17) a country fights with the units it has at that front; without, it splits
    /// its forces over its fronts by their length and its postures. Members without a front (far
    /// away, or great powers) add a share of their strength along their side's line, less what
    /// the enemy's air defence there stops.
    /// </summary>
    public static Dictionary<(int Front, int Country), Military.FrontForce> FrontForces(WorldState world, War w, IReadOnlyList<Front> fronts)
    {
        if (world.Army is not null) return UnitForces(world, w, fronts);
        var plain = PlainForces(world, w, fronts);
        var result = new Dictionary<(int, int), Military.FrontForce>(plain.Count);
        foreach (var (key, f) in plain) result[key] = new Military.FrontForce(f, f, f, 0);
        return result;
    }

    private static Dictionary<(int Front, int Country), Military.FrontForce> UnitForces(WorldState world, War w, IReadOnlyList<Front> fronts)
    {
        var s = S(world);
        var wars = world.Wars;
        var inFront = new SortedSet<int>();
        int total = 0;
        foreach (var f in fronts) { inFront.Add(f.A); inFront.Add(f.B); total += f.Contacts; }
        double Help(IEnumerable<int> members)
        {
            double h = 0;
            foreach (int m in members)
                if (!inFront.Contains(m)) h += Crises.Help(world, m) * (1 - s.Weakness * Math.Min(1, wars.Exhaustion(m)));
            return h;
        }
        double helpA = Help(w.SideA), helpB = Help(w.SideB);
        var factor = new SortedDictionary<int, double>();
        foreach (int x in inFront)
            factor[x] = SupplyFactor(world, w, x) * (1 - s.Weakness * Math.Min(1, wars.Exhaustion(x)));
        var result = new Dictionary<(int, int), Military.FrontForce>();
        for (int i = 0; i < fronts.Count; i++)
        {
            var f = fronts[i];
            double share = total > 0 ? f.Contacts / (double)total : 0;
            var a = Military.Armies.Has(world, f.A) ? Military.Armies.ForceAt(world, f.A, w.Id, f.B, s.Strength) : Plain(world, f.A, s);
            var b = Military.Armies.Has(world, f.B) ? Military.Armies.ForceAt(world, f.B, w.Id, f.A, s.Strength) : Plain(world, f.B, s);
            double ha = helpA * share * (1 - b.Cover), hb = helpB * share * (1 - a.Cover);
            double fa = factor[f.A], fb = factor[f.B];
            result[(i, f.A)] = new Military.FrontForce(a.Attack * fa + ha, a.Defence * fa + ha, a.UrbanAttack * fa + ha, a.Cover);
            result[(i, f.B)] = new Military.FrontForce(b.Attack * fb + hb, b.Defence * fb + hb, b.UrbanAttack * fb + hb, b.Cover);
        }
        return result;
    }

    /// <summary>A country with no army data (none today on the map) fights with its whole weight.</summary>
    private static Military.FrontForce Plain(WorldState world, int x, WarSettings s)
    {
        double f = world.Diplomacy.Definition.Strength(x) * s.Strength;
        return new Military.FrontForce(f, f, f, 0);
    }

    private static Dictionary<(int Front, int Country), double> PlainForces(WorldState world, War w, IReadOnlyList<Front> fronts)
    {
        var s = S(world);
        var wars = world.Wars;
        var weight = new SortedDictionary<int, double>();
        double total = 0;
        foreach (var f in fronts)
        {
            weight[f.A] = weight.GetValueOrDefault(f.A) + f.Contacts * s.Postures[(int)wars.Order(w.Id, f.A, f.B).Posture].Weight;
            weight[f.B] = weight.GetValueOrDefault(f.B) + f.Contacts * s.Postures[(int)wars.Order(w.Id, f.B, f.A).Posture].Weight;
            total += f.Contacts;
        }
        double Help(IEnumerable<int> members)
        {
            double h = 0;
            foreach (int m in members)
                if (!weight.ContainsKey(m)) h += Crises.Help(world, m) * (1 - s.Weakness * Math.Min(1, wars.Exhaustion(m)));
            return h;
        }
        double helpA = Help(w.SideA), helpB = Help(w.SideB);
        var force = new SortedDictionary<int, double>();
        foreach (int x in weight.Keys) force[x] = Force(world, x) * SupplyFactor(world, w, x);
        var result = new Dictionary<(int, int), double>();
        for (int i = 0; i < fronts.Count; i++)
        {
            var f = fronts[i];
            double share = total > 0 ? f.Contacts / total : 0;
            double wa = f.Contacts * s.Postures[(int)wars.Order(w.Id, f.A, f.B).Posture].Weight;
            double wb = f.Contacts * s.Postures[(int)wars.Order(w.Id, f.B, f.A).Posture].Weight;
            result[(i, f.A)] = force[f.A] * wa / weight[f.A] + helpA * share;
            result[(i, f.B)] = force[f.B] * wb / weight[f.B] + helpB * share;
        }
        return result;
    }

    /// <summary>Progress is slower into a crowded province: fighting street by street.</summary>
    public static double Ground(WorldState world, int province)
    {
        if (province <= 0) return 1;
        var s = S(world);
        double density = world.Society.ProvincePopulation(province) / Math.Max(1, world.Map.Province(province).AreaKm2);
        return density > s.UrbanDensity ? s.UrbanSlowdown : 1;
    }

    /// <summary>How much of a push gets through a hold, 0..1; the defender holds better on its side's own land.</summary>
    private static double Gain(WorldState world, War w, double push, double hold, int contest, int defender)
    {
        if (push <= 0 || contest <= 0) return 0;
        if (w.SideOf(world.Provinces.Owner(contest)) == w.SideOf(defender)) hold *= S(world).OwnGround;
        return push / Math.Max(1e-9, push + hold);
    }

    // ---- the week of a war -------------------------------------------------------------------

    /// <summary>
    /// One week of a war: each front moves, provinces change hands, and every member tires by
    /// its losses, its occupied land and the time at war. Runs after the parallel phase.
    /// </summary>
    internal static void Step(WorldState world, War w, int day, Rng rng)
    {
        var s = S(world);
        var wars = world.Wars;
        var fronts = BuildFronts(world, w);
        wars.SetFronts(w.Id, fronts);
        var forces = FrontForces(world, w, fronts);
        var weight = new SortedDictionary<int, double>();
        foreach (var f in fronts)
        {
            weight[f.A] = weight.GetValueOrDefault(f.A) + f.Contacts;
            weight[f.B] = weight.GetValueOrDefault(f.B) + f.Contacts;
        }
        var wear = new SortedDictionary<int, double>();
        var next = new List<Front>(fronts.Count);
        bool moved = false;
        for (int i = 0; i < fronts.Count; i++)
        {
            var f = fronts[i];
            var pa = s.Postures[(int)wars.Order(w.Id, f.A, f.B).Posture];
            var pb = s.Postures[(int)wars.Order(w.Id, f.B, f.A).Posture];
            var fa = forces[(i, f.A)];
            var fb = forces[(i, f.B)];
            double pushA = Ground(world, f.ContestA) < 1 ? fa.UrbanAttack : fa.Attack;
            double pushB = Ground(world, f.ContestB) < 1 ? fb.UrbanAttack : fb.Attack;
            double gainA = Gain(world, w, pushA * pa.Attack, fb.Defence * pb.Defence, f.ContestA, f.B);
            double gainB = Gain(world, w, pushB * pb.Attack, fa.Defence * pa.Defence, f.ContestB, f.A);
            double net = gainA - gainB + s.Noise * (2 * rng.NextFloat() - 1) * Math.Max(pa.Attack, pb.Attack);
            double move = s.Speed * net * Ground(world, net > 0 ? f.ContestA : f.ContestB);
            double progA = f.ProgressA, progB = f.ProgressB;
            if (move > 0) { progA += move; progB = Math.Max(0, progB - move); }
            else { progB -= move; progA = Math.Max(0, progA + move); }
            if (progA >= 1 && f.ContestA > 0) { Take(world, w, f.ContestA, f.A, day); progA = 0; moved = true; }
            else if (progB >= 1 && f.ContestB > 0) { Take(world, w, f.ContestB, f.B, day); progB = 0; moved = true; }
            next.Add(f with { ProgressA = Math.Min(1, progA), ProgressB = Math.Min(1, progB) });
            if (world.Army is { } army)
            {
                // units bleed, and the people count the losses (§6.17)
                double mix = 0.5 * (pa.Wear + pb.Wear);
                double ownA = 0.5 * (fa.Attack + fa.Defence), ownB = 0.5 * (fb.Attack + fb.Defence);
                var ms = army.Definition.Army;
                if (army.Has(f.A))
                {
                    double lost = Military.Armies.Losses(world, f.A, w.Id, f.B, mix, ownA, ownB);
                    wear[f.A] = wear.GetValueOrDefault(f.A) + ms.CasualtyExhaustion * lost / Math.Max(1, army.Men(f.A) + lost);
                }
                if (army.Has(f.B))
                {
                    double lost = Military.Armies.Losses(world, f.B, w.Id, f.A, mix, ownB, ownA);
                    wear[f.B] = wear.GetValueOrDefault(f.B) + ms.CasualtyExhaustion * lost / Math.Max(1, army.Men(f.B) + lost);
                }
            }
            else
            {
                double hard = s.ExhaustionFight * Math.Max(pa.Wear, pb.Wear);
                wear[f.A] = wear.GetValueOrDefault(f.A) + hard * f.Contacts / weight[f.A];
                wear[f.B] = wear.GetValueOrDefault(f.B) + hard * f.Contacts / weight[f.B];
            }
        }
        wars.SetFronts(w.Id, next);
        if (moved) wars.SetFronts(w.Id, BuildFronts(world, w));

        foreach (int m in w.SideA.Concat(w.SideB))
        {
            double e = s.ExhaustionWeek * (w.IsMain(m) ? 1 : 0.5) + wear.GetValueOrDefault(m)
                + s.ExhaustionOccupied * OccupiedShare(world, m) + (CapitalLost(world, m) ? s.ExhaustionCapital : 0);
            wars.Exhaust(m, e);
            Weary(world, m, day, fading: false);
        }
    }

    /// <summary>A province changes hands. Taking back one's own side's land gives it back as it was.</summary>
    internal static void Take(WorldState world, War w, int province, int taker, int day)
    {
        var prov = world.Provinces;
        var wars = world.Wars;
        int before = prov.Controller(province);
        if (wars.Taken(w.Id).TryGetValue(province, out var held) && w.SideOf(held.Controller) == w.SideOf(taker))
        {
            prov.Restore(province, held.Controller, held.Occupier, held.Share);
            wars.Forget(w.Id, province);
        }
        else
        {
            wars.RecordTaken(w.Id, province, new HeldBefore(before, prov.Occupier(province), prov.OccupiedShare(province)));
            prov.SetControl(province, taker);
        }
        var s = S(world);
        string src = $"war:{w.Id}:{province}:{day}";
        string where = world.Map.Province(province).Name;
        if (world.Politics.Has(taker) && world.Politics.HasElite(taker, EliteKind.Army))
            world.Modifiers.Add(taker, Modifier.OnElite(src, $"Cephede ilerleme: {where}", (int)EliteKind.Army, s.ArmyTaken, day, 365, 0));
        if (before >= 0 && world.Politics.Has(before) && world.Politics.HasElite(before, EliteKind.Army))
            world.Modifiers.Add(before, Modifier.OnElite(src, $"Cephede kayıp: {where}", (int)EliteKind.Army, s.ArmyLost, day, 365, 0));
        world.Events.Add(new WorldEvent(day, taker, EventKind.ProvinceTaken, $"{province}:{(before >= 0 ? Tag(world, before) : "")}", Motive.None));
    }

    /// <summary>Share of a country's people living in its provinces that a war now going on took from it.</summary>
    public static double OccupiedShare(WorldState world, int country)
    {
        var prov = world.Provinces;
        double total = 0, held = 0;
        foreach (var p in world.Map.Provinces)
        {
            if (prov.Owner(p.Id) != country) continue;
            double pop = world.Society.ProvincePopulation(p.Id);
            total += pop;
            if (prov.Controller(p.Id) != country && world.Wars.TakenInWar(p.Id)) held += pop;
        }
        return total > 0 ? held / total : 0;
    }

    public static bool CapitalLost(WorldState world, int country)
    {
        int cap = world.Crises.Definition.Capital(country);
        return cap > 0 && world.Provinces.Controller(cap) != country && world.Wars.TakenInWar(cap);
    }

    /// <summary>
    /// The people tire of war, by who they are (§6.16): everyone a little, the young of military
    /// age more (the more with conscription), the countryside that sends most soldiers more.
    /// With <paramref name="fading"/>, the war is over and what is left of it fades in a year.
    /// </summary>
    internal static void Weary(WorldState world, int country, int day, bool fading)
    {
        if (!world.Society.Has(country) || !world.Politics.Has(country)) return;
        var s = S(world);
        var mods = world.Modifiers;
        mods.RemoveSource(country, "war:weary");
        mods.RemoveSource(country, "war:weary-young");
        mods.RemoveSource(country, "war:weary-rural");
        double e = Math.Min(1.5, world.Wars.Exhaustion(country));
        if (e < 0.01) return;
        int conscription = world.Politics.Definition.FindPolicy("conscription") is { } p ? world.Politics.PolicyLevel(country, p.Index) : 0;
        int fade = fading ? 365 : 0;
        mods.Add(country, new Modifier("war:weary", "Savaş yorgunluğu", Stat.Approval, s.Weariness * e, Modifier.NoLean, -1,
            CellSelector.All, day, fade, 0));
        mods.Add(country, new Modifier("war:weary-young", "Savaş yorgunluğu: askerlik çağındakiler", Stat.Approval,
            s.WearinessYoung * e * (1 + 0.5 * conscription), Modifier.NoLean, -1, CellSelector.Only(SocietyAxis.Age, (int)AgeBand.From18To29), day, fade, 0));
        mods.Add(country, new Modifier("war:weary-rural", "Savaş yorgunluğu: kırsal", Stat.Approval, s.WearinessRural * e, Modifier.NoLean, -1,
            CellSelector.Only(SocietyAxis.Settlement, (int)Settlement.Rural), day, fade, 0));
    }

    // ---- how it stands -------------------------------------------------------------------------

    /// <summary>
    /// How the war stands for <paramref name="side"/> (a main country), -1..1: the enemy's land
    /// held against its own land lost, the enemy's exhaustion against its own, the capitals.
    /// </summary>
    public static double Score(WorldState world, War w, int side)
    {
        int enemy = w.Enemy(side);
        var wars = world.Wars;
        double s = OccupiedShare(world, enemy) - OccupiedShare(world, side) + 0.5 * (wars.Exhaustion(enemy) - wars.Exhaustion(side))
            + (CapitalLost(world, enemy) ? 0.2 : 0) - (CapitalLost(world, side) ? 0.2 : 0);
        return Math.Clamp(s, -1, 1);
    }

    /// <summary>What a peace is worth to its winner, in the units of <see cref="Score"/>: the demand, each province by its people, reparations.</summary>
    public static double TermsValue(WorldState world, War w, PeaceTerms t)
    {
        if (t.Winner < 0) return 0;
        int loser = w.Enemy(t.Winner);
        double v = 0;
        if (t.Demand)
            v += t.Winner == w.Attacker || w.Demand.Kind is DemandKind.Recognise or DemandKind.Renounce
                ? 0.4 * Crises.Stake(world, w.Demand) : 0.05;
        double pop = 0;
        foreach (var p in world.Map.Provinces)
            if (world.Provinces.Owner(p.Id) == loser) pop += world.Society.ProvincePopulation(p.Id);
        foreach (int p in t.Cede) v += 0.1 + 3 * world.Society.ProvincePopulation(p) / Math.Max(1, pop);
        return v + 0.08 * t.Reparations;
    }

    /// <summary>What a peace is worth to <paramref name="country"/>'s side: the winner gains what the loser gives.</summary>
    public static double ValueFor(WorldState world, War w, PeaceTerms t, int country)
    {
        if (t.Winner < 0) return 0;
        double v = TermsValue(world, w, t);
        return w.SideOf(country) == t.Winner ? v : -v;
    }

    /// <summary>The peaces a main side may put on the table: white, its own win in steps, or its own loss in steps.</summary>
    public static List<PeaceTerms> Presets(WorldState world, War w, int me)
    {
        int enemy = w.Enemy(me);
        var cede = Cedable(world, w, me);
        var list = new List<PeaceTerms> { PeaceTerms.White, new(me, true, [], 0) };
        if (cede.Count > 0) list.Add(new(me, true, cede, 0));
        list.Add(new(me, true, cede, 1));
        list.Add(new(me, true, cede, 2));
        list.Add(new(enemy, true, [], 0));
        list.Add(new(enemy, true, [], 1));
        var theirs = Cedable(world, w, enemy);
        if (theirs.Count > 0) list.Add(new(enemy, true, theirs, 1));
        return list;
    }

    // ---- what happens --------------------------------------------------------------------------

    /// <summary>
    /// The challenger goes to war over its demand. Whoever stood by either side in the crisis is
    /// in the war; each main side calls its security partners. The two sides turn on each
    /// other, the world judges who struck first, and each people rally behind its leader.
    /// </summary>
    internal static War Declare(WorldState world, Crisis c, int day, Motive motive)
    {
        var s = S(world);
        var cl = world.Crises.Definition.Clash;
        var (a, b) = SidesOf(c);
        var calls = new List<CallToArms>();
        foreach (var (main, enemy, members) in new[] { (c.Challenger, c.Target, a), (c.Target, c.Challenger, b) })
            foreach (int p in Crises.Partners(world, main).Distinct().Order())
                if (!a.Contains(p) && !b.Contains(p) && !Crises.Partners(world, enemy).Contains(p) && calls.All(x => x.Country != p))
                    calls.Add(new CallToArms(p, main, day));
        Crises.End(world, c, day);
        var w = world.Wars.Add(c.Challenger, c.Target, c.Demand, day, a, b, calls);
        var plan = new ForeignPlan();
        string src = $"war:{w.Id}";
        foreach (var (side, other) in new[] { (c.Challenger, c.Target), (c.Target, c.Challenger) })
        {
            string label = $"Savaş: {Name(world, other)}";
            Foreign.Rel(plan, side, other, RelationStat.Opinion, -1, src, label, cl.Opinion, day, 1825, 1.0 / 3);
            Foreign.Rel(plan, side, other, RelationStat.Trust, -1, src, label, cl.Trust, day, 1825, 1.0 / 3);
            Foreign.Rel(plan, side, other, RelationStat.Public, -1, src, label, cl.Public, day, 1825, 1.0 / 3);
            double rally = side == c.Challenger ? s.RallyAttacker : s.RallyDefender;
            if (rally > 0 && world.Society.Has(side))
                plan.People.Add((side, new Modifier($"{src}:rally", $"{Name(world, other)} ile savaş: kenetlenme", Stat.Approval, rally,
                    Modifier.NoLean, -1, CellSelector.All, day, s.RallyDays, 0)));
        }
        foreach (int g in a.Skip(1).Concat(b.Skip(1)))
        {
            int against = w.Enemy(w.SideOf(g));
            Foreign.Rel(plan, against, g, RelationStat.Opinion, -1, src, $"Savaşta karşı tarafta: {Name(world, g)}", cl.GuarantorOpinion, day, 1825, 1.0 / 3);
        }
        Foreign.React(world, plan, c.Challenger, c.Target, s.React, src, $"Savaş açtı: {Name(world, c.Challenger)}", day);
        Foreign.Apply(world, plan);
        world.Wars.SetFronts(w.Id, BuildFronts(world, w));
        world.Events.Add(new WorldEvent(day, c.Challenger, EventKind.WarDeclared, $"{Tag(world, c.Target)}:{Crises.DemandKey(world, c.Demand)}", motive));
        foreach (int g in a.Skip(1).Concat(b.Skip(1)))
            world.Events.Add(new WorldEvent(day, g, EventKind.WarJoined, Tag(world, w.SideOf(g)), motive));
        return w;
    }

    internal static void SetPosture(WorldState world, War w, int country, int enemy, Posture posture, int target)
    {
        world.Wars.SetOrder(w.Id, country, enemy, posture, target);
        world.Wars.SetFronts(w.Id, BuildFronts(world, w));
    }

    internal static void Offer(WorldState world, War w, int from, PeaceTerms t, int day, Motive motive)
    {
        world.Wars.Replace(w with { Offer = new PeaceOffer(from, t, day) });
        world.Events.Add(new WorldEvent(day, from, EventKind.PeaceOffered, $"{Tag(world, w.Enemy(from))}:{TermsKey(world, t)}", motive));
    }

    internal static void Refuse(WorldState world, War w, int country, int day, Motive motive)
    {
        if (w.Offer is not { } o) return;
        world.Wars.Replace(w with { Offer = null });
        world.Events.Add(new WorldEvent(day, country, EventKind.PeaceRefused, $"{Tag(world, o.From)}:{TermsKey(world, o.Terms)}", motive));
    }

    /// <summary>"white" or "WINNER:demand:provinces:reparations", for news.</summary>
    public static string TermsKey(WorldState world, PeaceTerms t)
        => t.Winner < 0 ? "white" : $"{Tag(world, t.Winner)}:{(t.Demand ? 1 : 0)}:{t.Cede.Count}:{t.Reparations}";

    /// <summary>
    /// The war ends on these terms: the demand is met or dropped, claimed provinces change owner
    /// with their people, reparations start, everything else the war took goes back. The winner's
    /// leader and army gain, the loser's lose; what is left of the weariness fades in a year.
    /// </summary>
    internal static void MakePeace(WorldState world, War w, PeaceTerms t, int day, Motive motive)
    {
        var s = S(world);
        var wars = world.Wars;
        var cr = world.Crises;
        var ceded = new HashSet<int>(t.Cede);
        if (t.Winner >= 0 && !t.IsWhite)
        {
            int winner = t.Winner, loser = w.Enemy(winner);
            if (t.Demand)
            {
                if (winner == w.Attacker)
                    Crises.Fulfil(world, new Crisis(0, w.Attacker, w.Defender, w.Demand, Stage.Ultimatum, w.Start, w.Start, false, []), day);
                else if (w.Demand.Kind == DemandKind.Recognise) cr.SetStatus(w.Demand.Claim, ClaimStatus.Renounced);
                else if (w.Demand.Kind == DemandKind.Renounce) cr.SetStatus(w.Demand.Claim, ClaimStatus.Recognised);
            }
            foreach (int p in t.Cede) Cede(world, p, loser, winner, day);
            if (t.Reparations > 0) wars.AddReparation(loser, winner, t.Reparations * s.ReparationStep, day + 365 * s.ReparationYears);
            var plan = new ForeignPlan();
            string src = $"peace:{w.Id}";
            foreach (var (x, win) in new[] { (winner, true), (loser, false) })
            {
                if (world.Society.Has(x))
                    plan.People.Add((x, new Modifier(src, win ? $"{Name(world, w.Enemy(x))} ile savaş: zafer" : $"{Name(world, w.Enemy(x))} ile savaş: yenilgi",
                        Stat.Approval, win ? s.WinnerApproval : s.LoserApproval, Modifier.NoLean, -1, CellSelector.All, day, win ? 365 : 730, win ? 0 : 0.2)));
                Foreign.Elites(world, plan, x, src, win ? "Savaşta zafer" : "Savaşta yenilgi", win ? s.ArmyWinner : s.ArmyLoser, day, 730, win ? 0 : 0.3, EliteKind.Army);
                cr.ChangeResolve(x, win ? s.PeaceResolve : -s.PeaceResolve);
            }
            Foreign.Apply(world, plan);
        }
        foreach (var (p, held) in wars.Taken(w.Id).ToList())
            if (!ceded.Contains(p)) world.Provinces.Restore(p, held.Controller, held.Occupier, held.Share);
        wars.Remove(w);
        cr.MarkPair(w.Attacker, w.Defender, day);
        foreach (int m in w.SideA.Concat(w.SideB))
            if (!wars.AtWar(m)) Weary(world, m, day, fading: true);
        world.Events.Add(new WorldEvent(day, w.Attacker, EventKind.PeaceSigned, $"{Tag(world, w.Defender)}:{TermsKey(world, t)}", motive));
    }

    /// <summary>
    /// A province changes owner with its people (§6.16). The loser's cells shrink and the
    /// winner's grow by the province's share; the people take on the winner's mix of views, a
    /// simplification until provinces keep their own cells. GDP moves with them.
    /// </summary>
    internal static void Cede(WorldState world, int province, int from, int to, int day)
    {
        double pop = world.Society.ProvincePopulation(province);
        double share = world.Society.Has(from) ? pop / Math.Max(1, world.Society.Population(from)) : 0;
        world.Provinces.SetOwner(province, to);
        world.Society.MoveProvince(province, from, to);
        world.Economy.MoveGdp(from, to, share);
        world.Events.Add(new WorldEvent(day, to, EventKind.ProvinceCeded, $"{province}:{Tag(world, from)}", Motive.None));
    }

    /// <summary>A partner joins the side that called it.</summary>
    internal static void Join(WorldState world, War w, int country, int side, int day, Motive motive)
    {
        var calls = w.Calls.Where(c => c.Country != country).ToArray();
        var next = side == w.Attacker
            ? w with { SideA = [.. w.SideA, country], Calls = calls }
            : w with { SideB = [.. w.SideB, country], Calls = calls };
        world.Wars.Replace(next);
        var plan = new ForeignPlan();
        string src = $"war:{w.Id}:joined:{country}";
        Foreign.Rel(plan, w.Enemy(side), country, RelationStat.Opinion, -1, src, $"Savaşta karşı tarafta: {Name(world, country)}",
            world.Crises.Definition.Clash.GuarantorOpinion, day, 1825, 1.0 / 3);
        Foreign.Rel(plan, side, country, RelationStat.Opinion, -1, src, $"Savaşta yanımızda: {Name(world, country)}",
            world.Crises.Definition.Guarantee.GivenOpinion, day, 1095, 0.3);
        Foreign.Approval(world, plan, country, side, 0.02, src, $"{Name(world, side)} yanında savaşa girildi", day, 365, 0);
        Foreign.Apply(world, plan);
        world.Wars.SetFronts(w.Id, BuildFronts(world, next));
        world.Events.Add(new WorldEvent(day, country, EventKind.WarJoined, Tag(world, side), motive));
    }

    /// <summary>A partner does not come: the one that called trusts it less.</summary>
    internal static void Decline(WorldState world, War w, int country, int day, Motive motive)
    {
        var call = w.Calls.First(c => c.Country == country);
        world.Wars.Replace(w with { Calls = w.Calls.Where(c => c.Country != country).ToArray() });
        var plan = new ForeignPlan();
        Foreign.Rel(plan, call.Side, country, RelationStat.Trust, -1, $"war:{w.Id}:declined:{country}", $"Savaşta yalnız bıraktı: {Name(world, country)}",
            world.Crises.Definition.Guarantee.RefusedTreaty, day, 1095, 0.3);
        Foreign.Apply(world, plan);
        world.Events.Add(new WorldEvent(day, country, EventKind.WarCallRefused, Tag(world, call.Side), motive));
    }

    /// <summary>
    /// A partner leaves the war on its own: what it took goes back, and the side it left, and
    /// everyone, trust it less, as for a broken guarantee.
    /// </summary>
    internal static void Leave(WorldState world, War w, int country, int day, Motive motive)
    {
        var wars = world.Wars;
        var g = world.Crises.Definition.Guarantee;
        int side = w.SideOf(country);
        var next = side == w.Attacker
            ? w with { SideA = w.SideA.Where(x => x != country).ToArray() }
            : w with { SideB = w.SideB.Where(x => x != country).ToArray() };
        wars.Replace(next);
        foreach (var (p, held) in wars.Taken(w.Id).ToList())
            if (world.Provinces.Controller(p) == country)
            {
                world.Provinces.Restore(p, held.Controller, held.Occupier, held.Share);
                wars.Forget(w.Id, p);
            }
        wars.ClearOrders(w.Id, country);
        wars.SetFronts(w.Id, BuildFronts(world, next));
        var plan = new ForeignPlan();
        string src = $"war:{w.Id}:left:{country}";
        string label = $"Savaştan çekildi: {Name(world, country)}";
        Foreign.Rel(plan, side, country, RelationStat.Trust, -1, src, label, g.BrokenTrust, day, 1825, 0.3);
        foreach (int x in world.Diplomacy.Definition.Actors)
            if (x != country && x != side)
                Foreign.Rel(plan, x, country, RelationStat.Trust, -1, src, label, g.BrokenOthers, day, 1095, 0);
        Foreign.Apply(world, plan);
        world.Crises.ChangeResolve(country, g.BrokenResolve);
        if (!wars.AtWar(country)) Weary(world, country, day, fading: true);
        world.Events.Add(new WorldEvent(day, country, EventKind.WarLeft, Tag(world, side), motive));
    }

    // ---- the economy of war ----------------------------------------------------------------------

    /// <summary>Yearly cost of the country's wars and reparations, % of its GDP; reparations received count against it.</summary>
    public static double CostOf(WorldState world, int country)
    {
        if (Settings(world) is not { } s) return 0;
        var wars = world.Wars;
        double cost = 0;
        foreach (var w in wars.Of(country)) cost += w.IsMain(country) ? s.Cost : s.AllyCost;
        foreach (var (payer, payee, share, until) in wars.ReparationsOf(country))
        {
            if (world.Day > until) continue;
            if (payer == country) cost += share;
            else if (world.Economy.Has(payer) && world.Economy.Has(country))
                cost -= share * world.Economy.Start(payer).Gdp / Math.Max(1e-9, world.Economy.Start(country).Gdp);
        }
        return cost;
    }

    /// <summary>Growth points the country loses to its wars: fighting, and the land and people it lost.</summary>
    public static double GrowthOf(WorldState world, int country)
    {
        if (Settings(world) is not { } s || !world.Wars.AtWar(country)) return 0;
        bool main = world.Wars.Of(country).Any(w => w.IsMain(country));
        return s.Growth * (main ? 1 : 0.5) + s.OccupiedGrowth * OccupiedShare(world, country);
    }
}
