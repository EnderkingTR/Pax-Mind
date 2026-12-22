using System.Collections.Generic;
using System.Linq;
using Godot;
using PaxMind.Core.Diplomacy;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// Map modes (TASARIM.md §12.4): the same map, filled by what the player wants to read. The
/// diplomatic modes are seen from the player's country, or from the selected one before playing.
/// Borders, occupation hatching and protest signs stay in every mode.
/// </summary>
public partial class Main
{
    private enum MapMode { Political, Relations, Ties, War, Approval, Buildings }

    private static readonly (MapMode Mode, string Icon, string Title, string Hint)[] MapModes =
    [
        (MapMode.Political, "area", "Siyasi", "Ülkeler kendi renkleriyle"),
        (MapMode.Relations, "relations", "İlişkiler", "Her hükümetin bize bakışı, düşmancadan yakına"),
        (MapMode.Ties, "treaty", "Anlaşmalar", "Güvenlik ve ticaret anlaşmaları, yaptırımlar"),
        (MapMode.War, "war", "Savaş", "Savaştaki taraflar ve cepheler"),
        (MapMode.Approval, "approval", "Onay", "İl il lidere onay"),
        (MapMode.Buildings, "b_industry", "Binalar", "İl il binalar; türü Ekonomi, İnşaat bölümünden seç"),
    ];

    // muted, paper-friendly colours (rule 1: no neon)
    private static readonly Color Hostile = new("#b4533e"), Neutral = new("#e4dccb"), Friendly = new("#5f8b5b");
    private static readonly Color Self = new("#c9a74a"), Ally = new("#4f6f93"), Partner = new("#9db3c4");
    private static Color Grey => PaxMind.Ui.Look.Now.Key == "eski" ? new("#d3cdc0") : PaxMind.Ui.Look.Now.OffMap;
    private static readonly Color Enemy = new("#a8432f"), AtWarElsewhere = new("#d9a77b");

    private MapMode _mapMode = MapMode.Political;
    private readonly Dictionary<MapMode, Button> _modeButtons = [];
    private RichTextLabel _legend = null!;
    private PanelContainer _modesPanel = null!;

    /// <summary>The country the diplomatic modes are seen from: the player's, or the selected one before playing.</summary>
    private int MapFocus => _player >= 0 ? _player : _selected == 0 ? -1 : World.Provinces.Owner(_selected);

    private void BuildMapModes(CanvasLayer layer)
    {
        var panel = _modesPanel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", Chrome.Plate(5, 5));
        panel.AnchorLeft = panel.AnchorRight = 0.5f;
        panel.AnchorTop = panel.AnchorBottom = 1;
        panel.GrowHorizontal = Control.GrowDirection.Both;
        panel.GrowVertical = Control.GrowDirection.Begin;
        panel.OffsetBottom = -8;
        layer.AddChild(panel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 3);
        panel.AddChild(column);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 2);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        foreach (var (mode, icon, name, hint) in MapModes)
        {
            var m = mode;
            var b = TileButton(icon, name, hint, 24, () => { _mapBuilding = null; SetMapMode(m); });
            b.CustomMinimumSize = new Vector2(82, 56);
            _modeButtons[mode] = b;
            row.AddChild(b);
        }
        _legend = new RichTextLabel
        {
            BbcodeEnabled = true, FitContent = true, ScrollActive = false, AutowrapMode = TextServer.AutowrapMode.Off,
            HorizontalAlignment = HorizontalAlignment.Center, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _legend.AddThemeColorOverride("default_color", Ink);
        column.AddChild(_legend); // over the tiles, so they keep their place
        column.AddChild(row);
    }

    private void SetMapMode(MapMode mode)
    {
        _mapMode = mode;
        ApplyPaint();
        _data.RefreshAll(World);
        ShowMapModes();
    }

    /// <summary>Repaints a mode that follows the simulation; called as days pass and the selection changes.</summary>
    private void RefreshMapMode()
    {
        if (_mapMode != MapMode.Political) _data.RefreshAll(World);
        ShowMapModes();
    }

    private void ShowMapModes()
    {
        foreach (var (mode, b) in _modeButtons) Chrome.Tile(b, mode == _mapMode, Side.Bottom);
        string Key(Color c, string text) => $"[color=#{c.ToHtml(false)}]■[/color] {text}";
        int f = MapFocus;
        string from = f >= 0 ? $"  {Key(Self, Esc(CountryName(f)))}" : "";
        _legend.Text = _mapMode switch
        {
            MapMode.Relations => f < 0 ? "Bir ülke seç." : $"{Key(Hostile, "düşmanca")}  {Key(Neutral, "mesafeli")}  {Key(Friendly, "yakın")}{from}",
            MapMode.Ties => f < 0 ? "Bir ülke seç." : $"{Key(Ally, "güvenlik anlaşması")}  {Key(Partner, "ticaret anlaşması")}  {Key(Hostile, "yaptırım")}{from}",
            MapMode.War => f < 0 ? $"{Key(AtWarElsewhere, "savaşta")}" : $"{Key(Ally, "bizim taraf")}  {Key(Enemy, "düşman")}  {Key(AtWarElsewhere, "başka savaşta")}{from}",
            MapMode.Approval => $"{Key(Hostile, "%20")}  {Key(Neutral, "%45")}  {Key(Friendly, "%70")}  [color=#{InkFaint.ToHtml(false)}]lidere onay, il il[/color]",
            MapMode.Buildings => $"{Key(Neutral, "yok")}  {Key(Ally, "çok")}  {Key(Grey, "yapılamaz")}  [color=#{InkFaint.ToHtml(false)}]{(_mapBuilding is null ? "bütün binalar" : Esc(World.Buildings?.Definition.Find(_mapBuilding)?.NameTr ?? ""))}[/color]",
            _ => "",
        };
        _legend.Visible = _legend.Text != "";
    }

    /// <summary>−1 hostile, 0 neutral, +1 friendly.</summary>
    private static Color Diverging(double v)
        => v >= 0 ? Neutral.Lerp(Friendly, (float)Mathf.Clamp(v, 0, 1)) : Neutral.Lerp(Hostile, (float)Mathf.Clamp(-v, 0, 1));

    private Color? PaintProvince(int id)
    {
        int owner = World.Provinces.Owner(id), f = MapFocus;
        var dip = World.Diplomacy;
        switch (_mapMode)
        {
            case MapMode.Buildings:
                return PaintBuildings(id);
            case MapMode.Approval:
                return World.Society.Has(owner) && World.Politics.Has(owner)
                    ? Diverging((World.Society.ProvinceApproval(id) - 0.45) / 0.25) : Grey;
            case MapMode.War:
                if (f >= 0 && owner == f) return Self;
                if (f >= 0 && World.Wars.Of(f).FirstOrDefault(w => w.Involves(owner)) is { } war)
                    return war.Opposed(f, owner) ? Enemy : Ally;
                return World.Wars.AtWar(owner) ? AtWarElsewhere : Grey;
        }
        if (f < 0 || !dip.IsActor(f)) return Grey;
        if (owner == f) return Self;
        if (!dip.IsActor(owner)) return Grey;
        if (_mapMode == MapMode.Relations) return Diverging(dip.Opinion(owner, f) / 0.6);
        // ties
        if (dip.Sanctions(f, owner) || dip.Sanctions(owner, f)) return Hostile;
        if (dip.TreatyBetween(TreatyKind.Security, f, owner) is not null) return Ally;
        if (dip.TreatyBetween(TreatyKind.Trade, f, owner) is not null) return Partner;
        return Grey;
    }
}
