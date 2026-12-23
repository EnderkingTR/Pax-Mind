using PaxMind.Core.Politics;

namespace PaxMind.Core.People;

/// <summary>What shapes the views of those who turn 18 (TASARIM.md §6.19).</summary>
public enum Formation
{
    /// <summary>The young think a little unlike their parents, as they did in 2027.</summary>
    Youth,
    /// <summary>What the country has always been like pulls them back.</summary>
    Tradition,
    /// <summary>A war or a crisis they grew up in.</summary>
    War,
    /// <summary>Unemployment, dear prices, a default.</summary>
    Hardship,
    /// <summary>Good years.</summary>
    Prosperity,
    /// <summary>A liked ruler draws the young along, a disliked one drives them the other way.</summary>
    Ruler,
    /// <summary>Schools and media the state holds teach the ruler's views.</summary>
    Schooling,
    /// <summary>What no cause explains: the mood of the time, partly shared by the whole world.</summary>
    Mood,
}

/// <summary>
/// What a country's years leave in those who grow up in them (§6.19): how much war, hardship and
/// good times the last years held, the mood of the time, and what formed the newest adults. It
/// also keeps where each bloc's voters stood at the start, which the blocs follow as they move.
/// </summary>
public sealed class GenerationTable
{
    public const int Causes = 8, Axes = 3, Times = 3;

    internal readonly double[] TimesArr;   // country * Times: war, hardship, prosperity, 0..1
    internal readonly double[] MoodArr;    // country * Axes
    internal readonly double[] FormedArr;  // (country * Causes + cause) * Axes + axis
    internal readonly double[][] VotersArr; // per country: bloc * Axes, the mean views of each bloc's voters at the start

    internal GenerationTable(SocietyTable society, PoliticsTable politics, int countries)
    {
        TimesArr = new double[countries * Times];
        MoodArr = new double[countries * Axes];
        FormedArr = new double[countries * Causes * Axes];
        VotersArr = new double[countries][];
        for (int c = 0; c < countries; c++)
        {
            int blocs = society.BlocCount(c);
            VotersArr[c] = new double[blocs * Axes];
            for (int b = 0; b < blocs; b++) society.VotersOf(c, b).CopyTo(VotersArr[c], b * Axes);
        }
    }

    /// <summary>How much a cause moved the views of the newest adults on an axis (0 economy, 1 values, 2 authority), against their parents'.</summary>
    public double Formed(int country, Formation cause, int axis) => FormedArr[(country * Causes + (int)cause) * Axes + axis];

    /// <summary>How marked the last years were by war, 0..1.</summary>
    public double War(int country) => TimesArr[country * Times];

    public double Hardship(int country) => TimesArr[country * Times + 1];

    public double Prosperity(int country) => TimesArr[country * Times + 2];

    internal void HashInto(ref StateHasher h)
    {
        foreach (double v in TimesArr) h.Add(v);
        foreach (double v in MoodArr) h.Add(v);
        foreach (double v in FormedArr) h.Add(v);
        foreach (var a in VotersArr)
            foreach (double v in a) h.Add(v);
    }
}
