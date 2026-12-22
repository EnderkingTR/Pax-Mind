using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Core.Systems;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>The player's people (TASARIM.md §12.14): every group beside the others, and one of them from close by.</summary>
public partial class Main
{
    private static readonly (SocietyAxis Axis, string Title, string Tip, string[] Names)[] Axes =
    [
        (SocietyAxis.Age, "Yaş", "adults", ["18–29 yaş", "30–44 yaş", "45–64 yaş", "65 yaş üstü"]),
        (SocietyAxis.Education, "Eğitim", "education", ["Düşük eğitim", "Orta eğitim", "Yüksek eğitim"]),
        (SocietyAxis.Settlement, "Yerleşim", "settlement", ["Kentliler", "Kırsal kesim"]),
        (SocietyAxis.Identity, "Kimlik", "identity", []),
    ];

    /// <summary>The group looked at in the opinion view; null = everyone.</summary>
    private (SocietyAxis Axis, int Position)? _group;

    /// <summary>
    /// The opinion view: at the left all groups with their approval, at the right the chosen one:
    /// why it approves or not, whom it votes for, what it wants and where it gets its news.
    /// </summary>
    private void DescribeOwnPeople(Sheet sb, int country)
    {
        if (_group is { Axis: SocietyAxis.Identity } g && g.Position >= _society.For(country)!.Identities.Count) _group = null; // another country's
        Sheet left = new(), right = new();
        ListGroups(left, country, _group, "pp");
        DescribeGroup(right, country, _group);
        GroupWishes(right, country, _group);
        sb.Add(new SplitBlock(left, right, HalfText + 35, HalfText - 35));
    }

    /// <summary>The group looked at in the right panel, and whose it is.</summary>
    private (SocietyAxis Axis, int Position)? _theirGroup;
    private int _theirCountry = -1;

    /// <summary>
    /// Another country's people, for the right panel: the chosen group stands above the list, so that
    /// what a click changes is in view.
    /// </summary>
    private void DescribeTheirPeople(Sheet sb, int country)
    {
        if (_theirCountry != country) (_theirCountry, _theirGroup) = (country, null);
        DescribeGroup(sb, country, _theirGroup);
        sb.Head("Kesimler");
        ListGroups(sb, country, _theirGroup, "pt");
        GroupWishes(sb, country, _theirGroup);
        DescribeInformationSpace(sb, country);
    }

    private static CellSelector Who((SocietyAxis Axis, int Position)? group) => group is { } g ? CellSelector.Only(g.Axis, g.Position) : CellSelector.All;

    private string GroupName(int country, (SocietyAxis Axis, int Position)? group)
        => group is not { } g ? "Herkes" : g.Axis == SocietyAxis.Identity ? _society.For(country)!.Identities[g.Position].NameTr : Axes.First(a => a.Axis == g.Axis).Names[g.Position];

    private double CountOf(int country, CellSelector who)
        => Enumerable.Range(0, World.Society.CellsOf(country)).Where(who.Matches).Sum(i => World.Society.People(country, i));

    /// <summary>The average of a cell's value among some of a country's adults.</summary>
    private double MeanOf(int country, CellSelector who, Func<int, double> of)
    {
        double sum = 0, n = 0;
        for (int i = 0; i < World.Society.CellsOf(country); i++)
        {
            if (!who.Matches(i)) continue;
            double p = World.Society.People(country, i);
            sum += p * of(i);
            n += p;
        }
        return n > 0 ? sum / n : 0;
    }

    /// <summary>Every group with its size, approval and protest; <paramref name="prefix"/> says which panel a click is for.</summary>
    private void ListGroups(Sheet left, int country, (SocietyAxis Axis, int Position)? group, string prefix)
    {
        var people = World.Society;
        var def = _society.For(country)!;
        string faint = InkFaint.ToHtml(false);
        double adults = people.Adults(country), mean = people.MeanApproval(country);
        GroupRow Row(string name, CellSelector who, string meta, bool on)
        {
            double approval = MeanOf(country, who, i => people.Approval(country, i)), protest = MeanOf(country, who, i => people.Protest(country, i));
            return new GroupRow(name, $"%{Percent(CountOf(country, who) / adults)}", approval, $"%{Percent(approval)}", protest < 0.0005 ? "yok" : $"%{Dec(protest * 100)}", Level(approval, 0.35, 0.5), meta, on);
        }
        left.Add(new GroupsBlock(["nüfus", "onay", "protesto"], [Row("Herkes", CellSelector.All, $"{prefix}:all", group is null)], mean));
        foreach (var (axis, title, tip, fixedNames) in Axes)
        {
            var names = axis == SocietyAxis.Identity ? def.Identities.Select(x => x.NameTr).ToArray() : fixedNames;
            if (names.Length == 0) continue;
            left.Head(title, Tip(tip));
            // a group nobody belongs to, like the countryside of a city state, is left out
            left.Add(new GroupsBlock(["", "", ""], [.. names.Select((n, i) => (Name: n, At: i, Who: CellSelector.Only(axis, i))).Where(x => CountOf(country, x.Who) >= 1)
                .Select(x => Row(x.Name, x.Who, $"{prefix}:{(int)axis}:{x.At}", group == (axis, x.At)))], mean));
        }
        if (group is null) left.Append($"[color=#{faint}]Çizgi ülke ortalamasını gösterir. Ayrıntı için bir kesime tıkla.[/color]\n");
        RegionDefaultNote(left, def);

    }

    /// <summary>Whether a group approves and why, and whom it votes for.</summary>
    private void DescribeGroup(Sheet right, int country, (SocietyAxis Axis, int Position)? group)
    {
        var people = World.Society;
        string faint = InkFaint.ToHtml(false);
        var sel = Who(group);
        double now = MeanOf(country, sel, i => people.Approval(country, i)), target = PublicOpinion.Target(World, country, Stat.Approval, sel);
        right.Head(GroupName(country, group), Tip("adults"), $"{People(CountOf(country, sel))} yetişkin");
        right.Stats(3,
            new Figure("approval", "Onay", $"%{Percent(now)}", Tip("approval"), Percent(target) != Percent(now) ? $"→ %{Percent(target)}" : "sabit", Level(target - now, -0.005, 0.005)),
            new Figure("trust", "Güven", $"%{Percent(MeanOf(country, sel, i => people.Value(country, i, Opinion.Trust)))}", Tip("trust")),
            new Figure("protest", "Aktivizm", $"%{Percent(MeanOf(country, sel, i => people.Value(country, i, Opinion.Activism)))}", Tip("activism")));

        right.Head("Onayın nedenleri", Tip("reasons"), "puan");
        var reasons = PublicOpinion.Reasons(World, country, Stat.Approval, sel).Where(r => Math.Abs(r.Effect) >= 0.005).Take(5).ToList();
        if (reasons.Count == 0) right.Append($"[color=#{faint}]Belirgin bir neden yok; onay görüşlerin lidere yakınlığından ve güvenden geliyor.[/color]");
        else right.Effects(reasons.Select(r => new Effect(r.LabelTr, Points(r.Effect), Math.Sign(r.Effect))));

        var blocs = _politics.For(country)!.Blocs;
        if (blocs.Count > 0)
        {
            int government = World.Politics.GovernmentBloc(country);
            right.Head("Oy niyeti", Tip("vote_intention"));
            right.Bars(blocs.Select((b, i) => (Name: b.NameTr, Share: MeanOf(country, sel, c => people.Support(country, c, i)), Rules: i == government)).OrderByDescending(x => x.Share)
                .Select(x => new Bar(x.Name + (x.Rules ? " (iktidar)" : ""), x.Share, $"%{Percent(x.Share)}", Strong: x.Rules)));
        }

    }

    /// <summary>What a group wants, how it leans and where it gets its news.</summary>
    private void GroupWishes(Sheet right, int country, (SocietyAxis Axis, int Position)? group)
    {
        var people = World.Society;
        var def = _society.For(country)!;
        var sel = Who(group);
        right.Head("Ne istiyor", Tip("priorities"), "önem payı");
        right.Bars(def.Opinion.Issues.Select((x, k) => (x.NameTr, Weight: MeanOf(country, sel, c => people.Demand(country, c, k)))).OrderByDescending(x => x.Weight).Take(3)
            .Select(x => new Bar(x.NameTr, x.Weight, $"%{Percent(x.Weight)}")));
        right.Append("Eğilim: " + Leanings(MeanOf(country, sel, i => people.Value(country, i, Opinion.Economy)),
            MeanOf(country, sel, i => people.Value(country, i, Opinion.Values)), MeanOf(country, sel, i => people.Value(country, i, Opinion.Authority))));

        right.Head("Haber kaynağı", Tip("media"));
        string[] channels = ["TV", "sosyal medya", "basın", "çevre"];
        right.Bars(channels.Select((c, k) => (Name: c, Share: MeanOf(country, sel, i => people.Media(country, i, (MediaChannel)k)))).Select(x => new Bar(x.Name, x.Share, $"%{Percent(x.Share)}")));
    }

    private bool PeopleClick(string meta)
    {
        if (!meta.StartsWith("pp:") && !meta.StartsWith("pt:")) return false;
        var p = meta.Split(':');
        (SocietyAxis, int)? group = p[1] == "all" ? null : ((SocietyAxis)int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture));
        if (p[0] == "pp") _group = group;
        else _theirGroup = group;
        _tip.Visible = false;
        ShowPolicies();
        return true;
    }
}
