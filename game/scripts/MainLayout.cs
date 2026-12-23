using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using PaxMind.Core.Military;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// Screen layout (TASARIM.md §12.2): a bar across the top with the player's country at a glance and
/// the clock; a menu on the left that opens one panel for the player's own country; the selected
/// province and country on the right; the news under it.
/// </summary>
public partial class Main
{
    private const float TopY = 78; // panels start under the top bar
    private const float PanelText = 444; // width of what a panel holds
    private const float RosterText = 240, DealText = 480; // the diplomacy view: the countries, and the one picked
    private const float UnitsText = 310, KitText = 410; // the army view: the divisions, and the kinds they are made of
    private const float HalfText = 360; // the views of the state: two equal columns
    /// <summary>The main panel is as wide as its view needs.</summary>
    private float ViewWidth => _area switch { "diplomasi" => RosterText + DealText + 21, "ordu" => UnitsText + KitText + 21, _ => TwoColumns(_area) ? 2 * HalfText + 21 : PanelText };
    private const float InfoText = 396; // the right panel is narrower: its tabs stand beside it
    private SheetView _summary = null!;
    private Label _country = null!, _leader = null!;
    private CountryMark _flag = null!;
    private PanelContainer _menuPanel = null!, _topBar = null!;
    private readonly Dictionary<string, Button> _menuButtons = [];
    private Label _viewTitle = null!;
    private HFlowContainer _viewRow = null!;
    private string _viewGroup = "";
    private readonly Dictionary<string, Button> _viewButtons = [];
    private Button _playButton = null!;

    /// <summary>The menu: each group opens the main panel on its first view; the views are tabs inside it.</summary>
    private static readonly (string Key, string Title, string Hint, string[] Views)[] MenuGroups =
    [
        ("devlet", "Devlet", "Meclis, hedefler, eylemler, ulusa sesleniş, devlet yönetimi ve güvenlik (P)", ["meclis", "hedefler", "eylemler", "seslenis", "governance", "security"]),
        ("ekonomi", "Ekonomi", "Ekonominin durumu, inşaat, vergi, sosyal yardım ve çalışma hayatı", ["durum", "insaat", "economy", "taxes", "welfare", "labour"]),
        ("toplum", "Toplum", "Kamuoyu, kuşaklar, eğitim, sağlık, din, medya, göç ve kimlik", ["kamuoyu", "kusaklar", "education", "health", "religion", "media", "migration", "identity"]),
        ("diplomasi", "Diplomasi", "Ülkelerle ilişkiler ve krizler", ["diplomasi", "kriz", "arabulucu"]),
        ("ordu", "Ordu", "Ordu, birlikler, silah alımı ve savaşlar", ["ordu", "savas", "baris"]),
    ];

    private static readonly Dictionary<string, string> ViewNames = new()
    {
        ["meclis"] = "Meclis", ["hedefler"] = "Hedefler", ["eylemler"] = "Eylemler", ["seslenis"] = "Sesleniş", ["durum"] = "Genel durum", ["insaat"] = "İnşaat",
        ["kamuoyu"] = "Kamuoyu", ["kusaklar"] = "Kuşaklar", ["diplomasi"] = "İlişkiler", ["kriz"] = "Krizler", ["arabulucu"] = "Arabuluculuk", ["ordu"] = "Ordu", ["savas"] = "Savaşlar", ["baris"] = "Barış masası",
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
        "hedefler" => _charter is not null,
        "durum" => World.Economy.Has(c),
        "insaat" => World.Buildings is not null && World.Economy.Has(c) && World.Society.Has(c),
        "kamuoyu" or "kusaklar" => World.Society.Has(c) && World.Politics.Has(c),
        "diplomasi" => World.Diplomacy.IsActor(c),
        "kriz" => World.Crises.Definition.MaxAsChallenger > 0,
        "savas" => PaxMind.Core.Conflict.Wars.Settings(World) is not null,
        "arabulucu" => World.Diplomacy.IsActor(c) && World.Wars.All.Any(w => !w.Involves(c)),
        "baris" => World.Wars.Of(c).Any(w => w.IsMain(c)),
        "ordu" => World.Army is { } a && a.Has(c),
        _ => _politics.Areas.Any(a => a.Key == key),
    };

    /// <summary>Menus whose views all have two columns (§12.12–§12.14).</summary>
    private bool TwoColumns(string view) => GroupOf(view) is "devlet" or "ekonomi" or "toplum" || view == "arabulucu" && _player >= 0 && Wr.All.Any(w => !w.Involves(_player)) || view == "kriz" && _player >= 0 && Cr.Involving(_player).Any() || view is "savas" or "baris" && _player >= 0 && Wr.Of(_player).Any();

    private string GroupOf(string view)
        => MenuGroups.FirstOrDefault(g => g.Views.Contains(view)).Key ?? (_politics.Areas.Any(a => a.Key == view) ? "toplum" : "");

    private SheetView NewSheet(float width, System.Action<string> click) => new(width, click, ShowTip, () => _tip.Visible = false);

    /// <summary>A sheet in a scroll area, with room between the words and the scroll bar.</summary>
    private static ScrollContainer Scrolled(SheetView sheet, float width = PanelText)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(width + 16, 0) };
        Chrome.KeepWheel(scroll);
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_right", 8);
        margin.AddChild(sheet);
        scroll.AddChild(margin);
        return scroll;
    }

    /// <summary>A panel: plate, a band with the title and a close button, and a column for the rest.</summary>
    private (PanelContainer Panel, VBoxContainer Body, Label Title) BuildWindow(CanvasLayer layer, System.Action? close, int titleSize = 19)
    {
        // the map shows beside the tab, so only the tab and the sheet take the mouse
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxEmpty());
        layer.AddChild(panel);
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", 0);
        panel.AddChild(column);
        var band = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        band.AddThemeStyleboxOverride("panel", Chrome.Band());
        column.AddChild(band);
        var sheet = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        sheet.AddThemeStyleboxOverride("panel", Chrome.Plate(1, 1));
        column.AddChild(sheet);
        var row = new HBoxContainer();
        band.AddChild(row);
        var title = Chrome.Label("", titleSize, Ink, head: true);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddThemeConstantOverride("separation", 12);
        row.AddChild(title);
        if (close is not null)
        {
            var x = Chrome.IconButton("close", 20, close, "Kapat");
            Chrome.Paint(x, Chrome.Box(Look.Now.Band, null, 5, 5), Chrome.Box(Chrome.CellHover, null, 5, 5), InkFaint, Ink);
            x.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
            row.AddChild(x);
        }
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 9);
        sheet.AddChild(margin);
        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 7);
        margin.AddChild(body);
        return (panel, body, title);
    }

    private static Button TabButton(string text, System.Action press)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        b.AddThemeFontSizeOverride("font_size", 15);
        b.Pressed += press;
        return b;
    }

    /// <summary>The bar across the top: whose country, its numbers (each opens its own view), then the windows and the clock.</summary>
    private void BuildTopBar(CanvasLayer layer)
    {
        var bar = _topBar = new PanelContainer { AnchorRight = 1 };
        bar.AddThemeStyleboxOverride("panel", Chrome.Plate(8, 6));
        layer.AddChild(bar);
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0, 54) };
        row.AddThemeConstantOverride("separation", 10);
        bar.AddChild(row);

        _flag = new CountryMark(new Vector2(60, 40), new Vector2(10, 42));
        row.AddChild(_flag);
        var whose = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(170, 0) };
        whose.AddThemeConstantOverride("separation", 1);
        whose.AddChild(_country = Chrome.Label("", 20, Ink, head: true));
        whose.AddChild(_leader = Chrome.Label("", 14, InkFaint));
        row.AddChild(whose);
        _summary = NewSheet(700, OpenFromSummary);
        _summary.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _summary.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(_summary);

        Button Add(Button b)
        {
            b.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(b);
            return b;
        }
        Add(BuildAgendaButton());
        _paperButton = Add(Chrome.IconButton("news", 24, TogglePaper));

        var clock = new PanelContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        clock.AddThemeStyleboxOverride("panel", Chrome.WellBox(10, 4, Chrome.Line));
        row.AddChild(clock);
        var time = new HBoxContainer();
        time.AddThemeConstantOverride("separation", 9);
        clock.AddChild(time);
        _date = Chrome.Label(FormatDate(World.Today), 17, Ink, font: Look.Now.Section);
        _date.CustomMinimumSize = new Vector2(158, 0);
        time.AddChild(_date);
        time.AddChild(_pause = Chrome.IconButton("play", 18, () => _clock.SetPaused(!_clock.Paused), "Duraklat / devam (Boşluk)"));
        var speeds = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        speeds.AddThemeConstantOverride("separation", 3);
        time.AddChild(speeds);
        for (int s = 1; s <= 5; s++)
        {
            int speed = s;
            var b = new Button { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(15, 10 + 4 * s), SizeFlagsVertical = Control.SizeFlags.ShrinkEnd, TooltipText = $"Hız {s} ({s} tuşu)" };
            b.Pressed += () =>
            {
                _clock.SetSpeed(speed);
                if (_clock.Paused) _clock.SetPaused(false);
            };
            _speedButtons[s] = b;
            speeds.AddChild(b);
        }
        Chrome.Push(Add(Chrome.IconButton("save", 22, ToggleSaves, "Kayıtlar: kaydet ya da aç (F6). F5 hızlı kaydeder")), x: 7, y: 5);
        Chrome.Push(Add(Chrome.IconButton("guide", 22, () => ShowGuideStep(0), "İlk oyun rehberini baştan açar")), x: 7, y: 5);
        Chrome.Push(Add(Chrome.IconButton("full", 22, ToggleFullscreen, "Tam ekran / pencere (F11)")), x: 7, y: 5);
        Chrome.Push(Add(Chrome.IconButton("menu", 22, OpenMenu, "Ana menü (Esc)")), x: 7, y: 5);
    }

    /// <summary>A number in the top bar opens the view it comes from; a second click closes it.</summary>
    private void OpenFromSummary(string meta)
    {
        string view = meta["view:".Length..];
        if (IsOpen("policies") && _area == view) SetPanel("policies", false);
        else Open(view)();
    }

    /// <summary>The left menu and the main panel it opens.</summary>
    private void BuildMenu(CanvasLayer layer)
    {
        _menuPanel = new PanelContainer { Position = new Vector2(8, TopY), Visible = false };
        _menuPanel.AddThemeStyleboxOverride("panel", Chrome.Plate(4, 4));
        layer.AddChild(_menuPanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 2);
        _menuPanel.AddChild(column);
        foreach (var (key, title, hint, _) in MenuGroups)
        {
            string group = key;
            var b = TileButton(key, title, hint, 30, () => OpenGroup(group));
            b.CustomMinimumSize = new Vector2(92, 70);
            _menuButtons[key] = b;
            column.AddChild(b);
        }
    }

    private static readonly Dictionary<InfoTab, string> TabIcons = new()
    {
        [InfoTab.Province] = "area", [InfoTab.Dealings] = "diplomasi", [InfoTab.Government] = "regime", [InfoTab.People] = "people",
        [InfoTab.Economy] = "ekonomi", [InfoTab.Foreign] = "relations", [InfoTab.Policies] = "law",
    };

    private PanelContainer _infoStrip = null!;
    private ColorRect _stripSwatch = null!;

    /// <summary>
    /// The narrow strip along the right edge: the selected country's colour and the tabs. It stays when
    /// the panel is folded away; the open tab's own button folds it, any other opens it there.
    /// </summary>
    private void BuildInfoStrip(CanvasLayer layer)
    {
        _infoStrip = new PanelContainer { Visible = false, AnchorLeft = 1, AnchorRight = 1, GrowHorizontal = Control.GrowDirection.Begin, OffsetRight = -8, OffsetTop = TopY };
        _infoStrip.AddThemeStyleboxOverride("panel", Chrome.Plate(4, 4));
        layer.AddChild(_infoStrip);
        _tabRow = new VBoxContainer();
        _tabRow.AddThemeConstantOverride("separation", 1);
        _infoStrip.AddChild(_tabRow);
        _tabRow.AddChild(_stripSwatch = Chrome.Swatch(0, 9));
        foreach (var (tab, title) in TabTitles)
        {
            var b = TileButton(TabIcons[tab], title, "", 22, () =>
            {
                if (tab == _tab && IsOpen("info")) SetPanel("info", false);
                else
                {
                    OpenTab(tab);
                    SetPanel("info", true);
                }
            });
            b.CustomMinimumSize = new Vector2(78, 50);
            b.AddThemeFontSizeOverride("font_size", 13);
            _tabButtons[tab] = b;
            _tabRow.AddChild(b);
        }
    }

    /// <summary>An icon with its name under it.</summary>
    private static Button TileButton(string icon, string title, string hint, int size, System.Action press)
    {
        var b = Chrome.IconButton(icon, size, press, hint);
        b.Text = title;
        b.IconAlignment = HorizontalAlignment.Center;
        b.VerticalIconAlignment = VerticalAlignment.Top;
        b.AddThemeFontSizeOverride("font_size", 14);
        b.AddThemeConstantOverride("h_separation", 3);
        return b;
    }

    /// <summary>The main panel's views, as tabs.</summary>
    private HFlowContainer BuildViewTabs()
    {
        _viewRow = new HFlowContainer();
        _viewRow.AddThemeConstantOverride("h_separation", 2);
        _viewRow.AddThemeConstantOverride("v_separation", 2);
        return _viewRow;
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
                string view = v;
                var b = TabButton(ViewName(v), () => OpenView(view));
                _viewButtons[v] = b;
                _viewRow.AddChild(b);
            }
        }
        _viewTitle.Text = Look.Now.Title(MenuGroups.First(g => g.Key == group).Title);
        foreach (var (v, b) in _viewButtons) Chrome.Tab(b, v == _area);
        _viewRow.Visible = views.Count > 1;
    }

    private void StyleMenu()
    {
        string open = IsOpen("policies") ? GroupOf(_area) : "";
        foreach (var (key, b) in _menuButtons)
        {
            Chrome.Tile(b, key == open, Side.Left);
            b.Visible = _player >= 0 && ViewsOf(key, _player).Count > 0;
        }
    }

    /// <summary>A framed button for the one thing to do next, such as choosing a country.</summary>
    private static Button ActionButton(string text, System.Action onPressed)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        Chrome.Push(b, main: true, x: 14, y: 6);
        b.Pressed += onPressed;
        return b;
    }

    /// <summary>The player's country at a glance; before choosing, what to do first.</summary>
    private void ShowSummary()
    {
        var sb = new Sheet();
        int c = _player;
        _flag.Visible = c >= 0;
        if (c < 0)
        {
            _country.Text = Look.Now.Game;
            _leader.Text = "ülke seçilmedi";
            sb.Append("Oynamak için haritada bir ülkeye tıkla, sonra sağdaki «Bu ülkeyle oyna» düğmesine bas.");
            _summary.Show(sb);
            return;
        }
        _flag.Set(Def.Countries[c].Tag, Look.Now.CountryInk(Def.Countries[c].Color, true));
        _country.Text = Look.Now.Title(CountryName(c));
        _leader.Text = World.Politics.Has(c) ? $"{_politics.For(c)!.TitleTr} {World.Politics.LeaderOf(c)!.Name}" : "";
        var stats = new List<Figure>();
        if (World.Society.Has(c))
        {
            double approval = World.Society.MeanApproval(c);
            stats.Add(new("approval", "Onay", $"%{Percent(approval)}", Tip("approval"), Mood: Level(approval, 0.35, 0.5), Meta: "view:kamuoyu"));
        }
        if (World.Economy.Has(c))
        {
            var e = World.Economy.Of(c);
            var start = World.Economy.Start(c);
            stats.Add(new("growth", "Büyüme", $"%{Dec(e.Growth)}", Tip("growth"), Mood: Level(e.Growth, 0, 3), Meta: "view:durum"));
            stats.Add(new("inflation", "Enflasyon", $"%{Dec(e.Inflation)}", Tip("inflation"), Mood: Level(start.Inflation - e.Inflation, -0.5, 0.5), Meta: "view:durum"));
            stats.Add(new("budget", e.Deficit >= 0 ? "Açık" : "Fazla", $"%{Dec(System.Math.Abs(e.Deficit))}", Tip("deficit"), Mood: Level(-e.Deficit, -4, 0), Meta: "view:durum"));
        }
        if (World.Army is { } a && a.Has(c))
            stats.Add(new("army_power", "Ordu", $"%{Percent(Armies.Power(a, c) / System.Math.Max(1e-9, a.StartPower(c)))}", Tip("army_power"), Meta: "view:ordu"));
        int wars = World.Wars.Of(c).Count(), crises = World.Crises.Involving(c).Count();
        stats.Add(new("war", "Savaş", wars > 0 ? $"{wars}" : "yok", Tip("war"), Mood: wars > 0 ? -1 : 0, Meta: "view:savas"));
        stats.Add(new("crisis", "Kriz", crises > 0 ? $"{crises}" : "yok", Tip("crisis"), Mood: crises > 0 ? -1 : 0, Meta: "view:kriz"));
        sb.Stats(stats.Count, stats);
        _summary.Show(sb);
    }

    /// <summary>Every policy of a country by area: what an AI government has chosen, for reading.</summary>
    private void DescribeAllPolicies(Sheet sb, int country)
    {
        foreach (var area in _politics.Areas)
        {
            sb.Head(area.NameTr);
            var here = _politics.Policies.Where(p => p.Area == area.Key).ToList();
            sb.Add(new LedgerBlock([.. here.Select(p =>
            {
                int level = World.Politics.PolicyLevel(country, p.Index), start = p.StartLevel(country);
                return new Entry(p.NameTr, level == start ? LevelName(p, level) : $"{LevelName(p, start)} → {LevelName(p, level)}", 0, $"policy:{p.Key}");
            })], null));
            foreach (var p in here)
                if (World.Politics.PendingBill(country, p.Index) is { } bill) sb.Append($"[color=#{InkFaint.ToHtml(false)}]{Esc(p.NameTr)} {BillState(country, bill)}[/color]\n");
        }
    }
}
