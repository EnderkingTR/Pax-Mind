namespace PaxMind.Core.Commands;

/// <summary>
/// Every action of the player or an AI enters the simulation as a command. A command is
/// checked when it is applied, against the same rules for everyone (AI gets no exceptions).
/// Commands are applied one at a time at the start of a tick, in a fixed order
/// (issuer, then submission order), so the result never depends on thread timing.
/// </summary>
public abstract record Command
{
    /// <summary>Checks the rules and, if allowed, changes the world.</summary>
    internal abstract CommandResult Apply(WorldState world, in CommandContext ctx);
}

public readonly record struct CommandContext(int Issuer, int Day, ulong Seed, long Sequence)
{
    /// <summary>A random stream private to this command.</summary>
    public Rng Random(ulong purpose = 0) => Rng.For(Seed, Day, Issuer, Rng.Mix((ulong)Sequence, purpose));
}

public readonly record struct CommandResult(bool Accepted, string? Reason)
{
    public static readonly CommandResult Ok = new(true, null);
    public static CommandResult Rejected(string reason) => new(false, reason);
}

/// <summary>What happened to a command, for the journal (debugging, replays, UI messages).</summary>
public readonly record struct CommandRecord(int Day, int Issuer, long Sequence, Command Command, CommandResult Result);
