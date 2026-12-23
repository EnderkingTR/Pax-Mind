using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using PaxMind.Ui;
using FileAccess = Godot.FileAccess;

namespace PaxMind;

/// <summary>
/// Two windows of the main menu (TASARIM.md §12.23): the credits, which the licences of the data and
/// the fonts ask for, and the choice of the style while the style trial lasts (§12.7).
/// </summary>
public partial class Main
{
    private const float CreditsWidth = 640;

    /// <summary>Set in project.godot; the package and the bug reports carry it.</summary>
    private static string Version => ProjectSettings.GetSetting("application/config/version").AsString();

    private PanelContainer _credits = null!, _looks = null!;

    private void BuildMenuWindows(CanvasLayer layer)
    {
        (_credits, var body) = MenuWindow(layer, "Künye");
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(CreditsWidth, 560) };
        Chrome.KeepWheel(scroll);
        body.AddChild(scroll);
        var list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(list);
        FillCredits(list);

        (_looks, body) = MenuWindow(layer, "Görünüm");
        body.AddChild(Chrome.Label("Seçim deneme sürecine aittir. Hangisini beğendiğini yaz.", 15, InkFaint));
        foreach (var look in Look.Offered) body.AddChild(LookRow(look));
    }

    private (PanelContainer Panel, VBoxContainer Body) MenuWindow(CanvasLayer layer, string title)
    {
        var window = BuildWindow(layer, CloseMenuWindows, 21);
        window.Panel.Visible = false;
        window.Title.Text = Look.Now.Title(title);
        window.Panel.AnchorLeft = window.Panel.AnchorRight = window.Panel.AnchorTop = window.Panel.AnchorBottom = 0.5f;
        window.Panel.OffsetLeft = window.Panel.OffsetRight = MenuWidth / 2; // the middle of what the menu leaves free
        window.Panel.GrowHorizontal = window.Panel.GrowVertical = Control.GrowDirection.Both;
        return (window.Panel, window.Body);
    }

    /// <summary>Closes the menu's own windows; false if none was open.</summary>
    private bool MenuWindowsClosed()
    {
        bool open = _credits.Visible || _looks.Visible;
        _credits.Visible = _looks.Visible = false;
        return open;
    }

    private void CloseMenuWindows() => MenuWindowsClosed();

    private void OpenMenuWindow(PanelContainer panel)
    {
        bool open = panel.Visible;
        CloseSaves();
        CloseMenuWindows();
        panel.Visible = !open;
    }

    private static void FillCredits(VBoxContainer list)
    {
        void Row(string what, string licence)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 16);
            var text = Chrome.Label(what, 15, Ink);
            text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            text.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            row.AddChild(text);
            var right = Chrome.Label(licence, 14, InkFaint);
            right.CustomMinimumSize = new Vector2(112, 0);
            right.VerticalAlignment = VerticalAlignment.Top;
            right.SizeFlagsVertical = Control.SizeFlags.Fill;
            row.AddChild(right);
            list.AddChild(row);
        }

        foreach (var v in Json.ParseString(FileAccess.GetFileAsString("res://assets/text/credits_tr.json")).AsGodotDictionary()["sections"].AsGodotArray())
        {
            var section = v.AsGodotDictionary();
            var head = Chrome.Label(section["title"].AsString(), 16, Ink, font: Look.Now.Section);
            head.CustomMinimumSize = new Vector2(0, 34);
            head.VerticalAlignment = VerticalAlignment.Bottom;
            list.AddChild(head);
            if (section.TryGetValue("rows", out var rows))
                foreach (var r in rows.AsGodotArray()) Row(r.AsGodotArray()[0].AsString(), r.AsGodotArray()[1].AsString());
            if (section.ContainsKey("photos"))
                foreach (var p in Json.ParseString(FileAccess.GetFileAsString("res://assets/pictures/sources.json")).AsGodotDictionary().Values)
                {
                    var photo = p.AsGodotDictionary();
                    Row($"{Path.GetFileNameWithoutExtension(photo["title"].AsString())}: {photo["artist"].AsString()}", photo["license"].AsString() == "CC0" ? "CC0" : "kamu malı");
                }
            if (!section.TryGetValue("note", out var note)) continue;
            var under = Chrome.Label(note.AsString(), 14, InkFaint);
            under.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            list.AddChild(under);
        }
    }

    /// <summary>A style by its name and its own colours: panel, red, land and sea.</summary>
    private Button LookRow(Look look)
    {
        var b = new Button { FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(420, 44) };
        Chrome.ListRow(b, look.Key == Look.Now.Key);
        b.Pressed += () => ChangeLook(look);
        var row = new HBoxContainer { AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 12, OffsetRight = -12, MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 4);
        b.AddChild(row);
        var name = Chrome.Label(look.NameTr, 16, look.Key == Look.Now.Key ? Chrome.OpenInk : Ink);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        name.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        row.AddChild(name);
        foreach (var colour in new[] { look.Paper, look.Accent, look.CountryInk(Def.Countries[Def.CountryIndex("TUR")].Color, true), look.Sea })
        {
            var patch = Chrome.Swatch(28, 20);
            patch.Color = colour;
            patch.MouseFilter = Control.MouseFilterEnum.Ignore;
            row.AddChild(patch);
        }
        return b;
    }

    /// <summary>The interface is built in one style, so a new one starts the scene again around the same world.</summary>
    private void ChangeLook(Look look)
    {
        CloseMenuWindows();
        if (look.Key == Look.Now.Key || _player >= 0) return;
        Look.Change(look);
        var cfg = new ConfigFile();
        cfg.Load(SettingsPath);
        cfg.SetValue("look", "style", look.Key);
        cfg.Save(SettingsPath);
        _handover = new Handover(_data, _defs, _sim, null, "");
        GetTree().ReloadCurrentScene();
    }

    /// <summary>The style asked for on the command line, else the one the player chose, else the default.</summary>
    private static void ChooseLook()
    {
        if (_handover is not null) return; // the scene started again: the style is set
        var cfg = new ConfigFile();
        if (PlainStart && cfg.Load(SettingsPath) == Error.Ok) Look.Choose(cfg.GetValue("look", "style", "").AsString());
        if (OS.GetCmdlineUserArgs().LastOrDefault(a => a.StartsWith("--style=")) is { } asked) Look.Choose(asked["--style=".Length..]);
    }

    /// <summary>Debug argument --licences=file: writes the licences of the engine and all it holds, for the package.</summary>
    private bool WriteLicences()
    {
        string? path = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--licences="))?["--licences=".Length..];
        if (path is null) return false;
        var sb = new StringBuilder($"GODOT ENGINE\n\n{Engine.GetLicenseText()}\n\nTHIRD PARTY COMPONENTS\n\n");
        foreach (var part in Engine.GetCopyrightInfo())
        {
            sb.Append($"{part["name"].AsString()}\n");
            foreach (var p in part["parts"].AsGodotArray())
            {
                var d = p.AsGodotDictionary();
                foreach (string line in d["copyright"].AsStringArray()) sb.Append($"  (c) {line}\n");
                sb.Append($"  License: {d["license"].AsString()}\n");
            }
            sb.Append('\n');
        }
        sb.Append("LICENSE TEXTS\n\n");
        foreach (var (name, text) in Engine.GetLicenseInfo()) sb.Append($"---- {name.AsString()} ----\n\n{text.AsString()}\n\n");
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        GetTree().Quit();
        return true;
    }
}
