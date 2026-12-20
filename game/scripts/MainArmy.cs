using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Commands;
using PaxMind.Core.Military;

namespace PaxMind;

/// <summary>The army in the panels (TASARIM.md §6.17): manpower, units and where they are, raising, kit and arms orders.</summary>
public partial class Main
{
    private static string ArmyReject(string why) => why switch
    {
        "no army" => "ordu yok",
        "no manpower" => "insan gücü yok",
        "last unit" => "son birlik",
        "not in reserve" => "önce yedeğe al",
        "no such unit" => "birlik yok",
        "already in reserve" => "zaten yedekte",
        "already there" => "zaten orada",
        "not in that war" => "o savaşta değiliz",
        "not an enemy" => "düşman değil",
        "no front" => "cephe yok",
        "bad amount" => "geçersiz miktar",
        "industry too weak" => "sanayi yetersiz",
        "not a seller" => "satmıyor",
        "will not sell" => "bize satmıyor",
        _ => why,
    };

    private string ArmyLink(string meta, string text, string? rejected)
    {
        string faint = InkFaint.ToHtml(false);
        if (_pendingPolicies.Contains(meta)) return $"[color=#{faint}]{text} (sırada)[/color]";
        if (rejected is not null) return $"[color=#{faint}]{text} ({Esc(ArmyReject(rejected))})[/color]";
        return $"[url={meta}]{text}[/url]";
    }

    private static string Bn(double v) => v.ToString(v < 1 ? "0.00" : "0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " milyar $";

    /// <summary>The player's army: manpower and cost, units by where they are, raising units, the store and arms orders.</summary>
    private void DescribeArmy(StringBuilder sb, int country)
    {
        string faint = InkFaint.ToHtml(false);
        var a = World.Army!;
        var def = a.Definition;
        var s = def.Army;
        double men = a.Men(country), manpower = Armies.Manpower(World, country);
        sb.Append($"{T("manpower", "İnsan gücü")}: {People(men)} silah altında / en çok {People(manpower)}");
        sb.Append($" [color=#{faint}](çağrılabilecek {People(Armies.Available(World, country))})[/color]\n");
        double ratio = Armies.Power(a, country) / Math.Max(1e-9, a.StartPower(country));
        sb.Append($"{T("army_power", "Ordu gücü")}: 2027'nin %{Percent(ratio)}'i · ek maliyet: GSYH'nin %{Dec(Armies.CostOf(World, country))}'i");
        sb.Append($" · büyümeye etkisi {Points(Armies.GrowthOf(World, country))}\n");
        sb.Append($"{T("army_command", "Komuta")}: ");
        sb.Append(a.Manual(country)
            ? $"[u]elle[/u] · {ArmyLink("ar:auto:0", "genelkurmaya bırak", null)}"
            : $"[u]genelkurmay[/u] · {ArmyLink("ar:auto:1", "elle yönet", null)}");
        sb.Append($"\n[color=#{faint}]Genelkurmay birlikleri cephelere uzunluklarına ve tutuma göre dağıtır. Bir birliği elle göndermek komutayı elle yönetime alır.[/color]\n\n");

        // units, by where they are
        var units = a.Of(country);
        var fronts = new List<(int War, int Enemy)>();
        foreach (var w in Wr.Of(country))
            foreach (var f in Wr.FrontsOf(w.Id, country))
                fronts.Add((w.Id, f.Enemy(country)));
        void Line(Unit u)
        {
            var k = def.Kind(u.Kind);
            sb.Append($"  {Esc(Armies.Name(World, u))}: {Thousands(u.Men)}/{Thousands(u.Full)} asker");
            sb.Append($" · {T("equipment", "donanım")} %{Percent(u.Equipment)} · {T("training", "eğitim")} %{Percent(u.Training)} · {T("morale", "moral")} %{Percent(u.Morale)}");
            if (u.OnTheWay(World.Day)) sb.Append($" [color=#{faint}]({u.Arrive - World.Day} gün yolda)[/color]");
            sb.Append("\n    ");
            var links = new List<string>();
            foreach (var (war, enemy) in fronts)
                if (u.War != war || u.Enemy != enemy)
                    links.Add(ArmyLink($"ar:deploy:{u.Id}:{war}:{Tag(enemy)}", $"→ {Esc(CountryName(enemy))} cephesi", Armies.CheckDeploy(World, country, u, war, enemy)));
            if (!u.InReserve) links.Add(ArmyLink($"ar:deploy:{u.Id}:0:", "yedeğe al", null));
            else links.Add(ArmyLink($"ar:disband:{u.Id}", "dağıt", Armies.CheckDisband(World, country, u)));
            sb.Append(string.Join(" · ", links)).Append('\n');
        }
        foreach (var (war, enemy) in fronts)
        {
            var here = units.Where(u => u.War == war && u.Enemy == enemy).ToList();
            sb.Append($"{T("front", "Cephe")}: {Esc(CountryName(enemy))} — {here.Count(u => u.AtFront(World.Day))} birlik cephede, {here.Count(u => u.OnTheWay(World.Day))} yolda\n");
            foreach (var u in here) Line(u);
        }
        var stray = units.Where(u => !u.InReserve && !fronts.Contains((u.War, u.Enemy))).ToList();
        if (stray.Count > 0)
        {
            sb.Append($"[color=#{faint}]Cephesi kalmayan birlikler[/color]\n");
            foreach (var u in stray) Line(u);
        }
        var reserve = units.Where(u => u.InReserve).ToList();
        sb.Append($"{T("reserve", "Yedek")}: {reserve.Count} birlik\n");
        foreach (var u in reserve) Line(u);

        // raising
        sb.Append($"\n{T("raise_unit", "Birlik kur")}:\n");
        foreach (var k in def.Kinds)
        {
            double stock = a.Stock(country, k.Kind);
            sb.Append("  ").Append(ArmyLink($"ar:raise:{(int)k.Kind}", Esc(k.NameTr), Armies.CheckRaise(World, country, k.Kind)));
            sb.Append($" [color=#{faint}]{Thousands(k.Men)} asker, depodan {Dec(Math.Min(1, stock))} takım donanım; yeni birlik eğitimsiz başlar[/color]\n");
        }

        // the store and orders
        sb.Append($"\n{T("arms", "Donanım")}: depoda ");
        sb.Append(string.Join(" · ", def.Kinds.Select(k => $"{Esc(k.NameTr)} {Dec(a.Stock(country, k.Kind))}"))).Append(" takım\n");
        int industry = def.For(country)!.Industry;
        sb.Append($"  {T("arms_industry", "savunma sanayii")}: seviye {industry}, yılda {Bn(s.Industry[industry])}\n");
        foreach (var o in a.Orders(country))
        {
            string who = o.AtHome ? "yurt içi" : Esc(CountryName(o.Seller));
            string state = o.AtHome ? $"%{Percent(o.Done / o.Total)} hazır" : $"{o.Due - World.Day} gün sonra gelir";
            sb.Append($"  sipariş: {o.Sets} takım {Esc(def.Kind(o.Kind).NameTr)}, {who}, {Bn(o.Total)} [color=#{faint}]({state})[/color]\n");
        }
        sb.Append($"  sipariş ver (1 takım):\n");
        foreach (var k in def.Kinds)
        {
            var links = new List<string> { ArmyLink($"ar:order:{(int)k.Kind}:", $"yurt içi {Bn(k.Price)}", Armies.CheckOrder(World, country, k.Kind, 1, -1)) };
            foreach (int seller in def.Sellers)
                links.Add(ArmyLink($"ar:order:{(int)k.Kind}:{Tag(seller)}", $"{Esc(CountryName(seller))} {Bn(k.Price * s.ForeignMarkup)}", Armies.CheckOrder(World, country, k.Kind, 1, seller)));
            sb.Append($"    {Esc(k.NameTr)}: {string.Join(" · ", links)}\n");
        }
        sb.Append($"[color=#{faint}]Yurt içi siparişler sanayinin yıllık kapasitesiyle sırayla yapılır. Dışarıdan alınan donanım {s.DeliveryDays} günde gelir; satıcı bize küserse ya da yaptırım koyarsa satış durur.[/color]\n");
    }

    /// <summary>Any country's army in the "Dış" tab: its size against the start.</summary>
    private void DescribeCountryArmy(StringBuilder sb, int country)
    {
        if (World.Army is not { } a || !a.Has(country)) return;
        double ratio = Armies.Power(a, country) / Math.Max(1e-9, a.StartPower(country));
        sb.Append($"\n{T("army_power", "Ordu")}: {a.Of(country).Count} birlik, {People(a.Men(country))} asker, 2027 gücünün %{Percent(ratio)}'i\n");
    }

    private bool ArmyClick(string meta)
    {
        if (!meta.StartsWith("ar:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        var p = meta.Split(':');
        int Int(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        Command? cmd = p[1] switch
        {
            "auto" => new SetArmyCommand(p[2] == "1"),
            "raise" => new RaiseUnit((UnitKind)Int(2)),
            "disband" => new DisbandUnit(Int(2)),
            "deploy" => new DeployUnit(Int(2), Int(3), p[4]),
            "order" => new OrderArms((UnitKind)Int(2), 1, p[3]),
            _ => null,
        };
        if (cmd is not null)
        {
            _sim.Commands.Submit(_player, cmd);
            _pendingPolicies.Add(meta);
        }
        _tip.Visible = false;
        ShowPolicies();
        return true;
    }

    private string ArmyEventText(WorldEvent e)
    {
        var s = e.Subject.Split(':');
        var def = World.Army?.Definition;
        string Kind(string key) => def?.Kinds.FirstOrDefault(k => k.Key == key)?.NameTr ?? key;
        string From(string tag) => tag.Length == 0 ? "yurt içinden" : ByTag(tag) is var c and >= 0 ? $"{Esc(CountryName(c))} hükümetinden" : Esc(tag);
        return e.Kind switch
        {
            EventKind.UnitRaised => $"{s[1]}. {Esc(Kind(s[0]))} Tümeni'ni kurdu",
            EventKind.UnitDisbanded => $"{s[1]}. {Esc(Kind(s[0]))} Tümeni'ni dağıttı",
            EventKind.ArmsOrdered => $"{From(s[0])} {s[2]} takım {Esc(Kind(s[1]).ToLowerInvariant())} donanımı sipariş etti",
            EventKind.ArmsDelivered => $"{From(s[0])} {s[2]} takım {Esc(Kind(s[1]).ToLowerInvariant())} donanımı teslim aldı",
            _ => $"{From(s[0])} silah satışı durdu",
        };
    }
}
