// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>How a surface object says where it stands (docs/17 §13).</summary>
public enum SurfaceObjectPlacement
{
    /// <summary>The record's direction vector gives the place and the ground height is taken at it (docs/17 §13.2).</summary>
    DirectionVector,

    /// <summary>The object's own Transform is the place, in the body's local frame (docs/17 §13.2).</summary>
    Transform,

    /// <summary>A stored (latitude, longitude, altitude) triple (docs/17 §4).</summary>
    Geodetic,
}

/// <summary>
/// One placed surface object of the scene file: an installation, anomaly or launch site that hangs under a body's PQS object
/// (docs/17 §2.1, §13). Raw stored numbers only; where it ends up on the ground is the sim's
/// (<c>SurfaceObjectFrames</c>).
/// </summary>
public sealed class SurfaceObjectRecord
{
    /// <summary>GameObject name (a data literal, for example <c>IslandAirfield</c>).</summary>
    public string Name { get; init; } = "";

    /// <summary>Name of the body it hangs under (a data literal), or empty for a prefab root.</summary>
    public string BodyName { get; init; } = "";

    /// <summary>The body's id (<see cref="StockBodyConfigGenerator.BodyIdByName"/>), or -1.</summary>
    public int BodyId { get; init; } = -1;

    /// <summary>Component script family: the 0C1973EC static object (true) or the D112EBFB geodetic one (false).</summary>
    public bool IsStaticObject { get; init; }

    /// <summary>The owning GameObject's pathId in the file.</summary>
    public long GameObjectPathId { get; init; }

    /// <summary>The component's pathId.</summary>
    public long ComponentPathId { get; init; }

    /// <summary>How the place is given.</summary>
    public SurfaceObjectPlacement Placement { get; init; }

    /// <summary>The stored direction vector (corpus axes: y polar), static objects only.</summary>
    public (float X, float Y, float Z)? DirectionVector { get; init; }

    /// <summary>The metres added to the ground height at the direction (static objects, docs/17 §13.2).</summary>
    public float RadialOffsetMetres { get; init; }

    /// <summary>The up vector the heading is measured from (static objects; (0, 1, 0) on every instance).</summary>
    public (float X, float Y, float Z) InitialUp { get; init; } = (0, 1, 0);

    /// <summary>The heading turn about the local up, degrees (static objects, docs/17 §13.3).</summary>
    public float FinalAngleDegrees { get; init; }

    /// <summary>The stored geodetic triple, degrees and metres (geodetic records).</summary>
    public (double Latitude, double Longitude, double Altitude)? Geodetic { get; init; }

    /// <summary>The object's own Transform: local position, in the parent's axes.</summary>
    public (float X, float Y, float Z) LocalPosition { get; init; }

    /// <summary>The object's own Transform rotation.</summary>
    public SceneQuaternion LocalRotation { get; init; } = SceneQuaternion.Identity;

    /// <summary>The object's own Transform scale.</summary>
    public (float X, float Y, float Z) LocalScale { get; init; } = (1, 1, 1);

    /// <summary>Names of the object's child GameObjects.</summary>
    public IReadOnlyList<string> ChildNames { get; init; } = Array.Empty<string>();

    /// <summary>Whether the GameObject is active.</summary>
    public bool IsActive { get; init; }

    /// <summary>True for a template root with no body (a prefab, not a place).</summary>
    public bool IsPrefabRoot => BodyId < 0;
}

/// <summary>
/// Reads every placed surface object of a scene file (docs/17 §13): the 0C1973EC static objects and the D112EBFB geodetic ones, with
/// their body, Transform and children. The record layout is read from the bytes, anchored at the end of the component
/// (customLen − 256, docs/17 §3.1).
/// </summary>
public static class SurfaceObjectCatalogue
{
    /// <summary>The geodetic-record script (docs/17 §4.1).</summary>
    public static readonly byte[] GeodeticScriptId = CelestialBodyReader.ParseHex("D112EBFB312D21BFA3E1535C09C9EA98");

    /// <summary>Offset of the direction vector from the end of the component's own data (docs/17 §3.1).</summary>
    public const int DirectionFromEnd = 256;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<SurfaceObjectRecord>> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The placed surface objects of an install (prefab roots left out), read once per install root and process: the sampler's flattens and the head's
    /// nodes both need them, and reading costs a second or two. Null when <c>sharedassets9.assets</c> is missing.
    /// </summary>
    public static IReadOnlyList<SurfaceObjectRecord>? ReadInstall(string installRoot)
    {
        if (string.IsNullOrEmpty(installRoot))
            return null;
        var path = Path.Combine(Periapsis.Data.Content.InstallLayout.DataDirectory(installRoot), "sharedassets9.assets");
        if (!File.Exists(path))
            return null;
        return Cache.GetOrAdd(Path.GetFullPath(path), full =>
        {
            using var sf = SerializedFile.Open(full);
            return ReadAll(sf).Where(r => !r.IsPrefabRoot).ToList();
        });
    }

    /// <summary>Reads every surface object (static and geodetic) of <paramref name="sf"/>.</summary>
    public static IReadOnlyList<SurfaceObjectRecord> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var hierarchy = SceneHierarchy.Build(sf);
        var result = new List<SurfaceObjectRecord>();
        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            var isStatic = CelestialBodyReader.MatchesScript(sf, obj, FacilityScriptIds.StaticObjectPlacement);
            if (!isStatic && !CelestialBodyReader.MatchesScript(sf, obj, GeodeticScriptId))
                continue;
            var bytes = sf.ReadObjectBytes(obj);
            var mb = CelestialBodyReader.ParseMonoBehaviourBase(bytes, 0, bytes.Length);
            if (mb == null)
                continue;
            var go = hierarchy.GetGameObjectOfComponent(obj.PathId);
            var goPath = hierarchy.GetGameObjectPathIdOfComponent(obj.PathId);
            if (go == null || goPath == null)
                continue;
            var transform = hierarchy.GetTransformOfGameObject(goPath.Value);
            var children = new List<string>();
            if (transform != null)
            {
                foreach (var child in transform.Children)
                {
                    if (hierarchy.TransformsByPathId.TryGetValue(child.PathId, out var ct)
                        && hierarchy.GameObjectsByPathId.TryGetValue(ct.GameObject.PathId, out var cg))
                        children.Add(cg.Name);
                }
            }
            var bodyName = BodyNameOf(hierarchy, transform);
            var bodyId = StockBodyConfigGenerator.BodyIdByName.TryGetValue(bodyName, out var id) ? id : -1;
            var customStart = mb.Value.CustomDataStart;
            var customLen = bytes.Length - customStart;

            result.Add(isStatic
                ? ReadStatic(bytes, customStart, customLen, go, goPath.Value, obj.PathId, bodyName, bodyId, transform, children)
                : ReadGeodetic(bytes, customStart, go, goPath.Value, obj.PathId, bodyName, bodyId, transform, children));
        }
        return result;
    }

    private static string BodyNameOf(SceneHierarchy hierarchy, SceneTransform? transform)
    {
        // The body is the PQS object the node hangs under: its direct parent, when that parent carries a body's name.
        if (transform == null || transform.Father.PathId == 0)
            return "";
        if (!hierarchy.TransformsByPathId.TryGetValue(transform.Father.PathId, out var parent))
            return "";
        return hierarchy.GameObjectsByPathId.TryGetValue(parent.GameObject.PathId, out var pg)
            && StockBodyConfigGenerator.BodyIdByName.ContainsKey(pg.Name) ? pg.Name : "";
    }

    private static SurfaceObjectRecord ReadStatic(
        byte[] b, int customStart, int customLen, SceneGameObject go, long goPath, long componentPath,
        string bodyName, int bodyId, SceneTransform? t, List<string> children)
    {
        (float, float, float)? dir = null;
        var offset = 0f;
        (float, float, float) up = (0, 1, 0);
        var angle = 0f;
        var placement = SurfaceObjectPlacement.DirectionVector;
        if (customLen >= DirectionFromEnd + 40)
        {
            var d = customStart + customLen - DirectionFromEnd;
            dir = (BitConverter.ToSingle(b, d), BitConverter.ToSingle(b, d + 4), BitConverter.ToSingle(b, d + 8));
            offset = BitConverter.ToSingle(b, d + 16);
            up = (BitConverter.ToSingle(b, d + 24), BitConverter.ToSingle(b, d + 28), BitConverter.ToSingle(b, d + 32));
            angle = BitConverter.ToSingle(b, d + 36);
            // The 336-byte family (docs/17 §13.2) keeps an int32 flag 12 bytes before the vector: 0 means the object's own Transform is
            // its place. The shorter 312-byte family has none and every one of its instances sits at the origin transform.
            if (customLen >= 336 && BitConverter.ToInt32(b, d - 12) == 0)
                placement = SurfaceObjectPlacement.Transform;
        }
        return Build(go, goPath, componentPath, bodyName, bodyId, t, children, true, placement, dir, offset, up, angle, null);
    }

    private static SurfaceObjectRecord ReadGeodetic(
        byte[] b, int customStart, SceneGameObject go, long goPath, long componentPath,
        string bodyName, int bodyId, SceneTransform? t, List<string> children)
    {
        // docs/17 §4.1: three consecutive float64s, found by the joint value constraint, 4-aligned, after the name string.
        (double, double, double)? geo = null;
        for (var o = customStart; o + 24 <= b.Length && geo == null; o += 4)
        {
            var lat = BitConverter.ToDouble(b, o);
            var lon = BitConverter.ToDouble(b, o + 8);
            var alt = BitConverter.ToDouble(b, o + 16);
            if (double.IsNaN(lat) || double.IsNaN(lon) || double.IsNaN(alt))
                continue;
            if (Math.Abs(lat) > 90 || Math.Abs(lon) > 180 || alt < -2000 || alt > 20000)
                continue;
            if (Math.Abs(lat) < 1e-6)
                continue;
            if (Math.Abs(lat - Math.Round(lat)) < 1e-12 && Math.Abs(lon - Math.Round(lon)) < 1e-12 && Math.Abs(alt - Math.Round(alt)) < 1e-12)
                continue;
            geo = (lat, lon, alt);
        }
        return Build(go, goPath, componentPath, bodyName, bodyId, t, children, false, SurfaceObjectPlacement.Geodetic, null, 0, (0, 1, 0), 0, geo);
    }

    private static SurfaceObjectRecord Build(
        SceneGameObject go, long goPath, long componentPath, string bodyName, int bodyId, SceneTransform? t, List<string> children,
        bool isStatic, SurfaceObjectPlacement placement, (float X, float Y, float Z)? dir, float offset, (float X, float Y, float Z) up,
        float angle, (double Latitude, double Longitude, double Altitude)? geo) =>
        new()
        {
            Name = go.Name,
            BodyName = bodyName,
            BodyId = bodyId,
            IsStaticObject = isStatic,
            GameObjectPathId = goPath,
            ComponentPathId = componentPath,
            Placement = placement,
            DirectionVector = dir,
            RadialOffsetMetres = offset,
            InitialUp = up,
            FinalAngleDegrees = angle,
            Geodetic = geo,
            LocalPosition = t?.LocalPosition ?? (0, 0, 0),
            LocalRotation = t?.LocalRotation ?? SceneQuaternion.Identity,
            LocalScale = t?.LocalScale ?? (1, 1, 1),
            ChildNames = children,
            IsActive = go.IsActive,
        };
}
