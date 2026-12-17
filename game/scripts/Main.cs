using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Text;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Ai;
using PaxMind.Core.Map;
using PaxMind.Core.People;
using PaxMind.Core.Politics;
using PaxMind.Map;
using PaxMind.Sim;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>
/// Entry point. Loads the map, creates the simulation and the clock that drives it, draws the
/// province map and a minimal UI: date and speed controls on top, province info on the left.
/// </summary>
public partial class Main : Node2D
{
    private static readonly Color Paper = new("#efe9dc");
    private static readonly Color Ink = new("#3b3a36");
    private static readonly Color InkFaint = new("#8a867c");
    private static readonly string[] Months =
        ["Ocak", "Şubat", "Mart", "Nisan", "Mayıs", "Haziran", "Temmuz", "Ağustos", "Eylül", "Ekim", "Kasım", "Aralık"];

    private MapData _data = null!;
    private Simulation _sim = null!;
    private SocietyDefinition _society = null!;
    private PoliticsDefinition _politics = null!;
    private GameClock _clock = null!;
    private Sprite2D _map = null!;
    private ShaderMaterial _material = null!;
    private RichTextLabel _info = null!;
    private PanelContainer _tip = null!;
    private Label _tipText = null!;
    private Glossary _terms = null!;
    private Label _hover = null!;
    private Label _date = null!;
    private Button _pause = null!;
    private readonly Button[] _speedButtons = new Button[6];
    private int _selected;
    private int _hovered;

    private MapDefinition Def => _data.Definition;
    private WorldState World => _sim.World;

    public override void _Ready()
    {
        _data = MapData.Load("res://assets/map");
        _society = SocietyDefinition.Parse(FileAccess.GetFileAsString("res://assets/society/society.json"), _data.Definition);
        var politics = PoliticsDefinition.Parse(FileAccess.GetFileAsString("res://assets/politics/politics.json"), _data.Definition, _society);
        _politics = politics;
        _sim = new Simulation(new WorldState(_data.Definition, _society, politics, seed: 1), seed: 1);
        _clock = new GameClock(_sim);
        AddChild(_clock);
        _clock.DaysAdvanced += OnDaysAdvanced;
        _clock.StateChanged += UpdateClockUi;

        _data.RefreshAll(World);
        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/map.gdshader") };
        _material.SetShaderParameter("id_map", _data.IdTexture);
        _material.SetShaderParameter("lut_color", _data.ColorLut);
        _material.SetShaderParameter("lut_info", _data.InfoLut);
        _material.SetShaderParameter("country_colors", _data.CountryColors);
        _material.SetShaderParameter("map_size", new Vector2(_data.Width, _data.Height));

        _map = new Sprite2D
        {
            Texture = _data.IdTexture,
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
        UpdateClockUi();
        ShowSelection();
        HandleDebugArgs(camera);
    }

    private void OnDaysAdvanced()
    {
        _data.Refresh(World, World.DrainChangedProvinces());
        _date.Text = FormatDate(World.Today);
        if (_selected != 0) ShowSelection();
    }

    private static string FormatDate(System.DateOnly d) => $"{d.Day} {Months[d.Month - 1]} {d.Year}";

    /// <summary>
    /// Development helpers, passed after "--" on the command line:
    ///   --focus=x,y,zoom   centre the camera on map pixel (x, y) at the given zoom
    ///   --select=id        select a province
    ///   --chaos            every playable country gets the ChaosBrain test brain
    ///   --days=N           simulate N days at start
    ///   --tip=key          show the explanation of a glossary term (for screenshots)
    ///   --shot=path.png    save a screenshot after a few frames and quit
    /// </summary>
    private async void HandleDebugArgs(MapCamera camera)
    {
        string? shot = null, tip = null;
        int days = 0;
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--focus="))
            {
                var v = arg["--focus=".Length..].Split(',');
                camera.Position = new Vector2(float.Parse(v[0], CultureInfo.InvariantCulture), float.Parse(v[1], CultureInfo.InvariantCulture));
                float z = float.Parse(v[2], CultureInfo.InvariantCulture);
                camera.Zoom = new Vector2(z, z);
            }
            else if (arg.StartsWith("--select="))
            {
                _selected = int.Parse(arg["--select=".Length..], CultureInfo.InvariantCulture);
                _material.SetShaderParameter("selected_id", _selected);
            }
            else if (arg == "--chaos")
            {
                foreach (var c in Def.Countries)
                    if (c.Playable) _sim.SetBrain(c.Index, new ChaosBrain());
            }
            else if (arg.StartsWith("--days="))
            {
                days = int.Parse(arg["--days=".Length..], CultureInfo.InvariantCulture);
            }
            else if (arg.StartsWith("--tip="))
            {
                tip = arg["--tip=".Length..];
            }
            else if (arg.StartsWith("--shot="))
            {
                shot = arg["--shot=".Length..];
            }
        }
        _clock.Advance(days);
        ShowSelection();
        if (tip is not null) ShowTip(tip);
        if (shot is null) return;
        for (int i = 0; i < 5; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng(shot);
        GetTree().Quit();
    }

    // ---- UI ------------------------------------------------------------------------------

    private StyleBoxFlat PanelStyle()
    {
        var style = new StyleBoxFlat
        {
            BgColor = new Color(Paper, 0.94f),
            BorderColor = Ink,
            ContentMarginLeft = 14, ContentMarginRight = 14, ContentMarginTop = 10, ContentMarginBottom = 10,
        };
        style.SetBorderWidthAll(1);
        return style;
    }

    private void BuildUi()
    {
        var layer = new CanvasLayer();
        AddChild(layer);

        // province info, top left
        var panel = new PanelContainer { Position = new Vector2(16, 16), CustomMinimumSize = new Vector2(540, 0) };
        panel.AddThemeStyleboxOverride("panel", PanelStyle());
        layer.AddChild(panel);
        _terms = Glossary.Load("res://assets/text/terms_tr.json");
        _info = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MetaUnderlined = true,
        };
        _info.AddThemeColorOverride("default_color", Ink);
        _info.MetaHoverStarted += meta => ShowTip(meta.AsString());
        _info.MetaHoverEnded += _ => _tip.Visible = false;
        panel.AddChild(_info);

        // explanation of the term under the mouse (TASARIM.md §12.1)
        _tip = new PanelContainer { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        _tip.AddThemeStyleboxOverride("panel", PanelStyle());
        _tipText = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(320, 0) };
        _tipText.AddThemeColorOverride("font_color", Ink);
        _tip.AddChild(_tipText);

        // hover line, bottom left
        var hoverPanel = new PanelContainer { Visible = false };
        hoverPanel.AddThemeStyleboxOverride("panel", PanelStyle());
        hoverPanel.AnchorTop = hoverPanel.AnchorBottom = 1;
        hoverPanel.OffsetLeft = 16;
        hoverPanel.OffsetTop = -52;
        layer.AddChild(hoverPanel);
        _hover = new Label();
        _hover.AddThemeColorOverride("font_color", Ink);
        hoverPanel.AddChild(_hover);

        // date and speed, top right
        var clockPanel = new PanelContainer();
        clockPanel.AddThemeStyleboxOverride("panel", PanelStyle());
        clockPanel.AnchorLeft = clockPanel.AnchorRight = 1;
        clockPanel.GrowHorizontal = Control.GrowDirection.Begin;
        clockPanel.OffsetRight = -16;
        clockPanel.OffsetTop = 16;
        layer.AddChild(clockPanel);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 6);
        clockPanel.AddChild(row);

        _date = new Label { Text = FormatDate(World.Today), CustomMinimumSize = new Vector2(150, 0) };
        _date.AddThemeColorOverride("font_color", Ink);
        row.AddChild(_date);

        _pause = ClockButton("II", () => _clock.SetPaused(!_clock.Paused));
        _pause.TooltipText = "Duraklat / devam (Boşluk)";
        row.AddChild(_pause);
        for (int s = 1; s <= 5; s++)
        {
            int speed = s;
            _speedButtons[s] = ClockButton(s.ToString(CultureInfo.InvariantCulture), () =>
            {
                _clock.SetSpeed(speed);
                if (_clock.Paused) _clock.SetPaused(false);
            });
            _speedButtons[s].TooltipText = $"Hız {s} ({s} tuşu)";
            row.AddChild(_speedButtons[s]);
        }
        layer.AddChild(_tip);
    }

    private void ShowTip(string key)
    {
        if (_terms.Get(key) is not { } term) return;
        _tipText.Text = $"{term.Title}\n\n{term.Text}";
        _tip.ResetSize();
        var size = _tip.GetCombinedMinimumSize();
        var view = GetViewport().GetVisibleRect().Size;
        var at = GetViewport().GetMousePosition() + new Vector2(18, 18);
        _tip.Position = new Vector2(Mathf.Min(at.X, view.X - size.X - 8), Mathf.Min(at.Y, view.Y - size.Y - 8));
        _tip.Visible = true;
    }

    private Button ClockButton(string text, System.Action onPressed)
    {
        var b = new Button { Text = text, Flat = true, FocusMode = Control.FocusModeEnum.None, CustomMinimumSize = new Vector2(28, 0) };
        b.Pressed += onPressed;
        return b;
    }

    private void UpdateClockUi()
    {
        _pause.Text = _clock.Paused ? "▶" : "II";
        _pause.AddThemeColorOverride("font_color", Ink);
        for (int s = 1; s <= 5; s++)
        {
            var color = s <= _clock.Speed ? Ink : InkFaint;
            _speedButtons[s].AddThemeColorOverride("font_color", color);
            _speedButtons[s].AddThemeColorOverride("font_hover_color", Ink);
        }
        _date.AddThemeColorOverride("font_color", _clock.Paused ? InkFaint : Ink);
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
                    _hover.Text = id == 0 ? "Deniz" : $"{Def.Province(id).Name} — {CountryName(World.Provinces.Owner(id))}";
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

    private string CountryName(int country) => country < 0 ? "—" : Def.Countries[country].DisplayName;

    /// <summary>Data text shown in the BBCode panel: a "[" would start a tag.</summary>
    private static string Esc(string text) => text.Replace("[", "[lb]");

    private string T(string key, string text) => _terms.Mark(key, text);

    private void ShowSelection()
    {
        _info.Text = _selected == 0
            ? "Pax Mind — prototip\n\nSol tık: il seç\nTekerlek: yakınlaştır\nSağ tık sürükle / WASD: kaydır\nBoşluk: duraklat, 1-5: hız"
            : Describe(_selected);
    }

    private string Describe(int id)
    {
        var p = Def.Province(id);
        var state = World.Provinces;
        int owner = state.Owner(id);
        var sb = new StringBuilder();
        sb.Append(Esc(p.Name)).Append('\n');
        string kind = Def.Countries[owner].Kind switch
        {
            CountryKind.DeFacto => " (tanınmamış fiili devlet)",
            CountryKind.OffMap => " (harita dışı)",
            _ => "",
        };
        sb.Append(Esc(CountryName(owner))).Append(kind).Append("\n\n");
        sb.Append($"Alan: {Thousands(p.AreaKm2)} km²\n");
        var people = World.Society;
        if (people.Has(owner))
        {
            double pop = people.ProvincePopulation(id);
            sb.Append($"{T("population", "Nüfus")}: {People(pop)}");
            if (pop > 0) sb.Append($", kentli %{Percent(people.ProvinceUrban(id) / pop)}");
            sb.Append('\n');
            if (pop > 0) sb.Append($"  {T("province_trust", "Hükümete güven")} %{Percent(people.ProvinceMean(id, Opinion.Trust))}\n");
            var groups = _society.For(owner)!.Identities;
            if (groups.Count > 0)
            {
                var parts = new List<string>();
                for (int g = 0; g < groups.Count; g++)
                {
                    double share = people.ProvinceIdentityShare(id, g);
                    if (share >= 0.01) parts.Add($"{Esc(groups[g].NameTr)}\u00A0%{Percent(share)}");
                }
                sb.Append("  ").Append(T("identity", "Kimlik")).Append(": ").Append(string.Join(" · ", parts)).Append('\n');
            }
        }
        if (p.Playable) sb.Append($"Komşu il: {p.Neighbors.Length}\n");
        int occupier = state.Occupier(id);
        if (occupier != MapDefinition.None)
        {
            sb.Append($"{T("occupation", "İşgal")}: {Esc(CountryName(occupier))}, %{state.OccupiedShare(id) * 100:0}\n");
            // the note describes the starting situation only
            if (p.OccupationNote is not null && occupier == p.StartOccupier) sb.Append($"  {Esc(p.OccupationNote)}\n");
        }
        if (p.PowerCenter != MapDefinition.None)
        {
            var pc = Def.PowerCenters[p.PowerCenter];
            string level = pc.Level switch
            {
                PowerCenterLevel.SemiIndependent => "yarı bağımsız rakip",
                PowerCenterLevel.StrongAutonomy => "güçlü özerk",
                _ => "zayıf özerk",
            };
            sb.Append($"{T("power_center", "Güç merkezi")}: {Esc(pc.Name)} ({level})\n");
        }
        sb.Append($"İl no: {p.Id}");
        if (people.Has(owner)) DescribeCountry(sb, owner);
        return sb.ToString();
    }

    /// <summary>The country's people seen along each axis (the "views" of TASARIM.md §6.1).</summary>
    private void DescribeCountry(StringBuilder sb, int country)
    {
        var people = World.Society;
        sb.Append($"\n\n{Esc(CountryName(country))}: {People(people.Population(country))}\n");
        if (World.Politics.Has(country)) DescribeGovernment(sb, country);
        string View(SocietyAxis axis, string[] labels)
        {
            Span<double> sums = stackalloc double[people.AxisSize(country, axis)];
            people.Aggregate(country, axis, sums);
            double total = 0;
            foreach (double v in sums) total += v;
            var parts = new string[labels.Length];
            for (int i = 0; i < labels.Length; i++) parts[i] = $"{labels[i]}\u00A0%{Percent(sums[i] / total)}";
            return string.Join(" · ", parts);
        }
        sb.Append(T("adults", "Yetişkinler")).Append('\n');
        sb.Append("  Yaş: ").Append(View(SocietyAxis.Age, ["18–29", "30–44", "45–64", "65+"])).Append('\n');
        sb.Append("  ").Append(T("education", "Eğitim")).Append(": ").Append(View(SocietyAxis.Education, ["düşük", "orta", "yüksek"])).Append('\n');
        sb.Append("  ").Append(T("settlement", "Yerleşim")).Append(": ").Append(View(SocietyAxis.Settlement, ["kentli", "kırsal"]));
        var groups = _society.For(country)!.Identities;
        if (groups.Count > 0)
            sb.Append("\n  ").Append(T("identity", "Kimlik")).Append(": ").Append(View(SocietyAxis.Identity, groups.Select(g => Esc(g.NameTr)).ToArray()));
        DescribeOpinion(sb, country);
    }

    private static readonly Dictionary<RegimeLabel, string> RegimeNames = new()
    {
        [RegimeLabel.Democracy] = "demokrasi",
        [RegimeLabel.FlawedDemocracy] = "kusurlu demokrasi",
        [RegimeLabel.CompetitiveAuthoritarian] = "rekabetçi otoriter",
        [RegimeLabel.ClosedAuthoritarian] = "kapalı otoriter",
        [RegimeLabel.MilitaryAuthoritarian] = "askerî otoriter",
        [RegimeLabel.TheocraticAuthoritarian] = "teokratik otoriter",
        [RegimeLabel.ConstitutionalMonarchy] = "anayasal monarşi",
        [RegimeLabel.LimitedMonarchy] = "sınırlı monarşi",
        [RegimeLabel.AbsoluteMonarchy] = "mutlak monarşi",
    };

    private static readonly Dictionary<EliteKind, string> EliteNames = new()
    {
        [EliteKind.Army] = "ordu",
        [EliteKind.Security] = "güvenlik",
        [EliteKind.Business] = "iş dünyası",
        [EliteKind.Clergy] = "din kurumu",
        [EliteKind.Party] = "iktidar partisi",
        [EliteKind.Tribes] = "aşiretler",
        [EliteKind.Unions] = "sendikalar",
    };

    /// <summary>Regime, leader, elites and blocs (TASARIM.md §6.6).</summary>
    private void DescribeGovernment(StringBuilder sb, int country)
    {
        var pol = World.Politics;
        var def = _politics.For(country)!;
        var r = pol.Settings(country);
        sb.Append(T("government", "Yönetim")).Append('\n');
        sb.Append($"  {T("regime", "Rejim")}: {RegimeNames[pol.Label(country)]}\n");
        sb.Append($"    {T("regime_settings", "seçim")}\u00A0%{Percent(r.Elections)} · basın\u00A0%{Percent(r.Press)}");
        sb.Append($" · yargı\u00A0%{Percent(r.Courts)} · koalisyon\u00A0%{Percent(r.Coalition)}\n");
        var leader = pol.LeaderOf(country)!;
        int age = leader.AgeAtStart + World.Day / 365;
        sb.Append($"  {T("leader", "Lider")}: {Esc(def.TitleTr)} {Esc(leader.Name)}, {age}\n");
        sb.Append($"    {Leanings(leader.Ideology[0], leader.Ideology[1], leader.Ideology[2])}\n");
        var elites = Enum.GetValues<EliteKind>().Where(k => pol.HasElite(country, k))
            .OrderByDescending(k => pol.ElitePower(country, k)).Take(3)
            .Select(k => $"{EliteNames[k]}\u00A0%{Percent(pol.ElitePower(country, k))}");
        sb.Append($"  {T("elites", "Elitler")}: {string.Join(" · ", elites)}\n");
        if (def.Blocs.Count > 0)
        {
            var blocs = def.Blocs.Select(b => b.Role == BlocRole.Government ? $"{Esc(b.NameTr)} (iktidar)" : Esc(b.NameTr));
            sb.Append($"  {T("blocs", "Bloklar")}: {string.Join(" · ", blocs)}\n");
        }
        sb.Append('\n');
    }

    /// <summary>Three ideology axes in words, each explaining its own axis.</summary>
    private string Leanings(double economy, double values, double authority)
        => string.Join(" · ",
            T("economy", Lean(economy, "devletçi", "piyasacı", "ekonomide")),
            T("values", Lean(values, "geleneksel", "seküler", "değerlerde")),
            T("authority", Lean(authority, "otoriter", "özgürlükçü", "otoritede")));

    /// <summary>The country's starting opinions (TASARIM.md §6.2), averaged over its adults.</summary>
    private void DescribeOpinion(StringBuilder sb, int country)
    {
        var people = World.Society;
        var def = _society.For(country)!;
        sb.Append("\n\n").Append(T("opinion", "Kamuoyu"));
        if (def.Opinion.RegionDefault is not null) sb.Append(" (").Append(T("region_default", "bölge varsayılanı")).Append(')');
        sb.Append('\n');
        sb.Append($"  {T("trust", "Hükümete güven")}\u00A0%{Percent(people.Mean(country, Opinion.Trust))}");
        sb.Append($" · {T("activism", "aktivizm")}\u00A0%{Percent(people.Mean(country, Opinion.Activism))}\n");
        if (def.Identities.Count > 0 && def.Opinion.RegionDefault is null) // regional defaults treat every group alike
        {
            var trust = new double[Cells.MaxIdentities];
            people.MeanBy(country, SocietyAxis.Identity, Opinion.Trust, trust);
            var parts = def.Identities.Select((g, i) => $"{Esc(g.NameTr)}\u00A0%{Percent(trust[i])}");
            sb.Append("  ").Append(T("group_trust", "Güven")).Append(": ").Append(string.Join(" · ", parts)).Append('\n');
        }
        // each lean explains its own axis
        sb.Append("  Eğilim: ").Append(Leanings(people.Mean(country, Opinion.Economy),
            people.Mean(country, Opinion.Values), people.Mean(country, Opinion.Authority))).Append('\n');

        var weights = new double[people.IssueCount(country)];
        people.Demands(country, weights);
        var top = Enumerable.Range(0, weights.Length).OrderByDescending(i => weights[i]).Take(3);
        sb.Append("  ").Append(T("priorities", "Öncelik")).Append(": ").Append(string.Join(" · ",
            top.Select(i => $"{def.Opinion.Issues[i].NameTr.ToLower(CultureInfo.GetCultureInfo("tr-TR"))}\u00A0%{Percent(weights[i])}"))).Append('\n');

        Span<double> media = stackalloc double[CountryOpinion.ChannelCount];
        people.MediaMix(country, media);
        sb.Append($"  {T("media", "Haber")}: TV\u00A0%{Percent(media[0])} · sosyal medya\u00A0%{Percent(media[1])}");
        sb.Append($" · basın\u00A0%{Percent(media[2])} · çevre\u00A0%{Percent(media[3])}");
    }

    /// <summary>An axis average in words: "ortada", "hafif devletçi", "belirgin seküler", "güçlü otoriter".</summary>
    private static string Lean(double v, string negative, string positive, string axisLocative)
    {
        double a = Math.Abs(v);
        if (a < 0.05) return $"{axisLocative}\u00A0ortada";
        string side = v < 0 ? negative : positive;
        return a < 0.2 ? $"hafif\u00A0{side}" : a < 0.45 ? $"belirgin\u00A0{side}" : $"güçlü\u00A0{side}";
    }

    private static string Percent(double share) => Math.Round(share * 100).ToString(CultureInfo.InvariantCulture);

    private static string Thousands(double v)
        => Math.Round(v).ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '.');

    /// <summary>"14,6 milyon", "520 bin", "870".</summary>
    private static string People(double v) => v switch
    {
        >= 1e6 => (v / 1e6).ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " milyon",
        >= 1e4 => Math.Round(v / 1e3).ToString(CultureInfo.InvariantCulture) + " bin",
        _ => Thousands(v),
    };
}
