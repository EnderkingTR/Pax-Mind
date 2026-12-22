using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Buildings;
using PaxMind.Core.Commands;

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
    private string BuildingEffect(BuildingType t, int country, int province)
    {
        double share = World.Society.ProvincePopulation(province) / Math.Max(1, World.Society.Population(country));
        string Small(double v) => (v >= 0 ? "+" : "−") + (Math.Abs(v) < 0.01 ? "0,01'den az" : Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ','));
        var parts = new List<string>();
        if (t.Growth != 0) parts.Add($"büyüme {Small(t.Growth * share)}");
        if (t.Inflation != 0) parts.Add($"enflasyon {Small(t.Inflation * share)}");
        if (t.Revenue != 0) parts.Add($"yılda {Money(t.Revenue * World.Buildings!.Definition.DepositSize(province))} gelir");
        if (t.Kit != 0) parts.Add($"yılda {Money(t.Kit)} donanım");
        if (t.March != 0) parts.Add($"yürüyüş %{Percent(t.March)} kısalır");
        if (t.Sea != 0) parts.Add($"çıkarma %{Percent(t.Sea)} kısalır");
        if (t.Airlift) parts.Add("yolu kesilse de ikmal");
        if (t.Refill != 0) parts.Add($"birlikler %{Percent(t.Refill)} hızlı toparlanır");
        if (t.Siege != 0) parts.Add($"kuşatma %{Percent(t.Siege)} uzar");
        if (t.Defence != 0) parts.Add($"savunma +%{Percent(t.Defence)}");
        if (t.Approval != 0) parts.Add("hizmet alanların onayı artar");
        return string.Join(", ", parts);
    }

    /// <summary>The construction view: spending, sites, and what could be built in the selected province.</summary>
    private void DescribeConstruction(StringBuilder sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        var b = World.Buildings!;
        var def = b.Definition;
        double spending = Construction.Spending(World, country);
        sb.Append($"{T("construction", "Süren inşaat")}: yılda GSYH'nin %{Dec2(spending)}'i · {T("build_capacity", "en çok")} %{Dec(def.Settings.Capacity)}\n");
        sb.Append($"[color=#{faint}]Bütçe yılda %{Dec(def.Settings.Routine)}'i zaten karşılıyor; üstü açığa eklenir.[/color]\n");
        sb.Append($"{T("build_markup", "Yolsuzluk payı")}: fiyatlar %{Percent(Construction.Markup(World, country))} daha yüksek\n");
        double growth = Construction.GrowthOf(World, country), inflation = Construction.InflationOf(World, country);
        if (Math.Abs(growth) >= 0.005 || Math.Abs(inflation) >= 0.005)
            sb.Append($"2027'den beri: büyüme {SignedPoints(growth)} · enflasyon {SignedPoints(inflation)} puan\n");

        if (b.Projects(country).Count > 0)
        {
            sb.Append('\n');
            foreach (var p in b.Projects(country).OrderBy(p => p.Left))
            {
                var t = def.Types[p.Type];
                string state = Construction.Works(World, p.Province) ? $"{BuildTime(p.Left)} kaldı" : "işgal nedeniyle durdu";
                sb.Append($"{Esc(ProvinceName(p.Province))}: {Esc(t.NameTr)}, %{Percent(1 - p.Left / (double)p.Days)} [color=#{faint}]({state}, {Money(p.Price)})[/color] · ");
                sb.Append(BuildLink($"bd:stop:{t.Key}:{p.Province}", "vazgeç", null)).Append('\n');
            }
        }

        // the province: the one selected on the map if it is ours, else the capital
        int at = _selected > 0 && World.Provinces.Owner(_selected) == country ? _selected : World.Crises.Definition.Capital(country);
        if (at <= 0) return;
        double pop = World.Society.ProvincePopulation(at);
        sb.Append($"\n[font_size=19]{Esc(ProvinceName(at))}[/font_size]  [color=#{faint}]{People(pop)} kişi · başka bir il için haritada ona tıkla[/color]\n");
        foreach (var (group, title) in BuildingGroups)
        {
            sb.Append($"\n[color=#{faint}]{title}[/color]\n");
            foreach (var t in def.Types.Where(t => t.Group == group))
            {
                int level = b.Level(at, t.Index), most = def.Most(at, t);
                string? why = Construction.Check(World, country, t, at);
                sb.Append($"{T("b_" + t.Key, Esc(t.NameTr))} {(most > 0 ? $"{level}/{most}" : "")}");
                if (why is "no coast" or "no deposit" or "highest level")
                {
                    sb.Append($" [color=#{faint}]{BuildReject(why)}[/color]");
                    sb.Append(" · ").Append(MapLink(t));
                    sb.Append('\n');
                    continue;
                }
                var q = Construction.QuoteOf(World, country, at, t);
                sb.Append(" · ").Append(BuildLink($"bd:build:{t.Key}:{at}", "inşa et", why)).Append(" · ").Append(MapLink(t));
                sb.Append($"\n  [color=#{faint}]{Money(q.Price)}, {BuildTime(q.Days)} · {BuildingEffect(t, country, at)}[/color]\n");
            }
        }
    }

    private static string Dec2(double v) => v.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');

    private static string SignedPoints(double v) => (v >= 0 ? "+" : "−") + Dec2(Math.Abs(v));

    private string MapLink(BuildingType t)
        => _mapMode == MapMode.Buildings && _mapBuilding == t.Key ? $"[url=bd:map:]haritadan kaldır[/url]" : $"[url=bd:map:{t.Key}]haritada[/url]";

    private string BuildLink(string meta, string text, string? rejected)
    {
        string faint = InkFaint.ToHtml(false);
        if (_pendingPolicies.Contains(meta)) return $"[color=#{faint}]{text} (sırada)[/color]";
        if (rejected is not null) return $"[color=#{faint}]{Esc(BuildReject(rejected))}[/color]";
        return $"[url={meta}][u]{text}[/u][/url]";
    }

    /// <summary>What stands in a province, for the right panel: any country's.</summary>
    private void DescribeBuildingsIn(StringBuilder sb, int province)
    {
        if (World.Buildings is not { } b) return;
        var here = b.Definition.Types.Where(t => b.Level(province, t.Index) > 0).Select(t => $"{Esc(t.NameTr)} {b.Level(province, t.Index)}").ToList();
        if (here.Count == 0) return;
        sb.Append($"{T("buildings", "Binalar")}: {string.Join(", ", here)}");
        if (!Construction.Works(World, province)) sb.Append($" [color=#{InkFaint.ToHtml(false)}](işgal altında, çalışmıyor)[/color]");
        sb.Append('\n');
        int owner = World.Provinces.Owner(province);
        foreach (var p in b.Projects(owner).Where(p => p.Province == province))
            sb.Append($"  yapılıyor: {Esc(b.Definition.Types[p.Type].NameTr)}, {BuildTime(p.Left)} kaldı\n");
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
