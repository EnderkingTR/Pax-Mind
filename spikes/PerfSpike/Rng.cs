namespace PaxMind.PerfSpike;

/// <summary>
/// Deterministic SplitMix64 generator. Never shared between threads: every use derives
/// its own stream from (seed, day, owner, purpose), so results do not depend on thread timing.
/// </summary>
public struct Rng
{
    private ulong _state;

    public Rng(ulong seed) => _state = seed;

    public ulong NextU64()
    {
        ulong z = _state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Uniform float in [0, 1).</summary>
    public float NextFloat() => (NextU64() >> 40) * (1f / (1 << 24));

    public int Next(int maxExclusive) => (int)((NextU64() >> 33) % (ulong)maxExclusive);

    public float Range(float min, float max) => min + (max - min) * NextFloat();

    /// <summary>Hashes up to four values into one seed.</summary>
    public static ulong Mix(ulong a, ulong b, ulong c = 0, ulong d = 0)
    {
        var r = new Rng(a ^ 0x5851F42D4C957F2DUL);
        ulong h = r.NextU64() ^ b;
        r = new Rng(h);
        h = r.NextU64() ^ c;
        r = new Rng(h);
        h = r.NextU64() ^ d;
        r = new Rng(h);
        return r.NextU64();
    }
}
