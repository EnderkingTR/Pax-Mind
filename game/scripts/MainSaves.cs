using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Map;
using PaxMind.Core.Saves;
using PaxMind.Map;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// Saved games (TASARIM.md §10.7): the window with the list, F5 to save at once, and the saves the game
/// makes by itself. Opening one reads the save into a new simulation beside the running one; only if
/// that works does the scene start again around it, so nothing of the old game can be left on the screen.
/// </summary>
public partial class Main
{
    private const string QuickName = "Hızlı kayıt", AutoName = "Otomatik kayıt";
    private const int AutoSlots = 3;
    private ulong _autoEveryMs = 90_000; // real time between two of the game's own saves

    /// <summary>What the interface keeps beside the state: whose game it is, the paper, what was read, where one looked.</summary>
    private sealed record Kept(int Player, long AgendaEvents, List<string> Seen, List<string> Answered, List<KeptNote> Notes,
        List<Issue> Issues, List<int> PrintedLeads, Dictionary<string, double> LastFigures, int IssueNumber, int IssueFrom, bool SpecialUnread,
        int Speed, float X, float Y, float Zoom, int Selected,
        PlayMode Mode = PlayMode.State, Reign? Reign = null, Ending? Ending = null, Charter? Charter = null);

    private sealed record KeptNote(string Key, string Title, string Body);

    /// <summary>An opened game, or a new world for the menu (no Kept), on its way from the old scene to the new one, with the data it was built on.</summary>
    private sealed record Handover(MapData Data, GameData Rest, Simulation Sim, Kept? Kept, string Name, bool Pick = false);

    /// <summary>The definitions a world is built from.</summary>
    private sealed record GameData(PaxMind.Core.People.SocietyDefinition Society, PaxMind.Core.Politics.PoliticsDefinition Politics,
        PaxMind.Core.Economy.EconomyDefinition Economy, PaxMind.Core.Diplomacy.DiplomacyDefinition Diplomacy,
        PaxMind.Core.Military.MilitaryDefinition Military, PaxMind.Core.Buildings.BuildingDefinition Buildings)
    {
        public Simulation NewGame(MapDefinition map, ulong seed)
            => new(new WorldState(map, Society, Politics, Economy, Diplomacy, seed, Military, Buildings), seed);
    }

    private static Handover? _handover;

    private GameData _defs = null!;
    private PanelContainer _savePanel = null!;
    private LineEdit _saveName = null!;
    private Button _saveButton = null!;
    private Label _saveNote = null!;
    private VBoxContainer _saveList = null!;
    private ScrollContainer _saveScroll = null!;
    private Control _saveRow = null!;
    private bool _saveWasRunning;
    private string _saveArmed = ""; // the row whose button was pressed once and waits for the second press
    private int _savedDay; // the day of the last save or of opening: past it there is something to lose
    private int _savedSteps;
    private int _autoMonth = -1;
    private ulong _autoAt;
    private bool _autoSaves;
    private string _saveFolder = "";

    private bool Unsaved => _player >= 0 && (World.Day != _savedDay || (_sim.Record?.Steps.Count ?? 0) != _savedSteps);

    // ---- the window ----------------------------------------------------------------------------

    private void BuildSaves(CanvasLayer layer)
    {
        string[] args = OS.GetCmdlineUserArgs();
        _saveFolder = args.FirstOrDefault(a => a.StartsWith("--savedir="))?["--savedir=".Length..] ?? ProjectSettings.GlobalizePath("user://saves");
        // runs for screenshots and checks leave the player's saves alone
        bool asked = args.Contains("--autosave");
        _autoSaves = asked || PlainStart;
        if (asked) _autoEveryMs = 0;
        _autoAt = Time.GetTicksMsec();

        var window = BuildWindow(layer, CloseSaves, 21);
        _savePanel = window.Panel;
        _savePanel.Visible = false;
        window.Title.Text = Look.Now.Title("Kayıtlar");
        _savePanel.AnchorLeft = _savePanel.AnchorRight = 0.5f;
        _savePanel.AnchorTop = _savePanel.AnchorBottom = 0.42f;
        _savePanel.GrowHorizontal = _savePanel.GrowVertical = Control.GrowDirection.Both;
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        window.Body.AddChild(_saveRow = row);
        _saveName = new LineEdit { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MaxLength = 48 };
        _saveName.AddThemeFontSizeOverride("font_size", 16);
        _saveName.TextChanged += _ => NameSaveButton();
        _saveName.TextSubmitted += _ => SaveFromWindow();
        _saveName.GuiInput += e => // the field would keep the first Esc for itself
        {
            if (e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
            _saveName.AcceptEvent();
            CloseSaves();
        };
        row.AddChild(_saveName);
        row.AddChild(_saveButton = ActionButton("Kaydet", SaveFromWindow));
        _saveNote = Chrome.Label("", 14, InkFaint);
        window.Body.AddChild(_saveNote);
        var scroll = _saveScroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        Chrome.KeepWheel(scroll);
        window.Body.AddChild(scroll);
        _saveList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _saveList.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(_saveList);
    }

    private void ToggleSaves()
    {
        if (_savePanel.Visible) CloseSaves();
        else OpenSaves();
    }

    private void OpenSaves()
    {
        if (_savePanel.Visible) return;
        ClosePaper();
        CloseMenuWindows();
        _tip.Visible = false;
        _saveWasRunning = !_clock.Paused;
        if (_saveWasRunning) _clock.SetPaused(true);
        _saveRow.Visible = _player >= 0;
        _saveName.Text = _player >= 0 ? $"{CountryName(_player)}, {FormatDate(World.Today)}" : "";
        _savePanel.Visible = true;
        ShowSaves();
    }

    private void CloseSaves()
    {
        if (!_savePanel.Visible) return;
        _savePanel.Visible = false;
        _saveArmed = "";
        _saveName.ReleaseFocus();
        if (_saveWasRunning && _clock.Paused) _clock.SetPaused(false);
    }

    private void ShowSaves()
    {
        var saves = Saves();
        foreach (var child in _saveList.GetChildren()) child.QueueFree();
        _saveNote.Text = saves.Count == 0 ? "Henüz kayıt yok."
            : "Oyun kendi kendine de kaydeder: ay başlarında ve pencere kapanırken.";
        foreach (var (path, save) in saves) _saveList.AddChild(SaveRow(path, save));
        _saveScroll.CustomMinimumSize = new Vector2(660, Math.Min(saves.Count, 7) * 58);
        NameSaveButton();
    }

    private Control SaveRow(string path, SaveHeader save)
    {
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", Chrome.CellBox(9, 6));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        box.AddChild(row);
        int country = ByTag(save.Player);
        var flag = new CountryMark(new Vector2(42, 28), new Vector2(10, 32));
        if (country >= 0) flag.Set(save.Player, Look.Now.CountryInk(Def.Countries[country].Color, true));
        row.AddChild(flag);
        var text = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 0);
        row.AddChild(text);
        var name = Chrome.Label(save.Name, 16, Ink);
        name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        text.AddChild(name);
        var under = Chrome.Label($"{SaveTitle(save)} · {save.Leader}, onay %{Percent(save.Approval)}", 14, InkFaint);
        under.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        text.AddChild(under);
        var at = Chrome.Label(When(save.SavedAt), 14, InkFaint);
        at.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        row.AddChild(at);

        // both take something away, so both ask by changing into the question
        bool opening = _saveArmed == "open:" + path, deleting = _saveArmed == "delete:" + path;
        var open = SmallButton(opening ? "Kaydetmeden aç" : "Aç", true);
        open.TooltipText = opening ? "Şu anki oyunun kaydedilmemiş günleri kaybolur." : "";
        Chrome.Push(open, main: opening);
        open.Pressed += () =>
        {
            if (Unsaved && !opening) Arm("open:" + path);
            else OpenSave(path);
        };
        var delete = SmallButton(deleting ? "Silinsin" : "Sil", true);
        Chrome.Push(delete, main: deleting);
        delete.Pressed += () =>
        {
            if (!deleting) { Arm("delete:" + path); return; }
            try { File.Delete(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ShowToast("Kayıt silinemedi."); }
            Arm("");
        };
        foreach (var b in new[] { open, delete })
        {
            b.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
            row.AddChild(b);
        }
        return box;
    }

    /// <summary>"Sırbistan, 6 Nisan 2027": whose game and when.</summary>
    private string SaveTitle(SaveHeader save)
    {
        string whose = ByTag(save.Player) is var c and >= 0 ? CountryName(c) : save.Player;
        return $"{whose}, {(DateOnly.TryParse(save.Date, CultureInfo.InvariantCulture, out var d) ? FormatDate(d) : save.Date)}";
    }

    private void Arm(string what)
    {
        _saveArmed = what;
        ShowSaves();
    }

    /// <summary>"bugün 14.05", "dün 9.30", "3 Aralık 21.10".</summary>
    private static string When(string savedAt)
    {
        if (!DateTime.TryParse(savedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)) return "";
        int days = (DateTime.Today - t.Date).Days;
        string day = days == 0 ? "bugün" : days == 1 ? "dün" : t.Year == DateTime.Today.Year ? $"{t.Day} {Months[t.Month - 1]}" : $"{t.Day} {Months[t.Month - 1]} {t.Year}";
        return $"{day} {t.Hour}.{t.Minute:00}";
    }

    private void NameSaveButton()
        => _saveButton.Text = Saves().Any(s => !s.Header.Auto && s.Header.Name == _saveName.Text.Trim()) ? "Üzerine yaz" : "Kaydet";

    // ---- writing ---------------------------------------------------------------------------------

    /// <summary>Every save in the folder, the newest first. Files that are no saves are passed over.</summary>
    private List<(string Path, SaveHeader Header)> Saves()
    {
        var list = new List<(string, SaveHeader)>();
        if (!Directory.Exists(_saveFolder)) return list;
        foreach (string path in Directory.GetFiles(_saveFolder, "*.pax"))
        {
            try
            {
                using var file = File.OpenRead(path);
                if (SaveGame.Peek(file) is { } header) list.Add((path, header));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return [.. list.OrderByDescending(s => s.Item2.SavedAt, StringComparer.Ordinal)];
    }

    private void SaveFromWindow()
    {
        string name = _saveName.Text.Trim();
        if (name.Length == 0) return;
        string? same = Saves().FirstOrDefault(s => !s.Header.Auto && s.Header.Name == name).Path;
        if (!Save(same ?? FreePath(), name)) return;
        CloseSaves();
        ShowToast($"Kaydedildi: {name}");
    }

    /// <summary>F5: one save that each press writes over.</summary>
    private void QuickSave()
    {
        if (_player < 0) { ShowToast("Kaydetmek için önce bir ülke seç."); return; }
        if (Save(Path.Combine(_saveFolder, "hizli.pax"), QuickName)) ShowToast($"Hızlı kayıt alındı: {FormatDate(World.Today)}");
    }

    /// <summary>At the start of a month, but not more often than time really passes for the player.</summary>
    private void AutoSaveMonthly()
    {
        int month = World.Today.Year * 12 + World.Today.Month;
        if (month == _autoMonth) return;
        bool first = _autoMonth < 0;
        _autoMonth = month;
        if (!first && Time.GetTicksMsec() - _autoAt >= _autoEveryMs) AutoSave();
    }

    /// <summary>Writes over the oldest of the game's own saves.</summary>
    private void AutoSave()
    {
        if (!_autoSaves || !Unsaved) return;
        _autoAt = Time.GetTicksMsec();
        var slots = Enumerable.Range(1, AutoSlots).Select(n => Path.Combine(_saveFolder, $"otomatik-{n}.pax"));
        string slot = slots.OrderBy(p => File.Exists(p) ? File.GetLastWriteTimeUtc(p) : DateTime.MinValue).First();
        Save(slot, AutoName, auto: true);
    }

    private string FreePath()
    {
        string stem = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        string path = Path.Combine(_saveFolder, stem + ".pax");
        for (int n = 2; File.Exists(path); n++) path = Path.Combine(_saveFolder, $"{stem}-{n}.pax");
        return path;
    }

    private bool Save(string path, string name, bool auto = false)
    {
        try
        {
            Directory.CreateDirectory(_saveFolder);
            var header = new SaveHeader(0, 0, "", 0, "", Def.Countries[_player].Tag, name, auto, DateTime.Now.ToString("s", CultureInfo.InvariantCulture),
                World.Politics.LeaderOf(_player)?.Name ?? "", World.Society.Has(_player) ? World.Society.MeanApproval(_player) : 0);
            // into a file beside it first: a power cut leaves the old save whole
            string draft = path + ".yeni";
            using (var file = File.Create(draft)) SaveGame.Write(file, _sim, header, JsonSerializer.SerializeToUtf8Bytes(Keep()));
            File.Move(draft, path, overwrite: true);
            MarkSaved();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            GD.PushError($"save failed: {e.Message}");
            ShowToast("Oyun kaydedilemedi: dosya yazılamıyor.");
            return false;
        }
    }

    private void MarkSaved()
    {
        _savedDay = World.Day;
        _savedSteps = _sim.Record?.Steps.Count ?? 0;
    }

    private Kept Keep()
    {
        var camera = GetViewport().GetCamera2D();
        var events = World.Events.All;
        return new Kept(_player, _agendaEvents, [.. _agendaSeen], [.. _agendaAnswered], [.. _notes.Select(n => new KeptNote(n.Key, n.Title, n.Body))],
            _issues, [.. Enumerable.Range(0, events.Count).Where(i => _printedLeads.Contains(events[i]))], _lastFigures, _issueNumber, _issueFrom, _specialUnread,
            _clock.Speed, camera.Position.X, camera.Position.Y, camera.Zoom.X, _selected, _mode, _reign, _ending, _charter);
    }

    // ---- opening ---------------------------------------------------------------------------------

    private void OpenSave(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var header = SaveGame.Peek(file) ?? throw new SaveException("not a save");
            file.Position = 0;
            var sim = _defs.NewGame(Def, header.Seed);
            byte[] view = SaveGame.Read(file, sim);
            var kept = JsonSerializer.Deserialize<Kept>(view) ?? throw new SaveException("no view in the save");
            _handover = new Handover(_data, _defs, sim, kept, header.Name);
        }
        catch (Exception e) when (e is SaveException or IOException or UnauthorizedAccessException or JsonException)
        {
            GD.PushError($"opening {path} failed: {e.Message}");
            ShowToast("Bu kayıt açılamadı: oyunun başka bir sürümünden ya da dosya bozuk.");
            return;
        }
        _clock.SetPaused(true);
        GetTree().ReloadCurrentScene();
    }

    /// <summary>The new scene takes up the opened game where the old one was saved; time stands still.</summary>
    private void Resume(Kept k, string name, MapCamera camera)
    {
        _player = k.Player;
        _agendaEvents = k.AgendaEvents;
        _agendaSeen.UnionWith(k.Seen);
        _agendaAnswered.UnionWith(k.Answered);
        foreach (var n in k.Notes) _notes.Add(new AgendaItem(n.Key, n.Title, n.Body, [new("Anlaşıldı", () => { })], Note: true));
        _issues.Clear();
        _issues.AddRange(k.Issues);
        _printedLeads.Clear();
        foreach (int i in k.PrintedLeads) _printedLeads.Add(World.Events.All[i]);
        _lastFigures = k.LastFigures;
        _issueNumber = k.IssueNumber;
        _issueFrom = k.IssueFrom;
        _specialUnread = k.SpecialUnread;
        StylePaperButton();
        _clock.SetSpeed(k.Speed);
        camera.Position = new Vector2(k.X, k.Y);
        camera.Zoom = new Vector2(k.Zoom, k.Zoom);
        _mode = k.Mode;
        BeginReign();
        if (k.Reign is not null) _reign = k.Reign;
        _ending = k.Ending;
        _charter = k.Charter;
        _clock.Locked = _ending is not null;
        MarkSaved();
        SetMapMode(MapMode.Political);
        if (k.Selected != 0) SelectProvince(k.Selected);
        else ShowSelection();
        RefreshUnits();
        UpdateAgenda();
        ShowEnding();
        ShowToast($"Açıldı: {name}, {FormatDate(World.Today)}");
    }

    public override void _Notification(int what)
    {
        // closing the window loses nothing
        if (what == NotificationWMCloseRequest && _saveList is not null) AutoSave();
    }

    public override void _ExitTree()
    {
        if (_top is null) return; // nothing was built
        // the window outlives the scene when a save is opened
        GetViewport().SizeChanged -= FitPolicies;
        GetViewport().SizeChanged -= FitInfo;
        GetViewport().SizeChanged -= FitPaper;
    }

    private void FitPaper() => _paper.Fit();
}
