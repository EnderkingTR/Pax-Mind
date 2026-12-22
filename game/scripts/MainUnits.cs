using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using PaxMind.Core.Commands;
using PaxMind.Core.Military;
using PaxMind.Map;

namespace PaxMind;

/// <summary>
/// Units on the map (TASARIM.md §6.16): boxes for each country's divisions in a province,
/// selecting the player's own with a left click, sending them with a right click, and the
/// selected units in the right panel.
/// </summary>
public partial class Main
{
    private UnitLayer _unitLayer = null!;
    private readonly List<int> _selUnits = [];
    private Vector2 _rightPress = new(-1, -1);

    private void BuildUnitLayer()
    {
        _unitLayer = new UnitLayer
        {
            Crossings = Def.Crossings.Select(c => (new Vector2(c.FromX + 0.5f, c.FromY + 0.5f), new Vector2(c.ToX + 0.5f, c.ToY + 0.5f))).ToList(),
        };
        AddChild(_unitLayer);
    }

    /// <summary>Countries whose units are drawn: the player's, those at war, and the one being looked at.</summary>
    private bool ShowsUnits(int country)
        => country == _player || Wr.AtWar(country)
           || (_selected > 0 && World.Provinces.Owner(_selected) == country);

    private void RefreshUnits()
    {
        if (World.Army is not { } a) return;
        _selUnits.RemoveAll(id => _player < 0 || a.Find(_player, id) is null);
        var groups = new SortedDictionary<int, List<(int Country, List<Unit> Units)>>();
        for (int c = 0; c < Def.CountryCount; c++)
        {
            if (!a.Has(c) || !ShowsUnits(c)) continue;
            foreach (var g in a.Of(c).GroupBy(u => u.Location))
            {
                if (!groups.TryGetValue(g.Key, out var list)) groups[g.Key] = list = [];
                list.Add((c, g.ToList()));
            }
        }
        var stacks = new List<UnitStack>();
        foreach (var (p, list) in groups)
        {
            var prov = Def.Province(p);
            float siege = (float)Wr.Siege(p);
            for (int i = 0; i < list.Count; i++)
            {
                var (c, units) = list[i];
                // side by side in screen space: the layer scales the offset with the zoom
                var at = new Vector2(prov.CenterX, prov.CenterY);
                var fill = UnitFill(c);
                bool battle = units.Any(u => u.InBattle);
                bool selected = c == _player && units.Any(u => _selUnits.Contains(u.Id));
                bool sieging = siege > 0 && World.Provinces.Controller(p) != c;
                stacks.Add(new UnitStack(p, c, at, fill, units.Count.ToString(CultureInfo.InvariantCulture), c == _player, selected,
                    battle, sieging ? siege : 0) { Slot = i - (list.Count - 1) / 2f });
            }
        }
        _unitLayer.Stacks = stacks;
        var roads = new List<Vector2[]>();
        if (_player >= 0)
            foreach (int id in _selUnits)
                if (a.Find(_player, id) is { Moving: true } u)
                {
                    var road = new List<Vector2> { Center(u.Location) };
                    int at = u.Location;
                    foreach (int p in u.Path)
                    {
                        if (Def.Crossing(at, p) is { } sea) // by way of the two shores
                        {
                            Vector2 a1 = new(sea.FromX, sea.FromY), b1 = new(sea.ToX, sea.ToY);
                            road.Add(sea.A == at ? a1 : b1);
                            road.Add(sea.A == at ? b1 : a1);
                        }
                        road.Add(Center(p));
                        at = p;
                    }
                    roads.Add([.. road]);
                }
        _unitLayer.Roads = roads;
        _unitLayer.QueueRedraw();
    }

    /// <summary>A box's colour by its country's side as the player sees it: ours, allies, enemies, others.</summary>
    private Color UnitFill(int country)
    {
        int me = MapFocus;
        if (me < 0) return new Color(Def.Countries[country].Color).Darkened(0.3f);
        // the same colours as the war map mode
        if (country == me) return Self;
        if (Moves.Hostile(World, me, country)) return Enemy;
        if (Moves.Friendly(World, me, country)) return Ally;
        return new Color(Def.Countries[country].Color).Darkened(0.35f);
    }

    private Vector2 Center(int province) => new(Def.Province(province).CenterX, Def.Province(province).CenterY);

    /// <summary>A left click on the map: the player's units if it hits them, otherwise false.</summary>
    private bool ClickUnits(bool add)
    {
        if (_player < 0 || World.Army is not { } a) return false;
        var hit = _unitLayer.At(_unitLayer.ToLocal(GetGlobalMousePosition()));
        if (hit is null || !hit.Mine)
        {
            if (_selUnits.Count > 0 && !add) { _selUnits.Clear(); RefreshUnits(); }
            return false;
        }
        var here = a.Of(_player).Where(u => u.Location == hit.Province).Select(u => u.Id).ToList();
        if (!add) _selUnits.Clear();
        foreach (int id in here)
            if (!_selUnits.Contains(id)) _selUnits.Add(id);
        RefreshUnits();
        ShowSelection();
        return true;
    }

    private void SelectUnits(IEnumerable<int> ids)
    {
        _selUnits.Clear();
        _selUnits.AddRange(ids);
        RefreshUnits();
        ShowSelection();
    }

    /// <summary>A right click (not a drag) sends the selected units to the province under the mouse.</summary>
    private void OrderUnits()
    {
        if (_player < 0 || _selUnits.Count == 0 || World.Army is not { } a) return;
        int target = ProvinceUnderMouse();
        if (target == 0) return;
        string? why = null;
        int sent = 0;
        foreach (int id in _selUnits)
        {
            var u = a.Find(_player, id);
            if (Moves.CheckMove(World, u, target) is { } r) { why = r; continue; }
            _sim.Commands.Submit(_player, new MoveUnit(id, target));
            sent++;
        }
        _hover.Text = sent > 0
            ? $"{sent} tümen → {Def.Province(target).Name}"
            : $"Oraya gidilemez: {MoveReject(why ?? "")}";
        ((Control)_hover.GetParent()).Visible = true;
        if (_clock.Paused && sent > 0) _hover.Text += " (oyun duraklatılmış: emir zaman akınca uygulanır)";
    }

    private static string MoveReject(string why) => why switch
    {
        "may not enter" => "o ülkenin topraklarına giremeyiz (savaşta ya da müttefik değiliz)",
        "no way there" => "yol yok",
        "no such province" => "il yok",
        _ => why,
    };

    private void InputUnits(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } mb:
                _rightPress = mb.Position;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false } mb:
                if (_rightPress.X >= 0 && mb.Position.DistanceTo(_rightPress) < 6) OrderUnits();
                _rightPress = new Vector2(-1, -1);
                break;
        }
    }

    /// <summary>The selected units in the right panel. False if none is selected.</summary>
    private bool ShowUnitSelection()
    {
        if (_selUnits.Count == 0 || _player < 0 || World.Army is not { } a) return false;
        string faint = InkFaint.ToHtml(false);
        var def = a.Definition;
        _header.Text = _selUnits.Count == 1 ? "Seçili tümen" : $"Seçili {_selUnits.Count} tümen";
        _tabRow.Visible = false;
        _playButton.Visible = false;
        _dipBox.Visible = false;
        var sb = new StringBuilder();
        foreach (int id in _selUnits)
        {
            if (a.Find(_player, id) is not { } u) continue;
            sb.Append($"[b]{Esc(Armies.Name(World, u))}[/b]\n");
            sb.Append($"  {Esc(Def.Province(u.Location).Name)}");
            int holder = World.Provinces.Controller(u.Location);
            if (holder != _player) sb.Append($" ({Esc(CountryName(holder))})");
            if (u.InBattle) sb.Append(" · [color=#b3261e]çarpışmada[/color]");
            else if (Wr.Siege(u.Location) > 0 && holder != _player) sb.Append($" · kuşatma %{Percent(Wr.Siege(u.Location))}");
            sb.Append('\n');
            if (u.BeachUntil > World.Day && holder != _player)
                sb.Append($"  {T("landing", "çıkarma")}: {u.BeachUntil - World.Day} gün daha %{Percent(def.Army.LandingForce)} güçle saldırır\n");
            if (u.Moving)
            {
                int days = Math.Max(0, u.NextHop - World.Day);
                for (int i = 1; i < u.Path.Count; i++) days += Moves.HopDays(World, _player, u.Path[i - 1], u.Path[i]);
                sb.Append($"  yolda: {Esc(Def.Province(u.Goal).Name)}, yaklaşık {days} gün\n");
            }
            sb.Append($"  {Thousands(u.Men)}/{Thousands(u.Full)} asker · {T("equipment", "donanım")} %{Percent(u.Equipment)} · {T("morale", "moral")} %{Percent(u.Morale)}");
            if (Armies.Worn(def.Army, u, Armies.MoraleCap(World, _player))) sb.Append($" · [color=#{faint}]yıpranmış, geri çekilir[/color]");
            sb.Append("\n  ");
            var links = new List<string>();
            if (u.Moving) links.Add(ArmyLink($"un:stop:{u.Id}", "dur", null));
            if (_selUnits.Count > 1) links.Add($"[url=un:only:{u.Id}]yalnız bunu seç[/url]");
            links.Add(ArmyLink($"ar:disband:{u.Id}", "dağıt", Armies.CheckDisband(World, _player, u)));
            sb.Append(string.Join(" · ", links)).Append("\n\n");
        }
        if (!a.Manual(_player))
            sb.Append($"[color=#{faint}]Ordu genelkurmayda: emir verdiğinde komuta elle yönetime geçer.[/color]\n");
        else sb.Append(ArmyLink("ar:auto:0", "genelkurmaya bırak", null)).Append('\n');
        sb.Append($"[color=#{faint}]Sağ tık: seçili tümenleri bir ile gönder. Shift + sol tık: seçime ekle. Esc: seçimi bırak.\n");
        sb.Append("Düşmanın tuttuğu bir ilde birlikler durur; il alınmadan ileri geçilmez. Orada düşman birliği yoksa il kuşatılır.[/color]");
        _info.Text = sb.ToString();
        return true;
    }

    private bool UnitClick(string meta)
    {
        if (!meta.StartsWith("un:")) return false;
        var p = meta.Split(':');
        int id = int.Parse(p[2], CultureInfo.InvariantCulture);
        switch (p[1])
        {
            case "stop" when _player >= 0 && World.Army?.Find(_player, id) is { } u:
                _sim.Commands.Submit(_player, new MoveUnit(id, u.Location));
                _pendingPolicies.Add(meta);
                break;
            case "only":
                SelectUnits([id]);
                return true;
            case "sel" when _player >= 0 && World.Army?.Find(_player, id) is { } u:
                SelectUnits([id]);
                FocusOn(Center(u.Location));
                return true;
        }
        _tip.Visible = false;
        ShowSelection();
        return true;
    }

    private void FocusOn(Vector2 at)
    {
        if (GetViewport().GetCamera2D() is MapCamera cam)
        {
            cam.Position = at;
            if (cam.Zoom.X < 1.5f) cam.Zoom = new Vector2(1.5f, 1.5f);
        }
    }

    /// <summary>Units in a province, for the province panel.</summary>
    private void DescribeUnitsIn(StringBuilder sb, int province)
    {
        if (World.Army is not { } a) return;
        var lines = new List<string>();
        for (int c = 0; c < Def.CountryCount; c++)
        {
            if (!a.Has(c)) continue;
            var here = a.Of(c).Where(u => u.Location == province).ToList();
            if (here.Count == 0) continue;
            string state = here.Any(u => u.InBattle) ? " (çarpışmada)" : here.Any(u => u.Moving) ? " (yolda)" : "";
            lines.Add($"{Esc(CountryName(c))} {here.Count} tümen{state}");
        }
        if (Def.Province(province).SeaNeighbors.Length > 0)
            sb.Append($"{T("sea_crossing", "Deniz geçişi")}: {string.Join(", ", Def.Province(province).SeaNeighbors.Select(q => Esc(Def.Province(q).Name)))}\n");
        if (lines.Count > 0) sb.Append($"{T("units_here", "Birlikler")}: {string.Join(", ", lines)}\n");
        if (Wr.Siege(province) > 0) sb.Append($"{T("siege", "Kuşatma")}: %{Percent(Wr.Siege(province))}\n");
    }
}
