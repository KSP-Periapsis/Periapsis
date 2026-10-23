// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>A local transform as the scene stores it (Unity numbering: position, rotation quaternion x y z w, scale).</summary>
public sealed class AmbientTransform
{
    public AmbientTransform(float[] position, float[] rotation, float[] scale)
    {
        Position = position;
        Rotation = rotation;
        Scale = scale;
    }

    public float[] Position { get; }
    public float[] Rotation { get; }
    public float[] Scale { get; }
}

/// <summary>
/// One kind of ambient figure (plan 546, OBS-2026-10-23 section 2.4): the nine kinds each have a fixed clip list and their own dressing (tools, coat, wand). The prototype is the first figure of
/// the kind, read whole (meshes, skin, materials, clips); every figure of the kind is a copy of it. <see cref="Model"/> is shaped as a crew figure so the shared figure code builds it.
/// </summary>
public sealed class EditorAmbientKind
{
    /// <summary>The kind: the object's name without its number (<c>Mechanic</c>, <c>MechanicScrew</c>, <c>Scientist</c>, ...).</summary>
    public string Name { get; init; } = "";

    /// <summary>The prototype's subtree with its meshes, skin and animation, and the materials and textures behind them.</summary>
    public CrewFigureModel Model { get; init; } = null!;

    /// <summary>How many figures of the scene are of this kind.</summary>
    public int Count { get; set; }
}

/// <summary>One ambient figure's placement and script (plan 546).</summary>
public sealed class EditorAmbientActor
{
    /// <summary>The object's name in the scene (<c>Scientist03</c>, <c>MechanicDriller</c>); a mechanic's name is its kind's.</summary>
    public string Name { get; init; } = "";

    /// <summary>The group it sits in: <c>GroundCrew</c>, <c>Mechanics</c> or <c>Scientists</c>.</summary>
    public string Group { get; init; } = "";

    public EditorAmbientKind Kind { get; init; } = null!;

    /// <summary>Position in the crew root's frame (Unity numbering), metres.</summary>
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }

    /// <summary>Heading about the up axis, radians (Unity: positive turns clockwise seen from above).</summary>
    public double Yaw { get; init; }

    /// <summary>The script's first field: 0.7 on every mechanic and scientist and 0 on the ground crew. Its meaning is not in the data (OBS section 3.2, a hypothesis: a walking speed).</summary>
    public float Field0 { get; init; }

    /// <summary>The waypoints the script lists, in its order, as indices into <see cref="EditorAmbientCrew.Waypoints"/>.</summary>
    public IReadOnlyList<int> Waypoints { get; init; } = Array.Empty<int>();
}

/// <summary>A waypoint object of the scene (plan 546): an empty transform in the crew root's frame.</summary>
public sealed class EditorAmbientWaypoint
{
    public string Name { get; init; } = "";
    public float X { get; init; }
    public float Y { get; init; }
    public float Z { get; init; }
}

/// <summary>
/// The ambient crew of one vessel-editor interior (plan 546): the figures with their placements and waypoint lists, the waypoints, and the chain of transforms that takes the crew root's frame
/// into the scene root's frame.
/// </summary>
public sealed class EditorAmbientCrew
{
    public string SceneFile { get; init; } = "";
    public EditorFacility Facility { get; init; }
    public int Tier { get; init; }

    /// <summary>The crew root's transforms from the scene root's child down to the crew root itself (the scene root's own transform is the interior's, applied by its holder).</summary>
    public IReadOnlyList<AmbientTransform> RootChain { get; init; } = Array.Empty<AmbientTransform>();

    public IReadOnlyList<EditorAmbientActor> Actors { get; init; } = Array.Empty<EditorAmbientActor>();
    public IReadOnlyList<EditorAmbientWaypoint> Waypoints { get; init; } = Array.Empty<EditorAmbientWaypoint>();
    public IReadOnlyList<EditorAmbientKind> Kinds { get; init; } = Array.Empty<EditorAmbientKind>();

    /// <summary>Actors whose script region did not have the exact size 12 + 12 n (OBS section 3.2), or whose waypoint did not resolve: both expected to be 0 on the corpus.</summary>
    public int MalformedScripts { get; init; }

    /// <summary>Actors whose object tree (names and active flags) differs from their kind's prototype (expected 0: a kind's figures are copies, the prototype stands for them).</summary>
    public int PrototypeMismatches { get; init; }

    /// <summary>
    /// A point of the crew root's frame in the room frame (the scene root's local frame with the root's own transform left out, the frame of OBS-2026-10-23's tables): the chain of
    /// <see cref="RootChain"/> applied from the crew root outward. Metres, Unity numbering.
    /// </summary>
    public (double X, double Y, double Z) ToRoomFrame(double x, double y, double z)
    {
        for (var i = RootChain.Count - 1; i >= 0; i--)
        {
            var t = RootChain[i];
            double px = x * t.Scale[0], py = y * t.Scale[1], pz = z * t.Scale[2];
            double qx = t.Rotation[0], qy = t.Rotation[1], qz = t.Rotation[2], qw = t.Rotation[3];
            var tx = 2.0 * (qy * pz - qz * py);
            var ty = 2.0 * (qz * px - qx * pz);
            var tz = 2.0 * (qx * py - qy * px);
            x = t.Position[0] + px + qw * tx + (qy * tz - qz * ty);
            y = t.Position[1] + py + qw * ty + (qz * tx - qx * tz);
            z = t.Position[2] + pz + qw * tz + (qx * ty - qy * tx);
        }
        return (x, y, z);
    }

    /// <summary>Where each mismatching figure first differs from its prototype (diagnostic).</summary>
    public IReadOnlyList<string> MismatchDetails { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Reads the ambient crew of an editor interior from its scene file (plan 546, <c>docs/observations/OBS-2026-10-23-editor-ambient-crew-and-vehicles.md</c>). Provenance: the bytes of the
/// install's scene files only; the actor script's layout is the one the observation measured (float, int count, count PPtrs, int; 243 of 243).
/// </summary>
public static class EditorAmbientCrewReader
{
    /// <summary>The crew root of a facility's interior scenes.</summary>
    public static string CrewRootName(EditorFacility facility) => facility == EditorFacility.VAB ? "VABCrew" : "SPHCrew";

    /// <summary>
    /// The kind of a figure from its object's name: the name without its trailing number. <c>Scientist01</c> is <c>Scientist</c>; the ground crew's own names are kept whole.
    /// </summary>
    public static string KindOf(string name) => name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

    /// <summary>Reads the ambient crew of <paramref name="facility"/> at <paramref name="tier"/>, or null when the scene or its crew root is not found.</summary>
    public static EditorAmbientCrew? Read(string dataDirectory, EditorFacility facility, int tier)
    {
        Guard.ThrowIfNullOrEmpty(dataDirectory);
        var sceneFile = EditorInteriorCatalogue.SceneFileName(facility, tier);
        if (sceneFile is null)
            return null;
        var path = Path.Combine(dataDirectory, sceneFile);
        if (!File.Exists(path))
            return null;
        using var workspace = new AssetWorkspace(dataDirectory);
        using var sf = SerializedFile.Open(path);
        var hierarchy = SceneHierarchy.Build(sf);

        var crewName = CrewRootName(facility);
        long crewTransform = 0;
        foreach (var (goId, go) in hierarchy.GameObjectsByPathId)
        {
            if (go.Name != crewName)
                continue;
            foreach (var (transformId, transform) in hierarchy.TransformsByPathId)
            {
                if (transform.GameObject.PathId == goId)
                {
                    crewTransform = transformId;
                    break;
                }
            }
            if (crewTransform != 0)
                break;
        }
        if (crewTransform == 0)
            return null;

        // The chain from the crew root up to the scene root; the scene root must be the interior's root, whose own transform the interior applies.
        var ancestors = hierarchy.AncestorsToRoot(crewTransform);
        if (ancestors.Count < 1)
            return null;
        var top = ancestors[ancestors.Count - 1];
        if (!hierarchy.GameObjectsByPathId.TryGetValue(top.GameObject.PathId, out var topObject) || topObject.Name != EditorInteriorCatalogue.InteriorRootName(sceneFile))
            return null;
        var chain = new List<AmbientTransform>();
        for (var i = ancestors.Count - 2; i >= 0; i--)
        {
            var t = ancestors[i];
            chain.Add(new AmbientTransform(
                new[] { t.LocalPosition.X, t.LocalPosition.Y, t.LocalPosition.Z },
                new[] { t.LocalRotation.X, t.LocalRotation.Y, t.LocalRotation.Z, t.LocalRotation.W },
                new[] { t.LocalScale.X, t.LocalScale.Y, t.LocalScale.Z }));
        }

        var objectsByPathId = new Dictionary<long, ObjectEntry>();
        foreach (var o in sf.Objects)
            objectsByPathId[o.PathId] = o;
        int ClassOf(long pathId) =>
            objectsByPathId.TryGetValue(pathId, out var e) && e.TypeId >= 0 && e.TypeId < sf.Types.Count ? sf.Types[e.TypeId].ClassId : -1;

        var extractor = new FacilityModelExtractor(dataDirectory, path, sf, workspace) { IncludeSkin = true, IncludeAnimation = true };
        var crewTransformData = hierarchy.TransformsByPathId[crewTransform];

        // The crew root's children: three actor groups and the waypoints.
        var waypoints = new List<EditorAmbientWaypoint>();
        var waypointByTransform = new Dictionary<long, int>();
        var actorSources = new List<(string Group, long TransformId, SceneGameObject Object, SceneTransform Transform, (double X, double Y, double Z, double Yaw) InCrew)>();
        foreach (var (groupId, group) in ChildrenOf(hierarchy, crewTransformData))
        {
            var groupObject = hierarchy.GameObjectsByPathId[hierarchy.TransformsByPathId[groupId].GameObject.PathId];
            foreach (var (childId, child) in ChildrenOf(hierarchy, hierarchy.TransformsByPathId[groupId]))
            {
                var childObject = hierarchy.GameObjectsByPathId[child.GameObject.PathId];
                // The group is a transform of its own (OBS section 2.2: positions are in the crew root's frame, which takes the group's transform in).
                var inCrew = InParentFrame(group, child);
                if (groupObject.Name == "Waypoints")
                {
                    waypointByTransform[childId] = waypoints.Count;
                    waypoints.Add(new EditorAmbientWaypoint { Name = childObject.Name, X = (float)inCrew.X, Y = (float)inCrew.Y, Z = (float)inCrew.Z });
                }
                else
                {
                    actorSources.Add((groupObject.Name, childId, childObject, child, inCrew));
                }
            }
        }

        var kinds = new Dictionary<string, EditorAmbientKind>(StringComparer.Ordinal);
        var prototypeSignature = new Dictionary<string, string>(StringComparer.Ordinal);
        var actors = new List<EditorAmbientActor>();
        var malformed = 0;
        var mismatches = 0;
        var mismatchNames = new List<string>();
        foreach (var (group, transformId, go, transform, inCrew) in actorSources)
        {
            var kindName = KindOf(go.Name);
            var signature = SignatureOf(hierarchy, transformId);
            if (!kinds.TryGetValue(kindName, out var kind))
            {
                var extraction = extractor.ExtractFromTransform(transformId);
                if (extraction.RootNode is not { } root)
                    continue;
                var clips = new Dictionary<string, FigureClip>(StringComparer.Ordinal);
                var order = new List<string>();
                if (root.Animation is { } animation)
                {
                    foreach (var clip in animation.Clips)
                    {
                        if (clips.TryAdd(clip.Name, clip))
                            order.Add(clip.Name);
                    }
                }
                kind = new EditorAmbientKind
                {
                    Name = kindName,
                    Model = new CrewFigureModel { Name = kindName, Model = extraction, Clips = clips, ClipOrder = order, ComponentWrapMode = animation0(root) },
                };
                kinds[kindName] = kind;
                prototypeSignature[kindName] = signature;
            }
            else if (prototypeSignature[kindName] != signature)
            {
            {
                mismatches++;
                var proto = prototypeSignature[kindName];
                var at = 0;
                while (at < proto.Length && at < signature.Length && proto[at] == signature[at])
                    at++;
                mismatchNames.Add($"{go.Name}@{at}: ...{signature.Substring(Math.Max(0, at - 30), Math.Min(60, signature.Length - Math.Max(0, at - 30)))} vs ...{proto.Substring(Math.Max(0, at - 30), Math.Min(60, proto.Length - Math.Max(0, at - 30)))}");
            }
            }
            kind.Count++;

            var script = ReadScript(sf, go, ClassOf, objectsByPathId, waypointByTransform, out var field0, out var listed, out var ok);
            if (!ok)
                malformed++;
            actors.Add(new EditorAmbientActor
            {
                Name = go.Name,
                Group = group,
                Kind = kind,
                X = (float)inCrew.X,
                Y = (float)inCrew.Y,
                Z = (float)inCrew.Z,
                Yaw = inCrew.Yaw,
                Field0 = script ? field0 : 0f,
                Waypoints = listed,
            });
        }

        return new EditorAmbientCrew
        {
            SceneFile = sceneFile,
            Facility = facility,
            Tier = tier,
            RootChain = chain,
            Actors = actors,
            Waypoints = waypoints,
            Kinds = new List<EditorAmbientKind>(kinds.Values),
            MalformedScripts = malformed,
            PrototypeMismatches = mismatches,
            MismatchDetails = mismatchNames,
        };

        static int animation0(ObjectNode node) => node.Animation?.WrapMode ?? 0;
    }

    /// <summary>A child's position and heading in its parent's parent's frame: the parent's rotation and scale applied to the child's local position, then its position; the heading is the child's forward axis after both rotations.</summary>
    private static (double X, double Y, double Z, double Yaw) InParentFrame(SceneTransform parent, SceneTransform child)
    {
        var q = parent.LocalRotation;
        double x = q.X, y = q.Y, z = q.Z, w = q.W;
        double px = child.LocalPosition.X * parent.LocalScale.X, py = child.LocalPosition.Y * parent.LocalScale.Y, pz = child.LocalPosition.Z * parent.LocalScale.Z;
        // v' = v + 2 w (u x v) + 2 u x (u x v), u = (x, y, z)
        var tx = 2.0 * (y * pz - z * py);
        var ty = 2.0 * (z * px - x * pz);
        var tz = 2.0 * (x * py - y * px);
        var rx = px + w * tx + (y * tz - z * ty);
        var ry = py + w * ty + (z * tx - x * tz);
        var rz = pz + w * tz + (x * ty - y * tx);
        // The child's rotation after the parent's: q = parent * child.
        var c = child.LocalRotation;
        double cx = c.X, cy = c.Y, cz = c.Z, cw = c.W;
        var qx = w * cx + x * cw + y * cz - z * cy;
        var qy = w * cy - x * cz + y * cw + z * cx;
        var qz = w * cz + x * cy - y * cx + z * cw;
        var qw = w * cw - x * cx - y * cy - z * cz;
        var fx = 2.0 * (qx * qz + qw * qy);
        var fz = 1.0 - 2.0 * (qx * qx + qy * qy);
        return (parent.LocalPosition.X + rx, parent.LocalPosition.Y + ry, parent.LocalPosition.Z + rz, Math.Atan2(fx, fz));
    }

    /// <summary>The children of a transform that the extractor walks (same file), with their ids, in the stored order.</summary>
    private static IEnumerable<(long Id, SceneTransform Transform)> ChildrenOf(SceneHierarchy hierarchy, SceneTransform parent)
    {
        foreach (var (fileId, pathId) in parent.Children)
        {
            if (fileId == 0 && pathId != 0 && hierarchy.TransformsByPathId.TryGetValue(pathId, out var child))
                yield return (pathId, child);
        }
    }

    /// <summary>The names and active flags of a subtree in order, as one text (two figures of one kind have the same).</summary>
    private static string SignatureOf(SceneHierarchy hierarchy, long transformId)
    {
        var text = new System.Text.StringBuilder();
        void Walk(long id, SceneTransform transform)
        {
            var go = hierarchy.GameObjectsByPathId.TryGetValue(transform.GameObject.PathId, out var g) ? g : null;
            // The figure's own name differs by its number (Scientist01, Scientist02); what is compared is what hangs from it.
            text.Append(text.Length == 0 ? "" : go?.Name).Append(go is { IsActive: false } ? '-' : '+').Append('(');
            foreach (var (childId, child) in ChildrenOf(hierarchy, transform))
                Walk(childId, child);
            text.Append(')');
        }
        Walk(transformId, hierarchy.TransformsByPathId[transformId]);
        return text.ToString();
    }

    /// <summary>
    /// The actor's script (the object's one <c>MonoBehaviour</c>): a float, a count, that many transform pointers, and an int, after the base's 32 bytes and the (empty) name
    /// (OBS-2026-10-23 section 3.2). <paramref name="ok"/> is false when the size is not exactly 12 + 12 n or a pointer is not a waypoint of the scene.
    /// </summary>
    private static bool ReadScript(SerializedFile sf, SceneGameObject go, Func<long, int> classOf, Dictionary<long, ObjectEntry> objects,
        Dictionary<long, int> waypointByTransform, out float field0, out IReadOnlyList<int> listed, out bool ok)
    {
        field0 = 0f;
        listed = Array.Empty<int>();
        ok = false;
        foreach (var (fileId, componentId) in go.Components)
        {
            if (fileId != 0 || classOf(componentId) != 114)
                continue;
            var bytes = sf.ReadObjectBytes(objects[componentId]);
            if (bytes.Length < 32)
                return false;
            var nameLength = BitConverter.ToInt32(bytes, 28);
            var start = 32 + ((Math.Max(0, nameLength) + 3) & ~3);
            if (bytes.Length < start + 12)
                return false;
            field0 = BitConverter.ToSingle(bytes, start);
            var n = BitConverter.ToInt32(bytes, start + 4);
            if (n < 0 || bytes.Length != start + 12 + 12 * n)
                return false;
            var list = new List<int>(n);
            for (var i = 0; i < n; i++)
            {
                var offset = start + 8 + 12 * i;
                var pointerFile = BitConverter.ToInt32(bytes, offset);
                var pointerPath = BitConverter.ToInt64(bytes, offset + 4);
                if (pointerFile != 0 || !waypointByTransform.TryGetValue(pointerPath, out var index))
                    return true;
                list.Add(index);
            }
            listed = list;
            ok = true;
            return true;
        }
        return false;
    }
}
