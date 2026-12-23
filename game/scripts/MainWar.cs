using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Military;
using PaxMind.Core.Politics;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>Wars, fronts, peace offers and calls to arms in the panels (TASARIM.md §6.16).</summary>
public partial class Main
{
    private WarTable Wr => World.Wars;

    private static readonly string[] PostureNames = ["savunma", "baskı", "taarruz"];
    private static readonly string[] PostureNotes =
        ["Bütün birlikler sınırı tutar ve daha iyi dayanır.", "Birliklerin yarısı hedef ile saldırır, yarısı sınırı tutar.", "Bütün birlikler hedef ile saldırır."];


    private static string WarReject(string why) => why switch
    {
        "no war in the data" => "savaş yok",
        "not at war with them" => "savaşta değiliz",
        "no front with them" => "cephe yok",
        "they do not hold that province" => "onlarda değil",
        "a main side ends the war only by a peace" => "barışla biter",
        "the peace still binds us" => "aramızda barış anlaşması var",
        "too many further demands" => "ek talep çok fazla",
        "that province may not be handed over" => "o il artık istenemez",
        "only one side pays" => "yalnızca bir taraf tazminat öder",
        "an operation takes no land" => "operasyonda toprak alınmaz",
        "a motion is already on its way" => "önerge mecliste",
        "at war" => "savaştayız",
        "at war with them" => "zaten savaştayız",
        "no sanctions to lift" => "yaptırım yok",
        _ => CrisisReject(why),
    };

    private Btn WarBtn(string meta, string text, string? rejected, bool main = false, string hint = "")
        => Do(meta, text, rejected is null ? null : WarReject(rejected), main, hint);

    /// <summary>The player's war view: every war it is in, the fronts with its orders, the peace on the table, calls to arms.</summary>
    private void DescribeWars(Sheet sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        var s = Wars.Settings(World)!;
        var wars = Wr.Of(country).ToList();
        double tired = Math.Min(1.5, Wr.Exhaustion(country));
        // with one war of our own, its own numbers say all this
        if (wars.Count != 1 || !wars[0].IsMain(country))
            sb.Stats(2, new("war", "Savaş", wars.Count == 0 ? "yok" : $"{wars.Count}", Tip("war"), Mood: wars.Count > 0 ? -1 : 0),
            new("people", "Savaş yorgunluğu", $"%{Percent(tired)}", Tip("war_exhaustion"), Mood: tired > 0.3 ? -1 : 0));
        foreach (var (w, call) in Wr.CallsTo(country))
            sb.Add(new Card($"{CountryName(call.Side)} savaşa çağırıyor")
            {
                Icon = "war", Small = true, Tip = Tip("call_to_arms"), Right = $"{s.CallDays - (World.Day - call.Day)} gün", Body = $"{Esc(CountryName(w.Enemy(call.Side)))} karşısında.",
                Buttons = [WarBtn($"wr:call:{w.Id}:1", "Savaşa katıl", null), WarBtn($"wr:call:{w.Id}:0", "Reddet", null)],
            });
        DescribeMotion(sb, country);
        if (wars.Count == 0)
            sb.Append($"[color=#{faint}]Savaşta değiliz. Savaş ya da askerî operasyon için haritada bir ülkeye tıkla, Diplomasi sekmesinde bir talep seç. Ültimatomu dolan bir krizden de savaş çıkabilir.[/color]");
        foreach (var w in wars)
        {
            int side = w.SideOf(country), enemy = w.Enemy(side);
            sb.Head($"{CountryName(w.Attacker)} — {CountryName(w.Defender)}", Tip(w.Operation ? "military_operation" : "war"), $"{(w.Operation ? "operasyon" : "savaş")}, {World.Day - w.Start} gündür");
            var units = World.Army?.Of(country) ?? [];
            double score = Wars.Score(World, w, side), odds = WarMind.Odds(World, w, side, country);
            string Allies(int x) => string.Join(", ", w.Members(x).Where(m => m != x).Select(CountryName));
            Belligerent Side(int x) => new(MarkFor(x), CountryName(x), Allies(x) is { Length: > 0 } with ? $"yanında: {with}" : "yalnız");
            DuelRow Both(string label, double ours, double theirs, string tip)
                => new(label, ours, $"%{Percent(Math.Min(1.5, ours))}", theirs, $"%{Percent(Math.Min(1.5, theirs))}", tip);
            sb.Add(new DuelBlock(Side(side), Side(enemy), Points(score), Level(score, -0.05, 0.05), score > 0.05 ? "üstünüz" : score < -0.05 ? "gerideyiz" : "denge", Tip("war_score"),
            [
                Both("Tahmini güç", odds, 1 - odds, Tip("war_odds")),
                Both("Kaybettiği toprak", Wars.OccupiedShare(World, side), Wars.OccupiedShare(World, enemy), Tip("occupation")),
                Both("Yorgunluk", Wr.Exhaustion(side), Wr.Exhaustion(enemy), Tip("war_exhaustion")),
            ]));
            sb.Append($"Neden: {Esc(DemandText(w.Demand))}");
            if (units.Count > 0)
            {
                var fed = Armies.Supplied(World, country);
                int cut = units.Count(u => !fed[u.Location]);
                sb.Append($" · {T("supply", "ikmal")}: {(cut == 0 ? "bütün tümenlere ulaşıyor" : $"[color=#{Look.Now.Bad.ToHtml(false)}]{cut} tümenin yolu kesik[/color]")}");
            }
            sb.Append('\n');
            if (w.Operation) sb.Append($"[color=#{faint}]Savaş ilan edilmedi: ortaklar çağrılmaz, barışta il devredilmez.[/color]\n");
            sb.Buttons(w.IsMain(country)
                ? new Btn(w.Offer is { } o && o.From != country ? "Barış masası: teklif var" : "Barış masasını aç", "area:baris", Main: true)
                : WarBtn($"wr:leave:{w.Id}", "Savaştan çekil", Wars.CheckLeave(w, country), hint: "Tarafımız ve herkes bize daha az güvenir."));

            int fronts = 0;
            foreach (int foe in w.Members(enemy))
            {
                if (World.Army is not null && !Armies.Has(World, foe)) continue;
                int aim = Moves.Aim(World, w, country, foe);
                var border = Moves.Border(World, w, country, foe, aim);
                if (border.Count == 0) continue;
                fronts++;
                var (posture, target) = Wr.Order(w.Id, country, foe);
                var mine = units.Where(u => u.War == w.Id && u.Enemy == foe).ToList();
                var (theirs, _) = Wr.Order(w.Id, foe, country);
                // the enemy-held provinces along this front, claimed ones first
                int mySide = w.SideOf(country);
                var held = World.Contacts.Held(foe).Select(Def.Province).Where(p => p.Playable).ToList();
                var line = held.Where(p => p.Neighbors.Any(q => w.SideOf(World.Provinces.Controller(q)) == mySide)).ToList();
                // no land between us: the shores to land on, the nearest to home first
                if (line.Count == 0) line = [.. held.Where(p => p.Seas.Length > 0).OrderBy(p => Def.Km(p.Id, border[0])).Take(6)];
                line = line.OrderBy(p => Wars.ClaimOn(World, side, p.Id) is null).ThenBy(p => ProvinceName(p.Id), StringComparer.Ordinal).Take(6).ToList();
                Sheet left = new(), right = new();
                left.Head($"Cephe: {CountryName(foe)}", Tip("front"), World.Contacts.ByLand(country, foe) ? $"{border.Count} sınır ili" : "denizaşırı");
                left.Stats(2, new Figure("ordu", "Bizden", $"{mine.Count} tümen", Tip("front"), $"{mine.Count(u => u.InBattle)} çarpışmada"),
                    new Figure("b_fort", "Onların tutumu", PostureNames[(int)theirs], Tip("posture")));
                left.Append($"{T("posture", "Tutumumuz")}");
                left.Buttons(Enumerable.Range(0, 3).Select(i => WarBtn($"wr:posture:{w.Id}:{Tag(foe)}:{i}:{target}", Cap(PostureNames[i]), null) with { On = i == (int)posture }));
                left.Append($"[color=#{faint}]{PostureNotes[(int)posture]}[/color]");
                // what we would find in each province: the counters on the map say the same
                right.Head("Hedef il", Tip("war_target"));
                KindRow Row(int p, string icon, string name)
                {
                    int there = p == 0 ? 0 : World.Army?.Of(foe).Count(u => u.Location == p) ?? 0;
                    double siege = p == 0 ? 0 : Wr.Siege(p);
                    return new KindRow(icon, name, [p == 0 ? "" : there == 0 ? "boş" : $"{there}", siege > 0 ? $"%{Percent(siege)}" : ""],
                        $"wr:posture:{w.Id}:{Tag(foe)}:{(int)posture}:{p}", Math.Max(0, target) == p);
                }
                right.Add(new KindsBlock(["tümenleri", "kuşatma"], [Row(0, "more", target > 0 || aim <= 0 ? "Kendiliğinden" : $"Kendiliğinden: {ProvinceName(aim)}"),
                    .. line.Select(p => Row(p.Id, Wars.ClaimOn(World, side, p.Id) is null ? "city" : "claim", ProvinceName(p.Id)))]));
                sb.Add(new SplitBlock(left, right, HalfText, HalfText));
            }
            if (fronts == 0) sb.Append($"[color=#{faint}]Düşmanın kıyısına da sınırına da yol yok; büyük güçler savaşa dışarıdan destek verir.[/color]");
        }
    }

    /// <summary>Wars in the "Dış" tab of any country.</summary>
    private void DescribeCountryWars(Sheet sb, int country)
    {
        if (Wars.Settings(World) is null) return;
        var wars = Wr.Of(country).ToList();
        if (wars.Count == 0 && Wr.Exhaustion(country) < 0.01) return;
        sb.Head("Savaşlar", Tip("war"));
        foreach (var w in wars)
        {
            int side = w.SideOf(country);
            sb.Append($"{(w.Operation ? T("military_operation", "Askerî operasyon") : T("war", "Savaş"))}: {Esc(CountryName(w.Attacker))} — {Esc(CountryName(w.Defender))}, {World.Day - w.Start} gündür");
            if (!w.IsMain(country)) sb.Append($" ({Esc(CountryName(side))} yanında)");
            sb.Append($" · işgalde %{Percent(Wars.OccupiedShare(World, country))}\n");
            if (_player >= 0 && !w.Involves(_player)) sb.Append($"  [color=#{InkFaint.ToHtml(false)}]aracı olmak için: Diplomasi menüsü, Arabuluculuk[/color]\n");
        }
        sb.Append($"{T("war_exhaustion", "Savaş yorgunluğu")}\u00A0%{Percent(Math.Min(1.5, Wr.Exhaustion(country)))}\n");
    }

    /// <summary>The war lines under a crisis whose ultimatum ran out: a war or an operation, each by its route.</summary>
    private IEnumerable<StepRow> DeclareSteps(Crisis c, int country)
    {
        string? why = Wars.CheckDeclare(World, c, country, World.Day) ?? WarMotions.Check(World, country, c.Target, c.Demand, c.Id);
        string? opWhy = why ?? WarMotions.Check(World, country, c.Target, c.Demand, c.Id, operation: true);
        string Who(bool op) => RouteWord(country, op) is { Length: > 0 } r ? r.Trim(' ', '(', ')') : "hükümet kararı";
        yield return new(WarBtn($"wr:declare:{c.Id}:0", "Savaş ilan et", why, main: true), Who(false));
        yield return new(WarBtn($"wr:declare:{c.Id}:1", "Askerî operasyon", opWhy), Who(true));
    }

    /// <summary>"(meclis oylar, %62 evet)", "(meclis görüşür)" or "" for a decree.</summary>
    private string RouteWord(int country, bool operation, int target = -1, Demand? d = null)
    {
        string chamber = _politics.For(country)?.Institutions.Legislature.NameTr is { Length: > 0 } n ? n : "meclis";
        return WarMotions.RouteOf(World, country, operation) switch
        {
            Route.Law when target >= 0 && d is { } dd =>
                $" ({chamber} oylar, tahminen %{Percent(WarMotions.YesShare(World, country, target, dd, operation))} evet, gereken %{Percent(WarMotions.Majority(World, country))})",
            Route.Law => $" ({chamber} oylar)",
            Route.Consultation => $" ({chamber} görüşür)",
            _ => "",
        };
    }

    /// <summary>The war or operation waiting for the chamber, if any.</summary>
    private void DescribeMotion(Sheet sb, int country)
    {
        if (Wr.MotionOf(country) is not { } m) return;
        string what = m.Operation ? "askerî operasyon" : "savaş";
        string chamber = Esc(_politics.For(country)?.Institutions.Legislature.NameTr is { Length: > 0 } n ? n : "meclis");
        sb.Append($"{T("war_motion", "Önerge")}: {Esc(CountryName(m.Target))} hükümetine karşı {what}, {chamber} {Math.Max(0, m.Due - World.Day)} gün içinde ");
        sb.Append(m.Route == Route.Law
            ? $"oylayacak (tahminen %{Percent(WarMotions.YesShare(World, country, m.Target, m.Demand, m.Operation))} evet, gereken %{Percent(WarMotions.Majority(World, country))})\n"
            : "görüşüp sonuçlandıracak\n");
    }

    /// <summary>
    /// War and operation buttons for a demand, with no crisis before them, and one note on who
    /// decides: "TBMM %64 evet, %50 gerekir · operasyon: hükümet".
    /// </summary>
    private (IReadOnlyList<Btn> Buttons, string Note) ProposeWarButtons(int country, int t, Demand d)
    {
        if (Wars.Settings(World) is null) return ([], "");
        string? why = WarMotions.Check(World, country, t, d, 0);
        string Meta(bool op) => $"wr:propose:{Tag(t)}:{d.Kind}:{d.Policy}:{d.Level}:{d.Third}:{d.Claim}:{(op ? 1 : 0)}";
        bool land = Claims.LandOf(World, d) > 0; // an operation takes no land (§6.15.1)
        // the reason is the same for both: said once, under them
        IReadOnlyList<Btn> buttons = [WarBtn(Meta(false), "Savaş", why is null ? null : ""), .. land ? Array.Empty<Btn>() : [WarBtn(Meta(true), "Operasyon", why is null ? null : "")]];
        if (why is not null) return (buttons, $"{(land ? "savaş" : "savaş ve operasyon")}: {WarReject(why)}");
        string Who(bool op)
        {
            string chamber = _politics.For(country)?.Institutions.Legislature.NameTr is { Length: > 0 } n ? n : "meclis";
            return WarMotions.RouteOf(World, country, op) switch
            {
                Route.Law => $"{chamber} %{Percent(WarMotions.YesShare(World, country, t, d, op))} evet, %{Percent(WarMotions.Majority(World, country))} gerekir",
                Route.Consultation => $"{chamber} görüşür",
                _ => "hükümet kararı",
            };
        }
        string war = Who(false), op = Who(true);
        string note = war == op || land ? war : $"savaş: {war} · operasyon: {op}";
        return (buttons, note);
    }

    private bool WarClick(string meta)
    {
        if (!meta.StartsWith("wr:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        if (PeaceDraftClick(meta))
        {
            _tip.Visible = false;
            ShowPolicies();
            return true;
        }
        var p = meta.Split(':');
        int Int(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        Command? cmd = p[1] switch
        {
            "declare" => new DeclareWar(Int(2), p.Length > 3 && p[3] == "1"),
            "propose" when Enum.TryParse<DemandKind>(p[3], out var kind) => ProposeOf(ByTag(p[2]), new Demand(kind, Int(4), Int(5), Int(6), Int(7)), p[8] == "1"),
            "posture" => new SetPosture(Int(2), p[3], (Posture)Int(4), Int(5)),
            "tsend" when Wr.Find(Int(2)) is { } w => ProposePeace.From(World, w, Draft(w)),
            "answer" => new AnswerPeace(Int(2), p[3] == "1"),
            "msend" when Wr.Find(Int(2)) is { } w => Mediate.From(World, w, Draft(w)),
            "manswer" => new AnswerMediation(Int(2), p[3] == "1"),
            "call" => new AnswerCall(Int(2), p[3] == "1"),
            "leave" => new LeaveWar(Int(2)),
            _ => null,
        };
        if (cmd is not null)
        {
            _sim.Commands.Submit(_player, cmd);
            _pendingPolicies.Add(meta);
        }
        _tip.Visible = false;
        ShowPolicies();
        return true;
    }

    private ProposeWar ProposeOf(int t, Demand d, bool operation)
    {
        var m = MakeDemand.From(World, t, d);
        return new ProposeWar(m.Target, m.Kind, m.Key, m.Level, operation);
    }

    /// <summary>The terms of a peace, from their key in the log.</summary>
    private string TermsText(string key)
    {
        string Name(string tag) => ByTag(tag) is var c and >= 0 ? Esc(CountryName(c)) : Esc(tag);
        if (key == "white") return "beyaz barış";
        var t = key.Split(':');
        if (t.Length < 4) return Esc(key);
        var parts = new List<string> { t[0] == "-" ? "kazananı yok" : $"{Name(t[0])} lehine" };
        if (t[1] == "1") parts.Add("talep");
        if (t[2] != "0") parts.Add($"{t[2]} il");
        if (t[3] != "0") parts.Add("tazminat");
        if (t.Length > 4 && t[4] != "0") parts.Add($"{t[4]} ek talep");
        return string.Join(", ", parts);
    }

    private string WarEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':', 2);
        string Name(string tag) => ByTag(tag) is var c and >= 0 ? Esc(CountryName(c)) : Esc(tag);
        string rest = s.Length > 1 ? s[1] : "";
        string Province(string id) => int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && p > 0 ? Esc(ProvinceName(p)) : Esc(id);
        return e.Kind switch
        {
            EventKind.WarDeclared => $"{Name(s[0])} hükümetine savaş ilan etti",
            EventKind.OperationStarted => $"{Name(s[0])} topraklarında askerî operasyon başlattı",
            EventKind.WarMotionSubmitted => $"{Name(s[0])} hükümetine karşı {(rest.StartsWith("op") ? "askerî operasyon" : "savaş")} önergesini meclise sundu",
            EventKind.WarMotionFailed => $"meclis {Name(s[0])} hükümetine karşı {(rest.StartsWith("op") ? "askerî operasyon" : "savaş")} önergesini reddetti (%{rest.Split(':').Last()} evet)",
            EventKind.WarJoined => $"{Name(s[0])} yanında savaşa girdi",
            EventKind.WarCallRefused => $"{Name(s[0])} hükümetinin savaşa çağrısına uymadı",
            EventKind.WarLeft => $"{Name(s[0])} yanında girdiği savaştan çekildi",
            EventKind.ProvinceTaken => $"{Province(s[0])} ilini {Name(rest)} kuvvetlerinden aldı",
            EventKind.ProvinceCeded => $"{Province(s[0])} ilini {Name(rest)} hükümetinden devraldı",
            EventKind.PeaceOffered => $"{Name(s[0])} hükümetine barış önerdi: {TermsText(rest)}",
            EventKind.MediationOffered => $"{Name(s[0])} ile {Name(rest.Split(':')[0])} arasında aracı oldu: {TermsText(rest[(rest.IndexOf(':') + 1)..])}",
            EventKind.MediationRefused => $"arabulucu {Name(s[0])} hükümetinin şartlarını reddetti",
            EventKind.MediationSucceeded => $"{Name(s[0])} ile {Name(rest)} arasında barış sağladı",
            EventKind.PeaceRefused => $"{Name(s[0])} hükümetinin barış önerisini reddetti",
            _ => $"{Name(s[0])} ile barış imzalandı: {TermsText(rest)}",
        };
    }
}
