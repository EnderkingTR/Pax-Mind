using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PaxMind.Ui;

namespace PaxMind.Map;

/// <summary>
/// Towns on the map (assets/map/cities.json, made by tools/mapgen/terrain.py): capitals first, smaller
/// towns as the map comes nearer. Province names fill in where no town of the same name is written.
/// A name that would touch another is left out, the larger town's stays.
/// </summary>
public partial class CityLayer : Node2D
{
    private sealed record Town(string Name, Vector2 At, long Pop, bool Capital);
    private sealed record Written(string Text, Vector2 At, float Area);

    private readonly List<Town> _towns = [];
    private Written[] _provinces = [];
    private float _zoom;
    private Vector2 _at, _view;

    /// <summary>Counters on the map, in map pixels: no name is written under them.</summary>
    public Func<IEnumerable<Rect2>>? Avoid { get; set; }

    public void Setup(IEnumerable<(string Name, Vector2 At, float AreaKm2)> provinces)
    {
        foreach (var v in Json.ParseString(FileAccess.GetFileAsString("res://assets/map/cities.json")).AsGodotArray())
        {
            var t = v.AsGodotDictionary();
            _towns.Add(new Town(t["name"].AsString(), new Vector2(t["x"].AsSingle(), t["y"].AsSingle()), t["pop"].AsInt64(), t["capital"].AsBool()));
        }
        _provinces = provinces.Select(p => new Written(p.Name, p.At, p.AreaKm2)).ToArray();
    }

    public override void _Process(double delta)
    {
        if (GetViewport().GetCamera2D() is not { } cam) return;
        var view = GetViewport().GetVisibleRect().Size;
        if (cam.Zoom.X == _zoom && cam.Position == _at && view == _view) return;
        (_zoom, _at, _view) = (cam.Zoom.X, cam.Position, view);
        QueueRedraw();
    }

    /// <summary>Zoom from which a town is on the map.</summary>
    private static float From(Town t) => t.Capital ? 0.7f : t.Pop >= 2_000_000 ? 0.85f : t.Pop >= 700_000 ? 1.3f : t.Pop >= 250_000 ? 2.1f : t.Pop >= 80_000 ? 3.2f : 4.5f;

    public override void _Draw()
    {
        if (_zoom <= 0) return;
        var look = Look.Now;
        float px = 1 / _zoom;
        var seen = new Rect2(_at - _view / 2 * px, _view * px).Grow(80 * px);
        var taken = new List<Rect2>();
        foreach (var r in Avoid?.Invoke() ?? []) taken.Add(new Rect2((r.Position - _at) * _zoom, r.Size * _zoom));
        var names = new HashSet<string>();
        var ink = look.LabelInk;
        var paper = new Color(look.LandPaper, 0.75f);
        foreach (var t in _towns) // the file lists capitals first, then by size
        {
            if (_zoom / MapData.Detail < From(t) || !seen.HasPoint(t.At)) continue;
            DrawSetTransform(t.At, 0, new Vector2(px, px));
            float r = t.Capital ? 3.6f : t.Pop >= 700_000 ? 2.8f : 2;
            if (t.Capital)
            {
                DrawCircle(Vector2.Zero, r + 1.6f, ink, true, -1, true);
                DrawCircle(Vector2.Zero, r, paper with { A = 1 }, true, -1, true);
                DrawCircle(Vector2.Zero, 1.7f, ink, true, -1, true);
            }
            else
            {
                DrawCircle(Vector2.Zero, r + 1, ink, true, -1, true);
                DrawCircle(Vector2.Zero, r - 0.4f, paper with { A = 1 }, true, -1, true);
            }
            if (t.Capital && _zoom / MapData.Detail < 1.3f) continue; // the country's own name comes first
            int size = t.Capital ? 14 : t.Pop >= 700_000 ? 13 : 12;
            var font = t.Capital ? look.Bold : look.Body;
            float wide = font.GetStringSize(t.Name, HorizontalAlignment.Left, -1, size).X;
            Vector2[] places = [new(r + 5, size * 0.36f), new(-r - 5 - wide, size * 0.36f), new(-wide / 2, -r - 5), new(-wide / 2, r + 4 + size * 0.8f)];
            if (places.Any(by => Write(t.Name, t.At, by, size, font, 0.95f))) names.Add(t.Name);
        }
        if (_zoom >= 2.2f * MapData.Detail)
            foreach (var p in _provinces)
            {
                if (!seen.HasPoint(p.At) || names.Contains(p.Text)) continue;
                float wide = look.Label.GetStringSize(p.Text, HorizontalAlignment.Left, -1, 13).X;
                if (wide > 1.5f * MathF.Sqrt(p.Area / 15f) * _zoom) continue; // no room
                Write(p.Text, p.At, new Vector2(-wide / 2, 24), 13, look.Label, 0.88f);
            }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);

        bool Write(string text, Vector2 at, Vector2 by, int size, Font font, float alpha)
        {
            var extent = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
            var box = new Rect2((at - _at) * _zoom + by - new Vector2(2, size * 0.9f), new Vector2(extent.X + 4, size * 1.2f));
            foreach (var other in taken)
                if (other.Intersects(box)) return false;
            taken.Add(box);
            DrawSetTransform(at, 0, new Vector2(px, px));
            DrawStringOutline(font, by, text, HorizontalAlignment.Left, -1, size, 3, paper with { A = 0.5f });
            DrawString(font, by, text, HorizontalAlignment.Left, -1, size, new Color(ink, alpha));
            return true;
        }
    }
}
