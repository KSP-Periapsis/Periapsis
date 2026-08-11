using System.Text;

namespace Periapsis.Data.Scene;

/// <summary>
/// Reads CelestialBody numeric fields (radius, surface gravity) from Unity SerializedFile scene assets.
/// Based on docs/15: two offset groups (A and B) with a constant 4-byte shift, cause unexplained.
/// All 17 stock bodies validated against public reference data.
/// </summary>
public static class CelestialBodyReader
{
    /// <summary>CelestialBody scriptId (docs/14 §7.6).</summary>
    public static readonly byte[] CelestialBodyScriptId = ParseHex("336B6C216939DF4710FA42DF36EECF85");

    private static byte[] ParseHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
            bytes[i] = System.Convert.ToByte(hex.Substring(i * 2, 2), 16);
        return bytes;
    }

    // Offset groups from docs/15 §2. Absolute offsets from object start (including 32-byte MonoBehaviour base).
    private const int GroupARadiusOffset = 108;
    private const int GroupAGravityOffset = 100;
    private const int GroupBRadiusOffset = 112;
    private const int GroupBGravityOffset = 104;

    /// <summary>
    /// Read all CelestialBody instances from a SerializedFile, returning body name, radius, and surface gravity.
    /// </summary>
    public static IReadOnlyList<CelestialBodyData> ReadBodies(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<CelestialBodyData>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114)) // 114 = MonoBehaviour
        {
            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            // Check scriptId matches CelestialBody
            if (!MatchesCelestialBodyScript(sf, obj))
                continue;

            // Parse MonoBehaviour base to get customDataStart and m_GameObject PPtr
            var mbBase = ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
            if (mbBase == null)
                continue;

            // Resolve GameObject name
            string bodyName = ResolveGameObjectName(sf, mbBase.Value.GameObjectFileId, mbBase.Value.GameObjectPathId);
            if (string.IsNullOrEmpty(bodyName))
                continue;

            // Try both offset groups — the correct one gives a round-number radius
            var data = TryReadBodyData(sf.RawBytes, objStart, objEnd, bodyName);
            if (data != null)
                results.Add(data);
        }

        return results;
    }

    private static bool MatchesCelestialBodyScript(SerializedFile sf, ObjectEntry obj)
    {
        if (obj.TypeId < 0 || obj.TypeId >= sf.Types.Count)
            return false;
        var type = sf.Types[obj.TypeId];
        if (type.ClassId != 114 || type.ScriptId == null)
            return false;
        return type.ScriptId.AsSpan().SequenceEqual(CelestialBodyScriptId);
    }

    private static MonoBehaviourBase? ParseMonoBehaviourBase(byte[] data, long objStart, long objEnd)
    {
        if (objEnd - objStart < 32)
            return null;

        var r = new LittleEndianReader(data, (int)objStart);

        // PPtr<GameObject>: int32 m_FileID, int64 m_PathID
        int gameObjectFileId = r.ReadInt32();
        long gameObjectPathId = r.ReadInt64();

        // byte m_Enabled + align to 4
        r.ReadByte(); // m_Enabled
        r.Align4();

        // PPtr<MonoScript>: int32 m_FileID, int64 m_PathID (skip)
        r.Position += 12;

        // string m_Name: int32 length + content + align
        int nameLen = r.ReadInt32();
        if (nameLen < 0 || nameLen > 1024 || r.Position + nameLen > objEnd)
            return null;
        r.Position += nameLen;
        r.Align4();

        return new MonoBehaviourBase
        {
            GameObjectFileId = gameObjectFileId,
            GameObjectPathId = gameObjectPathId,
            CustomDataStart = r.Position,
        };
    }

    private static string ResolveGameObjectName(SerializedFile sf, int fileId, long pathId)
    {
        // fileId == 0 means same file; pathId == 0 means null reference
        if (fileId != 0 || pathId == 0)
            return "";

        // Find the GameObject by pathId
        foreach (var obj in sf.Objects)
        {
            if (obj.PathId != pathId)
                continue;
            if (obj.TypeId < 0 || obj.TypeId >= sf.Types.Count)
                continue;
            if (sf.Types[obj.TypeId].ClassId != 1) // 1 = GameObject
                continue;

            return ParseGameObjectName(sf.RawBytes, sf.GetObjectOffset(obj), sf.GetObjectOffset(obj) + obj.ByteSize);
        }
        return "";
    }

    private static string ParseGameObjectName(byte[] data, long objStart, long objEnd)
    {
        // GameObject layout (docs/14 §7.5): m_Component array first, then m_Layer, m_Name, m_Tag, m_IsActive
        var r = new LittleEndianReader(data, (int)objStart);
        int limit = (int)objEnd;

        // m_Component.array: int32 size, then size × (int32 m_FileID + int64 m_PathID = 12 bytes each)
        int componentCount = r.ReadInt32();
        if (componentCount < 0 || componentCount > 1000)
            return "";
        r.Position += componentCount * 12;

        // m_Layer (uint32)
        r.ReadUInt32();

        // m_Name (aligned string)
        try
        {
            return r.ReadAlignedString(limit);
        }
        catch
        {
            return "";
        }
    }

    private static CelestialBodyData? TryReadBodyData(byte[] data, long objStart, long objEnd, string name)
    {
        // Try Group A first, then Group B. The correct group gives a round-number radius.
        var groupA = TryReadAtOffsets(data, objStart, objEnd, GroupARadiusOffset, GroupAGravityOffset);
        if (groupA != null && IsRoundRadius(groupA.Value.RadiusMetres))
            return new CelestialBodyData(name, groupA.Value.RadiusMetres, groupA.Value.SurfaceGravityG);

        var groupB = TryReadAtOffsets(data, objStart, objEnd, GroupBRadiusOffset, GroupBGravityOffset);
        if (groupB != null && IsRoundRadius(groupB.Value.RadiusMetres))
            return new CelestialBodyData(name, groupB.Value.RadiusMetres, groupB.Value.SurfaceGravityG);

        // Neither group gave a round radius — return Group A anyway (may be a mod body)
        if (groupA != null)
            return new CelestialBodyData(name, groupA.Value.RadiusMetres, groupA.Value.SurfaceGravityG);
        if (groupB != null)
            return new CelestialBodyData(name, groupB.Value.RadiusMetres, groupB.Value.SurfaceGravityG);
        return null;
    }

    private static (double RadiusMetres, float SurfaceGravityG)? TryReadAtOffsets(
        byte[] data, long objStart, long objEnd, int radiusOffset, int gravityOffset)
    {
        long radiusPos = objStart + radiusOffset;
        long gravityPos = objStart + gravityOffset;

        if (radiusPos + 8 > objEnd || gravityPos + 4 > objEnd)
            return null;

        double radius = BitConverter.ToDouble(data, (int)radiusPos);
        float gravity = BitConverter.ToSingle(data, (int)gravityPos);

        if (!double.IsFinite(radius) || radius <= 0 || radius > 1e12)
            return null;
        if (!float.IsFinite(gravity) || gravity <= 0 || gravity > 100)
            return null;

        return (radius, gravity);
    }

    private static bool IsRoundRadius(double radius)
    {
        // All 17 stock radii are round numbers in metres (divisible by 1000).
        return radius >= 1000 && Math.Abs(radius - Math.Round(radius / 1000) * 1000) < 0.001;
    }

    private struct MonoBehaviourBase
    {
        public int GameObjectFileId;
        public long GameObjectPathId;
        public int CustomDataStart;
    }
}

/// <summary>
/// Numeric data for a single celestial body, extracted from the reference install.
/// </summary>
public sealed class CelestialBodyData
{
    /// <summary>Body name as it appears in the data files (a data literal, e.g. "Kerbin").</summary>
    public string Name { get; }

    /// <summary>Body radius in metres.</summary>
    public double RadiusMetres { get; }

    /// <summary>Surface gravity in units of standard gravity (g₀ = 9.80665 m/s²).</summary>
    public float SurfaceGravityG { get; }

    /// <summary>
    /// Gravitational parameter μ = g_ASL × g₀ × radius² (derived, not stored — docs/15 §5).
    /// </summary>
    public double GravitationalParameter => SurfaceGravityG * 9.80665 * RadiusMetres * RadiusMetres;

    public CelestialBodyData(string name, double radiusMetres, float surfaceGravityG)
    {
        Name = name;
        RadiusMetres = radiusMetres;
        SurfaceGravityG = surfaceGravityG;
    }

    public override string ToString() =>
        $"{Name}: R={RadiusMetres:F0}m, g={SurfaceGravityG:F4}, μ={GravitationalParameter:E4}";
}
