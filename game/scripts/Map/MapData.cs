using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Godot;
using PaxMind.Core;
using PaxMind.Core.Map;
using FileAccess = Godot.FileAccess;

namespace PaxMind.Map;

/// <summary>
/// View side of the map: the province id raster and the lookup textures the shader reads.
/// Province and country data come from the core's <see cref="MapDefinition"/>; what changes
/// during play (owner, occupation) is read from <see cref="WorldState"/>.
///
/// Lookup textures are 256x256, one texel per province id. Country indices are stored + 1,
/// so 0 means "none".
/// </summary>
public sealed class MapData
{
    public MapDefinition Definition { get; }
    /// <summary>
    /// How much smaller the world is drawn than the regional map the marks were designed on (§9.4): a
    /// place there took this many times the pixels. Zoom divided by it says how near the reader is.
    /// </summary>
    public const float Detail = 2.5f;

    public int Width { get; }
    public int Height { get; }
    public ImageTexture IdTexture { get; }
    public ImageTexture ColorLut { get; }
    public ImageTexture InfoLut { get; }
    public ImageTexture CountryColors { get; }

    /// <summary>Fill colour of a province in the current map mode; null, or a null answer, means the owner's colour.</summary>
    public Func<int, Color?>? Paint { get; set; }

    /// <summary>The sea zones (§6.16.6) as a raster like the provinces, numbered from 1 in id order; 0 = land or ice.</summary>
    public ImageTexture SeaTexture { get; }

    private readonly ushort[] _ids;
    private readonly ushort[] _seas;
    private readonly int _seaWidth, _seaHeight;
    private readonly Image _colorImage;
    private readonly Image _infoImage;
    private readonly Color[] _countryColor;

    private MapData(MapDefinition definition, int width, int height, byte[] raw, (int Width, int Height, byte[] Raw) seas)
    {
        if (definition.ProvinceCount > 65535 || definition.CountryCount > 254)
            throw new InvalidDataException("lookup textures hold at most 65535 provinces and 254 countries");
        Definition = definition;
        Width = width;
        Height = height;
        _ids = MemoryMarshal.Cast<byte, ushort>(raw).ToArray();
        (_seaWidth, _seaHeight) = (seas.Width, seas.Height);
        _seas = MemoryMarshal.Cast<byte, ushort>(seas.Raw).ToArray();
        SeaTexture = ImageTexture.CreateFromImage(Image.CreateFromData(_seaWidth, _seaHeight, false, Image.Format.Rg8, seas.Raw));
        IdTexture = ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rg8, raw));

        _countryColor = new Color[definition.CountryCount];
        var countryImage = Image.CreateEmpty(256, 1, false, Image.Format.Rgba8);
        foreach (var c in definition.Countries)
        {
            _countryColor[c.Index] = PaxMind.Ui.Look.Now.CountryInk(c.Color, c.Playable);
            countryImage.SetPixel(c.Index + 1, 0, _countryColor[c.Index]);
        }
        CountryColors = ImageTexture.CreateFromImage(countryImage);

        _colorImage = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
        _infoImage = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
        ColorLut = ImageTexture.CreateFromImage(_colorImage);
        InfoLut = ImageTexture.CreateFromImage(_infoImage);
    }

    public static MapData Load(string dir)
    {
        var definition = MapDefinition.Parse(
            FileAccess.GetFileAsString($"{dir}/provinces.json"),
            FileAccess.GetFileAsString($"{dir}/countries.json"));
        var (width, height, raw) = ReadIdMap($"{dir}/provinces.idmap");
        if (width != definition.Width || height != definition.Height)
            throw new InvalidDataException("provinces.json does not match provinces.idmap");
        return new MapData(definition, width, height, raw, ReadIdMap($"{dir}/seas.idmap"));
    }

    /// <summary>The province map at a finer grid, only for drawing: shores and borders without steps.</summary>
    public static ImageTexture LoadFine(string dir)
    {
        var (width, height, raw) = ReadIdMap($"{dir}/provinces_fine.idmap");
        return ImageTexture.CreateFromImage(Image.CreateFromData(width, height, false, Image.Format.Rg8, raw));
    }

    private static (int Width, int Height, byte[] Raw) ReadIdMap(string path)
    {
        byte[] bytes = FileAccess.GetFileAsBytes(path);
        if (bytes.Length < 20 || bytes[0] != 'P' || bytes[1] != 'X' || bytes[2] != 'I' || bytes[3] != 'D')
            throw new InvalidDataException($"{path} is not a Pax Mind id map");
        int version = BitConverter.ToInt32(bytes, 4);
        int width = BitConverter.ToInt32(bytes, 8);
        int height = BitConverter.ToInt32(bytes, 12);
        int rawLength = BitConverter.ToInt32(bytes, 16);
        if (version != 1 || rawLength != width * height * 2)
            throw new InvalidDataException($"{path}: unsupported version or size");

        var raw = new byte[rawLength];
        using var zlib = new ZLibStream(new MemoryStream(bytes, 20, bytes.Length - 20), CompressionMode.Decompress);
        zlib.ReadExactly(raw);
        return (width, height, raw);
    }

    /// <summary>Province id at a map pixel, or 0 for sea and outside the map.</summary>
    public int IdAt(int x, int y)
        => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : _ids[y * Width + x];

    /// <summary>The place (province or sea zone) at a map pixel, or 0 where no unit can be.</summary>
    public int PlaceAt(int x, int y)
    {
        if (IdAt(x, y) is > 0 and var province) return province;
        if (x < 0 || y < 0 || x >= Width || y >= Height) return 0;
        int zone = _seas[Math.Min(_seaHeight - 1, y * _seaHeight / Height) * _seaWidth + Math.Min(_seaWidth - 1, x * _seaWidth / Width)];
        return zone == 0 ? 0 : Definition.ProvinceCount + zone;
    }

    /// <summary>Rewrites the lookup entries of every province.</summary>
    public void RefreshAll(WorldState world)
    {
        for (int id = 1; id <= Definition.ProvinceCount; id++) WriteProvince(world, id);
        ColorLut.Update(_colorImage);
        InfoLut.Update(_infoImage);
    }

    /// <summary>Rewrites the lookup entries of the given provinces only.</summary>
    public void Refresh(WorldState world, IReadOnlyCollection<int> provinces)
    {
        if (provinces.Count == 0) return;
        foreach (int id in provinces) WriteProvince(world, id);
        ColorLut.Update(_colorImage);
        InfoLut.Update(_infoImage);
    }

    private void WriteProvince(WorldState world, int id)
    {
        var p = world.Provinces;
        int owner = p.Owner(id), occupier = p.Occupier(id);
        int x = id % 256, y = id / 256;
        _colorImage.SetPixel(x, y, Paint?.Invoke(id) ?? _countryColor[owner]);
        float flags = (Definition.Province(id).Playable ? 1 : 0) / 255f;
        _infoImage.SetPixel(x, y, new Color((owner + 1) / 255f, (occupier + 1) / 255f, p.OccupiedShare(id), flags));
    }
}
