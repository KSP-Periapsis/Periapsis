using System.Text;

namespace Periapsis.Data.Scene;

/// <summary>
/// Reads CelestialBody numeric fields (name, radius, surface gravity) from Unity SerializedFile scene assets.
/// Based on docs/15 draft 3: internal name at customDataStart+0, radius/gravity in two offset groups
/// (the split is caused by the name string's variable length — 3-4 chars vs 5-6 chars).
/// All 17 stock bodies validated against public reference data.
/// </summary>
public static class CelestialBodyReader
{
    /// <summary>CelestialBody scriptId (docs/14 §7.6).</summary>
    public static readonly byte[] CelestialBodyScriptId = ParseHex("336B6C216939DF4710FA42DF36EECF85");

    internal static byte[] ParseHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = System.Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return bytes;
    }

    // Absolute offsets from object start (including 32-byte MonoBehaviour base).
    // The two groups differ by 4 bytes because the internal name string at customDataStart+0
    // is 8 bytes for 3-4 char names (Group A) vs 12 bytes for 5-6 char names (Group B).
    private const int GroupARadiusOffset = 108;
    private const int GroupAGravityOffset = 100;
    private const int GroupBRadiusOffset = 112;
    private const int GroupBGravityOffset = 104;

    /// <summary>
    /// Read all CelestialBody instances from a SerializedFile.
    /// </summary>
    public static IReadOnlyList<CelestialBodyData> ReadBodies(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<CelestialBodyData>();

        foreach (var body in EnumerateBodyObjects(sf))
        {
            var data = TryReadBodyData(
                sf.RawBytes, body.ObjectStart, body.ObjectEnd, body.Name, body.CustomDataStart);
            if (data != null)
                results.Add(data);
        }

        return results;
    }

    /// <summary>
    /// Enumerates every <c>CelestialBody</c>-scriptId <c>MonoBehaviour</c> in the file, resolving each
    /// instance's object bounds, <c>customDataStart</c> and body name. Shared by <see cref="ReadBodies"/>
    /// (docs/15 radius/gravity, object-start-relative offsets) and <see cref="AtmosphereReader"/>
    /// (docs/16 atmosphere block, <c>customDataStart</c>-relative offsets) so both walk exactly the same
    /// object set — the two readers differ only in which anchor their own field group hangs off.
    /// </summary>
    internal static IEnumerable<BodyObjectRef> EnumerateBodyObjects(SerializedFile sf)
    {
        foreach (var (obj, _) in sf.EnumerateByClassId(114)) // 114 = MonoBehaviour
        {
            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            if (!MatchesScript(sf, obj, CelestialBodyScriptId))
                continue;

            var mbBase = ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
            if (mbBase == null)
                continue;

            // Read internal name from customDataStart+0 (docs/15 §3)
            string internalName = ReadInternalName(sf.RawBytes, mbBase.Value.CustomDataStart, objEnd);

            // Debug: log the customDataStart and name
            System.Diagnostics.Debug.WriteLine(
                $"[CelestialBody] objStart={objStart} customDataStart={mbBase.Value.CustomDataStart} " +
                $"name='{internalName}' objSize={obj.ByteSize}");

            // Fall back to GameObject name if internal name is empty
            string bodyName = !string.IsNullOrEmpty(internalName)
                ? internalName
                : ResolveGameObjectName(sf, mbBase.Value.GameObjectFileId, mbBase.Value.GameObjectPathId);

            if (string.IsNullOrEmpty(bodyName))
                continue;

            yield return new BodyObjectRef(
                obj, objStart, objEnd, mbBase.Value.CustomDataStart, bodyName);
        }
    }

    /// <summary>One located <c>CelestialBody</c> instance, with both offset anchors resolved.</summary>
    internal readonly struct BodyObjectRef
    {
        public BodyObjectRef(ObjectEntry obj, long objectStart, long objectEnd, int customDataStart, string name)
        {
            Object = obj;
            ObjectStart = objectStart;
            ObjectEnd = objectEnd;
            CustomDataStart = customDataStart;
            Name = name;
        }

        /// <summary>The SerializedFile object table entry.</summary>
        public ObjectEntry Object { get; }

        /// <summary>Absolute file offset of the object's data (the anchor docs/15's offsets use).</summary>
        public long ObjectStart { get; }

        /// <summary>Absolute file offset one past the object's last byte.</summary>
        public long ObjectEnd { get; }

        /// <summary>Absolute file offset of the script's own data (the anchor docs/16's offsets use).</summary>
        public int CustomDataStart { get; }

        /// <summary>Body name (data literal, e.g. "Kerbin").</summary>
        public string Name { get; }
    }

    /// <summary>
    /// Read the body's internal name string at customDataStart+0 (docs/15 §3).
    /// Aligned string: int32 length, ASCII payload, padded to 4-byte boundary.
    /// </summary>
    private static string ReadInternalName(byte[] data, long customDataStart, long objEnd)
    {
        if (customDataStart + 4 > objEnd)
            return "";
        try
        {
            var r = new LittleEndianReader(data, (int)customDataStart);
            return r.ReadAlignedString((int)objEnd);
        }
        catch
        {
            return "";
        }
    }

    internal static bool MatchesScript(SerializedFile sf, ObjectEntry obj, byte[] scriptId)
    {
        if (obj.TypeId < 0 || obj.TypeId >= sf.Types.Count)
            return false;
        var type = sf.Types[obj.TypeId];
        if (type.ClassId != 114 || type.ScriptId == null)
            return false;
        return type.ScriptId.AsSpan().SequenceEqual(scriptId);
    }

    internal static MonoBehaviourBase? ParseMonoBehaviourBase(byte[] data, long objStart, long objEnd)
    {
        if (objEnd - objStart < 32)
            return null;

        var r = new LittleEndianReader(data, (int)objStart);

        // PPtr<GameObject>: int32 m_FileID, int64 m_PathID
        int gameObjectFileId = r.ReadInt32();
        long gameObjectPathId = r.ReadInt64();

        // byte m_Enabled + align to 4
        r.ReadByte();
        r.Align4();

        // PPtr<MonoScript>: skip 12 bytes
        r.Position += 12;

        // string m_Name: int32 length + content + align
        int nameLen = r.ReadInt32();
        if (nameLen < 0 || nameLen > 1024 || r.Position + nameLen > objEnd)
            return null;
        string name = Encoding.ASCII.GetString(data, r.Position, nameLen);
        r.Position += nameLen;
        r.Align4();

        return new MonoBehaviourBase
        {
            GameObjectFileId = gameObjectFileId,
            GameObjectPathId = gameObjectPathId,
            CustomDataStart = r.Position,
            Name = name,
        };
    }

    private static string ResolveGameObjectName(SerializedFile sf, int fileId, long pathId)
    {
        if (fileId != 0 || pathId == 0)
            return "";

        foreach (var obj in sf.Objects)
        {
            if (obj.PathId != pathId) continue;
            if (obj.TypeId < 0 || obj.TypeId >= sf.Types.Count) continue;
            if (sf.Types[obj.TypeId].ClassId != 1) continue;
            return ParseGameObjectName(sf.RawBytes, sf.GetObjectOffset(obj), sf.GetObjectOffset(obj) + obj.ByteSize);
        }
        return "";
    }

    private static string ParseGameObjectName(byte[] data, long objStart, long objEnd)
    {
        var r = new LittleEndianReader(data, (int)objStart);
        int limit = (int)objEnd;

        int componentCount = r.ReadInt32();
        if (componentCount < 0 || componentCount > 1000) return "";
        r.Position += componentCount * 12;

        r.ReadUInt32(); // m_Layer

        try { return r.ReadAlignedString(limit); }
        catch { return ""; }
    }

    private static CelestialBodyData? TryReadBodyData(byte[] data, long objStart, long objEnd, string name, long customDataStart)
    {
        // Try both offset groups — the correct one gives a round-number radius AND plausible gravity
        var groupA = TryReadAtOffsets(data, objStart, objEnd, GroupARadiusOffset, GroupAGravityOffset);
        var groupB = TryReadAtOffsets(data, objStart, objEnd, GroupBRadiusOffset, GroupBGravityOffset);

        bool aValid = groupA != null && IsRoundRadius(groupA.Value.RadiusMetres) && IsPlausibleGravity(groupA.Value.SurfaceGravityG);
        bool bValid = groupB != null && IsRoundRadius(groupB.Value.RadiusMetres) && IsPlausibleGravity(groupB.Value.SurfaceGravityG);

        if (aValid)
            return new CelestialBodyData(name, groupA.Value.RadiusMetres, groupA.Value.SurfaceGravityG, objStart, customDataStart);
        if (bValid)
            return new CelestialBodyData(name, groupB.Value.RadiusMetres, groupB.Value.SurfaceGravityG, objStart, customDataStart);

        // Neither group fully valid — return whichever has a round radius (may be a mod body)
        if (groupA != null && IsRoundRadius(groupA.Value.RadiusMetres))
            return new CelestialBodyData(name, groupA.Value.RadiusMetres, groupA.Value.SurfaceGravityG, objStart, customDataStart);
        if (groupB != null && IsRoundRadius(groupB.Value.RadiusMetres))
            return new CelestialBodyData(name, groupB.Value.RadiusMetres, groupB.Value.SurfaceGravityG, objStart, customDataStart);

        return null;
    }

    private static bool IsPlausibleGravity(float gravity)
    {
        // Surface gravity should be in the range [0.001, 100] g
        return gravity >= 0.001f && gravity <= 100f;
    }

    private static (double RadiusMetres, float SurfaceGravityG)? TryReadAtOffsets(
        byte[] data, long objStart, long objEnd, int radiusOffset, int gravityOffset)
    {
        long radiusPos = objStart + radiusOffset;
        long gravityPos = objStart + gravityOffset;

        // Both radius and gravity are stored as doubles (8 bytes each)
        if (radiusPos + 8 > objEnd || gravityPos + 8 > objEnd)
            return null;

        double radius = BitConverter.ToDouble(data, (int)radiusPos);
        double gravityDouble = BitConverter.ToDouble(data, (int)gravityPos);
        float gravity = (float)gravityDouble;

        if (!double.IsFinite(radius) || radius <= 0 || radius > 1e12) return null;
        if (!double.IsFinite(gravityDouble) || gravityDouble <= 0 || gravityDouble > 100) return null;

        return (radius, gravity);
    }

    private static bool IsRoundRadius(double radius)
    {
        return radius >= 1000 && Math.Abs(radius - Math.Round(radius / 1000) * 1000) < 0.001;
    }

    internal struct MonoBehaviourBase
    {
        public int GameObjectFileId;
        public long GameObjectPathId;
        public int CustomDataStart;
        public string Name;
    }
}

/// <summary>
/// Physical data for a single celestial body, extracted from the reference install.
/// </summary>
public sealed class CelestialBodyData
{
    /// <summary>Body name as it appears in the data files (a data literal, e.g. "Kerbin").</summary>
    public string Name { get; }

    /// <summary>Body radius in metres.</summary>
    public double RadiusMetres { get; }

    /// <summary>Surface gravity in units of standard gravity (g₀ = 9.80665 m/s²).</summary>
    public float SurfaceGravityG { get; }

    /// <summary>Object start offset in the SerializedFile (for debugging).</summary>
    public long ObjectStart { get; }

    /// <summary>Custom data start offset (after MonoBehaviour base, for debugging).</summary>
    public long CustomDataStart { get; }

    /// <summary>
    /// Gravitational parameter μ = g_ASL × g₀ × radius² (derived, not stored — docs/15 §6).
    /// </summary>
    public double GravitationalParameter => SurfaceGravityG * 9.80665 * RadiusMetres * RadiusMetres;

    public CelestialBodyData(string name, double radiusMetres, float surfaceGravityG, long objectStart = 0, long customDataStart = 0)
    {
        Name = name;
        RadiusMetres = radiusMetres;
        SurfaceGravityG = surfaceGravityG;
        ObjectStart = objectStart;
        CustomDataStart = customDataStart;
    }

    public override string ToString() =>
        $"{Name}: R={RadiusMetres:F0}m, g={SurfaceGravityG:F4}, μ={GravitationalParameter:E4}";
}
