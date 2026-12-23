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
    public float MaxZoom { get; set; } = 24f;

    private const float WheelStep = 1.28f; // the whole way in or out is about twenty notches
    private const float ZoomEase = 16f;    // how fast the view follows the wheel, per second
    private float _goal;                   // zoom the wheel asks for; 0 when the view is there
    private Vector2 _zoomPoint;            // the point of the screen that stays put meanwhile
    private const float KeyPanSpeed = 900f; // screen pixels per second
    private bool _dragging;
    private Tween? _glide;

    /// <summary>Moves there in a moment; the player's own hand on the map stops it.</summary>
    public void GlideTo(Vector2 at, float zoom = 0)
    {
        _goal = 0;
        _glide?.Kill();
        _glide = CreateTween();
        if (zoom > 0)
        {
            zoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            _glide.SetParallel();
            _glide.TweenProperty(this, "zoom", new Vector2(zoom, zoom), 0.25).SetTrans(Tween.TransitionType.Sine);
        }
        _glide.TweenProperty(this, "position", new Vector2(Mathf.Clamp(at.X, 0, MapSize.X), Mathf.Clamp(at.Y, 0, MapSize.Y)), 0.25).SetTrans(Tween.TransitionType.Sine);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true } mb:
                Turn(mb, 1);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true } mb:
                Turn(mb, -1);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right or MouseButton.Middle } mb:
                _dragging = mb.Pressed;
                _glide?.Kill();
                break;
            case InputEventMouseMotion mm when _dragging:
                Position -= mm.Relative / Zoom;
                ClampToMap();
                break;
        }
    }

    public override void _Process(double delta)
    {
        if (_goal > 0)
        {
            float next = Zoom.X * Mathf.Pow(_goal / Zoom.X, 1 - Mathf.Exp(-ZoomEase * (float)delta));
            bool there = Mathf.Abs(next / _goal - 1) < 0.002f;
            ZoomTo(there ? _goal : next, _zoomPoint);
            if (there) _goal = 0;
        }
        var dir = Vector2.Zero;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left)) dir.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right)) dir.X += 1;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up)) dir.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down)) dir.Y += 1;
        if (dir != Vector2.Zero)
        {
            _glide?.Kill();
            Position += dir.Normalized() * KeyPanSpeed * (float)delta / Zoom.X;
            ClampToMap();
        }
    }

    /// <summary>The zoom the view is at or on its way to.</summary>
    public float Goal => _goal > 0 ? _goal : Zoom.X;

    /// <summary>
    /// Takes the wheel into account at once; the view follows over the next frames. A fine wheel
    /// sends parts of a notch (<see cref="InputEventMouseButton.Factor"/>).
    /// </summary>
    private void Turn(InputEventMouseButton wheel, int way)
    {
        float notches = wheel.Factor > 0 ? wheel.Factor : 1;
        float goal = Mathf.Clamp(Goal * Mathf.Pow(WheelStep, way * notches), MinZoom, MaxZoom);
        if (Mathf.IsEqualApprox(goal, Goal)) return;
        _glide?.Kill();
        (_goal, _zoomPoint) = (goal, wheel.Position);
    }

    /// <summary>Zooms while keeping the map point under a point of the screen fixed.</summary>
    private void ZoomTo(float newZoom, Vector2 screenPos)
    {
        float oldZoom = Zoom.X;
        Vector2 fromCenter = screenPos - GetViewportRect().Size / 2f;
        Vector2 worldUnderCursor = Position + fromCenter / oldZoom;
        Zoom = new Vector2(newZoom, newZoom);
        Position = worldUnderCursor - fromCenter / newZoom;
        ClampToMap();
    }

    /// <summary>Puts the view somewhere at once, whatever the wheel was asking for.</summary>
    public void Place(Vector2 position, float zoom)
    {
        _goal = 0;
        _glide?.Kill();
        (Position, Zoom) = (position, new Vector2(zoom, zoom));
    }

    private void ClampToMap()
        => Position = new Vector2(Mathf.Clamp(Position.X, 0, MapSize.X), Mathf.Clamp(Position.Y, 0, MapSize.Y));
}
