using System.Collections.Generic;
using System.Linq;
using Godot;
using PaxMind.Map;

namespace PaxMind;

/// <summary>
/// The wheel scan (TASARIM.md §10.6, debug argument --wheelscan): turns the wheel one notch at points
/// all over the screen and prints where the map does not zoom, and which control kept the wheel.
/// </summary>
public partial class Main
{
    private async System.Threading.Tasks.Task ScanWheel()
    {
        if (GetViewport().GetCamera2D() is not MapCamera camera) return;
        ScanWheel(camera, MouseButton.WheelUp);
        ScanWheel(camera, MouseButton.WheelDown);
        await TimeWheel(camera);
    }

    /// <summary>All the way out, all the way in and out again, a notch a frame: how many notches it takes and how long a frame waits.</summary>
    private async System.Threading.Tasks.Task TimeWheel(MapCamera camera)
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        GD.Print($"  starts at {camera.Zoom.X:0.000}, limits {camera.MinZoom:0.000} to {camera.MaxZoom:0.0}");
        var at = GetViewport().GetVisibleRect().Size / 2;
        foreach (var turn in new[] { MouseButton.WheelDown, MouseButton.WheelUp, MouseButton.WheelDown })
        {
            var times = new List<(double Ms, float Zoom)>();
            while (times.Count < 200)
            {
                float before = camera.Goal;
                long start = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (bool down in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = turn, Pressed = down, Factor = 1 }, true);
                if (Mathf.IsEqualApprox(before, camera.Goal)) break;
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                times.Add((System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds, camera.Zoom.X));
            }
            if (times.Count == 0) continue;
            var worst = times.MaxBy(t => t.Ms);
            GD.Print($"  {turn}: {times.Count} notches to {camera.Goal:0.000}, mean {times.Average(t => t.Ms):0.0} ms, worst {worst.Ms:0.0} ms at zoom {worst.Zoom:0.00}");
        }
    }

    private void ScanWheel(MapCamera camera, MouseButton turn)
    {
        const int Step = 20;
        var size = GetViewport().GetVisibleRect().Size;
        var kept = new SortedDictionary<string, (int Count, Rect2 Where)>(System.StringComparer.Ordinal);
        int all = 0, zoomed = 0;
        for (int y = Step / 2; y < size.Y; y += Step)
            for (int x = Step / 2; x < size.X; x += Step)
            {
                all++;
                var at = new Vector2(x, y);
                var (zoom, position) = (camera.Zoom, camera.Position);
                camera.Place(position, 1);
                GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
                foreach (bool down in new[] { true, false })
                    GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = turn, Pressed = down, Factor = 1 }, true);
                bool moved = !Mathf.IsEqualApprox(camera.Goal, 1);
                camera.Place(position, zoom.X);
                if (moved) { zoomed++; continue; }
                var under = GetViewport().GuiGetHoveredControl();
                // the topmost named ancestor says which window it is; the control itself says what took it
                string key = under is null ? "nothing under the pointer" : $"{under.GetType().Name} filter {under.MouseFilter} in {Trail(under)}";
                var cell = new Rect2(x - Step / 2, y - Step / 2, Step, Step);
                kept[key] = kept.TryGetValue(key, out var old) ? (old.Count + 1, old.Where.Merge(cell)) : (1, cell);
            }
        GD.Print($"wheel scan {turn}: {size.X:0}x{size.Y:0}, map zooms at {zoomed} of {all} points");
        foreach (var (key, (count, where)) in kept.OrderByDescending(k => k.Value.Count)) GD.Print($"  {count,5}  {where.Position} {where.Size}  {key}");
    }

    private static string Trail(Control c)
    {
        var up = new List<string>();
        for (Node? n = c.GetParent(); n is Control && up.Count < 5; n = n.GetParent()) up.Add(n.GetType().Name);
        return up.Count == 0 ? "the layer" : string.Join(" < ", up);
    }
}
