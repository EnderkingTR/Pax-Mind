using PaxMind.Core.Military;

namespace PaxMind.Core.Diagnostics;

/// <summary>
/// Watches the fighting day by day and measures it (§10.6): how long battles last and who wins
/// them by the odds, how soon a unit in battle is worn, how long sieges take, how soon a war takes
/// its first province. The numbers are compared with the targets in TASARIM.md §6.16.1 when the
/// army settings are tuned.
/// </summary>
public sealed class Balance
{
    private sealed class Fight
    {
        public int Start, Holder;
        public double Ratio; // the attackers' men against the defenders' on the first day
    }

    private readonly Dictionary<int, Fight> _fights = [];
    private readonly Dictionary<int, (int Start, int Holder)> _sieges = [];
    private readonly Dictionary<int, int> _inBattleSince = []; // unit -> first day of its current battle
    private readonly HashSet<int> _wars = [];
    private readonly Dictionary<int, int> _firstSeen = [];
    private WorldEvent? _lastEvent;

    /// <summary>Units that came into a battle already worn.</summary>
    public int EnteredWorn { get; private set; }

    public List<(double Ratio, int Days, bool AttackerWon)> Battles { get; } = [];
    public List<int> DaysToWorn { get; } = [];
    public List<(int Days, bool Taken)> Sieges { get; } = [];
    public List<int> DaysToFirstProvince { get; } = [];
    public List<int> WarLengths { get; } = [];
    private readonly Dictionary<int, int> _warStart = [];
    public List<double> MoraleOfBesiegers { get; } = [];

    /// <summary>A new game starts: ids of wars, units and provinces mean new things.</summary>
    public void NewGame()
    {
        _fights.Clear();
        _sieges.Clear();
        _inBattleSince.Clear();
        _firstSeen.Clear();
        _wars.Clear();
        _warStart.Clear();
        _lastEvent = null;
    }

    public void Day(WorldState w)
    {
        if (w.Army is not { } army) return;
        int day = w.Day;
        var s = army.Definition.Army;
        var here = new Dictionary<int, List<Unit>>();
        for (int c = 0; c < w.Map.CountryCount; c++)
        {
            double cap = Armies.MoraleCap(w, c);
            foreach (var u in army.Of(c))
            {
                if (u.InBattle)
                {
                    if (!here.TryGetValue(u.Location, out var l)) here[u.Location] = l = [];
                    l.Add(u);
                    // from the first day of a battle the unit entered fit; once, until it leaves battle
                    if (!_inBattleSince.ContainsKey(u.Id)) _inBattleSince[u.Id] = Armies.Worn(s, u, cap) ? -1 : day;
                    else if (_inBattleSince[u.Id] >= 0 && Armies.Worn(s, u, cap)) { DaysToWorn.Add(day - _inBattleSince[u.Id]); _inBattleSince[u.Id] = -1; }
                    if (_inBattleSince[u.Id] < 0 && day == _firstSeen.GetValueOrDefault(u.Id, day)) EnteredWorn++;
                    _firstSeen.TryAdd(u.Id, day);
                }
                else { _inBattleSince.Remove(u.Id); _firstSeen.Remove(u.Id); }
                if (w.Wars.Sieges.ContainsKey(u.Location) && Moves.Hostile(w, c, w.Provinces.Controller(u.Location))) MoraleOfBesiegers.Add(u.Morale);
            }
        }

        // battles: a province with units in battle; it ends when no one fights there any more
        foreach (var (p, units) in here)
            if (!_fights.ContainsKey(p))
            {
                int holder = w.Provinces.Controller(p);
                double att = units.Where(u => Moves.Hostile(w, u.Country, holder)).Sum(u => u.Men);
                double dfn = units.Where(u => !Moves.Hostile(w, u.Country, holder)).Sum(u => u.Men);
                _fights[p] = new Fight { Start = day, Holder = holder, Ratio = att / Math.Max(1, dfn) };
            }
        foreach (var p in _fights.Keys.Where(p => !here.ContainsKey(p)).ToList())
        {
            var f = _fights[p];
            // the attacker won if no defender is left there: its units stay to besiege, or took it
            bool attackerWon = w.Provinces.Controller(p) != f.Holder
                || Enumerable.Range(0, w.Map.CountryCount).Any(c => Moves.Hostile(w, c, f.Holder) && army.Of(c).Any(u => u.Location == p));
            Battles.Add((f.Ratio, day - f.Start, attackerWon && !army.Of(f.Holder).Any(u => u.Location == p)));
            _fights.Remove(p);
        }

        // sieges: from the first day of progress to the fall, or to the end without it
        foreach (var (p, _) in w.Wars.Sieges)
            if (!_sieges.ContainsKey(p)) _sieges[p] = (day, w.Provinces.Controller(p));
        foreach (var p in _sieges.Keys.Where(p => !w.Wars.Sieges.ContainsKey(p)).ToList())
        {
            var (start, holder) = _sieges[p];
            Sieges.Add((day - start, w.Provinces.Controller(p) != holder));
            _sieges.Remove(p);
        }

        // wars: length, and days to the first province taken
        foreach (var war in w.Wars.All) _warStart.TryAdd(war.Id, war.Start);
        foreach (var id in _warStart.Keys.Where(id => w.Wars.Find(id) is null).ToList())
        {
            WarLengths.Add(day - _warStart[id]);
            _warStart.Remove(id);
        }
        // the day's new events (back to the last one seen): the first province a war takes
        var fresh = new List<WorldEvent>();
        var all = w.Events.All;
        for (int i = all.Count - 1; i >= 0 && !ReferenceEquals(all[i], _lastEvent); i--) fresh.Add(all[i]);
        if (all.Count > 0) _lastEvent = all[^1];
        for (int i = fresh.Count - 1; i >= 0; i--)
        {
            var e = fresh[i];
            if (e.Kind != EventKind.ProvinceTaken) continue;
            foreach (var war in w.Wars.Of(e.Country).Where(x => !_wars.Contains(x.Id)).ToList())
            {
                _wars.Add(war.Id);
                DaysToFirstProvince.Add(e.Day - war.Start);
            }
        }
    }

    public IEnumerable<string> Report(int warsStarted)
    {
        static string Q(IEnumerable<double> xs)
        {
            var v = xs.OrderBy(x => x).ToList();
            if (v.Count == 0) return "none";
            double At(double q) => v[(int)Math.Min(v.Count - 1, Math.Floor(q * v.Count))];
            return $"n {v.Count}, median {At(0.5):0.#}, 25% {At(0.25):0.#}, 75% {At(0.75):0.#}";
        }
        yield return $"battles (days): {Q(Battles.Select(b => (double)b.Days))}";
        foreach (var (lo, hi) in new[] { (0.0, 0.67), (0.67, 1.5), (1.5, 3.0), (3.0, 1e9) })
        {
            var b = Battles.Where(x => x.Ratio >= lo && x.Ratio < hi).ToList();
            if (b.Count == 0) continue;
            yield return $"  men ratio {lo:0.##}-{(hi > 1e8 ? "∞" : hi.ToString("0.##"))}: {b.Count} battles, attacker won {100.0 * b.Count(x => x.AttackerWon) / b.Count:0}%, median {b.OrderBy(x => x.Days).ElementAt(b.Count / 2).Days} days";
        }
        yield return $"days in battle until a unit is worn: {Q(DaysToWorn.Select(d => (double)d))}; {EnteredWorn} came into a battle already worn";
        yield return $"sieges (days): {Q(Sieges.Select(x => (double)x.Days))}; taken {Sieges.Count(x => x.Taken)} of {Sieges.Count}";
        yield return $"morale of besiegers: {Q(MoraleOfBesiegers.Select(m => m * 100))} (percent)";
        yield return $"war length (days): {Q(WarLengths.Select(d => (double)d))}; {WarLengths.Count(d => d > 60)} lasted over 60 days";
        yield return $"days to a war's first province: {Q(DaysToFirstProvince.Select(d => (double)d))}; {warsStarted - DaysToFirstProvince.Count} of {warsStarted} wars took none";
    }
}
