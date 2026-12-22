using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using PaxMind.Core.Military;

namespace PaxMind;

/// <summary>
/// Screen layout (TASARIM.md §12.2): a bar across the top with the player's country at a glance and
/// the clock; a menu on the left that opens one panel for the player's own country; the selected
/// province and country on the right; the news under it.
/// </summary>
public partial class Main
{
    private const float TopY = 76; // panels start under the top bar
    private RichTextLabel _summary = null!;
    private PanelContainer _menuPanel = null!;
    private readonly Dictionary<string, Button> _menuButtons = [];
    private Label _viewTitle = null!;
    private HFlowContainer _viewRow = null!;
    private string _viewGroup = "";
    private readonly Dictionary<string, Button> _viewButtons = [];
    private Button _playButton = null!;

    /// <summary>The menu: each group opens the main panel on its first view; the views are tabs inside it.</summary>
    private static readonly (string Key, string Title, string Hint, string[] Views)[] MenuGroups =
    [
        ("devlet", "Devlet", "Meclis, eylemler, ulusa sesleniş, devlet yönetimi ve güvenlik (P)", ["meclis", "eylemler", "seslenis", "governance", "security"]),
        ("ekonomi", "Ekonomi", "Ekonominin durumu, inşaat, vergi, sosyal yardım ve çalışma hayatı", ["durum", "insaat", "economy", "taxes", "welfare", "labour"]),
        ("toplum", "Toplum", "Kamuoyu, eğitim, sağlık, din, medya, göç ve kimlik", ["kamuoyu", "education", "health", "religion", "media", "migration", "identity"]),
        ("diplomasi", "Diplomasi", "Ülkelerle ilişkiler ve krizler", ["diplomasi", "kriz", "arabulucu"]),
        ("ordu", "Ordu", "Ordu, birlikler, silah alımı ve savaşlar", ["ordu", "savas", "baris"]),
    ];

    private static readonly Dictionary<string, string> ViewNames = new()
    {
        ["meclis"] = "Meclis", ["eylemler"] = "Eylemler", ["seslenis"] = "Sesleniş", ["durum"] = "Genel durum", ["insaat"] = "İnşaat",
        ["kamuoyu"] = "Kamuoyu", ["diplomasi"] = "İlişkiler", ["kriz"] = "Krizler", ["arabulucu"] = "Arabuluculuk", ["ordu"] = "Ordu", ["savas"] = "Savaşlar", ["baris"] = "Barış masası",
    };

    private string ViewName(string key)
        => ViewNames.TryGetValue(key, out var name) ? name : _politics.Areas.FirstOrDefault(a => a.Key == key)?.NameTr ?? key;

    /// <summary>The views of a group the player's country has; a policy area the menu does not list goes under Toplum.</summary>
    private List<string> ViewsOf(string group, int country)
    {
        var views = MenuGroups.First(g => g.Key == group).Views.ToList();
        if (group == "toplum")
            views.AddRange(_politics.Areas.Select(a => a.Key).Where(k => !MenuGroups.Any(g => g.Views.Contains(k))));
        return views.Where(v => ViewAvailable(v, country)).ToList();
    }

    private bool ViewAvailable(string key, int c) => key switch
    {
        "meclis" or "eylemler" or "seslenis" => World.Politics.Has(c),
        "durum" => World.Economy.Has(c),
        "insaat" => World.Buildings is not null && World.Economy.Has(c) && World.Society.Has(c),
        "kamuoyu" => World.Society.Has(c),
        "diplomasi" => World.Diplomacy.IsActor(c),
        "kriz" => World.Crises.Definition.MaxAsChallenger > 0,
        "savas" => PaxMind.Core.Conflict.Wars.Settings(World) is not null,
        "arabulucu" => World.Diplomacy.IsActor(c) && World.Wars.All.Any(w => !w.Involves(c)),
        "baris" => World.Wars.Of(c).Any(w => w.IsMain(c)),
        "ordu" => World.Army is { } a && a.Has(c),
        _ => _politics.Areas.Any(a => a.Key == key),
    };

    private string GroupOf(string view)
        => MenuGroups.FirstOrDefault(g => g.Views.Contains(view)).Key ?? (_politics.Areas.Any(a => a.Key == view) ? "toplum" : "");

    /// <summary>The bar across the top: the player's country at a glance, then the clock.</summary>
    private HBoxContainer BuildTopBar(CanvasLayer layer)
    {
        var bar = new PanelContainer();
        bar.AddThemeStyleboxOverride("panel", PanelStyle());
        bar.AnchorRight = 1;
        bar.OffsetLeft = 16;
        bar.OffsetRight = -16;
        bar.OffsetTop = 16;
        layer.AddChild(bar);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        bar.AddChild(row);
        _summary = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.Off, MetaUnderlined = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
        };
        _summary.AddThemeColorOverride("default_color", Ink);
        _summary.MetaHoverStarted += meta => ShowTip(meta.AsString());
        _summary.MetaHoverEnded += _ => _tip.Visible = false;
        row.AddChild(_summary);
        row.AddChild(new VSeparator());
        return row;
    }

    /// <summary>The left menu and the main panel it opens.</summary>
    private void BuildMenu(CanvasLayer layer)
    {
        _menuPanel = new PanelContainer { Position = new Vector2(16, TopY), Visible = false };
        _menuPanel.AddThemeStyleboxOverride("panel", PanelStyle());
        layer.AddChild(_menuPanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 2);
        _menuPanel.AddChild(column);
        foreach (var (key, title, hint, _) in MenuGroups)
        {
            var b = new Button { Text = title, Flat = true, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left };
            b.CustomMinimumSize = new Vector2(110, 34);
            b.TooltipText = hint;
            string group = key;
            b.Pressed += () => OpenGroup(group);
            _menuButtons[key] = b;
            column.AddChild(b);
        }
    }

    /// <summary>The main panel's head: the group's name with a close button, and its views as tabs.</summary>
    private VBoxContainer BuildViewHead()
    {
        var head = new VBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        _viewTitle = new Label { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _viewTitle.AddThemeColorOverride("font_color", Ink);
        _viewTitle.AddThemeFontSizeOverride("font_size", 19);
        head.AddChild(WithClose(_viewTitle, "policies"));
        _viewRow = new HFlowContainer();
        _viewRow.AddThemeConstantOverride("h_separation", 2);
        _viewRow.AddThemeConstantOverride("v_separation", 2);
        head.AddChild(_viewRow);
        head.AddChild(new HSeparator());
        return head;
    }

    /// <summary>Opens a group on its first view; the open group's button closes the panel again.</summary>
    private void OpenGroup(string group)
    {
        if (_player < 0) return;
        if (IsOpen("policies") && GroupOf(_area) == group)
        {
            SetPanel("policies", false);
            return;
        }
        var views = ViewsOf(group, _player);
        if (views.Count == 0) return;
        _area = views[0];
        _policyScroll.ScrollVertical = 0;
        _tip.Visible = false;
        SetPanel("policies", true);
    }

    private void OpenView(string view)
    {
        _area = view;
        _policyScroll.ScrollVertical = 0;
        _tip.Visible = false;
        ShowPolicies();
    }

    /// <summary>Rebuilds the view tabs when the group changes, and marks the open one.</summary>
    private void ShowViewHead(string group, List<string> views)
    {
        if (group != _viewGroup || _viewButtons.Count != views.Count)
        {
            _viewGroup = group;
            foreach (var child in _viewRow.GetChildren()) child.QueueFree();
            _viewButtons.Clear();
            foreach (string v in views)
            {
                var b = new Button { Text = ViewName(v), Flat = true, FocusMode = Control.FocusModeEnum.None };
                string view = v;
                b.Pressed += () => OpenView(view);
                _viewButtons[v] = b;
                _viewRow.AddChild(b);
            }
        }
        _viewTitle.Text = MenuGroups.First(g => g.Key == group).Title;
        foreach (var (v, b) in _viewButtons) StyleTab(b, v == _area);
        _viewRow.Visible = views.Count > 1;
    }

    private void StyleMenu()
    {
        string open = IsOpen("policies") ? GroupOf(_area) : "";
        foreach (var (key, b) in _menuButtons)
        {
            bool on = key == open;
            var style = new StyleBoxFlat
            {
                BgColor = on ? new Color(Ink, 0.08f) : Colors.Transparent,
                BorderColor = Ink, ContentMarginLeft = 10, ContentMarginRight = 10,
            };
            style.BorderWidthLeft = on ? 3 : 0;
            var hover = (StyleBoxFlat)style.Duplicate();
            hover.BgColor = new Color(Ink, 0.08f);
            b.AddThemeStyleboxOverride("normal", style);
            b.AddThemeStyleboxOverride("pressed", style);
            b.AddThemeStyleboxOverride("hover", hover);
            b.AddThemeStyleboxOverride("hover_pressed", hover);
            b.AddThemeColorOverride("font_color", Ink);
            b.AddThemeColorOverride("font_hover_color", Ink);
            b.AddThemeColorOverride("font_pressed_color", Ink);
            b.AddThemeFontSizeOverride("font_size", 18);
            b.Visible = _player >= 0 && ViewsOf(key, _player).Count > 0;
        }
    }

    /// <summary>A tab: dark text and a line under it when open, faint otherwise.</summary>
    private static void StyleTab(Button b, bool open)
    {
        var line = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = Ink, ContentMarginLeft = 6, ContentMarginRight = 6 };
        line.BorderWidthBottom = open ? 2 : 0;
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" }) b.AddThemeStyleboxOverride(state, line);
        b.AddThemeColorOverride("font_color", open ? Ink : InkFaint);
        b.AddThemeColorOverride("font_hover_color", Ink);
        b.AddThemeColorOverride("font_pressed_color", Ink);
    }

    /// <summary>A framed button for the one thing to do next, such as choosing a country.</summary>
    private Button ActionButton(string text, System.Action onPressed)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        var normal = new StyleBoxFlat { BgColor = Ink, ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 6, ContentMarginBottom = 6 };
        var hover = (StyleBoxFlat)normal.Duplicate();
        hover.BgColor = Ink.Lightened(0.15f);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("pressed", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("hover_pressed", hover);
        foreach (string c in new[] { "font_color", "font_hover_color", "font_pressed_color" }) b.AddThemeColorOverride(c, Paper);
        b.Pressed += onPressed;
        return b;
    }

    /// <summary>The player's country at a glance; before choosing, what to do first.</summary>
    private void ShowSummary()
    {
        if (_player < 0)
        {
            _summary.Text = "Oynamak için haritada bir ülkeye tıkla, sonra sağdaki «Bu ülkeyle oyna» düğmesine bas.";
            return;
        }
        int c = _player;
        string faint = InkFaint.ToHtml(false);
        string dot = $"  [color=#{faint}]·[/color]  ";
        var parts = new List<string> { Esc(CountryName(c)) };
        if (World.Society.Has(c)) parts.Add($"{T("approval", "Onay")} %{Percent(World.Society.MeanApproval(c))}");
        if (World.Economy.Has(c))
        {
            var e = World.Economy.Of(c);
            parts.Add($"{T("growth", "Büyüme")} %{Dec(e.Growth)}");
            parts.Add($"{T("inflation", "Enflasyon")} %{Dec(e.Inflation)}");
            parts.Add(e.Deficit >= 0 ? $"{T("deficit", "Açık")} %{Dec(e.Deficit)}" : $"{T("deficit", "Fazla")} %{Dec(-e.Deficit)}");
        }
        if (World.Army is { } a && a.Has(c))
            parts.Add($"{T("army_power", "Ordu")} %{Percent(Armies.Power(a, c) / System.Math.Max(1e-9, a.StartPower(c)))}");
        int wars = World.Wars.Of(c).Count(), crises = World.Crises.Involving(c).Count();
        parts.Add(wars > 0 ? $"{wars} savaş" : $"[color=#{faint}]savaş yok[/color]");
        if (crises > 0) parts.Add($"{crises} kriz");
        _summary.Text = string.Join(dot, parts);
    }

    /// <summary>Every policy of a country by area: what an AI government has chosen, for reading.</summary>
    private void DescribeAllPolicies(StringBuilder sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        if (country == _player) sb.Append($"[color=#{faint}]Kendi politikalarını soldaki menüden değiştirirsin.[/color]\n\n");
        foreach (var area in _politics.Areas)
        {
            sb.Append($"[u]{Esc(area.NameTr)}[/u]\n");
            DescribeArea(sb, country, area.Key, readOnly: true);
            sb.Append('\n');
        }
    }
}
