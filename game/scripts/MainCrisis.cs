using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Diplomacy;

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

    /// <summary>A crisis command as a link, or faint with the reason the rules give.</summary>
    private string CrisisLink(string meta, string text, string? rejected)
    {
        string faint = InkFaint.ToHtml(false);
        if (_pendingPolicies.Contains(meta)) return $"[color=#{faint}]{text} (sırada)[/color]";
        if (rejected is not null) return $"[color=#{faint}]{text} ({Esc(CrisisReject(rejected))})[/color]";
        return $"[url={meta}]{text}[/url]";
    }

    /// <summary>The demands the player may make of the country picked in the diplomacy view.</summary>
    private void DescribeDemands(StringBuilder sb, int country, int t)
    {
        if (Cr.Definition.MaxAsChallenger <= 0 || !World.Politics.Has(t)) return;
        string faint = InkFaint.ToHtml(false);
        if (Cr.Between(country, t) is { } open)
        {
            sb.Append($"  {T("crisis", "Kriz")}: {Esc(DemandText(open.Demand))}, {StageName(open.Stage)} [color=#{faint}](Kriz görünümünde)[/color]\n");
            return;
        }
        DescribeMotion(sb, country);
        var demands = new List<Demand>();
        foreach (var c in Cr.ActiveClaims)
        {
            if (c.Claimant == country && c.Against == t) demands.Add(new Demand(DemandKind.Recognise, Claim: c.Index));
            if (c.Against == country && c.Claimant == t) demands.Add(new Demand(DemandKind.Renounce, Claim: c.Index));
        }
        foreach (var dp in Cr.Definition.Policies)
        {
            int to = World.Politics.PolicyLevel(t, dp.Policy) + (dp.Up ? 1 : -1);
            if (to >= 0 && to < _politics.Policies[dp.Policy].Levels.Count) demands.Add(new Demand(DemandKind.Policy, dp.Policy, to));
        }
        foreach (var tr in Dip.TreatiesOf(t))
            if (tr.Kind == TreatyKind.Security && tr.Other(t) != country) demands.Add(new Demand(DemandKind.Treaty, Third: tr.Other(t)));
        if (Dip.Sanctions(t, country)) demands.Add(new Demand(DemandKind.Sanction));
        sb.Append($"  {T("demand", "Talep")} [color=#{faint}](kriz başlatır; ya da doğrudan {T("war", "savaş")} veya {T("military_operation", "operasyon")})[/color]:\n");
        foreach (var d in demands)
        {
            string meta = $"cr:demand:{Tag(t)}:{d.Kind}:{d.Policy}:{d.Level}:{d.Third}:{d.Claim}";
            sb.Append($"    {CrisisLink(meta, Esc(DemandText(d)), Crises.CheckDemand(World, country, t, d, World.Day))}{ProposeWarLinks(country, t, d)}\n");
        }
    }

    /// <summary>
    /// The player's crisis view: every crisis it is in, with the odds as its leader sees them and
    /// the moves open to it; requests to stand by others; its claims.
    /// </summary>
    private void DescribeCrises(StringBuilder sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        sb.Append($"{T("resolve", "Kararlılık itibarı")}\u00A0%{Percent(Cr.Resolve(country))}\n\n");
        var mine = Cr.Involving(country).ToList();
        if (mine.Count == 0) sb.Append($"[color=#{faint}]Süren kriz yok. Talepler diplomasi görünümünde.[/color]\n");
        foreach (var c in mine)
        {
            int side = c.SideOf(country);
            sb.Append($"{Esc(CountryName(c.Challenger))} → {Esc(CountryName(c.Target))}: {Esc(DemandText(c.Demand))}\n");
            int days = World.Day - c.StageDay;
            string stage = c.Stage == Stage.Ultimatum
                ? $"{T("ultimatum", "ültimatom")}, süre {Math.Max(0, Crises.Deadline(World, c) - World.Day)} gün"
                : $"{T("crisis_stage", StageName(c.Stage))}, {days} gündür";
            sb.Append($"  {stage}");
            if (c.TargetMobilised) sb.Append($" · {Esc(CountryName(c.Target))} yığınak yaptı");
            sb.Append('\n');
            // the odds as this leader believes them: the player sees what its leader would (rule 7)
            double p = Crises.Odds(World, c, country);
            double ours = side == c.Challenger ? p : 1 - p;
            sb.Append($"  {T("clash_odds", "çatışmada tahmini şansımız")}\u00A0%{Percent(ours)}");
            if (c.Guarantees.Count > 0)
                sb.Append(" · güvenceler: " + string.Join(", ", c.Guarantees.Select(g => $"{Esc(CountryName(g.Guarantor))} → {Esc(CountryName(g.Side))}")));
            sb.Append('\n');
            var links = new List<string>();
            if (country == c.Challenger)
            {
                if (c.Stage < Stage.Ultimatum)
                    links.Add(CrisisLink($"cr:escalate:{c.Id}", $"tırmandır: {StageName(c.Stage + 1)}", Crises.CheckEscalate(World, c, country, World.Day)));
                else
                {
                    links.Add(CrisisLink($"cr:strike:{c.Id}", "sınır çatışması", Crises.CheckStrike(World, c, country, World.Day)));
                    if (Wars.Settings(World) is not null) links.Add(DeclareLink(c, country));
                }
                var back = Cr.Definition.Stages[(int)c.Stage];
                string cost = back.BackDownApproval < 0 ? $" [color=#{faint}]onay {Points(back.BackDownApproval)}[/color]" : "";
                links.Add(CrisisLink($"cr:back:{c.Id}", "geri adım", null) + cost);
            }
            else if (country == c.Target)
            {
                links.Add(CrisisLink($"cr:concede:{c.Id}", "boyun eğ", null)
                    + $" [color=#{faint}]onay {Points(Cr.Definition.ConcedeApproval * Crises.Stake(World, c.Demand))}[/color]");
                links.Add(CrisisLink($"cr:mobilise:{c.Id}", "yığınak", Crises.CheckMobilise(c, country)));
            }
            else
                links.Add(CrisisLink($"cr:withdraw:{c.Id}", "güvenceyi geri çek", null));
            sb.Append("  ").Append(string.Join(" · ", links)).Append('\n');
            if (country == c.Challenger || country == c.Target)
            {
                // who to ask: those who like us better than the other side
                var asks = Dip.Definition.Actors.Where(g => Crises.CheckRequest(World, c, country, g) is null
                    && Dip.Opinion(g, country) > Dip.Opinion(g, c.Other(country)))
                    .OrderByDescending(g => Dip.Opinion(g, country) - Dip.Opinion(g, c.Other(country))).Take(5).ToList();
                var waiting = Cr.RequestsFor(c.Id).Where(r => r.From == country).Select(r => Esc(Tag(r.Guarantor))).ToList();
                if (asks.Count > 0 || waiting.Count > 0)
                {
                    sb.Append($"  {T("guarantee", "güvence iste")}: ");
                    sb.Append(string.Join(" · ", asks.Select(g => CrisisLink($"cr:ask:{c.Id}:{Tag(g)}", Esc(Tag(g)), null))));
                    if (waiting.Count > 0) sb.Append($" [color=#{faint}](bekleniyor: {string.Join(", ", waiting)})[/color]");
                    sb.Append('\n');
                }
            }
            sb.Append('\n');
        }

        var requests = Cr.RequestsTo(country);
        if (requests.Count > 0)
        {
            sb.Append(T("guarantee", "Güvence istekleri")).Append('\n');
            foreach (var r in requests)
            {
                if (Cr.Find(r.Crisis) is not { } c) continue;
                int left = Cr.Definition.Guarantee.RequestDays - (World.Day - r.Day);
                sb.Append($"  {Esc(CountryName(r.From))}, {Esc(CountryName(c.Other(r.From)))} karşısında [color=#{faint}]({left} gün)[/color]: ");
                sb.Append(CrisisLink($"cr:answer:{r.Id}:1", "güvence ver", null)).Append(" · ").Append(CrisisLink($"cr:answer:{r.Id}:0", "reddet", null)).Append('\n');
            }
            sb.Append('\n');
        }

        var claims = Cr.ClaimsOf(country).ToList();
        if (claims.Count > 0)
        {
            sb.Append(T("claim", "Toprak talepleri")).Append('\n');
            foreach (var c in claims) sb.Append($"  {ClaimLine(c)}\n");
        }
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
    private void DescribeCountryCrises(StringBuilder sb, int country)
    {
        if (Cr.Definition.MaxAsChallenger <= 0) return;
        var crises = Cr.Involving(country).ToList();
        var claims = Cr.ClaimsOf(country).Where(c => Cr.Status(c.Index) == ClaimStatus.Active).ToList();
        if (crises.Count == 0 && claims.Count == 0) return;
        sb.Append('\n');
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
