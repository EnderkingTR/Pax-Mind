using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using FileAccess = Godot.FileAccess;

namespace PaxMind.Map;

public sealed class ProvinceInfo
{
    public int Id { get; init; }
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Owner { get; init; } = "";
    public string Controller { get; init; } = "";
    public string? Occupier { get; init; }
    public float OccupiedShare { get; init; }
    public string? OccupationNote { get; init; }
    public string? PowerCenter { get; init; }
    public bool Playable { get; init; }
    [JsonPropertyName("area_km2")] public float AreaKm2 { get; init; }
    public int Pixels { get; init; }
    public float[] Center { get; init; } = [];
    public int[] Neighbors { get; init; } = [];
}

public sealed class CountryInfo
{
    public string Tag { get; init; } = "";
    public string Name { get; init; } = "";
    public string? NameTr { get; init; }
    public string Kind { get; init; } = "";
    public bool Playable { get; init; }
    public string Color { get; init; } = "#cccccc";

    public string DisplayName => NameTr ?? Name;
}

public sealed class PowerCenterInfo
{
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Country { get; init; } = "";
    public string Level { get; init; } = "";
}

/// <summary>
/// Map data produced by tools/mapgen/build.py: the province id raster, provinces and countries.
/// </summary>
public sealed class MapData
{
    public int Width { get; private init; }
    public int Height { get; private init; }
    public ushort[] Ids { get; private init; } = [];
    public byte[] RawIds { get; private init; } = [];
    public Dictionary<int, ProvinceInfo> Provinces { get; } = new();
    public List<CountryInfo> Countries { get; private init; } = [];
    public Dictionary<string, CountryInfo> CountryByTag { get; } = new();
    public Dictionary<string, int> CountryIndex { get; } = new();   // 1-based, 0 = none
    public Dictionary<string, PowerCenterInfo> PowerCenters { get; } = new();

    private sealed class ProvinceFile
    {
        public MetaInfo Meta { get; init; } = new();
        public List<ProvinceInfo> Provinces { get; init; } = [];
    }

    private sealed class MetaInfo
    {
        public int Width { get; init; }
        public int Height { get; init; }
        public List<PowerCenterInfo> PowerCenters { get; init; } = [];
    }

    private sealed class CountryFile
    {
        public List<CountryInfo> Countries { get; init; } = [];
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    public static MapData Load(string dir)
    {
        var (width, height, raw) = ReadIdMap($"{dir}/provinces.idmap");
        var provinceFile = JsonSerializer.Deserialize<ProvinceFile>(FileAccess.GetFileAsString($"{dir}/provinces.json"), Json)
            ?? throw new InvalidDataException("provinces.json is empty");
        var countryFile = JsonSerializer.Deserialize<CountryFile>(FileAccess.GetFileAsString($"{dir}/countries.json"), Json)
            ?? throw new InvalidDataException("countries.json is empty");
        if (provinceFile.Meta.Width != width || provinceFile.Meta.Height != height)
            throw new InvalidDataException("provinces.json does not match provinces.idmap");
        if (countryFile.Countries.Count > 254)
            throw new InvalidDataException("lookup textures hold at most 254 countries");

        var data = new MapData
        {
            Width = width,
            Height = height,
            RawIds = raw,
            Ids = MemoryMarshal.Cast<byte, ushort>(raw).ToArray(),
            Countries = countryFile.Countries,
        };
        foreach (var p in provinceFile.Provinces) data.Provinces[p.Id] = p;
        for (int i = 0; i < data.Countries.Count; i++)
        {
            data.CountryByTag[data.Countries[i].Tag] = data.Countries[i];
            data.CountryIndex[data.Countries[i].Tag] = i + 1;
        }
        foreach (var pc in provinceFile.Meta.PowerCenters) data.PowerCenters[pc.Key] = pc;
        return data;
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
        => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : Ids[y * Width + x];

    public ImageTexture CreateIdTexture()
        => ImageTexture.CreateFromImage(Image.CreateFromData(Width, Height, false, Image.Format.Rg8, RawIds));

    /// <summary>Political map mode: fill colour per province = owner's colour.</summary>
    public ImageTexture CreateColorLut()
    {
        var img = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
        foreach (var p in Provinces.Values)
        {
            var c = CountryByTag.TryGetValue(p.Owner, out var country) ? new Color(country.Color) : new Color("#d6d1c4");
            img.SetPixel(p.Id % 256, p.Id / 256, c);
        }
        return ImageTexture.CreateFromImage(img);
    }

    public ImageTexture CreateInfoLut()
    {
        var img = Image.CreateEmpty(256, 256, false, Image.Format.Rgba8);
        foreach (var p in Provinces.Values)
        {
            int owner = CountryIndex.GetValueOrDefault(p.Owner);
            int occupier = p.Occupier is null ? 0 : CountryIndex.GetValueOrDefault(p.Occupier);
            float flags = (p.Playable ? 1 : 0) / 255f;
            img.SetPixel(p.Id % 256, p.Id / 256, new Color(owner / 255f, occupier / 255f, p.OccupiedShare, flags));
        }
        return ImageTexture.CreateFromImage(img);
    }

    public ImageTexture CreateCountryColorTexture()
    {
        var img = Image.CreateEmpty(256, 1, false, Image.Format.Rgba8);
        foreach (var (tag, index) in CountryIndex)
            img.SetPixel(index, 0, new Color(CountryByTag[tag].Color));
        return ImageTexture.CreateFromImage(img);
    }
}
