using System.Collections.Generic;
using System.Text;
using Godot;
using PaxMind.Map;

namespace PaxMind;

/// <summary>
/// Phase 1 map prototype: draws the province map, lets the player pan, zoom,
/// hover and click provinces, and shows what is known about the selected one.
/// </summary>
public partial class Main : Node2D
{
    private static readonly Color Paper = new("#efe9dc");
    private static readonly Color Ink = new("#3b3a36");

    private MapData _data = null!;
    private Sprite2D _map = null!;
    private ShaderMaterial _material = null!;
    private Label _info = null!;
    private Label _hover = null!;
    private int _selected;
    private int _hovered;

    public override void _Ready()
    {
        _data = MapData.Load("res://assets/map");

        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/map.gdshader") };
        var idTexture = _data.CreateIdTexture();
        _material.SetShaderParameter("id_map", idTexture);
        _material.SetShaderParameter("lut_color", _data.CreateColorLut());
        _material.SetShaderParameter("lut_info", _data.CreateInfoLut());
        _material.SetShaderParameter("country_colors", _data.CreateCountryColorTexture());
        _material.SetShaderParameter("map_size", new Vector2(_data.Width, _data.Height));

        _map = new Sprite2D
        {
            Texture = idTexture,
            Centered = false,
            TextureFilter = TextureFilterEnum.Nearest,
            Material = _material,
        };
        AddChild(_map);

        var mapSize = new Vector2(_data.Width, _data.Height);
        var viewport = GetViewportRect().Size;
        float fit = Mathf.Min(viewport.X / mapSize.X, viewport.Y / mapSize.Y);
        var camera = new MapCamera
        {
            MapSize = mapSize,
            Position = mapSize / 2f,
            Zoom = new Vector2(fit, fit),
            MinZoom = fit * 0.8f,
        };
        AddChild(camera);
        camera.MakeCurrent();

        BuildUi();
        ShowSelection();
        HandleDebugArgs(camera);
    }

    /// <summary>
    /// Development helpers, passed after "--" on the command line:
    ///   --focus=x,y,zoom   centre the camera on map pixel (x, y) at the given zoom
    ///   --select=id        select a province
    ///   --shot=path.png    save a screenshot after a few frames and quit
    /// </summary>
    private async void HandleDebugArgs(MapCamera camera)
    {
        string? shot = null;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--focus="))
            {
                var v = arg["--focus=".Length..].Split(',');
                camera.Position = new Vector2(float.Parse(v[0], System.Globalization.CultureInfo.InvariantCulture),
                                              float.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture));
                float z = float.Parse(v[2], System.Globalization.CultureInfo.InvariantCulture);
                camera.Zoom = new Vector2(z, z);
            }
            else if (arg.StartsWith("--select="))
            {
                _selected = int.Parse(arg["--select=".Length..]);
                _material.SetShaderParameter("selected_id", _selected);
                ShowSelection();
            }
            else if (arg.StartsWith("--shot="))
            {
                shot = arg["--shot=".Length..];
            }
        }
        if (shot is null) return;
        for (int i = 0; i < 5; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(shot);
        GetTree().Quit();
    }

    private void BuildUi()
    {
        var layer = new CanvasLayer();
        AddChild(layer);

        var style = new StyleBoxFlat
        {
            BgColor = new Color(Paper, 0.94f),
            BorderColor = Ink,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 10,
        };
        style.SetBorderWidthAll(1);

        var panel = new PanelContainer { Position = new Vector2(16, 16), CustomMinimumSize = new Vector2(360, 0) };
        panel.AddThemeStyleboxOverride("panel", style);
        layer.AddChild(panel);
        _info = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _info.AddThemeColorOverride("font_color", Ink);
        panel.AddChild(_info);

        var hoverPanel = new PanelContainer { Visible = false };
        hoverPanel.AddThemeStyleboxOverride("panel", style);
        hoverPanel.AnchorTop = hoverPanel.AnchorBottom = 1;
        hoverPanel.OffsetLeft = 16;
        hoverPanel.OffsetTop = -52;
        layer.AddChild(hoverPanel);
        _hover = new Label();
        _hover.AddThemeColorOverride("font_color", Ink);
        hoverPanel.AddChild(_hover);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true }:
                _selected = ProvinceUnderMouse();
                _material.SetShaderParameter("selected_id", _selected);
                ShowSelection();
                break;
            case InputEventMouseMotion:
                int id = ProvinceUnderMouse();
                if (id != _hovered)
                {
                    _hovered = id;
                    _material.SetShaderParameter("hover_id", id);
                    _hover.Text = id == 0 ? "Deniz" : Describe(_data.Provinces[id], brief: true);
                    ((Control)_hover.GetParent()).Visible = true;
                }
                break;
        }
    }

    private int ProvinceUnderMouse()
    {
        Vector2 local = _map.ToLocal(GetGlobalMousePosition());
        return _data.IdAt(Mathf.FloorToInt(local.X), Mathf.FloorToInt(local.Y));
    }

    private void ShowSelection()
    {
        _info.Text = _selected == 0
            ? "Pax Mind — harita prototipi\n\nSol tık: il seç\nTekerlek: yakınlaştır\nSağ tık sürükle / WASD: kaydır"
            : Describe(_data.Provinces[_selected], brief: false);
    }

    private string CountryName(string tag)
        => _data.CountryByTag.TryGetValue(tag, out var c) ? c.DisplayName : tag;

    private string Describe(ProvinceInfo p, bool brief)
    {
        if (brief) return $"{p.Name} — {CountryName(p.Owner)}";

        var sb = new StringBuilder();
        sb.Append(p.Name).Append('\n');
        var owner = _data.CountryByTag.GetValueOrDefault(p.Owner);
        string kind = owner?.Kind switch
        {
            "defacto" => " (tanınmamış fiili devlet)",
            "offmap" => " (harita dışı)",
            _ => "",
        };
        sb.Append($"{CountryName(p.Owner)}{kind}").Append('\n');
        sb.Append('\n');
        sb.Append($"Alan: {p.AreaKm2:N0} km²").Append('\n');
        if (p.Playable) sb.Append($"Komşu il: {p.Neighbors.Length}").Append('\n');
        if (p.Occupier is not null)
        {
            sb.Append($"İşgal: {CountryName(p.Occupier)}, %{p.OccupiedShare * 100:0}").Append('\n');
            if (p.OccupationNote is not null) sb.Append($"  {p.OccupationNote}").Append('\n');
        }
        if (p.PowerCenter is not null && _data.PowerCenters.TryGetValue(p.PowerCenter, out var pc))
        {
            string level = pc.Level switch
            {
                "semi_independent" => "yarı bağımsız rakip",
                "strong_autonomy" => "güçlü özerk",
                "weak_autonomy" => "zayıf özerk",
                _ => pc.Level,
            };
            sb.Append($"Güç merkezi: {pc.Name} ({level})").Append('\n');
        }
        sb.Append($"İl kimliği: {p.Id}");
        return sb.ToString();
    }
}
