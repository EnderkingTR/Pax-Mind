using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using PaxMind.Core;

namespace PaxMind.Map;

/// <summary>
/// Protests on the map (TASARIM.md §6.11): placards held up over a province, one to three by how many
/// people are in the streets. They keep their size on screen; from afar only the largest of those that
/// would crowd each other are drawn.
/// </summary>
public partial class ProtestLayer : Node2D
{
    /// <summary>Share of adults in the streets from which a province has one, two or three placards.</summary>
    private static readonly double[] From = [0.02, 0.035, 0.05];

    private const float Lift = 15, Room = 32, FarRoom = 96; // over the counters of units; least distance between two signs, near and from afar

    private static readonly Color Board = new("#f1ead6"), Edge = new("#2b2a26"), Words = new("#8e2a20");

    private readonly record struct Sign(Vector2 At, int Level, double Share);

    private List<Sign> _signs = [];
    private List<(Vector2 At, int Level)> _shown = [];
    private float _zoom = 1;

    private float Shrink => Mathf.Clamp(_zoom / MapData.Detail * 0.95f, 0.7f, 1);

    public static double ShareOf(WorldState world, int province)
    {
        int owner = world.Provinces.Owner(province);
        return owner >= 0 && world.Society.Has(owner) && world.Politics.Has(owner) ? world.Society.ProvinceProtest(province) : 0;
    }

    public void Refresh(WorldState world, Func<int, Vector2> centre)
    {
        var signs = new List<Sign>();
        for (int id = 1; id <= world.Map.ProvinceCount; id++)
        {
            double share = ShareOf(world, id);
            int level = From.Count(f => share >= f);
            if (level > 0) signs.Add(new Sign(centre(id), level, share));
        }
        // the largest first; the place breaks ties, so that signs do not flicker from week to week
        _signs = [.. signs.OrderByDescending(s => s.Level).ThenBy(s => s.At.Y).ThenBy(s => s.At.X)];
        Choose();
    }

    public override void _Process(double delta)
    {
        float z = GetViewport().GetCamera2D()?.Zoom.X ?? 1;
        if (Mathf.IsEqualApprox(z, _zoom)) return;
        _zoom = z;
        Choose();
    }

    private void Choose()
    {
        // from afar a few signs say that a country is in the streets; from near every province has its own
        float apart = Mathf.Lerp(FarRoom, Room, Mathf.Clamp((_zoom / MapData.Detail - 0.8f) / 1.2f, 0, 1)) / _zoom;
        var shown = new List<(Vector2 At, int Level)>();
        foreach (var s in _signs)
            if (shown.All(o => o.At.DistanceSquaredTo(s.At) >= apart * apart)) shown.Add((s.At, s.Level));
        // the southern ones stand in front
        _shown = [.. shown.OrderBy(s => s.At.Y)];
        QueueRedraw();
    }

    /// <summary>The signs' places in map pixels, so that no town's name is written under them.</summary>
    public IEnumerable<Rect2> Boxes
    {
        get
        {
            float px = Shrink / _zoom;
            return _shown.Select(s => new Rect2(s.At + new Vector2(-14, -Lift - 21) * px, new Vector2(28, 22) * px));
        }
    }

    public override void _Draw()
    {
        float px = Shrink / _zoom;
        foreach (var (at, level) in _shown)
        {
            DrawSetTransform(at + new Vector2(0, -Lift * px), 0, new Vector2(px, px));
            if (level == 3) Placard(new Vector2(-8, 0), -0.20f, 0.88f);
            if (level >= 2) Placard(new Vector2(level == 3 ? 8 : 6, 0), 0.20f, 0.88f);
            Placard(new Vector2(level == 2 ? -4 : 0, 1), level == 2 ? -0.12f : 0, 1);
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>A board on a stick, leaning by <paramref name="turn"/>, with two lines of writing.</summary>
    private void Placard(Vector2 foot, float turn, float size)
    {
        Vector2 P(float x, float y) => foot + new Vector2(x, y).Rotated(turn) * size;
        Vector2[] Box(float x, float y, float w, float h) => [P(x, y), P(x + w, y), P(x + w, y + h), P(x, y + h)];
        DrawColoredPolygon(Box(-1.6f, -9, 3.2f, 10), Edge);
        DrawColoredPolygon(Box(-8, -20, 16, 12), Edge);
        DrawColoredPolygon(Box(-6.8f, -18.8f, 13.6f, 9.6f), Board);
        DrawColoredPolygon(Box(-4.8f, -16.9f, 9.6f, 2), Words);
        DrawColoredPolygon(Box(-4.8f, -13.1f, 6.4f, 2), Words);
    }
}
