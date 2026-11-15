// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 541: the points of a part's drawn mesh that the vessel's ground contact rests on, in the part's own frame and metres. The contact used the part's drag-cube box corners: for a round part (a fuselage, a tank, an
/// engine) a box corner at 45 degrees round the axis stands 0.26 m beyond a 0.625 m skin, so a plane that rolled on its gear or settled on a wing rested on a shape the player cannot see, with the wheels hanging. The
/// points are, for each of a fixed set of directions, the mesh vertex farthest along it (<see cref="Directions"/>), so the craft's support point in any direction near them is a point of the drawn skin.
/// </summary>
public static class PartHullPoints
{
    private const int Reach = 4;

    /// <summary>The directions the points are sampled in: every vector of <c>{-4..4}^3</c> that is not zero and not a multiple of a shorter one, unit length. A part turned by an angle between two of them gets
    /// a point within about 8 degrees of the true support direction, and a flat round base (an engine's skirt) keeps a ring of rim points to stand on, not three or four.</summary>
    public static readonly IReadOnlyList<(double X, double Y, double Z)> Directions = MakeDirections();

    private static readonly double[] DirectionX = Directions.Select(d => d.X).ToArray();
    private static readonly double[] DirectionY = Directions.Select(d => d.Y).ToArray();
    private static readonly double[] DirectionZ = Directions.Select(d => d.Z).ToArray();

    private static IReadOnlyList<(double, double, double)> MakeDirections()
    {
        var list = new List<(double, double, double)>();
        for (var x = -Reach; x <= Reach; x++)
            for (var y = -Reach; y <= Reach; y++)
                for (var z = -Reach; z <= Reach; z++)
                {
                    if (x == 0 && y == 0 && z == 0)
                        continue;
                    if (Gcd(Gcd(System.Math.Abs(x), System.Math.Abs(y)), System.Math.Abs(z)) != 1)
                        continue;
                    var l = System.Math.Sqrt(x * x + y * y + z * z);
                    list.Add((x / l, y / l, z / l));
                }
        return list;
    }

    private static int Gcd(int a, int b) => b == 0 ? a : Gcd(b, a % b);

    /// <summary>
    /// The points of each part of <paramref name="parts"/> that has a readable model, keyed as <see cref="PartMeshBounds.Build"/> keys its boxes (the join key; a variant that shows other objects under
    /// <see cref="PartExtentKey.Of"/>). A part with no model, or none that reads, is absent (the contact then takes its box).
    /// </summary>
    public static IReadOnlyDictionary<string, Vec3d[]> Build(IReadOnlyList<PartDefinition> parts, string installRoot, bool parallel = false)
    {
        Guard.ThrowIfNull(parts);
        var result = new Dictionary<string, Vec3d[]>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(installRoot))
            return result;
        // Plan 1505: the parts are independent (each reads its own model through the shared extraction cache), so with <paramref name="parallel"/> they run on all cores; the entries are merged in part order,
        // so the result is the one the serial loop gives (a later part overwrites an earlier one's key as before).
        var perPart = new List<(string Key, Vec3d[] Points)>?[parts.Count];
        if (parallel)
            System.Threading.Tasks.Parallel.For(0, parts.Count, i => perPart[i] = BuildPart(parts[i], installRoot));
        else
            for (var i = 0; i < parts.Count; i++)
                perPart[i] = BuildPart(parts[i], installRoot);
        foreach (var entries in perPart)
            if (entries is not null)
                foreach (var (key, points) in entries)
                    result[key] = points;
        return result;
    }

    /// <summary>
    /// Plan 1707: the support points of each part of <paramref name="parts"/> at its deployed end, keyed by <see cref="PartDefinition.JoinKey"/>: the model's render meshes walked at the poses
    /// <paramref name="posesOf"/> gives (null for a part it does not pose, which keeps its stored hull). A part with several MODEL blocks is absent (its stored hull stays).
    /// The shade takes these for a deployed panel as a blocker; the ground contact keeps the stored points.
    /// </summary>
    public static IReadOnlyDictionary<string, Vec3d[]> BuildDeployed(IReadOnlyList<PartDefinition> parts, string installRoot, Func<PartDefinition, ModelExtract, IReadOnlyDictionary<string, SunCatcherSurface.NodePose>?> posesOf)
    {
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(posesOf);
        var result = new Dictionary<string, Vec3d[]>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(installRoot))
            return result;
        foreach (var part in parts)
        {
            if (PartMeshBounds.ModelPath(part, installRoot) is not { } path || !File.Exists(path))
                continue;
            ModelExtract? extract;
            try { extract = ModelExtractCache.ExtractFile(path); }
            catch { continue; }
            if (extract?.RootObject is null || posesOf(part, extract) is not { Count: > 0 } poses)
                continue;
            var variants = PartVariantsData.ReadPart(part);
            Func<string, bool>? defaultActive = variants is null && part.B9HiddenTransforms.Count == 0 ? null : name => PartVariantsData.IsObjectActive(part, null, name);
            if (FromModelPosed(extract, part, poses, defaultActive, installRoot) is { } points)
                result[part.JoinKey] = points;
        }
        return result;
    }

    /// <summary>Plan 1707: <see cref="FromModel(ModelExtract, PartDefinition, Func{string, bool}?, string?)"/> with the nodes at <paramref name="poses"/> walked at those poses; null for a part with several MODEL blocks.</summary>
    private static Vec3d[]? FromModelPosed(ModelExtract extract, PartDefinition part, IReadOnlyDictionary<string, SunCatcherSurface.NodePose> poses, Func<string, bool>? objectActive, string installRoot)
    {
        if (PartMeshBounds.BlockSet.Of(extract, part, installRoot) is not null)
            return null;
        var points = Points((active, visit) => PartMeshBounds.ForEachVertexPosed(extract, active, poses, visit), objectActive, part.ModelScale);
        var (x, y, z) = PartModelBlockPosition.Read(part);
        if (points is null || (x == 0 && y == 0 && z == 0))
            return points;
        for (var i = 0; i < points.Length; i++)
            points[i] = new Vec3d(points[i].X + x, points[i].Y + y, points[i].Z + z);
        return points;
    }

    private static List<(string Key, Vec3d[] Points)>? BuildPart(PartDefinition part, string installRoot)
    {
        var result = new List<(string Key, Vec3d[] Points)>();
        {
            if (PartMeshBounds.ModelPath(part, installRoot) is not { } path || !File.Exists(path))
                return null;
            ModelExtract? extract;
            try { extract = ModelExtractCache.ExtractFile(path); }
            catch { return null; }
            if (extract?.RootObject is null)
                return null;
            var variants = PartVariantsData.ReadPart(part);
            Func<string, bool>? defaultActive = variants is null && part.B9HiddenTransforms.Count == 0 ? null : name => PartVariantsData.IsObjectActive(part, null, name);
            if (FromModel(extract, part, defaultActive, installRoot) is { } points)
                result.Add((part.JoinKey, points));
            if (variants is not null)
                foreach (var option in variants.Options)
                {
                    if (option.GameObjects.Count == 0 || variants.SavedNameFor(option.Name) is not { } saved)
                        continue;
                    if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(part, saved, name), installRoot) is { } variantPoints)
                        result.Add((PartExtentKey.Of(part.JoinKey, saved), variantPoints));
                }
            // Plan 679: the points of the objects another B9 subtype shows (see PartMeshBounds.Build).
            foreach (var alt in B9PartSwitch.HiddenAlternatives(part))
            {
                var altKey = alt.B9ExtentKey;
                if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(alt, null, name), installRoot) is { } altPoints)
                    result.Add((PartExtentKey.Of(part.JoinKey, null, altKey), altPoints));
                if (variants is null)
                    continue;
                foreach (var option in variants.Options)
                {
                    if (option.GameObjects.Count == 0 || variants.SavedNameFor(option.Name) is not { } saved)
                        continue;
                    if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(alt, saved, name), installRoot) is { } altVariantPoints)
                        result.Add((PartExtentKey.Of(part.JoinKey, saved, altKey), altVariantPoints));
                }
            }
        }
        return result;
    }

    /// <summary>Plan 890: the points at the part's model scale, moved by the part's <c>MODEL</c> block position (<see cref="PartModelBlockPosition"/>).</summary>
    public static Vec3d[]? FromModel(ModelExtract extract, PartDefinition part, Func<string, bool>? objectActive = null, string? installRoot = null)
    {
        // Plan 1010: a part drawn from several MODEL blocks (or turned by its block's rotation line) rests on the points of all of them, each at its own placement.
        if (PartMeshBounds.BlockSet.Of(extract, part, installRoot) is { } blocks)
            return Points(blocks.ForEachVertex, objectActive, 1.0);
        var points = FromModel(extract, part.ModelScale, objectActive);
        var (x, y, z) = PartModelBlockPosition.Read(part);
        if (points is null || (x == 0 && y == 0 && z == 0))
            return points;
        for (var i = 0; i < points.Length; i++)
            points[i] = new Vec3d(points[i].X + x, points[i].Y + y, points[i].Z + z);
        return points;
    }

    /// <summary>The support points of a model's render meshes, scaled by <paramref name="modelScale"/> (null when it has none), one per direction of <see cref="Directions"/>, equal points merged.</summary>
    public static Vec3d[]? FromModel(ModelExtract extract, double modelScale, Func<string, bool>? objectActive = null)
    {
        Guard.ThrowIfNull(extract);
        return Points((active, visit) => PartMeshBounds.ForEachVertex(extract, active, visit), objectActive, modelScale);
    }

    /// <summary>The support points of a cloud of vertices (as <see cref="FromModel(ModelExtract, double, Func{string, bool}?)"/> gives for a model's), one per direction of <see cref="Directions"/>, equal points merged.</summary>
    public static Vec3d[]? FromVertices(IReadOnlyList<(double X, double Y, double Z)> vertices, double modelScale = 1.0)
    {
        Guard.ThrowIfNull(vertices);
        return Points((_, visit) =>
        {
            foreach (var (x, y, z) in vertices)
                visit(x, y, z);
        }, null, modelScale);
    }

    private static Vec3d[]? Points(Action<Func<string, bool>?, Action<double, double, double>> each, Func<string, bool>? objectActive, double modelScale)
    {
        var count = Directions.Count;
        var best = new double[count];
        var at = new (double X, double Y, double Z)[count];
        for (var i = 0; i < count; i++)
            best[i] = double.NegativeInfinity;
        var any = false;
        // Plan 1505: the direction table as plain arrays (no tuple copy per direction), and a vertex whose position was seen before is skipped: it gives the same dots, and a strict
        // greater-than keeps the first of equal vertices anyway, so the points are the ones the plain loop gives.
        var dx = DirectionX;
        var dy = DirectionY;
        var dz = DirectionZ;
        var seen = new HashSet<(double, double, double)>();
        var vx = new List<double>();
        var vy = new List<double>();
        var vz = new List<double>();
        each(objectActive, (x, y, z) =>
        {
            any = true;
            if (seen.Add((x, y, z)))
            {
                vx.Add(x);
                vy.Add(y);
                vz.Add(z);
            }
        });
        if (!any)
            return null;
        // The unique vertices are taken in blocks of BlockSize in their order, each with its bounding box. For a direction, a block whose box cannot reach the best dot so far (by more than a rounding margin)
        // holds no vertex that would replace it, so it is skipped whole; every other block is scanned vertex by vertex in order. The points are the ones the scan of every vertex gives.
        const int BlockSize = 32;
        const double Margin = 1e-9;
        var total = vx.Count;
        for (var start = 0; start < total; start += BlockSize)
        {
            var end = Math.Min(total, start + BlockSize);
            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
            double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;
            for (var k = start; k < end; k++)
            {
                if (vx[k] < minX) minX = vx[k];
                if (vx[k] > maxX) maxX = vx[k];
                if (vy[k] < minY) minY = vy[k];
                if (vy[k] > maxY) maxY = vy[k];
                if (vz[k] < minZ) minZ = vz[k];
                if (vz[k] > maxZ) maxZ = vz[k];
            }
            for (var i = 0; i < dx.Length; i++)
            {
                var ddx = dx[i];
                var ddy = dy[i];
                var ddz = dz[i];
                var bound = (ddx >= 0 ? ddx * maxX : ddx * minX) + (ddy >= 0 ? ddy * maxY : ddy * minY) + (ddz >= 0 ? ddz * maxZ : ddz * minZ);
                if (bound < best[i] - Margin)
                    continue;
                for (var k = start; k < end; k++)
                {
                    var dot = vx[k] * ddx + vy[k] * ddy + vz[k] * ddz;
                    if (dot > best[i])
                    {
                        best[i] = dot;
                        at[i] = (vx[k], vy[k], vz[k]);
                    }
                }
            }
        }
        var list = new List<Vec3d>(count);
        for (var i = 0; i < count; i++)
        {
            var p = new Vec3d(at[i].X * modelScale, at[i].Y * modelScale, at[i].Z * modelScale);
            var duplicate = false;
            foreach (var q in list)
                if (System.Math.Abs(q.X - p.X) < 1e-6 && System.Math.Abs(q.Y - p.Y) < 1e-6 && System.Math.Abs(q.Z - p.Z) < 1e-6)
                {
                    duplicate = true;
                    break;
                }
            if (!duplicate)
                list.Add(p);
        }
        return list.ToArray();
    }
}
