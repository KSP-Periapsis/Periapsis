// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>One biome of a body's map (docs/14 §7.22.1): its colour in the map, identifier and display key.</summary>
/// <param name="Name">The identifier as stored (data literal, may contain spaces).</param>
/// <param name="DisplayKey">The <c>#autoLOC_…</c> localization key of the player-facing name.</param>
/// <param name="R">Red, <c>round(colour × 255)</c>.</param>
/// <param name="G">Green.</param>
/// <param name="B">Blue.</param>
/// <param name="Flag">Stored int32 0/1; meaning unknown (docs/14 §7.22.5 [H]) and ignored.</param>
public sealed record BiomeAttribute(string Name, string DisplayKey, byte R, byte G, byte B, int Flag)
{
    /// <summary>The gameplay key: the name with spaces removed (docs/14 §7.22.5).</summary>
    public string Key => Name.Replace(" ", "", StringComparison.Ordinal);
}

/// <summary>
/// One decoded biome map (docs/14 §7.22): a row-major RGB payload (kept as the packed bytes read from the file,
/// never expanded per texel) and the attributes its colours name.
/// </summary>
public sealed class BiomeMapData
{
    private readonly Dictionary<int, int> _attributeByRgb = new();

    public string Name { get; }
    public string ObjectName { get; }
    public long PathId { get; }
    public int Width { get; }
    public int Height { get; }

    /// <summary>Row-major RGB, 3 bytes per texel, no row padding. Row 0 is the first stored row.</summary>
    public byte[] Payload { get; }

    public IReadOnlyList<BiomeAttribute> Attributes { get; }

    public BiomeMapData(string name, string objectName, long pathId, int width, int height, byte[] payload,
        IReadOnlyList<BiomeAttribute> attributes)
    {
        Name = name;
        ObjectName = objectName;
        PathId = pathId;
        Width = width;
        Height = height;
        Payload = payload;
        Attributes = attributes;
        // First attribute wins on a duplicate colour (docs/14 §7.22.3, [P]).
        for (int i = 0; i < attributes.Count; i++)
            _attributeByRgb.TryAdd(Pack(attributes[i].R, attributes[i].G, attributes[i].B), i);
    }

    private static int Pack(byte r, byte g, byte b) => (r << 16) | (g << 8) | b;

    /// <summary>Attribute index whose colour is exactly (r, g, b), or -1 (docs/14 §7.22.3: never nearest-colour).</summary>
    public int AttributeIndexOfRgb(byte r, byte g, byte b) =>
        _attributeByRgb.TryGetValue(Pack(r, g, b), out var i) ? i : -1;

    /// <summary>Attribute index at texel (x, y), or -1 when the colour matches none or the texel is outside.</summary>
    public int AttributeIndexAtTexel(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
            return -1;
        int o = (y * Width + x) * 3;
        return AttributeIndexOfRgb(Payload[o], Payload[o + 1], Payload[o + 2]);
    }

    /// <summary>Number of distinct colours among the attributes (one fewer than the count when a colour repeats).</summary>
    public int DistinctColourCount => _attributeByRgb.Count;

    public override string ToString() => $"{Name}: {Width}x{Height}, {Attributes.Count} attributes";
}

/// <summary>
/// Reader for the biome-map asset (docs/14 §7.22.1): <see cref="SceneMapAsset"/>'s byte-map header with a 3-byte
/// payload, then an attribute array and a fixed 80-byte tail. The layout must end exactly on the object's end.
/// </summary>
public static class BiomeMapAsset
{
    /// <summary>scriptId of the 15 corpus instances (docs/14 §7.22).</summary>
    public static readonly byte[] ScriptId = CelestialBodyReader.ParseHex("73A9E60A5D22A2F57FEA5F80B93AAEA1");

    /// <summary>Length of the ignored tail after the attribute array (docs/14 §7.22.1).</summary>
    public const int TailLength = 80;

    public static bool IsBiomeMapScript(SerializedFile sf, ObjectEntry obj) =>
        CelestialBodyReader.MatchesScript(sf, obj, ScriptId);

    /// <summary>Every biome map in a file. Corpus-wide this is 15; report it against that denominator.</summary>
    public static IReadOnlyList<BiomeMapData> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var results = new List<BiomeMapData>();
        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            if (!IsBiomeMapScript(sf, obj))
                continue;
            var map = ReadObject(sf, obj);
            if (map != null)
                results.Add(map);
        }
        return results;
    }

    /// <summary>Read one object, or null when it is not a valid biome map.</summary>
    public static BiomeMapData? ReadObject(SerializedFile sf, ObjectEntry obj)
    {
        long objStart = sf.GetObjectOffset(obj);
        long objEnd = objStart + obj.ByteSize;
        var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
        if (mbBase == null)
            return null;
        return Parse(sf.RawBytes, mbBase.Value.CustomDataStart, objEnd, mbBase.Value.Name, obj.PathId);
    }

    /// <summary>
    /// Parse one instance. Null when any docs/14 §7.22.1 identity fails: format version 1, 3 bytes per texel,
    /// payload length and row stride from the geometry, and the layout (attributes then the 80-byte tail)
    /// ending exactly on <paramref name="objEnd"/>. A failure is a misparse, not a variant.
    /// </summary>
    public static BiomeMapData? Parse(byte[] data, long customDataStart, long objEnd, string objectName, long pathId = 0)
    {
        if (customDataStart < 0 || customDataStart + 4 > objEnd || objEnd > data.Length)
            return null;

        var r = new LittleEndianReader(data, (int)customDataStart);
        try
        {
            if (r.ReadInt32() != 1)
                return null;
            string name = r.ReadAlignedString((int)objEnd);
            if (r.Position + 16 > objEnd)
                return null;
            int width = r.ReadInt32();
            int height = r.ReadInt32();
            int bpp = r.ReadInt32();
            int payloadLength = r.ReadInt32();
            if (width <= 0 || height <= 0 || bpp != 3)
                return null;
            if (payloadLength < 0 || payloadLength != (long)width * height * 3)
                return null;
            if (r.Position + (long)payloadLength + 8 > objEnd)
                return null;
            byte[] payload = r.ReadBytes(payloadLength);
            if (r.ReadInt32() != width * 3)
                return null;
            int count = r.ReadInt32();
            if (count < 0 || count > 4096)
                return null;

            var attributes = new List<BiomeAttribute>(count);
            for (int i = 0; i < count; i++)
            {
                if (r.Position + 16 > objEnd)
                    return null;
                byte[] rgb = new byte[3];
                for (int c = 0; c < 3; c++)
                {
                    double v = Math.Round(r.ReadFloat() * 255.0, MidpointRounding.AwayFromZero);
                    rgb[c] = (byte)Math.Clamp(v, 0, 255);
                }
                r.ReadFloat(); // alpha, 1.0
                string attrName = r.ReadAlignedString((int)objEnd);
                string displayKey = r.ReadAlignedString((int)objEnd);
                if (r.Position + 12 > objEnd)
                    return null;
                r.Position += 8; // unknownA, all zero
                int flag = r.ReadInt32();
                attributes.Add(new BiomeAttribute(attrName, displayKey, rgb[0], rgb[1], rgb[2], flag));
            }

            if (r.Position + TailLength != objEnd)
                return null;

            return new BiomeMapData(name, objectName, pathId, width, height, payload, attributes);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}
