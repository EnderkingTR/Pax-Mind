using PaxMind.Core.Commands;
using PaxMind.Core.Systems;

namespace PaxMind.Core.Ai;

/// <summary>
/// The decision maker of one AI country. It only reads the world and writes commands, exactly
/// like the player; the commands are checked by the same rules. Brains of different countries
/// think in parallel, so a brain must not change the world or any shared state.
/// </summary>
public interface ICountryBrain
{
    /// <summary>How often the brain thinks. Staggered, so countries think on different days.</summary>
    Schedule Schedule { get; }

    void Think(WorldState world, in BrainContext ctx, CommandBuffer output);
}

public readonly record struct BrainContext(int Country, int Day, ulong Seed)
{
    public Rng Random(ulong purpose = 0) => Rng.For(Seed, Day, Country, Rng.Mix(0xB4A1, purpose));
}

/// <summary>Commands one brain produced in one tick. They reach the queue in country order.</summary>
public sealed class CommandBuffer
{
    internal readonly List<Command> Items = [];

    public void Add(Command command)
    {
        ArgumentNullException.ThrowIfNull(command);
        Items.Add(command);
    }

    public int Count => Items.Count;
}
