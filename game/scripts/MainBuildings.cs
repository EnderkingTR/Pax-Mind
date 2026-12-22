using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Buildings;
using PaxMind.Core.Commands;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>Buildings in the panels and on the map (TASARIM.md §6.18): what stands where, what is being built, and what could be.</summary>
public partial class Main
{
    private static readonly (string Key, string Title)[] BuildingGroups = [("economy", "Ekonomi"), ("army", "Ordu"), ("people", "Halk")];

    /// <summary>The type the buildings map mode shows; null = all together.</summary>
    private string? _mapBuilding;

    private static string BuildReject(string why) => why switch
    {
        "no coast" => "kıyı yok",
        "no deposit" => "yatak yok",
        "highest level" => "en üst seviye",
        "under way" => "sürüyor",
        "no people" => "nüfus yok",
        "too big" => "ekonomimiz için çok büyük",
        "no capacity" => "inşaat kapasitesi dolu",
        "occupied" => "il işgal altında",
        "not our province" => "bizim ilimiz değil",
        _ => why,
    };

    private static string Money(double bn) => bn < 1 ? $"{Math.Max(1, Math.Round(bn * 1000)).ToString(CultureInfo.InvariantCulture)} milyon $" : Bn(bn);

    private static string BuildTime(int days) => days >= 730 ? $"{Dec(days / 365.0)} yıl" : $"{Math.Max(1, (int)Math.Round(days / 30.4))} ay";

    /// <summary>What one more level does, in numbers for the whole country where that is what it changes.</summary>
    private List<Effect> BuildingEffects(BuildingType t, int country, int province)
    {
        double share = World.Society.ProvincePopulation(province) / Math.Max(1, World.Society.Population(country));
        string Small(double v) => (v >= 0 ? "+" : "−") + (Math.Abs(v) < 0.01 ? "0,01'den az" : Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ','));
        var parts = new List<Effect>();
        void Good(string label, string value) => parts.Add(new Effect(label, value, 1));
        if (t.Growth != 0) parts.Add(new("Büyüme, puan", Small(t.Growth * share), Math.Sign(t.Growth)));
        if (t.Inflation != 0) parts.Add(new("Enflasyon, puan", Small(t.Inflation * share), -Math.Sign(t.Inflation)));
        if (t.Revenue != 0) Good("Yıllık gelir", $"+{Money(t.Revenue * World.Buildings!.Definition.DepositSize(province))}");
        if (t.Kit != 0) Good("Yıllık donanım üretimi", $"+{Money(t.Kit)}");
        if (t.March != 0) Good("Yürüyüş süresi", $"−%{Percent(t.March)}");
        if (t.Sea != 0) Good("Çıkarma süresi", $"−%{Percent(t.Sea)}");
        if (t.Airlift) Good("Yolu kesilse de ikmal", "var");
        if (t.Refill != 0) Good("Birliklerin toparlanması", $"+%{Percent(t.Refill)}");
        if (t.Siege != 0) Good("Kuşatma süresi", $"+%{Percent(t.Siege)}");
        if (t.Defence != 0) Good("Savunma", $"+%{Percent(t.Defence)}");
        if (t.Approval != 0) Good("Hizmet alanların onayı", "artar");
        return parts;
    }

    /// <summary>The construction view: spending, sites, and what could be built in the selected province.</summary>
    private void DescribeConstruction(Sheet sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        var b = World.Buildings!;
        var def = b.Definition;
        double spending = Construction.Spending(World, country);
        double markup = Construction.Markup(World, country);
        sb.Stats(2,
            new("b_industry", "Süren inşaat", $"%{Dec2(spending)}", Tip("construction"), $"yılda, GSYH payı; en çok %{Dec(def.Settings.Capacity)}"),
            new("money", "Yolsuzluk payı", $"+%{Percent(markup)}", Tip("build_markup"), "fiyatlara eklenir", markup > 0.15 ? -1 : 0));
        double growth = Construction.GrowthOf(World, country), inflation = Construction.InflationOf(World, country);
        if (Math.Abs(growth) >= 0.005 || Math.Abs(inflation) >= 0.005)
            sb.Effects(new Effect("2027'den beri büyüme, puan", SignedPoints(growth), Math.Sign(growth)), new Effect("2027'den beri enflasyon, puan", SignedPoints(inflation), -Math.Sign(inflation)));
        sb.Append($"[color=#{faint}]Bütçe yılda %{Dec(def.Settings.Routine)}'i zaten karşılıyor; üstü açığa eklenir.[/color]");

        if (b.Projects(country).Count > 0)
        {
            sb.Head("Süren işler", null, $"{b.Projects(country).Count}");
            foreach (var p in b.Projects(country).OrderBy(p => p.Left))
            {
                var t = def.Types[p.Type];
                double done = 1 - p.Left / (double)p.Days;
                sb.Add(new Card($"{ProvinceName(p.Province)}: {t.NameTr}")
                {
                    Small = true, Icon = "b_" + t.Key, Tip = Tip("b_" + t.Key), Right = Construction.Works(World, p.Province) ? $"{BuildTime(p.Left)} kaldı" : "işgal, durdu",
                    Bars = [new Bar(Money(p.Price), done, $"%{Percent(done)}")], Buttons = [Do($"bd:stop:{t.Key}:{p.Province}", "Vazgeç")],
                });
            }
        }

        // the province: the one selected on the map if it is ours, else the capital
        int at = _selected > 0 && World.Provinces.Owner(_selected) == country ? _selected : World.Crises.Definition.Capital(country);
        if (at <= 0) return;
        sb.Head(ProvinceName(at), null, $"{People(World.Society.ProvincePopulation(at))} kişi · başka il için haritaya tıkla");
        foreach (var (group, title) in BuildingGroups)
        {
            sb.Append($"[color=#{faint}]{title}[/color]");
            foreach (var t in def.Types.Where(t => t.Group == group))
            {
                int level = b.Level(at, t.Index), most = def.Most(at, t);
                string? why = Construction.Check(World, country, t, at);
                bool never = why is "no coast" or "no deposit" or "highest level";
                var q = Construction.QuoteOf(World, country, at, t);
                sb.Add(new Card(t.NameTr)
                {
                    Icon = "b_" + t.Key, Tip = Tip("b_" + t.Key), Pips = (level, most),
                    Chips = never ? [] : [new Chip("money", Money(q.Price)), new Chip("time", BuildTime(q.Days))],
                    Effects = never ? [] : BuildingEffects(t, country, at),
                    Buttons = [Do($"bd:build:{t.Key}:{at}", "İnşa et", why is null ? null : BuildReject(why), main: true), MapBtn(t)],
                });
            }
        }
    }

    private static string Dec2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

    private static string SignedPoints(double v) => (v >= 0 ? "+" : "−") + Dec2(Math.Abs(v));

    /// <summary>Shows where the type stands on the map, and back.</summary>
    private Btn MapBtn(BuildingType t)
    {
        bool on = _mapMode == MapMode.Buildings && _mapBuilding == t.Key;
        return new Btn("Haritada", on ? "bd:map:" : $"bd:map:{t.Key}", On: on, Hint: "Bu türün il il seviyelerini haritada gösterir");
    }

    /// <summary>What stands in a province, for the right panel: any country's.</summary>
    private void DescribeBuildingsIn(Sheet sb, int province)
    {
        if (World.Buildings is not { } b) return;
        var here = b.Definition.Types.Where(t => b.Level(province, t.Index) > 0).ToList();
        if (here.Count > 0)
        {
            sb.Head("Binalar", Tip("buildings"), Construction.Works(World, province) ? "" : "işgal altında, çalışmıyor");
            sb.Stats(2, here.Select(t => new Figure("b_" + t.Key, t.NameTr, $"{b.Level(province, t.Index)} / {b.Definition.Most(province, t)}", Tip("b_" + t.Key))));
        }
        foreach (var p in b.Projects(World.Provinces.Owner(province)).Where(p => p.Province == province))
            sb.Append($"Yapılıyor: {Esc(b.Definition.Types[p.Type].NameTr)}, {BuildTime(p.Left)} kaldı\n");
    }

    private bool BuildingClick(string meta)
    {
        if (!meta.StartsWith("bd:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        var p = meta.Split(':');
        if (p[1] == "map")
        {
            _mapBuilding = p[2].Length > 0 ? p[2] : null;
            SetMapMode(_mapBuilding is null ? MapMode.Political : MapMode.Buildings);
        }
        else
        {
            int province = int.Parse(p[3], CultureInfo.InvariantCulture);
            _sim.Commands.Submit(_player, p[1] == "build" ? new Build(p[2], province) : new CancelBuild(p[2], province));
            _pendingPolicies.Add(meta);
        }
        _tip.Visible = false;
        ShowPolicies();
        return true;
    }

    private string BuildingEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':');
        string where = Esc(ProvinceName(int.Parse(s[0], CultureInfo.InvariantCulture)));
        string what = Esc((World.Buildings?.Definition.Find(s[1])?.NameTr ?? s[1]).ToLower(new CultureInfo("tr-TR")));
        return e.Kind switch
        {
            EventKind.BuildingStarted => $"inşaat başladı: {where}, {what}",
            EventKind.BuildingFinished => $"açıldı: {where}, {what} (seviye {s[2]})",
            _ => $"inşaattan vazgeçildi: {where}, {what}",
        };
    }

    /// <summary>Buildings map mode: darker = more levels; land where the type cannot be built stays grey.</summary>
    private Godot.Color? PaintBuildings(int id)
    {
        if (World.Buildings is not { } b || !Def.Province(id).Playable) return Grey;
        if (_mapBuilding is not null && b.Definition.Find(_mapBuilding) is { } t)
        {
            int most = b.Definition.Most(id, t);
            return most == 0 ? Grey : Neutral.Lerp(Ally, b.Level(id, t.Index) / (float)Math.Max(b.Definition.MaxLevel, most));
        }
        int sum = b.Definition.Types.Sum(x => b.Level(id, x.Index));
        return Neutral.Lerp(Ally, Math.Min(1f, sum / 16f));
    }
}
