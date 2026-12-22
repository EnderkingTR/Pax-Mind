using System.Collections.Generic;
using Godot;

namespace PaxMind.Map;

/// <summary>One country's units in one province, as a box on the map.</summary>
public sealed record UnitStack(int Province, int Country, Vector2 At, Color Fill, string Label, bool Mine, bool Selected, bool Battle, float Siege)
{
    /// <summary>Place among the stacks of its province, in boxes from the centre (side by side on screen).</summary>
    public float Slot { get; init; }
}

/// <summary>
/// Units on the map (TASARIM.md §6.16): a small box per country per province with the number of
/// divisions, red-edged in battle, with a bar for a siege; the marching roads of the selected
/// units as lines. Boxes keep their size on screen at any zoom. Main fills it; it only draws.
/// </summary>
public partial class UnitLayer : Node2D
{
    public const float BoxW = 28, BoxH = 18;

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
        var size = new Vector2(BoxW, BoxH) / _zoom;
        return new Rect2(CentreOf(s) - size / 2, size);
    }

    private Vector2 CentreOf(UnitStack s) => s.At + new Vector2(s.Slot * (BoxW + 3) / _zoom, 0);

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
        var font = ThemeDB.FallbackFont;
        int fontSize = 13;
        foreach (var s in Stacks)
        {
            var box = BoxOf(s);
            DrawRect(box, s.Fill);
            var edge = s.Selected ? SelectedEdge : s.Battle ? BattleEdge : Edge;
            DrawRect(box, edge, false, (s.Selected || s.Battle ? 2 : 1) * px);
            if (s.Mine) DrawRect(new Rect2(box.Position, new Vector2(box.Size.X, 2 * px)), SelectedEdge);
            if (s.Siege > 0)
            {
                var bar = new Rect2(box.Position + new Vector2(0, box.Size.Y + px), new Vector2(box.Size.X, 3 * px));
                DrawRect(bar, Edge);
                DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * Mathf.Clamp(s.Siege, 0, 1), bar.Size.Y)), BattleEdge);
            }
            // the label at screen size
            var ink = s.Fill.Luminance > 0.55f ? Edge : new Color("#f4efe3");
            DrawSetTransform(CentreOf(s), 0, new Vector2(px, px));
            var textSize = font.GetStringSize(s.Label, HorizontalAlignment.Center, -1, fontSize);
            DrawString(font, new Vector2(-textSize.X / 2, fontSize * 0.36f), s.Label, HorizontalAlignment.Left, -1, fontSize, ink);
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        }
    }
}
