using System.Text.Json;
using System.Text.Json.Serialization;
using PaxMind.Core.Ai;
using PaxMind.Core.Commands;

namespace PaxMind.Core.Replay;

/// <summary>
/// Everything that entered a game from outside the simulation, in order: the seed, which brain
/// ran each country and when that changed, and every command the player (or a debug option)
/// submitted. The simulation is deterministic, so this is enough to play the game again in the
/// headless runner, tick for tick (bug reports, §10.6).
/// </summary>
public sealed class GameRecord
{
    public int Version { get; set; } = 1;
    public ulong Seed { get; set; }
    /// <summary>The player's country tag when the record was saved ("" if none).</summary>
    public string Player { get; set; } = "";
    /// <summary>World.Day and state hash (hex) when the record was saved, to check a replay.</summary>
    public int EndDay { get; set; }
    public string EndHash { get; set; } = "";
    /// <summary>What the player said went wrong.</summary>
    public string Note { get; set; } = "";
    public List<RecordStep> Steps { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    /// <summary>The same from outside while the game runs: nobody adds a step meanwhile.</summary>
    internal string Json()
    {
        lock (this) return ToJson();
    }

    public static GameRecord FromJson(string json) => JsonSerializer.Deserialize<GameRecord>(json, Options)
        ?? throw new InvalidDataException("empty game record");

    /// <summary>A command as its type name and its fields.</summary>
    public static (string Type, string Json) Encode(Command command)
        => (command.GetType().Name, JsonSerializer.Serialize(command, command.GetType(), Options));

    public static Command Decode(string type, string json)
    {
        var t = typeof(Command).Assembly.GetTypes().FirstOrDefault(x => x.Name == type && typeof(Command).IsAssignableFrom(x) && !x.IsAbstract)
            ?? throw new InvalidDataException($"game record: no command '{type}'");
        // a record's own constructor: the one whose parameters are its properties, type for type
        // (SetPolicy has a second one for switches, which the serializer cannot choose between)
        var ctor = t.GetConstructors()
            .Where(c => c.GetParameters().All(p => t.GetProperty(p.Name!) is { } prop && prop.PropertyType == p.ParameterType))
            .OrderByDescending(c => c.GetParameters().Length).First();
        using var doc = JsonDocument.Parse(json);
        var args = ctor.GetParameters().Select(p => doc.RootElement.TryGetProperty(p.Name!, out var v)
            ? v.Deserialize(p.ParameterType, Options)
            : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        return (Command)ctor.Invoke(args);
    }

    public static ICountryBrain? NewBrain(string type) => type switch
    {
        "" => null,
        nameof(LeaderBrain) => new LeaderBrain(),
        nameof(PowerBrain) => new PowerBrain(),
        nameof(ChaosBrain) => new ChaosBrain(),
        nameof(Diagnostics.FuzzPlayer) => new Diagnostics.FuzzPlayer(),
        _ => (ICountryBrain)Activator.CreateInstance(typeof(Command).Assembly.GetTypes().First(x => x.Name == type))!,
    };
}

/// <summary>
/// One step from outside, on the day it came: a brain set for a country (Type is the brain's
/// class, "" for the player) or a command submitted by a country (Type is the command's class).
/// </summary>
public sealed record RecordStep(int Day, RecordKind Kind, int Country, string Type, string Json = "");

public enum RecordKind { Brain, Command }

/// <summary>Plays a record again on a fresh simulation built from the same data.</summary>
public static class Replayer
{
    /// <summary>
    /// Applies the record's steps day by day up to its end day and returns the state hash there;
    /// <paramref name="onDay"/> runs after every tick (checks, traces).
    /// </summary>
    public static ulong Run(Simulation sim, GameRecord record, Action<Simulation>? onDay = null)
    {
        int next = 0;
        var steps = record.Steps;
        while (true)
        {
            while (next < steps.Count && steps[next].Day <= sim.World.Day)
            {
                var s = steps[next++];
                if (s.Kind == RecordKind.Brain) sim.SetBrain(s.Country, GameRecord.NewBrain(s.Type));
                else sim.Commands.Submit(s.Country, GameRecord.Decode(s.Type, s.Json));
            }
            if (sim.World.Day >= record.EndDay) break;
            sim.Tick();
            onDay?.Invoke(sim);
        }
        return sim.World.ComputeHash();
    }
}
