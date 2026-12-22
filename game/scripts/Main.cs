using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Diplomacy;
using PaxMind.Core.Economy;
using PaxMind.Core.Map;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;
using PaxMind.Map;
using PaxMind.Sim;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// Entry point. Loads the map, creates the simulation and the clock that drives it, draws the
/// province map and a minimal UI: date and speed controls on top, province info on the left.
/// </summary>
public partial class Main : Node2D
{
    private static readonly Color Paper = new("#efe9dc");
    private static readonly Color Ink = new("#3b3a36");
    private static readonly Color InkFaint = new("#8a867c");
    private static readonly string[] Months =
        ["Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"];

    private MapData _data = null!;
    private Simulation _sim = null!;
    private SocietyDefinition _society = null!;
    private PoliticsDefinition _politics = null!;
    private GameClock _clock = null!;
    private Sprite2D _map = null!;
    private ShaderMaterial _material = null!;
    private PanelContainer _infoPanel = null!;
    private RichTextLabel _header = null!;
    private HBoxContainer _tabRow = null!;
    private readonly Dictionary<InfoTab, Button> _tabButtons = [];
    private InfoTab _tab = InfoTab.Province;
    private ScrollContainer _scroll = null!;
    private RichTextLabel _info = null!;
    private RichTextLabel _policies = null!;
    private PanelContainer _policyPanel = null!;
    private ScrollContainer _policyScroll = null!;
    private PanelContainer _newsPanel = null!;
    private readonly HashSet<string> _pendingPolicies = [];
    // panels the player closed, and the toolbar buttons that open them again
    private readonly HashSet<string> _closed = ["policies"]; // the main panel opens from the menu
    private readonly Dictionary<string, Button> _panelButtons = [];
    // what the policy panel shows: "meclis", "eylemler" or a policy area's key
    private string _area = "";
    private int _protestWeek = -1;
    private RichTextLabel _news = null!;
    private long _newsSeen = -1;
    private int _player = -1; // the country the player runs; -1 until chosen
    private PanelContainer _tip = null!;
    private Label _tipText = null!;
    private Glossary _terms = null!;
    private Label _hover = null!;
    private Label _date = null!;
    private Button _pause = null!;
    private readonly Button[] _speedButtons = new Button[6];
    private int _selected;
    private int _hovered;

    private enum InfoTab { Province, Government, People, Opinion, Economy, Foreign, Policies }

    private static readonly (InfoTab Tab, string Title)[] TabTitles =
        [(InfoTab.Province, "İl"), (InfoTab.Government, "Yönetim"), (InfoTab.People, "Halk"), (InfoTab.Opinion, "Kamuoyu"), (InfoTab.Economy, "Ekonomi"), (InfoTab.Foreign, "Dış"), (InfoTab.Policies, "Politikalar")];

    private MapDefinition Def => _data.Definition;
    private WorldState World => _sim.World;

    public override void _Ready()
    {
        _data = MapData.Load("res://assets/map");
        _society = SocietyDefinition.Parse(FileAccess.GetFileAsString("res://assets/society/society.json"), _data.Definition);
        var politics = PoliticsDefinition.Parse(FileAccess.GetFileAsString("res://assets/politics/politics.json"), _data.Definition, _society);
        _politics = politics;
        var economy = EconomyDefinition.Parse(FileAccess.GetFileAsString("res://assets/economy/economy.json"), _data.Definition);
        var diplomacy = DiplomacyDefinition.Parse(FileAccess.GetFileAsString("res://assets/diplomacy/diplomacy.json"), _data.Definition, _society);
        var military = PaxMind.Core.Military.MilitaryDefinition.Parse(FileAccess.GetFileAsString("res://assets/military/military.json"), _data.Definition);
        var buildings = PaxMind.Core.Buildings.BuildingDefinition.Parse(FileAccess.GetFileAsString("res://assets/buildings/buildings.json"), _data.Definition);
        _sim = new Simulation(new WorldState(_data.Definition, _society, politics, economy, diplomacy, seed: 1, military, buildings), seed: 1);
        _sim.StartRecording(); // for the bug report (F9): the game can be played again headless
        // every country is run by an AI leader until the player takes one over (rule 7: same rules);
        // great powers have their own simple brain (§9.2)
        foreach (var c in _data.Definition.Countries)
        {
            if (c.Playable) _sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == CountryKind.Power) _sim.SetBrain(c.Index, new PowerBrain());
        }
        _clock = new GameClock(_sim);
        AddChild(_clock);
        _clock.DaysAdvanced += OnDaysAdvanced;
        _clock.StateChanged += UpdateClockUi;

        _data.RefreshAll(World);
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/map.gdshader") };
        _material.SetShaderParameter("id_map", _data.IdTexture);
        _material.SetShaderParameter("lut_color", _data.ColorLut);
        _material.SetShaderParameter("lut_info", _data.InfoLut);
        _material.SetShaderParameter("country_colors", _data.CountryColors);
        _material.SetShaderParameter("map_size", new Vector2(_data.Width, _data.Height));

        _map = new Sprite2D
        {
            Texture = _data.IdTexture,
            Centered = false,
            TextureFilter = TextureFilterEnum.Nearest,
            Material = _material,
        };
        AddChild(_map);
        BuildUnitLayer();

        var mapSize = new Vector2(_data.Width, _data.Height);
        var viewport = GetViewportRect().Size;
        float fit = Mathf.Min(viewport.X / mapSize.X, viewport.Y / mapSize.Y);
        var camera = new MapCamera
        {
            MapSize = mapSize,
            Position = mapSize / 2f,
            Zoom = new Vector2(fit, fit),
            MinZoom = fit * 0.8f,
        };
        AddChild(camera);
        camera.MakeCurrent();

        BuildUi();
        UpdateClockUi();
        UpdatePanels();
        ShowSelection();
        ShowMapModes();
        StartGuideOnce();
        HandleDebugArgs(camera);
    }

    private void OnDaysAdvanced()
    {
        _data.Refresh(World, World.DrainChangedProvinces());
        if (World.Day / 7 != _protestWeek)
        {
            _protestWeek = World.Day / 7; // protests move weekly; the map marks them (§6.11)
            _data.RefreshAll(World);
        }
        _date.Text = FormatDate(World.Today);
        RefreshMapMode();
        _pendingPolicies.Clear(); // commands apply at the start of a tick
        RefreshUnits();
        UpdateAgenda();
        ShowSelection();
        ShowNews();
    }

    private static string FormatDate(System.DateOnly d) => $"{d.Day} {Months[d.Month - 1]} {d.Year}";

    /// <summary>"20 Haz" for news lines; "20 Haz 2027" if not this year.</summary>
    private string ShortDate(System.DateOnly d)
        => d.Year == World.Today.Year ? $"{d.Day} {Months[d.Month - 1][..3]}" : $"{d.Day} {Months[d.Month - 1][..3]} {d.Year}";

    /// <summary>
    /// Development helpers, passed after "--" on the command line:
    ///   --focus=x,y,zoom   centre the camera on map pixel (x, y) at the given zoom
    ///   --select=id        select a province
    ///   --chaos            every playable country gets the ChaosBrain test brain
    ///   --player=TAG       play as this country (skips choosing on the map)
    ///   --days=N           simulate N days at start
    ///   --tip=key          show the explanation of a glossary term (for screenshots)
    ///   --policy=TAG:key   switch a policy on for a country at start (e.g. TUR:social_media_limits)
    ///   --demand=TAG:TARGET:Kind:key  open a crisis at start (e.g. SRB:KOS:Recognise:kosovo)
    ///   --war=TAG:TARGET:Kind:key     start a war at once over that demand (developer shortcut)
    ///   --tab=name         open a tab of the left panel: il, yonetim, halk, kamuoyu, ekonomi
    ///   --area=key         open a view of the policy panel: meclis, eylemler or a policy area (economy, media...)
    ///   --closed=a,b       close panels: info, policies, news
    ///   --guide            show the first-game guide (screenshots hide it otherwise)
    ///   --map=mode         map mode: iliskiler, anlasmalar, savas, onay
    ///   --units=all|id     select the player's units (all, or those in a province)
    ///   --nodialog         close the decision window that the start opened
    ///   --shot=path.png    save a screenshot after a few frames and quit
    ///   --bugreport=note   save a bug report (F9) with this note after the days ran
    ///   --click=prefix     click the first link in the main panel whose meta starts with prefix, before the days run
    ///   --clickafter=prefix  the same, after the days ran
    ///   --linkscan         after the days ran, open every view, check and click every link, print what is wrong, quit
    /// </summary>
    private async void HandleDebugArgs(MapCamera camera)
    {
        string? click = null, bugNote = null;
        bool clickAfter = false;
        bool linkScan = false;
        string? shot = null, tip = null, units = null;
        bool guide = false, noDialog = false;
        int days = 0;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--focus="))
            {
                var v = arg["--focus=".Length..].Split(',');
                camera.Position = new Vector2(float.Parse(v[0], CultureInfo.InvariantCulture), float.Parse(v[1], CultureInfo.InvariantCulture));
                float z = float.Parse(v[2], CultureInfo.InvariantCulture);
                camera.Zoom = new Vector2(z, z);
            }
            else if (arg.StartsWith("--select="))
            {
                _selected = int.Parse(arg["--select=".Length..], CultureInfo.InvariantCulture);
                _material.SetShaderParameter("selected_id", _selected);
            }
            else if (arg == "--chaos")
            {
                foreach (var c in Def.Countries)
                    if (c.Playable) _sim.SetBrain(c.Index, new ChaosBrain());
            }
            else if (arg.StartsWith("--player="))
            {
                ChoosePlayer(Def.CountryIndex(arg["--player=".Length..]));
            }
            else if (arg.StartsWith("--days="))
            {
                days = int.Parse(arg["--days=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--tip="))
            {
                tip = arg["--tip=".Length..];
            }
            else if (arg.StartsWith("--tab="))
            {
                _tab = arg["--tab=".Length..] switch
                {
                    "yonetim" => InfoTab.Government,
                    "halk" => InfoTab.People,
                    "kamuoyu" => InfoTab.Opinion,
                    "ekonomi" => InfoTab.Economy,
                    "dis" => InfoTab.Foreign,
                    "politika" => InfoTab.Policies,
                    _ => InfoTab.Province,
                };
            }
            else if (arg.StartsWith("--policy="))
            {
                var v = arg["--policy=".Length..].Split(':');
                _sim.Commands.Submit(Def.CountryIndex(v[0]), new SetPolicy(v[1], true));
            }
            else if (arg.StartsWith("--demand="))
            {
                var v = arg["--demand=".Length..].Split(':');
                if (Enum.TryParse<PaxMind.Core.Conflict.DemandKind>(v[2], out var kind))
                    _sim.Commands.Submit(Def.CountryIndex(v[0]), new MakeDemand(v[1], kind, v.Length > 3 ? v[3] : "", v.Length > 4 ? int.Parse(v[4]) : -1));
            }
            else if (arg.StartsWith("--war="))
            {
                var v = arg["--war=".Length..].Split(':');
                if (Enum.TryParse<PaxMind.Core.Conflict.DemandKind>(v[2], out var kind))
                    _sim.Commands.Submit(Def.CountryIndex(v[0]), new DebugStartWar(v[1], kind, v.Length > 3 ? v[3] : "", v.Length > 4 ? int.Parse(v[4]) : -1));
            }
            else if (arg.StartsWith("--propose="))
            {
                // TAG:TARGET:Kind:key[:level][:op]
                var v = arg["--propose=".Length..].Split(':');
                bool op = v[^1] == "op";
                if (op) v = v[..^1];
                if (Enum.TryParse<PaxMind.Core.Conflict.DemandKind>(v[2], out var kind))
                    _sim.Commands.Submit(Def.CountryIndex(v[0]), new ProposeWar(v[1], kind, v.Length > 3 ? v[3] : "", v.Length > 4 ? int.Parse(v[4]) : -1, op));
            }
            else if (arg.StartsWith("--target="))
                _dipTarget = Def.CountryIndex(arg["--target=".Length..]);
            else if (arg.StartsWith("--area="))
            {
                _area = arg["--area=".Length..];
                _closed.Remove("policies");
            }
            else if (arg.StartsWith("--closed="))
            {
                foreach (string panel in arg["--closed=".Length..].Split(',')) _closed.Add(panel);
                UpdatePanels();
            }
            else if (arg == "--guide")
            {
                guide = true;
            }
            else if (arg.StartsWith("--map="))
            {
                SetMapMode(arg["--map=".Length..] switch
                {
                    "iliskiler" => MapMode.Relations, "anlasmalar" => MapMode.Ties, "savas" => MapMode.War, "onay" => MapMode.Approval, "binalar" => MapMode.Buildings, _ => MapMode.Political,
                });
            }
            else if (arg.StartsWith("--units="))
            {
                units = arg["--units=".Length..];
            }
            else if (arg == "--nodialog")
            {
                noDialog = true;
            }
            else if (arg.StartsWith("--shot="))
            {
                shot = arg["--shot=".Length..];
            }
            else if (arg.StartsWith("--click="))
            {
                click = arg["--click=".Length..];
            }
            else if (arg.StartsWith("--clickafter="))
            {
                click = arg["--clickafter=".Length..];
                clickAfter = true;
            }
            else if (arg == "--linkscan") linkScan = true;
            else if (arg.StartsWith("--bugreport="))
            {
                bugNote = arg["--bugreport=".Length..];
            }
        }
        void Click()
        {
            // click the first link in the main panel whose meta starts with this, as the player would
            ShowPolicies();
            var m = System.Text.RegularExpressions.Regex.Match(_policies.Text, @"\[url=(" + System.Text.RegularExpressions.Regex.Escape(click) + @"[^\]]*)\]");
            GD.Print(m.Success ? $"click: {m.Groups[1].Value}" : $"click: no link starting with {click}");
            if (m.Success) TogglePolicy(m.Groups[1].Value);
        }
        if (click is not null && !clickAfter) Click();
        _clock.Advance(days);
        if (click is not null && clickAfter) Click();
        ShowSelection();
        ShowNews();
        UpdateAgenda();
        if (noDialog && _dialog.Visible) CloseDialog();
        if (units is not null && _player >= 0 && World.Army is { } army)
            SelectUnits(army.Of(_player).Where(u => units == "all" || u.Location.ToString(CultureInfo.InvariantCulture) == units).Select(u => u.Id));
        if (tip is not null) ShowTip(tip);
        if (guide) ShowGuideStep(0);
        else if (shot is not null)
        {
            _guideStep = -1; // screenshots without the guide, unless asked
            _guidePanel.Visible = false;
        }
        if (linkScan)
        {
            ScanLinks();
            GetTree().Quit();
            return;
        }
        if (bugNote is not null)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            OpenBugReport();
            _bugNote.Text = bugNote;
            SaveBugReport();
        }
        if (shot is null) return;
        for (int i = 0; i < 5; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(shot);
        GetTree().Quit();
    }

    // ---- UI ------------------------------------------------------------------------------

    private StyleBoxFlat PanelStyle()
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color(Paper, 0.94f),
            BorderColor = Ink,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 10,
        };
        style.SetBorderWidthAll(1);
        return style;
    }

    private void BuildUi()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        _terms = Glossary.Load("res://assets/text/terms_tr.json");

        // top bar: the player's country at a glance, then the news toggle, the date and the speed (§12.2)
        var row = BuildTopBar(layer);
        row.AddChild(BuildAgendaButton());
        var news = ClockButton("Haberler", () => SetPanel("news", _closed.Contains("news")));
        news.TooltipText = "Son kararlar (H)";
        _panelButtons["news"] = news;
        row.AddChild(news);
        row.AddChild(new VSeparator());
        _date = new Label { Text = FormatDate(World.Today), CustomMinimumSize = new Vector2(150, 0) };
        _date.AddThemeColorOverride("font_color", Ink);
        row.AddChild(_date);
        _pause = ClockButton("II", () => _clock.SetPaused(!_clock.Paused));
        _pause.TooltipText = "Duraklat / devam (Boşluk)";
        row.AddChild(_pause);
        for (int s = 1; s <= 5; s++)
        {
            int speed = s;
            _speedButtons[s] = ClockButton(s.ToString(CultureInfo.InvariantCulture), () =>
            {
                _clock.SetSpeed(speed);
                if (_clock.Paused) _clock.SetPaused(false);
            });
            _speedButtons[s].TooltipText = $"Hız {s} ({s} tuşu)";
            row.AddChild(_speedButtons[s]);
        }
        row.AddChild(new VSeparator());
        row.AddChild(BuildGuideButton());
        var full = ClockButton("Tam ekran", ToggleFullscreen);
        full.TooltipText = "Tam ekran / pencere (F11)";
        full.AddThemeColorOverride("font_color", Ink);
        row.AddChild(full);

        // left: the menu and the one panel it opens, always about the player's own country
        BuildMenu(layer);
        _policyPanel = new PanelContainer { Visible = false, Position = new Vector2(16 + 110 + 28 + 10, TopY), CustomMinimumSize = new Vector2(480, 0) };
        _policyPanel.AddThemeStyleboxOverride("panel", PanelStyle());
        layer.AddChild(_policyPanel);
        var main = new VBoxContainer();
        main.AddThemeConstantOverride("separation", 8);
        _policyPanel.AddChild(main);
        main.AddChild(BuildViewHead());
        _policies = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, MetaUnderlined = false };
        _policies.AddThemeColorOverride("default_color", Ink);
        _policies.MetaHoverStarted += meta => ShowTip(meta.AsString());
        _policies.MetaHoverEnded += _ => _tip.Visible = false;
        _policies.MetaClicked += meta => TogglePolicy(meta.AsString());
        _policies.CustomMinimumSize = new Vector2(440, 0);
        _policies.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        // the text scrolls above the bottom edge, so long views never run off the screen
        _policyScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        _policyScroll.AddChild(_policies);
        main.AddChild(_policyScroll);
        _policies.Finished += () => CallDeferred(MethodName.FitPolicies);
        GetViewport().SizeChanged += FitPolicies;

        // right: the selected province and its country: a header, tabs, and the open tab's text
        _infoPanel = new PanelContainer { CustomMinimumSize = new Vector2(470, 0) };
        _infoPanel.AddThemeStyleboxOverride("panel", PanelStyle());
        _infoPanel.AnchorLeft = _infoPanel.AnchorRight = 1;
        _infoPanel.GrowHorizontal = Control.GrowDirection.Begin;
        _infoPanel.OffsetRight = -16;
        _infoPanel.OffsetTop = TopY;
        layer.AddChild(_infoPanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 8);
        _infoPanel.AddChild(column);
        // fixed widths: a label laid out before it has a width measures one letter per line
        _header = InfoLabel();
        _header.CustomMinimumSize = new Vector2(400, 0);
        _header.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        column.AddChild(WithClose(_header, "info"));
        _playButton = ActionButton("Bu ülkeyle oyna", () => ChoosePlayer(World.Provinces.Owner(_selected)));
        _playButton.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        column.AddChild(_playButton);
        column.AddChild(BuildDiplomacyBox());
        _tabRow = new HBoxContainer();
        _tabRow.AddThemeConstantOverride("separation", 4);
        column.AddChild(_tabRow);
        foreach (var (tab, title) in TabTitles)
        {
            var b = new Button { Text = title, Flat = true, FocusMode = Control.FocusModeEnum.None };
            b.Pressed += () => OpenTab(tab);
            _tabButtons[tab] = b;
            _tabRow.AddChild(b);
        }
        _scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        column.AddChild(_scroll);
        _info = InfoLabel();
        _info.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _info.CustomMinimumSize = new Vector2(420, 0); // room for the scroll bar
        _info.Finished += FitInfo;
        GetViewport().SizeChanged += FitInfo;
        _scroll.AddChild(_info);

        // explanation of the term under the mouse (TASARIM.md §12.1)
        _tip = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _tip.AddThemeStyleboxOverride("panel", PanelStyle());
        _tipText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(320, 0) };
        _tipText.AddThemeColorOverride("font_color", Ink);
        _tip.AddChild(_tipText);

        // hover line, bottom left
        var hoverPanel = new PanelContainer { Visible = false };
        hoverPanel.AddThemeStyleboxOverride("panel", PanelStyle());
        hoverPanel.AnchorTop = hoverPanel.AnchorBottom = 1;
        hoverPanel.OffsetLeft = 16;
        hoverPanel.OffsetTop = -52;
        layer.AddChild(hoverPanel);
        _hover = new Label();
        _hover.AddThemeColorOverride("font_color", Ink);
        hoverPanel.AddChild(_hover);

        // latest decisions of all governments, bottom right, under the selection
        _newsPanel = new PanelContainer { CustomMinimumSize = new Vector2(470, 0) };
        _newsPanel.AddThemeStyleboxOverride("panel", PanelStyle());
        _newsPanel.AnchorLeft = _newsPanel.AnchorRight = _newsPanel.AnchorTop = _newsPanel.AnchorBottom = 1;
        _newsPanel.GrowHorizontal = _newsPanel.GrowVertical = Control.GrowDirection.Begin;
        _newsPanel.OffsetRight = _newsPanel.OffsetBottom = -16;
        layer.AddChild(_newsPanel);
        _news = InfoLabel();
        _news.CustomMinimumSize = new Vector2(410, 0);
        _news.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _newsPanel.AddChild(WithClose(_news, "news"));
        _newsPanel.Resized += FitInfo;
        BuildMapModes(layer);
        BuildDialog(layer);
        BuildGuide(layer);
        BuildBugReport(layer);
        layer.AddChild(_tip);
    }

    private RichTextLabel InfoLabel()
    {
        var label = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MetaUnderlined = true,
        };
        label.AddThemeColorOverride("default_color", Ink);
        label.MetaHoverStarted += meta => ShowTip(meta.AsString());
        label.MetaHoverEnded += _ => _tip.Visible = false;
        return label;
    }

    /// <summary>A panel's content with a close button at its top right.</summary>
    private HBoxContainer WithClose(Control content, string panel)
    {
        var row = new HBoxContainer();
        row.AddChild(content);
        var close = ClockButton("×", () => SetPanel(panel, false));
        close.TooltipText = "Kapat";
        close.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin;
        close.AddThemeColorOverride("font_color", InkFaint);
        close.AddThemeColorOverride("font_hover_color", Ink);
        row.AddChild(close);
        return row;
    }

    private bool IsOpen(string panel) => !_closed.Contains(panel);

    private void SetPanel(string panel, bool open)
    {
        if (open) _closed.Remove(panel);
        else _closed.Add(panel);
        _tip.Visible = false;
        UpdatePanels();
    }

    private void UpdatePanels()
    {
        _infoPanel.Visible = IsOpen("info");
        _newsPanel.Visible = IsOpen("news");
        ShowPolicies();
        FitPolicies();
        CallDeferred(MethodName.FitInfo);
        foreach (var (panel, b) in _panelButtons)
        {
            b.AddThemeColorOverride("font_color", IsOpen(panel) ? Ink : InkFaint);
            b.AddThemeColorOverride("font_hover_color", Ink);
        }
    }

    private void OpenTab(InfoTab tab)
    {
        _tab = tab;
        _scroll.ScrollVertical = 0;
        ShowSelection();
    }

    /// <summary>Marks the open tab: dark text and a line under it; the others faint.</summary>
    private void StyleTabs()
    {
        foreach (var (tab, b) in _tabButtons)
        {
            bool open = tab == _tab;
            var line = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = Ink, ContentMarginLeft = 6, ContentMarginRight = 6 };
            line.BorderWidthBottom = open ? 2 : 0;
            foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" }) b.AddThemeStyleboxOverride(state, line);
            b.AddThemeColorOverride("font_color", open ? Ink : InkFaint);
            b.AddThemeColorOverride("font_hover_color", Ink);
            b.AddThemeColorOverride("font_pressed_color", Ink);
        }
    }

    /// <summary>Fits the main panel above the bottom edge, scrolling what does not fit.</summary>
    private void FitPolicies()
    {
        if (_policyScroll is null || !_policyPanel.Visible) return;
        if (_policyScroll.GlobalPosition.Y < TopY) return; // not laid out yet; called again when it is
        float bottom = GetViewport().GetVisibleRect().Size.Y - 52 - 10; // above the hover line
        float room = bottom - _policyScroll.GlobalPosition.Y - 12;
        float text = _policies.GetContentHeight();
        if (text <= 0) return;
        _policyScroll.CustomMinimumSize = new Vector2(0, Mathf.Max(80, Mathf.Min(text, room)));
        _policyPanel.ResetSize();
    }

    /// <summary>Fits the text area to the window: as tall as the text, but never past the news (or the bottom edge).</summary>
    private void FitInfo()
    {
        if (_newsPanel is null) return; // still building the interface
        float bottom = _newsPanel.Visible ? _newsPanel.GlobalPosition.Y - 12 : GetViewport().GetVisibleRect().Size.Y - 16;
        float room = bottom - _scroll.GlobalPosition.Y - 12;
        float text = _info.GetContentHeight();
        if (text <= 0) return; // not laid out yet; Finished calls again
        _scroll.CustomMinimumSize = new Vector2(0, Mathf.Max(60, Mathf.Min(text, room)));
        _infoPanel.ResetSize();
    }

    private void ShowTip(string key)
    {
        if (key.StartsWith("policy:"))
        {
            if (_politics.FindPolicy(key["policy:".Length..]) is not { } policy) return;
            int country = _player >= 0 ? _player : _selected == 0 ? -1 : World.Provinces.Owner(_selected);
            string how = _player < 0 ? "Bir ülke seçip oynamaya başlayınca onun politikalarını değiştirebilirsin."
                : "Kendi ülkende değiştirmek için seviyelerden birine tıkla (soldaki menü).";
            var levels = new StringBuilder("Yıllık maliyet, GSYİH'ye oranla:");
            for (int i = 0; i < policy.Levels.Count; i++)
            {
                var l = policy.Levels[i];
                levels.Append($"\n  {LevelName(policy, i)}: %{Dec(l.Cost)}");
                if (l.Growth != 0) levels.Append($", büyüme {(l.Growth > 0 ? "+" : "−")}{Dec(Math.Abs(l.Growth))} puan");
            }
            string route = country < 0 || _politics.For(country) is not { } def ? ""
                : Legislatures.RouteOf(def, policy) switch
                {
                    Route.Law => $"\n\nKanunla değişir: {def.Institutions.Legislature.NameTr} {def.Institutions.Legislature.Debate} gün görüşür, sonra oylar.",
                    Route.Consultation => $"\n\n{def.Institutions.Legislature.NameTr} {def.Institutions.Legislature.Debate} gün görüşür; engelleyemez.",
                    _ => $"\n\nKararnameyle değişir: {Legislatures.DecreeDays} gün içinde yürürlüğe girer.",
                };
            _tipText.Text = $"{policy.NameTr}\n\n{policy.NoteTr}\n\n{levels}\n\nBaşlangıçtaki seviye bütçeye zaten işlemiş; etkiler ondan farka göre hesaplanır.{route}\n\n{how}";
        }
        else if (_terms.Get(key) is { } term) _tipText.Text = $"{term.Title}\n\n{term.Text}";
        else return;
        _tip.ResetSize();
        var size = _tip.GetCombinedMinimumSize();
        var view = GetViewport().GetVisibleRect().Size;
        var at = GetViewport().GetMousePosition() + new Vector2(18, 18);
        _tip.Position = new Vector2(Mathf.Min(at.X, view.X - size.X - 8), Mathf.Min(at.Y, view.Y - size.Y - 8));
        _tip.Visible = true;
    }

    private Button ClockButton(string text, System.Action onPressed)
    {
        var b = new Button { Text = text, Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(28, 0) };
        b.Pressed += onPressed;
        return b;
    }

    private void UpdateClockUi()
    {
        _pause.Text = _clock.Paused ? "▶" : "II";
        _pause.AddThemeColorOverride("font_color", Ink);
        for (int s = 1; s <= 5; s++)
        {
            var color = s <= _clock.Speed ? Ink : InkFaint;
            _speedButtons[s].AddThemeColorOverride("font_color", color);
            _speedButtons[s].AddThemeColorOverride("font_hover_color", Ink);
        }
        _date.AddThemeColorOverride("font_color", _clock.Paused ? InkFaint : Ink);
    }

    /// <summary>Full screen and back to a maximized window (F11, or the button on the clock bar).</summary>
    private static void ToggleFullscreen()
    {
        bool full = DisplayServer.WindowGetMode() is DisplayServer.WindowMode.Fullscreen or DisplayServer.WindowMode.ExclusiveFullscreen;
        DisplayServer.WindowSetMode(full ? DisplayServer.WindowMode.Maximized : DisplayServer.WindowMode.Fullscreen);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _dialog.Visible:
                CloseDialog();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _selUnits.Count > 0:
                _selUnits.Clear();
                RefreshUnits();
                ShowSelection();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right }:
                InputUnits(e);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } lb when ClickUnits(lb.ShiftPressed):
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F9 }:
                OpenBugReport();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _bugPanel.Visible:
                CloseBugReport();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 }:
                ToggleFullscreen();
                break;
            case InputEventKey { Pressed: true, Echo: false } key when key.Keycode is Key.B or Key.P or Key.H:
                string panel = key.Keycode switch { Key.B => "info", Key.P => "policies", _ => "news" };
                if (panel == "policies" && _area == "") _area = "meclis";
                SetPanel(panel, _closed.Contains(panel));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                _selected = ProvinceUnderMouse();
                _material.SetShaderParameter("selected_id", _selected);
                RefreshUnits();
                ShowSelection();
                if (_player < 0) RefreshMapMode(); // before playing, the selected country is the point of view
                break;
            case InputEventMouseMotion:
                int id = ProvinceUnderMouse();
                if (id != _hovered)
                {
                    _hovered = id;
                    _material.SetShaderParameter("hover_id", id);
                    _hover.Text = id == 0 ? "Deniz" : $"{Def.Province(id).Name} — {CountryName(World.Provinces.Owner(id))}";
                    ((Control)_hover.GetParent()).Visible = true;
                }
                break;
        }
    }

    private int ProvinceUnderMouse()
    {
        Vector2 local = _map.ToLocal(GetGlobalMousePosition());
        return _data.IdAt(Mathf.FloorToInt(local.X), Mathf.FloorToInt(local.Y));
    }

    private string CountryName(int country) => country < 0 ? "—" : Def.Countries[country].DisplayName;

    /// <summary>Data text shown in the BBCode panel: a "[" would start a tag.</summary>
    private static string Esc(string text) => text.Replace("[", "[lb]");

    private string T(string key, string text) => _terms.Mark(key, text);

    private void ShowSelection()
    {
        if (ShowUnitSelection())
        {
            CallDeferred(MethodName.FitInfo);
            ShowPolicies();
            ShowSummary();
            return;
        }
        if (_selected == 0)
        {
            _header.Text = "Pax Mind — prototip";
            _tabRow.Visible = false;
            _playButton.Visible = false;
            _dipBox.Visible = false;
            string start = _player < 0 ? "Oynamak istediğin ülkenin bir iline tıkla, sonra «Bu ülkeyle oyna» düğmesine bas.\n\n" : "";
            _info.Text = start + "Sol tık: il seç\nTekerlek: yakınlaştır\nSağ tık sürükle / WASD: kaydır\nBoşluk: duraklat, 1-5: hız";
        }
        else
        {
            int owner = World.Provinces.Owner(_selected);
            bool people = World.Society.Has(owner), politics = World.Politics.Has(owner);
            _playButton.Visible = _player < 0 && owner >= 0 && Def.Countries[owner].Playable;
            ShowDiplomacyBox(owner);
            _tabButtons[InfoTab.Government].Visible = politics;
            _tabButtons[InfoTab.People].Visible = people;
            _tabButtons[InfoTab.Opinion].Visible = people;
            _tabButtons[InfoTab.Economy].Visible = World.Economy.Has(owner);
            _tabButtons[InfoTab.Foreign].Visible = World.Diplomacy.IsActor(owner);
            _tabButtons[InfoTab.Policies].Visible = politics && _politics.Policies.Count > 0;
            if (!_tabButtons[_tab].Visible) _tab = InfoTab.Province;
            _tabRow.Visible = true;
            StyleTabs();
            _header.Text = Header(_selected);
            var sb = new StringBuilder();
            switch (_tab)
            {
                case InfoTab.Government: DescribeGovernment(sb, owner); break;
                case InfoTab.People: DescribePeople(sb, owner); break;
                case InfoTab.Opinion: DescribeOpinion(sb, owner); break;
                case InfoTab.Economy: DescribeEconomy(sb, owner); break;
                case InfoTab.Foreign: DescribeForeign(sb, owner); break;
                case InfoTab.Policies: DescribeAllPolicies(sb, owner); break;
                default: DescribeProvince(sb, _selected); break;
            }
            _info.Text = sb.ToString().TrimEnd('\n');
        }
        CallDeferred(MethodName.FitInfo);
        ShowPolicies();
        ShowSummary();
    }

    /// <summary>
    /// The main panel: one view of the player's own country, chosen from the left menu. Other
    /// countries are read in the right panel; the player changes only its own (rule 7).
    /// </summary>
    private void ShowPolicies()
    {
        int country = _player;
        _menuPanel.Visible = country >= 0;
        string group = GroupOf(_area);
        var views = country >= 0 && group != "" ? ViewsOf(group, country) : [];
        if (views.Count > 0 && !views.Contains(_area)) _area = views[0];
        _policyPanel.Visible = IsOpen("policies") && views.Count > 0;
        StyleMenu();
        if (!_policyPanel.Visible) return;
        ShowViewHead(group, views);
        var sb = new StringBuilder();
        switch (_area)
        {
            case "meclis": DescribeLegislature(sb, country); break;
            case "eylemler": DescribeActions(sb, country); break;
            case "seslenis": DescribeSpeech(sb, country); break;
            case "durum": DescribeEconomy(sb, country); break;
            case "kamuoyu": DescribeOpinion(sb, country); break;
            case "diplomasi": DescribeDiplomacy(sb, country); break;
            case "kriz": DescribeCrises(sb, country); break;
            case "savas": DescribeWars(sb, country); break;
            case "arabulucu": DescribeMediation(sb, country); break;
            case "baris": DescribePeaceTable(sb, country); break;
            case "ordu": DescribeArmy(sb, country); break;
            case "insaat": DescribeConstruction(sb, country); break;
            default: DescribeArea(sb, country, _area); break;
        }
        _policies.Text = sb.ToString().TrimEnd('\n');
    }

    /// <summary>The player's one-off actions (§6.11): a crackdown, a concession to each elite, with cost and cool-down.</summary>
    private void DescribeActions(StringBuilder sb, int country)
    {
        var pol = World.Politics;
        string faint = InkFaint.ToHtml(false);
        string Choice(ActionDef a, int elite, string label)
        {
            string key = elite >= 0 ? $"{a.Key}:{PoliticsDefinition.EliteKey((EliteKind)elite)}" : a.Key;
            int wait = pol.ActionDay(country, a.Index, elite) + a.Cooldown - World.Day;
            if (_pendingPolicies.Contains("action:" + key)) return $"[color=#{faint}]{label} (sırada)[/color]";
            if (wait > 0) return $"[color=#{faint}]{label} ({wait} gün)[/color]";
            return $"[url=action:{key}]{label}[/url]";
        }
        foreach (var a in _politics.Actions)
        {
            sb.Append($"  {T(a.Key, a.NameTr)}");
            if (a.Cost > 0) sb.Append($" [color=#{faint}]%{Dec(a.Cost)}[/color]");
            if (!a.TargetsElite)
            {
                sb.Append(": ").Append(Choice(a, -1, "uygula")).Append('\n');
                continue;
            }
            var elites = Enum.GetValues<EliteKind>().Where(k => pol.HasElite(country, k)).OrderByDescending(k => pol.ElitePower(country, k));
            sb.Append(": ").Append(string.Join(" · ", elites.Select(k => Choice(a, (int)k, EliteNames[k])))).Append('\n');
        }
    }

    /// <summary>The player takes over a country: its AI leader stands down, the player decides instead.</summary>
    private void ChoosePlayer(int country)
    {
        if (country < 0 || !Def.Countries[country].Playable) return;
        _player = country;
        _sim.SetBrain(country, null);
        _agendaEvents = World.Events.Total; // notes from now on
        RefreshUnits();
        ShowSelection();
        RefreshMapMode();
        UpdateAgenda();
    }

    /// <summary>The latest decisions of all governments, newest first, in a dry wire style.</summary>
    private void ShowNews()
    {
        if (World.Events.Total == _newsSeen) return;
        _newsSeen = World.Events.Total;
        var sb = new StringBuilder();
        sb.Append(T("news", "Son kararlar")).Append('\n');
        if (World.Events.Total == 0) sb.Append($"[color=#{InkFaint.ToHtml(false)}]Henüz yok.[/color]");
        // other countries' building sites would crowd out their politics
        foreach (var e in World.Events.Recent(200).Where(e => e.Kind < EventKind.BuildingStarted || e.Country == _player).Take(5))
            sb.Append($"{ShortDate(Def.StartDate.AddDays(e.Day))} · {Esc(CountryName(e.Country))}: {EventText(e)}\n");
        _news.Text = sb.ToString().TrimEnd('\n');
    }

    private string EventText(WorldEvent e) => e.Kind switch
    {
        EventKind.PolicyEnacted or EventKind.PolicyRepealed => PolicyChangeText(e),
        EventKind.BillSubmitted => PolicyChanges.Parse(e.Subject).Bloc is { } bloc
            ? $"{Esc(BlocName(e.Country, bloc))} kanun teklifi verdi: {ChangeName(e.Subject)}"
            : $"tasarı meclise sunuldu: {ChangeName(e.Subject)}",
        EventKind.BillPassed => $"meclis kabul etti, onay bekliyor: {ChangeName(e.Subject)}{ProposedBy(e.Country, e.Subject)}",
        EventKind.BillRejected => $"meclis reddetti: {ChangeName(e.Subject)}{ProposedBy(e.Country, e.Subject)}",
        EventKind.BillVetoed => $"veto edildi: {ChangeName(e.Subject)}{ProposedBy(e.Country, e.Subject)}",
        EventKind.BillBlocked => $"{Esc(_politics.For(e.Country)?.Institutions.Council?.NameTr ?? "konsey")} durdurdu: {ChangeName(e.Subject)}",
        EventKind.CourtAnnulled => $"mahkeme iptal etti: {ChangeName(e.Subject)}",
        EventKind.Election => $"seçimde {Esc(BlocName(e.Country, e.Subject))} birinci",
        EventKind.GovernmentChanged => $"iktidar değişti, {Esc(BlocName(e.Country, e.Subject))} göreve başladı",
        EventKind.ActionTaken => ActionText(e.Subject),
        EventKind.Coup => $"{EliteWho(e.Subject)} yönetime el koydu",
        EventKind.CoupFailed => $"{EliteWho(e.Subject)} içinden darbe girişimi bastırıldı",
        EventKind.Revolution => e.Subject == "" ? "kitlesel gösteriler hükümeti devirdi"
            : $"kitlesel gösteriler hükümeti devirdi, {Esc(BlocName(e.Country, e.Subject))} yönetimi devraldı",
        EventKind.Statement or EventKind.AidChanged or EventKind.SanctionImposed or EventKind.SanctionLifted or EventKind.TreatyProposed
            or EventKind.TreatySigned or EventKind.TreatyRefused or EventKind.TreatyBroken or EventKind.EuVeto => ForeignEventText(e),
        EventKind.Address or EventKind.PromiseKept or EventKind.PromiseBroken or EventKind.OperationExposed => SpeechEventText(e),
        >= EventKind.BuildingStarted => BuildingEventText(e),
        >= EventKind.UnitRaised => ArmyEventText(e),
        >= EventKind.WarDeclared => WarEventText(e),
        >= EventKind.CrisisStarted => CrisisEventText(e),
        _ => e.Subject,
    };

    private string PolicyChangeText(WorldEvent e)
    {
        var (key, level, _) = PolicyChanges.Parse(e.Subject);
        string by = ProposedBy(e.Country, e.Subject);
        if (_politics.FindPolicy(key) is not { } p) return Esc(e.Subject);
        if (p.IsSwitch) return $"{Esc(p.NameTr)} {(level > 0 ? "yürürlüğe girdi" : "kaldırıldı")}{by}";
        return $"{Esc(p.NameTr)} {(e.Kind == EventKind.PolicyEnacted ? "artırıldı" : "azaltıldı")}: {Esc(LevelName(p, Math.Clamp(level, 0, p.Levels.Count - 1)))}{by}";
    }

    private static string EliteWho(string key)
        => Enum.TryParse<EliteKind>(key, ignoreCase: true, out var k) ? EliteNames[k].ToLowerInvariant() switch
        {
            "ordu" => "ordu",
            "güvenlik" => "güvenlik güçleri",
            var s => s,
        } : key;

    private string ActionText(string subject)
    {
        var parts = subject.Split(':');
        var a = _politics.FindAction(parts[0]);
        if (a is null) return subject;
        if (parts.Length > 1 && Enum.TryParse<EliteKind>(parts[1], ignoreCase: true, out var k))
            return $"{EliteNames[k].ToLowerInvariant()} için ödün verildi";
        return a.Key == "repression" ? "gösteriler bastırıldı" : a.NameTr.ToLowerInvariant();
    }

    private string BlocName(int country, string key) => _politics.For(country)?.Blocs.FirstOrDefault(b => b.Key == key)?.NameTr ?? key;

    /// <summary>Next and last election of a country (§6.10), with the true votes where the result was bent.</summary>
    private void DescribeElections(StringBuilder sb, int country)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        if (def.Election is not { } rule)
        {
            sb.Append($"{T("election", "Seçim")}: yapılmıyor\n\n");
            return;
        }
        string faint = InkFaint.ToHtml(false);
        sb.Append($"{T("election", "Sonraki seçim")}: {FormatDate(Def.StartDate.AddDays(pol.NextElectionDay(country)))}");
        if (!rule.Decides) sb.Append($" [color=#{faint}](lideri belirlemez)[/color]");
        sb.Append('\n');
        if (pol.LastElection(country) is { } r)
        {
            string Shares(IReadOnlyList<double> v) => string.Join(" · ", def.Blocs.Select((b, i) => $"{Esc(b.NameTr)}\u00A0%{Percent(v[i])}"));
            sb.Append($"Son seçim, {FormatDate(Def.StartDate.AddDays(r.Day))}: katılım %{Percent(r.Turnout)}\n");
            sb.Append($"  {Shares(r.Announced)}\n");
            if (r.Votes.Zip(r.Announced).Any(x => Math.Abs(x.First - x.Second) >= 0.01))
                sb.Append($"  [color=#{faint}]{T("announced_result", "gerçek oylar")}: {Shares(r.Votes)}[/color]\n");
            if (r.Changed) sb.Append("  İktidar el değiştirdi.\n");
        }
        sb.Append('\n');
    }

    /// <summary>"Yok" and the policy's name in force for a switch, the level's name otherwise.</summary>
    private static string LevelName(Policy p, int level) => p.Levels[level].NameTr;

    /// <summary>A change as the news names it: "Akaryakıt sübvansiyonu", "Akaryakıt sübvansiyonunun kaldırılması", "Asgari ücret: Yüksek".</summary>
    private string ChangeName(string subject)
    {
        var (key, level, _) = PolicyChanges.Parse(subject);
        if (_politics.FindPolicy(key) is not { } p) return Esc(key);
        if (p.IsSwitch) return Esc(level > 0 ? p.NameTr : $"{p.NameTr} (kaldırma)");
        return Esc(p.LabelTr(Math.Clamp(level, 0, p.Levels.Count - 1)));
    }

    /// <summary>The bloc that proposed a change, for the news: " (Sol önerisi)".</summary>
    private string ProposedBy(int country, string subject)
        => PolicyChanges.Parse(subject).Bloc is { } bloc ? $" ({Esc(BlocName(country, bloc))} önerisi)" : "";

    /// <summary>
    /// The policies of one area: each with its levels; the player picks one to propose (§6.13).
    /// Read only (no level links) where the panel takes no clicks, as in the right panel.
    /// </summary>
    private void DescribeArea(StringBuilder sb, int country, string area, bool readOnly = false)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        string faint = InkFaint.ToHtml(false);
        foreach (var p in _politics.Policies.Where(p => p.Area == area))
        {
            int level = pol.PolicyLevel(country, p.Index);
            var bill = pol.PendingBill(country, p.Index);
            int wait = pol.PolicyChangedDay(country, p.Index) + PoliticsTable.PolicyCooldownDays - World.Day;
            bool queued = country == _player && _pendingPolicies.Contains(p.Key);
            bool free = !readOnly && country == _player && bill is null && wait <= 0 && !queued;
            string route = Legislatures.RouteOf(def, p) switch { Route.Law => "kanun", Route.Consultation => "danışma", _ => "kararname" };
            sb.Append($"[url=policy:{p.Key}]{Esc(p.NameTr)}[/url] [color=#{faint}]{T(route == "kanun" ? "law" : route == "danışma" ? "consultation" : "decree", route)}[/color]\n  ");
            sb.Append(string.Join(" · ", Enumerable.Range(0, p.Levels.Count).Select(i =>
            {
                string name = Esc(LevelName(p, i));
                if (p.Levels[i].Cost > 0) name += $" %{Dec(p.Levels[i].Cost)}";
                if (i == level) return $"[u]{name}[/u]";
                return free ? $"[url=level:{p.Key}:{i}][color=#{faint}]{name}[/color][/url]" : $"[color=#{faint}]{name}[/color]";
            })));
            string state = queued ? "sırada"
                : bill is not null ? BillState(country, bill)
                : wait > 0 ? $"{wait} gün değişemez" : "";
            if (state != "") sb.Append($"\n  [color=#{faint}]{state}[/color]");
            sb.Append('\n');
        }
    }

    /// <summary>Where a bill stands: "→ Yüksek: mecliste, oylamaya 12 gün".</summary>
    private string BillState(int country, Bill bill)
    {
        var p = _politics.Policies[bill.Policy];
        int days = Math.Max(0, bill.Due - World.Day);
        string where = bill.Stage == BillStage.Assent ? $"onay bekliyor, {days} gün"
            : bill.Route switch
            {
                Route.Law => $"mecliste, oylamaya {days} gün",
                Route.Consultation => $"görüşülüyor, {days} gün",
                _ => $"kararname, {days} gün",
            };
        string by = bill.Proposer >= 0 ? $", {Esc(_politics.For(country)!.Blocs[bill.Proposer].NameTr)} önerisi" : "";
        return $"→ {Esc(LevelName(p, bill.Level))}: {where}{by}";
    }

    /// <summary>The country's legislature (§6.13): powers, seats, vetoes, bills on their way and the latest votes.</summary>
    private void DescribeLegislature(StringBuilder sb, int country)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        var inst = def.Institutions;
        var leg = inst.Legislature;
        string faint = InkFaint.ToHtml(false);
        if (leg.Role == LegislatureRole.None)
            sb.Append($"{T("legislature", "Meclis")}: çalışmıyor. Bütün kararlar {T("decree", "kararnameyle")} alınır.\n");
        else
        {
            sb.Append($"{T("legislature", Esc(leg.NameTr))}, {leg.Seats} sandalye. ");
            sb.Append(leg.Role == LegislatureRole.Full ? "Kanunları oylar." : "Görüş bildirir, kanunları engelleyemez.").Append('\n');
            var seats = pol.Seats(country);
            if (seats.Count == def.Blocs.Count && seats.Count > 0)
            {
                int government = pol.GovernmentBloc(country), total = seats.Sum();
                foreach (int b in Enumerable.Range(0, seats.Count).OrderByDescending(b => seats[b]))
                    sb.Append($"  {Esc(def.Blocs[b].NameTr)}: {seats[b]}{(b == government ? $" [color=#{faint}](iktidar)[/color]" : "")}\n");
                string system = leg.System switch
                {
                    ElectoralSystem.Majoritarian => "çoğunluk sistemi",
                    ElectoralSystem.Mixed => "karma sistem",
                    _ => leg.Threshold > 0 ? $"nispi temsil, baraj %{Percent(leg.Threshold)}" : "nispi temsil",
                };
                sb.Append($"[color=#{faint}]Çoğunluk {total / 2 + 1} sandalye · {system}[/color]\n");
            }
        }
        if (inst.VetoOverride is { } over)
            sb.Append(over >= 1 ? $"{T("veto", "Veto")}: yürütme meclisin kanunlarını reddedebilir; meclis bunu aşamaz.\n"
                : $"{T("veto", "Veto")}: yürütme reddedebilir; meclis %{Percent(over)} ile aşar.\n");
        if (inst.Council is { } council)
            sb.Append($"{T("council", Esc(council.NameTr))}: kanunları kendi görüşüne göre denetler.\n");
        if (leg.Role != LegislatureRole.None)
            sb.Append($"{T("court", "Mahkemeler")}: hakları kısan değişiklikleri iptal edebilir (bağımsızlık %{Percent(pol.Settings(country).Courts)}).\n");

        sb.Append('\n').Append(T("bills", "Gündemdeki tasarılar")).Append('\n');
        var bills = pol.Bills(country);
        if (bills.Count == 0) sb.Append($"[color=#{faint}]  Yok.[/color]\n");
        foreach (var bill in bills)
        {
            sb.Append($"  {Esc(_politics.Policies[bill.Policy].NameTr)} {BillState(country, bill)}");
            if (country == _player && bill.Stage == BillStage.Assent)
                sb.Append(_pendingPolicies.Contains($"veto:{bill.Id}") ? $" [color=#{faint}](sırada)[/color]" : $" · [url=veto:{bill.Id}]veto et[/url]");
            sb.Append('\n');
        }
        var votes = World.Events.All.Where(e => e.Country == country && e.Kind is EventKind.BillPassed or EventKind.BillRejected
            or EventKind.BillVetoed or EventKind.BillBlocked or EventKind.CourtAnnulled).TakeLast(4).Reverse().ToList();
        if (votes.Count > 0)
        {
            sb.Append('\n').Append("Son kararlar\n");
            foreach (var e in votes) sb.Append($"  [color=#{faint}]{ShortDate(Def.StartDate.AddDays(e.Day))}[/color] {EventText(e)}\n");
        }
    }

    private void TogglePolicy(string meta)
    {
        if (meta.StartsWith("play:"))
        {
            ChoosePlayer(int.Parse(meta["play:".Length..], CultureInfo.InvariantCulture));
            return;
        }
        if (meta.StartsWith("action:") && _player >= 0)
        {
            TakeAction(meta);
            return;
        }
        if (UnitClick(meta) || ForeignClick(meta) || SpeechClick(meta) || OperationClick(meta) || CrisisClick(meta) || WarClick(meta) || ArmyClick(meta) || BuildingClick(meta)) return;
        if (meta.StartsWith("area:"))
        {
            _area = meta["area:".Length..];
            _tip.Visible = false;
            ShowPolicies();
            return;
        }
        int country = _player;
        if (country < 0) return;
        if (meta.StartsWith("veto:"))
        {
            if (_pendingPolicies.Contains(meta)) return;
            _sim.Commands.Submit(country, new VetoBill(int.Parse(meta["veto:".Length..], CultureInfo.InvariantCulture)));
            _pendingPolicies.Add(meta);
            ShowPolicies();
            return;
        }
        if (!meta.StartsWith("level:")) return;
        var parts = meta["level:".Length..].Split(':');
        if (_politics.FindPolicy(parts[0]) is not { } policy || _pendingPolicies.Contains(policy.Key)) return;
        if (!World.Politics.CanChangePolicy(country, policy.Index, World.Day) || World.Politics.PendingBill(country, policy.Index) is not null) return;
        _sim.Commands.Submit(country, new SetPolicy(policy.Key, int.Parse(parts[1], CultureInfo.InvariantCulture)));
        _pendingPolicies.Add(policy.Key);
        ShowPolicies();
    }

    private void TakeAction(string meta)
    {
        int country = _player;
        var parts = meta["action:".Length..].Split(':');
        if (country != _player || _pendingPolicies.Contains(meta) || _politics.FindAction(parts[0]) is not { } action) return;
        EliteKind? elite = parts.Length > 1 && Enum.TryParse<EliteKind>(parts[1], ignoreCase: true, out var k) ? k : null;
        if (!World.Politics.CanTakeAction(country, action.Index, elite is { } e ? (int)e : -1, World.Day)) return;
        _sim.Commands.Submit(country, new TakeAction(action.Key, elite));
        _pendingPolicies.Add(meta);
        ShowPolicies();
    }

    /// <summary>Province and country names, and the country's population: always shown above the tabs.</summary>
    private string Header(int id)
    {
        int owner = World.Provinces.Owner(id);
        string kind = Def.Countries[owner].Kind switch
        {
            CountryKind.DeFacto => " (tanınmamış fiili devlet)",
            CountryKind.OffMap => " (harita dışı)",
            CountryKind.Power => " (büyük güç)",
            _ => "",
        };
        string line = Esc(CountryName(owner)) + kind;
        if (World.Society.Has(owner)) line += $" · {People(World.Society.Population(owner))}";
        return $"{Esc(Def.Province(id).Name)}\n{line}";
    }

    private void DescribeProvince(StringBuilder sb, int id)
    {
        var p = Def.Province(id);
        var state = World.Provinces;
        int owner = state.Owner(id);
        sb.Append($"Alan: {Thousands(p.AreaKm2)} km²\n");
        var people = World.Society;
        if (people.Has(owner))
        {
            double pop = people.ProvincePopulation(id);
            sb.Append($"{T("population", "Nüfus")}: {People(pop)}");
            if (pop > 0) sb.Append($", kentli %{Percent(people.ProvinceUrban(id) / pop)}");
            sb.Append('\n');
            if (pop > 0 && World.Politics.Has(owner))
                sb.Append($"{T("approval", "Lidere onay")}\u00A0%{Percent(people.ProvinceApproval(id))}\n");
            if (pop > 0) sb.Append($"{T("province_trust", "Hükümete güven")}\u00A0%{Percent(people.ProvinceMean(id, Opinion.Trust))}\n");
            if (pop > 0 && World.Politics.Has(owner))
                sb.Append($"{T("protest", "Protesto")}: {ProtestLevel(people.ProvinceProtest(id))}\n");
            var groups = _society.For(owner)!.Identities;
            if (groups.Count > 0)
            {
                sb.Append(T("identity", "Kimlik")).Append('\n');
                for (int g = 0; g < groups.Count; g++)
                {
                    double share = people.ProvinceIdentityShare(id, g);
                    if (share >= 0.01) sb.Append($"  {Esc(groups[g].NameTr)}\u00A0%{Percent(share)}\n");
                }
            }
        }
        DescribeBuildingsIn(sb, id);
        DescribeUnitsIn(sb, id);
        int occupier = state.Occupier(id);
        if (occupier != MapDefinition.None)
        {
            sb.Append($"{T("occupation", "İşgal")}: {Esc(CountryName(occupier))}, %{state.OccupiedShare(id) * 100:0}\n");
            // the note describes the starting situation only
            if (p.OccupationNote is not null && occupier == p.StartOccupier) sb.Append($"  {Esc(p.OccupationNote)}\n");
        }
        if (p.PowerCenter != MapDefinition.None)
        {
            var pc = Def.PowerCenters[p.PowerCenter];
            string level = pc.Level switch
            {
                PowerCenterLevel.SemiIndependent => "yarı bağımsız rakip",
                PowerCenterLevel.StrongAutonomy => "güçlü özerk",
                _ => "zayıf özerk",
            };
            sb.Append($"{T("power_center", "Güç merkezi")}: {Esc(pc.Name)} ({level})\n");
        }
    }

    private static readonly Dictionary<RegimeLabel, string> RegimeNames = new()
    {
        [RegimeLabel.Democracy] = "demokrasi",
        [RegimeLabel.FlawedDemocracy] = "kusurlu demokrasi",
        [RegimeLabel.CompetitiveAuthoritarian] = "rekabetçi otoriter",
        [RegimeLabel.ClosedAuthoritarian] = "kapalı otoriter",
        [RegimeLabel.MilitaryAuthoritarian] = "askerî otoriter",
        [RegimeLabel.TheocraticAuthoritarian] = "teokratik otoriter",
        [RegimeLabel.ConstitutionalMonarchy] = "anayasal monarşi",
        [RegimeLabel.LimitedMonarchy] = "sınırlı monarşi",
        [RegimeLabel.AbsoluteMonarchy] = "mutlak monarşi",
    };

    private static readonly Dictionary<EliteKind, string> EliteNames = new()
    {
        [EliteKind.Army] = "Ordu",
        [EliteKind.Security] = "Güvenlik",
        [EliteKind.Business] = "İş dünyası",
        [EliteKind.Clergy] = "Din kurumu",
        [EliteKind.Party] = "İktidar partisi",
        [EliteKind.Tribes] = "Aşiretler",
        [EliteKind.Unions] = "Sendikalar",
    };

    /// <summary>Regime, leader and elites (TASARIM.md §6.6).</summary>
    private void DescribeGovernment(StringBuilder sb, int country)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        var r = pol.Settings(country);
        sb.Append($"{T("regime", "Rejim")}: {RegimeNames[pol.Label(country)]}\n");
        sb.Append($"  {T("regime_settings", "seçim")}\u00A0%{Percent(r.Elections)} · basın\u00A0%{Percent(r.Press)}");
        sb.Append($" · yargı\u00A0%{Percent(r.Courts)} · koalisyon\u00A0%{Percent(r.Coalition)}\n\n");
        var leader = pol.LeaderOf(country)!;
        int age = leader.AgeAtStart + World.Day / 365;
        sb.Append($"{T("leader", "Lider")}: {Esc(def.TitleTr)} {Esc(leader.Name)}, {age}");
        if (World.Events.All.LastOrDefault(e => e.Country == country && e.Kind is EventKind.Coup or EventKind.Revolution or EventKind.GovernmentChanged)
            is { Kind: EventKind.Coup }) sb.Append(" (askerî yönetim)");
        sb.Append('\n');
        sb.Append($"  {Leanings(leader.Ideology[0], leader.Ideology[1], leader.Ideology[2])}\n");
        sb.Append($"  {T("conviction", "inanç")}\u00A0%{Percent(leader.Conviction)}");
        sb.Append(country == _player ? " · yönetimde sen varsın\n" : " · yapay zekâ yönetiyor\n");
        DescribePersonality(sb, leader);
        DescribeCredibility(sb, country);
        sb.Append('\n');
        DescribeElections(sb, country);
        DescribeStability(sb, country);
        string faint = InkFaint.ToHtml(false);
        sb.Append(T("elites", "Elitler")).Append('\n');
        foreach (var k in Enum.GetValues<EliteKind>().Where(k => pol.HasElite(country, k)).OrderByDescending(k => pol.ElitePower(country, k)))
        {
            double loyalty = pol.EliteLoyalty(country, k), target = Stability.LoyaltyTarget(World, country, k);
            string trend = target > loyalty + 0.02 ? " ↑" : target < loyalty - 0.02 ? " ↓" : "";
            sb.Append($"  {EliteNames[k]}: güç\u00A0%{Percent(pol.ElitePower(country, k))} · {T("loyalty", "sadakat")}\u00A0%{Percent(loyalty)}{trend}\n");
            var why = Stability.Reasons(World, country, k).Where(r => Math.Abs(r.Effect) >= 0.01).Take(3)
                .Select(r => $"{Esc(r.LabelTr)} {(r.Effect > 0 ? "+" : "−")}{Percent(Math.Abs(r.Effect))}").ToList();
            if (why.Count > 0) sb.Append($"    [color=#{faint}]{string.Join(" · ", why)}[/color]\n");
        }
        DescribeMemory(sb, country);

        var mine = World.Events.All.Where(e => e.Country == country).Reverse().Take(5).ToList();
        if (mine.Count == 0) return;
        sb.Append('\n').Append(T("decisions", "Kararları")).Append('\n');
        foreach (var e in mine)
        {
            string why = e.Motive switch
            {
                Motive.Support => " — destek için",
                Motive.Conviction => " — inancı gereği",
                Motive.Budget => " — bütçe için",
                Motive.Power => " — iktidarını korumak için",
                Motive.Experience => " — deneyimine dayanarak",
                Motive.Standing => " — dış itibarı için",
                Motive.Promise => " — sözünü tutmak için",
                Motive.Pressure => " — dış baskı",
                Motive.Security => " — güvenlik için",
                _ => "",
            };
            sb.Append($"  {FormatDate(Def.StartDate.AddDays(e.Day))}: {EventText(e)}[color=#{InkFaint.ToHtml(false)}]{why}[/color]\n");
        }
    }

    // Each trait's word at its low and high end (§6.12), in LeaderTraits order.
    private static readonly (string Low, string High, string Name)[] TraitWords =
    [
        ("temkinli", "gözü kara", "risk"),
        ("elitçi", "popülist", "halk"),
        ("aceleci", "sabırlı", "sabır"),
        ("savurgan", "tutumlu", "tutum"),
        ("güvenen", "kuruntulu", "kuşku"),
        ("bağışlayıcı", "kinci", "kin"),
    ];

    /// <summary>Two words for the leader's strongest traits, then every trait (§6.12).</summary>
    private void DescribePersonality(StringBuilder sb, Leader leader)
    {
        var t = leader.Traits;
        var words = Enumerable.Range(0, LeaderTraits.Count).Where(i => Math.Abs(t[i] - 0.5) >= 0.15)
            .OrderByDescending(i => Math.Abs(t[i] - 0.5)).ThenBy(i => i).Take(2)
            .Select(i => t[i] > 0.5 ? TraitWords[i].High : TraitWords[i].Low).ToList();
        string label = words.Count > 0 ? string.Join(", ", words) : "ölçülü";
        sb.Append($"  {T("personality", "kişilik")}: {label}\n");
        string all = string.Join(" · ", Enumerable.Range(0, LeaderTraits.Count).Select(i => $"{TraitWords[i].Name}\u00A0%{Percent(t[i])}"));
        sb.Append($"    [color=#{InkFaint.ToHtml(false)}]{all}[/color]\n");
    }

    /// <summary>What the leader remembers most: grudges and lessons, as short hints (§6.12).</summary>
    private void DescribeMemory(StringBuilder sb, int country)
    {
        int day = World.Day;
        var strongest = World.Memory.Of(country)
            .Select(m => (m, weight: m.Strength(day) * (m.Kind == MemoryKind.Distrust ? m.Value : Math.Abs(m.Value) * 2)))
            .Where(x => x.weight >= 0.05).OrderByDescending(x => x.weight).ThenBy(x => x.m.Subject, StringComparer.Ordinal).Take(3).ToList();
        if (strongest.Count == 0) return;
        sb.Append('\n').Append(T("memory", "Hafıza")).Append('\n');
        foreach (var (m, _) in strongest)
        {
            string text = m.Kind == MemoryKind.Distrust && Enum.TryParse<EliteKind>(m.Subject, true, out var k)
                ? $"Güvenmiyor: {EliteNames[k]} ({Esc(m.LabelTr)})"
                : Esc(m.LabelTr);
            sb.Append($"  [color=#{InkFaint.ToHtml(false)}]{text}[/color]\n");
        }
    }

    /// <summary>Protest and the yearly risks of losing power, with the odds (§6.11).</summary>
    private void DescribeStability(StringBuilder sb, int country)
    {
        var risk = Stability.Current(World, country);
        sb.Append($"{T("protest", "Protesto")}: {ProtestLevel(World.Society.MeanProtest(country))}\n");
        sb.Append($"{T("coup_risk", "Darbe riski")}: {RiskLevel(risk.Coup)} · {T("revolution_risk", "devrim riski")}: {RiskLevel(risk.Revolution)}\n\n");
    }

    /// <summary>A share of people in the streets in words, with the number.</summary>
    private static string ProtestLevel(double share) => share switch
    {
        < 0.005 => "sakin",
        < 0.02 => $"küçük gösteriler (%{Dec(share * 100)})",
        < 0.05 => $"büyük gösteriler (%{Dec(share * 100)})",
        _ => $"kitlesel gösteriler (%{Dec(share * 100)})",
    };

    /// <summary>A yearly chance in words, with the number.</summary>
    private static string RiskLevel(double yearly) => yearly switch
    {
        < 0.005 => "yok",
        < 0.05 => $"düşük (yılda %{Dec(yearly * 100)})",
        < 0.20 => $"orta (yılda %{Percent(yearly)})",
        _ => $"yüksek (yılda %{Percent(yearly)})",
    };

    /// <summary>The country's adults along each axis (the "views" of TASARIM.md §6.1) and their lasting traits (§6.2).</summary>
    private void DescribePeople(StringBuilder sb, int country)
    {
        var people = World.Society;
        var def = _society.For(country)!;
        string View(SocietyAxis axis, string[] labels)
        {
            Span<double> sums = stackalloc double[people.AxisSize(country, axis)];
            people.Aggregate(country, axis, sums);
            double total = 0;
            foreach (double v in sums) total += v;
            var parts = new string[labels.Length];
            for (int i = 0; i < labels.Length; i++) parts[i] = $"{labels[i]}\u00A0%{Percent(sums[i] / total)}";
            return string.Join(" · ", parts);
        }
        sb.Append(T("adults", "Yetişkinler")).Append('\n');
        sb.Append("  Yaş: ").Append(View(SocietyAxis.Age, ["18–29", "30–44", "45–64", "65+"])).Append('\n');
        sb.Append("  ").Append(T("education", "Eğitim")).Append(": ").Append(View(SocietyAxis.Education, ["düşük", "orta", "yüksek"])).Append('\n');
        sb.Append("  ").Append(T("settlement", "Yerleşim")).Append(": ").Append(View(SocietyAxis.Settlement, ["kentli", "kırsal"])).Append('\n');
        if (def.Identities.Count > 0)
            sb.Append("  ").Append(T("identity", "Kimlik")).Append(": ").Append(View(SocietyAxis.Identity, def.Identities.Select(g => Esc(g.NameTr)).ToArray())).Append('\n');
        sb.Append('\n');
        RegionDefaultNote(sb, def);
        sb.Append("Eğilim: ").Append(Leanings(people.Mean(country, Opinion.Economy),
            people.Mean(country, Opinion.Values), people.Mean(country, Opinion.Authority))).Append('\n');
        var weights = new double[people.IssueCount(country)];
        people.Demands(country, weights);
        sb.Append(T("priorities", "Öncelik")).Append('\n');
        foreach (int i in Enumerable.Range(0, weights.Length).OrderByDescending(i => weights[i]).Take(5))
            sb.Append($"  {Esc(def.Opinion.Issues[i].NameTr)}\u00A0%{Percent(weights[i])}\n");
        Span<double> media = stackalloc double[CountryOpinion.ChannelCount];
        people.MediaMix(country, media);
        sb.Append($"{T("media", "Haber")}: TV\u00A0%{Percent(media[0])} · sosyal medya\u00A0%{Percent(media[1])}");
        sb.Append($" · basın\u00A0%{Percent(media[2])} · çevre\u00A0%{Percent(media[3])}\n");
        DescribeInformationSpace(sb, country);
    }

    private void RegionDefaultNote(StringBuilder sb, CountrySociety def)
    {
        if (def.Opinion.RegionDefault is not null)
            sb.Append($"[color=#{InkFaint.ToHtml(false)}]Görüşler: [/color]").Append(T("region_default", "bölge varsayılanı")).Append("\n\n");
    }

    /// <summary>Approval and why, trust, activism and vote intention (§6.7).</summary>
    private void DescribeOpinion(StringBuilder sb, int country)
    {
        var people = World.Society;
        var def = _society.For(country)!;
        bool groups = def.Identities.Count > 0 && def.Opinion.RegionDefault is null; // regional defaults treat every group alike
        RegionDefaultNote(sb, def);
        if (World.Politics.Has(country))
        {
            double now = people.MeanApproval(country);
            double target = PublicOpinion.Target(World, country, Stat.Approval, CellSelector.All);
            sb.Append($"{T("approval", "Lidere onay")}\u00A0%{Percent(now)}");
            if (Math.Abs(target - now) >= 0.005) sb.Append($" → %{Percent(target)}");
            sb.Append('\n');
            if (groups) Groups(sb, by => people.MeanApprovalBy(country, SocietyAxis.Identity, by), def);
            var reasons = PublicOpinion.Reasons(World, country, Stat.Approval, CellSelector.All).Where(r => Math.Abs(r.Effect) >= 0.005).Take(5).ToList();
            if (reasons.Count > 0)
            {
                sb.Append("  ").Append(T("reasons", "Nedenler")).Append('\n');
                foreach (var r in reasons) sb.Append($"    {Esc(r.LabelTr)}\u00A0{Points(r.Effect)}\n");
            }
            sb.Append('\n');
        }
        sb.Append($"{T("trust", "Hükümete güven")}\u00A0%{Percent(people.Mean(country, Opinion.Trust))}\n");
        if (groups) Groups(sb, by => people.MeanBy(country, SocietyAxis.Identity, Opinion.Trust, by), def);
        sb.Append($"{T("activism", "Aktivizm")}\u00A0%{Percent(people.Mean(country, Opinion.Activism))}\n");

        var blocs = World.Politics.Has(country) ? _politics.For(country)!.Blocs : [];
        if (blocs.Count > 0)
        {
            sb.Append('\n').Append(T("vote_intention", "Oy niyeti")).Append('\n');
            for (int i = 0; i < blocs.Count; i++)
            {
                string role = i == World.Politics.GovernmentBloc(country) ? " (iktidar)" : "";
                sb.Append($"  {Esc(blocs[i].NameTr)}{role}\u00A0%{Percent(people.MeanSupport(country, i))}\n");
            }
        }
    }

    /// <summary>One line per identity group with the value <paramref name="fill"/> puts in its slot.</summary>
    private static void Groups(StringBuilder sb, Action<double[]> fill, CountrySociety def)
    {
        var by = new double[Cells.MaxIdentities];
        fill(by);
        sb.Append("  ").Append(string.Join(" · ", def.Identities.Select((g, i) => $"{Esc(g.NameTr)}\u00A0%{Percent(by[i])}"))).Append('\n');
    }

    /// <summary>Three ideology axes in words, each explaining its own axis.</summary>
    private string Leanings(double economy, double values, double authority)
        => string.Join(" · ",
            T("economy", Lean(economy, "devletçi", "piyasacı", "ekonomide")),
            T("values", Lean(values, "geleneksel", "seküler", "değerlerde")),
            T("authority", Lean(authority, "otoriter", "özgürlükçü", "otoritede")));

    /// <summary>A change in points: "+3", "−2".</summary>
    private static string Points(double v)
    {
        int p = (int)Math.Round(v * 100);
        return p > 0 ? $"+{p}" : p < 0 ? $"−{-p}" : "0";
    }

    /// <summary>An axis average in words: "ortada", "hafif devletçi", "belirgin seküler", "güçlü otoriter".</summary>
    private static string Lean(double v, string negative, string positive, string axisLocative)
    {
        double a = Math.Abs(v);
        if (a < 0.05) return $"{axisLocative}\u00A0ortada";
        string side = v < 0 ? negative : positive;
        return a < 0.2 ? $"hafif\u00A0{side}" : a < 0.45 ? $"belirgin\u00A0{side}" : $"güçlü\u00A0{side}";
    }

    private static string Percent(double share) => Math.Round(share * 100).ToString(CultureInfo.InvariantCulture);

    /// <summary>One decimal, Turkish style: "3,7".</summary>
    private static string Dec(double v) => v.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');

    /// <summary>The economy (§6.9): where it stands, where it started, and the budget.</summary>
    private void DescribeEconomy(StringBuilder sb, int country)
    {
        var eco = World.Economy;
        var e = eco.Of(country);
        var s = eco.Start(country);
        string faint = InkFaint.ToHtml(false);
        string Was(double start, double now) => Math.Abs(now - start) < 0.05 ? "" : $" [color=#{faint}](başta %{Dec(start)})[/color]";
        string gdp = e.Gdp >= 1000 ? $"{Dec(e.Gdp / 1000)} trilyon $" : $"{Math.Round(e.Gdp).ToString(CultureInfo.InvariantCulture)} milyar $";
        double perPerson = World.Society.Has(country) ? eco.GdpPerPerson(country, World.Society.Population(country)) : 0;
        sb.Append($"{T("gdp", "GSYİH")}: {gdp}");
        if (perPerson > 0) sb.Append($" · kişi başı {Thousands(perPerson)} $");
        sb.Append('\n');
        sb.Append($"{T("growth", "Büyüme")}: %{Dec(e.Growth)}{Was(s.Growth, e.Growth)}\n");
        sb.Append($"{T("inflation", "Enflasyon")}: %{Dec(e.Inflation)}{Was(s.Inflation, e.Inflation)}\n");
        sb.Append($"{T("unemployment", "İşsizlik")}: %{Dec(e.Unemployment)}{Was(s.Unemployment, e.Unemployment)}");
        sb.Append($" · gençlerde %{Dec(eco.YouthUnemployment(country))}\n\n");

        sb.Append(T("budget", "Bütçe")).Append(" (GSYİH'ye oranla)\n");
        sb.Append($"  gelir %{Dec(s.Revenue)} · harcama %{Dec(e.Deficit + s.Revenue - e.PolicyCost)} · politikalar %{Dec(e.PolicyCost)}\n");
        string balance = e.Deficit >= 0 ? $"{T("deficit", "açık")} %{Dec(e.Deficit)}" : $"{T("deficit", "fazla")} %{Dec(-e.Deficit)}";
        sb.Append($"  {balance} · {T("debt", "borç")} %{Dec(e.Debt)}{Was(s.Debt, e.Debt)}\n");
        double pressure = LeaderBrain.BudgetPressure(World, country);
        string level = pressure < 1.3 ? "düşük" : pressure < 2 ? "orta" : "yüksek";
        sb.Append($"  {T("budget_pressure", "bütçe baskısı")}: {level}\n");
    }

    private static string Thousands(double v)
        => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');

    /// <summary>"14,6 milyon", "520 bin", "870".</summary>
    private static string People(double v) => v switch
    {
        >= 1e6 => (v / 1e6).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " milyon",
        >= 1e4 => Math.Round(v / 1e3).ToString(CultureInfo.InvariantCulture) + " bin",
        _ => Thousands(v),
    };
}
