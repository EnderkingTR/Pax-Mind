using System.Globalization;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Conflict;


/// <summary>
/// Follows every crisis of a long game (§10.6): what was demanded, how far up the ladder it went, and
/// what a leader whose ultimatum ran out was choosing between. Shows why crises do or do not become wars.
/// </summary>
internal sealed class CrisisCount(WorldState w)
{
    private readonly Dictionary<int, (string Kind, Stage Top)> _open = [];
    private readonly List<(string Kind, Stage Top)> _closed = [];
    private readonly HashSet<int> _weighed = [];
    private readonly List<(string Kind, int Me, int Them, double War, double Clash, double Back, double Odds, bool Can, bool War1, bool Op)> _choices = [];

    private readonly Dictionary<int, WarMotion> _motions = [];
    private readonly List<string> _fates = [], _peaces = [];
    private readonly Dictionary<int, (War War, double Score, double Tired)> _wars = [];

    private readonly HashSet<string> _farClashes = [];

    private string KindOf(Crisis c) => Claims.LandOf(w, c.Demand) > 0 ? "Land" : c.Demand.Kind.ToString();

    public void Day()
    {
        var now = new HashSet<int>();
        // what became of each motion for a war
        foreach (var e in w.Events.All.Reverse().TakeWhile(e => e.Day >= w.Day - 1).Where(e => e.Kind == EventKind.Clash))
            if (w.Map.TryGetCountry(e.Subject.Split(':')[0], out var struck) && !w.Contacts.Near(e.Country, struck.Index))
                _farClashes.Add($"{w.Map.Countries[e.Country].Tag}>{struck.Tag}@{e.Day / 365}");
        foreach (var war in w.Wars.All) _wars[war.Id] = (war, Wars.Score(w, war, war.Attacker), w.Wars.Exhaustion(war.Attacker));
        foreach (var (id, was) in _wars.Where(x => w.Wars.All.All(o => o.Id != x.Key)).ToList())
        {
            _wars.Remove(id);
            string how = string.Join(" ", w.Events.All.Where(e => e.Day >= w.Day - 1 && e.Kind == EventKind.PeaceSigned
                && (e.Country == was.War.Attacker || e.Country == was.War.Defender)).Select(e => e.Subject).Distinct());
            _peaces.Add((w.Contacts.Near(was.War.Attacker, was.War.Defender) ? "" : "FAR ") + $"{w.Map.Countries[was.War.Attacker].Tag}>{w.Map.Countries[was.War.Defender].Tag} {was.War.Demand.Kind} {(w.Day - was.War.Start) / 30} months, score {was.Score.ToString("0.00", CultureInfo.InvariantCulture)}, tired {was.Tired.ToString("0.00", CultureInfo.InvariantCulture)}, {how}");
        }
        for (int x = 0; x < w.Map.CountryCount; x++)
        {
            var m = w.Wars.MotionOf(x);
            if (m is not null) _motions[x] = m;
            else if (_motions.Remove(x, out var gone))
                _fates.Add($"{w.Map.Countries[x].Tag}>{w.Map.Countries[gone.Target].Tag} " + (w.Wars.Between(x, gone.Target) is not null ? "war"
                    : WarMotions.Check(w, x, gone.Target, gone.Demand, gone.Crisis, pending: false, gone.Operation) ?? "voted down"));
        }
        foreach (var c in w.Crises.All)
        {
            now.Add(c.Id);
            _open[c.Id] = (KindOf(c), _open.TryGetValue(c.Id, out var was) && was.Top > c.Stage ? was.Top : c.Stage);
            // the last look at a crisis before its leader's day to decide
            if (c.Stage != Stage.Ultimatum || w.Day + 1 < Crises.Deadline(w, c) || !w.Politics.Has(c.Challenger) || !_weighed.Add(c.Id)) continue;
            int me = c.Challenger;
            double odds = Crises.Odds(w, c, me);
            _choices.Add((KindOf(c), me, c.Target, WarMind.DeclareValue(w, c, me), CrisisMind.ClashValue(w, c, me, odds), CrisisMind.BackDownValue(w, Stage.Ultimatum), odds,
                Wars.CheckDeclare(w, c, me, w.Day + 1) is null, WarMotions.WouldPass(w, me, c.Target, c.Demand, false), WarMotions.WouldPass(w, me, c.Target, c.Demand, true)));
        }
        foreach (int id in _open.Keys.Where(k => !now.Contains(k)).ToList())
        {
            _closed.Add(_open[id]);
            _open.Remove(id);
        }
    }

    public void Report()
    {
        string F(double v) => v.ToString("+0.000;-0.000", CultureInfo.InvariantCulture);
        foreach (var g in _closed.GroupBy(c => c.Kind).OrderByDescending(g => g.Count()))
            Console.WriteLine($"  crises {g.Key,-10} {g.Count(),4}: " + string.Join(", ", Enum.GetValues<Stage>().Select(s => $"{s} {g.Count(c => c.Top == s)}")));
        foreach (var g in _choices.GroupBy(c => c.Kind).OrderByDescending(g => g.Count()))
        {
            var best = g.OrderByDescending(c => c.War - Math.Max(c.Clash, c.Back)).First();
            Console.WriteLine($"  at the deadline {g.Key,-10} {g.Count(),3}: war {F(g.Average(c => c.War))}, clash {F(g.Average(c => c.Clash))}, back {F(g.Average(c => c.Back))}, odds {g.Average(c => c.Odds):0.00}; "
                + $"may declare {g.Count(c => c.Can)}, war passes {g.Count(c => c.War1)}, operation passes {g.Count(c => c.Op)}, war better {g.Count(c => c.War > Math.Max(c.Clash, c.Back))}; "
                + $"nearest {w.Map.Countries[best.Me].Tag}>{w.Map.Countries[best.Them].Tag} {F(best.War)}/{F(best.Clash)}/{F(best.Back)} odds {best.Odds:0.00}");
        }
        if (_fates.Count > 0) Console.WriteLine("  motions: " + string.Join("; ", _fates));
        if (_peaces.Count > 0) Console.WriteLine("  wars ended: " + string.Join("; ", _peaces));
        if (_farClashes.Count > 0) Console.WriteLine("  far clashes: " + string.Join(" ", _farClashes));
        _farClashes.Clear();
        _fates.Clear();
        _peaces.Clear();
        _closed.Clear();
        _choices.Clear();
    }
}
