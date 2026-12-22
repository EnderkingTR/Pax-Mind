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
            string ahead = Math.Abs(score) < 0.1 ? "Denge var." : $"{(score > 0 ? a : d)} önde ({Points(Math.Abs(score))}).";
            sb.Head($"{a} — {d}", Tip("mediation"), $"{World.Day - w.Start} gündür");
            sb.Append($"Neden: {Esc(DemandText(w.Demand))}\n{Esc(ahead)}\n");
            if (w.Mediation is { } m)
            {
                string Said(int side) => $"{Esc(CountryName(side))} {(m.AnswerOf(w, side) == true ? "kabul etti" : "henüz yanıt vermedi")}";
                sb.Append($"{T("mediation", "Arabulucu")}: {(m.By == country ? "biz" : Esc(CountryName(m.By)))}, {Esc(TermsText(w, m.Terms, country))}\n{Said(w.Attacker)} · {Said(w.Defender)}\n");
                continue;
            }
            if (Mediations.Check(World, w, country, World.Day) is { } why)
            {
                sb.Append($"[color=#{faint}]Aracı olamayız: {Esc(MediationReject(why))}.[/color]\n");
                continue;
            }
            var draft = Draft(w);
            var guesses = new[] { w.Attacker, w.Defender }.Select(side =>
            {
                double spare = Peace.ValueFor(World, w, draft, side) - WarMind.Reservation(World, w, side, country, country);
                string guess = spare >= 0.05 ? "kabul etmesini bekliyoruz" : spare >= -0.05 ? "kararsız kalır" : $"reddeder, {Points(-spare)} daha ister";
                return new Effect($"{CountryName(side)}: {guess}", Points(Peace.ValueFor(World, w, draft, side)), Level(spare, -0.05, 0.05));
            }).ToList();
            var buttons = new List<Btn>
            {
                WarBtn($"wr:msend:{w.Id}", "Taraflara sun", Peace.Check(World, w, w.Attacker, draft), main: true),
                WarMind.MediationTerms(World, w, country) is null ? new Btn("Bakanlığın önerisi", null, "ortak zemin yok") : WarBtn($"wr:tadvise:{w.Id}", "Bakanlığın önerisi", null),
            };
            if (!draft.IsWhite) buttons.Add(WarBtn($"wr:tclear:{w.Id}", "Masayı boşalt", null));
            sb.Add(new Card("Önereceğimiz şartlar") { Icon = "peace", Tip = Tip("peace_value"), Body = Esc(Cap(TermsText(w, draft, country))), Effects = guesses, Buttons = buttons });
            DescribeArticles(sb, w, draft, w.Attacker, $"{a} verir");
            DescribeArticles(sb, w, draft, w.Defender, $"{d} verir");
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
