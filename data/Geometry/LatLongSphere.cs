// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// Latitude-longitude sphere mesh with equirectangular UVs (plan 059 Block A).
/// Replaces Unity's built-in primitive sphere as the far-globe mesh so its UV layout
/// matches <see cref="Quadsphere.EquirectUv"/> and the terrain sampler — the primitive
/// sphere's own UV unwrap does not follow the project's convention, which caused the
/// far globe to appear mirrored and rotated relative to the close terrain.
///
/// Y-up, the same axes as <see cref="Quadsphere"/> and the terrain chunks, which are Unity's own:
/// uploaded as-is, no axis swap (a swap would tip the pole onto Unity Z and mirror the winding).
///
/// Structure:
/// <list type="bullet">
///   <item>(<paramref name="rings"/>+1) latitude rows from south pole (ring 0) to north pole (ring <paramref name="rings"/>).</list>
///   <item>(<paramref name="segments"/>+1) longitude columns per row; column 0 and column <paramref name="segments"/>
///         occupy the same position but carry different U values (0 and 1) so the texture does not smear across the antimeridian.</item>
///   <item>Pole fans: each segment gets its own pole vertex with U at the segment centre, avoiding the
///         pinch artefact a single shared pole vertex would produce.</item>
///   <item>Radial normals; analytic east tangents (∂position/∂longitude, normalised).</item>
/// </list>
/// </summary>
public static class LatLongSphere
{
    public readonly struct MeshData
    {
        public Vec3d[] Positions { get; }
        public (double U, double V)[] Uvs { get; }
        public Vec3d[] Normals { get; }
        /// <summary>Analytic east tangent per vertex (∂pos/∂lon, normalised). Parallel to <see cref="Positions"/>.</summary>
        public Vec3d[] Tangents { get; }
        public int[] Triangles { get; }

        public MeshData(Vec3d[] positions, (double, double)[] uvs, Vec3d[] normals, Vec3d[] tangents, int[] triangles)
        {
            Positions = positions;
            Uvs = uvs;
            Normals = normals;
            Tangents = tangents;
            Triangles = triangles;
        }
    }

    /// <summary>
    /// Generate the mesh.
    /// </summary>
    /// <param name="segments">Longitude divisions (around the equator). Must be ≥ 3.</param>
    /// <param name="rings">Latitude divisions (pole to pole). Must be ≥ 2.</param>
    /// <param name="radius">Sphere radius. Default 0.5 matches the existing body-mesh convention.</param>
    public static MeshData Generate(int segments, int rings, double radius = 0.5)
    {
        if (segments < 3)
            throw new ArgumentOutOfRangeException(nameof(segments), "must be at least 3");
        if (rings < 2)
            throw new ArgumentOutOfRangeException(nameof(rings), "must be at least 2");
        if (radius <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius), "must be positive");

        var positions = new List<Vec3d>();
        var uvs = new List<(double, double)>();
        var normals = new List<Vec3d>();
        var tangents = new List<Vec3d>();
        var triangles = new List<int>();

        // Grid vertex index by [ring, segment]. Ring 0 = south pole, ring rings = north pole.
        var gridIndex = new int[rings + 1, segments + 1];

        // Body rings (ring 1 through rings-1): regular grid vertices.
        for (int ring = 1; ring < rings; ring++)
        {
            double lat = -Math.PI / 2.0 + Math.PI * ring / rings;
            double cosLat = Math.Cos(lat);
            double sinLat = Math.Sin(lat);

            for (int seg = 0; seg <= segments; seg++)
            {
                double lon = -Math.PI + 2.0 * Math.PI * seg / segments;
                double cosLon = Math.Cos(lon);
                double sinLon = Math.Sin(lon);

                var pos = new Vec3d(radius * cosLat * sinLon, radius * sinLat, radius * cosLat * cosLon);
                var normal = new Vec3d(cosLat * sinLon, sinLat, cosLat * cosLon);
                var tangent = new Vec3d(cosLon, 0, -sinLon);

                // EquirectMap, not seg/segments: the seam columns (lon ±π) then carry u that
                // differ by exactly 1, which a repeating texture joins without a smear.
                double u = EquirectMap.U(lon);
                double v = EquirectMap.V(lat);

                gridIndex[ring, seg] = positions.Count;
                positions.Add(pos);
                uvs.Add((u, v));
                normals.Add(normal);
                tangents.Add(tangent);
            }
        }

        // South pole fan vertices (one per segment, U at segment centre).
        var southPoleIndices = new int[segments];
        for (int seg = 0; seg < segments; seg++)
        {
            double uCentre = EquirectMap.U(-Math.PI + 2.0 * Math.PI * (seg + 0.5) / segments);
            southPoleIndices[seg] = positions.Count;
            positions.Add(new Vec3d(0, -radius, 0));
            uvs.Add((uCentre, 0.0));
            normals.Add(new Vec3d(0, -1, 0));
            tangents.Add(new Vec3d(1, 0, 0));
        }

        // North pole fan vertices (one per segment, U at segment centre).
        var northPoleIndices = new int[segments];
        for (int seg = 0; seg < segments; seg++)
        {
            double uCentre = EquirectMap.U(-Math.PI + 2.0 * Math.PI * (seg + 0.5) / segments);
            northPoleIndices[seg] = positions.Count;
            positions.Add(new Vec3d(0, radius, 0));
            uvs.Add((uCentre, 1.0));
            normals.Add(new Vec3d(0, 1, 0));
            tangents.Add(new Vec3d(1, 0, 0));
        }

        // Body quads: rings 1..rings-1 form (rings-2) bands of segments quads each.
        for (int ring = 1; ring < rings - 1; ring++)
        {
            for (int seg = 0; seg < segments; seg++)
            {
                int i00 = gridIndex[ring, seg];
                int i10 = gridIndex[ring, seg + 1];
                int i01 = gridIndex[ring + 1, seg];
                int i11 = gridIndex[ring + 1, seg + 1];

                // Winding: outward-facing under Unity's counter-clockwise-from-outside convention
                // (verified against Quadsphere.EmitTriangle — same convention).
                triangles.Add(i00);
                triangles.Add(i10);
                triangles.Add(i01);

                triangles.Add(i10);
                triangles.Add(i11);
                triangles.Add(i01);
            }
        }

        // Winding convention (as Quadsphere/TerrainChunk): (p1 − p0) × (p2 − p0) points outward.
        // Fans use column seg + 1, not (seg + 1) % segments: the last segment must end on the
        // duplicated seam column (u = 1), or its triangle spans the whole texture.
        // South pole fan: ring 1 → south pole vertices.
        for (int seg = 0; seg < segments; seg++)
        {
            int a = gridIndex[1, seg];
            int b = gridIndex[1, seg + 1];
            int pole = southPoleIndices[seg];

            // Winding for outward-facing at -Y: (ringA, pole, ringB).
            triangles.Add(a);
            triangles.Add(pole);
            triangles.Add(b);
        }

        // North pole fan: ring (rings-1) → north pole vertices.
        for (int seg = 0; seg < segments; seg++)
        {
            int a = gridIndex[rings - 1, seg];
            int b = gridIndex[rings - 1, seg + 1];
            int pole = northPoleIndices[seg];

            // Winding for outward-facing at +Y: (ringA, ringB, pole). (Was (a, pole, b): inward, so
            // the north cap was culled.)
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(pole);
        }

        return new MeshData(
            positions.ToArray(),
            uvs.ToArray(),
            normals.ToArray(),
            tangents.ToArray(),
            triangles.ToArray());
    }
}
