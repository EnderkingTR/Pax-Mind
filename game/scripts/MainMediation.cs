using System;
using System.Linq;
using System.Text;
using PaxMind.Core.Ai;
using PaxMind.Core.Conflict;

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
    private void DescribeMediation(StringBuilder sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        sb.Append($"[color=#{faint}]İki taraf da kabul ederse barış imzalanır. Aracılık eden ülkeye ikisi de daha çok güvenir.[/color]\n\n");
        foreach (var w in Wr.All.Where(w => !w.Involves(country)))
        {
            string a = Esc(CountryName(w.Attacker)), d = Esc(CountryName(w.Defender));
            double score = Wars.Score(World, w, w.Attacker);
            string ahead = Math.Abs(score) < 0.1 ? "denge var" : $"{(score > 0 ? a : d)} önde ({Points(Math.Abs(score))})";
            sb.Append($"{a} — {d}, {World.Day - w.Start} gündür · {ahead}\n  [color=#{faint}]neden: {Esc(DemandText(w.Demand))}[/color]\n");
            if (w.Mediation is { } m)
            {
                string Said(int side) => $"{Esc(CountryName(side))} {(m.AnswerOf(w, side) == true ? "kabul etti" : "henüz yanıt vermedi")}";
                sb.Append($"  {T("mediation", "Arabulucu")}: {(m.By == country ? "biz" : Esc(CountryName(m.By)))}, {Esc(TermsText(w, m.Terms, country))}\n    {Said(w.Attacker)} · {Said(w.Defender)}\n\n");
                continue;
            }
            if (Mediations.Check(World, w, country, World.Day) is { } why)
            {
                sb.Append($"  {T("mediation", "Arabuluculuk")}: [color=#{faint}]{Esc(MediationReject(why))}[/color]\n\n");
                continue;
            }
            var draft = Draft(w);
            sb.Append($"  {T("mediation", "Önereceğimiz şartlar")}: {Esc(TermsText(w, draft, country))}\n");
            foreach (int side in new[] { w.Attacker, w.Defender })
            {
                double spare = Peace.ValueFor(World, w, draft, side) - WarMind.Reservation(World, w, side, country, country);
                string guess = spare >= 0.05 ? "kabul etmesini bekliyoruz" : spare >= -0.05 ? "kararsız kalır" : $"reddetmesini bekliyoruz, {Points(-spare)} daha ister";
                sb.Append($"    {Esc(CountryName(side))}: {T("peace_value", "değeri")}\u00A0{Points(Peace.ValueFor(World, w, draft, side))}, {guess}\n");
            }
            sb.Append("    ").Append(WarLink($"wr:msend:{w.Id}", "taraflara sun", Peace.Check(World, w, w.Attacker, draft))).Append(" · ")
              .Append(WarMind.MediationTerms(World, w, country) is null
                  ? $"[color=#{faint}]bakanlığın önerisi (şimdilik ortak zemin yok)[/color]" : WarLink($"wr:tadvise:{w.Id}", "bakanlığın önerisi", null));
            if (!draft.IsWhite) sb.Append(" · ").Append(WarLink($"wr:tclear:{w.Id}", "masayı boşalt", null));
            sb.Append('\n');
            DescribeArticles(sb, w, draft, w.Attacker, $"{CountryName(w.Attacker)} verir");
            DescribeArticles(sb, w, draft, w.Defender, $"{CountryName(w.Defender)} verir");
            sb.Append('\n');
        }
    }

    /// <summary>A mediator's terms, in the peace table of a side: what they are worth, who has answered, yes or no.</summary>
    private void DescribeMediator(StringBuilder sb, War w, int country)
    {
        if (w.Mediation is not { } m) return;
        string faint = InkFaint.ToHtml(false);
        sb.Append('\n');
        int enemy = w.Enemy(country), left = Wars.Settings(World)!.OfferDays - (World.Day - m.Day);
        sb.Append($"  {T("mediation", "Arabulucu")}: {Esc(CountryName(m.By))} [color=#{faint}]({left} gün)[/color]: {Esc(TermsText(w, m.Terms, country))}\n    ");
        sb.Append($"{T("peace_value", "bize değeri")}\u00A0{Points(Peace.ValueFor(World, w, m.Terms, country))} · {Esc(CountryName(enemy))} {(m.AnswerOf(w, enemy) == true ? "kabul etti" : "henüz yanıt vermedi")} · ");
        if (m.AnswerOf(w, country) == true) sb.Append("biz kabul ettik\n");
        else sb.Append(WarLink($"wr:manswer:{w.Id}:1", "kabul et", Peace.Check(World, w, country, m.Terms))).Append(" · ").Append(WarLink($"wr:manswer:{w.Id}:0", "reddet", null)).Append('\n');
    }
}
