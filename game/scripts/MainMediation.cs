using System;
using System.Collections.Generic;
using System.Linq;
using PaxMind.Core.Ai;
using PaxMind.Core.Conflict;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>Mediation in other countries' wars (TASARIM.md §6.16.5): the player puts terms to both sides and sees how each would take them.</summary>
public partial class Main
{
    private string MediationReject(string why) => why switch
    {
        "the war is too young" => $"savaşın ilk {Wars.Settings(World)!.MediateStart} günü arabulucu kabul etmezler",
        "someone is mediating already" => "başka bir ülke aracılık ediyor",
        "mediated too recently" => "yakında denedik",
        "a side does not accept us" => "taraflardan biri bize yeterince güvenmiyor",
        "at war with one of them" => "taraflardan biriyle savaştayız",
        _ => WarReject(why),
    };

    /// <summary>Every war the player is not in, with its own table of terms.</summary>
    private void DescribeMediation(Sheet sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        sb.Append($"[color=#{faint}]İki taraf da kabul ederse barış imzalanır. Aracılık eden ülkeye ikisi de daha çok güvenir.[/color]");
        foreach (var w in Wr.All.Where(w => !w.Involves(country)))
        {
            string a = CountryName(w.Attacker), d = CountryName(w.Defender);
            double score = Wars.Score(World, w, w.Attacker);
            Belligerent Side(int x)
            {
                var with = w.Members(x).Where(m => m != x).Select(CountryName).ToList();
                return new(MarkFor(x), CountryName(x), with.Count > 0 ? $"yanında: {string.Join(", ", with)}" : "yalnız");
            }
            DuelRow Both(string label, Func<int, double> of, string tip)
                => new(label, of(w.Attacker), $"%{Percent(Math.Min(1.5, of(w.Attacker)))}", of(w.Defender), $"%{Percent(Math.Min(1.5, of(w.Defender)))}", tip);
            sb.Head($"{a} — {d}", Tip("mediation"), $"{(w.Operation ? "operasyon" : "savaş")}, {World.Day - w.Start} gündür");
            sb.Add(new DuelBlock(Side(w.Attacker), Side(w.Defender), Points(Math.Abs(score)), 0, Math.Abs(score) < 0.1 ? "denge var" : $"{(score > 0 ? a : d)} önde", Tip("war_score"),
                [Both("Kaybettiği toprak", x => Wars.OccupiedShare(World, x), Tip("occupation")), Both("Yorgunluk", x => Wr.Exhaustion(x), Tip("war_exhaustion"))]));
            sb.Append($"Neden: {Esc(DemandText(w.Demand))}\n");
            LetterBlock Paper(PeaceTerms t, string sign) => new(t.IsWhite ? "Taraflar savaştan önceki duruma döner."
                : string.Join("\n", t.Articles.Select((x, i) => $"{i + 1}. {Cap(ArticleText(w, x, country))}.")), sign);
            if (w.Mediation is { } m)
            {
                string Said(int side) => $"{Esc(CountryName(side))} {(m.AnswerOf(w, side) == true ? "kabul etti" : "henüz yanıt vermedi")}";
                sb.Add(Paper(m.Terms, $"Arabulucu: {(m.By == country ? "biz" : CountryName(m.By))}"));
                sb.Append($"{Said(w.Attacker)} · {Said(w.Defender)}\n");
                continue;
            }
            if (Mediations.Check(World, w, country, World.Day) is { } why)
            {
                sb.Append($"[color=#{faint}]Aracı olamayız: {Esc(MediationReject(why))}.[/color]\n");
                continue;
            }
            var draft = Draft(w);
            WorthBlock Worth(int side)
            {
                double value = Peace.ValueFor(World, w, draft, side), least = WarMind.Reservation(World, w, side, country, country), spare = value - least;
                string guess = spare >= 0.05 ? "Kabul etmesini bekliyoruz." : spare >= -0.05 ? "Kararsız kalır." : $"Reddeder, {(int)Math.Round(-spare * 100)} puan daha ister.";
                return new(value, $"{CountryName(side)} için değeri {Points(value)}", Tip("peace_value"), least, $"en az {Points(least)}", Tip("peace_floor"), guess, Level(spare, -0.05, 0.05), Least: true);
            }
            var buttons = new List<Btn>
            {
                WarBtn($"wr:msend:{w.Id}", "Taraflara sun", Peace.Check(World, w, w.Attacker, draft), main: true),
                WarMind.MediationTerms(World, w, country) is null ? new Btn("Bakanlığın önerisi", null, "ortak zemin yok") : WarBtn($"wr:tadvise:{w.Id}", "Bakanlığın önerisi", null),
            };
            if (!draft.IsWhite) buttons.Add(WarBtn($"wr:tclear:{w.Id}", "Masayı boşalt", null));
            sb.Add(Paper(draft, "Önereceğimiz şartlar"));
            Sheet left = new(), right = new();
            left.Add(Worth(w.Attacker));
            right.Add(Worth(w.Defender));
            sb.Add(new SplitBlock(left, right, HalfText, HalfText));
            sb.Buttons(buttons);
            Sheet from = new(), to = new();
            DescribeArticles(from, w, draft, w.Attacker, $"{a} verir");
            DescribeArticles(to, w, draft, w.Defender, $"{d} verir");
            sb.Add(new SplitBlock(from, to, HalfText, HalfText));
        }
    }

    /// <summary>A mediator's terms, in the peace table of a side: what they are worth, who has answered, yes or no.</summary>
    private void DescribeMediator(Sheet sb, War w, int country)
    {
        if (w.Mediation is not { } m) return;
        int enemy = w.Enemy(country);
        bool said = m.AnswerOf(w, country) == true;
        sb.Add(new Card($"Arabulucu: {CountryName(m.By)}")
        {
            Icon = "relations", Tip = Tip("mediation"), Right = $"{Wars.Settings(World)!.OfferDays - (World.Day - m.Day)} gün",
            Body = $"{Esc(Cap(TermsText(w, m.Terms, country)))}\n{T("peace_value", "Bize değeri")}\u00A0{Points(Peace.ValueFor(World, w, m.Terms, country))}\n"
                + $"{Esc(CountryName(enemy))} {(m.AnswerOf(w, enemy) == true ? "kabul etti" : "henüz yanıt vermedi")}.{(said ? " Biz kabul ettik." : "")}",
            Buttons = said ? [] : [WarBtn($"wr:manswer:{w.Id}:1", "Kabul et", Peace.Check(World, w, country, m.Terms), main: true), WarBtn($"wr:manswer:{w.Id}:0", "Reddet", null)],
        });
    }
}
