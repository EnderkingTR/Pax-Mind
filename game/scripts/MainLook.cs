using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using PaxMind.Map;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>Puts the chosen <see cref="Look"/> on the map and the panels (TASARIM.md §12.7).</summary>
public partial class Main
{
    private BorderField _borders = null!;
    private LabelLayer? _labels;
    private CityLayer? _cities;
    private Godot.Collections.Dictionary? _provinceNames, _provinceDrafts;
    private int[] _ownersSeen = [];
    private bool _drawingBorders;
    private System.Collections.Generic.Dictionary<string, string>? _offMapNames; // read beside the game too (RefreshBorders), so none of the engine's own

    /// <summary>Turkish names of the countries the map data names only in English: those off the map.</summary>
    private string OffMapName(int country)
    {
        _offMapNames ??= Json.ParseString(FileAccess.GetFileAsString("res://assets/text/map_labels_tr.json")).AsGodotDictionary()["countries"].AsGodotDictionary()
            .ToDictionary(x => x.Key.AsString(), x => x.Value.AsString());
        var c = Def.Countries[country];
        return _offMapNames.TryGetValue(c.Tag, out var name) ? name : c.Name;
    }

    /// <summary>The Turkish name of a province or sea zone, for everything the player reads; by hand first, then the draft (§9.4).</summary>
    private string ProvinceName(int id)
    {
        if (id <= 0) return "—";
        if (Def.IsSea(id)) return Def.Sea(id).Name;
        _provinceNames ??= Json.ParseString(FileAccess.GetFileAsString("res://assets/text/province_names_tr.json")).AsGodotDictionary();
        _provinceDrafts ??= Json.ParseString(FileAccess.GetFileAsString("res://assets/text/province_names_draft_tr.json")).AsGodotDictionary();
        var p = Def.Province(id);
        return _provinceNames.TryGetValue(p.Key, out var name) || _provinceDrafts.TryGetValue(p.Key, out name) ? name.AsString() : p.Name;
    }

    /// <summary>Relief, lakes and rivers: a PNG under a name Godot does not import.</summary>
    private void LoadTerrain()
    {
        var image = new Image();
        var error = image.LoadPngFromBuffer(FileAccess.GetFileAsBytes("res://assets/map/terrain.dat"));
        if (error != Error.Ok || image.GetWidth() != _data.Width || image.GetHeight() != _data.Height)
            throw new System.IO.InvalidDataException($"terrain.dat does not fit the map ({error}); run tools/mapgen/terrain.py");
        image.GenerateMipmaps();
        _material.SetShaderParameter("terrain", ImageTexture.CreateFromImage(image));
        _material.SetShaderParameter("river_color", Look.Now.River);
        _material.SetShaderParameter("deep_color", Look.Now.SeaDeep);
    }

    private void StyleMap()
    {
        if (Look.Now.Relief > 0) LoadTerrain();
        var look = Look.Now;
        _borders = new BorderField(_data, Owners());
        _ownersSeen = Owners();
        _material.SetShaderParameter("border_field", _borders.Texture);
        _material.SetShaderParameter("sea_color", look.Sea);
        _material.SetShaderParameter("ink_color", look.MapInk);
        _material.SetShaderParameter("coast_color", look.CoastInk);
        _material.SetShaderParameter("land_paper", look.LandPaper);
        if (look.Smooth) _material.SetShaderParameter("id_map", MapData.LoadFine("res://assets/map"));
        _material.SetShaderParameter("smooth_borders", look.Smooth);
        _material.SetShaderParameter("detail", MapData.Detail);
        _material.SetShaderParameter("sea_map", _data.SeaTexture);
        _material.SetShaderParameter("sea_lines", look.SeaLines);
        _material.SetShaderParameter("country_width", look.CountryWidth);
        _material.SetShaderParameter("province_strength", look.ProvinceStrength);
        _material.SetShaderParameter("grain", look.Grain);
        _material.SetShaderParameter("player_border", look.PlayerBorder ?? new Color(0, 0, 0, 0));
        ApplyPaint();
    }

    private void BuildLabels()
    {
        if (!Look.Now.Labels) return;
        _labels = new LabelLayer();
        AddChild(_labels);
        _labels.Setup(Def, CountryName);
        _labels.Place(_borders);
        _labels.Covers = PanelRects;
        if (Look.Now.Relief <= 0) return;
        _cities = new CityLayer { Avoid = () => _unitLayer.Stacks.Select(_unitLayer.BoxOf).Concat(_protests.Boxes) };
        AddChild(_cities);
        _cities.Setup(Def.Provinces.Where(p => p.Playable).Select(p => (ProvinceName(p.Id), Center(p.Id), (float)p.AreaKm2)));
    }

    /// <summary>The panels over the map, in screen points.</summary>
    private IEnumerable<Rect2> PanelRects()
        => new Control[] { _topBar, _menuPanel, _policyPanel, _infoPanel, _infoStrip, _modesPanel, _menuPlate, _pickPlate, _filePlate }.Where(p => p.IsVisibleInTree()).Select(p => p.GetGlobalRect().Grow(4));

    /// <summary>A click near the edge opens a panel over the very place clicked: the map glides just far enough to show it.</summary>
    private void UncoverSelected()
    {
        if (_selected == 0 || GetViewport().GetCamera2D() is not MapCamera camera) return;
        var view = GetViewport().GetVisibleRect().Size;
        var at = (_map.ToGlobal(Center(_selected)) - camera.Position) * camera.Zoom.X + view / 2;
        const float margin = 60;
        float left = (_policyPanel.Visible ? _policyPanel.GetGlobalRect().End.X : _menuPanel.Visible ? _menuPanel.GetGlobalRect().End.X : 0) + margin;
        float right = (_infoPanel.Visible ? _infoPanel.GetGlobalRect().Position.X : view.X) - margin;
        bool under = PanelRects().Any(r => r.HasPoint(at));
        if (!under || left >= right) return;
        camera.GlideTo(camera.Position + new Vector2(at.X - Mathf.Clamp(at.X, left, right), 0) / camera.Zoom.X);
    }

    private int[] Owners() => Enumerable.Range(1, Def.ProvinceCount).Select(p => World.Provinces.Owner(p)).ToArray();

    /// <summary>
    /// Bands, coast lines and names follow the owners; occupation alone moves none of them. Working them
    /// out takes a second or two, so it runs beside the game on a copy of the owners and shows when ready.
    /// </summary>
    private async void RefreshBorders()
    {
        int[] now = Owners();
        if (_drawingBorders || now.SequenceEqual(_ownersSeen)) return;
        _drawingBorders = true;
        _ownersSeen = now;
        var field = await Task.Run(() => new BorderField(_data, now));
        if (!IsInstanceValid(this)) return;
        var names = _labels is null ? null : await Task.Run(() => _labels.Find(field));
        if (!IsInstanceValid(this)) return;
        _borders = field;
        _material.SetShaderParameter("border_field", field.Texture);
        if (names is not null) _labels!.Show(names);
        _drawingBorders = false;
        RefreshBorders(); // land may have changed hands meanwhile
    }

    /// <summary>How the land is coloured in the current map mode. Modes that show data fill it whole.</summary>
    private void ApplyPaint()
    {
        var look = Look.Now;
        bool political = _mapMode == MapMode.Political;
        _data.Paint = _pick >= 0 ? FadeUnpicked
            : !political ? PaintProvince
            : look.PlayerFill is { } own ? id => World.Provinces.Owner(id) == _player ? own : null
            : null;
        // a map of data keeps its colours readable: the ground shows through more faintly
        _material.SetShaderParameter("relief", look.Relief * (political ? 1 : 0.5f));
        _material.SetShaderParameter("light", look.Light * (political ? 1 : 0.6f));
        _material.SetShaderParameter("bands", political && look.Land == LandInk.Band);
        _material.SetShaderParameter("player_owner", _player + 1);
    }

    /// <summary>A canvas layer does not pass the window's theme on, so each panel on it gets the theme itself.</summary>
    private void ThemePanels()
    {
        var theme = Look.Now.BuildTheme();
        foreach (var layer in GetChildren().OfType<CanvasLayer>())
            foreach (var c in layer.GetChildren().OfType<Control>()) c.Theme = theme;
    }
}
