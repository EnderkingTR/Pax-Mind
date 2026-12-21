using System.Collections.Generic;
using System.Linq;
using Godot;

namespace PaxMind;

/// <summary>
/// First-game guide (TASARIM.md §12.6): a short row of steps in a small box above the map modes.
/// Most steps move on when the player does what they say; the rest have a "Devam" button. The
/// texts are in assets/text/guide_tr.json; this file only knows when a step is done. Finishing or
/// closing it is remembered in user://settings.cfg, and the "Rehber" button starts it again.
/// </summary>
public partial class Main
{
    private const string SettingsPath = "user://settings.cfg";

    private sealed record GuideStep(string Key, string Title, string Text, bool Next);

    private readonly List<GuideStep> _guide = [];
    private int _guideStep = -1; // -1: not showing
    private PanelContainer _guidePanel = null!;
    private Label _guideTitle = null!;
    private Label _guideText = null!;
    private Button _guideNext = null!;

    private void BuildGuide(CanvasLayer layer)
    {
        var json = Json.ParseString(FileAccess.GetFileAsString("res://assets/text/guide_tr.json")).AsGodotDictionary();
        foreach (var v in json["steps"].AsGodotArray())
        {
            var s = v.AsGodotDictionary();
            _guide.Add(new GuideStep(s["key"].AsString(), s["title"].AsString(), s["text"].AsString(), s.ContainsKey("next") && s["next"].AsBool()));
        }

        _guidePanel = new PanelContainer { Visible = false, CustomMinimumSize = new Vector2(500, 0) };
        var style = PanelStyle();
        style.SetBorderWidthAll(2);
        _guidePanel.AddThemeStyleboxOverride("panel", style);
        _guidePanel.AnchorLeft = _guidePanel.AnchorRight = 0.5f;
        _guidePanel.AnchorTop = _guidePanel.AnchorBottom = 1;
        _guidePanel.GrowHorizontal = Control.GrowDirection.Both;
        _guidePanel.GrowVertical = Control.GrowDirection.Begin;
        _guidePanel.OffsetBottom = -100; // above the map modes
        layer.AddChild(_guidePanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        _guidePanel.AddChild(column);
        _guideTitle = new Label();
        _guideTitle.AddThemeColorOverride("font_color", Ink);
        _guideTitle.AddThemeFontSizeOverride("font_size", 18);
        column.AddChild(_guideTitle);
        _guideText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(470, 0) };
        _guideText.AddThemeColorOverride("font_color", Ink);
        column.AddChild(_guideText);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        row.AddThemeConstantOverride("separation", 8);
        column.AddChild(row);
        var close = ClockButton("Rehberi kapat", () => EndGuide());
        close.AddThemeColorOverride("font_color", InkFaint);
        row.AddChild(close);
        _guideNext = ActionButton("Devam", () => ShowGuideStep(_guideStep + 1));
        row.AddChild(_guideNext);
    }

    private Button BuildGuideButton()
    {
        var b = ClockButton("Rehber", () => ShowGuideStep(0));
        b.TooltipText = "İlk oyun rehberini baştan açar";
        b.AddThemeColorOverride("font_color", Ink);
        return b;
    }

    /// <summary>Opens the guide at the start of the first game, and only then.</summary>
    private void StartGuideOnce()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(SettingsPath) == Error.Ok && cfg.GetValue("guide", "done", false).AsBool()) return;
        ShowGuideStep(0);
    }

    private void ShowGuideStep(int step)
    {
        // a step already done is skipped: a player who chose a country before opening the guide starts further on
        while (step < _guide.Count && GuideDone(_guide[step].Key) && !_guide[step].Next) step++;
        if (step >= _guide.Count)
        {
            EndGuide();
            return;
        }
        _guideStep = step;
        var s = _guide[step];
        _guideTitle.Text = s.Title;
        _guideText.Text = s.Text;
        _guideNext.Visible = s.Next;
        _guideNext.Text = step == _guide.Count - 1 ? "Bitir" : "Devam";
        _guidePanel.Visible = true;
    }

    private void EndGuide()
    {
        _guideStep = -1;
        _guidePanel.Visible = false;
        var cfg = new ConfigFile();
        cfg.Load(SettingsPath);
        cfg.SetValue("guide", "done", true);
        cfg.Save(SettingsPath);
    }

    /// <summary>Whether the player has done what a step asks.</summary>
    private bool GuideDone(string key) => key switch
    {
        "select" => _selected != 0 || _player >= 0,
        "play" => _player >= 0,
        "time" => !_clock.Paused,
        "menu" => IsOpen("policies") && _player >= 0,
        "policy" => _player >= 0 && World.Politics.Has(_player) && World.Politics.Bills(_player).Any(b => b.Proposer < 0),
        "foreign" => _player >= 0 && _selected != 0 && World.Provinces.Owner(_selected) != _player,
        "mapmode" => _mapMode == MapMode.Relations,
        _ => false,
    };

    public override void _Process(double delta)
    {
        if (_guideStep < 0) return;
        if (GuideDone(_guide[_guideStep].Key)) ShowGuideStep(_guideStep + 1);
    }
}
