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
        _bugPanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(560, 0) };
        var style = PanelStyle();
        style.SetBorderWidthAll(2);
        style.ContentMarginLeft = style.ContentMarginRight = 20;
        style.ContentMarginTop = style.ContentMarginBottom = 16;
        _bugPanel.AddThemeStyleboxOverride("panel", style);
        _bugPanel.AnchorLeft = _bugPanel.AnchorRight = 0.5f;
        _bugPanel.AnchorTop = _bugPanel.AnchorBottom = 0.3f;
        _bugPanel.GrowHorizontal = _bugPanel.GrowVertical = Control.GrowDirection.Both;
        layer.AddChild(_bugPanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        _bugPanel.AddChild(column);
        var title = new Label { Text = "Hata raporu" };
        title.AddThemeColorOverride("font_color", Ink);
        title.AddThemeFontSizeOverride("font_size", 21);
        column.AddChild(title);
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

    /// <summary>The folder for bug reports: bugs/ next to game/ when run from the repository.</summary>
    private static string BugFolder()
    {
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
        sb.Append($"not: {record.Note}\n");
        sb.Append($"tarih: {World.Today:yyyy-MM-dd} (gün {World.Day}), oyuncu: {record.Player}, hash {record.EndHash}\n\n");
        foreach (var e in World.Events.Recent(300).Reverse())
            sb.Append($"{Def.StartDate.AddDays(e.Day):yyyy-MM-dd} {Def.Countries[e.Country].Tag} {e.Kind} {e.Subject} :: {StripBbcode(EventText(e))}\n");
        File.WriteAllText(Path.Combine(dir, "events.txt"), sb.ToString(), new UTF8Encoding(false));
        CloseBugReport();
        ShowToast($"Hata raporu kaydedildi: bugs/{Path.GetFileName(dir)}");
    }

    private static string StripBbcode(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"\[[^\]]*\]", "");

    /// <summary>A short line at the bottom of the screen that fades after a few seconds.</summary>
    private void ShowToast(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeColorOverride("font_color", Ink);
        label.AddThemeFontSizeOverride("font_size", 16);
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", PanelStyle());
        panel.AddChild(label);
        panel.AnchorLeft = panel.AnchorRight = 0.5f;
        panel.AnchorTop = panel.AnchorBottom = 0.9f;
        panel.GrowHorizontal = panel.GrowVertical = Control.GrowDirection.Both;
        _bugPanel.GetParent().AddChild(panel);
        GetTree().CreateTimer(4).Timeout += panel.QueueFree;
    }
}
