using System;
using System.Collections.Generic;
using Godot;

namespace PaxMind.Ui;

/// <summary>The flags of the countries, plain vector drawings by tag (assets/flags/flags.json).</summary>
public static class Flags
{
    private static Godot.Collections.Dictionary? _source;
    private static readonly Dictionary<string, Texture2D?> Made = [];

    /// <summary>Null when the country has no flag drawn.</summary>
    public static Texture2D? Get(string tag)
    {
        if (Made.TryGetValue(tag, out var t)) return t;
        _source ??= Json.ParseString(FileAccess.GetFileAsString("res://assets/flags/flags.json")).AsGodotDictionary();
        if (!_source.TryGetValue(tag, out var lines)) return Made[tag] = null;
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 90 60' width='90' height='60'>{lines.AsString()}</svg>", 2);
        image.GenerateMipmaps();
        return Made[tag] = ImageTexture.CreateFromImage(image);
    }
}

/// <summary>Stands for a country: its flag in a style that shows flags, else a patch of its colour on the map.</summary>
public partial class CountryMark : Control
{
    private Texture2D? _flag;
    private Color _colour;

    public CountryMark(Vector2 flag, Vector2 patch)
    {
        CustomMinimumSize = Look.Now.Flags ? flag : patch;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
    }

    public void Set(string tag, Color colour)
    {
        _flag = Look.Now.Flags ? Flags.Get(tag) : null;
        _colour = colour;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var all = new Rect2(Vector2.Zero, Size);
        if (_flag is null) DrawRect(all, _colour);
        else
        {
            DrawTextureRect(_flag, all, false);
            // dulled a little, so a flag does not outshine the panel around it
            DrawRect(all, new Color(Look.Now.Paper, 0.16f));
        }
        DrawRect(new Rect2(0.5f, 0.5f, Size.X - 1, Size.Y - 1), _flag is null ? new Color(Look.Now.Ink, 0.6f) : new Color(Look.Now.Trim, 0.9f), false, 1);
    }
}
