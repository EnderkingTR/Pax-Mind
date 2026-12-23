using System;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using PaxMind.Core;

namespace PaxMind;

/// <summary>
/// The bug report (TASARIM.md §10.6): F9 pauses the game and asks what went wrong; the answer,
/// a screenshot, the recent events and the game record go to bugs/ at the repository root. The
/// record replays the game tick for tick in the headless runner (--replay).
/// </summary>
public partial class Main
{
    private PanelContainer _bugPanel = null!;
    private LineEdit _bugNote = null!;
    private Image? _bugShot;
    private bool _bugWasPaused;

    private void BuildBugReport(CanvasLayer layer)
    {
        var window = BuildWindow(layer, CloseBugReport, 21);
        _bugPanel = window.Panel;
        _bugPanel.Visible = false;
        window.Title.Text = PaxMind.Ui.Look.Now.Title("Hata raporu");
        _bugPanel.AnchorLeft = _bugPanel.AnchorRight = 0.5f;
        _bugPanel.AnchorTop = _bugPanel.AnchorBottom = 0.3f;
        _bugPanel.GrowHorizontal = _bugPanel.GrowVertical = Control.GrowDirection.Both;
        var column = window.Body;
        var help = InfoLabel();
        help.CustomMinimumSize = new Vector2(520, 0);
        help.Text = "Ne bekliyordun, ne oldu? Bir cümle yeter. Oyunun bu ana kadarki kaydı ve ekran görüntüsü de saklanır.";
        column.AddChild(help);
        _bugNote = new LineEdit { PlaceholderText = "örneğin: barıştan sonra birliklerim Suriye'de kaldı", CustomMinimumSize = new Vector2(520, 0) };
        _bugNote.AddThemeFontSizeOverride("font_size", 16);
        _bugNote.TextSubmitted += _ => SaveBugReport();
        column.AddChild(_bugNote);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        column.AddChild(row);
        var save = SmallButton("Kaydet", true);
        save.Pressed += SaveBugReport;
        row.AddChild(save);
        var cancel = SmallButton("Vazgeç", true);
        cancel.Pressed += CloseBugReport;
        row.AddChild(cancel);
    }

    private void OpenBugReport()
    {
        if (_bugPanel.Visible) return;
        _bugShot = GetViewport().GetTexture().GetImage(); // the last frame, before the window covers it
        _bugWasPaused = _clock.Paused;
        _clock.SetPaused(true);
        _bugNote.Text = "";
        _bugPanel.Visible = true;
        _bugNote.GrabFocus();
    }

    private void CloseBugReport()
    {
        _bugPanel.Visible = false;
        _bugNote.ReleaseFocus();
        if (!_bugWasPaused) _clock.SetPaused(false);
    }

    /// <summary>The folder for bug reports: bugs/ next to game/ when run from the repository, the player's own folder in the package.</summary>
    private static string BugFolder()
    {
        if (OS.HasFeature("template")) return ProjectSettings.GlobalizePath("user://hata-raporlari");
        string game = ProjectSettings.GlobalizePath("res://");
        return Path.GetFullPath(Path.Combine(game, "..", "bugs"));
    }

    private void SaveBugReport()
    {
        if (_sim.Record is not { } record) { CloseBugReport(); return; }
        string dir = Path.Combine(BugFolder(), DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dir);
        string json;
        lock (record)
        {
            record.Player = _player >= 0 ? Def.Countries[_player].Tag : "";
            record.EndDay = World.Day;
            record.EndHash = World.ComputeHash().ToString("X16");
            record.Note = _bugNote.Text.Trim();
            json = record.ToJson();
        }
        File.WriteAllText(Path.Combine(dir, "record.json"), json, new UTF8Encoding(false));
        _bugShot?.SavePng(Path.Combine(dir, "shot.png"));

        // what the player saw: the note, the date, and the last events in plain text
        var sb = new StringBuilder();
        sb.Append($"not: {record.Note}\nsürüm: {Version}\n");
        sb.Append($"tarih: {World.Today:yyyy-MM-dd} (gün {World.Day}), oyuncu: {record.Player}, hash {record.EndHash}\n\n");
        foreach (var e in World.Events.Recent(300).Reverse())
            sb.Append($"{Def.StartDate.AddDays(e.Day):yyyy-MM-dd} {Def.Countries[e.Country].Tag} {e.Kind} {e.Subject} :: {StripBbcode(EventText(e))}\n");
        File.WriteAllText(Path.Combine(dir, "events.txt"), sb.ToString(), new UTF8Encoding(false));
        CloseBugReport();
        ShowToast($"Hata raporu kaydedildi: {Path.GetFileName(Path.GetDirectoryName(dir))}/{Path.GetFileName(dir)}");
        if (OS.HasFeature("template")) OS.ShellShowInFileManager(dir); // the player sends the folder
    }

    private static string StripBbcode(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\[[^\]]*\]", "");

    /// <summary>A short line at the bottom of the screen that fades after a few seconds.</summary>
    private void ShowToast(string text)
    {
        var label = PaxMind.Ui.Chrome.Label(text, 16, Ink);
        var panel = new PanelContainer { Theme = _bugPanel.Theme };
        panel.AddThemeStyleboxOverride("panel", PaxMind.Ui.Chrome.Plate(12, 6));
        panel.AddChild(label);
        panel.AnchorLeft = panel.AnchorRight = 0.5f;
        panel.AnchorTop = panel.AnchorBottom = 0.86f; // above the map modes
        panel.GrowHorizontal = panel.GrowVertical = Control.GrowDirection.Both;
        _top.AddChild(panel);
        GetTree().CreateTimer(4).Timeout += panel.QueueFree;
    }
}
