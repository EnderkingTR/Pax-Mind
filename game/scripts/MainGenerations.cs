using System;
using System.Collections.Generic;
using System.Linq;
using PaxMind.Core.Modifiers;
using PaxMind.Core.People;
using PaxMind.Ui;

namespace PaxMind;

/// <summary>Generations (TASARIM.md §6.19): what each age thinks, what forms those who come of age, and where the parties go.</summary>
public partial class Main
{
    private static readonly (string Name, int From, int To)[] AgeBandNames = [("18–29 yaş", 18, 29), ("30–44 yaş", 30, 44), ("45–64 yaş", 45, 64), ("65 yaş üstü", 65, 0)];

    private static readonly (Formation Cause, string Name, string Icon)[] FormationNames =
    [
        (Formation.Youth, "Gençlik", "people"), (Formation.Tradition, "Ülkenin geleneği", "leader"), (Formation.War, "Savaş ve kriz", "war"),
        (Formation.Hardship, "Geçim sıkıntısı", "work"), (Formation.Prosperity, "İyi yıllar", "growth"), (Formation.Ruler, "Lidere bakış", "approval"),
        (Formation.Schooling, "Okul ve medya", "speech"), (Formation.Mood, "Dönemin havası", "time"),
    ];

    private void DescribeGenerations(Sheet sb, int country)
    {
        var people = World.Society;
        var gen = World.Generations;
        string faint = InkFaint.ToHtml(false);
        Sheet left = new(), right = new();

        left.Append(T("generations", "Kuşaklar") + $" [color=#{faint}]görüşlerini yaşlanınca da taşır.[/color]");
        for (int b = 0; b < AgeBandNames.Length; b++)
        {
            var (name, from, to) = AgeBandNames[b];
            var who = CellSelector.Only(SocietyAxis.Age, b);
            double Of(Opinion o) => MeanOf(country, who, i => people.Value(country, i, o));
            int year = World.Today.Year;
            left.Head(name, Tip("generations"), to == 0 ? $"{year - from} ve öncesi doğumlular" : $"{year - to}–{year - from} doğumlular");
            left.Add(new ScalesBlock([
                new Scale("devletçi", "piyasacı", (Of(Opinion.Economy) + 1) / 2, Tip("economy")),
                new Scale("geleneksel", "seküler", (Of(Opinion.Values) + 1) / 2, Tip("values")),
                new Scale("otoriter", "özgürlükçü", (Of(Opinion.Authority) + 1) / 2, Tip("authority")),
            ]));
        }

        // no colours: neither end of an axis is good or bad
        KindRow Row(string icon, string name, IEnumerable<double> moved, string term)
            => new(icon, name, [.. moved.Select(Points)], term, false);
        string[] axes = ["ekonomi", "değerler", "otorite"];
        right.Head("18 yaşına basanlar", Tip("formation"), "anne babalarına göre, puan");
        var causes = FormationNames.Where(f => Enumerable.Range(0, 3).Any(a => Math.Abs(gen.Formed(country, f.Cause, a)) >= 0.005)).ToList();
        if (causes.Count == 0) right.Append($"[color=#{faint}]İlk hesap yılın içinde yapılır.[/color]");
        else
        {
            right.Add(new KindsBlock(axes, [.. causes.Select(f => Row(f.Icon, f.Name, Enumerable.Range(0, 3).Select(a => gen.Formed(country, f.Cause, a)), "formation"))], Narrow: true));
            right.Append($"[color=#{faint}]Artı: piyasacı, seküler, özgürlükçü. Eksi: devletçi, geleneksel, otoriter.[/color]");
        }

        right.Head("Son yılların izi", Tip("formation"), "gençlerin belleğinde");
        Bar Trace(string name, double v) => new(name, v, $"%{Percent(v)}");
        right.Bars(new[] { Trace("Savaş ve kriz", gen.War(country)), Trace("Geçim sıkıntısı", gen.Hardship(country)), Trace("İyi yıllar", gen.Prosperity(country)) });

        var blocs = _politics.For(country)!.Blocs;
        if (blocs.Count > 0)
        {
            right.Head("Partiler nereye kaydı", Tip("bloc_drift"), "2027'den beri, puan");
            right.Add(new KindsBlock(axes, [.. blocs.Select((b, i) => Row("law", b.NameTr, Enumerable.Range(0, 3).Select(a => World.Politics.BlocViews(country, i)[a] - b.Ideology[a]), "bloc_drift"))], Narrow: true));
        }
        sb.Add(new SplitBlock(left, right, HalfText - 50, HalfText + 50));
    }
}
