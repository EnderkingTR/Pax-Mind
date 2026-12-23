using PaxMind.Core.People;

namespace PaxMind.Core.Systems;

/// <summary>Once a year people grow older, the newest adults join them, and the blocs follow their voters (§6.19).</summary>
public sealed class GenerationSystem : ISystem
{
    public string Name => "generations";

    public Schedule Schedule => Schedule.Yearly;

    public void Update(WorldState world, in SystemContext ctx, int country)
    {
        if (!world.Society.Has(country) || !world.Politics.Has(country)) return;
        Generations.Remember(world, ctx, country);
        Generations.Age(world, country);
        Generations.MoveBlocs(world, country);
        world.Defer(country, w => w.Diplomacy.NewEyes(country, Generations.ForeignRate));
    }
}

/// <summary>
/// The generation model (§6.19). A share of every age band moves up a band each year and takes its
/// views, its trust and its news habits along; people do not change their minds because they grow
/// old. The youngest band is filled by new adults, who start from their parents' views and are
/// moved by the years they grew up in. The number of people in each band stays what it is; only
/// their education changes, as the new adults stay longer in school than their parents did.
/// </summary>
public static class Generations
{
    /// <summary>Share of a band that is replaced in a year: one over the years it spans (65 and over: about eighteen).</summary>
    private static readonly double[] Turnover = [1 / 12.0, 1 / 15.0, 1 / 20.0, 1 / 18.0];

    /// <summary>How fast the years fade from what forms the young: about eight years, a childhood.</summary>
    private const double TimesRate = 1 / 8.0;

    // what each cause does, per axis (economy, values, authority)
    private const double YouthWeight = 0.5, TraditionWeight = 0.3, RulerWeight = 0.5, SchoolWeight = 0.25;
    private static readonly double[] WarEffect = [0, -0.10, -0.25], HardshipEffect = [-0.25, 0, -0.05], ProsperityEffect = [0.05, 0.12, 0.15];

    private const double MoodKeep = 0.9, MoodStep = 0.04, MoodShared = 0.5;

    /// <summary>Share of the new adults that goes one level further in school than the last did.</summary>
    private const double MoreSchool = 0.01, MostHigh = 0.6;

    private const double BlocFollow = 0.8, BlocRate = 0.15, ShiftKeep = 0.93, LostShift = 0.35, WonKeep = 0.5;

    /// <summary>How fast a people's view of the world is replaced by what today's relations teach.</summary>
    public const double ForeignRate = 0.03;

    private const int VC = CountryOpinion.ValueCount, AX = GenerationTable.Axes;

    /// <summary>Folds this year into what the young remember, and lets the mood of the time drift.</summary>
    internal static void Remember(WorldState world, in SystemContext ctx, int country)
    {
        var gen = world.Generations;
        double war = Math.Max(world.Wars.AtWar(country) ? 1 : world.Crises.Involving(country).Any() ? 0.3 : 0,
            Math.Clamp(2 * world.Wars.Exhaustion(country), 0, 1));
        double hardship = 0, prosperity = 0;
        if (world.Economy.Has(country))
        {
            var e = world.Economy.Of(country);
            var s = world.Economy.Start(country);
            hardship = Math.Clamp(Math.Max(0, (e.Unemployment - s.Unemployment) / 8) + Math.Max(0, (0.5 - e.Growth) / 4)
                + Math.Max(0, (e.Inflation - s.Inflation - 5) / 30) + (e.Closed > 0 ? 0.5 : 0), 0, 1);
            prosperity = Math.Clamp((e.Growth - 1.5) / 4, 0, 1) * (1 - hardship);
        }
        int t = country * GenerationTable.Times;
        gen.TimesArr[t] += TimesRate * (war - gen.TimesArr[t]);
        gen.TimesArr[t + 1] += TimesRate * (hardship - gen.TimesArr[t + 1]);
        gen.TimesArr[t + 2] += TimesRate * (prosperity - gen.TimesArr[t + 2]);

        var own = ctx.Random(country, Rng.HashName("mood"));
        var shared = Rng.For(ctx.Seed, ctx.Day / 365, 0, Rng.HashName("mood of the world"));
        for (int a = 0; a < AX; a++)
        {
            double step = MoodShared * Bell(ref shared) + Math.Sqrt(1 - MoodShared * MoodShared) * Bell(ref own);
            gen.MoodArr[country * AX + a] = MoodKeep * gen.MoodArr[country * AX + a] + MoodStep * step;
        }
    }

    /// <summary>A number around 0 with a spread of 1.</summary>
    private static double Bell(ref Rng rng) => 2 * (rng.NextFloat() + rng.NextFloat() + rng.NextFloat() - 1.5);

    /// <summary>One year older.</summary>
    internal static void Age(WorldState world, int country)
    {
        var soc = world.Society;
        var gen = world.Generations;
        var start = soc.Definition.For(country)!;
        int o = soc.Offset[country];
        int cells = soc.CellCount[country];
        var leader = world.Politics.LeaderOf(country)!.Ideology;
        double press = world.Politics.Settings(country).Press;
        Span<double> byAge = stackalloc double[Cells.AgeBands];
        soc.MeanApprovalBy(country, SocietyAxis.Age, byAge);
        double liked = byAge[0] - 0.5;

        int f = country * GenerationTable.Causes * AX;
        Array.Clear(gen.FormedArr, f, GenerationTable.Causes * AX);
        double newcomers = 0;
        int edus = Cells.EducationLevels;
        Span<double> share = stackalloc double[Cells.AgeBands * edus];
        Span<double> band = stackalloc double[Cells.AgeBands];
        Span<double> young = stackalloc double[VC];
        Span<double> causes = stackalloc double[GenerationTable.Causes];

        for (int g = 0; g < soc.IdentityCountArr[country]; g++)
            for (int st = 0; st < Cells.Settlements; st++)
            {
                // the bands keep their people; what flows between them is who those people are
                band.Clear();
                for (int b = 0; b < Cells.AgeBands; b++)
                {
                    for (int e = 0; e < edus; e++) band[b] += soc.CellPeople[o + Cells.Index((AgeBand)b, (Education)e, (Settlement)st, g)];
                    for (int e = 0; e < edus; e++)
                        share[b * edus + e] = band[b] > 0 ? soc.CellPeople[o + Cells.Index((AgeBand)b, (Education)e, (Settlement)st, g)] / band[b] : 0;
                }

                for (int e = 0; e < edus; e++)
                {
                    // from the oldest band down, so each takes over the one below as it was
                    for (int b = Cells.AgeBands - 1; b >= 0; b--)
                    {
                        int cell = Cells.Index((AgeBand)b, (Education)e, (Settlement)st, g);
                        double r = Turnover[b];
                        double stay = (1 - r) * share[b * edus + e];
                        double come = r * (b > 0 ? share[(b - 1) * edus + e] : Schooled(share, e));
                        if (stay + come <= 0) continue;
                        double w = come / (stay + come);
                        int v = (o + cell) * VC, m = (o + cell) * CountryOpinion.ChannelCount;
                        if (b > 0)
                        {
                            int below = o + Cells.Index((AgeBand)(b - 1), (Education)e, (Settlement)st, g);
                            for (int a = 0; a < AX; a++) soc.ValueArr[v + a] += w * (soc.ValueArr[below * VC + a] - soc.ValueArr[v + a]);
                            int tr = (int)Opinion.Trust;
                            soc.ValueArr[v + tr] += w * (soc.ValueArr[below * VC + tr] - soc.ValueArr[v + tr]);
                            soc.BaseTrustArr[o + cell] += w * (soc.BaseTrustArr[below] - soc.BaseTrustArr[o + cell]);
                            for (int k = 0; k < CountryOpinion.ChannelCount; k++)
                                soc.MediaArr[m + k] += w * (soc.MediaArr[below * CountryOpinion.ChannelCount + k] - soc.MediaArr[m + k]);
                        }
                        else
                        {
                            NewAdults(e, st, g, young, causes);
                            for (int a = 0; a < AX; a++) soc.ValueArr[v + a] += w * (young[a] - soc.ValueArr[v + a]);
                            soc.BaseTrustArr[o + cell] += w * (young[(int)Opinion.Trust] - soc.BaseTrustArr[o + cell]);
                            for (int k = 0; k < CountryOpinion.ChannelCount; k++)
                                soc.MediaArr[m + k] += w * (start.Opinion.Media[cell * CountryOpinion.ChannelCount + k] - soc.MediaArr[m + k]);
                        }
                        soc.CellPeople[o + cell] = band[b] * (stay + come);
                    }
                }
            }
        if (newcomers > 0)
            for (int i = 0; i < GenerationTable.Causes * AX; i++) gen.FormedArr[f + i] /= newcomers;
        return;

        // the views of those who turn 18 in one kind of home
        void NewAdults(int e, int st, int g, Span<double> into, Span<double> by)
        {
            int own = Cells.Index(AgeBand.From18To29, (Education)e, (Settlement)st, g);
            int p1 = Cells.Index(AgeBand.From30To44, (Education)e, (Settlement)st, g), p2 = Cells.Index(AgeBand.From45To64, (Education)e, (Settlement)st, g);
            double weight = soc.CellPeople[o + own];
            newcomers += weight;
            for (int a = 0; a < AX; a++)
            {
                double parent = (soc.ValueArr[(o + p1) * VC + a] + soc.ValueArr[(o + p2) * VC + a]) / 2;
                double then = start.Opinion.Values[own * VC + a], parentThen = (start.Opinion.Values[p1 * VC + a] + start.Opinion.Values[p2 * VC + a]) / 2;
                by[(int)Formation.Youth] = YouthWeight * (then - parentThen);
                by[(int)Formation.Tradition] = TraditionWeight * (then - parent);
                by[(int)Formation.War] = WarEffect[a] * gen.War(country);
                by[(int)Formation.Hardship] = HardshipEffect[a] * gen.Hardship(country);
                by[(int)Formation.Prosperity] = ProsperityEffect[a] * gen.Prosperity(country);
                by[(int)Formation.Ruler] = RulerWeight * liked * (leader[a] - parent);
                by[(int)Formation.Schooling] = SchoolWeight * (1 - press) * (leader[a] - parent);
                by[(int)Formation.Mood] = gen.MoodArr[country * AX + a];
                double sum = parent;
                for (int k = 0; k < GenerationTable.Causes; k++)
                {
                    sum += by[k];
                    gen.FormedArr[f + k * AX + a] += weight * by[k];
                }
                into[a] = Math.Clamp(sum, -1, 1);
            }
            int t = (int)Opinion.Trust;
            into[t] = 0.5 * (soc.BaseTrustArr[o + p1] + soc.BaseTrustArr[o + p2]) / 2 + 0.2 * start.Opinion.Values[own * VC + t] + 0.3 * soc.ValueArr[(o + own) * VC + t];
        }

        // the schooling of the new adults: that of the youngest band, a little further
        static double Schooled(ReadOnlySpan<double> share, int e)
        {
            double low = share[0], mid = share[1], high = share[2];
            double up1 = MoreSchool * 12 * low, up2 = high < MostHigh ? MoreSchool * 12 * mid * (1 - high / MostHigh) : 0;
            return e switch { 0 => low - up1, 1 => mid + up1 - up2, _ => high + up2 };
        }
    }

    /// <summary>
    /// The blocs follow their voters (§6.19): when those who vote for a bloc come to think otherwise than
    /// in 2027, so does the bloc. A lost election also moves it towards everyone, and that wears off.
    /// </summary>
    internal static void MoveBlocs(WorldState world, int country)
    {
        var pol = world.Politics;
        var blocs = pol.Definition.For(country)!.Blocs;
        for (int b = 0; b < world.Society.BlocCount(country); b++)
        {
            var voters = world.Society.VotersOf(country, b);
            var view = pol.BlocViewArr[country][b].ToArray();
            var shift = pol.BlocShiftArr[country][b];
            for (int a = 0; a < AX; a++)
            {
                double target = blocs[b].Ideology[a] + BlocFollow * (voters[a] - world.Generations.VotersArr[country][b * AX + a]) + shift[a];
                view[a] = Math.Clamp(view[a] + BlocRate * (target - view[a]), -1, 1);
                shift[a] *= ShiftKeep;
            }
            pol.BlocViewArr[country][b] = view; // a new array: a leader may still hold the old one
        }
    }

    /// <summary>
    /// What an election teaches (§6.19): the losers come closer to the people they want votes from, the
    /// winner turns back to its own.
    /// </summary>
    internal static void Learn(WorldState world, int country, int winner)
    {
        var pol = world.Politics;
        var soc = world.Society;
        var blocs = pol.Definition.For(country)!.Blocs;
        Span<double> sum = stackalloc double[AX];
        for (int b = 0; b < soc.BlocCount(country); b++)
        {
            var shift = pol.BlocShiftArr[country][b];
            if (b == winner)
            {
                for (int a = 0; a < AX; a++) shift[a] *= WonKeep;
                continue;
            }
            // a bloc of certain groups looks to those groups only
            sum.Clear();
            double people = 0;
            for (int i = 0; i < soc.CellCount[country]; i++)
            {
                if (blocs[b].AppealMask != 0 && (blocs[b].AppealMask >> Cells.Identity(i) & 1) == 0) continue;
                double n = soc.CellPeople[soc.Offset[country] + i];
                people += n;
                for (int a = 0; a < AX; a++) sum[a] += n * soc.ValueArr[(soc.Offset[country] + i) * VC + a];
            }
            if (people <= 0) continue;
            for (int a = 0; a < AX; a++) shift[a] += LostShift * (sum[a] / people - pol.BlocViews(country, b)[a]);
        }
    }
}
