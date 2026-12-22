using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Replay;
using PaxMind.Core.Saves;

namespace PaxMind.Core.Tests;

public class SaveTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static readonly SaveHeader Header = new(0, 0, "", 0, "", "SRB", "deneme", false, "2026-12-22T10:00:00");

    /// <summary>A game at war with everything in it, some days in.</summary>
    private static Simulation Played(int days)
    {
        var sim = new Simulation(TestMap.NewWorld(5), 5);
        sim.StartRecording();
        foreach (var c in sim.World.Map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == Map.CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
        }
        sim.SetBrain(C("SRB"), null);
        sim.Commands.Submit(C("SRB"), new ProposeWar("KOS", DemandKind.Recognise, "kosovo", Operation: true));
        for (int d = 0; d < days; d++) sim.Tick();
        return sim;
    }

    private static MemoryStream Save(Simulation sim, byte[]? view = null)
    {
        var file = new MemoryStream();
        SaveGame.Write(file, sim, Header, view);
        file.Position = 0;
        return file;
    }

    private static Simulation Open(Stream file, out byte[] view)
    {
        var sim = new Simulation(TestMap.NewWorld(5), 5);
        view = SaveGame.Read(file, sim);
        return sim;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(45)]
    [InlineData(400)]
    public void An_opened_save_goes_on_exactly_like_the_game_it_was_made_of(int day)
    {
        var sim = Played(day);
        sim.Commands.Submit(C("SRB"), new SetPolicy(sim.World.Politics.Definition.Policies[0].Key, true)); // still waiting for the tick
        var again = Open(Save(sim, [1, 2, 3]), out var view);
        Assert.Equal([1, 2, 3], view);
        Assert.Equal(sim.World.ComputeHash(), again.World.ComputeHash());
        for (int d = 0; d < 200; d++)
        {
            sim.Tick();
            again.Tick();
            Assert.True(sim.World.ComputeHash() == again.World.ComputeHash(), $"apart after {d + 1} days");
        }
    }

    [Fact]
    public void The_record_of_an_opened_game_still_replays_from_the_first_day()
    {
        var again = Open(Save(Played(30)), out _);
        for (int d = 0; d < 10; d++) again.Tick();
        again.Commands.Submit(C("SRB"), new SetPolicy(again.World.Politics.Definition.Policies[1].Key, true));
        for (int d = 0; d < 10; d++) again.Tick();
        var record = again.Record!;
        record.EndDay = again.World.Day;
        var replay = new Simulation(TestMap.NewWorld(5), 5);
        Assert.Equal(again.World.ComputeHash(), Replayer.Run(replay, record));
    }

    [Fact]
    public void The_header_can_be_read_alone()
    {
        var sim = Played(40);
        var header = SaveGame.Peek(Save(sim))!;
        Assert.Equal(("deneme", "SRB", 40, 5UL), (header.Name, header.Player, header.Day, header.Seed));
        Assert.Equal(sim.World.Today.ToString("yyyy-MM-dd"), header.Date);
        Assert.Null(SaveGame.Peek(new MemoryStream([1, 2, 3, 4, 5, 6, 7, 8, 9, 10])));
        Assert.Null(SaveGame.Peek(new MemoryStream()));
    }

    [Fact]
    public void A_damaged_or_foreign_save_is_refused()
    {
        byte[] good = Save(Played(5)).ToArray();
        Assert.Throws<SaveException>(() => Open(new MemoryStream(good[..(good.Length / 2)]), out _));
        byte[] bad = [.. good];
        for (int i = bad.Length / 2; i < bad.Length / 2 + 40; i++) bad[i] ^= 0x5A;
        Assert.Throws<SaveException>(() => Open(new MemoryStream(bad), out _));
        var other = new Simulation(TestMap.NewWorld(6), 6);
        Assert.Throws<SaveException>(() => SaveGame.Read(new MemoryStream(good), other));
    }
}
