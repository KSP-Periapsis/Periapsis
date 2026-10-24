// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>A plain double-precision vector for ladder geometry (the data layer has no engine or sim vector types).</summary>
public readonly record struct LadderVector(double X, double Y, double Z);

/// <summary>The primitive collider a ladder object carries (docs/28 §2).</summary>
public enum LadderShape
{
    /// <summary>Tag-28 box: size xyz, centre xyz.</summary>
    Box = 0,

    /// <summary>Tag-27 capsule: radius, height, direction, centre.</summary>
    Capsule = 1,

    /// <summary>Tag-26 sphere: radius, centre (a single grab point).</summary>
    Sphere = 2,
}

/// <summary>
/// One climbable volume of a part, an oriented box in the part's own body frame (the model frame carried through the
/// same change of basis as the RCS nozzle data: <c>(x, y, z)</c> becomes <c>(-x, -z, y)</c> (plan 281), root rotation and scale kept,
/// root position dropped, times the part's model scale). <see cref="Climb"/> is the object's local Y axis; the sides are
/// its local X and Z.
/// </summary>
/// <param name="ObjectName">The model object's name (e.g. <c>ladderCollider</c>).</param>
/// <param name="Shape">Which collider chunk it came from.</param>
/// <param name="Centre">Box centre, part body frame, metres.</param>
/// <param name="Climb">Unit climb axis (the sign is arbitrary).</param>
/// <param name="SideA">Unit side axis (local X).</param>
/// <param name="SideB">Unit side axis (local Z).</param>
/// <param name="HalfLength">Half extent along <see cref="Climb"/>, m.</param>
/// <param name="HalfWidthA">Half extent along <see cref="SideA"/>, m.</param>
/// <param name="HalfWidthB">Half extent along <see cref="SideB"/>, m.</param>
/// <param name="Retractable">True for the collider a <c>RetractableLadder</c> module names: usable only while extended.</param>
public sealed record LadderBoxSpec(
    string ObjectName,
    LadderShape Shape,
    LadderVector Centre,
    LadderVector Climb,
    LadderVector SideA,
    LadderVector SideB,
    double HalfLength,
    double HalfWidthA,
    double HalfWidthB,
    bool Retractable);

/// <summary>The ladder volumes of one part, in model order.</summary>
public sealed record PartLadders(string PartName, IReadOnlyList<LadderBoxSpec> Boxes);

/// <summary>
/// Climbable geometry read from the part models (plan 214, docs/28). An object whose tag-24 string is <c>Ladder</c>
/// carries one small collider chunk (sphere, capsule or box, tags 26 to 28); this reads it into an oriented box in the
/// part's frame. The Telescopic ladders carry a <c>RetractableLadder</c> module naming that collider
/// (<c>ladderColliderName</c>); its box is flagged <see cref="LadderBoxSpec.Retractable"/>.
/// </summary>
public static class LadderData
{
    /// <summary>The Unity tag string of a climbable object (a byte-matched data literal).</summary>
    public const string TagName = "Ladder";

    /// <summary>The module of a ladder that extends and retracts (a byte-matched data literal).</summary>
    public const string RetractableModuleName = "RetractableLadder";

    /// <summary>Key naming the module's collider object.</summary>
    public const string ColliderNameKey = "ladderColliderName";

    /// <summary>Key naming the module's clip.</summary>
    public const string ClipNameKey = "ladderRetractAnimationName";

    /// <summary>Key naming the transform that carries the clip.</summary>
    public const string AnimationRootKey = "ladderAnimationRootName";

    /// <summary>Chunk tags of the three primitive colliders (docs/28 §2).</summary>
    public const uint SphereChunkTag = 26, CapsuleChunkTag = 27, BoxChunkTag = 28;

    /// <summary>
    /// Ladder boxes for every part whose model has <c>Ladder</c>-tagged objects, keyed by <see cref="PartDefinition.JoinKey"/>.
    /// A part whose model is missing or unreadable is absent.
    /// </summary>
    public static IReadOnlyDictionary<string, PartLadders> BuildByPartName(IReadOnlyList<PartDefinition> parts, string installRoot)
    {
        Guard.ThrowIfNull(parts);
        var result = new Dictionary<string, PartLadders>(StringComparer.Ordinal);
        var extracts = new Dictionary<string, ModelExtract?>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var path = ModelPathOf(part, installRoot);
            if (path is null || !File.Exists(path))
                continue;
            if (!extracts.TryGetValue(path, out var extract))
            {
                try { extract = ModelExtractCache.ExtractFile(path); }
                catch { extract = null; }
                extracts[path] = extract;
            }
            if (extract?.RootObject is null)
                continue;
            var boxes = FromModel(extract, part.ModelScale, RetractableColliderName(part));
            if (boxes.Count > 0)
                result[part.JoinKey] = new PartLadders(part.JoinKey, boxes);
        }
        return result;
    }

    /// <summary>The collider object a part's <c>RetractableLadder</c> module names, or null.</summary>
    public static string? RetractableColliderName(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), RetractableModuleName, StringComparison.Ordinal))
                continue;
            var collider = node.GetValues(ColliderNameKey);
            return collider.Count > 0 && !string.IsNullOrWhiteSpace(collider[0]) ? collider[0].Trim() : null;
        }
        return null;
    }

    /// <summary>True when the part carries a <c>RetractableLadder</c> module.</summary>
    public static bool IsRetractable(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0].Trim(), RetractableModuleName, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>The model's ladder boxes in the part body frame (see <see cref="LadderBoxSpec"/>).</summary>
    public static IReadOnlyList<LadderBoxSpec> FromModel(ModelExtract extract, double modelScale, string? retractableColliderName = null)
    {
        Guard.ThrowIfNull(extract);
        var list = new List<LadderBoxSpec>();
        if (extract.RootObject is { } root)
            Walk(root, (0, 0, 0, 1), (0, 0, 0), (1, 1, 1), modelScale, retractableColliderName, list, isRoot: true);
        return list;
    }

    private static void Walk(
        ObjectNode node,
        (double x, double y, double z, double w) parentRot,
        (double x, double y, double z) parentPos,
        (double x, double y, double z) parentScale,
        double modelScale,
        string? retractableName,
        List<LadderBoxSpec> output,
        bool isRoot)
    {
        var rot = Multiply(parentRot, Rotation(node));
        // The model root's own position is scene junk and the loader zeroes it (the RCS data does the same); rotation and
        // scale are kept.
        var pos = isRoot
            ? parentPos
            : Add(parentPos, Rotate(parentRot, (At(node.Position, 0) * parentScale.x, At(node.Position, 1) * parentScale.y, At(node.Position, 2) * parentScale.z)));
        var scale = (x: parentScale.x * At(node.Scale, 0, 1), y: parentScale.y * At(node.Scale, 1, 1), z: parentScale.z * At(node.Scale, 2, 1));

        if (string.Equals(node.GameObjectTag, TagName, StringComparison.Ordinal))
        {
            foreach (var chunk in node.RawChunks)
            {
                if (TryDecode(chunk, node.Name, rot, pos, scale, modelScale, retractableName, out var spec))
                    output.Add(spec);
            }
        }

        foreach (var child in node.Children)
            Walk(child, rot, pos, scale, modelScale, retractableName, output, isRoot: false);
    }

    /// <summary>
    /// Decode one small collider chunk (docs/28 §2): a leading byte, then the primitive's fields. Returns false for a chunk that
    /// is not a sphere, a Y-direction capsule or a box.
    /// </summary>
    private static bool TryDecode(
        RawObjectChunk chunk, string name,
        (double x, double y, double z, double w) rot, (double x, double y, double z) pos, (double x, double y, double z) scale,
        double modelScale, string? retractableName, out LadderBoxSpec spec)
    {
        spec = null!;
        var p = chunk.Payload;
        (double x, double y, double z) centreLocal;
        LadderShape shape;
        double halfAlongY, halfX, halfZ;
        switch (chunk.Tag)
        {
            case SphereChunkTag when p.Length >= 17:
            {
                var r = F(p, 1);
                centreLocal = (F(p, 5), F(p, 9), F(p, 13));
                shape = LadderShape.Sphere;
                var s = System.Math.Max(System.Math.Abs(scale.x), System.Math.Max(System.Math.Abs(scale.y), System.Math.Abs(scale.z)));
                halfAlongY = halfX = halfZ = r * s;
                break;
            }
            case CapsuleChunkTag when p.Length >= 25:
            {
                var r = F(p, 1);
                var h = F(p, 5);
                var dir = BitConverter.ToInt32(p, 9);
                centreLocal = (F(p, 13), F(p, 17), F(p, 21));
                shape = LadderShape.Capsule;
                // Unity's capsule direction: 0 X, 1 Y, 2 Z. All 21 ladder capsules run along Y (docs/28 §3), so only Y is read.
                if (dir != 1)
                    return false;
                halfAlongY = h * 0.5 * System.Math.Abs(scale.y);
                halfX = r * System.Math.Abs(scale.x);
                halfZ = r * System.Math.Abs(scale.z);
                break;
            }
            case BoxChunkTag when p.Length >= 25:
            {
                centreLocal = (F(p, 13), F(p, 17), F(p, 21));
                shape = LadderShape.Box;
                halfX = F(p, 1) * 0.5 * System.Math.Abs(scale.x);
                halfAlongY = F(p, 5) * 0.5 * System.Math.Abs(scale.y);
                halfZ = F(p, 9) * 0.5 * System.Math.Abs(scale.z);
                break;
            }
            default:
                return false;
        }

        var centre = Add(pos, Rotate(rot, (centreLocal.x * scale.x, centreLocal.y * scale.y, centreLocal.z * scale.z)));
        spec = new LadderBoxSpec(
            name, shape,
            ToBody(centre, modelScale),
            ToBody(Rotate(rot, (0, 1, 0)), 1),
            ToBody(Rotate(rot, (1, 0, 0)), 1),
            ToBody(Rotate(rot, (0, 0, 1)), 1),
            halfAlongY * modelScale, halfX * modelScale, halfZ * modelScale,
            retractableName is not null && string.Equals(name, retractableName, StringComparison.Ordinal));
        return true;
    }

    /// <summary>
    /// The model file of a part for the readers of this plan family (ladders, hatches, mesh boxes, computed drag cubes). Plan 629: the path the config names when that file exists, else what
    /// <see cref="PartModelPathResolver"/> (the one rule the heads draw with: <c>_v2</c> folders, a single <c>.mu</c> beside a <c>mesh</c> key) finds, so a part a head can draw is a part these readers can read.
    /// </summary>
    internal static string? ModelPathOf(PartDefinition part, string installRoot)
    {
        var named = NamedModelPath(part, installRoot);
        if (named is not null && File.Exists(named))
            return named;
        var resolved = PartModelPathResolver.Resolve(part, Path.Combine(installRoot, "GameData"))?.Path;
        return resolved is not null && File.Exists(resolved) ? resolved : named;
    }

    private static string? NamedModelPath(PartDefinition part, string installRoot)
    {
        var model = FirstValue(part.SourceNode, "model");
        if (string.IsNullOrEmpty(model))
        {
            foreach (var child in part.SourceNode.Nodes)
            {
                if (string.Equals(child.Name, "MODEL", StringComparison.Ordinal) && FirstValue(child, "model") is { Length: > 0 } inner)
                {
                    model = inner;
                    break;
                }
            }
        }
        if (!string.IsNullOrEmpty(model))
        {
            if (!model!.EndsWith(".mu", StringComparison.OrdinalIgnoreCase))
                model += ".mu";
            return Path.Combine(installRoot, "GameData", model.Replace('/', Path.DirectorySeparatorChar));
        }
        // Legacy `mesh = x.mu`, relative to the declaring config's directory.
        if (FirstValue(part.SourceNode, "mesh") is { Length: > 0 } mesh && !string.IsNullOrEmpty(part.ConfigDirectory))
        {
            if (!mesh.EndsWith(".mu", StringComparison.OrdinalIgnoreCase))
                mesh += ".mu";
            return Path.Combine(part.ConfigDirectory, mesh);
        }
        return null;
    }

    private static string? FirstValue(Periapsis.Data.Config.ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && !string.IsNullOrWhiteSpace(values[0]) ? values[0].Trim() : null;
    }

    private static double F(byte[] p, int offset) => BitConverter.ToSingle(p, offset);

    private static double At(float[] v, int i, double fallback = 0) => v.Length > i ? v[i] : fallback;

    private static (double x, double y, double z, double w) Rotation(ObjectNode node) =>
        node.Rotation.Length >= 4 ? (node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]) : (0, 0, 0, 1);

    private static (double x, double y, double z) Add((double x, double y, double z) a, (double x, double y, double z) b) =>
        (a.x + b.x, a.y + b.y, a.z + b.z);

    private static (double x, double y, double z, double w) Multiply(
        (double x, double y, double z, double w) a, (double x, double y, double z, double w) b) =>
        (a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
         a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
         a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
         a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

    private static (double x, double y, double z) Rotate((double x, double y, double z, double w) q, (double x, double y, double z) v)
    {
        // t = 2 * cross(q.xyz, v); v' = v + q.w * t + cross(q.xyz, t)
        var t = (x: 2 * (q.y * v.z - q.z * v.y), y: 2 * (q.z * v.x - q.x * v.z), z: 2 * (q.x * v.y - q.y * v.x));
        return (v.x + q.w * t.x + (q.y * t.z - q.z * t.y),
                v.y + q.w * t.y + (q.z * t.x - q.x * t.z),
                v.z + q.w * t.z + (q.x * t.y - q.y * t.x));
    }

    /// <summary>Model (assembly) frame to the part body frame (plan 281): X negated, then 90 degrees about +X, <c>(x, y, z)</c> to <c>(-x, -z, y)</c>; scaled.</summary>
    private static LadderVector ToBody((double x, double y, double z) v, double scale) =>
        new(-v.x * scale, -v.z * scale, v.y * scale);
}
