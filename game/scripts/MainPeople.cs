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
        var people = World.Society;
        var def = _society.For(country)!;
        int cells = people.CellsOf(country);
        string faint = InkFaint.ToHtml(false);
        if (_group is { Axis: SocietyAxis.Identity } g && g.Position >= def.Identities.Count) _group = null; // another country's

        double Count(CellSelector who) => Enumerable.Range(0, cells).Where(who.Matches).Sum(i => people.People(country, i));
        double Mean(CellSelector who, Func<int, double> of)
        {
            double sum = 0, n = 0;
            for (int i = 0; i < cells; i++)
            {
                if (!who.Matches(i)) continue;
                double p = people.People(country, i);
                sum += p * of(i);
                n += p;
            }
            return n > 0 ? sum / n : 0;
        }

        Sheet left = new(), right = new();
        double adults = people.Adults(country), mean = people.MeanApproval(country);
        GroupRow Row(string name, CellSelector who, string meta, bool on)
        {
            double approval = Mean(who, i => people.Approval(country, i)), protest = Mean(who, i => people.Protest(country, i));
            return new GroupRow(name, $"%{Percent(Count(who) / adults)}", approval, $"%{Percent(approval)}", protest < 0.0005 ? "yok" : $"%{Dec(protest * 100)}", Level(approval, 0.35, 0.5), meta, on);
        }
        left.Add(new GroupsBlock(["nüfus", "onay", "protesto"], [Row("Herkes", CellSelector.All, "pp:all", _group is null)], mean));
        string picked = "Herkes";
        foreach (var (axis, title, tip, fixedNames) in Axes)
        {
            var names = axis == SocietyAxis.Identity ? def.Identities.Select(x => x.NameTr).ToArray() : fixedNames;
            if (names.Length == 0) continue;
            left.Head(title, Tip(tip));
            // a group nobody belongs to, like the countryside of a city state, is left out
            left.Add(new GroupsBlock(["", "", ""], [.. names.Select((n, i) => (Name: n, At: i, Who: CellSelector.Only(axis, i))).Where(x => Count(x.Who) >= 1)
                .Select(x => Row(x.Name, x.Who, $"pp:{(int)axis}:{x.At}", _group == (axis, x.At)))], mean));
            if (_group is { } chosen && chosen.Axis == axis) picked = names[chosen.Position];
        }
        if (_group is null) left.Append($"[color=#{faint}]Çizgi ülke ortalamasını gösterir. Ayrıntı için bir kesime tıkla.[/color]\n");
        RegionDefaultNote(left, def);

        var sel = _group is { } at ? CellSelector.Only(at.Axis, at.Position) : CellSelector.All;
        double now = Mean(sel, i => people.Approval(country, i)), target = PublicOpinion.Target(World, country, Stat.Approval, sel);
        right.Head(picked, null, $"{People(Count(sel))} kişi");
        right.Stats(3,
            new Figure("approval", "Onay", $"%{Percent(now)}", Tip("approval"), Percent(target) != Percent(now) ? $"→ %{Percent(target)}" : "sabit", Level(target - now, -0.005, 0.005)),
            new Figure("trust", "Güven", $"%{Percent(Mean(sel, i => people.Value(country, i, Opinion.Trust)))}", Tip("trust")),
            new Figure("protest", "Aktivizm", $"%{Percent(Mean(sel, i => people.Value(country, i, Opinion.Activism)))}", Tip("activism")));

        right.Head("Onayın nedenleri", Tip("reasons"), "puan");
        var reasons = PublicOpinion.Reasons(World, country, Stat.Approval, sel).Where(r => Math.Abs(r.Effect) >= 0.005).Take(5).ToList();
        if (reasons.Count == 0) right.Append($"[color=#{faint}]Belirgin bir neden yok; onay görüşlerin lidere yakınlığından ve güvenden geliyor.[/color]");
        else right.Effects(reasons.Select(r => new Effect(r.LabelTr, Points(r.Effect), Math.Sign(r.Effect))));

        var blocs = _politics.For(country)!.Blocs;
        if (blocs.Count > 0)
        {
            int government = World.Politics.GovernmentBloc(country);
            right.Head("Oy niyeti", Tip("vote_intention"));
            right.Bars(blocs.Select((b, i) => (Name: b.NameTr, Share: Mean(sel, c => people.Support(country, c, i)), Rules: i == government)).OrderByDescending(x => x.Share)
                .Select(x => new Bar(x.Name + (x.Rules ? " (iktidar)" : ""), x.Share, $"%{Percent(x.Share)}", Strong: x.Rules)));
        }

        right.Head("Ne istiyor", Tip("priorities"), "önem payı");
        right.Bars(def.Opinion.Issues.Select((x, k) => (x.NameTr, Weight: Mean(sel, c => people.Demand(country, c, k)))).OrderByDescending(x => x.Weight).Take(3)
            .Select(x => new Bar(x.NameTr, x.Weight, $"%{Percent(x.Weight)}")));
        right.Append("Eğilim: " + Leanings(Mean(sel, i => people.Value(country, i, Opinion.Economy)),
            Mean(sel, i => people.Value(country, i, Opinion.Values)), Mean(sel, i => people.Value(country, i, Opinion.Authority))));

        right.Head("Haber kaynağı", Tip("media"));
        string[] channels = ["TV", "sosyal medya", "basın", "çevre"];
        right.Bars(channels.Select((c, k) => (Name: c, Share: Mean(sel, i => people.Media(country, i, (MediaChannel)k)))).Select(x => new Bar(x.Name, x.Share, $"%{Percent(x.Share)}")));
        sb.Add(new SplitBlock(left, right, HalfText + 35, HalfText - 35));
    }

    private bool PeopleClick(string meta)
    {
        if (!meta.StartsWith("pp:")) return false;
        var p = meta.Split(':');
        _group = p[1] == "all" ? null : ((SocietyAxis)int.Parse(p[1], CultureInfo.InvariantCulture), int.Parse(p[2], CultureInfo.InvariantCulture));
        _tip.Visible = false;
        ShowPolicies();
        return true;
    }
}
