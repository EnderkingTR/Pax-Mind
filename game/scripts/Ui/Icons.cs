using System.Collections.Generic;
using Godot;

namespace PaxMind.Ui;

/// <summary>
/// The hand-drawn line icons of the interface (assets/icons/ui.json). Drawn in white, so whoever
/// shows one gives it its colour. An unknown key fails loudly.
/// </summary>
public static class Icons
{
    private static Godot.Collections.Dictionary? _source;
    private static readonly Dictionary<string, Texture2D> Made = [];

    public static Texture2D Get(string key)
    {
        if (Made.TryGetValue(key, out var t)) return t;
        _source ??= Json.ParseString(FileAccess.GetFileAsString("res://assets/icons/ui.json")).AsGodotDictionary();
        if (!_source.TryGetValue(key, out var lines)) throw new KeyNotFoundException($"no icon '{key}'");
        var image = new Image();
        image.LoadSvgFromString("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' width='24' height='24' fill='none' stroke='#fff' "
            + $"stroke-width='1.9' stroke-linejoin='round'>{lines.AsString()}</svg>", 4);
        image.GenerateMipmaps();
        return Made[key] = ImageTexture.CreateFromImage(image);
    }

    public static TextureRect Rect(string key, float size, Color ink) => new()
    {
        Texture = Get(key), Modulate = ink, CustomMinimumSize = new Vector2(size, size),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, MouseFilter = Control.MouseFilterEnum.Ignore,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
    };
}
