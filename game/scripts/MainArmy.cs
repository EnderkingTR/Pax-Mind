using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PaxMind.Core;
using PaxMind.Core.Commands;
using PaxMind.Core.Military;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>The army in the panels (TASARIM.md §6.17): manpower, units and where they are, raising, kit and arms orders.</summary>
public partial class Main
{
    private static string ArmyReject(string why) => why switch
    {
        "no army" => "ordu yok",
        "no manpower" => "insan gücü yok",
        "last unit" => "son birlik",
        "in battle" => "çarpışmada",
        "not at home" => "önce yurda getir",
        "no such unit" => "birlik yok",
        "bad amount" => "geçersiz miktar",
        "industry too weak" => "sanayi yetersiz",
        "no factory" => "çalışan silah fabrikası yok",
        "not a seller" => "satmıyor",
        "will not sell" => "bize satmıyor",
        _ => why,
    };

    private Btn ArmyBtn(string meta, string text, string? rejected, string hint = "", bool main = false)
        => Do(meta, text, rejected is null ? null : ArmyReject(rejected), main, hint);

    private static string UnitIcon(KindDef k) => $"u_{k.Key}";

    private static string Bn(double v) => v.ToString(v < 1 ? "0.00" : "0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " milyar $";

    private UnitKind _armyKind; // the kind whose numbers and suppliers the army view shows

    /// <summary>
    /// The army view (TASARIM.md §12.11): the army in four numbers; at the left its divisions, those in
    /// battle first; at the right the kinds, and for the one picked what it can do and where its kit comes from.
    /// </summary>
    private void DescribeArmy(Sheet sb, int country)
    {
        var a = World.Army!;
        var units = a.Of(country);
        double ratio = Armies.Power(a, country) / Math.Max(1e-9, a.StartPower(country));
        sb.Stats(4,
            new("army_power", "Ordu gücü", $"%{Percent(ratio)}", Tip("army_power"), "2027 = %100", Level(ratio, 0.9, 1.1)),
            new("people", "Silah altında", People(a.Men(country)), Tip("manpower"), $"{People(Armies.Available(World, country))} çağrılabilir"),
            new("u_infantry", "Tümen", $"{units.Count}", Tip("units_here"), $"{units.Count(u => u.InBattle)} çarpışmada"),
            new("money", "Ek maliyet", $"%{Dec(Armies.CostOf(World, country))}", Tip("army_power"), $"büyümeye {Points(Armies.GrowthOf(World, country))}"));
        var list = new Sheet();
        DescribeDivisions(list, country);
        var kit = new Sheet();
        DescribeKinds(kit, country);
        sb.Add(new SplitBlock(list, kit, UnitsText, KitText));
    }

    private void DescribeDivisions(Sheet sb, int country)
    {
        var a = World.Army!;
        bool manual = a.Manual(country);
        sb.Head("Komuta", Tip("army_command"));
        sb.Buttons(ArmyBtn("ar:auto:0", "Genelkurmay", null, "Birlikleri cephelere uzunluklarına ve tutuma göre dağıtır.") with { On = !manual },
            ArmyBtn("ar:auto:1", "Elle", null, "Birlikler yalnızca senin emrinle yürür.") with { On = manual });
        sb.Append($"[color=#{InkFaint.ToHtml(false)}]Haritada sol tıkla seç, sağ tıkla gönder.[/color]");

        UnitRow Row(Unit u)
        {
            int holder = World.Provinces.Controller(u.Location);
            string place = ProvinceName(u.Location) + (u.Moving ? $" → {ProvinceName(u.Goal)}" : "")
                + (holder >= 0 && holder != country && Wr.Siege(u.Location) > 0 ? $", kuşatma %{Percent(Wr.Siege(u.Location))}" : holder >= 0 && holder != country ? $" ({CountryName(holder)})" : "");
            return new UnitRow(UnitIcon(a.Definition.Kind(u.Kind)), Armies.Name(World, u), place, u.InBattle ? -1 : 0, u.Equipment, u.Training, u.Morale,
                $"un:sel:{u.Id}", _selUnits.Contains(u.Id),
                $"{Thousands(u.Men)} asker\nDonanım %{Percent(u.Equipment)}\nEğitim %{Percent(u.Training)}\nMoral %{Percent(u.Morale)}");
        }
        foreach (var (title, group) in new[]
        {
            ("Çarpışmada", a.Of(country).Where(u => u.InBattle)), ("Yolda", a.Of(country).Where(u => !u.InBattle && u.Moving)), ("Yerinde", a.Of(country).Where(u => !u.InBattle && !u.Moving)),
        })
        {
            var rows = group.OrderBy(u => ProvinceName(u.Location), StringComparer.Create(new CultureInfo("tr-TR"), false)).ThenBy(u => u.Id).Select(Row).ToList();
            if (rows.Count == 0) continue;
            sb.Head(title, Tip("unit_state"), "donanım, eğitim, moral");
            sb.Add(new UnitsBlock(rows));
        }
    }

    private void DescribeKinds(Sheet sb, int country)
    {
        var a = World.Army!;
        var def = a.Definition;
        var s = def.Army;
        var units = a.Of(country);
        sb.Head("Türler", Tip("arms"));
        sb.Add(new KindsBlock(["tümen", "asker", "depoda takım"], [.. def.Kinds.Select(k => new KindRow(UnitIcon(k), k.NameTr,
            [$"{units.Count(u => u.Kind == k.Kind)}", People(units.Where(u => u.Kind == k.Kind).Sum(u => u.Men)), Dec(a.Stock(country, k.Kind))],
            $"ar:kind:{(int)k.Kind}", k.Kind == _armyKind))]));

        var kind = def.Kind(_armyKind);
        sb.Head($"{kind.NameTr} tümeni", Tip("raise_unit"), $"{Thousands(kind.Men)} asker");
        sb.Add(new PhotoBlock(UnitIcon(kind)));
        Bar Force(string label, double v, string tip) => new(label, v / 2, v.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ','), Tip(tip));
        var force = new List<Bar> { Force("Saldırı", kind.Attack, "unit_attack"), Force("Savunma", kind.Defence, "unit_defence"), Force("Şehirde saldırı", kind.Attack * kind.Urban, "unit_urban") };
        if (kind.AirCover > 0) force.Add(Force("Hava örtüsü", kind.AirCover, "unit_cover"));
        sb.Add(new BarsBlock(force));
        if (kind.Support) sb.Append($"{T("unit_support", "Destek birliği")}: tek başına cephe tutmaz.");
        sb.Steps(new StepRow(ArmyBtn($"ar:raise:{(int)kind.Kind}", "Tümen kur", Armies.CheckRaise(World, country, kind.Kind), "Yeni birlik eğitimsiz başlar, donanımını depodan alır.", main: true),
            a.Stock(country, kind.Kind) >= 1 ? "depoda donanımı var" : "depoda tam takım yok", a.Stock(country, kind.Kind) >= 1 ? 0 : -1));

        sb.Head("Donanım al", Tip("arms"), "bir takım");
        var sources = new List<StepRow>
        {
            new(ArmyBtn($"ar:order:{(int)kind.Kind}:", "Yurt içi", Armies.CheckOrder(World, country, kind.Kind, 1, -1), "Silah fabrikalarının yıllık kapasitesiyle sırayla yapılır."), $"{Bn(kind.Price)}, sırayla yapılır"),
        };
        foreach (int seller in def.Sellers)
            sources.Add(new(ArmyBtn($"ar:order:{(int)kind.Kind}:{Tag(seller)}", CountryName(seller), Armies.CheckOrder(World, country, kind.Kind, 1, seller),
                "Satıcı bize küserse ya da yaptırım koyarsa satış durur."), $"{Bn(kind.Price * s.ForeignMarkup)}, {s.DeliveryDays} günde"));
        sb.Steps(sources);

        sb.Head("Savunma sanayii", Tip("arms_industry"), $"seviye {def.For(country)!.Industry}");
        sb.Append($"{T("b_arms", "Fabrikalar")} yılda {Bn(PaxMind.Core.Buildings.Construction.KitCapacity(World, country))} üretir.");
        var orders = a.Orders(country);
        if (orders.Count > 0)
            sb.Add(new BarsBlock([.. orders.Select(o =>
            {
                double done = o.AtHome ? o.Done / o.Total : (World.Day - o.Placed) / (double)Math.Max(1, o.Due - o.Placed);
                return new Bar($"{o.Sets} takım {Lower(def.Kind(o.Kind).NameTr)}, {(o.AtHome ? "yurt içi" : CountryName(o.Seller))}", done,
                    o.AtHome ? $"%{Percent(done)}" : $"{Math.Max(0, o.Due - World.Day)} gün", Tip("arms"));
            })]));
    }

    private static string Lower(string s) => s.ToLower(new CultureInfo("tr-TR"));

    /// <summary>Any country's army in the "Dış" tab: its size against the start.</summary>
    private void DescribeCountryArmy(Sheet sb, int country)
    {
        if (World.Army is not { } a || !a.Has(country)) return;
        double ratio = Armies.Power(a, country) / Math.Max(1e-9, a.StartPower(country));
        sb.Append($"\n{T("army_power", "Ordu")}: {a.Of(country).Count} birlik, {People(a.Men(country))} asker, gücü 2027'ye göre %{Percent(ratio)}\n");
    }

    private bool ArmyClick(string meta)
    {
        if (!meta.StartsWith("ar:")) return false;
        if (_player < 0 || _pendingPolicies.Contains(meta)) return true;
        var p = meta.Split(':');
        if (p[1] == "kind")
        {
            _armyKind = (UnitKind)int.Parse(p[2], CultureInfo.InvariantCulture);
            _tip.Visible = false;
            ShowPolicies();
            return true;
        }
        int Int(int i) => int.Parse(p[i], CultureInfo.InvariantCulture);
        Command? cmd = p[1] switch
        {
            "auto" => new SetArmyCommand(p[2] == "1"),
            "raise" => new RaiseUnit((UnitKind)Int(2)),
            "disband" => new DisbandUnit(Int(2)),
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
            EventKind.UnitDestroyed => $"{s[1]}. {Esc(Kind(s[0]))} Tümeni {Esc(Def.Province(int.Parse(s[2], CultureInfo.InvariantCulture)).Name)} yakınında kuşatıldı ve dağıldı",
            EventKind.ArmsOrdered => $"{From(s[0])} {s[2]} takım {Esc(Kind(s[1]).ToLowerInvariant())} donanımı sipariş etti",
            EventKind.ArmsDelivered => $"{From(s[0])} {s[2]} takım {Esc(Kind(s[1]).ToLowerInvariant())} donanımı teslim aldı",
            _ => $"{From(s[0])} silah satışı durdu",
        };
    }
}
