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

namespace PaxMind;

/// <summary>Wars, fronts, peace offers and calls to arms in the panels (TASARIM.md §6.16).</summary>
public partial class Main
{
    private WarTable Wr => World.Wars;

    private static readonly string[] PostureNames = ["savunma", "baskı", "taarruz"];

    private string ProvinceName(int id) => id > 0 ? Def.Province(id).Name : "—";

    private static string WarReject(string why) => why switch
    {
        "no war in the data" => "savaş yok",
        "no land border between the sides" => "kara sınırı yok",
        "not at war with them" => "savaşta değiliz",
        "no front with them" => "cephe yok",
        "they do not hold that province" => "onlarda değil",
        "a main side ends the war only by a peace" => "barışla biter",
        "answer their offer first" => "önce teklifi yanıtla",
        "an operation takes no land" => "operasyonda toprak alınmaz",
        "a motion is already on its way" => "önerge mecliste",
        "at war" => "savaştayız",
        "at war with them" => "zaten savaştayız",
        "no sanctions to lift" => "yaptırım yok",
        _ => CrisisReject(why),
    };

    /// <summary>A war command as a link, or faint with the reason the rules give.</summary>
    private string WarLink(string meta, string text, string? rejected)
    {
        string faint = InkFaint.ToHtml(false);
        if (_pendingPolicies.Contains(meta)) return $"[color=#{faint}]{text} (sırada)[/color]";
        if (rejected is not null) return $"[color=#{faint}]{text} ({Esc(WarReject(rejected))})[/color]";
        return $"[url={meta}]{text}[/url]";
    }

    /// <summary>What a peace gives, from the point of view of <paramref name="me"/>: "talebimiz kabul edilir, 2 il, tazminat 1".</summary>
    private string TermsText(War w, PeaceTerms t, int me)
    {
        if (t.IsWhite) return "beyaz barış (savaştan önceki duruma dönüş)";
        bool ours = w.SideOf(me) == t.Winner;
        int loser = w.Enemy(t.Winner);
        var parts = new List<string>();
        if (t.Demand)
            parts.Add(t.Winner == w.Attacker
                ? (ours ? "talebimiz kabul edilir" : "talepleri kabul edilir") + $" ({DemandText(w.Demand)})"
                : ours ? "talebinden vazgeçer" : "talebimizden vazgeçeriz");
        if (t.Cede.Count > 0)
            parts.Add($"{CountryName(loser)} {t.Cede.Count} il bırakır: {string.Join(", ", t.Cede.Take(4).Select(ProvinceName))}{(t.Cede.Count > 4 ? "…" : "")}");
        if (t.Reparations > 0)
            parts.Add($"{CountryName(loser)} {Wars.Settings(World)!.ReparationYears} yıl, yılda GSYH'sinin %{Dec(t.Reparations * Wars.Settings(World)!.ReparationStep)}'i kadar tazminat öder");
        return string.Join("; ", parts);
    }

    /// <summary>The player's war view: every war it is in, the fronts with its orders, the peace on the table, calls to arms.</summary>
    private void DescribeWars(StringBuilder sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        var s = Wars.Settings(World)!;
        sb.Append($"{T("war_exhaustion", "Savaş yorgunluğu")}\u00A0%{Percent(Math.Min(1.5, Wr.Exhaustion(country)))}\n\n");
        var wars = Wr.Of(country).ToList();
        DescribeMotion(sb, country);
        if (wars.Count == 0)
            sb.Append($"[color=#{faint}]Savaşta değiliz. Savaş ya da askerî operasyon diplomasi görünümünden, bir talep seçilerek başlatılır; ültimatomu dolan bir krizden de çıkabilir.[/color]\n");
        foreach (var w in wars)
        {
            int side = w.SideOf(country), enemy = w.Enemy(side);
            string head = w.Operation ? T("military_operation", "Askerî operasyon") : T("war", "Savaş");
            sb.Append($"{head}: {Esc(CountryName(w.Attacker))} — {Esc(CountryName(w.Defender))}, {World.Day - w.Start} gündür\n");
            if (w.Operation) sb.Append($"  [color=#{faint}]savaş ilan edilmedi: ortaklar çağrılmaz, barışta il devredilmez[/color]\n");
            sb.Append($"  [color=#{faint}]neden: {Esc(DemandText(w.Demand))}[/color]\n");
            string Members(int x) => string.Join(", ", w.Members(x).Select(m => Esc(CountryName(m))));
            sb.Append($"  bizim taraf: {Members(side)} · karşı taraf: {Members(enemy)}\n");
            sb.Append($"  {T("war_score", "durum")}\u00A0{Points(Wars.Score(World, w, side))}");
            sb.Append($" · yorgunluk: biz %{Percent(Math.Min(1.5, Wr.Exhaustion(side)))}, onlar %{Percent(Math.Min(1.5, Wr.Exhaustion(enemy)))}");
            sb.Append($" · işgalde: bizden %{Percent(Wars.OccupiedShare(World, side))}, onlardan %{Percent(Wars.OccupiedShare(World, enemy))}\n");
            sb.Append($"  {T("war_odds", "tahmini güç payımız")}\u00A0%{Percent(WarMind.Odds(World, w, side, country))}");
            var units = World.Army?.Of(country) ?? [];
            if (units.Count > 0)
            {
                var fed = Armies.Supplied(World, country);
                sb.Append($" · {T("supply", "ikmalde")}\u00A0%{Percent(units.Count(u => fed[u.Location]) / (double)units.Count)}");
            }
            sb.Append('\n');

            int fronts = 0;
            foreach (int foe in w.Members(enemy))
            {
                if (World.Army is not null && !Armies.Has(World, foe)) continue;
                int aim = Moves.Aim(World, w, country, foe);
                var border = Moves.Border(World, w, country, foe, aim);
                if (border.Count == 0) continue;
                fronts++;
                var (posture, target) = Wr.Order(w.Id, country, foe);
                sb.Append($"  {T("front", "Cephe")}: {Esc(CountryName(foe))} ({border.Count} sınır ili)\n    {T("posture", "tutum")}: ");
                sb.Append(string.Join(" · ", Enumerable.Range(0, 3).Select(i => i == (int)posture
                    ? $"[u]{PostureNames[i]}[/u]"
                    : WarLink($"wr:posture:{w.Id}:{Tag(foe)}:{i}:{target}", PostureNames[i], null))));
                var mine = units.Where(u => u.War == w.Id && u.Enemy == foe).ToList();
                sb.Append($"\n    genelkurmay: {mine.Count} tümen bu cephede, {mine.Count(u => u.InBattle)} çarpışmada · saldırı hedefi {Esc(ProvinceName(aim))}");
                if (aim > 0 && Wr.Siege(aim) > 0) sb.Append($" (kuşatma %{Percent(Wr.Siege(aim))})");
                var (theirs, _) = Wr.Order(w.Id, foe, country);
                sb.Append($" · onların tutumu {PostureNames[(int)theirs]}\n");
                // the enemy-held provinces along this front, claimed ones first
                int mySide = w.SideOf(country);
                var line = Def.Provinces.Where(p => World.Provinces.Controller(p.Id) == foe && p.Neighbors.Any(q => w.SideOf(World.Provinces.Controller(q)) == mySide))
                    .OrderBy(p => Wars.ClaimOn(World, side, p.Id) is null).ThenBy(p => p.Name, StringComparer.Ordinal).Take(6).ToList();
                sb.Append($"    {T("war_target", "hedef")}: ");
                sb.Append(target <= 0 ? "[u]kendiliğinden[/u]" : WarLink($"wr:posture:{w.Id}:{Tag(foe)}:{(int)posture}:0", "kendiliğinden", null));
                foreach (var p in line)
                    sb.Append(" · ").Append(p.Id == target ? $"[u]{Esc(p.Name)}[/u]" : WarLink($"wr:posture:{w.Id}:{Tag(foe)}:{(int)posture}:{p.Id}", Esc(p.Name), null));
                sb.Append('\n');
            }
            if (fronts == 0) sb.Append($"  [color=#{faint}]Düşmanla sınırımız yok; büyük güçler savaşa dışarıdan destek verir.[/color]\n");

            if (w.IsMain(country))
            {
                if (w.Offer is { } o && o.From != country)
                {
                    int left = s.OfferDays - (World.Day - o.Day);
                    sb.Append($"  {T("peace", "Barış teklifi")}: {Esc(CountryName(o.From))} öneriyor [color=#{faint}]({left} gün)[/color]: {Esc(TermsText(w, o.Terms, country))}\n    ");
                    sb.Append(WarLink($"wr:answer:{w.Id}:1", "kabul et", Wars.CheckTerms(World, w, o.From, o.Terms))).Append(" · ")
                      .Append(WarLink($"wr:answer:{w.Id}:0", "reddet", null)).Append('\n');
                }
                else
                {
                    if (w.Offer is { } mine)
                        sb.Append($"  [color=#{faint}]teklifimiz masada: {Esc(TermsText(w, mine.Terms, country))}[/color]\n");
                    sb.Append($"  {T("peace", "Barış öner")}:\n");
                    foreach (var t in Wars.Presets(World, w, country))
                    {
                        string meta = $"wr:peace:{w.Id}:{(t.Winner < 0 ? "" : Tag(t.Winner))}:{(t.Demand ? 1 : 0)}:{t.Reparations}:{string.Join(",", t.Cede)}";
                        sb.Append($"    {WarLink(meta, Esc(TermsText(w, t, country)), Wars.CheckTerms(World, w, country, t))}\n");
                    }
                }
            }
            else
                sb.Append("  ").Append(WarLink($"wr:leave:{w.Id}", "savaştan çekil", Wars.CheckLeave(w, country)))
                  .Append($" [color=#{faint}]tarafımız ve herkes bize daha az güvenir[/color]\n");
            sb.Append('\n');
        }

        var calls = Wr.CallsTo(country).ToList();
        if (calls.Count > 0)
        {
            sb.Append(T("call_to_arms", "Savaşa çağrı")).Append('\n');
            foreach (var (w, call) in calls)
            {
                int left = s.CallDays - (World.Day - call.Day);
                sb.Append($"  {Esc(CountryName(call.Side))}, {Esc(CountryName(w.Enemy(call.Side)))} karşısında [color=#{faint}]({left} gün)[/color]: ");
                sb.Append(WarLink($"wr:call:{w.Id}:1", "savaşa katıl", null)).Append(" · ").Append(WarLink($"wr:call:{w.Id}:0", "reddet", null)).Append('\n');
            }
        }
    }

    /// <summary>Wars in the "Dış" tab of any country.</summary>
    private void DescribeCountryWars(StringBuilder sb, int country)
    {
        if (Wars.Settings(World) is null) return;
        var wars = Wr.Of(country).ToList();
        if (wars.Count == 0 && Wr.Exhaustion(country) < 0.01) return;
        sb.Append('\n');
        foreach (var w in wars)
        {
            int side = w.SideOf(country);
            sb.Append($"{(w.Operation ? T("military_operation", "Askerî operasyon") : T("war", "Savaş"))}: {Esc(CountryName(w.Attacker))} — {Esc(CountryName(w.Defender))}, {World.Day - w.Start} gündür");
            if (!w.IsMain(country)) sb.Append($" ({Esc(CountryName(side))} yanında)");
            sb.Append($" · işgalde %{Percent(Wars.OccupiedShare(World, country))}\n");
        }
        sb.Append($"{T("war_exhaustion", "Savaş yorgunluğu")}\u00A0%{Percent(Math.Min(1.5, Wr.Exhaustion(country)))}\n");
    }

    /// <summary>The war lines under a crisis whose ultimatum ran out: a war or an operation, each by its route.</summary>
    private string DeclareLink(Crisis c, int country)
    {
        string? why = Wars.CheckDeclare(World, c, country, World.Day) ?? WarMotions.Check(World, country, c.Target, c.Demand, c.Id);
        return WarLink($"wr:declare:{c.Id}:0", $"savaş ilan et{RouteWord(country, false)}", why) + " · "
            + WarLink($"wr:declare:{c.Id}:1", $"askerî operasyon{RouteWord(country, true)}", why);
    }

    /// <summary>"(meclis oylar, %62 evet)", "(meclis görüşür)" or "" for a decree.</summary>
    private string RouteWord(int country, bool operation, int target = -1, Demand? d = null)
    {
        string chamber = Esc(_politics.For(country)?.Institutions.Legislature.NameTr is { Length: > 0 } n ? n : "meclis");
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
    private void DescribeMotion(StringBuilder sb, int country)
    {
        if (Wr.MotionOf(country) is not { } m) return;
        string what = m.Operation ? "askerî operasyon" : "savaş";
        string chamber = Esc(_politics.For(country)?.Institutions.Legislature.NameTr is { Length: > 0 } n ? n : "meclis");
        sb.Append($"{T("war_motion", "Önerge")}: {Esc(CountryName(m.Target))} hükümetine karşı {what}, {chamber} {Math.Max(0, m.Due - World.Day)} gün içinde ");
        sb.Append(m.Route == Route.Law
            ? $"oylayacak (tahminen %{Percent(WarMotions.YesShare(World, country, m.Target, m.Demand, m.Operation))} evet, gereken %{Percent(WarMotions.Majority(World, country))})\n\n"
            : "görüşüp sonuçlandıracak\n\n");
    }

    /// <summary>
    /// War and operation links for a demand in the diplomacy view, with no crisis before them,
    /// and one faint note on who decides: "TBMM %64 evet, %50 gerekir · operasyon: hükümet".
    /// </summary>
    private string ProposeWarLinks(int country, int t, Demand d)
    {
        if (Wars.Settings(World) is null) return "";
        string? why = WarMotions.Check(World, country, t, d, 0);
        string Link(bool op) => WarLink($"wr:propose:{Tag(t)}:{d.Kind}:{d.Policy}:{d.Level}:{d.Third}:{d.Claim}:{(op ? 1 : 0)}",
            op ? "operasyon" : "savaş", why); // plain text: a glossary link inside would take the click
        string links = $" · {Link(false)} · {Link(true)}";
        if (why is not null) return links;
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
        string note = war == op ? war : $"savaş: {war} · operasyon: {op}";
        return $"{links} [color=#{InkFaint.ToHtml(false)}]({Esc(note)})[/color]";
    }

    private bool WarClick(string meta)
    {
        if (!meta.StartsWith("wr:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        var p = meta.Split(':');
        int Int(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        Command? cmd = p[1] switch
        {
            "declare" => new DeclareWar(Int(2), p.Length > 3 && p[3] == "1"),
            "propose" when Enum.TryParse<DemandKind>(p[3], out var kind) => ProposeOf(ByTag(p[2]), new Demand(kind, Int(4), Int(5), Int(6), Int(7)), p[8] == "1"),
            "posture" => new SetPosture(Int(2), p[3], (Posture)Int(4), Int(5)),
            "peace" => new ProposePeace(Int(2), p[3], p[4] == "1", p[6].Length == 0 ? [] : p[6].Split(',').Select(x => int.Parse(x, CultureInfo.InvariantCulture)).ToArray(), Int(5)),
            "answer" => new AnswerPeace(Int(2), p[3] == "1"),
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

    private string WarEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':', 2);
        string Name(string tag) => ByTag(tag) is var c and >= 0 ? Esc(CountryName(c)) : Esc(tag);
        string rest = s.Length > 1 ? s[1] : "";
        string Province(string id) => int.TryParse(id, NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && p > 0 ? Esc(ProvinceName(p)) : Esc(id);
        string Terms(string key)
        {
            if (key == "white") return "beyaz barış";
            var t = key.Split(':');
            if (t.Length < 4) return Esc(key);
            var parts = new List<string> { $"{Name(t[0])} lehine" };
            if (t[1] == "1") parts.Add("talep");
            if (t[2] != "0") parts.Add($"{t[2]} il");
            if (t[3] != "0") parts.Add("tazminat");
            return string.Join(", ", parts);
        }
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
            EventKind.ProvinceCeded => $"barışla {Province(s[0])} ilini {Name(rest)} hükümetinden devraldı",
            EventKind.PeaceOffered => $"{Name(s[0])} hükümetine barış önerdi: {Terms(rest)}",
            EventKind.PeaceRefused => $"{Name(s[0])} hükümetinin barış önerisini reddetti",
            _ => $"{Name(s[0])} ile barış imzalandı: {Terms(rest)}",
        };
    }
}
