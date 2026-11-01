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
    public static IReadOnlyDictionary<string, Vec3d[]> Build(IReadOnlyList<PartDefinition> parts, string installRoot)
    {
        Guard.ThrowIfNull(parts);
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
            if (extract?.RootObject is null)
                continue;
            var variants = PartVariantsData.ReadPart(part);
            Func<string, bool>? defaultActive = variants is null && part.B9HiddenTransforms.Count == 0 ? null : name => PartVariantsData.IsObjectActive(part, null, name);
            if (FromModel(extract, part, defaultActive, installRoot) is { } points)
                result[part.JoinKey] = points;
            if (variants is not null)
                foreach (var option in variants.Options)
                {
                    if (option.GameObjects.Count == 0 || variants.SavedNameFor(option.Name) is not { } saved)
                        continue;
                    if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(part, saved, name), installRoot) is { } variantPoints)
                        result[PartExtentKey.Of(part.JoinKey, saved)] = variantPoints;
                }
            // Plan 679: the points of the objects another B9 subtype shows (see PartMeshBounds.Build).
            foreach (var alt in B9PartSwitch.HiddenAlternatives(part))
            {
                var altKey = alt.B9ExtentKey;
                if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(alt, null, name), installRoot) is { } altPoints)
                    result[PartExtentKey.Of(part.JoinKey, null, altKey)] = altPoints;
                if (variants is null)
                    continue;
                foreach (var option in variants.Options)
                {
                    if (option.GameObjects.Count == 0 || variants.SavedNameFor(option.Name) is not { } saved)
                        continue;
                    if (FromModel(extract, part, name => PartVariantsData.IsObjectActive(alt, saved, name), installRoot) is { } altVariantPoints)
                        result[PartExtentKey.Of(part.JoinKey, saved, altKey)] = altVariantPoints;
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

    private static Vec3d[]? Points(Action<Func<string, bool>?, Action<double, double, double>> each, Func<string, bool>? objectActive, double modelScale)
    {
        var count = Directions.Count;
        var best = new double[count];
        var at = new (double X, double Y, double Z)[count];
        for (var i = 0; i < count; i++)
            best[i] = double.NegativeInfinity;
        var any = false;
        each(objectActive, (x, y, z) =>
        {
            any = true;
            for (var i = 0; i < count; i++)
            {
                var d = Directions[i];
                var dot = x * d.X + y * d.Y + z * d.Z;
                if (dot > best[i])
                {
                    best[i] = dot;
                    at[i] = (x, y, z);
                }
            }
        });
        if (!any)
            return null;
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
