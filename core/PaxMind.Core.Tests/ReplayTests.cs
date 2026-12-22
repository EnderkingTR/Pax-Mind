using PaxMind.Core.Ai;
using PaxMind.Core.Commands;
using PaxMind.Core.Conflict;
using PaxMind.Core.Replay;

namespace PaxMind.Core.Tests;

public class ReplayTests
{
    private static int C(string tag) => TestMap.Get().CountryIndex(tag);

    private static Simulation NewSim(bool record, bool journal = false)
    {
        var sim = new Simulation(TestMap.NewWorld(), 1, new SimulationOptions { KeepJournal = journal });
        if (record) sim.StartRecording();
        foreach (var c in sim.World.Map.Countries)
        {
            if (c.Playable) sim.SetBrain(c.Index, new LeaderBrain());
            if (c.Kind == Map.CountryKind.Power) sim.SetBrain(c.Index, new PowerBrain());
        }
        return sim;
    }

    [Fact]
    public void A_recorded_game_plays_again_to_the_same_state_after_a_trip_through_json()
    {
        var sim = NewSim(record: true);
        for (int d = 0; d < 20; d++) sim.Tick();
        int srb = C("SRB");
        sim.SetBrain(srb, null); // the player takes Serbia
        sim.Commands.Submit(srb, new ProposeWar("KOS", DemandKind.Recognise, "kosovo", Operation: true));
        for (int d = 0; d < 15; d++) sim.Tick();
        var unit = sim.World.Army!.Of(srb).First();
        sim.Commands.Submit(srb, new MoveUnit(unit.Id, sim.World.Crises.Definition.Capital(srb)));
        sim.Commands.Submit(srb, new ProposePeace(sim.World.Wars.All.First().Id, []));
        for (int d = 0; d < 30; d++) sim.Tick();
        var rec = sim.Record!;
        rec.EndDay = sim.World.Day;
        rec.EndHash = sim.World.ComputeHash().ToString("X16");

        var again = GameRecord.FromJson(rec.ToJson());
        Assert.Equal(rec.Steps.Count, again.Steps.Count);
        Assert.Contains(again.Steps, s => s.Kind == RecordKind.Brain && s.Country == srb && s.Type == "");
        Assert.DoesNotContain(again.Steps, s => s.Kind == RecordKind.Command && s.Country != srb); // the AI's commands are not kept
        var replay = new Simulation(TestMap.NewWorld(), again.Seed);
        ulong hash = Replayer.Run(replay, again);
        Assert.Equal(rec.EndHash, hash.ToString("X16"));
    }

    [Fact]
    public void Every_kind_of_command_survives_json()
    {
        static object? Sample(Type t) =>
            t == typeof(string) ? "TUR" : t == typeof(int) ? 3 : t == typeof(double) ? 0.25 : t == typeof(bool) ? true
            : t.IsEnum ? Enum.GetValues(t).GetValue(Enum.GetValues(t).Length - 1)
            : t.IsArray ? Array.CreateInstance(t.GetElementType()!, 2)
            : t.IsValueType ? Activator.CreateInstance(t) : null;
        var kinds = typeof(Command).Assembly.GetTypes().Where(t => typeof(Command).IsAssignableFrom(t) && !t.IsAbstract).ToList();
        Assert.True(kinds.Count > 20);
        foreach (var t in kinds)
        {
            var ctor = t.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
            var command = (Command)ctor.Invoke(ctor.GetParameters().Select(p => Sample(p.ParameterType)).ToArray());
            var (type, json) = GameRecord.Encode(command);
            Assert.Equal(json, GameRecord.Encode(GameRecord.Decode(type, json)).Json);
        }

        // and what the AI leaders actually send in a year
        var sim = NewSim(record: false, journal: true);
        for (int d = 0; d < 365; d++) sim.Tick();
        foreach (var r in sim.Journal)
        {
            var (type, json) = GameRecord.Encode(r.Command);
            Assert.Equal(json, GameRecord.Encode(GameRecord.Decode(type, json)).Json);
        }
    }
}
