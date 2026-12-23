using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Commands;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Map;
using PaxMind.Ui;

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
    private void DescribeForeign(Sheet sb, int country)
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
            sb.Append($"[color=#{faint}]2027'ye göre büyümeye {Points(growth / 100)}, bütçeye %{Dec(cost)} yük[/color]\n");

        // the great powers and the warmest and coldest relations, both ways; the picked one with its reasons
        if (_tieOf != country) (_tieOf, _tie) = (country, -1);
        bool society = World.Society.Has(country);
        string[] heads = ["bakışı", "karşılığı", society ? "halkı" : ""];
        void Table(IEnumerable<int> with)
        {
            sb.Add(new KindsBlock(heads, [.. with.Select(o =>
            {
                double mine = Dip.Opinion(country, o), theirs = Dip.Opinion(o, country), people = society ? Dip.PublicView(country, o) : 0;
                return new KindRow("", CountryName(o), [Signed(mine), Signed(theirs), society ? Signed(people) : ""], $"fr:{Tag(o)}", o == _tie, MarkFor(o),
                    [Level(mine, -0.25, 0.25), Level(theirs, -0.25, 0.25), Level(people, -0.25, 0.25)]);
            })]));
            if (!with.Contains(_tie)) return;
            var why = Dip.Reasons(country, _tie, RelationStat.Opinion).Where(r => Math.Abs(r.Effect) >= 0.03).Take(4).ToList();
            sb.Append($"{T("foreign_opinion", OpinionWord(Dip.Opinion(country, _tie)))} · {T("diplomatic_trust", "güven")} %{Percent(Dip.Trust(country, _tie))}"
                + (why.Count == 0 ? $" · [color=#{faint}]2027'den beri belirgin bir değişiklik yok[/color]" : ""));
            if (why.Count > 0) sb.Effects(why.Select(r => new Effect(r.LabelTr, Signed(r.Effect), Math.Sign(r.Effect))));
        }
        sb.Head("Büyük güçler", Tip("great_powers"));
        Table(def.Actors.Where(p => def.IsPower(p) && p != country).ToList());
        heads = ["", "", ""]; // named once
        var others = def.Actors.Where(a => a != country && !def.IsPower(a)).OrderByDescending(a => Dip.Opinion(country, a)).ThenBy(a => a).ToList();
        if (others.Count > 0)
        {
            sb.Head("En yakın", Tip("relations"));
            Table(others.Take(3).ToList());
            sb.Head("En gergin", Tip("relations"));
            Table(others.Skip(3).TakeLast(3).Reverse().ToList());
        }
        if (_tie < 0) sb.Append($"[color=#{faint}]Nedenleri için bir ülkeye tıkla.[/color]\n");
        DescribeCountryCrises(sb, country);
        DescribeCountryWars(sb, country);
        DescribeCountryArmy(sb, country);
    }

    /// <summary>The relation looked at in the "Dış" tab, and whose it is.</summary>
    private int _tie = -1, _tieOf = -1;

    private Mark MarkFor(int c) => new(Tag(c), Look.Now.CountryInk(Def.Countries[c].Color, Def.Countries[c].Playable).ToHtml(false));

    /// <summary>
    /// The player's diplomacy view (TASARIM.md §12.10): at the left the countries that matter to it,
    /// warmest first, with how each sees us; at the right the one picked, face to face.
    /// </summary>
    private void DescribeDiplomacy(Sheet sb, int country)
    {
        var def = Dip.Definition;
        // the other sides worth a look: the powers, the region, and every tie; any other by a click on the map
        var near = def.Actors.Where(a => a != country && (a == _dipTarget || def.IsPower(a) || (def.Region(a) >= 0 && def.Region(a) == def.Region(country))
            || Dip.TreatiesOf(country).Any(t => t.Has(a)) || Dip.Aid(a, country) > 0 || Dip.Aid(country, a) > 0
            || Dip.Sanctions(a, country) || Dip.Sanctions(country, a) || Math.Abs(Dip.Opinion(country, a)) > 0.4)).ToList();
        if (_dipTarget < 0 || _dipTarget == country || !def.IsActor(_dipTarget)) _dipTarget = near.Count > 0 ? near[0] : -1;
        if (_dipTarget < 0) return;

        RosterRow Row(int a)
        {
            double view = Dip.Opinion(a, country);
            var (value, mood) = World.Wars.Of(country).Any(w => w.Opposed(country, a)) ? ("savaş", -1)
                : Cr.Between(country, a) is not null ? ("kriz", -1) : (Signed(view), Level(view, -0.25, 0.25));
            return new RosterRow(MarkFor(a), CountryName(a), value, mood, $"dip:{Tag(a)}", a == _dipTarget);
        }
        var sorted = near.OrderByDescending(a => Dip.Opinion(a, country)).ThenBy(a => a).Select(a => (Actor: a, Row: Row(a))).ToList();
        var list = new Sheet();
        list.Head("Büyük güçler", Tip("great_powers"));
        list.Add(new RosterBlock(sorted.Where(x => def.IsPower(x.Actor)).Select(x => x.Row).ToList()));
        list.Head("Ülkeler", Tip("foreign_opinion"), "bize bakışları");
        list.Add(new RosterBlock(sorted.Where(x => !def.IsPower(x.Actor)).Select(x => x.Row).ToList()));

        var deal = new Sheet();
        // offers of the country in view are shown with it
        foreach (var p in Dip.ProposalsTo(country).Where(p => p.From != _dipTarget)) deal.Add(OfferCard(p));
        DescribeDealings(deal, country, _dipTarget);
        sb.Add(new SplitBlock(list, deal, RosterText, DealText));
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
        "gave its word" => "verilen söz bağlıyor",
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
        if (meta.StartsWith("fr:"))
        {
            int with = ByTag(meta["fr:".Length..]);
            _tie = _tie == with ? -1 : with; // the right panel is drawn again after every click in it
            return true;
        }
        if (meta.StartsWith("dip:"))
        {
            _dipTarget = ByTag(meta["dip:".Length..]);
            _policyScroll.ScrollVertical = 0;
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
            EventKind.TreatyLapsed => $"{Name(s[1])} ile süresi dolan {Kind(s[0])} anlaşmasını yenilemedi",
            EventKind.TreatyBroken => $"{Name(s[1])} ile {Kind(s[0])} anlaşmasından çekildi",
            EventKind.EuVeto => $"AB'nin {Name(s[1])} için {(s[0] == "sanction" ? "yaptırım" : Kind(s[0]) + " anlaşması")} kararını veto etti",
            _ => Esc(e.Subject),
        };
    }
}
