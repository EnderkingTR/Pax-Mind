namespace PaxMind.Core.People;

/// <summary>
/// One number every cell carries (TASARIM.md §6.2). The three ideology axes run -1..1,
/// trust and activism 0..1.
/// </summary>
public enum Opinion
{
    /// <summary>-1 statist, +1 market.</summary>
    Economy,
    /// <summary>-1 religious-traditional, +1 secular-liberal.</summary>
    Values,
    /// <summary>-1 order-authoritarian, +1 libertarian.</summary>
    Authority,
    /// <summary>Trust in the government (the institutions in power, not the leader), 0..1.</summary>
    Trust,
    /// <summary>Tendency to vote, protest and organise, 0..1.</summary>
    Activism,
}

/// <summary>Where a cell gets its news (§6.2, §7.1). Each cell's weights add up to 1.</summary>
public enum MediaChannel { Tv, Social, Print, WordOfMouth }

/// <summary>
/// A subject people care about. Every country has the same eight common issues and may add
/// its own (e.g. Nile water for Egypt). Each cell's issue weights add up to 1.
/// </summary>
public sealed record Issue(string Key, string Name, string NameTr);

/// <summary>Starting opinions of every cell of one country, in cell order.</summary>
/// <param name="RegionDefault">Region whose default the values come from, or null when the country has its own.</param>
/// <param name="Values">Per cell: <see cref="Opinion"/> values in enum order.</param>
/// <param name="Media">Per cell: <see cref="MediaChannel"/> weights in enum order.</param>
/// <param name="Demands">Per cell: weights of <see cref="Issues"/> in order.</param>
public sealed record CountryOpinion(
    string Source,
    string? RegionDefault,
    IReadOnlyList<Issue> Issues,
    IReadOnlyList<double> Values,
    IReadOnlyList<double> Media,
    IReadOnlyList<double> Demands)
{
    public const int ValueCount = 5;
    public const int ChannelCount = 4;
}
