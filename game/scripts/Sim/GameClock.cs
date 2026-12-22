using System;
using Godot;
using PaxMind.Core;

namespace PaxMind.Sim;

/// <summary>
/// Drives the simulation in pausable real time. The core knows nothing about real time;
/// this node only decides how many days to simulate per second. A future turn-based mode
/// would call Tick() N times on "end turn" instead.
///
/// Keys: Space pauses, 1-5 set the speed.
/// </summary>
public partial class GameClock : Node
{
    /// <summary>Days per second for speeds 1-5.</summary>
    private static readonly double[] DaysPerSecond = [0, 1, 3, 7, 15, 40];

    /// <summary>Keeps the frame rate up at high speed when a day takes long to simulate.</summary>
    private const int MaxTicksPerFrame = 8;

    public Simulation Simulation { get; }
    public bool Paused { get; private set; } = true;
    /// <summary>While locked, nothing starts the time again: a menu is open, or the game is over.</summary>
    public bool Locked
    {
        get => _locked;
        set
        {
            _locked = value;
            if (value) SetPaused(true);
        }
    }

    private bool _locked;

    public int Speed { get; private set; } = 1;

    /// <summary>Raised after one or more days were simulated in a frame.</summary>
    public event Action? DaysAdvanced;

    /// <summary>Raised after every single day, also when several are simulated in a frame.</summary>
    public event Action? DayPassed;

    /// <summary>Raised when pause or speed changes.</summary>
    public event Action? StateChanged;

    private double _pending;

    public GameClock(Simulation simulation) => Simulation = simulation;

    // Godot needs a parameterless constructor for every node type.
    public GameClock() => Simulation = null!;

    public void SetPaused(bool paused)
    {
        Paused = paused || Locked;
        _pending = 0;
        StateChanged?.Invoke();
    }

    public void SetSpeed(int speed)
    {
        Speed = Math.Clamp(speed, 1, DaysPerSecond.Length - 1);
        StateChanged?.Invoke();
    }

    /// <summary>Simulates days right away (used by debug options).</summary>
    public void Advance(int days)
    {
        for (int i = 0; i < days && !Locked; i++)
        {
            Simulation.Tick();
            DayPassed?.Invoke();
        }
        if (days > 0) DaysAdvanced?.Invoke();
    }

    public override void _Process(double delta)
    {
        if (Paused) return;
        _pending += delta * DaysPerSecond[Speed];
        int ticks = 0;
        while (_pending >= 1 && ticks < MaxTicksPerFrame && !Paused)
        {
            Simulation.Tick();
            DayPassed?.Invoke();
            _pending -= 1;
            ticks++;
        }
        if (ticks == MaxTicksPerFrame) _pending = Math.Min(_pending, 1); // fall behind rather than stutter
        if (ticks > 0) DaysAdvanced?.Invoke();
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.Space:
                SetPaused(!Paused);
                break;
            case >= Key.Key1 and <= Key.Key5:
                SetSpeed((int)(key.Keycode - Key.Key0));
                break;
            default:
                return;
        }
        GetViewport().SetInputAsHandled();
    }
}
