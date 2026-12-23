using System;
using System.Collections.Generic;
using Godot;

namespace PaxMind.Ui;

/// <summary>
/// Photographs of divisions and buildings (TASARIM.md §12.19), grey in assets/pictures and printed in the
/// style's inks. Made by tools/pictures; where each comes from is in assets/pictures/sources.json.
/// </summary>
public static class Photos
{
    private static readonly Dictionary<string, Texture2D?> Loaded = [];
    private static ShaderMaterial? _ink;

    /// <summary>The inks are the style's: a new style mixes them again.</summary>
    public static void Forget() => _ink = null;

    /// <summary>The picture of an icon key (u_armour, b_port); null if there is none.</summary>
    public static Texture2D? Get(string key)
    {
        if (Loaded.TryGetValue(key, out var known)) return known;
        string path = $"res://assets/pictures/{key}.dat";
        Texture2D? texture = null;
        if (FileAccess.FileExists(path))
        {
            var image = new Image();
            if (image.LoadJpgFromBuffer(FileAccess.GetFileAsBytes(path)) == Error.Ok)
            {
                image.GenerateMipmaps();
                texture = ImageTexture.CreateFromImage(image);
            }
        }
        return Loaded[key] = texture;
    }

    /// <summary>The picture as wide as its place, cut to the given height, in a thin frame.</summary>
    public static Control Frame(string key, float height)
    {
        var look = Look.Now;
        if (_ink is null)
        {
            Color dark = look.OnPaper ? look.Ink : look.Paper.Darkened(0.45f), light = look.OnPaper ? look.Paper.Lightened(0.35f) : look.Ink.Darkened(0.10f);
            _ink = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/photo.gdshader") };
            _ink.SetShaderParameter("ink_dark", dark);
            _ink.SetShaderParameter("ink_mid", dark.Lerp(light, 0.42f).Lerp(look.Trim, 0.18f));
            _ink.SetShaderParameter("ink_light", light);
        }
        var picture = new TextureRect
        {
            Texture = Get(key), Material = _ink, CustomMinimumSize = new Vector2(0, height), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered,
            TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        // drawn by a child: the picture's own drawing would pass through its shader
        var edge = new Control { AnchorRight = 1, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        edge.Draw += () => edge.DrawRect(new Rect2(0.5f, 0.5f, edge.Size.X - 1, edge.Size.Y - 1), new Color(look.Trim, 0.55f), false, 1);
        picture.AddChild(edge);
        return picture;
    }
}
