using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Ui;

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

    /// <summary>What the giver would really pay a year, % of its GDP: a small winner cannot take in a big payer's percent.</summary>
    private string PaidShare(War w, PeaceArticle a)
    {
        double share = Wars.Paid(World, a.Giver, a.Giver == w.Attacker ? w.Defender : w.Attacker, a.Value * Wars.Settings(World)!.ReparationStep);
        return share >= 0.05 ? Dec(share) : share.ToString("0.###", TurkishText);
    }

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
            ArticleKind.Pay => $"{giver} {s.ReparationYears} yıl boyunca yılda GSYH'sinden %{PaidShare(w, a)} tazminat öder",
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
    private void DescribePeaceTable(Sheet sb, int country)
    {
        foreach (var w in Wr.Of(country).Where(w => w.IsMain(country)))
        {
            double score = Wars.Score(World, w, country);
            sb.Head(CountryName(w.Enemy(country)), Tip("peace"), $"{(w.Operation ? "çatışma" : "savaş")}, {World.Day - w.Start} gündür · durum {Points(score)}");
            DescribePeace(sb, w, country);
        }
    }

    /// <summary>The peace on the table and the player's own draft, in the war view of a main side.</summary>
    private void DescribePeace(Sheet sb, War w, int country)
    {
        string faint = InkFaint.ToHtml(false);
        int enemy = w.Enemy(country);
        int left = w.Offer is { } on ? Wars.Settings(World)!.OfferDays - (World.Day - on.Day) : 0;
        if (w.Offer is { } o && o.From != country)
            sb.Add(new Card($"{CountryName(o.From)} barış öneriyor")
            {
                Icon = "peace", Tip = Tip("peace"), Right = $"{left} gün",
                Body = $"{Esc(Cap(TermsText(w, o.Terms, country)))}\n{T("peace_value", "Bize değeri")}\u00A0{Points(Peace.ValueFor(World, w, o.Terms, country))}",
                Buttons = [WarBtn($"wr:answer:{w.Id}:1", "Kabul et", Peace.Check(World, w, o.From, o.Terms), main: true), WarBtn($"wr:answer:{w.Id}:0", "Reddet", null),
                    WarBtn($"wr:tcopy:{w.Id}", "Masaya al ve değiştir", null)],
            });
        else if (w.Offer is { } mine)
            sb.Append($"[color=#{faint}]Teklifimiz masada, {left} gün içinde yanıt verirler: {Esc(TermsText(w, mine.Terms, country))}[/color]");

        DescribeMediator(sb, w, country);

        var draft = Draft(w);
        double value = Peace.ValueFor(World, w, draft, country), most = -WarMind.Reservation(World, w, enemy, country);
        string guess = value <= most - 0.05 ? "Kabul etmelerini bekliyoruz." : value <= most + 0.05 ? "Kararsız kalırlar." : "Reddetmelerini bekliyoruz.";
        int mood = value <= most - 0.05 ? 1 : value <= most + 0.05 ? 0 : -1;
        sb.Add(new LetterBlock(draft.IsWhite ? "Taraflar savaştan önceki duruma döner." : string.Join("\n", draft.Articles.Select((a, i) => $"{i + 1}. {Cap(ArticleText(w, a, country))}.")),
            $"Masadaki teklif, {CountryName(country)} — {CountryName(enemy)}"));
        sb.Add(new WorthBlock(value, $"Bize değeri {Points(value)}", Tip("peace_value"), most, $"Kabul edecekleri üst sınır {Points(most)}", Tip("peace_limit"), guess, mood));
        var buttons = new List<Btn>
        {
            WarBtn($"wr:tsend:{w.Id}", w.Offer is { } theirs && theirs.From != country ? "Karşı teklif gönder" : "Teklifi gönder", Peace.Check(World, w, country, draft), main: true),
            WarBtn($"wr:tadvise:{w.Id}", "Bakanlığın önerisi", null),
        };
        if (!draft.IsWhite) buttons.Add(WarBtn($"wr:tclear:{w.Id}", "Masayı boşalt", null));
        sb.Buttons(buttons);
        Sheet wanted = new(), given = new();
        DescribeArticles(wanted, w, draft, enemy, "İstediklerimiz");
        DescribeArticles(given, w, draft, country, "Verdiklerimiz");
        sb.Add(new SplitBlock(wanted, given, HalfText, HalfText));
    }

    /// <summary>What one side could give, as buttons that put an article on the table or take it off.</summary>
    private void DescribeArticles(Sheet sb, War w, PeaceTerms draft, int giver, string head)
    {
        string faint = InkFaint.ToHtml(false);
        var options = Peace.Options(World, w, giver);
        var rows = new List<ArticleRow>();
        void Rows(string group, ArticleKind kind, Func<PeaceArticle, string> text)
        {
            foreach (var a in options.Where(a => a.Kind == kind))
            {
                double worth = (giver == _player ? -1 : 1) * Peace.Worth(World, w, a);
                rows.Add(new(group, Cap(text(a)), Points(worth), w.Involves(_player) ? Math.Sign(Math.Round(worth, 2)) : 0, $"wr:t:{w.Id}:{Peace.Key(World, w, a)}", draft.Articles.Contains(a)));
            }
        }
        var s = Wars.Settings(World)!;
        Rows("Savaşın konusu", ArticleKind.Goal, a => a.Giver == w.Defender ? DemandText(w.Demand) : "talepten vazgeçilmesi");
        Rows("İl", ArticleKind.Cede, a => ProvinceName(a.Value));
        Rows($"Tazminat, {s.ReparationYears} yıl boyunca", ArticleKind.Pay, a => $"yılda GSYH'den %{PaidShare(w, a)}");
        Rows($"Ek talep, en çok {s.PeaceExtra}", ArticleKind.Demand, a => DemandText(a.Demand!));
        sb.Head(head, Tip("peace_value"), "değeri");
        if (rows.Count > 0) sb.Add(new ArticlesBlock(rows));
        if (giver != _player && w.Involves(_player) && !options.Any(a => a.Kind == ArticleKind.Cede))
            sb.Append($"[color=#{faint}]İl: {(w.Operation ? "operasyonda toprak alınmaz" : "istemek için talep ettiğimiz bir ili (başkent hariç) elimizde tutmalıyız")}.[/color]\n");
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
