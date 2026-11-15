// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 490: the bounding box of a part's drawn mesh, in the part's own frame and metres, for the parts that have no stored drag cube. The install's cube table has none for a part marked
/// <c>procedural = True</c> (the NERV engine, the engine plates, the service modules), and the vessel's ground contact and inertia rest on a part's cube box: a part with none counted as a point at its
/// origin, so the NERV's bell sank 1.8 m into the ground. The box is the extent of every render mesh under the model's transforms, the same quantity a stored cube's centre and extent hold (checked
/// against the stored cubes of the parts that have them in <c>PartMeshBounds490Tests</c>).
/// </summary>
public static class PartMeshBounds
{
    /// <summary>The label a box made here carries (a stored cube's is its variant name).</summary>
    public const string Label = "MeshBounds";

    /// <summary>The most a stored cube's bottom may stand above the mesh's bottom, in metres, before the cube is taken for stale (the table's Reliant, Swivel and Poodle entries of the second model are copies of the first model's).</summary>
    public const double StaleBottomMetres = 0.1;

    /// <summary>
    /// A box for each part of <paramref name="parts"/> whose <see cref="PartDefinition.JoinKey"/> is not in <paramref name="alreadyHaveCube"/>, keyed by join key. A part whose model is missing,
    /// unreadable or has no render mesh is absent. Only the box is meaningful: its faces are zero (it is never a drag cube).
    /// </summary>
    public static IReadOnlyDictionary<string, DragCube> BuildForPartsWithoutCube(IReadOnlyList<PartDefinition> parts, Func<string, bool> alreadyHaveCube, string installRoot)
    {
        Guard.ThrowIfNull(alreadyHaveCube);
        return Build(parts, part => !alreadyHaveCube(part.JoinKey), installRoot);
    }

    /// <summary>
    /// Puts the mesh boxes into the table of the boxes the ground and the inertia use: a part with no box takes its mesh box, and a part whose stored cube stands more than
    /// <see cref="StaleBottomMetres"/> above the mesh's bottom (a stale entry: the collider stops short of the drawn part) takes it too. Returns how many entries were set.
    /// </summary>
    public static int MergeInto(IDictionary<string, DragCube> extents, IReadOnlyDictionary<string, DragCube> meshBoxes)
    {
        Guard.ThrowIfNull(extents);
        Guard.ThrowIfNull(meshBoxes);
        var set = 0;
        foreach (var pair in meshBoxes)
        {
            if (extents.TryGetValue(pair.Key, out var stored)
                && stored.Centre.Y - stored.Extent.Y * 0.5 - (pair.Value.Centre.Y - pair.Value.Extent.Y * 0.5) <= StaleBottomMetres)
                continue;
            extents[pair.Key] = pair.Value;
            set++;
        }
        return set;
    }

    /// <summary>A box for each part of <paramref name="parts"/> that <paramref name="wanted"/> selects, keyed by join key (a part with no readable model is absent).</summary>
    public static IReadOnlyDictionary<string, DragCube> Build(IReadOnlyList<PartDefinition> parts, Func<PartDefinition, bool> wanted, string installRoot)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(wanted);
        var result = new Dictionary<string, DragCube>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(installRoot))
            return result;
        foreach (var part in parts)
        {
            if (!wanted(part) || LadderData.ModelPathOf(part, installRoot) is not { } path || !File.Exists(path))
                continue;
            ModelExtract? extract;
            try { extract = ModelExtractCache.ExtractFile(path); }
            catch { continue; }
            if (extract?.RootObject is null)
                continue;
            // Plan 514: a part whose variants show or hide objects takes the box of the objects its default variant shows under its own key, and of each other variant's objects under
            // PartExtentKey.Of(key, variant): a double-bell engine is not the box of the single-bell one's extended bell.
            var variants = PartVariantsData.ReadPart(part);
            Func<string, bool>? defaultActive = variants is null && part.B9HiddenTransforms.Count == 0 ? null : name => PartVariantsData.IsObjectActive(part, null, name);
            if (FromModel(extract, part, defaultActive, installRoot) is { } cube)
                result[part.JoinKey] = cube;
            if (variants is not null)
                foreach (var option in variants.Options)
                {
                    if (option.GameObjects.Count == 0 || variants.SavedNameFor(option.Name) is not { } saved)
                        continue;
                    if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(part, saved, name), installRoot) is { } variantCube)
                        result[PartExtentKey.Of(part.JoinKey, saved)] = variantCube;
                }
            // Plan 679: the objects another B9 subtype shows are another box, for the default variant and for each variant that shows or hides objects.
            foreach (var alt in B9PartSwitch.HiddenAlternatives(part))
            {
                var altKey = alt.B9ExtentKey;
                if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(alt, null, name), installRoot) is { } altCube)
                    result[PartExtentKey.Of(part.JoinKey, null, altKey)] = altCube;
                if (variants is null)
                    continue;
                foreach (var option in variants.Options)
                {
                    if (option.GameObjects.Count == 0 || variants.SavedNameFor(option.Name) is not { } saved)
                        continue;
                    if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(alt, saved, name), installRoot) is { } altVariantCube)
                        result[PartExtentKey.Of(part.JoinKey, saved, altKey)] = altVariantCube;
                }
            }
        }
        return result;
    }

    /// <summary>The box of a model's render meshes (null when it has none), scaled by <paramref name="modelScale"/>, in the model frame a stored cube's centre and extent are in. <paramref name="objectActive"/> (plan 514) says whether a named child object counts (the active variant's GAMEOBJECTS); null counts every object.</summary>
    public static DragCube? FromModel(ModelExtract extract, double modelScale, Func<string, bool>? objectActive = null)
    {
        Guard.ThrowIfNull(extract);
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        var any = false;
        ForEachVertex(extract, objectActive, (x, y, z) =>
        {
            any = true;
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (z < minZ) minZ = z;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
            if (z > maxZ) maxZ = z;
        });
        if (!any)
            return null;
        var faces = new DragCubeFace[6];
        for (var i = 0; i < 6; i++)
            faces[i] = new DragCubeFace(0, 0, 0);
        return new DragCube(Label, faces,
            new Vec3d((minX + maxX) * 0.5 * modelScale, (minY + maxY) * 0.5 * modelScale, (minZ + maxZ) * 0.5 * modelScale),
            new Vec3d((maxX - minX) * modelScale, (maxY - minY) * modelScale, (maxZ - minZ) * modelScale));
    }

    private static DragCube? FromVertices(Action<Func<string, bool>?, Action<double, double, double>> each, Func<string, bool>? objectActive)
    {
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        var any = false;
        each(objectActive, (x, y, z) =>
        {
            any = true;
            if (x < minX) minX = x;
            if (y < minY) minY = y;
            if (z < minZ) minZ = z;
            if (x > maxX) maxX = x;
            if (y > maxY) maxY = y;
            if (z > maxZ) maxZ = z;
        });
        if (!any)
            return null;
        var faces = new DragCubeFace[6];
        for (var i = 0; i < 6; i++)
            faces[i] = new DragCubeFace(0, 0, 0);
        return new DragCube(Label, faces, new Vec3d((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5), new Vec3d(maxX - minX, maxY - minY, maxZ - minZ));
    }

    /// <summary>Plan 890: <see cref="FromModel(ModelExtract, double, Func{string, bool}?)"/> at the part's model scale, moved by the part's <c>MODEL</c> block position (<see cref="PartModelBlockPosition"/>: the KV and Mk2 capsules sit 0.2 / 0.25 m up).</summary>
    public static DragCube? FromModel(ModelExtract extract, PartDefinition part, Func<string, bool>? objectActive = null, string? installRoot = null)
    {
        // Plan 1010: a part drawn from several MODEL blocks (or turned by its block's rotation line) takes the box of all of them, each at its own placement.
        if (BlockSet.Of(extract, part, installRoot) is { } blocks)
            return FromVertices(blocks.ForEachVertex, objectActive);
        var cube = FromModel(extract, part.ModelScale, objectActive);
        var (x, y, z) = PartModelBlockPosition.Read(part);
        if (cube is null || (x == 0 && y == 0 && z == 0))
            return cube;
        return new DragCube(cube.Label, cube.Faces, new Vec3d(cube.Centre.X + x, cube.Centre.Y + y, cube.Centre.Z + z), cube.Extent);
    }

    /// <summary>The path of the part's model file under the install (null when it names none).</summary>
    public static string? ModelPath(PartDefinition part, string installRoot) => LadderData.ModelPathOf(part, installRoot);

    /// <summary>Calls <paramref name="visit"/> with every vertex of the model's render meshes in the model frame (unscaled by the part's rescale factor), by the walk <see cref="FromModel"/> takes its box from.</summary>
    public static void ForEachVertex(ModelExtract extract, Func<string, bool>? objectActive, Action<double, double, double> visit)
    {
        WalkRenderMeshes(extract, objectActive, (mesh, rot, pos, scale) =>
        {
            var p = mesh.Positions;
            for (var i = 0; i + 2 < p.Length; i += 3)
            {
                var w = Add(pos, Rotate(rot, (p[i] * scale.x, p[i + 1] * scale.y, p[i + 2] * scale.z)));
                visit(w.x, w.y, w.z);
            }
        });
    }

    /// <summary>
    /// Plan 629: calls <paramref name="visit"/> with every triangle of the model's render meshes in the model frame (the same walk and transforms as <see cref="ForEachVertex"/>, so the
    /// triangles lie in the box <see cref="FromModel"/> measures). Triangle lists of every submesh are read three indices at a time.
    /// </summary>
    public static void ForEachTriangle(ModelExtract extract, Func<string, bool>? objectActive, Action<(double X, double Y, double Z), (double X, double Y, double Z), (double X, double Y, double Z)> visit)
    {
        WalkRenderMeshes(extract, objectActive, (mesh, rot, pos, scale) =>
        {
            var p = mesh.Positions;
            var vertexCount = p.Length / 3;
            // Plan 1505: each vertex is carried to the model frame once (a triangle mesh shares every vertex between about six triangles, and each was transformed for each of them); the same arithmetic, so the same numbers.
            var carried = new (double X, double Y, double Z)[vertexCount];
            for (var v = 0; v < vertexCount; v++)
            {
                var w = Add(pos, Rotate(rot, (p[v * 3] * scale.x, p[v * 3 + 1] * scale.y, p[v * 3 + 2] * scale.z)));
                carried[v] = (w.x, w.y, w.z);
            }
            (double X, double Y, double Z) At3(int v) => carried[v];
            foreach (var submesh in mesh.Submeshes)
            {
                var ix = submesh.Indices;
                for (var i = 0; i + 2 < ix.Length; i += 3)
                {
                    if (ix[i] < 0 || ix[i + 1] < 0 || ix[i + 2] < 0 || ix[i] >= vertexCount || ix[i + 1] >= vertexCount || ix[i + 2] >= vertexCount)
                        continue;
                    visit(At3(ix[i]), At3(ix[i + 1]), At3(ix[i + 2]));
                }
            }
        });
    }

    /// <summary>
    /// Plan 1720: <see cref="ForEachTriangle"/> with the nodes at <paramref name="poses"/> walked at those poses (a deployable's deployed end): the faces of a deployed panel
    /// as the head draws it, for a check that a sample point lies on the drawn face.
    /// </summary>
    public static void ForEachTrianglePosed(ModelExtract extract, Func<string, bool>? objectActive, IReadOnlyDictionary<string, SunCatcherSurface.NodePose> poses,
        Action<(double X, double Y, double Z), (double X, double Y, double Z), (double X, double Y, double Z)> visit)
    {
        WalkRenderMeshes(extract, objectActive, (mesh, rot, pos, scale) =>
        {
            var p = mesh.Positions;
            var vertexCount = p.Length / 3;
            var carried = new (double X, double Y, double Z)[vertexCount];
            for (var v = 0; v < vertexCount; v++)
            {
                var w = Add(pos, Rotate(rot, (p[v * 3] * scale.x, p[v * 3 + 1] * scale.y, p[v * 3 + 2] * scale.z)));
                carried[v] = (w.x, w.y, w.z);
            }
            foreach (var submesh in mesh.Submeshes)
            {
                var ix = submesh.Indices;
                for (var i = 0; i + 2 < ix.Length; i += 3)
                {
                    if (ix[i] < 0 || ix[i + 1] < 0 || ix[i + 2] < 0 || ix[i] >= vertexCount || ix[i + 1] >= vertexCount || ix[i + 2] >= vertexCount)
                        continue;
                    visit(carried[ix[i]], carried[ix[i + 1]], carried[ix[i + 2]]);
                }
            }
        }, poses: poses);
    }

    /// <summary>
    /// Plan 1010: the model blocks of a part that are drawn together (every <c>MODEL</c> block: the first, with its own placement, and the later ones, <see cref="PartModelBlocks.Extras"/>), each with the
    /// transform that takes its model frame to the part frame at the part's model scale. Null when the part has one block with no placement of its own, or <paramref name="installRoot"/> is null:
    /// the caller then keeps the plain single-model path (the position-only rule of plan 890).
    /// </summary>
    public sealed class BlockSet
    {
        internal readonly List<(ModelExtract Extract, (double X, double Y, double Z) Position, (double x, double y, double z, double w) Rotation, (double x, double y, double z) Scale, bool CheckRoot)> Blocks = new();

        /// <summary>The set for <paramref name="part"/>, or null (see the type remarks).</summary>
        public static BlockSet? Of(ModelExtract first, PartDefinition part, string? installRoot)
        {
            if (string.IsNullOrEmpty(installRoot))
                return null;
            var gameData = System.IO.Path.Combine(installRoot, "GameData");
            var extras = PartModelBlocks.Extras(part, gameData);
            var (placement, applies) = PartModelBlocks.FirstPlacement(part, gameData);
            if (extras.Count == 0 && (!applies || placement.RotationDegrees == (0, 0, 0)))
                return null;
            var set = new BlockSet();
            set.AddBlock(first, placement, part.ModelScale, false);
            foreach (var block in extras)
            {
                ModelExtract? extract;
                try { extract = ModelExtractCache.ExtractFile(block.Path); }
                catch { continue; }
                if (extract?.RootObject is not null)
                    set.AddBlock(extract, new PartPlacement(block.Position, block.RotationDegrees, block.Scale), part.ModelScale, true);
            }
            return set;
        }

        private void AddBlock(ModelExtract extract, PartPlacement p, double modelScale, bool checkRoot) =>
            Blocks.Add((extract, p.Position, UnityEuler(p.RotationDegrees.X, p.RotationDegrees.Y, p.RotationDegrees.Z), (p.Scale.X * modelScale, p.Scale.Y * modelScale, p.Scale.Z * modelScale), checkRoot));

        /// <summary>Calls <paramref name="visit"/> with every vertex of the render meshes of every block, in the part frame and metres.</summary>
        public void ForEachVertex(Func<string, bool>? objectActive, Action<double, double, double> visit)
        {
            foreach (var b in Blocks)
                WalkRenderMeshes(b.Extract, objectActive, (mesh, rot, pos, scale) =>
                {
                    var p = mesh.Positions;
                    for (var i = 0; i + 2 < p.Length; i += 3)
                    {
                        var w = Add(pos, Rotate(rot, (p[i] * scale.x, p[i + 1] * scale.y, p[i + 2] * scale.z)));
                        visit(w.x, w.y, w.z);
                    }
                }, (b.Position, b.Rotation, b.Scale), b.CheckRoot);
        }

        /// <summary>Calls <paramref name="visit"/> with every triangle of the render meshes of every block, in the part frame and metres.</summary>
        public void ForEachTriangle(Func<string, bool>? objectActive, Action<(double X, double Y, double Z), (double X, double Y, double Z), (double X, double Y, double Z)> visit)
        {
            foreach (var b in Blocks)
                WalkRenderMeshes(b.Extract, objectActive, (mesh, rot, pos, scale) =>
                {
                    var p = mesh.Positions;
                    (double X, double Y, double Z) At3(int v)
                    {
                        var w = Add(pos, Rotate(rot, (p[v * 3] * scale.x, p[v * 3 + 1] * scale.y, p[v * 3 + 2] * scale.z)));
                        return (w.x, w.y, w.z);
                    }
                    var vertexCount = p.Length / 3;
                    foreach (var submesh in mesh.Submeshes)
                    {
                        var ix = submesh.Indices;
                        for (var i = 0; i + 2 < ix.Length; i += 3)
                        {
                            if (ix[i] < 0 || ix[i + 1] < 0 || ix[i + 2] < 0 || ix[i] >= vertexCount || ix[i + 1] >= vertexCount || ix[i + 2] >= vertexCount)
                                continue;
                            visit(At3(ix[i]), At3(ix[i + 1]), At3(ix[i + 2]));
                        }
                    }
                }, (b.Position, b.Rotation, b.Scale), b.CheckRoot);
        }
    }

    /// <summary>Unity's Euler order (the object turns about Z, then X, then Y; degrees): the quaternion is Y * X * Z.</summary>
    private static (double x, double y, double z, double w) UnityEuler(double xDeg, double yDeg, double zDeg)
    {
        (double x, double y, double z, double w) Axis(double ax, double ay, double az, double deg)
        {
            var h = deg * System.Math.PI / 360.0;
            var s = System.Math.Sin(h);
            return (ax * s, ay * s, az * s, System.Math.Cos(h));
        }
        return Multiply(Multiply(Axis(0, 1, 0, yDeg), Axis(1, 0, 0, xDeg)), Axis(0, 0, 1, zDeg));
    }

    private static void WalkRenderMeshes(
        ModelExtract extract,
        Func<string, bool>? objectActive,
        Action<MeshData, (double x, double y, double z, double w), (double x, double y, double z), (double x, double y, double z)> onMesh,
        ((double X, double Y, double Z) Position, (double x, double y, double z, double w) Rotation, (double x, double y, double z) Scale)? start = null,
        bool checkRoot = false,
        IReadOnlyDictionary<string, SunCatcherSurface.NodePose>? poses = null)
    {
        if (extract.RootObject is not { } root)
            return;
        var s = start ?? ((0, 0, 0), (0, 0, 0, 1), (1, 1, 1));
        Walk(root, s.Rotation, s.Position, s.Scale, true, string.Empty);

        // Plan 1707: a node whose path (from the model root) is in poses is walked at that pose (a deployable's deployed end), any other node at its stored one.
        void Walk(ObjectNode node, (double x, double y, double z, double w) parentRot, (double x, double y, double z) parentPos, (double x, double y, double z) parentScale, bool isRoot, string path)
        {
            if (!node.IsActive || ((!isRoot || checkRoot) && objectActive is not null && !objectActive(node.Name)))
                return;
            var posed = poses is not null && poses.TryGetValue(path, out var pose) ? pose : (SunCatcherSurface.NodePose?)null;
            var localRot = posed is { } q ? (q.Rotation.X, q.Rotation.Y, q.Rotation.Z, q.Rotation.W) : Rotation(node);
            var rot = Multiply(parentRot, localRot);
            var localPos = posed is { } p ? (p.Position.X, p.Position.Y, p.Position.Z) : (At(node.Position, 0), At(node.Position, 1), At(node.Position, 2));
            // The model root's own position is scene junk and the loader zeroes it (as the ladder and RCS readers do); its rotation and scale are kept.
            var pos = isRoot
                ? parentPos
                : Add(parentPos, Rotate(parentRot, (localPos.Item1 * parentScale.x, localPos.Item2 * parentScale.y, localPos.Item3 * parentScale.z)));
            var localScale = posed is { } r ? (r.Scale.X, r.Scale.Y, r.Scale.Z) : (At(node.Scale, 0, 1), At(node.Scale, 1, 1), At(node.Scale, 2, 1));
            var scale = (x: parentScale.x * localScale.Item1, y: parentScale.y * localScale.Item2, z: parentScale.z * localScale.Item3);
            foreach (var mesh in node.Meshes)
            {
                if (mesh.IsCollision)
                    continue;
                onMesh(mesh, rot, pos, scale);
            }
            foreach (var child in node.Children)
                Walk(child, rot, pos, scale, false, path.Length == 0 ? child.Name : path + "/" + child.Name);
        }
    }

    /// <summary>
    /// Plan 1707: <see cref="ForEachVertex"/> with the nodes at <paramref name="poses"/> (by path from the model root, <see cref="SunCatcherSurface.NodePose"/>) walked at those poses:
    /// the vertices of a deployable panel at its deployed end.
    /// </summary>
    public static void ForEachVertexPosed(ModelExtract extract, Func<string, bool>? objectActive, IReadOnlyDictionary<string, SunCatcherSurface.NodePose> poses, Action<double, double, double> visit)
    {
        WalkRenderMeshes(extract, objectActive, (mesh, rot, pos, scale) =>
        {
            var p = mesh.Positions;
            for (var i = 0; i + 2 < p.Length; i += 3)
            {
                var w = Add(pos, Rotate(rot, (p[i] * scale.x, p[i + 1] * scale.y, p[i + 2] * scale.z)));
                visit(w.x, w.y, w.z);
            }
        }, poses: poses);
    }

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
        var t = (x: 2 * (q.y * v.z - q.z * v.y), y: 2 * (q.z * v.x - q.x * v.z), z: 2 * (q.x * v.y - q.y * v.x));
        return (v.x + q.w * t.x + (q.y * t.z - q.z * t.y),
                v.y + q.w * t.y + (q.z * t.x - q.x * t.z),
                v.z + q.w * t.z + (q.x * t.y - q.y * t.x));
    }
}
