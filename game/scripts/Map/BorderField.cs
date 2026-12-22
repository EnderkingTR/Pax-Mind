using System;
using Godot;

namespace PaxMind.Map;

/// <summary>
/// How far every point is from the nearest country border or coast, on a grid half the size of the
/// map (§12.7). The shader reads it for the inked bands inside borders and the lines along coasts;
/// labels read it to find room. Made again only when land changes owner.
/// </summary>
public sealed class BorderField
{
    /// <summary>Map pixels per cell, and distance units per cell (a byte holds up to 63 cells).</summary>
    public const int Scale = 2, PerPixel = 4;

    public int Width { get; }
    public int Height { get; }
    /// <summary>Owner of each cell, -1 for the sea.</summary>
    public short[] Owner { get; }
    public byte[] Distance { get; }
    /// <summary>Made on first use, which must be on the main thread; the rest may be worked out on another.</summary>
    public ImageTexture Texture => _texture ??= ImageTexture.CreateFromImage(Image.CreateFromData(Width, Height, false, Image.Format.R8, _smooth));
    private ImageTexture? _texture;

    private readonly MapData _data;
    private byte[] _smooth;

    /// <param name="ownerOf">Owner of each province, the first at index 0.</param>
    public BorderField(MapData data, int[] ownerOf)
    {
        _data = data;
        Width = data.Width / Scale;
        Height = data.Height / Scale;
        Owner = new short[Width * Height];
        Distance = new byte[Width * Height];
        Compute(ownerOf);
        _smooth = Soften(Soften(Distance));
    }

    /// <summary>Rounds the steps of the grid, so a line drawn at a distance from a border does not show them.</summary>
    private byte[] Soften(byte[] from)
    {
        int w = Width, h = Height;
        var to = (byte[])from.Clone();
        for (int y = 1; y < h - 1; y++)
            for (int i = y * w + 1; i < (y + 1) * w - 1; i++)
                to[i] = (byte)((4 * from[i] + 2 * (from[i - 1] + from[i + 1] + from[i - w] + from[i + w])
                    + from[i - w - 1] + from[i - w + 1] + from[i + w - 1] + from[i + w + 1] + 8) / 16);
        return to;
    }

    private void Compute(int[] ownerOf)
    {
        int w = Width, h = Height;
        var owners = new short[_data.Definition.ProvinceCount + 1];
        owners[0] = -1;
        for (int p = 1; p < owners.Length; p++) owners[p] = (short)ownerOf[p - 1];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) Owner[y * w + x] = owners[_data.IdAt(x * Scale, y * Scale)];

        // two sweeps of a 3-4 chamfer: 4 units a cell straight, 6 across a corner
        const int far = 255;
        for (int i = 0; i < Distance.Length; i++)
        {
            int x = i % w;
            bool edge = (x > 0 && Owner[i - 1] != Owner[i]) || (x < w - 1 && Owner[i + 1] != Owner[i])
                || (i >= w && Owner[i - w] != Owner[i]) || (i < Distance.Length - w && Owner[i + w] != Owner[i]);
            Distance[i] = (byte)(edge ? 2 : far);
        }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x, d = Distance[i];
                if (x > 0) d = Math.Min(d, Distance[i - 1] + 4);
                if (y > 0)
                {
                    d = Math.Min(d, Distance[i - w] + 4);
                    if (x > 0) d = Math.Min(d, Distance[i - w - 1] + 6);
                    if (x < w - 1) d = Math.Min(d, Distance[i - w + 1] + 6);
                }
                Distance[i] = (byte)Math.Min(d, far);
            }
        for (int y = h - 1; y >= 0; y--)
            for (int x = w - 1; x >= 0; x--)
            {
                int i = y * w + x, d = Distance[i];
                if (x < w - 1) d = Math.Min(d, Distance[i + 1] + 4);
                if (y < h - 1)
                {
                    d = Math.Min(d, Distance[i + w] + 4);
                    if (x < w - 1) d = Math.Min(d, Distance[i + w + 1] + 6);
                    if (x > 0) d = Math.Min(d, Distance[i + w - 1] + 6);
                }
                Distance[i] = (byte)Math.Min(d, far);
            }
    }
}
