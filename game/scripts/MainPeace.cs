using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;

namespace PaxMind;

/// <summary>The peace table (TASARIM.md §6.16.4): the player picks the articles one by one and sees what they add up to.</summary>
public partial class Main
{
    /// <summary>The articles the player has on the table but not sent, per war, as <see cref="Peace.Key"/>.</summary>
    private readonly Dictionary<int, List<string>> _drafts = [];

    /// <summary>The draft for a war; articles the war has made impossible since are dropped.</summary>
    private PeaceTerms Draft(War w)
    {
        if (!_drafts.TryGetValue(w.Id, out var keys)) return PeaceTerms.White;
        var open = Peace.Options(World, w, w.Attacker).Concat(Peace.Options(World, w, w.Defender)).Select(a => Peace.Key(World, w, a)).ToHashSet();
        keys.RemoveAll(k => !open.Contains(k));
        return new([.. keys.Select(k => Peace.Parse(World, k)!)]);
    }

    private void SetDraft(War w, PeaceTerms t) => _drafts[w.Id] = [.. t.Articles.Select(a => Peace.Key(World, w, a))];

    /// <summary>One article, from the point of view of <paramref name="me"/>.</summary>
    private string ArticleText(War w, PeaceArticle a, int me)
    {
        bool ours = w.SideOf(me) == a.Giver;
        string giver = CountryName(a.Giver);
        var s = Wars.Settings(World)!;
        return a.Kind switch
        {
            ArticleKind.Goal when !w.Involves(me) => a.Giver == w.Defender ? $"{giver} talebi kabul eder ({DemandText(w.Demand)})" : $"{giver} talebinden vazgeçer ({DemandText(w.Demand)})",
            ArticleKind.Goal => a.Giver == w.Defender
                ? $"{(ours ? "talepleri" : "talebimiz")} kabul edilir ({DemandText(w.Demand)})"
                : ours ? $"talebimizden vazgeçeriz ({DemandText(w.Demand)})" : $"{giver} talebinden vazgeçer ({DemandText(w.Demand)})",
            ArticleKind.Pay => $"{giver} {s.ReparationYears} yıl, yılda GSYH'sinin %{Dec(a.Value * s.ReparationStep)}'i kadar tazminat öder",
            ArticleKind.Demand => $"{giver}: {DemandText(a.Demand!)}",
            _ => $"{giver} {ProvinceName(a.Value)} ilini bırakır",
        };
    }

    /// <summary>What a peace gives, from the point of view of <paramref name="me"/>: its articles in one line.</summary>
    private string TermsText(War w, PeaceTerms t, int me)
    {
        if (t.IsWhite) return "beyaz barış (savaştan önceki duruma dönüş)";
        var parts = t.Articles.Where(a => a.Kind == ArticleKind.Goal).Select(a => ArticleText(w, a, me)).ToList();
        foreach (var land in t.Articles.Where(a => a.Kind == ArticleKind.Cede).GroupBy(a => a.Giver))
        {
            var ids = land.Select(a => a.Value).ToList();
            parts.Add($"{CountryName(land.Key)} {ids.Count} il bırakır: {string.Join(", ", ids.Take(4).Select(ProvinceName))}{(ids.Count > 4 ? "…" : "")}");
        }
        parts.AddRange(t.Articles.Where(a => a.Kind is ArticleKind.Pay or ArticleKind.Demand).Select(a => ArticleText(w, a, me)));
        return string.Join("; ", parts);
    }

    /// <summary>The peace table view: every war the player leads a side in.</summary>
    private void DescribePeaceTable(StringBuilder sb, int country)
    {
        foreach (var w in Wr.Of(country).Where(w => w.IsMain(country)))
        {
            sb.Append($"{Esc(CountryName(w.Enemy(country)))} ile {(w.Operation ? "çatışma" : "savaş")}, {World.Day - w.Start} gündür · {T("war_score", "durum")}\u00A0{Points(Wars.Score(World, w, country))}\n");
            DescribePeace(sb, w, country);
        }
    }

    /// <summary>The peace on the table and the player's own draft, in the war view of a main side.</summary>
    private void DescribePeace(StringBuilder sb, War w, int country)
    {
        string faint = InkFaint.ToHtml(false);
        int enemy = w.Enemy(country);
        int left = w.Offer is { } on ? Wars.Settings(World)!.OfferDays - (World.Day - on.Day) : 0;
        if (w.Offer is { } o && o.From != country)
        {
            sb.Append($"  {T("peace", "Barış teklifi")}: {Esc(CountryName(o.From))} öneriyor [color=#{faint}]({left} gün)[/color]: {Esc(TermsText(w, o.Terms, country))}\n    ");
            sb.Append($"{T("peace_value", "bize değeri")}\u00A0{Points(Peace.ValueFor(World, w, o.Terms, country))} · ");
            sb.Append(WarLink($"wr:answer:{w.Id}:1", "kabul et", Peace.Check(World, w, o.From, o.Terms))).Append(" · ")
              .Append(WarLink($"wr:answer:{w.Id}:0", "reddet", null)).Append(" · ")
              .Append(WarLink($"wr:tcopy:{w.Id}", "masaya al ve değiştir", null)).Append('\n');
        }
        else if (w.Offer is { } mine)
            sb.Append($"  [color=#{faint}]teklifimiz masada, {left} gün içinde yanıt verirler: {Esc(TermsText(w, mine.Terms, country))}[/color]\n");

        DescribeMediator(sb, w, country);
        sb.Append('\n');

        var draft = Draft(w);
        sb.Append($"  {T("peace", "Masadaki teklif")}: {Esc(TermsText(w, draft, country))}\n");
        double value = Peace.ValueFor(World, w, draft, country), most = -WarMind.Reservation(World, w, enemy, country);
        string guess = value <= most - 0.05 ? "kabul etmelerini bekliyoruz" : value <= most + 0.05 ? "kararsız kalırlar" : "reddetmelerini bekliyoruz";
        sb.Append($"    {T("peace_value", "bize değeri")}\u00A0{Points(value)} · {T("peace_limit", "kabul edecekleri üst sınır")}\u00A0{Points(most)} · {guess}\n    ");
        sb.Append(WarLink($"wr:tsend:{w.Id}", w.Offer is { } theirs && theirs.From != country ? "karşı teklif gönder" : "teklifi gönder", Peace.Check(World, w, country, draft)))
          .Append(" · ").Append(WarLink($"wr:tadvise:{w.Id}", "bakanlığın önerisi", null));
        if (!draft.IsWhite) sb.Append(" · ").Append(WarLink($"wr:tclear:{w.Id}", "masayı boşalt", null));
        sb.Append($"\n\n[color=#{faint}]Bir maddeye tıklayınca masaya konur ya da kalkar. Yanındaki sayı değeridir.[/color]\n");
        DescribeArticles(sb, w, draft, enemy, "İstediklerimiz");
        DescribeArticles(sb, w, draft, country, "Verdiklerimiz");
        sb.Append('\n');
    }

    /// <summary>What one side could give, as links that put an article on the table or take it off.</summary>
    private void DescribeArticles(StringBuilder sb, War w, PeaceTerms draft, int giver, string head)
    {
        string faint = InkFaint.ToHtml(false);
        var options = Peace.Options(World, w, giver);
        string Item(PeaceArticle a, string text)
        {
            bool on = draft.Articles.Contains(a);
            string link = $"[url=wr:t:{w.Id}:{Peace.Key(World, w, a)}]{(on ? $"[b]✓\u00A0{Esc(text)}[/b]" : Esc(text))}[/url]";
            return $"{link}\u00A0[color=#{faint}]{Points((giver == _player ? -1 : 1) * Peace.Worth(World, w, a))}[/color]";
        }
        void Line(string name, IEnumerable<string> items) => sb.Append($"  {name}\n    {string.Join("\n    ", items)}\n");
        sb.Append($"\n{head}\n");
        Line("savaşın konusu", options.Where(a => a.Kind == ArticleKind.Goal).Select(a => Item(a, a.Giver == w.Defender ? DemandText(w.Demand) : "talepten vazgeçilmesi")));
        var land = options.Where(a => a.Kind == ArticleKind.Cede).ToList();
        if (land.Count > 0) Line("il", land.Select(a => Item(a, ProvinceName(a.Value))));
        else if (giver != _player && w.Involves(_player))
            sb.Append($"  il\n    [color=#{faint}]{(w.Operation ? "operasyonda toprak alınmaz" : "istemek için talep ettiğimiz bir ili (başkent hariç) elimizde tutmalıyız")}[/color]\n");
        double step = Wars.Settings(World)!.ReparationStep;
        sb.Append("  yıllık tazminat, GSYH payı\n    ").Append(string.Join(" · ", options.Where(a => a.Kind == ArticleKind.Pay).Select(a => Item(a, $"%{Dec(a.Value * step)}")))).Append('\n');
        var more = options.Where(a => a.Kind == ArticleKind.Demand).ToList();
        if (more.Count > 0) Line($"ek talep [color=#{faint}](en çok {Wars.Settings(World)!.PeaceExtra})[/color]", more.Select(a => Item(a, DemandText(a.Demand!))));
    }

    /// <summary>Clicks that only change the draft. False if the link is not one of them.</summary>
    private bool PeaceDraftClick(string meta)
    {
        var p = meta.Split(':', 4);
        if (p.Length < 3 || p[1] is not ("t" or "tclear" or "tadvise" or "tcopy")) return false;
        if (Wr.Find(int.Parse(p[2], CultureInfo.InvariantCulture)) is not { } w) return true;
        if (p[1] == "tclear") _drafts.Remove(w.Id);
        else if (p[1] == "tcopy") { if (w.Offer is { } o) SetDraft(w, o.Terms); }
        else if (p[1] == "tadvise")
        {
            if (!w.Involves(_player))
            {
                SetDraft(w, WarMind.MediationTerms(World, w, _player) ?? PeaceTerms.White);
                return true;
            }
            // what the other side is thought to grant, whether or not fighting on looks better
            double most = -WarMind.Reservation(World, w, w.Enemy(_player), _player);
            SetDraft(w, Peace.Within(World, w, _player, most - 0.05) ?? PeaceTerms.White);
        }
        else if (Peace.Parse(World, p[3]) is { } a)
        {
            var list = Draft(w).Articles.ToList();
            if (!list.Remove(a))
            {
                // one side pays, once; one side gives way on the goal
                if (a.Kind is ArticleKind.Pay or ArticleKind.Goal) list.RemoveAll(x => x.Kind == a.Kind);
                list.Add(a);
            }
            SetDraft(w, new(list));
        }
        return true;
    }
}
