using PaxMind.Core.People;

namespace PaxMind.Core.Modifiers;

/// <summary>What a modifier pushes on (§6.7, §6.11). Each one moves the target its value drifts towards.</summary>
public enum Stat
{
    /// <summary>Approval of the leader, per cell.</summary>
    Approval,
    /// <summary>Trust in institutions, per cell.</summary>
    Trust,
    /// <summary>Readiness to protest, per cell, on top of what low approval causes.</summary>
    Unrest,
    /// <summary>Loyalty of one elite to the ruler; reaches no cells.</summary>
    Loyalty,
}

/// <summary>
/// Which cells of a country an effect reaches: one bit per position on each axis, so "the young
/// and urban" is two masks. Identity bits are resolved per country from group keys.
/// </summary>
public readonly record struct CellSelector(byte Age, byte Education, byte Settlement, byte Identity)
{
    public static readonly CellSelector All = new(0xFF, 0xFF, 0xFF, 0xFF);

    /// <summary>Matches no cell: an effect on a group the country does not have.</summary>
    public static readonly CellSelector None = new(0xFF, 0xFF, 0xFF, 0);

    public bool Matches(int cell)
        => (Age >> (int)Cells.Age(cell) & 1) != 0
        && (Education >> (int)Cells.EducationOf(cell) & 1) != 0
        && (Settlement >> (int)Cells.SettlementOf(cell) & 1) != 0
        && (Identity >> Cells.Identity(cell) & 1) != 0;

    /// <summary>Only the cells of one position on one axis, e.g. one identity group.</summary>
    public static CellSelector Only(SocietyAxis axis, int position)
    {
        byte bit = (byte)(1 << position);
        return axis switch
        {
            SocietyAxis.Age => All with { Age = bit },
            SocietyAxis.Education => All with { Education = bit },
            SocietyAxis.Settlement => All with { Settlement = bit },
            _ => All with { Identity = bit },
        };
    }
}

/// <summary>
/// An effect as the data describes it, before it reaches a country: identity groups are still
/// keys, because every country has its own groups.
/// </summary>
/// <param name="Value">Change of the target value on the 0..1 scale.</param>
/// <param name="Lean">Economy, values, authority: adds Lean · the cell's ideology, so people react by their views.</param>
/// <param name="Identities">Group keys, or null for every group.</param>
/// <param name="Fade">Days until the effect settles at <paramref name="Lasting"/>; 0 = it never fades.</param>
/// <param name="Lasting">Share of the effect left after <paramref name="Fade"/> days (0 = it passes).</param>
/// <param name="Elite">For loyalty: the elite (an <c>EliteKind</c>), or <see cref="TargetElite"/>; otherwise -1.</param>
public sealed record EffectSpec(
    Stat Stat, double Value, IReadOnlyList<double> Lean,
    byte AgeMask, byte EducationMask, byte SettlementMask, IReadOnlyList<string>? Identities,
    int Fade, double Lasting, int Elite = -1)
{
    /// <summary>The elite an action is aimed at, chosen when it is taken.</summary>
    public const int TargetElite = -2;

    /// <summary>The cells this effect reaches in a country with these identity groups.</summary>
    public CellSelector Resolve(IReadOnlyList<IdentityGroup> groups)
    {
        byte identity = 0xFF;
        if (Identities is not null)
        {
            identity = 0;
            for (int g = 0; g < groups.Count; g++)
                if (Identities.Contains(groups[g].Key)) identity |= (byte)(1 << g);
        }
        return new CellSelector(AgeMask, EducationMask, SettlementMask, identity);
    }
}

/// <summary>
/// One effect on a country's people, with where it came from (TASARIM.md §10.2). Everything that
/// moves opinion is a modifier, so the interface can always answer "why did this change?".
/// </summary>
/// <param name="Source">Stable key of the cause, e.g. "policy:fuel_subsidy". Removing a cause removes its modifiers.</param>
/// <param name="LabelTr">The cause as the interface names it.</param>
/// <param name="Issue">Index into the country's issues; the effect is stronger where people rank it high. -1 = none.</param>
/// <param name="StartDay">Day the effect began; it fades from there.</param>
/// <param name="Elite">For <see cref="Stat.Loyalty"/>: the elite (an <c>EliteKind</c>); otherwise -1.</param>
/// <param name="Channel">A <see cref="MediaChannel"/> the message travels on (§7.1): it reaches each cell
/// by the cell's use of that channel, 1 for an average one. -1 = it reaches everyone alike.</param>
public sealed record Modifier(
    string Source, string LabelTr, Stat Stat, double Value, IReadOnlyList<double> Lean, int Issue,
    CellSelector Target, int StartDay, int Fade, double Lasting, int Elite = -1, int Channel = -1)
{
    /// <summary>How much of the effect is left on a day: 1 at the start, <see cref="Lasting"/> after the fade.</summary>
    public double Strength(int day)
    {
        if (Fade <= 0) return 1;
        double left = Math.Max(0, 1 - (day - StartDay) / (double)Fade);
        return Lasting + (1 - Lasting) * left;
    }

    /// <summary>Average strength over <paramref name="days"/> days from <paramref name="from"/>, sampled monthly.</summary>
    public double AverageStrength(int from, int days)
    {
        int samples = Math.Max(1, days / 30);
        double sum = 0;
        for (int k = 0; k < samples; k++) sum += Strength(from + (int)((k + 0.5) * days / samples));
        return sum / samples;
    }

    /// <summary>True once nothing of the effect is left.</summary>
    public bool Spent(int day) => Fade > 0 && Lasting <= 0 && day - StartDay >= Fade;

    /// <summary>The effect on one cell, before the fade, for a cell with this ideology and issue salience.</summary>
    public double On(double economy, double values, double authority, double salience)
        => (Value + Lean[0] * economy + Lean[1] * values + Lean[2] * authority) * salience;

    /// <param name="target">The elite an action is aimed at, for effects on <see cref="EffectSpec.TargetElite"/>.</param>
    public static Modifier From(EffectSpec e, string source, string labelTr, int issue, IReadOnlyList<IdentityGroup> groups, int day, int target = -1)
        => new(source, labelTr, e.Stat, e.Value, e.Lean, issue,
            e.Stat == Stat.Loyalty ? CellSelector.None : e.Resolve(groups), day, e.Fade, e.Lasting,
            e.Elite == EffectSpec.TargetElite ? target : e.Elite);

    /// <summary>A modifier that reaches no cells and pushes one elite's loyalty.</summary>
    public static Modifier OnElite(string source, string labelTr, int elite, double value, int day, int fade, double lasting)
        => new(source, labelTr, Stat.Loyalty, value, NoLean, -1, CellSelector.None, day, fade, lasting, elite);

    internal static readonly double[] NoLean = [0, 0, 0];
}

/// <summary>The modifiers on every country's people. Only the country's own phase changes its list.</summary>
public sealed class ModifierTable
{
    private readonly List<Modifier>[] _byCountry;

    internal ModifierTable(int countries)
    {
        _byCountry = new List<Modifier>[countries];
        for (int c = 0; c < countries; c++) _byCountry[c] = [];
    }

    /// <summary>Active modifiers of a country, oldest first.</summary>
    public IReadOnlyList<Modifier> Of(int country) => _byCountry[country];

    internal List<Modifier> ListOf(int country) => _byCountry[country];

    internal void Add(int country, Modifier m) => _byCountry[country].Add(m);

    internal int RemoveSource(int country, string source) => _byCountry[country].RemoveAll(m => m.Source == source);

    internal void Replace(int country, List<Modifier> mods) => _byCountry[country] = mods;

    /// <summary>Drops the modifiers that have faded out entirely.</summary>
    internal void Prune(int country, int day) => _byCountry[country].RemoveAll(m => m.Spent(day));

    internal void HashInto(ref StateHasher h)
    {
        foreach (var list in _byCountry)
        {
            h.Add(list.Count);
            foreach (var m in list)
            {
                h.Add(Rng.HashName(m.Source));
                h.Add((int)m.Stat);
                h.Add(m.Elite);
                h.Add(m.Value);
                h.Add(m.StartDay);
                h.Add(m.Channel);
            }
        }
    }
}
