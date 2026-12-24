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
    private static Color Paper => Look.Now.Paper;
    private static Color Ink => Look.Now.Ink;
    private static Color InkFaint => Look.Now.InkFaint;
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
    private Label _infoTitle = null!, _infoSub = null!;
    private CountryMark _infoSwatch = null!;
    private VBoxContainer _tabRow = null!;
    private readonly Dictionary<InfoTab, Button> _tabButtons = [];
    private InfoTab _tab = InfoTab.Province;
    private ScrollContainer _scroll = null!;
    private SheetView _info = null!;
    private SheetView _policies = null!;
    private PanelContainer _policyPanel = null!;
    private ScrollContainer _policyScroll = null!;
    private readonly HashSet<string> _pendingPolicies = [];
    // panels the player closed, and the toolbar buttons that open them again
    private readonly HashSet<string> _closed = ["policies"]; // the main panel opens from the menu
    private readonly Dictionary<string, Button> _panelButtons = [];
    // what the policy panel shows: "meclis", "eylemler" or a policy area's key
    private string _area = "";
    private int _protestWeek = -1;
    private ProtestLayer _protests = null!;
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

    private enum InfoTab { Province, Dealings, Government, People, Economy, Foreign, Policies }

    private static readonly (InfoTab Tab, string Title)[] TabTitles =
        [(InfoTab.Province, "İl"), (InfoTab.Dealings, "Diplomasi"), (InfoTab.Government, "Yönetim"), (InfoTab.People, "Halk"), (InfoTab.Economy, "Ekonomi"), (InfoTab.Foreign, "Dış"), (InfoTab.Policies, "Politikalar")];

    private MapDefinition Def => _data.Definition;
    private WorldState World => _sim.World;

    public override void _Ready()
    {
        if (WriteLicences()) return;
        ChooseLook();
        RenderingServer.SetDefaultClearColor(Look.Now.Light > 0 ? Look.Now.SeaDeep.Darkened(0.6f) : Look.Now.Sea); // past the edge of the map
        var opened = _handover;
        _handover = null;
        if (opened is not null)
        {
            _data = opened.Data;
            _data.Paint = null; // it was the old scene's
            _defs = opened.Rest;
            (_society, _politics, _sim) = (_defs.Society, _defs.Politics, opened.Sim);
        }
        else NewGame();
        _clock = new GameClock(_sim);
        AddChild(_clock);
        _clock.DaysAdvanced += OnDaysAdvanced;
        _clock.StateChanged += UpdateClockUi;
        _goalDefs = PaxMind.Core.Goals.GoalDefinition.Parse(FileAccess.GetFileAsString("res://assets/politics/goals.json"));
        ShowGame(opened);
    }

    /// <summary>Reads the data and builds the world of a new game, every country run by its own leader.</summary>
    private void NewGame()
    {
        _data = MapData.Load("res://assets/map");
        _society = SocietyDefinition.Parse(FileAccess.GetFileAsString("res://assets/society/society.json"), _data.Definition);
        var politics = PoliticsDefinition.Parse(FileAccess.GetFileAsString("res://assets/politics/politics.json"), _data.Definition, _society);
        _politics = politics;
        var economy = EconomyDefinition.Parse(FileAccess.GetFileAsString("res://assets/economy/economy.json"), _data.Definition);
        var diplomacy = DiplomacyDefinition.Parse(FileAccess.GetFileAsString("res://assets/diplomacy/diplomacy.json"), _data.Definition, _society);
        var military = PaxMind.Core.Military.MilitaryDefinition.Parse(FileAccess.GetFileAsString("res://assets/military/military.json"), _data.Definition);
        var buildings = PaxMind.Core.Buildings.BuildingDefinition.Parse(FileAccess.GetFileAsString("res://assets/buildings/buildings.json"), _data.Definition);
        _defs = new GameData(_society, politics, economy, diplomacy, military, buildings);
        _sim = NewWorld(_defs, _data.Definition, FreshSeed());
    }

    /// <summary>The map, the panels and the camera around the simulation.</summary>
    private void ShowGame(Handover? opened)
    {
        _data.RefreshAll(World);
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/map.gdshader") };
        _material.SetShaderParameter("id_map", _data.IdTexture);
        _material.SetShaderParameter("lut_color", _data.ColorLut);
        _material.SetShaderParameter("lut_info", _data.InfoLut);
        _material.SetShaderParameter("country_colors", _data.CountryColors);
        _material.SetShaderParameter("map_size", new Vector2(_data.Width, _data.Height));
        StyleMap();

        _map = new Sprite2D
        {
            Texture = _data.IdTexture,
            Centered = false,
            TextureFilter = TextureFilterEnum.Nearest,
            Material = _material,
        };
        AddChild(_map);
        BuildLabels();
        AddChild(_protests = new ProtestLayer()); // under the units
        _protests.Refresh(World, Center);
        BuildUnitLayer();

        var mapSize = new Vector2(_data.Width, _data.Height);
        var viewport = GetViewportRect().Size;
        float fit = Mathf.Min(viewport.X / mapSize.X, viewport.Y / mapSize.Y), cover = Mathf.Max(viewport.X / mapSize.X, viewport.Y / mapSize.Y);
        var camera = new MapCamera
        {
            MapSize = mapSize,
            Position = mapSize / 2f,
            Zoom = new Vector2(cover, cover),
            MinZoom = fit * 0.95f,
        };
        AddChild(camera);
        camera.MakeCurrent();

        BuildUi();
        ThemePanels();
        UpdateClockUi();
        UpdatePanels();
        ShowSelection();
        ShowMapModes();
        if (opened?.Kept is { } kept)
        {
            Resume(kept, opened.Name, camera);
            Reopened();
            return;
        }
        if (opened is not null || PlainStart)
        {
            camera.Position -= new Vector2(MenuWidth / 2 / camera.Zoom.X, 0); // the plate covers the left
            OpenMenu();
            if (opened is { Pick: true }) NewGameFromMenu();
            if (opened is not null)
            {
                Reopened();
                return;
            }
        }
        else StartGuideOnce();
        HandleDebugArgs(camera);
    }

    private void OnDaysAdvanced()
    {
        int[] changed = World.DrainChangedProvinces();
        _data.Refresh(World, changed);
        if (changed.Length > 0) RefreshBorders();
        if (World.Day / 7 != _protestWeek)
        {
            _protestWeek = World.Day / 7; // protests move weekly; the map marks them (§6.11)
            _protests.Refresh(World, Center);
        }
        _date.Text = FormatDate(World.Today);
        RefreshMapMode();
        _pendingPolicies.Clear(); // commands apply at the start of a tick
        RefreshUnits();
        UpdateAgenda();
        ShowSelection();
        AutoSaveMonthly();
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
    ///   --closed=a,b       close panels: info, policies
    ///   --paper=N          open the newspaper, N issues back (0 = the newest); --paper=ozel the newest special edition
    ///   --guide            show the first-game guide (screenshots hide it otherwise)
    ///   --map=mode         map mode: iliskiler, anlasmalar, savas, onay
    ///   --units=all|id     select the player's units (all, or those in a province)
    ///   --nodialog         close the decision window that the start opened
    ///   --shot=path.png    save a screenshot after a few frames and quit
    ///   --bugreport=note   save a bug report (F9) with this note after the days ran
    ///   --click=prefix     click the first link in the main panel whose meta starts with prefix, before the days run
    ///   --climb            the player escalates its crisis as soon as it may, while the days run
    ///   --clickafter=prefix  the same, after the days ran
    ///   --mouse=x,y;x,y    real left clicks at these screen points, one after another, once the days ran; a key name (H, Escape, Left) presses that key
    ///   --term=N           length of the term in years (0 = no end); 25 without it, with the first three goals offered
    ///   --mode=lider       the player is the ruler: losing power ends the game (without it, the state)
    ///   --fall=Coup:army   ends the game this way after the days ran (Revolution:bloc, GovernmentChanged:bloc, or "yok": no land left)
    ///   --seed=N           the seed of the new world; without it 1 in debug runs, any number in a real game
    ///   --savedir=path     keep saves in this folder instead of the player's own
    ///   --autosave         let the game save by itself although other options are given, every month without the wait
    ///   --reopen           after the days ran, save, open that save, and print the state hash before and after (then --shot)
    ///   --linkscan         after the days ran, open every view, check and click every link, print what is wrong, quit
    /// </summary>
    private async void HandleDebugArgs(MapCamera camera)
    {
        string? click = null, bugNote = null, mouse = null;
        bool clickAfter = false;
        int scroll = 0; // how far down the main panel is, for a --shot of its lower part
        bool linkScan = false, wheelScan = false, reopen = false;
        string[]? fall = null;
        string? shot = null, tip = null, units = null, paper = null;
        bool guide = false, noDialog = false;
        int days = 0;
        bool climb = false;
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
                SelectProvince(int.Parse(arg["--select=".Length..], CultureInfo.InvariantCulture));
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
                    "halk" or "kamuoyu" => InfoTab.People,
                    "ekonomi" => InfoTab.Economy,
                    "dis" => InfoTab.Foreign,
                    "diplomasi" => InfoTab.Dealings,
                    "politika" => InfoTab.Policies,
                    _ => InfoTab.Province,
                };
            }
            else if (arg.StartsWith("--policy="))
            {
                var v = arg["--policy=".Length..].Split(':');
                _sim.Commands.Submit(Def.CountryIndex(v[0]), new SetPolicy(v[1], true));
            }
            else if (arg == "--climb") climb = true;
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
            else if (arg.StartsWith("--paper=")) paper = arg["--paper=".Length..];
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
            else if (arg.StartsWith("--scroll=")) scroll = int.Parse(arg["--scroll=".Length..], CultureInfo.InvariantCulture);
            else if (arg.StartsWith("--mouse=")) mouse = arg["--mouse=".Length..];
            else if (arg == "--linkscan") linkScan = true;
            else if (arg == "--wheelscan") wheelScan = true;
            else if (arg == "--reopen") reopen = true;
            else if (arg == "--mode=lider") _mode = PlayMode.Leader;
            else if (arg.StartsWith("--fall=")) fall = arg["--fall=".Length..].Split(':');
            else if (arg.StartsWith("--bugreport="))
            {
                bugNote = arg["--bugreport=".Length..];
            }
        }
        void Click()
        {
            // click the first link in the main panel whose meta starts with this, as the player would
            ShowPolicies();
            var m = System.Text.RegularExpressions.Regex.Match(_policies.Source, @"\[url=(" + System.Text.RegularExpressions.Regex.Escape(click) + @"[^\]]*)\]");
            GD.Print(m.Success ? $"click: {m.Groups[1].Value}" : $"click: no link starting with {click}");
            if (m.Success) TogglePolicy(m.Groups[1].Value);
        }
        if (click is not null && !clickAfter) Click();
        if (climb)
            for (; days > 0; days--)
            {
                foreach (var c in Cr.All.Where(c => PaxMind.Core.Conflict.Crises.CheckEscalate(World, c, c.Challenger, World.Day) is null).ToList())
                    if (c.Challenger == _player) _sim.Commands.Submit(_player, new Escalate(c.Id));
                _clock.Advance(1);
            }
        _clock.Advance(days);
        if (click is not null && clickAfter) Click();
        ShowSelection();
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
        if (wheelScan)
        {
            for (int i = 0; i < 4; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); // laid out
            await ScanWheel();
            GetTree().Quit();
            return;
        }
        if (paper is not null)
        {
            OpenPaper(atOnce: true);
            int at = paper == "ozel" ? _issues.FindLastIndex(i => i.Special) : _issues.Count - 1 - int.Parse(paper, CultureInfo.InvariantCulture);
            if (at < 0) GD.Print("paper: no such issue");
            else TurnPaper(at - _issueShown);
        }
        if (fall is not null) EndNow(Enum.TryParse<EventKind>(fall[0], out var how) ? how : null, fall.Length > 1 ? fall[1] : "");
        if (mouse is not null)
            foreach (string point in mouse.Split(';'))
            {
                if (Enum.TryParse<Key>(point, out var pressed) && !point.Contains(','))
                {
                    foreach (bool down in new[] { true, false })
                        GetViewport().PushInput(new InputEventKey { Keycode = pressed, PhysicalKeycode = pressed, Pressed = down }, true);
                    await ToSignal(GetTree().CreateTimer(1.2), SceneTreeTimer.SignalName.Timeout); // the paper takes its time to come
                    GD.Print($"key {point}: paper {PaperOpen}, issue of {(_issues.Count > 0 ? _issues[_issueShown].Date : "-")}");
                    continue;
                }
                var v = point.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); // laid out
                // straight into the viewport: the real pointer, which the player may be using, stays where it is
                var at = new Vector2(v[0], v[1]) * GetViewport().GetVisibleRect().Size / GetWindow().Size; // pixels of a --shot
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
                foreach (bool down in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down }, true);
                for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                if (!IsInstanceValid(this)) return; // the click opened a save: the new scene goes on
                GD.Print($"mouse {point}: selected {_selected}, right panel {_infoPanel.Visible}, tab {_tab}, main panel {_policyPanel.Visible} {_area}, target {(_dipTarget < 0 ? "-" : Tag(_dipTarget))}");
            }
        if (bugNote is not null)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            OpenBugReport();
            _bugNote.Text = bugNote;
            SaveBugReport();
        }
        if (reopen)
        {
            QuickSave();
            GD.Print($"reopen: day {World.Day}, before {World.ComputeHash():X16}");
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            OpenSave(System.IO.Path.Combine(_saveFolder, "hizli.pax"));
            return; // the new scene takes the picture
        }
        if (shot is null) return;
        for (int i = 0; i < 3; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        if (scroll > 0) _policyScroll.ScrollVertical = scroll;
        for (int i = 0; i < 5; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(shot);
        GetTree().Quit();
    }

    /// <summary>The second half of --reopen, in the scene of the opened game.</summary>
    private async void Reopened()
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (!args.Any(a => a.StartsWith("--shot="))) return;
        GD.Print($"reopen: day {World.Day}, after  {World.ComputeHash():X16}");
        if (args.Contains("--saves")) OpenSaves();
        if (args.Any(a => a.StartsWith("--paper="))) OpenPaper(atOnce: true);
        for (int i = 0; i < 12; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(GetTree().CreateTimer(3), SceneTreeTimer.SignalName.Timeout); // the names of the map take a moment
        if (args.FirstOrDefault(a => a.StartsWith("--shot=")) is { } shot) GetViewport().GetTexture().GetImage().SavePng(shot["--shot=".Length..]);
        GetTree().Quit();
    }

    // ---- UI ------------------------------------------------------------------------------

    private void BuildUi()
    {
        _top = new CanvasLayer { Layer = 2 }; // over the game's own panels, and shown without them
        AddChild(_top);
        var layer = _ui = new CanvasLayer();
        AddChild(layer);
        _terms = Glossary.Load("res://assets/text/terms_tr.json");
        BuildTopBar(layer);

        // left: the menu and the one panel it opens, always about the player's own country
        BuildMenu(layer);
        var main = BuildWindow(layer, () => SetPanel("policies", false));
        _policyPanel = main.Panel;
        _policyPanel.Visible = false;
        _viewTitle = main.Title;
        main.Body.AddChild(BuildViewTabs());
        _policies = NewSheet(PanelText, TogglePolicy);
        // the text scrolls above the bottom edge, so long views never run off the screen
        _policyScroll = Scrolled(_policies);
        main.Body.AddChild(_policyScroll);
        _policies.MinimumSizeChanged += () => CallDeferred(MethodName.FitPolicies);
        GetViewport().SizeChanged += FitPolicies;

        // right: the selected province and its country: a header, tabs, and what the open tab says
        BuildInfoStrip(layer);
        var info = BuildWindow(layer, () => SetPanel("info", false));
        _infoPanel = info.Panel;
        _infoTitle = info.Title;
        _infoPanel.AnchorLeft = _infoPanel.AnchorRight = 1;
        _infoPanel.GrowHorizontal = Control.GrowDirection.Begin;
        _infoPanel.OffsetRight = -8;
        _infoPanel.OffsetTop = TopY;
        var whose = new HBoxContainer();
        whose.AddThemeConstantOverride("separation", 8);
        info.Body.AddChild(whose);
        _infoSwatch = new CountryMark(new Vector2(36, 24), new Vector2(18, 13));
        whose.AddChild(_infoSwatch);
        _infoSub = Chrome.Label("", 16, Ink);
        _infoSub.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _infoSub.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        whose.AddChild(_infoSub);
        _playButton = ActionButton("Bu ülkeyle oyna", () => ChoosePlayer(World.Provinces.Owner(_selected)));
        info.Body.AddChild(_playButton);
        _info = NewSheet(InfoText, InfoClick);
        _scroll = Scrolled(_info, InfoText);
        info.Body.AddChild(_scroll);
        _info.MinimumSizeChanged += () => CallDeferred(MethodName.FitInfo);
        GetViewport().SizeChanged += FitInfo;

        // explanation of the term under the mouse (TASARIM.md §12.1)
        _tip = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _tip.AddThemeStyleboxOverride("panel", Chrome.Box(Chrome.Slip, Look.Now.Trim, 12, 9));
        _tipText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(320, 0) };
        _tipText.AddThemeColorOverride("font_color", Ink);
        _tip.AddChild(_tipText);

        // hover line, bottom left
        var hoverPanel = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        hoverPanel.AddThemeStyleboxOverride("panel", Chrome.Plate(12, 5));
        hoverPanel.AnchorTop = hoverPanel.AnchorBottom = 1;
        hoverPanel.GrowVertical = Control.GrowDirection.Begin;
        hoverPanel.OffsetLeft = 8;
        hoverPanel.OffsetBottom = -8;
        layer.AddChild(hoverPanel);
        _hover = new Label();
        _hover.AddThemeColorOverride("font_color", Ink);
        hoverPanel.AddChild(_hover);

        BuildMapModes(layer);
        BuildDialog(layer);
        BuildGuide(layer);
        BuildBugReport(layer);
        BuildPaper(layer);
        BuildMainMenu(_top);
        BuildEnding(_top);
        BuildSaves(_top);
        BuildMenuWindows(_top);
        _top.AddChild(_tip);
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
        ShowInfoPanel();
        ShowPolicies();
        FitPolicies();
        CallDeferred(MethodName.FitInfo);
        foreach (var (panel, b) in _panelButtons) Chrome.Push(b, on: IsOpen(panel), x: 7, y: 5);
    }

    /// <summary>The right panel shows when it has something to say: a province or units; before playing, how to begin.</summary>
    private void ShowInfoPanel()
    {
        _infoPanel.Visible = IsOpen("info") && (_selected != 0 || _selUnits.Count > 0 || _player < 0);
        bool strip = _selected != 0 && _selUnits.Count == 0;
        _infoStrip.Visible = strip;
        _infoPanel.OffsetRight = strip ? -14 - _infoStrip.GetCombinedMinimumSize().X : -8;
        StyleTabs();
    }

    /// <summary>
    /// A province picked on the map: the right panel opens on it even if it was closed, and the views
    /// about "the other side" and "the province" turn to it, so P never opens on an old choice.
    /// </summary>
    private void SelectProvince(int id)
    {
        if (id != _selected) _scroll.ScrollVertical = 0;
        _selected = id;
        _material.SetShaderParameter("selected_id", id);
        if (id != 0)
        {
            _closed.Remove("info");
            int owner = World.Provinces.Owner(id);
            if (_player >= 0 && owner != _player) _dipTarget = Dip.IsActor(owner) ? owner : -1;
            else if (_player >= 0 && !IsOpen("policies") && _area == "diplomasi") _area = "insaat"; // our own province: what to build there
        }
        RefreshUnits();
        UpdatePanels();
        ShowSelection();
        if (_player < 0) RefreshMapMode(); // before playing, the selected country is the point of view
    }

    /// <summary>What the placards on a province mean, for the line under the pointer.</summary>
    private string ProtestNote(int province)
        => ProtestLayer.ShareOf(World, province) is >= 0.02 and var share ? $" · protesto: yetişkinlerin %{Dec(share * 100)} kadarı sokakta" : "";

    /// <summary>Links in the right panel act like those in the main one.</summary>
    private void InfoClick(string meta)
    {
        if (meta.StartsWith("tab:")) OpenTab(Enum.Parse<InfoTab>(meta["tab:".Length..]));
        else
        {
            TogglePolicy(meta);
            ShowSelection();
        }
    }

    private void OpenTab(InfoTab tab)
    {
        _tab = tab;
        _scroll.ScrollVertical = 0;
        ShowSelection();
    }

    private void StyleTabs()
    {
        foreach (var (tab, b) in _tabButtons) Chrome.Tile(b, tab == _tab && IsOpen("info"), Side.Right);
    }

    /// <summary>Fits the main panel above the bottom edge, scrolling what does not fit.</summary>
    private void FitPolicies()
    {
        if (_policyScroll is null || !_policyPanel.Visible) return;
        if (_policyScroll.GlobalPosition.Y < TopY) return; // not laid out yet; called again when it is
        float bottom = GetViewport().GetVisibleRect().Size.Y - 48; // above the hover line
        // a wide view reaches the map modes at the bottom, so it ends above them
        if (_modesPanel.Visible && _policyPanel.Position.X + ViewWidth + 40 > _modesPanel.GlobalPosition.X) bottom = _modesPanel.GlobalPosition.Y - 8;
        float room = bottom - _policyScroll.GlobalPosition.Y - 12;
        float text = _policies.GetCombinedMinimumSize().Y;
        if (text <= 0) return;
        _policyScroll.CustomMinimumSize = new Vector2(ViewWidth + 16, Mathf.Max(80, text <= room ? text : _policies.Snap(room)));
        _policyPanel.ResetSize();
    }

    /// <summary>Fits the text area to the window: as tall as the text, but never past the bottom edge.</summary>
    private void FitInfo()
    {
        if (!_infoPanel.Visible) return; // nothing to show
        float bottom = GetViewport().GetVisibleRect().Size.Y - 8;
        float room = bottom - _scroll.GlobalPosition.Y - 12;
        float text = _info.GetCombinedMinimumSize().Y;
        if (text <= 0) return; // not laid out yet; Finished calls again
        _scroll.CustomMinimumSize = new Vector2(InfoText + 16, Mathf.Max(60, text <= room ? text : _info.Snap(room)));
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
            var levels = new StringBuilder("Yıllık maliyet, GSYH'ye oranla:");
            for (int i = 0; i < policy.Levels.Count; i++)
            {
                var l = policy.Levels[i];
                levels.Append($"\n  {LevelName(policy, i)}: %{Dec(Math.Abs(l.Cost))}{(l.Cost < 0 ? " tasarruf ya da gelir" : "")}");
                if (l.Growth != 0) levels.Append($", büyüme {(l.Growth > 0 ? "+" : "−")}{Dec(Math.Abs(l.Growth))} puan");
                if (l.Steady > 0) levels.Append($", yerleşik enflasyonun %3 üstünü %{Percent(l.Steady)} azaltır");
                if (l.Jobs != 0) levels.Append($", yerleşik işsizliğin %4 üstünü %{Percent(Math.Abs(l.Jobs))} {(l.Jobs > 0 ? "azaltır" : "artırır")}");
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
        _pause.Icon = Icons.Get(_clock.Paused ? "play" : "pause");
        Chrome.Push(_pause, main: _clock.Paused, x: 6, y: 5);
        for (int s = 1; s <= 5; s++)
        {
            var fill = Chrome.Box(s <= _clock.Speed ? Look.Now.Trim : Chrome.Well, new Color(Ink, 0.3f), 0, 0);
            var hover = Chrome.Box(Look.Now.Trim.Lightened(0.2f), Ink, 0, 0);
            Chrome.Paint(_speedButtons[s], fill, hover, Ink, Ink);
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
        if (MenuOpen)
        {
            MenuInput(e);
            return;
        }
        if (_endScreen.Visible && e is not InputEventKey { Keycode: Key.Escape or Key.F5 or Key.F6 or Key.F9 or Key.F11 }) return;
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.H } && !_dialog.Visible)
        {
            TogglePaper();
            return;
        }
        if (PaperOpen && e is InputEventKey { Keycode: not (Key.F5 or Key.F6 or Key.F9 or Key.F11) })
        {
            if (e is InputEventKey { Pressed: true, Keycode: var k })
            {
                if (k == Key.Escape) ClosePaper();
                else if (k is Key.Left or Key.Right) TurnPaper(k == Key.Left ? -1 : 1);
            }
            return;
        }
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
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } lb when ClickUnits(lb.Position, lb.ShiftPressed):
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _savePanel.Visible:
                CloseSaves();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F5 }:
                QuickSave();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F6 }:
                ToggleSaves();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F9 }:
                OpenBugReport();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape } when _bugPanel.Visible:
                CloseBugReport();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }:
                OpenMenu();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 }:
                ToggleFullscreen();
                break;
            case InputEventKey { Pressed: true, Echo: false } key when key.Keycode is Key.B or Key.P:
                string panel = key.Keycode == Key.B ? "info" : "policies";
                if (panel == "policies" && _area == "") _area = "meclis";
                if (panel == "info" && _selected == 0 && _player >= 0)
                {
                    SelectProvince(World.Crises.Definition.Capital(_player)); // nothing picked yet: home
                    break;
                }
                SetPanel(panel, _closed.Contains(panel));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } lb:
                SelectProvince(ProvinceAt(lb.Position));
                CallDeferred(MethodName.UncoverSelected); // once the panel has its size
                break;
            case InputEventMouseMotion motion:
                int id = PlaceAt(motion.Position);
                if (id != _hovered)
                {
                    _hovered = id;
                    bool sea = Def.IsSea(id);
                    _material.SetShaderParameter("hover_id", sea ? 0 : id);
                    _material.SetShaderParameter("hover_sea", sea ? id - Def.ProvinceCount : 0);
                    _hover.Text = id == 0 ? "Deniz" : sea ? ProvinceName(id) : $"{ProvinceName(id)} — {CountryName(World.Provinces.Owner(id))}{ProtestNote(id)}";
                    ((Control)_hover.GetParent()).Visible = true;
                }
                break;
        }
    }

    /// <summary>The province or sea zone under a point of the screen.</summary>
    private int PlaceAt(Vector2 screen)
    {
        Vector2 local = _map.ToLocal(OnMap(screen));
        return _data.PlaceAt(Mathf.FloorToInt(local.X), Mathf.FloorToInt(local.Y));
    }

    private int ProvinceAt(Vector2 screen)
    {
        Vector2 local = _map.ToLocal(OnMap(screen));
        return _data.IdAt(Mathf.FloorToInt(local.X), Mathf.FloorToInt(local.Y));
    }

    private string CountryName(int country) => country < 0 ? "—" : Def.Countries[country].NameTr ?? OffMapName(country);

    /// <summary>Data text shown in the BBCode panel: a "[" would start a tag.</summary>
    private static string Esc(string text) => text.Replace("[", "[lb]");

    private string T(string key, string text) => _terms.Mark(key, text);

    private void ShowSelection()
    {
        ShowInfoPanel();
        var sb = new Sheet();
        if (DescribeSelectedUnits(sb))
        {
            _playButton.Visible = false;
        }
        else if (_selected == 0)
        {
            _infoTitle.Text = Look.Now.Game;
            _infoSub.Text = "Bir ülke seç";
            _infoSwatch.Visible = _playButton.Visible = false;
            sb.Append("Oynamak istediğin ülkenin bir iline tıkla, sonra «Bu ülkeyle oyna» düğmesine bas.\n\nSol tık: il seç\nTekerlek: yakınlaştır\nSağ tık sürükle / WASD: kaydır\nBoşluk: duraklat, 1-5: hız");
        }
        else
        {
            int owner = World.Provinces.Owner(_selected);
            bool people = World.Society.Has(owner), politics = World.Politics.Has(owner);
            _playButton.Visible = _player < 0 && owner >= 0 && Def.Countries[owner].Playable;
            _tabButtons[InfoTab.Dealings].Visible = CanDealWith(owner);
            _tabButtons[InfoTab.Government].Visible = politics;
            // the player's own people, economy and policies are in the main panel, in full (§12.15)
            bool theirs = owner != _player;
            _tabButtons[InfoTab.People].Visible = theirs && people && politics;
            _tabButtons[InfoTab.Economy].Visible = theirs && politics && World.Economy.Has(owner);
            _tabButtons[InfoTab.Foreign].Visible = World.Diplomacy.IsActor(owner);
            _tabButtons[InfoTab.Policies].Visible = theirs && politics && _politics.Policies.Count > 0;
            if (!_tabButtons[_tab].Visible) _tab = InfoTab.Province;
            StyleTabs();
            _infoTitle.Text = Look.Now.Title(ProvinceName(_selected));
            _infoSub.Text = CountryLine(owner);
            _infoSwatch.Visible = true;
            _stripSwatch.Color = Look.Now.CountryInk(Def.Countries[owner].Color, Def.Countries[owner].Playable);
            _infoSwatch.Set(Def.Countries[owner].Tag, _stripSwatch.Color);
            switch (_tab)
            {
                case InfoTab.Dealings: DescribeDealings(sb, _player, owner); break;
                case InfoTab.Government: DescribeGovernment(sb, owner); break;
                case InfoTab.People: DescribeTheirPeople(sb, owner); break;
                case InfoTab.Economy: DescribeTheirEconomy(sb, owner); break;
                case InfoTab.Foreign: DescribeForeign(sb, owner); break;
                case InfoTab.Policies: DescribeAllPolicies(sb, owner); break;
                default: DescribeProvince(sb, _selected); break;
            }
        }
        _info.Show(sb);
        CallDeferred(MethodName.FitInfo);
        ShowPolicies();
        ShowSummary();
    }

    /// <summary>Whether the player's government can take steps toward this one.</summary>
    private bool CanDealWith(int t) => _player >= 0 && t >= 0 && t != _player && Dip.IsActor(_player) && Dip.IsActor(t);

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
        // beside the menu, whose width depends on the type in use
        _policyPanel.Position = new Vector2(_menuPanel.Position.X + _menuPanel.GetCombinedMinimumSize().X + 10, TopY);
        ShowViewHead(group, views);
        var sb = new Sheet();
        switch (_area)
        {
            case "meclis": DescribeLegislature(sb, country); break;
            case "hedefler": DescribeGoals(sb, country); break;
            case "eylemler": DescribeActions(sb, country); break;
            case "seslenis": DescribeSpeech(sb, country); break;
            case "durum": DescribeOwnEconomy(sb, country); break;
            case "kamuoyu": DescribeOwnPeople(sb, country); break;
            case "kusaklar": DescribeGenerations(sb, country); break;
            case "diplomasi": DescribeDiplomacy(sb, country); break;
            case "kriz": DescribeCrises(sb, country); break;
            case "savas": DescribeWars(sb, country); break;
            case "arabulucu": DescribeMediation(sb, country); break;
            case "baris": DescribePeaceTable(sb, country); break;
            case "ordu": DescribeArmy(sb, country); break;
            case "insaat": DescribeConstruction(sb, country); break;
            default: DescribeArea(sb, country, _area); break;
        }
        if (_policies.CustomMinimumSize.X != ViewWidth)
        {
            _policies.CustomMinimumSize = new Vector2(ViewWidth, 0);
            CallDeferred(MethodName.FitPolicies);
        }
        _policies.Show(sb);
    }

    /// <summary>
    /// The player's one-off actions (§6.11): at the left how firmly it holds power and the crackdown,
    /// at the right the elites with their loyalty and what each may be given.
    /// </summary>
    private void DescribeActions(Sheet sb, int country)
    {
        var pol = World.Politics;
        Btn Act(ActionDef a, int elite, string label, bool main = false)
        {
            string key = elite >= 0 ? $"{a.Key}:{PoliticsDefinition.EliteKey((EliteKind)elite)}" : a.Key;
            int wait = pol.ActionDay(country, a.Index, elite) + a.Cooldown - World.Day;
            return Do($"action:{key}", label, wait > 0 ? $"{wait} gün" : null, main);
        }
        string Terms(ActionDef a) => $"[color=#{InkFaint.ToHtml(false)}]Yıllık bedeli, GSYH'ye oranla %{a.Cost.ToString("0.##", new CultureInfo("tr-TR"))}. {a.Cooldown} günde bir yapılabilir.[/color]";
        Sheet left = new(), right = new();
        DescribeStability(left, country);
        foreach (var a in _politics.Actions)
        {
            var side = a.TargetsElite ? right : left;
            side.Head(a.NameTr, Tip(a.Key), a.TargetsElite ? "çubuk: sadakat" : "");
            side.Append($"{Esc(a.NoteTr)}\n{Terms(a)}");
            if (!a.TargetsElite) side.Steps(new StepRow(Act(a, -1, "Uygula", main: true)));
            else
                side.Steps(Enum.GetValues<EliteKind>().Where(k => pol.HasElite(country, k)).OrderByDescending(k => pol.ElitePower(country, k)).Select(k =>
                {
                    double loyalty = pol.EliteLoyalty(country, k), target = Stability.LoyaltyTarget(World, country, k);
                    string trend = target > loyalty + 0.02 ? ", artıyor" : target < loyalty - 0.02 ? ", düşüyor" : "";
                    return new StepRow(new Btn(EliteNames[k], null), $"sadakat %{Percent(loyalty)}{trend} · güç %{Percent(pol.ElitePower(country, k))}",
                        loyalty < 0.35 ? -1 : 0, [Act(a, (int)k, "Ödün ver")], loyalty);
                }));
        }
        sb.Add(new SplitBlock(left, right, HalfText, HalfText));
    }

    /// <summary>A step as a button: the command's meta, or why it cannot be taken now.</summary>
    private Btn Do(string meta, string text, string? refused = null, bool main = false, string hint = "")
        => _pendingPolicies.Contains(meta) ? new Btn(text, null, "sırada", Hint: hint) : new Btn(Cap(text), meta, refused, Main: main, Hint: hint);

    /// <summary>A glossary key for a control; like <see cref="T"/>, an unknown one fails loudly.</summary>
    private string Tip(string key) => _terms.Get(key) is not null ? key : throw new KeyNotFoundException($"glossary: no term '{key}'");

    /// <summary>The player takes over a country: its AI leader stands down, the player decides instead.</summary>
    private void ChoosePlayer(int country, bool picked = false)
    {
        if (country < 0 || !Def.Countries[country].Playable) return;
        _player = country;
        FirstIssue();
        ApplyPaint();
        _sim.SetBrain(country, null);
        _agendaEvents = World.Events.Total; // notes from now on
        BeginReign();
        BeginCharter(country, picked);
        RefreshUnits();
        ShowSelection();
        RefreshMapMode();
        UpdateAgenda();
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
            or EventKind.TreatySigned or EventKind.TreatyRefused or EventKind.TreatyBroken or EventKind.TreatyLapsed or EventKind.EuVeto => ForeignEventText(e),
        EventKind.Address or EventKind.PromiseKept or EventKind.PromiseBroken or EventKind.OperationExposed => SpeechEventText(e),
        EventKind.ClaimOpened => CrisisEventText(e),
        EventKind.LeaderDied => $"{Esc(e.Subject)} görevi başında öldü",
        EventKind.LeaderRetired => $"seçimden sonra {Esc(e.Subject)} görevi devretti",
        EventKind.DebtDefault => "borcunu ödeyemeyeceğini açıkladı",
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
    private void DescribeElections(Sheet sb, int country)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        if (def.Election is not { } rule)
        {
            sb.Append($"{T("election", "Seçim")}: yapılmıyor");
            return;
        }
        sb.Head("Seçim", Tip("election"), rule.Decides ? "" : "lideri belirlemez");
        sb.Append($"Sonraki: {FormatDate(Def.StartDate.AddDays(pol.NextElectionDay(country)))}\n");
        if (pol.LastElection(country) is not { } r) return;
        sb.Append($"Son seçim: {FormatDate(Def.StartDate.AddDays(r.Day))}, katılım %{Percent(r.Turnout)}{(r.Changed ? ". İktidar el değiştirdi." : "")}");
        bool bent = r.Votes.Zip(r.Announced).Any(x => Math.Abs(x.First - x.Second) >= 0.01);
        sb.Bars(def.Blocs.Select((b, i) => new Bar(b.NameTr, r.Announced[i], $"%{Percent(r.Announced[i])}", bent ? Tip("announced_result") : null,
            bent ? $"gerçek oy %{Percent(r.Votes[i])}" : "")));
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
    private void DescribeArea(Sheet sb, int country, string area)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        // the views of the state are wide: their policies stand in two columns
        bool wide = TwoColumns(area);
        Sheet left = wide ? new() : sb, right = new();
        int at = 0, count = _politics.Policies.Count(p => p.Area == area);
        foreach (var p in _politics.Policies.Where(p => p.Area == area))
        {
            int level = pol.PolicyLevel(country, p.Index);
            var bill = pol.PendingBill(country, p.Index);
            int wait = pol.PolicyChangedDay(country, p.Index) + PoliticsTable.PolicyCooldownDays - World.Day;
            bool queued = country == _player && _pendingPolicies.Contains(p.Key);
            bool free = country == _player && bill is null && wait <= 0 && !queued;
            string route = Legislatures.RouteOf(def, p) switch { Route.Law => "kanunla", Route.Consultation => "danışmayla", _ => "kararnameyle" };
            string state = queued ? "sırada"
                : bill is not null ? BillState(country, bill)
                : wait > 0 ? $"{wait} gün değişemez" : "";
            // where the player cannot choose, only what is in force is worth the room
            var levels = Enumerable.Range(0, p.Levels.Count).Select(i =>
            {
                string name = LevelName(p, i);
                if (p.Levels[i].Cost > 0) name += $" %{Dec(p.Levels[i].Cost)}";
                return i == level ? new Btn(name, null, On: true) : new Btn(name, free ? $"level:{p.Key}:{i}" : null, free ? null : "", Hint: free ? VoteHint(country, p, level, i) : "");
            });
            (wide && at++ >= (count + 1) / 2 ? right : left).Add(new PolicyBlock(p.NameTr, $"policy:{p.Key}", route, state, [.. levels]));
        }
        if (wide && area == "media") DescribeInformationSpace(right, country); // what these policies decide
        if (wide) sb.Add(new SplitBlock(left, right, HalfText, HalfText));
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

    /// <summary>How the chamber would vote on a change today, or -1 where none votes.</summary>
    private double Forecast(int country, Policy p, int from, int to, int proposer)
    {
        var def = _politics.For(country)!;
        return Legislatures.RouteOf(def, p) == Route.Law && World.Politics.Seats(country).Sum() > 0 ? Legislatures.YesShare(World, country, p, from, to, proposer) : -1;
    }

    /// <summary>Which blocs would vote for a bill today and which against.</summary>
    private string VoteLine(int country, Policy p, Bill bill)
    {
        var seats = World.Politics.Seats(country);
        var blocs = _politics.For(country)!.Blocs;
        var sides = Enumerable.Range(0, seats.Count).Where(b => seats[b] > 0)
            .ToLookup(b => Legislatures.VotesFor(World, country, b, p, World.Politics.PolicyLevel(country, p.Index), bill.Level, bill.Proposer), b => Esc(blocs[b].NameTr));
        return (sides[true].Any() ? $"\nEvet: {string.Join(", ", sides[true])}" : "") + (sides[false].Any() ? $"\nHayır: {string.Join(", ", sides[false])}" : "");
    }

    private string VoteHint(int country, Policy p, int from, int to)
        => Forecast(country, p, from, to, -1) is >= 0 and var yes ? $"Bugün oylansa {Seats(country, yes)} evet, {Seats(country, 1 - yes)} hayır: {(yes > 0.5 ? "geçer" : "geçmez")}." : "";

    private int Seats(int country, double share) => (int)Math.Round(share * World.Politics.Seats(country).Sum());

    /// <summary>
    /// The country's legislature (§6.13): at the left the chamber as it sits and who can stop a law,
    /// at the right the bills on their way with how the vote would go, and the latest votes.
    /// </summary>
    private void DescribeLegislature(Sheet sb, int country)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        var inst = def.Institutions;
        var leg = inst.Legislature;
        string faint = InkFaint.ToHtml(false);
        Sheet left = new(), right = new();

        if (leg.Role == LegislatureRole.None)
        {
            left.Head("Meclis", Tip("legislature"));
            left.Append($"Çalışmıyor. Bütün kararlar {T("decree", "kararnameyle")} alınır.");
        }
        else
        {
            left.Head(leg.NameTr, Tip("legislature"), $"{leg.Seats} sandalye");
            var seats = pol.Seats(country);
            string power = leg.Role == LegislatureRole.Full ? "Kanunları oylar." : "Görüş bildirir, kanunları engelleyemez.";
            if (seats.Count == def.Blocs.Count && seats.Count > 0)
            {
                int government = pol.GovernmentBloc(country), total = seats.Sum();
                string system = leg.System switch
                {
                    ElectoralSystem.Majoritarian => "Çoğunluk sistemi",
                    ElectoralSystem.Mixed => "Karma sistem",
                    _ => leg.Threshold > 0 ? $"Nispi temsil, baraj %{Percent(leg.Threshold)}" : "Nispi temsil",
                };
                left.Add(new ChamberBlock([.. Enumerable.Range(0, seats.Count).OrderBy(b => b == government).ThenByDescending(b => seats[b])
                        .Select(b => new Camp(def.Blocs[b].NameTr, seats[b], b == government, (b == government ? "iktidar, " : "") + $"%{Percent(seats[b] / (double)total)}"))],
                    government >= 0 ? $"{seats[government]}" : $"{total}", government >= 0 ? $"çoğunluk {total / 2 + 1}" : "sandalye"));
                left.Append($"[color=#{faint}]{power} {system}.[/color]");
            }
            else left.Append(power);
        }

        // who can stop a law, and how
        var brakes = new List<string>();
        if (inst.VetoOverride is { } over)
            brakes.Add($"{T("veto", "Veto")}: yürütme reddedebilir; meclis {(over >= 1 ? "bunu aşamaz" : $"%{Percent(over)} ile aşar")}.");
        if (inst.Council is { } council)
            brakes.Add($"{T("council", Esc(council.NameTr))}: kanunları kendi görüşüne göre denetler.");
        if (leg.Role != LegislatureRole.None)
            brakes.Add($"{T("court", "Mahkemeler")}: hakları kısan değişiklikleri iptal edebilir, bağımsızlık %{Percent(pol.Settings(country).Courts)}.");
        if (brakes.Count > 0) left.Head("Kanunu durdurabilenler").Append(string.Join("\n", brakes));

        var bills = pol.Bills(country);
        right.Head("Gündemdeki tasarılar", Tip("bills"), bills.Count > 0 ? $"{bills.Count}" : "");
        if (bills.Count == 0)
            right.Append($"[color=#{faint}]Bekleyen tasarı yok. Yeni bir değişiklik Devlet, Ekonomi ve Toplum menülerindeki politikalardan önerilir.[/color]");
        foreach (var bill in bills)
        {
            var p = _politics.Policies[bill.Policy];
            double yes = bill.Stage == BillStage.Assent ? -1 : Forecast(country, p, pol.PolicyLevel(country, p.Index), bill.Level, bill.Proposer);
            right.Add(new Card(p.NameTr)
            {
                Small = true, Tip = $"policy:{p.Key}", Body = BillState(country, bill) + (yes >= 0 ? VoteLine(country, p, bill) : ""),
                Bars = yes >= 0 ? [new Bar("Bugün oylansa evet", yes, $"{Seats(country, yes)}", Tip("vote_forecast"), Strong: yes <= 0.5, Mark: 0.5)] : [],
                Buttons = country == _player && bill.Stage == BillStage.Assent ? [Do($"veto:{bill.Id}", "Veto et")] : [],
            });
        }
        var votes = World.Events.All.Where(e => e.Country == country && e.Kind is EventKind.BillPassed or EventKind.BillRejected
            or EventKind.BillVetoed or EventKind.BillBlocked or EventKind.CourtAnnulled).TakeLast(6).Reverse().ToList();
        right.Head("Son kararlar");
        right.Append(votes.Count == 0 ? $"[color=#{faint}]Henüz oylama yapılmadı.[/color]"
            : string.Join("\n", votes.Select(e => $"[color=#{faint}]{ShortDate(Def.StartDate.AddDays(e.Day))}[/color] {EventText(e)}")));
        sb.Add(new SplitBlock(left, right, HalfText, HalfText));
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
        if (GoalClick(meta) || UnitClick(meta) || ForeignClick(meta) || SpeechClick(meta) || OperationClick(meta) || CrisisClick(meta) || WarClick(meta) || ArmyClick(meta) || BuildingClick(meta) || PeopleClick(meta)) return;
        if (meta.StartsWith("area:"))
        {
            Open(meta["area:".Length..])();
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

    /// <summary>Under the province's name: its country, what kind it is and how many live there.</summary>
    private string CountryLine(int owner)
    {
        string kind = Def.Countries[owner].Kind switch
        {
            CountryKind.DeFacto => " (tanınmamış fiili devlet)",
            CountryKind.OffMap => " (harita dışı)",
            CountryKind.Power => " (büyük güç)",
            _ => "",
        };
        return CountryName(owner) + kind + (World.Society.Has(owner) ? $" · {People(World.Society.Population(owner))}" : "");
    }

    private void DescribeProvince(Sheet sb, int id)
    {
        var p = Def.Province(id);
        var state = World.Provinces;
        int owner = state.Owner(id);
        var people = World.Society;
        double pop = people.Has(owner) ? people.ProvincePopulation(id) : 0;
        bool politics = pop > 0 && World.Politics.Has(owner);

        // toward another country first: how it sees us, and the way to every step
        if (CanDealWith(owner))
            sb.Buttons(new Btn("Diplomasi, talepler ve savaş", "tab:Dealings", Main: true, Hint: $"{CountryName(owner)} hükümetine karşı atabileceğin bütün adımlar"));
        else if (_player >= 0 && owner == _player && World.Buildings is not null)
            sb.Buttons(new Btn("Bu ilde inşa et", "area:insaat", Main: true, Hint: "Ana panelde İnşaat görünümünü bu il için açar"));

        string size = $"{Thousands(p.AreaKm2)} km²";
        sb.Append(pop > 0 ? $"{T("population", $"{People(pop)} kişi")} · kentli %{Percent(people.ProvinceUrban(id) / pop)} · {size}\n" : size + "\n");

        // each against the country as a whole: is this province calmer or angrier than the rest?
        var stats = new List<Figure>();
        string Country(double v) => $"ülkede %{Percent(v)}";
        if (politics)
        {
            double approval = people.ProvinceApproval(id);
            stats.Add(new("approval", "Lidere onay", $"%{Percent(approval)}", Tip("approval"), Country(people.MeanApproval(owner)), Level(approval, 0.35, 0.5)));
        }
        if (pop > 0) stats.Add(new("trust", "Hükümete güven", $"%{Percent(people.ProvinceMean(id, Opinion.Trust))}", Tip("province_trust"), Country(people.Mean(owner, Opinion.Trust))));
        if (politics)
        {
            double protest = people.ProvinceProtest(id);
            stats.Add(new("protest", "Protesto", protest < 0.005 ? "sakin" : $"%{Dec(protest * 100)}", Tip("protest"), $"ülkede %{Dec(people.MeanProtest(owner) * 100)}", protest < 0.02 ? 0 : -1));
        }
        if (CanDealWith(owner))
            stats.Add(new("relations", "Bize bakışları", OpinionWord(Dip.Opinion(owner, _player)), Tip("foreign_opinion"), Signed(Dip.Opinion(owner, _player)), Level(Dip.Opinion(owner, _player), -0.25, 0.25)));
        sb.Stats(stats.Count == 3 ? 3 : 2, stats);

        int occupier = state.Occupier(id);
        if (occupier != MapDefinition.None)
        {
            sb.Append($"{T("occupation", "İşgal")}: {Esc(CountryName(occupier))}, %{state.OccupiedShare(id) * 100:0}\n");
            // the note describes the starting situation only
            if (p.OccupationNote is not null && occupier == p.StartOccupier) sb.Append($"{Esc(p.OccupationNote)}\n");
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
        DescribeUnitsIn(sb, id);
        if (people.Has(owner))
        {
            var groups = _society.For(owner)!.Identities;
            var shares = groups.Select((g, i) => (g.NameTr, Share: people.ProvinceIdentityShare(id, i))).Where(x => x.Share >= 0.01).ToList();
            if (shares.Count > 0)
            {
                sb.Head("Kimlik", Tip("identity"));
                sb.Add(new SharesBlock([.. shares.OrderByDescending(x => x.Share).Select(x => new Part(x.NameTr, x.Share, $"%{Percent(x.Share)}"))]));
            }
        }
        DescribeClaimOn(sb, id, owner);
        DescribeBuildingsIn(sb, id);
    }

    /// <summary>−1 under the low mark, +1 over the high one, for the colour of a number.</summary>
    private static int Level(double v, double low, double high) => v < low ? -1 : v > high ? 1 : 0;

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

    /// <summary>A share in a small cell of a grid: name, number and at most a word.</summary>
    private Figure Badge(string name, double share, string tip, string word = "") => new("", name, $"%{Percent(share)}", Tip(tip), word);

    /// <summary>Regime, leader and elites (TASARIM.md §6.6).</summary>
    private void DescribeGovernment(Sheet sb, int country)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        var r = pol.Settings(country);
        var leader = pol.LeaderOf(country)!;
        int age = leader.AgeAtStart + World.Day / 365;
        bool junta = World.Events.All.LastOrDefault(e => e.Country == country && e.Kind is EventKind.Coup or EventKind.Revolution or EventKind.GovernmentChanged)
            is { Kind: EventKind.Coup };
        var words = PersonalityWords(leader);
        sb.Add(new Card(leader.Name)
        {
            Icon = "leader", Tip = Tip("leader"), Right = $"{age} yaşında",
            Body = $"{Esc(def.TitleTr)}{(junta ? " (askerî yönetim)" : "")} · {(country == _player ? "yönetimde sen varsın" : "yapay zekâ yönetiyor")}\n"
                + CredibilityLine(country),
        });
        sb.Head("Kişilik", Tip("personality"), words);
        sb.Add(new ScalesBlock([.. Enumerable.Range(0, LeaderTraits.Count).Select(i => new Scale(TraitWords[i].Low, TraitWords[i].High, leader.Traits[i], Tip("personality")))
            , new Scale("esnek", "inançlı", leader.Conviction, Tip("conviction"))]));
        sb.Head("Görüşleri", Tip("leader"));
        sb.Add(new ScalesBlock([
            new Scale("devletçi", "piyasacı", (leader.Ideology[0] + 1) / 2, Tip("economy")),
            new Scale("geleneksel", "seküler", (leader.Ideology[1] + 1) / 2, Tip("values")),
            new Scale("otoriter", "özgürlükçü", (leader.Ideology[2] + 1) / 2, Tip("authority")),
        ]));

        sb.Head("Rejim", Tip("regime"), RegimeNames[pol.Label(country)]);
        sb.Stats(4, Badge("Adil seçim", r.Elections, "regime_settings"), Badge("Basın", r.Press, "regime_settings"),
            Badge("Yargı", r.Courts, "regime_settings"), Badge("Koalisyon", r.Coalition, "regime_settings"));
        DescribeElections(sb, country);
        DescribeStability(sb, country);

        sb.Head("Elitler", Tip("elites"), "çubuk: sadakat");
        sb.Bars(Enum.GetValues<EliteKind>().Where(k => pol.HasElite(country, k)).OrderByDescending(k => pol.ElitePower(country, k)).Select(k =>
        {
            double loyalty = pol.EliteLoyalty(country, k), target = Stability.LoyaltyTarget(World, country, k);
            string trend = target > loyalty + 0.02 ? " ↑" : target < loyalty - 0.02 ? " ↓" : "";
            var why = Stability.Reasons(World, country, k).Where(r => Math.Abs(r.Effect) >= 0.01).Take(3)
                .Select(r => $"{r.LabelTr} {(r.Effect > 0 ? "+" : "−")}{Percent(Math.Abs(r.Effect))}");
            return new Bar($"{EliteNames[k]} (güç %{Percent(pol.ElitePower(country, k))})", loyalty, $"%{Percent(loyalty)}{trend}", Tip("loyalty"), string.Join(" · ", why), Strong: loyalty < 0.35);
        }));
        DescribeMemory(sb, country);

        var mine = World.Events.All.Where(e => e.Country == country).Reverse().Take(5).ToList();
        if (mine.Count == 0) return;
        sb.Head("Kararları", Tip("decisions"));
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
            sb.Append($"[color=#{InkFaint.ToHtml(false)}]{ShortDate(Def.StartDate.AddDays(e.Day))}[/color] {EventText(e)}[color=#{InkFaint.ToHtml(false)}]{why}[/color]\n");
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

    /// <summary>Two words for the leader's strongest traits (§6.12).</summary>
    private static string PersonalityWords(Leader leader)
    {
        var t = leader.Traits;
        var words = Enumerable.Range(0, LeaderTraits.Count).Where(i => Math.Abs(t[i] - 0.5) >= 0.15)
            .OrderByDescending(i => Math.Abs(t[i] - 0.5)).ThenBy(i => i).Take(2)
            .Select(i => t[i] > 0.5 ? TraitWords[i].High : TraitWords[i].Low).ToList();
        return words.Count > 0 ? string.Join(", ", words) : "ölçülü";
    }

    /// <summary>What the leader remembers most: grudges and lessons, as short hints (§6.12).</summary>
    private void DescribeMemory(Sheet sb, int country)
    {
        int day = World.Day;
        var strongest = World.Memory.Of(country)
            .Select(m => (m, weight: m.Strength(day) * (m.Kind == MemoryKind.Distrust ? m.Value : Math.Abs(m.Value) * 2)))
            .Where(x => x.weight >= 0.05).OrderByDescending(x => x.weight).ThenBy(x => x.m.Subject, StringComparer.Ordinal).Take(3).ToList();
        if (strongest.Count == 0) return;
        sb.Head("Hafıza", Tip("memory"));
        foreach (var (m, _) in strongest)
        {
            string text = m.Kind == MemoryKind.Distrust && Enum.TryParse<EliteKind>(m.Subject, true, out var k)
                ? $"Güvenmiyor: {EliteNames[k]} ({Esc(m.LabelTr)})"
                : Esc(m.LabelTr);
            sb.Append($"{text}\n");
        }
    }

    /// <summary>Protest and the yearly risks of losing power, with the odds (§6.11).</summary>
    private void DescribeStability(Sheet sb, int country)
    {
        var risk = Stability.Current(World, country);
        double protest = World.Society.MeanProtest(country);
        Figure Risk(string label, string tip, double yearly)
            => new("crisis", label, yearly < 0.005 ? "yok" : RiskWord(yearly), Tip(tip), yearly < 0.005 ? "" : $"yılda %{Dec(yearly * 100)}", yearly < 0.05 ? 0 : -1);
        sb.Head("İstikrar");
        sb.Stats(3, new Figure("protest", "Protesto", protest < 0.005 ? "sakin" : $"%{Dec(protest * 100)}", Tip("protest"), Mood: protest < 0.02 ? 0 : -1),
            Risk("Darbe riski", "coup_risk", risk.Coup), Risk("Devrim riski", "revolution_risk", risk.Revolution));
    }

    /// <summary>A yearly chance in words.</summary>
    private static string RiskWord(double yearly) => yearly < 0.05 ? "düşük" : yearly < 0.20 ? "orta" : "yüksek";

    private void RegionDefaultNote(Sheet sb, CountrySociety def)
    {
        if (def.Opinion.RegionDefault is not null)
            sb.Append($"[color=#{InkFaint.ToHtml(false)}]Görüşler: [/color]").Append(T("region_default", "bölge varsayılanı")).Append('\n');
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
