using Godot;

namespace PaxMind.Map;

/// <summary>
/// Map camera: mouse wheel zooms toward the cursor, right or middle drag pans,
/// WASD / arrow keys pan.
/// </summary>
public partial class MapCamera : Camera2D
{
    public Vector2 MapSize { get; set; }
    public float MinZoom { get; set; } = 0.2f;
    public float MaxZoom { get; set; } = 12f;

    private const float WheelStep = 1.15f;
    private const float KeyPanSpeed = 900f; // screen pixels per second
    private bool _dragging;

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true } mb:
                ZoomAt(WheelStep, mb.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true } mb:
                ZoomAt(1f / WheelStep, mb.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right or MouseButton.Middle } mb:
                _dragging = mb.Pressed;
                break;
            case InputEventMouseMotion mm when _dragging:
                Position -= mm.Relative / Zoom;
                ClampToMap();
                break;
        }
    }

    public override void _Process(double delta)
    {
        var dir = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) dir.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) dir.X += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) dir.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) dir.Y += 1;
        if (dir != Vector2.Zero)
        {
            Position += dir.Normalized() * KeyPanSpeed * (float)delta / Zoom.X;
            ClampToMap();
        }
    }

    /// <summary>Zooms while keeping the map point under the cursor fixed.</summary>
    private void ZoomAt(float factor, Vector2 screenPos)
    {
        float oldZoom = Zoom.X;
        float newZoom = Mathf.Clamp(oldZoom * factor, MinZoom, MaxZoom);
        if (Mathf.IsEqualApprox(oldZoom, newZoom)) return;
        Vector2 fromCenter = screenPos - GetViewportRect().Size / 2f;
        Vector2 worldUnderCursor = Position + fromCenter / oldZoom;
        Zoom = new Vector2(newZoom, newZoom);
        Position = worldUnderCursor - fromCenter / newZoom;
        ClampToMap();
    }

    private void ClampToMap()
        => Position = new Vector2(Mathf.Clamp(Position.X, 0, MapSize.X), Mathf.Clamp(Position.Y, 0, MapSize.Y));
}
