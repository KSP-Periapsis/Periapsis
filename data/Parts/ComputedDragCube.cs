// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 629 [H]: a drag cube for a part that the install's <c>PartDatabase.cfg</c> has none for (every part of a third-party folder: the file is written by the original game, which has not seen the part).
/// The stored cube's fields are known (<see cref="DragCube"/>: per face an area, a coefficient and a length, then the bounds' centre and extent); how the original measured them is not, so this is a
/// method of our own that fills the same fields, and its numbers are not the original's.
/// <list type="number">
/// <item>The model's render meshes (the walk of <see cref="PartMeshBounds"/>, so the bounds are the same box a stored cube's centre and extent hold) are drawn, as triangles, orthographically along each of the three axes into a
/// square-pixel grid of <see cref="Resolution"/> pixels on the longer side of the face.</item>
/// <item>A face's <b>area</b> is the covered pixels times the pixel area: the silhouette seen along that axis, the same from both sides.</item>
/// <item>A face's <b>coefficient</b> is the mean over those pixels of the squared cosine between the surface normal of the nearest triangle (the one the flow meets first, nearest the side the face is on) and the axis:
/// 1 for a flat end, less for a rounded or pointed one (Newtonian impact: the pressure on a surface goes with the square of the cosine of its angle to the flow). It is then mapped by
/// <see cref="CoefficientOffset"/> and <see cref="CoefficientSlope"/> (a fit against the stock cubes, <c>ModAssets629Tests</c>) and kept in (0, 1].</item>
/// <item>A face's <b>length</b> is the part's extent along the axis (the stored value is of unestablished meaning, <c>docs/09</c> section 1.5.1; the extent is the same order and scales with the part).</item>
/// </list>
/// A part the method cannot draw (no render mesh) gets no cube; the mesh box path of plan 490 still gives it a box.
/// </summary>
public static class ComputedDragCube
{
    /// <summary>The label the cube carries (the sampler's default label, so the cube is chosen without a variant).</summary>
    public const string Label = "Default";

    /// <summary>Pixels on the longer side of the grid a face is drawn into.</summary>
    public const int Resolution = 96;

    /// <summary>The fit of the coefficient: <c>stored ~ offset + slope * Newtonian</c>, set from the stock cubes (see the type remarks).</summary>
    public const double CoefficientOffset = 0.29;

    /// <summary>The slope of the coefficient fit (stock, 293 parts and 1640 faces: stored = 0.293 + 0.722 * computed, R^2 0.66).</summary>
    public const double CoefficientSlope = 0.72;

    /// <summary>Plan 890: the cube at the part's model scale, its centre moved by the part's <c>MODEL</c> block position (<see cref="PartModelBlockPosition"/>); faces are unchanged by a move.</summary>
    public static DragCube? FromModel(ModelExtract extract, PartDefinition part, Func<string, bool>? objectActive = null, string? installRoot = null)
    {
        // Plan 1010: a part drawn from several MODEL blocks (or turned by its block's rotation line) is one cube over all of them, each at its own placement.
        if (PartMeshBounds.BlockSet.Of(extract, part, installRoot) is { } blocks)
            return Compute(blocks.ForEachTriangle, objectActive, 1.0);
        var cube = FromModel(extract, part.ModelScale, objectActive);
        var (x, y, z) = PartModelBlockPosition.Read(part);
        if (cube is null || (x == 0 && y == 0 && z == 0))
            return cube;
        return new DragCube(cube.Label, cube.Faces, new Vec3d(cube.Centre.X + x, cube.Centre.Y + y, cube.Centre.Z + z), cube.Extent);
    }

    /// <summary>The cube of a model (null when it has no render mesh or no volume), scaled by <paramref name="modelScale"/>; <paramref name="objectActive"/> as in <see cref="PartMeshBounds.FromModel"/>.</summary>
    public static DragCube? FromModel(ModelExtract extract, double modelScale, Func<string, bool>? objectActive = null)
    {
        Guard.ThrowIfNull(extract);
        return Compute((active, visit) => PartMeshBounds.ForEachTriangle(extract, active, visit), objectActive, modelScale);
    }

    private static DragCube? Compute(
        Action<Func<string, bool>?, Action<(double X, double Y, double Z), (double X, double Y, double Z), (double X, double Y, double Z)>> each,
        Func<string, bool>? objectActive, double modelScale)
    {
        // Plan 1505: the triangles are kept in one flat array (nine doubles each), not one array per triangle (a modded install's models hold millions in all, and the arrays were most of the cost).
        var triangles = new double[9 * 1024];
        var count = 0;
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        each(objectActive, (a, b, c) =>
        {
            if ((count + 1) * 9 > triangles.Length)
                Array.Resize(ref triangles, triangles.Length * 2);
            var t = triangles;
            var o = count * 9;
            t[o] = a.X * modelScale; t[o + 1] = a.Y * modelScale; t[o + 2] = a.Z * modelScale;
            t[o + 3] = b.X * modelScale; t[o + 4] = b.Y * modelScale; t[o + 5] = b.Z * modelScale;
            t[o + 6] = c.X * modelScale; t[o + 7] = c.Y * modelScale; t[o + 8] = c.Z * modelScale;
            for (var i = o; i < o + 9; i += 3)
            {
                if (t[i] < minX) minX = t[i];
                if (t[i] > maxX) maxX = t[i];
                if (t[i + 1] < minY) minY = t[i + 1];
                if (t[i + 1] > maxY) maxY = t[i + 1];
                if (t[i + 2] < minZ) minZ = t[i + 2];
                if (t[i + 2] > maxZ) maxZ = t[i + 2];
            }
            count++;
        });
        if (count == 0)
            return null;
        var min = new[] { minX, minY, minZ };
        var max = new[] { maxX, maxY, maxZ };
        var extent = new[] { maxX - minX, maxY - minY, maxZ - minZ };
        if (extent.Any(e => e <= 1e-6))
            return null;

        var faces = new DragCubeFace[6];
        for (var axis = 0; axis < 3; axis++)
        {
            var (area, plus, minus) = Project(triangles, count, axis, min, max);
            faces[axis * 2] = new DragCubeFace(area, Map(plus), extent[axis]);
            faces[axis * 2 + 1] = new DragCubeFace(area, Map(minus), extent[axis]);
        }
        return new DragCube(Label, faces,
            new Vec3d((minX + maxX) * 0.5, (minY + maxY) * 0.5, (minZ + maxZ) * 0.5),
            new Vec3d(extent[0], extent[1], extent[2]));
    }

    /// <summary>
    /// Plan 629: the table of the install's stored cubes with a computed cube added for every part of a folder other than the stock ones (<c>Squad/</c>, <c>SquadExpansion/</c>) that has neither a stored
    /// cube (<paramref name="stored"/>, joined by <see cref="PartDefinition.JoinKey"/>) nor an inline <c>DRAG_CUBE</c> node. The stock parts the table lacks (procedural engines, plates) are left to the mesh boxes of plan 490, as before.
    /// A part whose model is missing or unreadable gets none. <paramref name="added"/> lists the part names that got one.
    /// </summary>
    public static DragCubeSet AddForModParts(DragCubeSet stored, IReadOnlyList<PartDefinition> parts, string installRoot, List<string>? added = null)
    {
        Guard.ThrowIfNull(stored);
        Guard.ThrowIfNull(parts);
        var have = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in stored.Parts)
        {
            var slash = p.Url.LastIndexOf('/');
            have.Add((slash >= 0 ? p.Url[(slash + 1)..] : p.Url).Replace('.', '_'));
        }
        // Plan 1505: each part's cube is rasterised on its own (a modded install has thousands; one core took 25 s), so the parts run on all cores and their entries are joined in part order,
        // which is the order, and the table, the serial loop made.
        var wanted = new List<PartDefinition>();
        foreach (var part in parts)
            if (IsModPart(part) && !have.Contains(part.JoinKey) && part.TryGetDragCubes() is not { Count: > 0 })
                wanted.Add(part);
        var perPart = new List<PartDragCubes>?[wanted.Count];
        System.Threading.Tasks.Parallel.For(0, wanted.Count, i => perPart[i] = CubesOfPart(wanted[i], installRoot));
        var extra = new List<PartDragCubes>();
        for (var i = 0; i < wanted.Count; i++)
            if (perPart[i] is { } entries)
            {
                extra.AddRange(entries);
                added?.Add(wanted[i].Name);
            }
        return extra.Count == 0 ? stored : new DragCubeSet(stored.Parts.Concat(extra).ToList(), stored.TotalCubeLines, stored.Rejections);
    }

    /// <summary>The part's entry (first) and the entries of the objects its other B9 subtypes show, or null when its model is missing or does not give a cube.</summary>
    private static List<PartDragCubes>? CubesOfPart(PartDefinition part, string installRoot)
    {
        if (PartMeshBounds.ModelPath(part, installRoot) is not { } path || !File.Exists(path))
            return null;
        try
        {
            var extract = ModelExtractCache.ExtractFile(path);
            var variants = PartVariantsData.ReadPart(part);
            Func<string, bool>? active = variants is null && part.B9HiddenTransforms.Count == 0 ? null : name => PartVariantsData.IsObjectActive(part, null, name);
            if (extract is null || FromModel(extract, part, active, installRoot) is not { } cube)
                return null;
            var folder = part.SourceNode.SourceFile is { } s && s.LastIndexOf('/') > 0 ? s[..s.LastIndexOf('/')] : "Computed";
            var entries = new List<PartDragCubes> { new(folder + "/" + part.Name, new[] { cube }) };
            // Plan 679: the cube of the objects another B9 subtype shows, an entry of its own beside the part's (the aero sampler tries the part name joined to the B9 key first).
            try
            {
                foreach (var alt in B9PartSwitch.HiddenAlternatives(part))
                    if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(alt, null, name), installRoot) is { } altCube)
                        entries.Add(new PartDragCubes(folder + "/" + part.Name + "~" + alt.B9ExtentKey, new[] { altCube }));
            }
            catch (Exception)
            {
                // the part's own cube was made; the alternatives that did not read keep the part's
            }
            return entries;
        }
        catch (Exception)
        {
            // a model that does not read keeps the mesh-box path (and no drag), as a part without a cube did before
            return null;
        }
    }

    /// <summary>True when the part's config sits in a top-level folder other than <c>Squad</c> and <c>SquadExpansion</c> (a part read from text has no file and counts as stock).</summary>
    public static bool IsModPart(PartDefinition part) =>
        part.SourceNode.SourceFile is { } file && file.IndexOf('/') > 0
        && !file.StartsWith("Squad/", StringComparison.OrdinalIgnoreCase) && !file.StartsWith("SquadExpansion/", StringComparison.OrdinalIgnoreCase);

    private static double Map(double newtonian)
    {
        var c = CoefficientOffset + CoefficientSlope * newtonian;
        return c < 0.05 ? 0.05 : c > 1 ? 1 : c;
    }

    /// <summary>The silhouette area along <paramref name="axis"/> and the Newtonian coefficient seen from its + side and its - side.</summary>
    private static (double Area, double Plus, double Minus) Project(double[] triangles, int count, int axis, double[] min, double[] max)
    {
        var u = (axis + 1) % 3;
        var v = (axis + 2) % 3;
        var eu = max[u] - min[u];
        var ev = max[v] - min[v];
        var pixel = System.Math.Max(eu, ev) / Resolution;
        var nu = System.Math.Max(1, (int)System.Math.Ceiling(eu / pixel));
        var nv = System.Math.Max(1, (int)System.Math.Ceiling(ev / pixel));
        var best = new double[nu * nv * 2];
        var cos2 = new double[nu * nv * 2];
        var seen = new bool[nu * nv * 2];
        // Layout: [pixel * 2 + 0] is the + side (the nearest surface has the largest coordinate along the axis), [pixel * 2 + 1] the - side (the smallest).
        for (var i = 0; i < best.Length; i += 2)
        {
            best[i] = double.NegativeInfinity;
            best[i + 1] = double.PositiveInfinity;
        }

        for (var ti = 0; ti < count; ti++)
        {
            var t = new ReadOnlySpan<double>(triangles, ti * 9, 9);
            double au = t[u], av = t[v], aw = t[axis];
            double bu = t[3 + u], bv = t[3 + v], bw = t[3 + axis];
            double cu = t[6 + u], cv = t[6 + v], cw = t[6 + axis];
            var det = (bv - cv) * (au - cu) + (cu - bu) * (av - cv);
            if (System.Math.Abs(det) < 1e-18)
                continue; // edge-on along this axis: no area
            // Normal of the triangle and its squared cosine with the axis, from the cross product of two edges.
            double e10 = t[3] - t[0], e11 = t[4] - t[1], e12 = t[5] - t[2];
            double e20 = t[6] - t[0], e21 = t[7] - t[1], e22 = t[8] - t[2];
            var nx = e11 * e22 - e12 * e21;
            var ny = e12 * e20 - e10 * e22;
            var nz = e10 * e21 - e11 * e20;
            var len2 = nx * nx + ny * ny + nz * nz;
            if (len2 <= 0)
                continue;
            var along = axis == 0 ? nx : axis == 1 ? ny : nz;
            var c2 = along * along / len2;

            var minU = System.Math.Min(au, System.Math.Min(bu, cu));
            var maxU = System.Math.Max(au, System.Math.Max(bu, cu));
            var minV = System.Math.Min(av, System.Math.Min(bv, cv));
            var maxV = System.Math.Max(av, System.Math.Max(bv, cv));
            var i0 = System.Math.Max(0, (int)System.Math.Floor((minU - min[u]) / pixel));
            var i1 = System.Math.Min(nu - 1, (int)System.Math.Floor((maxU - min[u]) / pixel));
            var j0 = System.Math.Max(0, (int)System.Math.Floor((minV - min[v]) / pixel));
            var j1 = System.Math.Min(nv - 1, (int)System.Math.Floor((maxV - min[v]) / pixel));
            for (var j = j0; j <= j1; j++)
            {
                var pv = min[v] + (j + 0.5) * pixel;
                for (var i = i0; i <= i1; i++)
                {
                    var pu = min[u] + (i + 0.5) * pixel;
                    var l1 = ((bv - cv) * (pu - cu) + (cu - bu) * (pv - cv)) / det;
                    var l2 = ((cv - av) * (pu - cu) + (au - cu) * (pv - cv)) / det;
                    var l3 = 1 - l1 - l2;
                    if (l1 < -1e-9 || l2 < -1e-9 || l3 < -1e-9)
                        continue;
                    var w = l1 * aw + l2 * bw + l3 * cw;
                    var k = (j * nu + i) * 2;
                    seen[k] = true;
                    if (w > best[k])
                    {
                        best[k] = w;
                        cos2[k] = c2;
                    }
                    if (w < best[k + 1])
                    {
                        best[k + 1] = w;
                        cos2[k + 1] = c2;
                    }
                }
            }
        }

        var covered = 0;
        double plusSum = 0, minusSum = 0;
        for (var k = 0; k < best.Length; k += 2)
        {
            if (!seen[k])
                continue;
            covered++;
            plusSum += cos2[k];
            minusSum += cos2[k + 1];
        }
        if (covered == 0)
            return (0, 0, 0);
        return (covered * pixel * pixel, plusSum / covered, minusSum / covered);
    }
}
