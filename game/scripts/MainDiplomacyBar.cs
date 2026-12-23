using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PaxMind.Core.Ai;
using PaxMind.Core.Diplomacy;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// Diplomacy at a click (TASARIM.md §12.3): when the player selects another country, the right
/// panel shows how the two governments see each other and a button for each step. A step the
/// rules refuse is greyed out and says why; an offer says how likely it is to be accepted.
/// </summary>
public partial class Main
{
    /// <summary>
    /// Everything the player's government can do toward another: where the two stand, then each step
    /// as a button. A step the rules refuse is greyed out and says why.
    /// </summary>
    private void DescribeDealings(Sheet sb, int me, int t)
    {
        double theirs = Dip.Opinion(t, me), mine = Dip.Opinion(me, t), both = (theirs + mine) / 2;
        Party Side(int c, int other, double view) => new(MarkFor(c), CountryName(c),
            World.Politics.Has(c) ? _politics.For(c)!.TitleTr : "", World.Politics.Has(c) ? World.Politics.LeaderOf(c)!.Name : "", view, Signed(view),
            [.. Dip.Reasons(c, other, RelationStat.Opinion).Where(r => Math.Abs(r.Effect) >= 0.03).Take(4).Select(r => new Effect(r.LabelTr, Signed(r.Effect), Math.Sign(r.Effect)))]);
        string ties = string.Join(", ", new[]
        {
            Dip.TreatyBetween(TreatyKind.Trade, me, t) is not null ? "ticaret anlaşması" : null,
            Dip.TreatyBetween(TreatyKind.Security, me, t) is not null ? "güvenlik anlaşması" : null,
            Dip.Aid(me, t) > 0 ? $"verdiğimiz yardım {Billions(Dip.Aid(me, t))}" : null,
            Dip.Aid(t, me) > 0 ? $"aldığımız yardım {Billions(Dip.Aid(t, me))}" : null,
            Dip.Sanctions(me, t) ? "yaptırımımız var" : null,
            Dip.Sanctions(t, me) ? "bize yaptırım uyguluyor" : null,
            World.Wars.Of(me).Any(w => w.Opposed(me, t)) ? "savaştayız" : null,
        }.Where(x => x is not null));
        bool war = World.Wars.Of(me).Any(w => w.Opposed(me, t));
        sb.Add(new FacingBlock(Side(me, t, mine), Side(t, me, theirs), war ? "Savaş" : Cap(OpinionWord(both)), war ? -1 : Level(both, -0.25, 0.25),
            $"{(ties.Length > 0 ? Cap(ties) : "Aramızda anlaşma yok")} · bize güvenleri %{Percent(Dip.Trust(t, me))}", Tip("foreign_opinion")));

        foreach (var p in Dip.ProposalsTo(me).Where(p => p.From == t)) sb.Add(OfferCard(p));

        sb.Head("Açıklama", Tip("statement"));
        sb.Steps(new(Step("Destek bildir", "Hükümete dayanışma bildirir; ilişkiyi iyileştirir. Yılda bir yapılabilir.", new Move(MoveKind.Support, t)), "ilişki iyileşir", 1),
            new(Step("Kına", "Hükümeti açıkça eleştirir; ilişki kötüleşir, kendi halkın bunu nasıl karşıladığına göre onay değişir.", new Move(MoveKind.Condemn, t)), "ilişki kötüleşir", -1),
            new(Step("Büyükelçiyi çağır", "Kınamadan sert bir protesto; ilişki daha çok kötüleşir.", new Move(MoveKind.Recall, t)), "ilişki çok kötüleşir", -1));

        sb.Head("Anlaşmalar", Tip("treaty_offer"));
        var treaties = new List<StepRow>();
        foreach (var kind in new[] { TreatyKind.Trade, TreatyKind.Security })
        {
            string name = kind == TreatyKind.Trade ? "Ticaret" : "Güvenlik";
            string what = kind == TreatyKind.Trade ? "Ticaret iki ekonomiyi de büyütür." : "Güvenlik anlaşması: savaşta yardıma çağrılır, krizde güvence verilir.";
            if (Dip.TreatyBetween(kind, me, t) is { } treaty)
                treaties.Add(new(Step($"{name} anlaşmasından çekil", $"Anlaşma biter; ilişki ve güven zarar görür. Süresi {FormatDate(Def.StartDate.AddDays(Dip.TermEnd(treaty, World.Day)))} tarihinde dolar; iki hükümet birbirine o gün hâlâ olumlu bakıyorsa on yıl daha sürer.", new Move(MoveKind.Leave, t, Id: treaty.Id)), "ilişki ve güven düşer", -1));
            else
            {
                double chance = LeaderBrain.AcceptChance(World, me, t, kind);
                string word = chance >= 0.7 ? "yüksek" : chance >= 0.4 ? "orta" : "düşük";
                string because = Dip.Trust(t, me) <= (Dip.Definition.IsBloc(t) ? PowerBrain.AcceptTrust : LeaderBrain.AcceptTrust)
                    ? "bize yeterince güvenmiyorlar" : $"bize bakışları {Signed(theirs)}";
                treaties.Add(new(Step($"{name} anlaşması öner", $"{what} Karşı taraf bir ay içinde yanıt verir.\nKabul ihtimali {word}: {because}.",
                    new Move(kind == TreatyKind.Trade ? MoveKind.ProposeTrade : MoveKind.ProposeSecurity, t)), $"kabul ihtimali {word}", Level(chance, 0.4, 0.7)));
            }
        }
        sb.Steps(treaties);

        sb.Head("Yardım ve yaptırım", Tip("sanctions"));
        double now = Dip.Aid(me, t), step = Math.Max(0.05, Math.Round(0.0005 * Dip.Gdp(me), 1));
        var money = new List<StepRow> { new(Step(now > 0 ? "Yardımı artır" : "Yardım gönder", "Yıllık yardımı artırır: karşı tarafın bize bakışı iyileşir, bütçemize yük olur.", new Move(MoveKind.Aid, t, Math.Round(now + step, 2))), $"yılda +{Billions(step)}") };
        if (now > 0) money.Add(new(Step("Yardımı kes", "Yıllık yardım biter; bütçe rahatlar, ilişki kötüleşir.", new Move(MoveKind.Aid, t, 0)), $"yılda −{Billions(now)}, ilişki kötüleşir", -1));
        money.Add(Dip.Sanctions(me, t)
            ? new(Step("Yaptırımı kaldır", "Ticaret yeniden açılır; ilişki iyileşir.", new Move(MoveKind.LiftSanction, t)), "ilişki iyileşir", 1)
            : new(Step("Yaptırım uygula", "Ticareti keser: iki ekonomi de zarar görür, onlarınki daha çok. İlişki kötüleşir.", new Move(MoveKind.Sanction, t)), "iki ekonomi de zarar görür", -1));
        sb.Steps(money);

        DescribeDemands(sb, me, t);
        DescribeOperations(sb, me, t);
    }

    /// <summary>A treaty offered to the player, with its answers.</summary>
    private Card OfferCard(Proposal p)
    {
        string kind = p.Kind == TreatyKind.Trade ? "Ticaret" : "Güvenlik";
        return new Card($"{CountryName(p.From)}: {kind.ToLowerInvariant()} anlaşması")
        {
            Icon = "treaty", Small = true, Tip = Tip("treaty_offer"), Right = $"{DiplomacyTable.ProposalDays - (World.Day - p.Day)} gün",
            Buttons = [Step("Kabul et", $"{CountryName(p.From)} bir anlaşma öneriyor.", new Move(MoveKind.Accept, p.From, Id: p.Id)) with { Main = true },
                Step("Reddet", "Teklifi geri çevirir.", new Move(MoveKind.Decline, p.From, Id: p.Id))],
        };
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0], new System.Globalization.CultureInfo("tr-TR")) + s[1..];

    /// <summary>A step as a button: its cost in the hint; refused with the rule's reason, or queued.</summary>
    private Btn Step(string text, string hint, Move move)
    {
        string meta = MoveMeta(move);
        var plan = Foreign.Plan(World, _player, move, World.Day);
        if (plan.Cost >= 0.05) hint += $"\nBütçeye yük: GSYH'nin %{Dec(plan.Cost)}'i.";
        return Do(meta, text, plan.Rejected is { } why ? RejectText(why) : null, hint: hint);
    }

    private static Button SmallButton(string text, bool enabled)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, Disabled = !enabled };
        Chrome.Push(b, dead: !enabled);
        b.AddThemeFontSizeOverride("font_size", 15);
        return b;
    }
}
