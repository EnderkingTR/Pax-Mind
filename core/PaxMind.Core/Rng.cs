namespace PaxMind.Core;

/// <summary>
/// Deterministic SplitMix64 generator. A stream is never shared between threads or between
/// countries: every user derives its own stream from (seed, day, owner, purpose) with
/// <see cref="Mix"/>, so results never depend on thread timing or on what else ran that day.
/// </summary>
public struct Rng
{
    private ulong _state;

    public Rng(ulong seed) => _state = seed;

    /// <summary>A stream for one purpose of one owner on one day.</summary>
    public static Rng For(ulong seed, int day, int owner, ulong purpose)
        => new(Mix(seed, (ulong)day, (ulong)(uint)owner, purpose));

    public ulong NextU64()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform float in [0, 1).</summary>
    public float NextFloat() => (NextU64() >> 40) * (1f / (1 << 24));

    /// <summary>Uniform int in [0, maxExclusive).</summary>
    public int Next(int maxExclusive)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxExclusive);
        return (int)((NextU64() >> 33) % (ulong)maxExclusive);
    }

    public bool Chance(float probability) => NextFloat() < probability;

    /// <summary>Hashes up to four values into one seed.</summary>
    public static ulong Mix(ulong a, ulong b, ulong c = 0, ulong d = 0)
    {
        ulong h = Finalize(a ^ 0x5851F42D4C957F2DUL);
        h = Finalize(h ^ b);
        h = Finalize(h ^ c);
        return Finalize(h ^ d);
    }

    private static ulong Finalize(ulong z)
    {
        z += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Stable hash of a name (FNV-1a), for deriving per-system salts.</summary>
    public static ulong HashName(string name)
    {
        ulong h = 0xCBF29CE484222325UL;
        foreach (char ch in name)
        {
            h ^= ch;
            h *= 0x100000001B3UL;
        }
        return h;
    }
}
