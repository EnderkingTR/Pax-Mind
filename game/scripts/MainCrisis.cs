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
        DemandKind.Recognise => ClaimDemand(Cr.Claim(d.Claim)),
        _ => $"{ClaimName(Cr.Claim(d.Claim))} talebinden vazgeçilmesi",
    };

    /// <summary>A claim's name: a claim opened in play goes by its province.</summary>
    private string ClaimName(ClaimDef c) => Cr.IsOpened(c) ? ProvinceName(c.Provinces[0]) : c.NameTr;

    /// <summary>What recognising a claim means: for one opened in play, the land itself.</summary>
    private string ClaimDemand(ClaimDef c) => Cr.IsOpened(c) ? $"{ClaimName(c)} ilinin verilmesi" : $"{c.NameTr} talebinin tanınması";

    private static string GroundWord(ClaimKind k) => k switch
    {
        ClaimKind.Core => "çekirdek",
        ClaimKind.Historic => "tarihî",
        ClaimKind.Lost => "kaybedilmiş toprak",
        ClaimKind.Kin => "soydaş",
        ClaimKind.Conquest => "gerekçesiz",
        _ => "sembolik",
    };

    private static string ClaimReject(string why) => why switch
    {
        "their capital" => "başkent istenemez",
        "a security partner" => "güvenlik ortağımız",
        "not next to our land" => "sınırımızda değil",
        "claimed land too recently" => "yakında talep açtık",
        "we gave this claim up" => "bu talepten vazgeçmiştik",
        "already claimed" => "talebimiz var",
        _ => why,
    };

    /// <summary>
    /// Another country's province: our claim on it, or what opening one would rest on and cost
    /// (§6.15.1). Nothing where the land is out of reach.
    /// </summary>
    private void DescribeClaimOn(Sheet sb, int id, int owner)
    {
        if (_player < 0 || owner == _player || Cr.Definition.Opening is not { } s || !World.Politics.Has(owner)) return;
        string? why = Claims.Check(World, _player, id, World.Day);
        if (why is "not next to our land" or "only between countries on the map" or "no such province") return;
        sb.Head("Toprak talebi", Tip("open_claim"));
        if (why is "already claimed" or "we gave this claim up")
        {
            var c = Cr.Claims.First(c => c.Claimant == _player && c.Against == owner && (c.Whole || c.Provinces.Contains(id)));
            sb.Append($"{(why == "already claimed" ? "Bu il için talebimiz var" : "Bu talepten vazgeçtik")}: {Esc(ClaimName(c))} ({ClaimWord(c)}).");
            return;
        }
        double kin = Claims.KinShare(World, _player, id), offence = Claims.Offence(World, _player, id);
        var ground = Claims.Ground(World, _player, id);
        string reason = ground switch
        {
            ClaimKind.Lost => "2027'de bizimdi",
            ClaimKind.Kin => $"halkın %{Percent(kin)} kadarı soydaşımız",
            _ => "yok",
        };
        sb.Add(new LedgerBlock([
            new Entry("Gerekçe", reason, ground == ClaimKind.Conquest ? -1 : 1, Tip("open_claim")),
            new Entry($"{CountryName(owner)}: bakış ve güven", Points(s.TargetOpinion), -1, Tip("foreign_opinion")),
            new Entry("Öteki ülkeler: bakış ve güven", offence > 0 ? Points(offence * s.WorldOpinion) : "tepki yok", offence > 0 ? -1 : 0, Tip("foreign_opinion")),
        ], null));
        sb.Buttons(new Btn("Talep aç", $"cr:open:{id}", why is null ? null : why == "claimed land too recently"
            ? $"{Cr.LastClaim(_player) + (Claims.Held(World, _player, id) ? s.WarCooldown : s.Cooldown) - World.Day} gün sonra" : ClaimReject(why),
            Hint: "Sınır hemen değişmez. İl, krizde boyun eğerlerse ya da savaştan sonra barış masasında alınır."));
    }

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
        // with one crisis, its two sides say both
        if (mine.Count != 1)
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
        foreach (var c in mine) DescribeCrisis(sb, c, country);

        var claims = Cr.ClaimsOf(country).ToList();
        if (claims.Count == 0) return;
        void Claims(string head, bool ours)
        {
            var list = claims.Where(c => c.Claimant == country == ours).ToList();
            if (list.Count == 0) return;
            sb.Head(head, Tip("claim"));
            sb.Add(new LedgerBlock([.. list.Select(c => new Entry(ClaimName(c), $"{CountryName(ours ? c.Against : c.Claimant)}, {ClaimWord(c)}", 0, Tip("claim")))], null));
        }
        Claims("Toprak taleplerimiz", true);
        Claims("Bizden toprak talep edenler", false);
    }

    /// <summary>One crisis: the two sides, how high it has climbed, our steps and those who might stand by us.</summary>
    private void DescribeCrisis(Sheet sb, Crisis c, int country)
    {
        var def = Cr.Definition;
        int side = c.SideOf(country), other = c.Other(side), days = World.Day - c.StageDay;
        bool main = country == side;
        Belligerent Side(int x)
        {
            var with = c.Guarantees.Where(g => g.Side == x).Select(g => CountryName(g.Guarantor)).ToList();
            return new(MarkFor(x), CountryName(x), (with.Count > 0 ? $"güvence veren: {string.Join(", ", with)}" : "güvencesi yok") + (c.Mobilised(x) ? " · yığınak yaptı" : ""));
        }
        sb.Head($"{CountryName(c.Challenger)} → {CountryName(c.Target)}", Tip("crisis"), $"{World.Day - c.Day} gündür");
        // the odds as this leader believes them: the player sees what its leader would (rule 7)
        double p = Crises.Odds(World, c, country), ours = side == c.Challenger ? p : 1 - p;
        sb.Add(new DuelBlock(Side(side), Side(other), $"%{Percent(ours)}", Level(ours, 0.4, 0.6), main ? "çatışmada tahmini şansımız" : "tarafımızın tahmini şansı", Tip("clash_odds"),
            [new("Kararlılık itibarı", Cr.Resolve(side), $"%{Percent(Cr.Resolve(side))}", Cr.Resolve(other), $"%{Percent(Cr.Resolve(other))}", Tip("resolve"))]));
        sb.Append($"{T("demand", "İstenen")}: {Esc(DemandText(c.Demand))}\n");

        string Price(StageDef s) => s.BackDownApproval == 0 && s.BackDownResolve == 0 ? "geri adım bedelsiz" : $"geri adım: onay {Points(s.BackDownApproval)}, itibar {Points(s.BackDownResolve)}";
        int soonest = def.StageDays - days;
        sb.Add(new LadderBlock([.. def.Stages.Select((s, i) => new Rung(Cap(s.NameTr),
            i == (int)c.Stage ? c.Stage == Stage.Ultimatum ? Crises.Deadline(World, c) - World.Day is > 0 and var left ? $"süre {left} gün" : $"süre doldu, karara {Math.Max(0, Crises.Deadline(World, c) + def.GraceDays - World.Day)} gün" : $"{days} gündür"
            : i == (int)c.Stage + 1 && soonest > 0 ? $"en erken {soonest} gün sonra" : "", Price(s)))], (int)c.Stage, Tip("crisis_stage")));

        var steps = new List<StepRow>();
        if (country == c.Challenger)
        {
            if (c.Stage < Stage.Ultimatum)
            {
                string? why = Crises.CheckEscalate(World, c, country, World.Day);
                var act = CrisisBtn($"cr:escalate:{c.Id}", $"Tırmandır: {StageName(c.Stage + 1)}", why, main: true);
                steps.Add(new(why is not null && soonest > 0 ? act with { Refused = $"{soonest} gün sonra" } : act, "baskı artar"));
            }
            else
            {
                steps.Add(new(CrisisBtn($"cr:strike:{c.Id}", "Sınır çatışması", Crises.CheckStrike(World, c, country, World.Day)), "sınırlı, tek seferlik"));
                if (Wars.Settings(World) is not null) steps.AddRange(DeclareSteps(c, country));
            }
            var now = def.Stages[(int)c.Stage];
            steps.Add(new(CrisisBtn($"cr:back:{c.Id}", "Geri adım at", null), now.BackDownApproval < 0 ? $"onay {Points(now.BackDownApproval)}, itibar {Points(now.BackDownResolve)}" : "bedeli yok", now.BackDownApproval < 0 ? -1 : 0));
        }
        else if (country == c.Target)
        {
            steps.Add(new(CrisisBtn($"cr:concede:{c.Id}", "Boyun eğ", null), $"onay {Points(def.ConcedeApproval * Crises.Stake(World, c.Demand) * Claims.GivingFactor(World, c.Demand))}, istenen olur", -1));
            steps.Add(new(CrisisBtn($"cr:mobilise:{c.Id}", "Yığınak yap", Crises.CheckMobilise(c, country)), $"gücümüz ×{Dec(def.MobilisationStrength)}, yılda GSYH %{Dec(def.MobilisationCost)}"));
        }
        else steps.Add(new(CrisisBtn($"cr:withdraw:{c.Id}", "Güvenceyi geri çek", null), "herkes bize daha az güvenir", -1));
        if (!main)
        {
            sb.Steps(steps);
            return;
        }
        Sheet left = new(), right = new();
        left.Head("Adımlarımız");
        left.Steps(steps);
        // who to ask: those who like us better than the other side
        double Lean(int g) => Dip.Opinion(g, country) - Dip.Opinion(g, other);
        string Views(int g) => $"bize {Signed(Dip.Opinion(g, country))}, onlara {Signed(Dip.Opinion(g, other))}";
        var asks = Dip.Definition.Actors.Where(g => Crises.CheckRequest(World, c, country, g) is null && Lean(g) > 0)
            .OrderByDescending(Lean).Take(5).Select(g => new StepRow(CrisisBtn($"cr:ask:{c.Id}:{Tag(g)}", CountryName(g), null), Views(g)));
        var waiting = Cr.RequestsFor(c.Id).Where(r => r.From == country).Select(r => new StepRow(new Btn(CountryName(r.Guarantor), null, "yanıt bekleniyor")));
        var guards = asks.Concat(waiting).ToList();
        right.Head("Güvence iste", Tip("guarantee"), guards.Count > 0 ? "bakışları" : "");
        if (guards.Count > 0) right.Steps(guards);
        else right.Append($"[color=#{InkFaint.ToHtml(false)}]Şu an isteyebileceğimiz bir ülke yok.[/color]");
        sb.Add(new SplitBlock(left, right, HalfText, HalfText));
    }

    /// <summary>"çekirdek, kutsal", and what became of the claim.</summary>
    private string ClaimWord(ClaimDef c)
        => GroundWord(c.Kind) + (c.Sacred ? ", kutsal" : "")
            + Cr.Status(c.Index) switch { ClaimStatus.Recognised => Cr.IsOpened(c) ? " · alındı" : " · tanındı", ClaimStatus.Renounced => " · vazgeçildi", _ => "" };

    private string ClaimLine(ClaimDef c)
    {
        string kind = GroundWord(c.Kind);
        if (c.Sacred) kind += ", kutsal";
        string status = Cr.Status(c.Index) switch
        {
            ClaimStatus.Recognised => Cr.IsOpened(c) ? " · alındı" : $" · {CountryName(c.Against)} tanıdı",
            ClaimStatus.Renounced => " · vazgeçildi",
            _ => "",
        };
        return $"{Esc(ClaimName(c))}: {Esc(CountryName(c.Claimant))} → {Esc(CountryName(c.Against))} ({kind}){Esc(status)}";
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
            "open" => new OpenClaim(Int(2)),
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

    /// <summary>What a demand's key in the log asks for.</summary>
    private string Demanded(string key)
    {
        string Name(string tag) => ByTag(tag) is var c and >= 0 ? Esc(CountryName(c)) : Esc(tag);
        var d = key.Split(':');
        switch (d[0])
        {
            case "policy":
                return _politics.FindPolicy(d[1]) is { } p ? Esc(p.LabelTr(int.Parse(d[2], CultureInfo.InvariantCulture))) : Esc(key);
            case "treaty": return $"{Name(d[1])} ile güvenlik anlaşmasından çekilme";
            case "sanction": return "yaptırımların kaldırılması";
            default:
                var claim = Cr.FindClaim(d[1]);
                string n = claim is null ? d[1] : ClaimName(claim);
                return d[0] == "recognise" ? Esc(claim is null ? n : ClaimDemand(claim)) : $"{Esc(n)} talebinden vazgeçilmesi";
        }
    }

    private string CrisisEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':', 2);
        string Name(string tag) => ByTag(tag) is var c and >= 0 ? Esc(CountryName(c)) : Esc(tag);
        string Stage(string key) => Cr.Definition.Stages.FirstOrDefault(x => x.Key == key)?.NameTr ?? key;
        string rest = s.Length > 1 ? s[1] : "";
        return e.Kind switch
        {
            EventKind.ClaimOpened => $"{Esc(ProvinceName(ProvinceId(e.Subject)))} ili üzerinde talep açtı ({Name(rest.Split(':')[0])})",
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
