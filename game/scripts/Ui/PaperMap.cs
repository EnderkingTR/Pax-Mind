using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using PaxMind.Map;

namespace PaxMind.Ui;

/// <summary>
/// The map in the paper: the game's own map and relief in newsprint greys, cut to where the news is, as
/// things stood when the issue was printed. Drawn by the map's shader with lookup textures of its own.
/// </summary>
public partial class PaperMap : Control
{
    public Func<int, string> NameOf { get; set; } = _ => "";
    public Func<int, string> ProvinceOf { get; set; } = _ => "";

    private readonly ShaderMaterial _ink;
    private readonly MapData _data;
    private readonly Font _bold, _text;
    private readonly Control _over;
    private readonly List<(string Text, Vector2 At, bool Country, bool Mark)> _names = [];
    private Rect2 _part;

    public PaperMap() => (_ink, _data, _bold, _text, _over) = (null!, null!, null!, null!, null!); // Godot needs one

    public PaperMap(ShaderMaterial map, MapData data, Font bold, Font text)
    {
        (_data, _bold, _text) = (data, bold, text);
        MouseFilter = MouseFilterEnum.Ignore;
        Material = _ink = (ShaderMaterial)map.Duplicate();
        var dark = Image.CreateEmpty(256, 1, false, Image.Format.Rgba8);
        dark.Fill(new Color("#2a2823"));
        void Give(string name, Variant value) => _ink.SetShaderParameter(name, value);
        Give("country_colors", ImageTexture.CreateFromImage(dark));
        Give("sea_color", new Color("#c9c6bb"));
        Give("deep_color", new Color("#aaa79c"));
        Give("river_color", new Color("#a5a296"));
        Give("coast_color", new Color("#5d5a50"));
        Give("ink_color", new Color("#1f1d19"));
        Give("land_paper", new Color("#ddd8ca"));
        Give("player_owner", -1);
        Give("selected_id", 0);
        Give("hover_id", 0);
        Give("light", 0f);
        Give("bands", false);
        Give("sea_lines", 0);
        Give("sea_zones", 0f);
        Give("grain", 0.05f);
        Give("country_width", 1.6f);
        Give("province_strength", 0.35f);
        if (Look.Now.Relief > 0) Give("relief", 0.5f);
        _over = new Control { MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1, AnchorBottom = 1 };
        _over.Draw += DrawOver;
        AddChild(_over);
    }

    public void Print(Issue issue, Rect2 place)
    {
        Position = place.Position;
        Size = place.Size;
        var m = issue.Map;
        var color = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
        var info = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
        int a = issue.Lead.Countries[0] + 1, b = issue.Lead.Countries.Count > 1 ? issue.Lead.Countries[1] + 1 : -1;
        for (int p = 1; p < m.Owner.Length; p++)
        {
            color.SetPixel(p % 256, p / 256, m.Owner[p] == a ? new Color("#a39f92") : m.Owner[p] == b ? new Color("#bcb8aa") : new Color("#dcd8cc"));
            info.SetPixel(p % 256, p / 256, new Color(m.Owner[p] / 255f, m.Occupier[p] / 255f, m.Share[p] / 255f, 1));
        }
        _ink.SetShaderParameter("lut_color", ImageTexture.CreateFromImage(color));
        _ink.SetShaderParameter("lut_info", ImageTexture.CreateFromImage(info));

        Vector2 Center(int p) => new(_data.Definition.Province(p).CenterX, _data.Definition.Province(p).CenterY);
        List<int> Of(int owner) => [.. Enumerable.Range(1, m.Owner.Length - 1).Where(p => m.Owner[p] == owner)];
        // the places themselves with their country, or both countries; a side without land here is left out
        var focus = issue.Lead.Places.Count > 0 && b > 0 && Of(b).Count > 0 ? Of(b).Concat(issue.Lead.Places).ToList()
            : issue.Lead.Places.Count > 0 ? [.. issue.Lead.Places] : Of(a).Concat(b > 0 ? Of(b) : []).ToList();
        if (focus.Count == 0) focus = [1];
        var box = new Rect2(Center(focus[0]), Vector2.Zero);
        foreach (int p in focus) box = box.Expand(Center(p));
        float aspect = place.Size.X / place.Size.Y;
        var size = box.Size * 1.35f + new Vector2(16, 16);
        size = new Vector2(Mathf.Max(size.X, 60), Mathf.Max(size.Y, 60 / aspect));
        size = size.X / size.Y < aspect ? new Vector2(size.Y * aspect, size.Y) : new Vector2(size.X, size.X / aspect);
        float shrink = Mathf.Min(1, Mathf.Min(_data.Width / size.X, _data.Height / size.Y));
        size *= shrink;
        var at = box.GetCenter() - size / 2;
        _part = new Rect2(new Vector2(Mathf.Clamp(at.X, 0, _data.Width - size.X), Mathf.Clamp(at.Y, 0, _data.Height - size.Y)), size);

        _names.Clear();
        Vector2 Here(Vector2 map) => (map - _part.Position) / _part.Size * place.Size;
        bool small = place.Size.X < 300;
        foreach (int p in issue.Lead.Places.Take(small ? 2 : 5)) _names.Add((ProvinceOf(p), Here(Center(p)), false, true));
        foreach (var land in Enumerable.Range(1, m.Owner.Length - 1).Where(p => m.Owner[p] > 0 && _part.HasPoint(Center(p))).GroupBy(p => (int)m.Owner[p])
            .OrderByDescending(g => g.Key == a || g.Key == b).ThenByDescending(g => g.Count()))
        {
            var all = Of(land.Key);
            // specks of land that no reader looks for
            if (all.Sum(p => _data.Definition.Province(p).AreaKm2) < 2500 && !_data.Definition.Countries[land.Key - 1].Playable) continue;
            if (land.Count() * 2 < all.Count && land.Key != a && land.Key != b) continue;
            var middle = land.Aggregate(Vector2.Zero, (sum, p) => sum + Center(p)) / land.Count();
            // on its own land, also where a country is bent like a sickle
            middle = land.Select(Center).MinBy(c => c.DistanceSquaredTo(middle));
            _names.Add((NameOf(land.Key - 1).ToUpper(new CultureInfo("tr-TR")), Here(middle), true, false));
        }
        QueueRedraw();
        _over.QueueRedraw();
    }

    public override void _Draw() => DrawTextureRectRegion(_data.IdTexture, new Rect2(Vector2.Zero, Size), _part);

    private void DrawOver()
    {
        var all = new Rect2(Vector2.Zero, Size);
        PaperPage.Dots(_over, all);
        var taken = new List<Rect2>();
        Color ink = new("#1f1d19"), paper = new Color("#e6e2d6");
        foreach (var (text, at, country, mark) in _names)
        {
            var font = country ? _bold : _text;
            int size = Size.X < 300 ? 12 : country ? 15 : 14;
            float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
            var spot = mark ? new Rect2(at.X + 7, at.Y - size * 0.7f, w, size * 1.3f) : new Rect2(at.X - w / 2, at.Y - size * 0.65f, w, size * 1.3f);
            spot.Position = new Vector2(Mathf.Clamp(spot.Position.X, 5, Mathf.Max(5, Size.X - w - 5)), spot.Position.Y);
            if (!all.Encloses(spot))
                continue;
            if (country)
            {
                // a little up or down if a town already stands there
                float[] steps = [0, -9, 9, -18, 18];
                if (!steps.Any(d => Free(d))) continue;
                spot.Position += new Vector2(0, steps.First(Free));
                bool Free(float d)
                {
                    var r = new Rect2(spot.Position + new Vector2(0, d), spot.Size).Grow(2);
                    return all.Encloses(r) && !taken.Any(t => t.Intersects(r));
                }
            }
            else if (taken.Any(t => t.Intersects(spot))) continue;
            taken.Add(spot);
            var foot = spot.Position + new Vector2(0, size);
            _over.DrawStringOutline(font, foot, text, HorizontalAlignment.Left, -1, size, 5, new Color(paper, 0.85f));
            _over.DrawString(font, foot, text, HorizontalAlignment.Left, -1, size, ink);
            if (!mark) continue;
            _over.DrawRect(new Rect2(at - new Vector2(4, 4), new Vector2(8, 8)), paper);
            _over.DrawRect(new Rect2(at - new Vector2(3, 3), new Vector2(6, 6)), ink);
        }
        _over.DrawRect(all, ink, false, 1);
    }
}
