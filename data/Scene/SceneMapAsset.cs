// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Reads the named 2D byte-map asset that stores elevation, colour, and index maps (docs/14 §7.13).
/// Two scriptIds share this byte-identical layout: 24 of the corpus's 25 instances carry
/// <see cref="ScriptIdA"/>, the remaining 1 carries <see cref="ScriptIdB"/>. Validated corpus-wide
/// at zero anomalies on four independent identities; each is enforced here as a hard parse failure,
/// not a tolerance, per docs/14 §7.13.1.
/// </summary>
public static class SceneMapAsset
{
    /// <summary>scriptId carrying 24 of the 25 corpus map-asset instances (docs/14 §7.13.1).</summary>
    public static readonly byte[] ScriptIdA = CelestialBodyReader.ParseHex("FD9AD6035374F36306EC62B361F751F2");

    /// <summary>scriptId carrying the remaining 1 of 25 corpus map-asset instances (docs/14 §7.13.1).</summary>
    public static readonly byte[] ScriptIdB = CelestialBodyReader.ParseHex("9FFCA02B0AE31BF00763F01F8E7D5B48");

    /// <summary>True if this object's script is one of the two map-asset scriptIds.</summary>
    public static bool IsMapAssetScript(SerializedFile sf, ObjectEntry obj) =>
        CelestialBodyReader.MatchesScript(sf, obj, ScriptIdA) ||
        CelestialBodyReader.MatchesScript(sf, obj, ScriptIdB);

    /// <summary>
    /// Read every map asset in a SerializedFile. Corpus-wide this should yield 25 instances across
    /// both scriptIds combined — callers doing corpus validation should report the count against
    /// that denominator, not assume it silently.
    /// </summary>
    public static IReadOnlyList<SceneMapAssetData> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<SceneMapAssetData>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114)) // 114 = MonoBehaviour
        {
            if (!IsMapAssetScript(sf, obj))
                continue;

            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
            if (mbBase == null)
                continue;

            var asset = Parse(sf.RawBytes, mbBase.Value.CustomDataStart, objEnd, mbBase.Value.Name);
            if (asset != null)
                results.Add(asset);
        }

        return results;
    }

    /// <summary>
    /// Parse and validate one instance. Returns null if any of the four docs/14 §7.13.1 identities
    /// fails: <c>formatVersion == 1</c>; <c>payloadLength == width * height * bytesPerTexel</c>;
    /// the layout consumes the object exactly (no slack); and the trailing <c>int32</c> equals
    /// <c>width * bytesPerTexel</c>. All four hold on 25 of 25 corpus instances — a failure here
    /// means a misparse (e.g. a wrong <paramref name="customDataStart"/>), not a tolerable variant,
    /// and callers should not relax these into warnings.
    /// </summary>
    /// <param name="data">The SerializedFile's raw bytes.</param>
    /// <param name="customDataStart">Offset just past the MonoBehaviour base fields (docs/14 §7.8).</param>
    /// <param name="objEnd">Absolute end offset of this object.</param>
    /// <param name="objectName">The object's own <c>m_Name</c> — independent of, and on 3 of 25
    /// assets different from, the inner <c>name</c> field parsed here (docs/14 §7.13.2).</param>
    public static SceneMapAssetData? Parse(byte[] data, long customDataStart, long objEnd, string objectName)
    {
        if (customDataStart < 0 || customDataStart + 4 > objEnd || customDataStart + 4 > int.MaxValue)
            return null;

        var r = new LittleEndianReader(data, (int)customDataStart);

        int formatVersion = r.ReadInt32();
        if (formatVersion != 1)
            return null;

        string name;
        try
        {
            name = r.ReadAlignedString((int)objEnd);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        // r.Position is now customDataStart + N (docs/14 §7.13.1's "4 plus the aligned name length").
        if (r.Position + 16 > objEnd)
            return null;

        int width = r.ReadInt32();
        int height = r.ReadInt32();
        int bytesPerTexel = r.ReadInt32();
        int payloadLength = r.ReadInt32();

        if (width <= 0 || height <= 0 || bytesPerTexel <= 0 || bytesPerTexel > 4)
            return null;

        long expectedPayloadLength = (long)width * height * bytesPerTexel;
        if (payloadLength < 0 || payloadLength != expectedPayloadLength)
            return null;

        // Exact consumption: header + payload + trailing rowStride int32 must land exactly on objEnd.
        if (r.Position + (long)payloadLength + 4 != objEnd)
            return null;

        byte[] payload = r.ReadBytes(payloadLength);

        int rowStride = r.ReadInt32();
        int expectedRowStride = width * bytesPerTexel;
        if (rowStride != expectedRowStride)
            return null;

        return new SceneMapAssetData(name, objectName, width, height, bytesPerTexel, payload);
    }
}

/// <summary>
/// One decoded map asset: elevation, colour, or surface-index data (docs/14 §7.13.2). Payload is
/// row-major and interleaved with no per-row padding.
/// </summary>
public sealed class SceneMapAssetData
{
    /// <summary>
    /// The inner <c>name</c> field, independent of <see cref="ObjectName"/> and the value a
    /// consumer looks up by (docs/14 §7.13.2's per-asset table quotes this column).
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// The object's own <c>m_Name</c>. Disagrees with <see cref="Name"/> on 3 of 25 corpus assets —
    /// notably Duna's elevation map, `desertplanet_height` here vs `desertplanet_height2` as
    /// <see cref="Name"/> — so a consumer keying on the wrong one silently drops that asset.
    /// </summary>
    public string ObjectName { get; }

    public int Width { get; }
    public int Height { get; }

    /// <summary>1 (elevation/index), 2 (16-bit launch-site decal elevation), 3 (RGB colour), or
    /// 4 (RGBA colour) — docs/14 §7.13.2's `[P]` bytesPerTexel↔role correlation.</summary>
    public int BytesPerTexel { get; }

    /// <summary>Row-major, interleaved, no per-row padding. Length == Width * Height * BytesPerTexel.</summary>
    public byte[] Payload { get; }

    public SceneMapAssetData(string name, string objectName, int width, int height, int bytesPerTexel, byte[] payload)
    {
        Name = name;
        ObjectName = objectName;
        Width = width;
        Height = height;
        BytesPerTexel = bytesPerTexel;
        Payload = payload;
    }

    public override string ToString() => $"{Name} ({ObjectName}): {Width}x{Height}, bpp={BytesPerTexel}";
}
