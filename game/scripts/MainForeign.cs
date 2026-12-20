using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Commands;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Map;

namespace PaxMind;

/// <summary>Foreign relations in the panels (TASARIM.md §6.14): the info tab, the player's diplomacy view and the news.</summary>
public partial class Main
{
    // the other side the player's diplomacy view is about; -1 until one is picked
    private int _dipTarget = -1;

    private DiplomacyTable Dip => World.Diplomacy;

    private string Tag(int c) => Def.Countries[c].Tag;

    private int ByTag(string tag) => Def.TryGetCountry(tag, out var c) ? c.Index : -1;

    /// <summary>An opinion from −1 to +1 as a signed number: "+0,45".</summary>
    private static string Signed(double v)
        => (v >= 0 ? "+" : "−") + Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

    private static string Billions(double v) => v.ToString("0.0#", CultureInfo.InvariantCulture).Replace('.', ',') + " milyar $";

    private static string OpinionWord(double v) => v switch
    {
        >= 0.6 => "yakın",
        >= 0.25 => "olumlu",
        > -0.25 => "mesafeli",
        > -0.6 => "olumsuz",
        _ => "düşmanca",
    };

    /// <summary>The "Dış" tab: ties, the great powers, the closest and the worst relations, and why.</summary>
    private void DescribeForeign(StringBuilder sb, int country)
    {
        var def = Dip.Definition;
        string faint = InkFaint.ToHtml(false);
        string Names(IEnumerable<int> cs) => string.Join(", ", cs.Select(c => Esc(CountryName(c))));

        var trade = Dip.TreatiesOf(country).Where(t => t.Kind == TreatyKind.Trade).Select(t => t.Other(country)).ToList();
        var security = Dip.TreatiesOf(country).Where(t => t.Kind == TreatyKind.Security).Select(t => t.Other(country)).ToList();
        if (def.InEu(country) && country != def.Eu) sb.Append($"{T("eu", "AB üyesi")}\n");
        else if (def.EuCandidates.Contains(country)) sb.Append($"{T("eu", "AB aday ülkesi")}\n");
        sb.Append($"{T("trade_treaty", "Ticaret anlaşmaları")}: {(trade.Count == 0 ? "yok" : Names(trade))}\n");
        sb.Append($"{T("security_treaty", "Güvenlik anlaşmaları")}: {(security.Count == 0 ? "yok" : Names(security))}\n");
        var gets = def.Actors.Where(a => Dip.Aid(a, country) > 0).ToList();
        var gives = def.Actors.Where(a => Dip.Aid(country, a) > 0).ToList();
        if (gets.Count > 0) sb.Append($"{T("aid", "Aldığı yardım")}: {string.Join(", ", gets.Select(a => $"{Esc(CountryName(a))} {Billions(Dip.Aid(a, country))}"))}\n");
        if (gives.Count > 0) sb.Append($"{T("aid", "Verdiği yardım")}: {string.Join(", ", gives.Select(a => $"{Esc(CountryName(a))} {Billions(Dip.Aid(country, a))}"))}\n");
        var on = def.Actors.Where(a => Dip.Sanctions(a, country)).ToList();
        var by = def.Actors.Where(a => Dip.Sanctions(country, a)).ToList();
        if (on.Count > 0) sb.Append($"{T("sanctions", "Uygulanan yaptırımlar")}: {Names(on)}\n");
        if (by.Count > 0) sb.Append($"{T("sanctions", "Uyguladığı yaptırımlar")}: {Names(by)}\n");
        var (cost, growth) = Dip.EconomicEffects(country);
        if (Math.Abs(growth) >= 0.05 || Math.Abs(cost) >= 0.05)
            sb.Append($"[color=#{faint}]başlangıca göre büyümeye {Points(growth / 100)}, bütçeye %{Dec(cost)} yük[/color]\n");

        // the great powers: how the government sees each, how each sees it, and what the people think
        sb.Append('\n').Append(T("great_powers", "Büyük güçler")).Append('\n');
        foreach (int p in def.Actors.Where(def.IsPower))
        {
            if (p == country) continue;
            RelationLine(sb, country, p);
        }
        // the rest: the warmest and the coldest relations
        var others = def.Actors.Where(a => a != country && !def.IsPower(a)).OrderByDescending(a => Dip.Opinion(country, a)).ThenBy(a => a).ToList();
        if (others.Count > 0)
        {
            sb.Append('\n').Append(T("relations", "En yakın")).Append('\n');
            foreach (int a in others.Take(3)) RelationLine(sb, country, a);
            sb.Append(T("relations", "En gergin")).Append('\n');
            foreach (int a in others.TakeLast(3).Reverse()) RelationLine(sb, country, a);
        }
        DescribeCountryCrises(sb, country);
        DescribeCountryWars(sb, country);
        DescribeCountryArmy(sb, country);
    }

    /// <summary>One relation: the country's opinion and trust, the other side's opinion, the public's view, and the latest causes.</summary>
    private void RelationLine(StringBuilder sb, int country, int other)
    {
        string faint = InkFaint.ToHtml(false);
        double mine = Dip.Opinion(country, other), theirs = Dip.Opinion(other, country);
        sb.Append($"  {Esc(CountryName(other))}: {T("foreign_opinion", OpinionWord(mine))} {Signed(mine)}");
        sb.Append($" · {T("diplomatic_trust", "güven")}\u00A0%{Percent(Dip.Trust(country, other))}");
        sb.Append($" · onlar {Signed(theirs)}");
        if (World.Society.Has(country)) sb.Append($" · {T("public_view", "halk")} {Signed(Dip.PublicView(country, other))}");
        sb.Append('\n');
        var why = Dip.Reasons(country, other, RelationStat.Opinion).Where(r => Math.Abs(r.Effect) >= 0.03).Take(2).Select(r => $"{Esc(r.LabelTr)} {Signed(r.Effect)}").ToList();
        if (why.Count > 0) sb.Append($"    [color=#{faint}]{string.Join(" · ", why)}[/color]\n");
    }

    /// <summary>
    /// The player's diplomacy view: offers waiting for an answer, a choice of the other side, and
    /// the steps toward it. A step that the rules do not allow shows why, faint.
    /// </summary>
    private void DescribeDiplomacy(StringBuilder sb, int country)
    {
        var def = Dip.Definition;
        string faint = InkFaint.ToHtml(false);
        var offers = Dip.ProposalsTo(country);
        if (offers.Count > 0)
        {
            sb.Append(T("treaty_offer", "Bekleyen teklifler")).Append('\n');
            foreach (var p in offers)
            {
                int left = DiplomacyTable.ProposalDays - (World.Day - p.Day);
                string kind = p.Kind == TreatyKind.Trade ? "ticaret" : "güvenlik";
                sb.Append($"  {Esc(CountryName(p.From))}, {kind} anlaşması [color=#{faint}]({left} gün)[/color]: ");
                sb.Append(MoveLink(country, new Move(MoveKind.Accept, p.From, Id: p.Id), "kabul")).Append(" · ");
                sb.Append(MoveLink(country, new Move(MoveKind.Decline, p.From, Id: p.Id), "ret")).Append('\n');
            }
            sb.Append('\n');
        }

        // the other sides worth a look: the powers, the region, and every tie; the rest on request is not needed yet
        var near = def.Actors.Where(a => a != country && (def.IsPower(a) || (def.Region(a) >= 0 && def.Region(a) == def.Region(country))
            || Dip.TreatiesOf(country).Any(t => t.Has(a)) || Dip.Aid(a, country) > 0 || Dip.Aid(country, a) > 0
            || Dip.Sanctions(a, country) || Dip.Sanctions(country, a) || Math.Abs(Dip.Opinion(country, a)) > 0.4)).ToList();
        if (_dipTarget < 0 || _dipTarget == country || !def.IsActor(_dipTarget)) _dipTarget = near.Count > 0 ? near[0] : -1;
        sb.Append(string.Join(" · ", near.Select(a => a == _dipTarget
            ? $"[u]{Esc(Tag(a))}[/u]"
            : $"[url=dip:{Tag(a)}][color=#{faint}]{Esc(Tag(a))}[/color][/url]"))).Append("\n\n");
        if (_dipTarget < 0) return;
        int t = _dipTarget;
        RelationLine(sb, country, t);
        string ties = string.Join(", ", new[]
        {
            Dip.TreatyBetween(TreatyKind.Trade, country, t) is not null ? "ticaret anlaşması" : null,
            Dip.TreatyBetween(TreatyKind.Security, country, t) is not null ? "güvenlik anlaşması" : null,
            Dip.Aid(country, t) > 0 ? $"verdiğimiz yardım {Billions(Dip.Aid(country, t))}" : null,
            Dip.Aid(t, country) > 0 ? $"aldığımız yardım {Billions(Dip.Aid(t, country))}" : null,
            Dip.Sanctions(country, t) ? "yaptırımımız var" : null,
            Dip.Sanctions(t, country) ? "bize yaptırım uyguluyor" : null,
        }.Where(s => s is not null));
        if (ties.Length > 0) sb.Append($"  [color=#{faint}]{ties}[/color]\n");
        sb.Append('\n');

        void Line(string label, params (Move Move, string Text)[] moves)
            => sb.Append($"  {label}: ").Append(string.Join(" · ", moves.Select(m => MoveLink(country, m.Move, m.Text)))).Append('\n');
        Line(T("statement", "Açıklama"), (new Move(MoveKind.Support, t), "destek"), (new Move(MoveKind.Condemn, t), "kınama"),
            (new Move(MoveKind.Recall, t), "büyükelçiyi çağır"));
        foreach (var kind in new[] { TreatyKind.Trade, TreatyKind.Security })
        {
            string label = kind == TreatyKind.Trade ? T("trade_treaty", "Ticaret anlaşması") : T("security_treaty", "Güvenlik anlaşması");
            if (Dip.TreatyBetween(kind, country, t) is { } treaty) Line(label, (new Move(MoveKind.Leave, t, Id: treaty.Id), "çekil"));
            else Line(label, (new Move(kind == TreatyKind.Trade ? MoveKind.ProposeTrade : MoveKind.ProposeSecurity, t), "teklif et"));
        }
        double now = Dip.Aid(country, t), step = Math.Max(0.05, Math.Round(0.0005 * Dip.Gdp(country), 1));
        var aid = new List<(Move, string)> { (new Move(MoveKind.Aid, t, Math.Round(now + step, 2)), $"+{Billions(step)}") };
        if (now > 0) aid.Add((new Move(MoveKind.Aid, t, 0), "kes"));
        Line(T("aid", "Yardım"), aid.ToArray());
        Line(T("sanctions", "Yaptırım"), Dip.Sanctions(country, t)
            ? (new Move(MoveKind.LiftSanction, t), "kaldır")
            : (new Move(MoveKind.Sanction, t), "uygula"));
        DescribeOperations(sb, country, t);
        DescribeDemands(sb, country, t);
    }

    /// <summary>A step as a link, or faint with the reason the rules give; queued steps are marked.</summary>
    private string MoveLink(int country, Move move, string text)
    {
        string faint = InkFaint.ToHtml(false);
        string meta = MoveMeta(move);
        if (_pendingPolicies.Contains(meta)) return $"[color=#{faint}]{text} (sırada)[/color]";
        var plan = Foreign.Plan(World, country, move, World.Day);
        if (plan.Rejected is { } why) return $"[color=#{faint}]{text} ({Esc(RejectText(why))})[/color]";
        string effect = plan.Cost >= 0.05 ? $" [color=#{faint}]%{Dec(plan.Cost)}[/color]" : "";
        return $"[url={meta}]{text}[/url]{effect}";
    }

    private string MoveMeta(Move m) => $"move:{m.Kind}:{Tag(m.Target)}:{m.Amount.ToString(CultureInfo.InvariantCulture)}:{m.Id}";

    /// <summary>The rule's reason in Turkish, short.</summary>
    private static string RejectText(string why) => why switch
    {
        _ when why.StartsWith("blocked in the EU by ") => $"AB'de {why["blocked in the EU by ".Length..]} engelliyor",
        "already have that treaty" => "zaten var",
        "refused too recently" => "yakında reddedildi",
        "made an offer too recently" => "yılda bir teklif",
        "already bound in the EU" => "AB içinde zaten var",
        "already sanctions them" => "zaten var",
        "gives them aid" => "yardım veriyoruz",
        "sanctions them" => "yaptırım varken olmaz",
        "sanctions between them" => "yaptırım varken olmaz",
        "an offer is waiting" => "teklif bekliyor",
        "spoke about them too recently" => "yılda bir",
        "changed too recently" => "yakında değişti",
        "over the aid budget" or "more than the country can give" => "bütçe yetmez",
        _ => why,
    };

    /// <summary>Clicks in the diplomacy view: picking the other side, and the player's steps.</summary>
    private bool ForeignClick(string meta)
    {
        if (meta.StartsWith("dip:"))
        {
            _dipTarget = ByTag(meta["dip:".Length..]);
            _tip.Visible = false;
            ShowPolicies();
            return true;
        }
        if (!meta.StartsWith("move:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        var p = meta.Split(':');
        if (!Enum.TryParse<MoveKind>(p[1], out var kind)) return true;
        double amount = double.Parse(p[3], CultureInfo.InvariantCulture);
        int id = int.Parse(p[4], CultureInfo.InvariantCulture);
        if (Foreign.Plan(World, _player, new Move(kind, ByTag(p[2]), amount, id), World.Day).Rejected is not null) return true;
        _sim.Commands.Submit(_player, new ForeignMove(kind, p[2], amount, id));
        _pendingPolicies.Add(meta);
        ShowPolicies();
        return true;
    }

    private string ForeignEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':');
        string Name(string tag) => ByTag(tag) is var c and >= 0 ? Esc(CountryName(c)) : Esc(tag);
        string Kind(string k) => k == "trade" ? "ticaret" : "güvenlik";
        return e.Kind switch
        {
            EventKind.Statement => s[0] switch
            {
                "support" => $"{Name(s[1])} ile dayanışma bildirdi",
                "condemn" => $"{Name(s[1])} hükümetini kınadı",
                _ => $"{Name(s[1])} büyükelçisini çağırdı",
            },
            EventKind.AidChanged => double.Parse(s[1], CultureInfo.InvariantCulture) > 0
                ? $"{Name(s[0])} için yıllık yardım {Billions(double.Parse(s[1], CultureInfo.InvariantCulture))}"
                : $"{Name(s[0])} için yardımı kesti",
            EventKind.SanctionImposed => $"{Name(e.Subject)} için yaptırım kararı",
            EventKind.SanctionLifted => $"{Name(e.Subject)} için yaptırımlar kaldırıldı",
            EventKind.TreatyProposed => $"{Name(s[1])} ile {Kind(s[0])} anlaşması önerdi",
            EventKind.TreatySigned => $"{Name(s[1])} ile {Kind(s[0])} anlaşması imzalandı",
            EventKind.TreatyRefused => $"{Name(s[1])} ile {Kind(s[0])} anlaşmasını reddetti",
            EventKind.TreatyBroken => $"{Name(s[1])} ile {Kind(s[0])} anlaşmasından çekildi",
            EventKind.EuVeto => $"AB'nin {Name(s[1])} için {(s[0] == "sanction" ? "yaptırım" : Kind(s[0]) + " anlaşması")} kararını veto etti",
            _ => Esc(e.Subject),
        };
    }
}
