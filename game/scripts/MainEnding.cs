using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Military;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// The end of a game (TASARIM.md §5, §12.22). In the leader mode it comes with a lost election, a coup, a
/// revolution or the leader's death; in either mode when the country has no land left. The special edition tells the news, then a
/// window sets the end of the time in power beside its start. The world itself goes on, so a fallen
/// ruler's player may stay as the state.
/// </summary>
public partial class Main
{
    /// <summary>The country in numbers, on one day.</summary>
    private sealed record Standing(double Approval, double Growth, double Inflation, double Unemployment, double Debt, double Army, int Provinces);

    private sealed record KeptEffect(string Label, double Effect);

    /// <summary>The time in power: how it began, and how it stood last week, before anything happened.</summary>
    private sealed record Reign(int From, string Leader, Standing Start, Standing Last, List<KeptEffect> Against);

    /// <summary>How it ended: a kind of event, or no event when the country is gone or the term over.</summary>
    /// <param name="Term">Nobody fell: the term is over, and history judges it (§5.3).</param>
    private sealed record Ending(int Day, EventKind? Kind, string Subject, bool Term = false);

    private Reign? _reign;
    private Ending? _ending;
    private long _reignEvents;
    private bool _endingUnseen;
    private Control _endScreen = null!;
    private PanelContainer _endPanel = null!;
    private Label _endTitle = null!;
    private SheetView _end = null!;
    private HBoxContainer _endButtons = null!;

    private void BuildEnding(CanvasLayer layer)
    {
        _endScreen = new ColorRect { Color = new Color(0.03f, 0.04f, 0.04f, 0.55f), AnchorRight = 1, AnchorBottom = 1, Visible = false };
        layer.AddChild(_endScreen);
        var window = BuildWindow(layer, null, 26);
        _endPanel = window.Panel;
        _endPanel.Reparent(_endScreen);
        _endTitle = window.Title;
        _endPanel.AnchorLeft = _endPanel.AnchorRight = 0.5f;
        _endPanel.AnchorTop = _endPanel.AnchorBottom = 0.46f;
        _endPanel.GrowHorizontal = _endPanel.GrowVertical = Control.GrowDirection.Both;
        window.Body.AddThemeConstantOverride("separation", 14);
        _end = NewSheet(620, _ => { });
        _end.CustomMinimumSize = new Vector2(620, 0);
        window.Body.AddChild(_end);
        _endButtons = new HBoxContainer();
        _endButtons.AddThemeConstantOverride("separation", 8);
        window.Body.AddChild(_endButtons);
        _clock.DayPassed += WatchReign; // after the paper's, so its special edition is printed by then
    }

    private Standing Stand(int c)
    {
        var e = World.Economy.Of(c);
        return new Standing(World.Society.MeanApproval(c), e.Growth, e.Inflation, e.Unemployment, e.Debt,
            World.Army is { } a && a.Has(c) ? Armies.Power(a, c) / Math.Max(1e-9, a.StartPower(c)) : 0, Land(c));
    }

    private int Land(int c) => Enumerable.Range(1, Def.ProvinceCount).Count(p => World.Provinces.Owner(p) == c);

    private List<KeptEffect> AgainstUs(int c)
        => [.. PublicOpinion.Reasons(World, c, Stat.Approval, CellSelector.All).Where(r => r.Effect <= -0.005).OrderBy(r => r.Effect).Take(4).Select(r => new KeptEffect(r.LabelTr, r.Effect))];

    private void BeginReign()
    {
        var now = Stand(_player);
        _reign = new Reign(World.Day, World.Politics.LeaderOf(_player)!.Name, now, now, AgainstUs(_player));
        _reignEvents = World.Events.Total;
    }

    /// <summary>Every day: whether the player's time is over; every week: how the country stands.</summary>
    private void WatchReign()
    {
        if (_player < 0 || _ending is not null || _reign is null) return;
        bool over = TermOver();
        int fresh = (int)Math.Min(World.Events.Total - _reignEvents, EventLog.Capacity);
        _reignEvents = World.Events.Total;
        var fall = _mode == PlayMode.Leader
            ? World.Events.Recent(fresh).FirstOrDefault(e => e.Country == _player && e.Kind is EventKind.GovernmentChanged or EventKind.Coup or EventKind.Revolution or EventKind.LeaderDied or EventKind.LeaderRetired)
            : null;
        if (Land(_player) == 0) _ending = new Ending(World.Day, null, "");
        else if (fall is not null) _ending = new Ending(fall.Day, fall.Kind, fall.Subject);
        if (_ending is not null) Fall();
        else if (over) JudgeTerm();
        else if (World.Day % 7 == 0) _reign = _reign with { Last = Stand(_player), Against = AgainstUs(_player) };
    }

    private void Fall()
    {
        _clock.Locked = true;
        _endingUnseen = true;
        CallDeferred(MethodName.TellEnding); // once the panels have caught up with the day
    }

    /// <summary>For looking at the endings (--fall): only the window, the world has not changed.</summary>
    private void EndNow(EventKind? kind, string subject)
    {
        _ending = new Ending(World.Day, kind, subject);
        Fall();
    }

    /// <summary>First the special edition, then, when it is put down, the account.</summary>
    private void TellEnding()
    {
        if (!_endingUnseen || MenuOpen) return;
        _endingUnseen = false;
        CloseDialog();
        if (_ending!.Kind is not null && _issues.Count > 0) OpenPaper();
        else ShowEnding();
    }

    private void ShowEnding()
    {
        if (MenuOpen || _ending is not { } end || _reign is not { } r) return;
        int c = _player;
        var (from, to) = (Def.StartDate.AddDays(r.From), Def.StartDate.AddDays(end.Day));
        var last = World.Politics.LastElection(c);
        string next = World.Politics.LeaderOf(c) is { } l ? $"{_politics.For(c)!.TitleTr} {l.Name}" : "";
        string faint = InkFaint.ToHtml(false);
        var goals = _charter is { Judged: false } ? GoalsNow(_charter) : [];
        _endTitle.Text = Look.Now.Title(end.Term ? _charter!.Years > 0 ? $"{_charter.Years} yıl doldu" : "Tarihin değerlendirmesi" : end.Kind is null ? "Devlet ortadan kalktı" : "İktidar sona erdi");
        var sb = new Sheet();
        if (!end.Term) sb.Append(end.Kind switch
        {
            EventKind.GovernmentChanged when last is not null && last.GovernmentBefore >= 0
                => $"{FormatDate(to)}. Seçimi {Esc(BlocName(c, end.Subject))} kazandı: yüzde {Percent(last.Announced[last.Winner])}. İktidar yüzde {Percent(last.Announced[last.GovernmentBefore])} aldı.",
            EventKind.GovernmentChanged => $"{FormatDate(to)}. Seçimi {Esc(BlocName(c, end.Subject))} kazandı.",
            EventKind.Coup => $"{FormatDate(to)}. Darbe: {EliteWho(end.Subject)} yönetime el koydu.",
            EventKind.LeaderDied => $"{FormatDate(to)}. {Esc(end.Subject)} görevi başında öldü.",
            EventKind.LeaderRetired => $"{FormatDate(to)}. Seçimi iktidar kazandı, ama parti başka bir liderle sürdürmeye karar verdi.",
            EventKind.Revolution => $"{FormatDate(to)}. Devrim: kitlesel gösteriler iktidarı düşürdü.",
            _ => $"{FormatDate(to)}. {Esc(CountryName(c))} son ilini de yitirdi.",
        } + (end.Kind is null ? "" : $" Yeni lider: {Esc(next)}."));
        sb.Append($"\n[color=#{faint}]{Esc(_mode == PlayMode.Leader ? r.Leader : CountryName(c))} · {FormatDate(from)} – {FormatDate(to)}, {Span(from, to)}[/color]");

        if (goals.Count > 0)
        {
            string title = VerdictTitle(goals, end);
            sb.Add(new LetterBlock($"{char.ToUpper(title[0], new CultureInfo("tr-TR"))}{title[1..]}. {Verdict(_charter!, goals, end)}", "Tarihin değerlendirmesi"));
            AppendGoals(sb, goals);
        }

        sb.Head("Bilanço");
        Figure Then(string icon, string label, string tip, double was, double now, Func<double, string> text, double sense, double least)
            => new(icon, label, text(now), Tip(tip), $"başta {text(was)}", Math.Abs(now - was) < least ? 0 : Math.Sign((now - was) * sense));
        string Pct(double v) => $"%{Percent(v)}";
        string Rate(double v) => $"%{Dec(v)}";
        sb.Stats(3,
            Then("approval", "Onay", "approval", r.Start.Approval, r.Last.Approval, Pct, 1, 0.01),
            Then("growth", "Büyüme", "growth", r.Start.Growth, r.Last.Growth, Rate, 1, 0.1),
            Then("inflation", "Enflasyon", "inflation", r.Start.Inflation, r.Last.Inflation, Rate, -1, 0.1),
            Then("work", "İşsizlik", "unemployment", r.Start.Unemployment, r.Last.Unemployment, Rate, -1, 0.1),
            Then("debt", "Borç", "debt", r.Start.Debt, r.Last.Debt, Rate, -1, 0.5),
            Then("army_power", "Ordu gücü", "army_power", r.Start.Army, r.Last.Army, Pct, 1, 0.02));
        int land = Land(c) - r.Start.Provinces;
        if (land != 0 && (end.Kind is not null || end.Term)) sb.Append(land > 0 ? $"Topraklara katılan il: {land}." : $"Yitirilen il: {-land}.");
        if (end.Kind is not null && r.Against.Count > 0)
        {
            sb.Head("Onayı düşürenler", Tip("reasons"), "son hafta, puan");
            sb.Effects(r.Against.Select(x => new Effect(x.Label, Points(x.Effect), -1)));
        }
        _end.Show(sb);

        foreach (var child in _endButtons.GetChildren()) child.QueueFree();
        _endButtons.AddChild(ActionButton("Ana menü", () => Leave()));
        void Other(string text, Action press, string hint)
        {
            var b = SmallButton(text, true);
            b.TooltipText = hint;
            b.Pressed += press;
            _endButtons.AddChild(b);
        }
        if (end.Term) Other("Oyunu sürdür", GoOnAfterTerm, "Aynı oyun, dönem sınırı olmadan sürer.");
        Other("Kayıt aç", OpenSaves, "Daha önceki bir güne dönersin.");
        if (end.Kind is not null)
        {
            Other("Gazeteyi oku", () =>
            {
                _endScreen.Visible = false;
                OpenPaper();
            }, "");
            Other("Devlet olarak sürdür", GoOnAsState, "Yeni hükümetle aynı ülkeyi yönetirsin; iktidar değişse de oyun sürer.");
        }
        _endScreen.Visible = true;
        _endPanel.ResetSize();
    }

    private void GoOnAsState()
    {
        _mode = PlayMode.State;
        _ending = null;
        _endScreen.Visible = false;
        _clock.Locked = false;
        BeginReign();
        UpdateAgenda();
        ShowSelection();
    }

    /// <summary>"2 yıl 3 ay", "5 ay", "12 gün".</summary>
    private static string Span(DateOnly from, DateOnly to)
    {
        int months = (to.Year - from.Year) * 12 + to.Month - from.Month - (to.Day < from.Day ? 1 : 0);
        if (months < 1) return $"{to.DayNumber - from.DayNumber} gün";
        string years = months >= 12 ? $"{months / 12} yıl" : "", rest = months % 12 > 0 ? $"{months % 12} ay" : "";
        return $"{years} {rest}".Trim();
    }
}
