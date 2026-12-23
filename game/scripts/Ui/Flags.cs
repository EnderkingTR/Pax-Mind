using System;
using System.Collections.Generic;
using Godot;

namespace PaxMind.Ui;

/// <summary>The flags of the countries by tag (TASARIM.md §12.24): small pictures made by tools/flags.</summary>
public static class Flags
{
    private static readonly Dictionary<string, Texture2D?> Made = [];

    /// <summary>Null when the country has no flag.</summary>
    public static Texture2D? Get(string tag)
    {
        if (Made.TryGetValue(tag, out var t)) return t;
        string path = $"res://assets/flags/{tag}.dat"; // a PNG that Godot leaves alone
        if (!FileAccess.FileExists(path)) return Made[tag] = null;
        var image = new Image();
        if (image.LoadPngFromBuffer(FileAccess.GetFileAsBytes(path)) != Error.Ok) return Made[tag] = null;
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
            // every flag in its own proportions, as large as the room allows
            var flag = _flag.GetSize();
            flag = (flag * Mathf.Min(Size.X / flag.X, Size.Y / flag.Y)).Round();
            all = new Rect2(((Size - flag) / 2).Floor(), flag);
            // dulled a little, so a flag does not outshine the panel around it
            DrawTextureRect(_flag, all, false, Colors.White.Lerp(Look.Now.Paper, 0.2f));
            if (_flag.HasAlpha()) return; // not a rectangle (Nepal): no frame around it
        }
        DrawRect(all.Grow(-0.5f), _flag is null ? new Color(Look.Now.Ink, 0.6f) : new Color(Look.Now.Trim, 0.9f), false, 1);
    }
}
