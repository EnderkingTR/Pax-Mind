using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using PaxMind.Core.Ai;
using PaxMind.Core.Diplomacy;

namespace PaxMind;

/// <summary>
/// Diplomacy at a click (TASARIM.md §12.3): when the player selects another country, the right
/// panel shows how the two governments see each other and a button for each step. A step the
/// rules refuse is greyed out and says why; an offer says how likely it is to be accepted.
/// </summary>
public partial class Main
{
    private VBoxContainer _dipBox = null!;
    private RichTextLabel _dipInfo = null!;
    private HFlowContainer _dipRow = null!;
    private string _dipSignature = "";

    private VBoxContainer BuildDiplomacyBox()
    {
        _dipBox = new VBoxContainer { Visible = false };
        _dipBox.AddThemeConstantOverride("separation", 6);
        _dipInfo = InfoLabel();
        _dipInfo.CustomMinimumSize = new Vector2(400, 0);
        _dipInfo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _dipBox.AddChild(_dipInfo);
        _dipRow = new HFlowContainer();
        _dipRow.AddThemeConstantOverride("h_separation", 6);
        _dipRow.AddThemeConstantOverride("v_separation", 6);
        _dipBox.AddChild(_dipRow);
        _dipBox.AddChild(new HSeparator());
        return _dipBox;
    }

    private sealed record DipButton(string Text, string Hint, string? Meta, string? Refused, Action? Open = null);

    /// <summary>The selected country's relation with the player's, and the steps toward it.</summary>
    private void ShowDiplomacyBox(int t)
    {
        int me = _player;
        _dipBox.Visible = me >= 0 && t >= 0 && t != me && Dip.IsActor(me) && Dip.IsActor(t);
        if (!_dipBox.Visible) return;
        string faint = InkFaint.ToHtml(false);
        double theirs = Dip.Opinion(t, me), mine = Dip.Opinion(me, t);
        var sb = new StringBuilder();
        sb.Append($"{T("diplomacy", "Diplomasi")}: bize {T("foreign_opinion", OpinionWord(theirs))} {Signed(theirs)}");
        sb.Append($" · {T("diplomatic_trust", "güvenleri")} %{Percent(Dip.Trust(t, me))}");
        sb.Append($" [color=#{faint}]· bizim bakışımız {Signed(mine)}[/color]");
        string ties = string.Join(", ", new[]
        {
            Dip.TreatyBetween(TreatyKind.Trade, me, t) is not null ? "ticaret anlaşması" : null,
            Dip.TreatyBetween(TreatyKind.Security, me, t) is not null ? "güvenlik anlaşması" : null,
            Dip.Aid(me, t) > 0 ? $"verdiğimiz yardım {Billions(Dip.Aid(me, t))}" : null,
            Dip.Aid(t, me) > 0 ? $"aldığımız yardım {Billions(Dip.Aid(t, me))}" : null,
            Dip.Sanctions(me, t) ? "yaptırımımız var" : null,
            Dip.Sanctions(t, me) ? "bize yaptırım uyguluyor" : null,
            World.Wars.Of(me).Any(w => w.Opposed(me, t)) ? "savaştayız" : null,
        }.Where(s => s is not null));
        if (ties.Length > 0) sb.Append($"\n[color=#{faint}]{ties}[/color]");
        _dipInfo.Text = sb.ToString();

        var buttons = new List<DipButton>();
        foreach (var p in Dip.ProposalsTo(me).Where(p => p.From == t))
        {
            string kind = p.Kind == TreatyKind.Trade ? "ticaret" : "güvenlik";
            buttons.Add(Step($"{Cap(kind)} teklifini kabul et", $"{CountryName(t)} bir {kind} anlaşması öneriyor.", new Move(MoveKind.Accept, t, Id: p.Id)));
            buttons.Add(Step("Reddet", $"{Cap(kind)} anlaşması teklifini geri çevirir.", new Move(MoveKind.Decline, t, Id: p.Id)));
        }
        buttons.Add(Step("Destek bildir", "Hükümete dayanışma bildirir; ilişkiyi iyileştirir. Yılda bir yapılabilir.", new Move(MoveKind.Support, t)));
        buttons.Add(Step("Kına", "Hükümeti açıkça eleştirir; ilişki kötüleşir, kendi halkın bunu nasıl karşıladığına göre onay değişir.", new Move(MoveKind.Condemn, t)));
        buttons.Add(Step("Büyükelçiyi çağır", "Kınamadan sert bir protesto; ilişki daha çok kötüleşir.", new Move(MoveKind.Recall, t)));
        foreach (var kind in new[] { TreatyKind.Trade, TreatyKind.Security })
        {
            string name = kind == TreatyKind.Trade ? "Ticaret" : "Güvenlik";
            string what = kind == TreatyKind.Trade ? "Ticaret iki ekonomiyi de büyütür." : "Güvenlik anlaşması: savaşta yardıma çağrılır, krizde güvence verilir.";
            if (Dip.TreatyBetween(kind, me, t) is { } treaty)
                buttons.Add(Step($"{name} anlaşmasından çekil", "Anlaşma biter; ilişki ve güven zarar görür.", new Move(MoveKind.Leave, t, Id: treaty.Id)));
            else
            {
                double chance = LeaderBrain.AcceptChance(World, me, t, kind);
                string word = chance >= 0.7 ? "yüksek" : chance >= 0.4 ? "orta" : "düşük";
                string why = Dip.Trust(t, me) <= (Dip.Definition.IsPower(t) ? PowerBrain.AcceptTrust : LeaderBrain.AcceptTrust)
                    ? "bize yeterince güvenmiyorlar" : $"bize bakışları {Signed(theirs)}";
                buttons.Add(Step($"{name} anlaşması öner ({word})",
                    $"{what} Karşı taraf bir ay içinde yanıt verir.\nKabul ihtimali {word}: {why}.", new Move(kind == TreatyKind.Trade ? MoveKind.ProposeTrade : MoveKind.ProposeSecurity, t)));
            }
        }
        double now = Dip.Aid(me, t), step = Math.Max(0.05, Math.Round(0.0005 * Dip.Gdp(me), 1));
        buttons.Add(Step($"Yardım gönder (+{Billions(step)})", "Yıllık yardımı artırır: karşı tarafın bize bakışı iyileşir, bütçemize yük olur.", new Move(MoveKind.Aid, t, Math.Round(now + step, 2))));
        if (now > 0) buttons.Add(Step("Yardımı kes", "Yıllık yardım biter; bütçe rahatlar, ilişki kötüleşir.", new Move(MoveKind.Aid, t, 0)));
        buttons.Add(Dip.Sanctions(me, t)
            ? Step("Yaptırımı kaldır", "Ticaret yeniden açılır; ilişki iyileşir.", new Move(MoveKind.LiftSanction, t))
            : Step("Yaptırım uygula", "Ticareti keser: iki ekonomi de zarar görür, onlarınki daha çok. İlişki kötüleşir.", new Move(MoveKind.Sanction, t)));
        buttons.Add(new DipButton("Talepler, savaş ve gizli operasyonlar…",
            "Toprak, politika ya da anlaşma talebi: kriz, savaş ya da askerî operasyon. Savaş ülkenin anayasal yolundan geçer; meclis oylaması gerekebilir. Propaganda operasyonları da burada.",
            null, null, () => OpenDiplomacyWith(t)));

        // rebuild only when something changed, so a button under the mouse keeps its tooltip
        string signature = t + "|" + string.Join("|", buttons.Select(b => b.Text + b.Refused + b.Hint));
        if (signature == _dipSignature) return;
        _dipSignature = signature;
        foreach (var child in _dipRow.GetChildren()) child.QueueFree();
        foreach (var b in buttons)
        {
            var button = SmallButton(b.Refused is null ? b.Text : $"{b.Text} — {b.Refused}", b.Refused is null);
            button.TooltipText = b.Hint;
            if (b.Open is { } open) button.Pressed += open;
            else if (b.Meta is { } meta)
                button.Pressed += () =>
                {
                    ForeignClick(meta);
                    ShowSelection();
                };
            _dipRow.AddChild(button);
        }
    }

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpper(s[0], new System.Globalization.CultureInfo("tr-TR")) + s[1..];

    /// <summary>A step as a button: its cost in the hint; refused with the rule's reason, or queued.</summary>
    private DipButton Step(string text, string hint, Move move)
    {
        string meta = MoveMeta(move);
        if (_pendingPolicies.Contains(meta)) return new DipButton(text, hint, null, "sırada");
        var plan = Foreign.Plan(World, _player, move, World.Day);
        if (plan.Rejected is { } why) return new DipButton(text, hint, null, RejectText(why));
        if (plan.Cost >= 0.05) hint += $"\nBütçeye yük: GSYİH'nin %{Dec(plan.Cost)}'i.";
        return new DipButton(text, hint, meta, null);
    }

    /// <summary>The main panel's diplomacy view, about this country.</summary>
    private void OpenDiplomacyWith(int t)
    {
        _dipTarget = t;
        _area = "diplomasi";
        _policyScroll.ScrollVertical = 0;
        SetPanel("policies", true);
    }

    private Button SmallButton(string text, bool enabled)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, Disabled = !enabled };
        var normal = new StyleBoxFlat
        {
            BgColor = Colors.Transparent, BorderColor = enabled ? Ink : new Color(InkFaint, 0.5f),
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 3, ContentMarginBottom = 3,
        };
        normal.SetBorderWidthAll(1);
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = new Color(Ink, 0.1f);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("disabled", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeStyleboxOverride("hover_pressed", hover);
        b.AddThemeColorOverride("font_color", Ink);
        b.AddThemeColorOverride("font_hover_color", Ink);
        b.AddThemeColorOverride("font_pressed_color", Ink);
        b.AddThemeColorOverride("font_disabled_color", InkFaint);
        b.AddThemeFontSizeOverride("font_size", 15);
        return b;
    }
}
