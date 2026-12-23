using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Map;
using PaxMind.Core.Politics;
using PaxMind.Core.Systems;
using PaxMind.Map;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>What the player is (TASARIM.md §5): the state, which outlives its rulers, or one ruler, whose fall ends the game.</summary>
public enum PlayMode { State, Leader }

/// <summary>
/// The main menu (TASARIM.md §12.21): a plate at the left, the living map beside it. A new game is
/// chosen on that map or from the list, with the country's file at the right. The same menu opens
/// over a running game with Esc.
/// </summary>
public partial class Main
{
    private const float MenuWidth = 400, PickWidth = 476, FileText = 440;

    /// <summary>The countries whose blocs and opinions are written by hand; the rest stand on regional averages.</summary>
    private static readonly string[] Detailed =
    [
        "TUR", "EGY", "GRC", "IRN", "ISR",
        "USA", "RUS", "CHN", "GBR", "DEU", "FRA", "ITA", "ESP", "IND", "JPN", "BRA",
    ];

    private CanvasLayer _ui = null!, _top = null!;
    private Control _menu = null!; // everything of the menu
    private PanelContainer _menuPlate = null!, _pickPlate = null!, _filePlate = null!;
    private VBoxContainer _menuList = null!;
    private readonly Dictionary<int, (Button Row, Label Name)> _pickButtons = [];
    private readonly List<(Control Head, GridContainer Grid)> _pickGroups = [];
    private LineEdit _search = null!;
    private int _firstFound = -1;
    private readonly Dictionary<PlayMode, Button> _roleButtons = [];
    private CountryMark _fileFlag = null!;
    private Label _fileName = null!, _fileLeader = null!, _modeText = null!;
    private SheetView _file = null!;
    private Button _startButton = null!;
    private int _pick = -1;
    private PlayMode _pickMode = PlayMode.Leader;
    private PlayMode _mode;
    private bool _menuWasRunning;

    private bool MenuOpen => _menu.Visible;

    /// <summary>Whether the game was started to be played, not by a debug option that sets it up.</summary>
    private static bool PlainStart => OS.GetCmdlineUserArgs().All(a => a.StartsWith("--style=") || a.StartsWith("--savedir=") || a.StartsWith("--seed=") || a.StartsWith("--mouse=") || a.StartsWith("--shot="));

    /// <summary>Every new game has other leaders and other chances; a debug run is the same each time.</summary>
    private static ulong FreshSeed()
    {
        string? asked = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--seed="));
        if (asked is not null) return ulong.Parse(asked["--seed=".Length..], CultureInfo.InvariantCulture);
        return PlainStart ? (ulong)Random.Shared.NextInt64(1, int.MaxValue) : 1;
    }

    /// <summary>A world where every country is run by an AI leader until the player takes one over (rule 7: same rules).</summary>
    private static Simulation NewWorld(GameData data, MapDefinition map, ulong seed)
    {
        var sim = data.NewGame(map, seed);
        sim.StartRecording(); // for the bug report (F9): the game can be played again headless
        foreach (var c in map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain()); // great powers have their own simple brain (§9.2)
        }
        return sim;
    }

    // ---- building --------------------------------------------------------------------------------

    private void BuildMainMenu(CanvasLayer layer)
    {
        _menu = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        layer.AddChild(_menu);

        var (plate, column) = SidePlate(MenuWidth, 34);
        _menuPlate = plate;
        var title = Chrome.Label(Look.Now.Game, 52, Ink, head: true);
        column.AddChild(title);
        column.AddChild(Chrome.Label("Siyaset ve strateji oyunu", 17, InkFaint));
        column.AddChild(new Control { CustomMinimumSize = new Vector2(0, 26) });
        _menuList = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _menuList.AddThemeConstantOverride("separation", 7);
        column.AddChild(_menuList);
        column.AddChild(Chrome.Label($"Deneme sürümü {Version}", 14, InkFaint));

        (plate, column) = SidePlate(PickWidth, 14);
        _pickPlate = plate;
        column.AddThemeConstantOverride("separation", 5);
        column.AddChild(Chrome.Label(Look.Now.Title("Yeni oyun"), 28, Ink, head: true));
        column.AddChild(Chrome.Label("Ülkeni listeden ya da haritadan seç.", 15, InkFaint));
        _search = new LineEdit { PlaceholderText = "Ülke ara", ClearButtonEnabled = true, CustomMinimumSize = new Vector2(0, 36) };
        _search.TextChanged += FindCountries;
        _search.TextSubmitted += _ => { if (_firstFound >= 0) Pick(_firstFound); };
        column.AddChild(_search);
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        Chrome.KeepWheel(scroll);
        column.AddChild(scroll);
        var lists = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        lists.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(lists);
        var alphabet = StringComparer.Create(new CultureInfo("tr-TR"), false);
        var all = Def.Countries.Where(c => c.Playable).OrderBy(c => CountryName(c.Index), alphabet).ToList();
        AddCountries(lists, "Ayrıntılı işlenmiş, ilk oyun için uygun", all.Where(c => Detailed.Contains(c.Tag)));
        var regions = World.Diplomacy.Definition;
        var rest = all.Where(c => !Detailed.Contains(c.Tag)).ToLookup(c => regions.Region(c.Index) is >= 0 and var r ? regions.Regions[r] : "");
        foreach (var (key, name) in RegionNames)
            if (rest[key].Any()) AddCountries(lists, name, rest[key]);
        var back = SmallButton("Geri", true);
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        back.Pressed += () => ShowMenu();
        column.AddChild(back);

        BuildFile();
    }

    /// <summary>A plate down the left edge of the window.</summary>
    private (PanelContainer Plate, VBoxContainer Column) SidePlate(float width, float pad)
    {
        var plate = new PanelContainer { AnchorBottom = 1, CustomMinimumSize = new Vector2(width, 0), Visible = false };
        plate.AddThemeStyleboxOverride("panel", Chrome.Plate(pad, pad == 14 ? 14 : 40));
        _menu.AddChild(plate);
        var column = new VBoxContainer();
        plate.AddChild(column);
        return (plate, column);
    }

    /// <summary>The regions of the diplomacy data, in the order the list shows them; "" = in none.</summary>
    private static readonly (string Key, string Name)[] RegionNames =
    [
        ("east_med", "Doğu Akdeniz"), ("balkans", "Balkanlar"), ("gulf", "Körfez ve İran"), ("west_europe", "Batı ve Kuzey Avrupa"), ("central_europe", "Orta Avrupa ve Baltık"),
        ("ex_soviet", "Doğu Avrupa ve Kafkasya"), ("central_asia", "Orta Asya"), ("south_asia", "Güney Asya"), ("east_asia", "Doğu Asya"), ("southeast_asia", "Güneydoğu Asya"),
        ("anglo", "Kuzey Amerika, Avustralya, Yeni Zelanda"), ("latin_america", "Latin Amerika"), ("caribbean", "Karayipler"), ("north_africa", "Kuzey Afrika"), ("west_africa", "Batı Afrika"),
        ("central_africa", "Orta Afrika"), ("east_africa", "Doğu Afrika"), ("southern_africa", "Güney Afrika"), ("oceania", "Okyanusya"), ("", "Öteki ülkeler"),
    ];

    /// <summary>Shows the countries whose name holds what is typed, and the heads that still have some.</summary>
    private void FindCountries(string text)
    {
        var turkish = new CultureInfo("tr-TR").CompareInfo;
        _firstFound = -1;
        foreach (var (c, (row, _)) in _pickButtons)
        {
            row.Visible = text.Trim() == "" || turkish.IndexOf(CountryName(c), text.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
            if (row.Visible && _firstFound < 0 && text.Trim() != "") _firstFound = c;
        }
        foreach (var (head, grid) in _pickGroups) head.Visible = grid.Visible = grid.GetChildren().OfType<Button>().Any(b => b.Visible);
    }

    private void AddCountries(VBoxContainer lists, string title, IEnumerable<CountryDef> countries)
    {
        var head = Chrome.Label(title, 14, InkFaint, font: Look.Now.Section);
        head.CustomMinimumSize = new Vector2(0, 30);
        head.VerticalAlignment = VerticalAlignment.Bottom;
        lists.AddChild(head);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 4);
        grid.AddThemeConstantOverride("v_separation", 2);
        lists.AddChild(grid);
        _pickGroups.Add((head, grid));
        foreach (var c in countries)
        {
            int country = c.Index;
            var b = new Button { FocusMode = Control.FocusModeEnum.None, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 34), ClipContents = true };
            b.Pressed += () => Pick(country);
            var row = new HBoxContainer { AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 9, MouseFilter = Control.MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 8);
            b.AddChild(row);
            var mark = new CountryMark(new Vector2(27, 18), new Vector2(8, 20));
            mark.Set(c.Tag, Look.Now.CountryInk(c.Color, true));
            row.AddChild(mark);
            var name = Chrome.Label(CountryName(country), 15, Ink);
            name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            name.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            row.AddChild(name);
            _pickButtons[country] = (b, name);
            grid.AddChild(b);
        }
    }

    /// <summary>The chosen country's file at the right: what it is, what can bring its ruler down, and as whom to play it.</summary>
    private void BuildFile()
    {
        _filePlate = new PanelContainer { AnchorLeft = 1, AnchorRight = 1, AnchorTop = 0.5f, AnchorBottom = 0.5f, OffsetRight = -24, Visible = false };
        _filePlate.GrowHorizontal = Control.GrowDirection.Begin;
        _filePlate.GrowVertical = Control.GrowDirection.Both;
        _filePlate.AddThemeStyleboxOverride("panel", Chrome.Plate(18, 16));
        _menu.AddChild(_filePlate);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        _filePlate.AddChild(column);
        _filePage = column;
        BuildGoalPage(_filePlate);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 14);
        column.AddChild(head);
        head.AddChild(_fileFlag = new CountryMark(new Vector2(84, 56), new Vector2(12, 56)));
        var names = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        names.AddThemeConstantOverride("separation", 0);
        head.AddChild(names);
        names.AddChild(_fileName = Chrome.Label("", 26, Ink, head: true));
        names.AddChild(_fileLeader = Chrome.Label("", 15, InkFaint));
        foreach (var l in new[] { _fileName, _fileLeader }) l.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _file = NewSheet(FileText, _ => { });
        _file.CustomMinimumSize = new Vector2(FileText, 0);
        column.AddChild(_file);

        column.AddChild(Chrome.Label("Kimi yöneteceksin", 15, Ink, font: Look.Now.Section));
        var modes = new HBoxContainer();
        modes.AddThemeConstantOverride("separation", 6);
        column.AddChild(modes);
        foreach (var (mode, name) in new[] { (PlayMode.Leader, "Lideri"), (PlayMode.State, "Devleti") })
        {
            var b = TabButton(name, () =>
            {
                _pickMode = mode;
                ShowFile();
            });
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _roleButtons[mode] = b;
            modes.AddChild(b);
        }
        _modeText = Chrome.Label("", 15, Ink);
        _modeText.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _modeText.CustomMinimumSize = new Vector2(FileText, 42);
        _modeText.VerticalAlignment = VerticalAlignment.Top;
        column.AddChild(_modeText);
        _startButton = ActionButton("Hedefleri seç", () => TurnFile(goals: true));
        _startButton.AddThemeFontSizeOverride("font_size", 19);
        column.AddChild(_startButton);
    }

    // ---- showing ---------------------------------------------------------------------------------

    private void OpenMenu()
    {
        if (MenuOpen) return;
        _endScreen.Visible = false;
        _menuWasRunning = !_clock.Paused;
        _clock.Locked = true;
        ShowMenu();
    }

    private void ShowMenu()
    {
        _tip.Visible = false;
        _pick = -1;
        ShowPicked();
        _ui.Visible = false;
        _menu.Visible = _menuPlate.Visible = true;
        _pickPlate.Visible = _filePlate.Visible = false;
        ((Control)_hover.GetParent()).Visible = false;
        _material.SetShaderParameter("hover_id", 0);
        foreach (var child in _menuList.GetChildren()) child.QueueFree();

        if (_player >= 0) Entry("Oyuna dön", CloseMenu, $"{CountryName(_player)}, {FormatDate(World.Today)}", main: true);
        else if (Saves() is [var last, ..]) Entry("Devam et", () => OpenSave(last.Path), SaveTitle(last.Header), main: true);
        Entry("Yeni oyun", NewGameFromMenu, main: _menuList.GetChildren().All(c => c.IsQueuedForDeletion()));
        Entry(_player >= 0 ? "Kaydet ya da aç" : "Kayıtlı oyunlar", OpenSaves);
        Entry("Tam ekran", ToggleFullscreen);
        if (_player < 0) Entry("Görünüm", () => OpenMenuWindow(_looks), Look.Now.NameTr);
        Entry("Künye", () => OpenMenuWindow(_credits));
        Entry("Çık", () =>
        {
            AutoSave();
            GetTree().Quit();
        });
    }

    /// <summary>A line of the menu; with a note, what it leads to stands under it.</summary>
    private void Entry(string text, Action press, string note = "", bool main = false)
    {
        var b = new Button { Text = text, Alignment = HorizontalAlignment.Left, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(0, 50) };
        Chrome.Push(b, main: main, x: 16, y: 8);
        b.AddThemeFontSizeOverride("font_size", 20);
        b.Pressed += press;
        _menuList.AddChild(b);
        if (note == "") return;
        var under = Chrome.Label(note, 15, InkFaint);
        under.CustomMinimumSize = new Vector2(0, 30);
        under.VerticalAlignment = VerticalAlignment.Top;
        _menuList.AddChild(under);
    }

    private void CloseMenu()
    {
        if (!MenuOpen || _player < 0) return;
        CloseSaves();
        CloseMenuWindows();
        _menu.Visible = false;
        _ui.Visible = true;
        _clock.Locked = _ending is not null;
        if (_menuWasRunning) _clock.SetPaused(false);
        UpdatePanels();
        if (_endingUnseen) TellEnding();
        else ShowEnding();
    }

    /// <summary>A new game needs an untouched world: the one behind the first menu, or a fresh scene.</summary>
    private void NewGameFromMenu()
    {
        if (_player >= 0)
        {
            Leave(pick: true);
            return;
        }
        CloseMenuWindows();
        _menuPlate.Visible = false;
        _pickPlate.Visible = _filePlate.Visible = true;
        Pick(Def.CountryIndex(Detailed[0]));
    }

    /// <summary>Leaves the running game, saved, for the menu of a new world.</summary>
    private void Leave(bool pick = false)
    {
        AutoSave();
        _handover = new Handover(_data, _defs, NewWorld(_defs, Def, FreshSeed()), null, "", pick);
        _clock.SetPaused(true);
        GetTree().ReloadCurrentScene();
    }

    private void Pick(int country)
    {
        if (country < 0 || !Def.Countries[country].Playable) return;
        _pick = country;
        ShowPicked();
        ShowFile();
        ResetGoals();
        TurnFile(goals: false);
        // the country to the middle of what the two plates leave free
        if (GetViewport().GetCamera2D() is not MapCamera camera) return;
        var view = GetViewport().GetVisibleRect().Size;
        float left = PickWidth, right = view.X - FileText - 84;
        var land = Def.Provinces.Where(p => World.Provinces.Owner(p.Id) == country).Select(p => Center(p.Id)).ToList();
        if (land.Count == 0) return;
        var box = new Rect2(land[0], Vector2.Zero);
        foreach (var at in land) box = box.Expand(at);
        box = box.Grow(12); // the centres of provinces stop short of the borders
        float zoom = Mathf.Clamp(Mathf.Min((right - left) * 0.62f / box.Size.X, view.Y * 0.5f / box.Size.Y), camera.MinZoom * 1.6f, camera.MinZoom * 22);
        camera.GlideTo(box.GetCenter() - new Vector2(((left + right) / 2 - view.X / 2) / zoom, 0), zoom);
    }

    /// <summary>The chosen country keeps its colour; the others step back.</summary>
    private void ShowPicked()
    {
        foreach (var (c, (row, name)) in _pickButtons)
        {
            Chrome.ListRow(row, c == _pick);
            name.AddThemeColorOverride("font_color", c == _pick ? Chrome.OpenInk : Ink);
        }
        ApplyPaint();
        _data.RefreshAll(World);
    }

    private Color? FadeUnpicked(int province)
    {
        int owner = World.Provinces.Owner(province);
        return owner == _pick || !Def.Province(province).Playable ? null : Look.Now.CountryInk(Def.Countries[owner].Color, true).Lerp(Look.Now.OffMap, 0.68f);
    }

    private void ShowFile()
    {
        int c = _pick;
        var def = _politics.For(c)!;
        var pol = World.Politics;
        _fileFlag.Set(Def.Countries[c].Tag, Look.Now.CountryInk(Def.Countries[c].Color, true));
        _fileName.Text = Look.Now.Title(CountryName(c));
        _fileLeader.Text = $"{def.TitleTr} {pol.LeaderOf(c)!.Name} · {RegimeNames[pol.Label(c)]}";

        var sb = new Sheet();
        var e = World.Economy.Of(c);
        double approval = World.Society.MeanApproval(c), people = World.Society.Population(c);
        sb.Stats(3,
            new Figure("people", "Nüfus", People(people), Tip("population")),
            new Figure("approval", "Onay", $"%{Percent(approval)}", Tip("approval"), Mood: Level(approval, 0.35, 0.5)),
            new Figure("army_power", "Asker", World.Army is { } a && a.Has(c) ? People(a.Men(c)) : "yok", Tip("army_power")),
            new Figure("growth", "Büyüme", $"%{Dec(e.Growth)}", Tip("growth"), Mood: Level(e.Growth, 0, 3)),
            new Figure("inflation", "Enflasyon", $"%{Dec(e.Inflation)}", Tip("inflation"), Mood: e.Inflation > 15 ? -1 : 0),
            new Figure("debt", "Borç", $"%{Dec(e.Debt)}", Tip("debt"), "GSYH'ye oranla"));
        var risk = Stability.Current(World, c);
        Figure Risk(string icon, string label, string tip, double yearly)
            => new(icon, label, yearly < 0.005 ? "yok" : RiskWord(yearly), Tip(tip), yearly < 0.005 ? "" : $"yılda %{Dec(yearly * 100)}", yearly < 0.05 ? 0 : -1);
        sb.Head("İktidarı ne değiştirir");
        sb.Stats(3,
            def.Election is null ? new Figure("law", "Seçim", "yapılmıyor", Tip("election"))
                : !def.Election.Decides ? new Figure("law", "Seçim", "lideri seçmez", Tip("election"))
                : Def.StartDate.AddDays(pol.NextElectionDay(c)) is var when ? new Figure("law", "Seçim", $"{Months[when.Month - 1]} {when.Year}", Tip("election")) : null!,
            Risk("crisis", "Darbe riski", "coup_risk", risk.Coup), Risk("protest", "Devrim riski", "revolution_risk", risk.Revolution));
        _file.Show(sb);

        foreach (var (mode, b) in _roleButtons) Chrome.Tab(b, mode == _pickMode);
        _modeText.Text = _pickMode == PlayMode.Leader
            ? "Bir iktidarı yönetirsin. Seçimi kaybedince ya da darbe veya devrimle devrilince oyun biter."
            : "Devletin kendisini yönetirsin. İktidar değişse de oyun sürer; ülke bütün topraklarını yitirirse biter.";
        _filePlate.ResetSize();
    }

    private void StartPicked()
    {
        int country = _pick;
        _pick = -1;
        _mode = _pickMode;
        _menuWasRunning = false;
        ChoosePlayer(country, picked: true);
        CloseMenu();
        if (GetViewport().GetCamera2D() is MapCamera camera) camera.GlideTo(camera.Position + new Vector2((PickWidth - FileText - 84) / 2 / camera.Zoom.X, 0));
        RefreshMapMode();
        ApplyPaint();
        _data.RefreshAll(World);
        MarkSaved();
        StartGuideOnce();
    }

    /// <summary>The keys and the mouse while the menu is open; the game below hears nothing.</summary>
    private void MenuInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }:
                if (_savePanel.Visible) CloseSaves();
                else if (MenuWindowsClosed()) break;
                else if (_pickPlate.Visible && _goalPage.Visible) TurnFile(goals: false);
                else if (_pickPlate.Visible) ShowMenu();
                else CloseMenu();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F6 }:
                ToggleSaves();
                break;
            case InputEventKey { Pressed: true, Echo: false, Keycode: Key.F11 }:
                ToggleFullscreen();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } click when _pickPlate.Visible && ProvinceAt(click.Position) is > 0 and var p:
                Pick(World.Provinces.Owner(p));
                break;
        }
    }
}
