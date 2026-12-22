using System.Collections.Generic;
using Godot;
using PaxMind.Core.Military;

namespace PaxMind.Map;

/// <summary>One country's units in one province, as a box on the map.</summary>
public sealed record UnitStack(int Province, int Country, Vector2 At, Color Fill, string Label, bool Mine, bool Selected, bool Battle, float Siege)
{
    /// <summary>Place among the stacks of its province, in boxes from the centre (side by side on screen).</summary>
    public float Slot { get; init; }
    /// <summary>The commonest kind among them, drawn as its map sign.</summary>
    public UnitKind Kind { get; init; }
    /// <summary>Men present against full strength, 0-1.</summary>
    public float Strength { get; init; } = 1;
}

/// <summary>
/// Units on the map (TASARIM.md §6.16): a counter per country per province with the sign of its
/// commonest kind, the number of divisions and a strength bar; red-edged in battle, a bar for a siege; the marching roads of the selected
/// units as lines. Boxes keep their size on screen at any zoom. Main fills it; it only draws.
/// </summary>
public partial class UnitLayer : Node2D
{
    private const float BoxW = 40, BoxH = 21, SignW = 22;
    /// <summary>From afar the counters shrink, so they do not cover the country.</summary>
    private float Shrink => Mathf.Clamp(_zoom * 0.95f, 0.6f, 1);

    public IReadOnlyList<UnitStack> Stacks { get; set; } = [];
    public IReadOnlyList<Vector2[]> Roads { get; set; } = [];
    /// <summary>Sea crossings (§6.16.3), shore to shore; drawn dashed once the map is close enough to read them.</summary>
    public IReadOnlyList<(Vector2 From, Vector2 To)> Crossings { get; set; } = [];
    private const float CrossingZoom = 0.8f;

    private float _zoom = 1;

    private static readonly Color Edge = new("#2b2a26");
    private static readonly Color SelectedEdge = new("#f2e6c4");
    private static readonly Color BattleEdge = new("#b3261e");
    private static readonly Color CrossingColor = new(0.17f, 0.2f, 0.25f, 0.6f);
    private static readonly Color RoadColor = new(0.95f, 0.9f, 0.75f, 0.85f);

    public override void _Process(double delta)
    {
        float z = GetViewport().GetCamera2D()?.Zoom.X ?? 1;
        if (!Mathf.IsEqualApprox(z, _zoom))
        {
            _zoom = z;
            QueueRedraw();
        }
    }

    /// <summary>The box of a stack, in map pixels, at the current zoom.</summary>
    public Rect2 BoxOf(UnitStack s)
    {
        var size = new Vector2(BoxW, BoxH) * Shrink / _zoom;
        return new Rect2(CentreOf(s) - size / 2, size);
    }

    private Vector2 CentreOf(UnitStack s) => s.At + new Vector2(s.Slot * (BoxW + 3) * Shrink / _zoom, 0);

    /// <summary>The stack under a map point, the player's first; null if none.</summary>
    public UnitStack? At(Vector2 local)
    {
        UnitStack? hit = null;
        foreach (var s in Stacks)
            if (BoxOf(s).HasPoint(local) && (hit is null || (s.Mine && !hit.Mine))) hit = s;
        return hit;
    }

    public override void _Draw()
    {
        float px = 1 / _zoom;
        if (_zoom >= CrossingZoom)
            foreach (var (from, to) in Crossings)
            {
                DrawDashedLine(from, to, CrossingColor, 1.5f * px, 5 * px);
                DrawCircle(from, 2 * px, CrossingColor);
                DrawCircle(to, 2 * px, CrossingColor);
            }
        foreach (var road in Roads)
        {
            if (road.Length < 2) continue;
            DrawPolyline(road, RoadColor, 2 * px, true);
            DrawCircle(road[^1], 3 * px, RoadColor);
        }
        foreach (var s in Stacks) Counter(s, px);
    }

    private void Counter(UnitStack s, float px)
    {
        // everything below in screen pixels around the counter's centre
        DrawSetTransform(CentreOf(s), 0, new Vector2(px, px) * Shrink);
        var box = new Rect2(-BoxW / 2, -BoxH / 2, BoxW, BoxH);
        var ink = s.Fill.Luminance > 0.55f ? Edge : new Color("#f4efe3");
        DrawRect(new Rect2(box.Position + new Vector2(1.5f, 2.5f), box.Size), new Color(0, 0, 0, 0.35f));
        DrawRect(box, s.Fill);
        DrawRect(new Rect2(box.Position + new Vector2(SignW, 0), new Vector2(BoxW - SignW, BoxH)), new Color(0, 0, 0, 0.28f));
        Sign(s.Kind, new Rect2(box.Position + new Vector2(4, 4), new Vector2(SignW - 7, BoxH - 11)), ink);
        // strength along the foot
        var foot = new Rect2(box.Position + new Vector2(1, BoxH - 4), new Vector2(BoxW - 2, 3));
        DrawRect(foot, Edge);
        DrawRect(new Rect2(foot.Position, new Vector2(foot.Size.X * Mathf.Clamp(s.Strength, 0, 1), foot.Size.Y)), s.Strength < 0.5f ? BattleEdge : new Color("#b9b27a"));
        bool lit = s.Selected || s.Battle;
        DrawRect(lit ? box.Grow(0.5f) : box, s.Selected ? SelectedEdge : s.Battle ? BattleEdge : Edge, false, lit ? 2 : 1);
        if (s.Siege > 0)
        {
            var bar = new Rect2(box.Position + new Vector2(0, BoxH + 2), new Vector2(BoxW, 4));
            DrawRect(bar, Edge);
            DrawRect(new Rect2(bar.Position, new Vector2(BoxW * Mathf.Clamp(s.Siege, 0, 1), 4)), BattleEdge);
        }
        const int size = 14;
        var font = PaxMind.Ui.Look.Now.Number;
        float wide = font.GetStringSize(s.Label, HorizontalAlignment.Left, -1, size).X;
        DrawString(font, new Vector2(box.Position.X + SignW + (BoxW - SignW - wide) / 2, 3.5f), s.Label, HorizontalAlignment.Left, -1, size, ink);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }

    /// <summary>The map signs armies use: a crossed frame for infantry, a track for armour, a ball for guns, a dome for air defence.</summary>
    private void Sign(UnitKind kind, Rect2 r, Color ink)
    {
        const float line = 1.2f;
        var mid = r.GetCenter();
        DrawRect(r, ink, false, line);
        if (kind is UnitKind.Infantry or UnitKind.Mechanized)
        {
            DrawLine(r.Position, r.End, ink, line, true);
            DrawLine(new Vector2(r.Position.X, r.End.Y), new Vector2(r.End.X, r.Position.Y), ink, line, true);
        }
        if (kind is UnitKind.Mechanized or UnitKind.Armour)
        {
            var track = new Vector2[25];
            for (int i = 0; i < track.Length; i++)
            {
                float a = Mathf.Tau * i / (track.Length - 1);
                track[i] = mid + new Vector2(Mathf.Cos(a) * r.Size.X * 0.33f, Mathf.Sin(a) * r.Size.Y * 0.27f);
            }
            DrawPolyline(track, ink, line, true);
        }
        if (kind == UnitKind.Artillery) DrawCircle(mid, 2.2f, ink, true, -1, true);
        if (kind == UnitKind.AirDefence) DrawArc(new Vector2(mid.X, r.End.Y), r.Size.Y * 0.75f, Mathf.Pi, Mathf.Tau, 16, ink, line, true);
    }
}
