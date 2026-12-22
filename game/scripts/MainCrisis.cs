using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>Crises, demands, guarantees and territorial claims in the panels (TASARIM.md §6.15).</summary>
public partial class Main
{
    private CrisisTable Cr => World.Crises;

    /// <summary>What is demanded, in a few words: "Kosova talebinin tanınması".</summary>
    private string DemandText(Demand d) => d.Kind switch
    {
        DemandKind.Policy => _politics.Policies[d.Policy].LabelTr(d.Level),
        DemandKind.Treaty => $"{CountryName(d.Third)} ile güvenlik anlaşmasından çekilme",
        DemandKind.Sanction => "yaptırımların kaldırılması",
        DemandKind.Recognise => $"{Cr.Definition.Claims[d.Claim].NameTr} talebinin tanınması",
        _ => $"{Cr.Definition.Claims[d.Claim].NameTr} talebinden vazgeçilmesi",
    };

    private string StageName(Stage s) => Cr.Definition.Stages[(int)s].NameTr;

    private static string CrisisReject(string why) => why switch
    {
        "already leads a crisis" => "zaten bir kriz yürütüyoruz",
        "the target is in too many crises" => "hedef başka krizlerde",
        "already in a crisis with them" => "kriz sürüyor",
        "at war with them" => "savaştayız",
        "at war" => "savaştayız",
        "a crisis with them ended too recently" => "yakında kriz yaşandı",
        "started a crisis too recently" => "yılda bir kriz",
        "already at that level" => "zaten öyle",
        "too soon" => "bekle",
        "the ultimatum has not run out" => "süre dolmadı",
        "not before an open threat" => "tehdit yok",
        "two guarantors already" => "iki garantör var",
        "already asked" => "soruldu",
        _ => why,
    };

    private Btn CrisisBtn(string meta, string text, string? rejected, string hint = "", bool main = false)
        => Do(meta, text, rejected is null ? null : CrisisReject(rejected), main, hint);

    /// <summary>The demands the player may make of a country: over a crisis, or straight by a war or an operation.</summary>
    private void DescribeDemands(Sheet sb, int country, int t)
    {
        if (Cr.Definition.MaxAsChallenger <= 0 || !World.Politics.Has(t)) return;
        sb.Head("Talepler", Tip("demand"));
        if (Cr.Between(country, t) is { } open)
        {
            sb.Append($"{T("crisis", "Kriz")} sürüyor: {Esc(DemandText(open.Demand))}, {StageName(open.Stage)}.");
            sb.Buttons(new Btn("Krizi aç", "area:kriz"));
            return;
        }
        DescribeMotion(sb, country);
        var demands = Crises.DemandsOn(World, country, t);
        if (demands.Count == 0) sb.Append("Bu ülkeden isteyebileceğimiz bir şey yok.");
        else sb.Append($"[color=#{InkFaint.ToHtml(false)}]Talep bir {T("crisis", "kriz")} başlatır. {T("war", "Savaş")} ve {T("military_operation", "operasyon")} krizi atlar.[/color]");
        var rows = demands.Select(d => (Demand: d, War: ProposeWarButtons(country, t, d))).ToList();
        // who decides on a war is mostly the same for every demand: said once, over them
        string shared = rows.Count > 1 && rows.All(r => r.War.Note == rows[0].War.Note) ? rows[0].War.Note : "";
        if (shared != "") sb.Append($"\n[color=#{InkFaint.ToHtml(false)}]{Esc(Cap(shared))}[/color]");
        sb.Steps(rows.Select(r =>
        {
            var (d, (buttons, note)) = r;
            string meta = $"cr:demand:{Tag(t)}:{d.Kind}:{d.Policy}:{d.Level}:{d.Third}:{d.Claim}";
            return new StepRow(new Btn(Cap(DemandText(d)), null), shared != "" ? "" : note,
                More: [CrisisBtn(meta, "Talep et", Crises.CheckDemand(World, country, t, d, World.Day)), .. buttons]);
        }));
    }

    /// <summary>
    /// The player's crisis view: every crisis it is in, with the odds as its leader sees them and
    /// the moves open to it; requests to stand by others; its claims.
    /// </summary>
    private void DescribeCrises(Sheet sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        var mine = Cr.Involving(country).ToList();
        sb.Stats(2, new("trust", "Kararlılık itibarı", $"%{Percent(Cr.Resolve(country))}", Tip("resolve")),
            new("crisis", "Süren kriz", mine.Count == 0 ? "yok" : $"{mine.Count}", Tip("crisis"), Mood: mine.Count > 0 ? -1 : 0));

        foreach (var r in Cr.RequestsTo(country))
        {
            if (Cr.Find(r.Crisis) is not { } c) continue;
            sb.Add(new Card($"{CountryName(r.From)} güvence istiyor")
            {
                Icon = "trust", Small = true, Tip = Tip("guarantee"), Right = $"{Cr.Definition.Guarantee.RequestDays - (World.Day - r.Day)} gün",
                Body = $"{Esc(CountryName(c.Other(r.From)))} karşısında yanında durmamızı istiyor.",
                Buttons = [CrisisBtn($"cr:answer:{r.Id}:1", "Güvence ver", null), CrisisBtn($"cr:answer:{r.Id}:0", "Reddet", null)],
            });
        }

        if (mine.Count == 0) sb.Append($"[color=#{faint}]Süren kriz yok. Talepte bulunmak için haritada bir ülkeye tıkla, sonra Diplomasi sekmesine geç.[/color]");
        foreach (var c in mine)
        {
            int side = c.SideOf(country), days = World.Day - c.StageDay;
            string stage = c.Stage == Stage.Ultimatum
                ? $"{T("ultimatum", "Ültimatom")}, süre {Math.Max(0, Crises.Deadline(World, c) - World.Day)} gün"
                : $"{T("crisis_stage", Cap(StageName(c.Stage)))}, {days} gündür";
            var body = new StringBuilder($"İstenen: {Esc(DemandText(c.Demand))}\n{stage}");
            if (c.TargetMobilised) body.Append($"\n{Esc(CountryName(c.Target))} yığınak yaptı");
            if (c.Guarantees.Count > 0)
                body.Append("\nGüvenceler: " + string.Join(", ", c.Guarantees.Select(g => $"{Esc(CountryName(g.Guarantor))} → {Esc(CountryName(g.Side))}")));
            // the odds as this leader believes them: the player sees what its leader would (rule 7)
            double p = Crises.Odds(World, c, country), ours = side == c.Challenger ? p : 1 - p;
            var buttons = new List<Btn>();
            if (country == c.Challenger)
            {
                if (c.Stage < Stage.Ultimatum)
                    buttons.Add(CrisisBtn($"cr:escalate:{c.Id}", $"Tırmandır: {StageName(c.Stage + 1)}", Crises.CheckEscalate(World, c, country, World.Day), main: true));
                else
                {
                    buttons.Add(CrisisBtn($"cr:strike:{c.Id}", "Sınır çatışması", Crises.CheckStrike(World, c, country, World.Day)));
                    if (Wars.Settings(World) is not null) buttons.AddRange(DeclareButtons(c, country));
                }
                double price = Cr.Definition.Stages[(int)c.Stage].BackDownApproval;
                buttons.Add(CrisisBtn($"cr:back:{c.Id}", price < 0 ? $"Geri adım (onay {Points(price)})" : "Geri adım", null));
            }
            else if (country == c.Target)
            {
                buttons.Add(CrisisBtn($"cr:concede:{c.Id}", $"Boyun eğ (onay {Points(Cr.Definition.ConcedeApproval * Crises.Stake(World, c.Demand))})", null));
                buttons.Add(CrisisBtn($"cr:mobilise:{c.Id}", "Yığınak yap", Crises.CheckMobilise(c, country)));
            }
            else buttons.Add(CrisisBtn($"cr:withdraw:{c.Id}", "Güvenceyi geri çek", null));
            sb.Add(new Card($"{CountryName(c.Challenger)} → {CountryName(c.Target)}")
            {
                Icon = "crisis", Tip = Tip("crisis"), Body = body.ToString(),
                Bars = [new Bar("Tahmini şansımız", ours, $"%{Percent(ours)}", Tip("clash_odds"))], Buttons = buttons,
            });
            if (country != c.Challenger && country != c.Target) continue;
            // who to ask: those who like us better than the other side
            var asks = Dip.Definition.Actors.Where(g => Crises.CheckRequest(World, c, country, g) is null
                && Dip.Opinion(g, country) > Dip.Opinion(g, c.Other(country)))
                .OrderByDescending(g => Dip.Opinion(g, country) - Dip.Opinion(g, c.Other(country))).Take(5).ToList();
            var waiting = Cr.RequestsFor(c.Id).Where(r => r.From == country).Select(r => new Btn(CountryName(r.Guarantor), null, "bekleniyor")).ToList();
            if (asks.Count + waiting.Count == 0) continue;
            sb.Append($"{T("guarantee", "Güvence iste")}:");
            sb.Buttons(asks.Select(g => CrisisBtn($"cr:ask:{c.Id}:{Tag(g)}", CountryName(g), null)).Concat(waiting));
        }

        var claims = Cr.ClaimsOf(country).ToList();
        if (claims.Count == 0) return;
        sb.Head("Toprak talepleri", Tip("claim"));
        foreach (var c in claims) sb.Append($"{ClaimLine(c)}\n");
    }

    private string ClaimLine(ClaimDef c)
    {
        string kind = c.Kind switch { ClaimKind.Core => "çekirdek", ClaimKind.Historic => "tarihî", _ => "sembolik" };
        if (c.Sacred) kind += ", kutsal";
        string status = Cr.Status(c.Index) switch
        {
            ClaimStatus.Recognised => $" · {CountryName(c.Against)} tanıdı",
            ClaimStatus.Renounced => " · vazgeçildi",
            _ => "",
        };
        return $"{Esc(c.NameTr)}: {Esc(CountryName(c.Claimant))} → {Esc(CountryName(c.Against))} ({kind}){Esc(status)}";
    }

    /// <summary>Crises and claims in the "Dış" tab of any country.</summary>
    private void DescribeCountryCrises(Sheet sb, int country)
    {
        if (Cr.Definition.MaxAsChallenger <= 0) return;
        var crises = Cr.Involving(country).ToList();
        var claims = Cr.ClaimsOf(country).Where(c => Cr.Status(c.Index) == ClaimStatus.Active).ToList();
        if (crises.Count == 0 && claims.Count == 0) return;
        sb.Head("Krizler ve talepler");
        foreach (var c in crises)
            sb.Append($"{T("crisis", "Kriz")}: {Esc(CountryName(c.Challenger))} → {Esc(CountryName(c.Target))}, {Esc(DemandText(c.Demand))} ({StageName(c.Stage)})\n");
        foreach (var c in claims) sb.Append($"{T("claim", "Toprak talebi")}: {ClaimLine(c)}\n");
        sb.Append($"{T("resolve", "Kararlılık itibarı")}\u00A0%{Percent(Cr.Resolve(country))}\n");
    }

    private bool CrisisClick(string meta)
    {
        if (!meta.StartsWith("cr:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        var p = meta.Split(':');
        int Int(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        Command? cmd = p[1] switch
        {
            "demand" when Enum.TryParse<DemandKind>(p[3], out var kind) => MakeDemand.From(World, ByTag(p[2]), new Demand(kind, Int(4), Int(5), Int(6), Int(7))),
            "escalate" => new Escalate(Int(2)),
            "strike" => new Strike(Int(2)),
            "back" => new BackDown(Int(2)),
            "concede" => new Concede(Int(2)),
            "mobilise" => new Mobilise(Int(2)),
            "withdraw" => new WithdrawGuarantee(Int(2)),
            "ask" => new AskGuarantee(Int(2), p[3]),
            "answer" => new AnswerGuarantee(Int(2), p[3] == "1"),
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

    private string CrisisEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':', 2);
        string Name(string tag) => ByTag(tag) is var c and >= 0 ? Esc(CountryName(c)) : Esc(tag);
        string Stage(string key) => Cr.Definition.Stages.FirstOrDefault(x => x.Key == key)?.NameTr ?? key;
        string Demanded(string key)
        {
            var d = key.Split(':');
            switch (d[0])
            {
                case "policy":
                    return _politics.FindPolicy(d[1]) is { } p ? Esc(p.LabelTr(int.Parse(d[2], CultureInfo.InvariantCulture))) : Esc(key);
                case "treaty": return $"{Name(d[1])} ile güvenlik anlaşmasından çekilme";
                case "sanction": return "yaptırımların kaldırılması";
                default:
                    var claim = Cr.Definition.Claims.FirstOrDefault(c => c.Key == d[1]);
                    string n = claim is null ? d[1] : claim.NameTr;
                    return d[0] == "recognise" ? $"{Esc(n)} talebinin tanınması" : $"{Esc(n)} talebinden vazgeçilmesi";
            }
        }
        string rest = s.Length > 1 ? s[1] : "";
        return e.Kind switch
        {
            EventKind.CrisisStarted => $"{Name(s[0])} hükümetinden talep: {Demanded(rest)}",
            EventKind.CrisisEscalated => rest == "ultimatum" ? $"{Name(s[0])} hükümetine ültimatom verdi" : $"{Name(s[0])} ile krizde {Stage(rest)}",
            EventKind.CrisisMobilised => $"{Name(s[0])} tehdidine karşı yığınak yaptı",
            EventKind.CrisisConceded => $"{Name(s[0])} talebine boyun eğdi: {Demanded(rest)}",
            EventKind.CrisisBackedDown => $"{Name(s[0])} karşısında geri adım attı",
            EventKind.Clash => rest == "won" ? $"{Name(s[0])} ile sınır çatışması: üstün geldi" : $"{Name(s[0])} ile sınır çatışması: geri püskürtüldü",
            EventKind.GuaranteeGiven => $"{Name(s[0])} için {Name(rest)} karşısında güvence verdi",
            EventKind.GuaranteeRefused => $"{Name(s[0])} için güvence vermedi",
            _ => $"{Name(s[0])} için verdiği güvenceden döndü",
        };
    }
}
