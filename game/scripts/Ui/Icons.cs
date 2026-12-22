using System.Collections.Generic;
using Godot;

namespace PaxMind.Ui;

/// <summary>
/// The hand-drawn icons of the interface (assets/icons/ui.json): solid shapes with their details cut out,
/// like stamps. Drawn in white, so whoever shows one gives it its colour. An unknown key fails loudly.
/// </summary>
public static class Icons
{
    private static Godot.Collections.Dictionary? _source;
    private static readonly Dictionary<string, Texture2D> Made = [];

    public static Texture2D Get(string key)
    {
        if (Made.TryGetValue(key, out var t)) return t;
        _source ??= Json.ParseString(FileAccess.GetFileAsString("res://assets/icons/ui.json")).AsGodotDictionary();
        if (!_source.TryGetValue(key, out var found)) throw new KeyNotFoundException($"no icon '{key}'");
        var parts = found.AsGodotDictionary();
        string Part(string name) => parts.TryGetValue(name, out var p) ? p.AsString() : "";
        const string solid = "<g fill='#fff'>", lines = "<g fill='none' stroke='#fff' stroke-width='1.6' stroke-linejoin='round'>";
        var image = Drawn($"{solid}{Part("fill")}</g>{lines}{Part("line")}</g>");
        string cut = Part("cut"), hole = Part("hole"), top = Part("top");
        if (cut != "" || hole != "")
        {
            var taken = Drawn($"{lines}{cut}</g>{solid}{hole}</g>");
            for (int y = 0; y < image.GetHeight(); y++)
                for (int x = 0; x < image.GetWidth(); x++)
                    image.SetPixel(x, y, new Color(1, 1, 1, image.GetPixel(x, y).A * (1 - taken.GetPixel(x, y).A)));
        }
        if (top != "") image.BlendRect(Drawn($"{solid}{top}</g>"), new Rect2I(Vector2I.Zero, image.GetSize()), Vector2I.Zero);
        image.GenerateMipmaps();
        return Made[key] = ImageTexture.CreateFromImage(image);
    }

    private static Image Drawn(string content)
    {
        var image = new Image();
        image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 24 24' width='24' height='24'>{content}</svg>", 4);
        return image;
    }

    public static TextureRect Rect(string key, float size, Color ink) => new()
    {
        Texture = Get(key), Modulate = ink, CustomMinimumSize = new Vector2(size, size),
        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, MouseFilter = Control.MouseFilterEnum.Ignore,
        SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
    };
}
