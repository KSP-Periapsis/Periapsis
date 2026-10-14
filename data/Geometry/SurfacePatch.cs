// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// Shared-vertex lat/lon (east/north) grid for close-range terrain (plan 014).
/// Engine-agnostic: positions, UVs, elevations, and triangle indices only.
///
/// Unlike <see cref="Quadsphere"/>, adjacent quads share corner vertices — a local
/// patch does not wrap the antimeridian, so the unique-vert UV trick is unnecessary.
/// Positions use the same Y-up convention as <see cref="Quadsphere"/> (Y north,
/// longitude <c>atan2(X, Z)</c>) so a Unity consumer can parent the mesh to the
/// body's spin transform without a second axis swap.
///
/// Vertex spacing at the centre is <c>2 × halfExtentMetres / quadsPerSide</c>
/// (full side length divided by the quad count). Elevation is applied only through
/// the callback; the generator does not filter or average samples.
/// </summary>
public static class SurfacePatch
{
    /// <summary>Shared-vertex mesh arrays. Triangle indices address <see cref="Positions"/>.</summary>
    public readonly struct MeshData
    {
        public Vec3d[] Positions { get; }
        public (double U, double V)[] Uvs { get; }
        public int[] Triangles { get; }
        public double[] ElevationsMetres { get; }

        public MeshData(Vec3d[] positions, (double, double)[] uvs, int[] triangles, double[] elevationsMetres)
        {
            Positions = positions;
            Uvs = uvs;
            Triangles = triangles;
            ElevationsMetres = elevationsMetres;
        }
    }

    /// <summary>
    /// Build an <paramref name="quadsPerSide"/> × <paramref name="quadsPerSide"/> quad grid
    /// centred on <paramref name="centreLatitudeRadians"/> /
    /// <paramref name="centreLongitudeRadians"/> (elevation-map convention).
    /// </summary>
    /// <param name="outwardBiasMetres">Extra radius added after elevation, so stacked rings
    /// and the globe do not z-fight. Not a decoded physical offset.</param>
    public static MeshData Generate(
        double centreLatitudeRadians,
        double centreLongitudeRadians,
        double halfExtentMetres,
        int quadsPerSide,
        double bodyRadiusMetres,
        Func<double, double, double>? elevationMetresSampler = null,
        double baseRadius = 0.5,
        double displacementScale = 1.0,
        double outwardBiasMetres = 0.0)
    {
        if (quadsPerSide < 1)
            throw new ArgumentOutOfRangeException(nameof(quadsPerSide), "must be at least 1");
        if (halfExtentMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(halfExtentMetres), "must be positive");
        if (bodyRadiusMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadiusMetres), "must be positive");
        if (baseRadius <= 0)
            throw new ArgumentOutOfRangeException(nameof(baseRadius), "must be positive");

        int vertsPerSide = quadsPerSide + 1;
        int vertCount = vertsPerSide * vertsPerSide;
        var positions = new Vec3d[vertCount];
        var uvs = new (double, double)[vertCount];
        var elevations = new double[vertCount];
        var lats = new double[vertCount];
        var lons = new double[vertCount];

        double spacing = 2.0 * halfExtentMetres / quadsPerSide;
        double cosCentre = Math.Cos(centreLatitudeRadians);
        if (Math.Abs(cosCentre) < 1e-6)
            cosCentre = cosCentre < 0 ? -1e-6 : 1e-6;

        for (int j = 0; j < vertsPerSide; j++)
        {
            double north = -halfExtentMetres + j * spacing;
            for (int i = 0; i < vertsPerSide; i++)
            {
                double east = -halfExtentMetres + i * spacing;
                double lat = centreLatitudeRadians + north / bodyRadiusMetres;
                lat = Math.Clamp(lat, -Math.PI / 2, Math.PI / 2);
                double lon = centreLongitudeRadians + east / (bodyRadiusMetres * cosCentre);
                lon = WrapLongitude(lon);

                int index = j * vertsPerSide + i;
                lats[index] = lat;
                lons[index] = lon;

                double elevation = 0.0;
                if (elevationMetresSampler != null)
                    elevation = elevationMetresSampler(lat, lon);
                elevations[index] = elevation;

                double radius = baseRadius;
                if (bodyRadiusMetres > 0)
                {
                    radius = baseRadius * (1.0 +
                        (elevation + outwardBiasMetres) / bodyRadiusMetres * displacementScale);
                }

                double cosLat = Math.Cos(lat);
                double sinLat = Math.Sin(lat);
                // Y-up, lon = atan2(X, Z) — same as Quadsphere.
                double x = cosLat * Math.Sin(lon) * radius;
                double y = sinLat * radius;
                double z = cosLat * Math.Cos(lon) * radius;
                positions[index] = new Vec3d(x, y, z);

                double unwrapped = UnwrapLongitude(lon, centreLongitudeRadians);
                uvs[index] = EquirectUv(lat, unwrapped);
            }
        }

        var triangles = new List<int>(quadsPerSide * quadsPerSide * 6);
        for (int j = 0; j < quadsPerSide; j++)
        {
            for (int i = 0; i < quadsPerSide; i++)
            {
                int i00 = j * vertsPerSide + i;
                int i10 = j * vertsPerSide + (i + 1);
                int i01 = (j + 1) * vertsPerSide + i;
                int i11 = (j + 1) * vertsPerSide + (i + 1);
                EmitTriangle(positions, triangles, i00, i10, i01);
                EmitTriangle(positions, triangles, i10, i11, i01);
            }
        }

        return new MeshData(positions, uvs, triangles.ToArray(), elevations);
    }

    private static void EmitTriangle(Vec3d[] positions, List<int> triangles, int a, int b, int c)
    {
        var p0 = positions[a];
        var p1 = positions[b];
        var p2 = positions[c];
        var outward = p0 + p1 + p2;
        var faceNormal = (p1 - p0).Cross(p2 - p0);
        // Same sidedness as Quadsphere.EmitTriangle: Unity is counter-clockwise from outside.
        if (faceNormal.Dot(outward) < 0)
            (b, c) = (c, b);

        triangles.Add(a);
        triangles.Add(b);
        triangles.Add(c);
    }

    private static (double U, double V) EquirectUv(double lat, double lon)
    {
        return (EquirectMap.U(lon), EquirectMap.V(lat));
    }

    private static double WrapLongitude(double lon)
    {
        while (lon > Math.PI)
            lon -= 2.0 * Math.PI;
        while (lon < -Math.PI)
            lon += 2.0 * Math.PI;
        return lon;
    }

    private static double UnwrapLongitude(double lon, double reference)
    {
        double diff = lon - reference;
        while (diff > Math.PI)
        {
            lon -= 2.0 * Math.PI;
            diff -= 2.0 * Math.PI;
        }
        while (diff < -Math.PI)
        {
            lon += 2.0 * Math.PI;
            diff += 2.0 * Math.PI;
        }
        return lon;
    }
}
