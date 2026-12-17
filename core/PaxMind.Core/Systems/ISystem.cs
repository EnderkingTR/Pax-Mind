namespace PaxMind.Core.Systems;

/// <summary>
/// One mechanic of the simulation (opinion, economy, demography...). A new mechanic is a new
/// system added to the pipeline; existing systems are not rewritten.
///
/// A system runs for one country at a time and may change only that country's data, so the
/// pipeline can run countries in parallel. It may read anything.
/// </summary>
public interface ISystem
{
    /// <summary>Stable name. It also salts the stagger, so changing it moves the system's days.</summary>
    string Name { get; }

    Schedule Schedule { get; }

    void Update(WorldState world, in SystemContext ctx, int country);
}

public readonly record struct SystemContext(int Day, ulong Seed, ulong Salt)
{
    /// <summary>A random stream private to this system, country and day.</summary>
    public Rng Random(int country, ulong purpose = 0) => Rng.For(Seed, Day, country, Rng.Mix(Salt, purpose));
}

/// <summary>
/// How often something runs. With stagger, every country gets its own day in the cycle, so a
/// monthly system does a thirtieth of the countries each day instead of all of them on one day
/// (no stutter on the first of the month).
/// </summary>
public readonly record struct Schedule(int PeriodDays, bool Staggered = true)
{
    public static readonly Schedule Daily = new(1);
    public static readonly Schedule Weekly = new(7);
    public static readonly Schedule Monthly = new(30);
    public static readonly Schedule Yearly = new(365);

    public bool IsDue(int day, int country, ulong salt)
    {
        if (PeriodDays <= 1) return true;
        if (!Staggered) return day % PeriodDays == 0;
        // spread countries over the cycle: a large prime step keeps neighbouring indices apart
        long slot = ((long)country * 7919 + (long)(salt % (ulong)PeriodDays)) % PeriodDays;
        return day % PeriodDays == slot;
    }
}
