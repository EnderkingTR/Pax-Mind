using System.IO.Compression;
using System.Text;
using System.Text.Json;
using PaxMind.Core.Commands;
using PaxMind.Core.Replay;

namespace PaxMind.Core.Saves;

/// <summary>What a list of saves shows without opening the game inside.</summary>
/// <param name="Seed">The world is built from it before the state is laid over it.</param>
/// <param name="Data">Fingerprint of the map, countries, policies and other keys the state counts by.</param>
/// <param name="SavedAt">Local time, ISO 8601; the view fills it in.</param>
public sealed record SaveHeader(int Version, ulong Seed, string Data, int Day, string Date, string Player, string Name, bool Auto, string SavedAt,
    string Leader = "", double Approval = 0);

/// <summary>
/// Saved games (TASARIM.md §10.7). A save is the state itself, not the way to it, so opening one takes
/// the same time after ten years as after ten days. It also keeps the game record, so a bug
/// report from a reopened game still replays from the first day. The state hash is checked on
/// opening: a save either comes back exactly as it was, or not at all.
/// </summary>
public static class SaveGame
{
    public const int Version = 2;
    private static readonly byte[] Magic = "PAXMIND1"u8.ToArray();

    /// <summary>The keys everything in the state is counted by. If they differ, numbers would mean other things.</summary>
    public static string Fingerprint(WorldState world)
    {
        var sb = new StringBuilder();
        foreach (var c in world.Map.Countries) sb.Append(c.Tag).Append(' ');
        foreach (var p in world.Map.Provinces) sb.Append(p.Id).Append(p.Name).Append(' ');
        foreach (var p in world.Politics.Definition.Policies) sb.Append(p.Key).Append(p.Levels.Count).Append(' ');
        for (int c = 0; c < world.Map.CountryCount; c++)
            if (world.Politics.Definition.For(c) is { } politics)
                foreach (var b in politics.Blocs) sb.Append(b.Key).Append(' ');
        foreach (var c in world.Crises.Definition.Claims) sb.Append(c.Key).Append(' ');
        if (world.Buildings is { } buildings) foreach (var t in buildings.Definition.Types) sb.Append(t.Key).Append(' ');
        return Rng.HashName(sb.ToString()).ToString("X16");
    }

    /// <summary>
    /// Writes the game. Call it between ticks; <paramref name="view"/> is whatever the interface wants back.
    /// </summary>
    public static void Write(Stream to, Simulation sim, SaveHeader header, byte[]? view = null)
    {
        header = header with { Version = Version, Seed = sim.Seed, Data = Fingerprint(sim.World), Day = sim.World.Day, Date = sim.World.Today.ToString("yyyy-MM-dd") };
        using (var plain = new BinaryWriter(to, Encoding.UTF8, leaveOpen: true))
        {
            plain.Write(Magic);
            plain.Write(JsonSerializer.Serialize(header));
        }
        using var packed = new GZipStream(to, CompressionLevel.Fastest, leaveOpen: true);
        using var w = new BinaryWriter(new BufferedStream(packed, 1 << 16), Encoding.UTF8);
        w.Write(sim.World.ComputeHash());
        w.Write(view?.Length ?? 0);
        if (view is not null) w.Write(view);
        w.Write(sim.Record is null ? "" : sim.Record.Json());
        foreach (string brain in sim.BrainNames()) w.Write(brain);
        var (next, waiting) = sim.Commands.Waiting();
        w.Write(next);
        w.Write(waiting.Count);
        foreach (var e in waiting)
        {
            var (type, json) = GameRecord.Encode(e.Command);
            w.Write(e.Issuer);
            w.Write(e.Sequence);
            w.Write(type);
            w.Write(json);
        }
        sim.World.Write(new StateWriter(w));
    }

    /// <summary>Reads only the header, or null if the file is no save.</summary>
    public static SaveHeader? Peek(Stream from)
    {
        try
        {
            using var r = new BinaryReader(from, Encoding.UTF8, leaveOpen: true);
            return r.ReadBytes(Magic.Length).AsSpan().SequenceEqual(Magic) ? JsonSerializer.Deserialize<SaveHeader>(r.ReadString()) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or FormatException or ArgumentException) { return null; }
    }

    /// <summary>
    /// Opens a save on a simulation just built from the header's seed (see <see cref="Peek"/>) and
    /// the same data. Returns what the interface kept. Throws <see cref="SaveException"/>, after
    /// which the simulation must be thrown away.
    /// </summary>
    public static byte[] Read(Stream from, Simulation sim)
    {
        var header = Peek(from) ?? throw new SaveException("not a save");
        if (header.Version != Version) throw new SaveException($"save version {header.Version}, the game reads {Version}");
        if (header.Data != Fingerprint(sim.World)) throw new SaveException("the save was made with other data files");
        if (header.Seed != sim.Seed) throw new SaveException("the world was built from another seed");
        try
        {
            using var unpacked = new MemoryStream();
            using (var gzip = new GZipStream(from, CompressionMode.Decompress, leaveOpen: true)) gzip.CopyTo(unpacked);
            unpacked.Position = 0;
            using var r = new BinaryReader(unpacked, Encoding.UTF8);
            ulong hash = r.ReadUInt64();
            byte[] view = r.ReadBytes(r.ReadInt32());
            string record = r.ReadString();
            for (int c = 0; c < sim.World.Map.CountryCount; c++) sim.PutBrain(c, GameRecord.NewBrain(r.ReadString()));
            long next = r.ReadInt64();
            var waiting = new List<CommandQueue.Entry>();
            for (int n = r.ReadInt32(); n > 0; n--)
            {
                int issuer = r.ReadInt32();
                long sequence = r.ReadInt64();
                string type = r.ReadString();
                waiting.Add(new CommandQueue.Entry(issuer, sequence, GameRecord.Decode(type, r.ReadString())));
            }
            sim.Commands.Restore(next, waiting);
            sim.World.Read(new StateReader(r));
            if (sim.World.ComputeHash() != hash) throw new SaveException("the state does not match its hash");
            if (record.Length > 0) sim.StartRecording(GameRecord.FromJson(record));
            return view;
        }
        catch (Exception e) when (e is not SaveException) { throw new SaveException("damaged save: " + e.Message, e); }
    }
}
