using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PaxMind.Core.Map;
using PaxMind.Ui;

namespace PaxMind.Map;

/// <summary>
/// Names on the map (§12.7): countries along the longest line their land allows, seas where the
/// data puts them. They grow with the map; towns and provinces are in <see cref="CityLayer"/>.
/// </summary>
public partial class LabelLayer : Node2D
{
    /// <param name="Size">Letter height in map pixels.</param>
    /// <param name="Length">How far the letters may spread, map pixels.</param>
    public sealed record MapName(string Text, Vector2 At, float Size, float Angle, float Length, bool Sea)
    {
        /// <summary>How the line bows to follow the land: it lies Bend * t² off the straight one, t map pixels along.</summary>
        public float Bend { get; init; }
    }

    private static readonly CultureInfo Turkish = new("tr-TR");
    private const float ProvinceZoom = 2.2f * MapData.Detail, MinScreen = 8.5f, MaxScreen = 44f, MaxSize = 90f;

    private IReadOnlyList<MapName> _names = [];
    private readonly List<MapName> _seas = [];
    private MapDefinition _map = null!;
    private Func<int, string> _countryName = null!;
    private float _zoom;
    private Rect2[] _covers = [];

    /// <summary>What lies over the map now, in screen points; names keep out from under it.</summary>
    public Func<IEnumerable<Rect2>>? Covers { get; set; }

    private Vector2 _at;

    public void Setup(MapDefinition map, Func<int, string> countryName)
    {
        _map = map;
        _countryName = countryName;
        var json = Json.ParseString(FileAccess.GetFileAsString("res://assets/text/map_labels_tr.json")).AsGodotDictionary();
        foreach (var v in json["seas"].AsGodotArray())
        {
            var s = v.AsGodotDictionary();
            float size = s["size"].AsSingle();
            string text = s["text"].AsString();
            _seas.Add(new MapName(text, new Vector2(s["x"].AsSingle(), s["y"].AsSingle()), size, Mathf.DegToRad(s["angle"].AsSingle()), text.Length * size * 0.95f, true));
        }
    }

    /// <summary>Finds a place for every country's name; needed again only when land changes owner.</summary>
    public void Place(BorderField field) => Show(Find(field));

    public void Show(IReadOnlyList<MapName> names)
    {
        _names = names;
        QueueRedraw();
    }

    /// <summary>Reads only the field and fixed data, so it may run beside the game.</summary>
    public IReadOnlyList<MapName> Find(BorderField field)
    {
        var names = new List<MapName>();
        int w = field.Width, h = field.Height, n = _map.CountryCount;
        // candidate points: deep inside each country
        var deepest = new byte[n];
        for (int i = 0; i < field.Owner.Length; i++)
            if (field.Owner[i] >= 0) deepest[field.Owner[i]] = Math.Max(deepest[field.Owner[i]], field.Distance[i]);
        var best = new (float Score, Vector2 At, float Size, float Angle, float Length)[n];
        for (int y = 3; y < h - 3; y += 6)
            for (int x = 3; x < w - 3; x += 6)
            {
                int c = field.Owner[y * w + x];
                if (c < 0 || field.Distance[y * w + x] < 0.45f * deepest[c]) continue;
                Try(x, y, c);
            }
        // small countries the coarse grid missed
        for (int i = 0; i < field.Owner.Length; i++)
        {
            int c = field.Owner[i];
            if (c >= 0 && best[c].Score == 0 && field.Distance[i] == deepest[c]) Try(i % w, i / w, c);
        }

        void Try(int x, int y, int c)
        {
            string text = _countryName(c);
            for (int a = -4; a <= 4; a++)
            {
                float angle = a * 0.2f;
                var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                float left = Reach(x, y, -dir, c), right = Reach(x, y, dir, c);
                float length = (left + right) * 0.86f;
                // letters about 0.62 of their height wide, with some air between them
                float size = Math.Min(length / (text.Length * 0.74f), Math.Min(MaxSize / BorderField.Scale, field.Distance[y * w + x] / BorderField.PerPixel * 1.25f));
                float score = size * (1 - 0.13f * Math.Abs(a)) + 0.004f * length;
                if (score <= best[c].Score) continue;
                var mid = new Vector2(x, y) + dir * (right - left) / 2;
                best[c] = (score, mid * BorderField.Scale, size * BorderField.Scale, angle, length * BorderField.Scale);
            }
        }

        float Reach(int x, int y, Vector2 dir, int c)
        {
            float d = 0;
            while (true)
            {
                int px = (int)(x + dir.X * (d + 2)), py = (int)(y + dir.Y * (d + 2));
                if (px < 0 || py < 0 || px >= w || py >= h || field.Owner[py * w + px] != c) return d;
                d += 2;
            }
        }

        // the straight line bowed towards the middle of the land on both sides of it
        MapName Bow(MapName name, int c)
        {
            const int points = 21;
            var along = Vector2.FromAngle(name.Angle);
            var across = new Vector2(-along.Y, along.X);
            var mid = name.At / BorderField.Scale;
            float half = name.Length / BorderField.Scale / 2, letters = name.Size / BorderField.Scale * 0.55f;
            bool Land(Vector2 p) => p.X >= 0 && p.Y >= 0 && p.X < w && p.Y < h && field.Owner[(int)p.Y * w + (int)p.X] == c;
            // least squares of the middle of the land, m(t) = a + b t²
            double n0 = 0, s2 = 0, s4 = 0, m0 = 0, m2 = 0;
            for (int i = 0; i < points; i++)
            {
                float t = half * (2f * i / (points - 1) - 1);
                var p = mid + along * t;
                if (!Land(p)) continue;
                int up = (int)Reach((int)p.X, (int)p.Y, -across, c), down = (int)Reach((int)p.X, (int)p.Y, across, c);
                double m = (down - up) / 2.0, tt = t * t;
                n0++; s2 += tt; s4 += tt * tt; m0 += m; m2 += m * tt;
            }
            double det = n0 * s4 - s2 * s2;
            if (n0 < 8 || Math.Abs(det) < 1e-6) return name;
            float a = (float)((m0 * s4 - m2 * s2) / det), b = (float)((n0 * m2 - s2 * m0) / det);
            float most = 0.24f * half / (half * half); // a gentle bow, never a hoop
            b = Mathf.Clamp(b, -most, most);
            for (float k = 1; k > 0.15f; k -= 0.2f)
            {
                bool fits = true;
                for (int i = 0; i < points && fits; i++)
                {
                    float t = half * (2f * i / (points - 1) - 1);
                    var p = mid + along * t + across * (k * (a + b * t * t));
                    fits = Land(p) && Land(p - across * letters) && Land(p + across * letters);
                }
                if (fits) return name with { At = (mid + across * (k * a)) * BorderField.Scale, Bend = k * b / BorderField.Scale };
            }
            return name;
        }

        for (int c = 0; c < n; c++)
            if (best[c].Score > 0) names.Add(Bow(new MapName(_countryName(c), best[c].At, best[c].Size, best[c].Angle, best[c].Length, false), c));
        return names;
    }

    public override void _Process(double delta)
    {
        var cam = GetViewport().GetCamera2D();
        if (cam is null) return;
        var covers = Covers?.Invoke().ToArray() ?? [];
        if (cam.Zoom.X == _zoom && cam.Position == _at && covers.AsSpan().SequenceEqual(_covers)) return;
        _covers = covers;
        _zoom = cam.Zoom.X;
        _at = cam.Position;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_zoom <= 0) return;
        var look = Look.Now;
        foreach (var s in _seas) Write(s, look.SeaLabel, look.SeaLabelInk, 0.9f);
        foreach (var c in _names) Write(c, look.Label, look.LabelInk, 0.82f);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    private Vector2 OnScreen(Vector2 map) => (map - _at) * _zoom + GetViewport().GetVisibleRect().Size / 2;

    private bool Covered(Vector2 at, float halfWidth, float halfHeight)
    {
        var box = new Rect2(at.X - halfWidth, at.Y - halfHeight, 2 * halfWidth, 2 * halfHeight);
        foreach (var c in _covers)
            if (c.Intersects(box)) return true;
        return false;
    }

    /// <summary>Letters spread evenly over the length the place allows, as on a printed map.</summary>
    private void Write(MapName n, Font font, Color ink, float alpha)
    {
        float screen = n.Size * _zoom;
        if (screen < MinScreen) return;
        // past reading size it stops growing, and fades once the provinces have names of their own
        screen = Math.Min(screen, MaxScreen);
        if (!n.Sea) alpha *= Mathf.Clamp(1.6f - _zoom / ProvinceZoom, 0.12f, 1);
        int size = Math.Max(1, (int)MathF.Round(screen * 0.92f));
        string text = n.Sea ? n.Text : n.Text.ToUpper(Turkish);
        var wide = new float[text.Length];
        float sum = 0;
        for (int i = 0; i < text.Length; i++) sum += wide[i] = font.GetStringSize(text[i].ToString(), HorizontalAlignment.Left, -1, size).X;
        float length = n.Length * _zoom;
        var dir = Vector2.FromAngle(n.Angle);
        var side = new Vector2(-dir.Y, dir.X);
        float bend = n.Bend / _zoom; // in screen pixels
        var middle = OnScreen(n.At);
        Vector2 On(float t) => dir * t + side * (bend * t * t);
        float Spread(float room) => text.Length > 1 ? Mathf.Clamp((room - sum) / (text.Length - 1), 0, size * 0.75f) : 0;
        float gap = Spread(length);
        float shift = 0;
        // under a panel: along its own line to the longest open stretch, letters closer together; no room, no name
        float half = Math.Max(length, sum) / 2, step = 6, from = -half, bestFrom = 0, bestTo = 0;
        bool under = false;
        for (float t = -half; t <= half + step; t += step)
        {
            bool blocked = t > half || Covered(middle + On(t), 2, size * 0.5f);
            if (!blocked) continue;
            if (t <= half && Math.Abs(t) <= (sum + gap * (text.Length - 1)) / 2 + step) under = true;
            if (t - from > bestTo - bestFrom) (bestFrom, bestTo) = (from, t);
            from = t + step;
        }
        if (under)
        {
            float room = bestTo - bestFrom - 2 * step;
            if (room < sum) return;
            gap = Spread(room);
            shift = (bestFrom + bestTo) / 2;
        }
        float at = shift - (sum + gap * (text.Length - 1)) / 2;
        var halo = new Color(Look.Now.LandPaper, 0.35f * alpha);
        for (int i = 0; i < text.Length; i++)
        {
            float t = at + wide[i] / 2;
            DrawSetTransform(n.At + On(t) / _zoom, n.Angle + MathF.Atan(2 * bend * t), new Vector2(1 / _zoom, 1 / _zoom));
            var corner = new Vector2(-wide[i] / 2, size * 0.35f);
            if (!n.Sea && Look.Now.Relief > 0) DrawStringOutline(font, corner, text[i].ToString(), HorizontalAlignment.Left, -1, size, Math.Max(2, size / 6), halo);
            DrawString(font, corner, text[i].ToString(), HorizontalAlignment.Left, -1, size, new Color(ink, alpha));
            at += wide[i] + gap;
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
