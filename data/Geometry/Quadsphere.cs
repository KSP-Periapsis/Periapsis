namespace Periapsis.Data.Geometry;

/// <summary>
/// Minimal engine-agnostic 3D vector. Periapsis.Data must not depend on UnityEngine or
/// Periapsis.Sim types (dependency direction is sim/ -&gt; data/, never the reverse), so this mesh
/// generator returns plain arrays of this type rather than an engine vector.
/// </summary>
public readonly struct Vec3d
{
    public double X { get; }
    public double Y { get; }
    public double Z { get; }

    public Vec3d(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public static Vec3d operator +(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3d operator -(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3d operator *(Vec3d v, double s) => new(v.X * s, v.Y * s, v.Z * s);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public Vec3d Normalized()
    {
        var len = Length;
        return len > 1e-12 ? new Vec3d(X / len, Y / len, Z / len) : new Vec3d(0, 0, 0);
    }

    public double Dot(Vec3d other) => X * other.X + Y * other.Y + Z * other.Z;

    public Vec3d Cross(Vec3d other) => new(
        Y * other.Z - Z * other.Y,
        Z * other.X - X * other.Z,
        X * other.Y - Y * other.X);
}

/// <summary>
/// Generates a cube-projected sphere mesh (plan 006 Milestone 2): six faces, each an
/// <c>subdivisions × subdivisions</c> grid of quads, projected onto a sphere and optionally
/// displaced by an elevation sampler. Static geometry only — no LOD, no streaming (Milestone 3).
///
/// UVs are equirectangular, with north pole at V=1 and longitude mirrored relative to the
/// right-handed formula that derives it (both verified against a real render — see
/// <see cref="EquirectUv"/>'s remarks, which also cover why Unity's left-handedness already
/// required an analogous fix for triangle winding). Note this U/V convention is <b>not</b>
/// necessarily shared with <c>BodyElevationSampler</c>, which indexes a raw byte payload directly
/// rather than going through Unity's texture/UV pipeline — see <see cref="EquirectUv"/>'s remarks
/// for why that's a separate, still-open question.
///
/// <b>Every triangle gets its own three unique vertices — nothing is shared, anywhere,
/// including within a single face's own grid.</b> That is deliberate, not an oversight: an
/// equirectangular UV wraps at the antimeridian, and a naive shared-vertex grid would either
/// crack at that seam or (for the two pole faces, which span the *entire* longitude range around
/// their own perimeter) produce nonsense UVs for any vertex shared between triangles on opposite
/// sides of the wrap. Instead, each triangle's own three longitudes are unwrapped relative to that
/// triangle's first vertex (<see cref="UnwrapLongitude"/>) before computing UV, which is correct
/// for any triangle small enough that its own angular span is under half a turn — true here for
/// any reasonable subdivision count, including the pole faces. The cost is a fully "flat" (fully
/// duplicated, non-indexed-in-the-sharing sense) mesh: 6 × subdivisions² × 2 triangles × 3
/// vertices, several times the ~25k a shared-vertex mesh would use at the same subdivision count.
/// Accepted for Milestone 2, which explicitly deprioritises mesh economy ("still one mesh per
/// body, still no streaming, still no LOD"); shared vertices (with seam-only duplication, or a
/// per-patch scheme that sidesteps the whole problem) belong to Milestone 3.
/// </summary>
public static class Quadsphere
{
    public readonly struct MeshData
    {
        /// <summary>Vertex positions, in the same units as <paramref name="baseRadius"/> was given.</summary>
        public Vec3d[] Positions { get; }

        /// <summary>Per-vertex UV, parallel to <see cref="Positions"/>. U may fall slightly outside
        /// [0,1] at an unwrapped seam — this is intentional (see class remarks) and relies on the
        /// consuming texture's wrap mode being Repeat in U, exactly as BodyHeightMapLoader/
        /// BodyTextureLoader already set it.</summary>
        public (double U, double V)[] Uvs { get; }

        /// <summary>Triangle indices into <see cref="Positions"/>/<see cref="Uvs"/>. Always exactly
        /// 3 per triangle and, because nothing is shared, always equal in length to
        /// <see cref="Positions"/>.</summary>
        public int[] Triangles { get; }

        /// <summary>Raw elevation in metres at each vertex, parallel to <see cref="Positions"/>.
        /// This is the un-exaggerated, un-scaled elevation sampled at each vertex — the same value
        /// `Generate` computed before dividing by <paramref name="trueBodyRadiusMetres"/> and
        /// multiplying by <paramref name="displacementScale"/> to compute the displaced radius.
        /// When <paramref name="elevationMetresSampler"/> is null, every entry is exactly 0.0,
        /// mirroring how the radius itself falls back to <paramref name="baseRadius"/> in that case.
        /// (Plan 009 Block A: used to feed terrain-colour and water-surface shading.)</summary>
        public double[] ElevationsMetres { get; }

        public MeshData(Vec3d[] positions, (double, double)[] uvs, int[] triangles, double[] elevationsMetres)
        {
            Positions = positions;
            Uvs = uvs;
            Triangles = triangles;
            ElevationsMetres = elevationsMetres;
        }
    }

    private readonly struct Face
    {
        public readonly Vec3d Normal;
        public readonly Vec3d U;
        public readonly Vec3d V;

        public Face(Vec3d normal, Vec3d u, Vec3d v)
        {
            Normal = normal;
            U = u;
            V = v;
        }
    }

    // Six cube faces as (normal, U-tangent, V-tangent). These don't need to produce
    // consistently-wound triangles on their own — EmitTriangle self-corrects winding per
    // triangle — they only need to tile the cube, which any such basis choice does.
    private static readonly Face[] Faces =
    {
        new(new Vec3d(1, 0, 0), new Vec3d(0, 0, -1), new Vec3d(0, 1, 0)),  // +X
        new(new Vec3d(-1, 0, 0), new Vec3d(0, 0, 1), new Vec3d(0, 1, 0)),  // -X
        new(new Vec3d(0, 1, 0), new Vec3d(1, 0, 0), new Vec3d(0, 0, -1)),  // +Y (north pole)
        new(new Vec3d(0, -1, 0), new Vec3d(1, 0, 0), new Vec3d(0, 0, 1)),  // -Y (south pole)
        new(new Vec3d(0, 0, 1), new Vec3d(1, 0, 0), new Vec3d(0, 1, 0)),   // +Z
        new(new Vec3d(0, 0, -1), new Vec3d(-1, 0, 0), new Vec3d(0, 1, 0)), // -Z
    };

    /// <summary>
    /// Generate the mesh. With no elevation sampler, every vertex sits exactly at
    /// <paramref name="baseRadius"/> from the origin (a plain sphere). With one, each vertex's
    /// radius becomes <c>baseRadius * (1 + elevationMetres / trueBodyRadiusMetres * displacementScale)</c>
    /// — dimensionless, same reasoning as BodyRenderer.ComputeHeightGradientScale (plan 006 step 5):
    /// a ratio of two lengths doesn't care what unit either was measured in, so it applies whether
    /// <paramref name="baseRadius"/> is Unity's 0.5-radius primitive-sphere convention or anything
    /// else, as long as <paramref name="trueBodyRadiusMetres"/> is that same body's radius in
    /// metres. <paramref name="displacementScale"/> is an exaggeration knob, not a decoded value —
    /// plan 006 §4's elevation formula is itself already an independently-designed engineering
    /// choice, not decoded data, and this inherits that.
    /// </summary>
    /// <param name="subdivisions">Quads per cube-face edge. The plan's estimate (~64) gives
    /// 6×64×64×2×3 ≈ 147,456 vertices at the fully-flat cost described in the class remarks.</param>
    /// <param name="baseRadius">Sphere radius with no elevation applied.</param>
    /// <param name="elevationMetresSampler">(latitudeRadians, longitudeRadians) → elevation in
    /// metres, or null for an undisplaced sphere. Latitude/longitude use this generator's own
    /// convention (see class remarks) — a caller bridging to a body-fixed frame (e.g.
    /// BodyElevationSampler) must use the same convention this method computes UV with, since both
    /// are derived from the same per-vertex lat/lon here.</param>
    /// <param name="trueBodyRadiusMetres">The body's real radius, for the dimensionless ratio above.
    /// Ignored if <paramref name="elevationMetresSampler"/> is null.</param>
    /// <param name="displacementScale">Exaggeration multiplier on the displacement ratio.</param>
    public static MeshData Generate(int subdivisions, double baseRadius = 0.5,
        Func<double, double, double>? elevationMetresSampler = null,
        double trueBodyRadiusMetres = 1.0, double displacementScale = 1.0)
    {
        if (subdivisions < 1)
            throw new ArgumentOutOfRangeException(nameof(subdivisions), "must be at least 1");
        if (baseRadius <= 0)
            throw new ArgumentOutOfRangeException(nameof(baseRadius), "must be positive");

        var positions = new List<Vec3d>();
        var uvs = new List<(double, double)>();
        var triangles = new List<int>();
        var elevations = new List<double>();

        foreach (var face in Faces)
        {
            int n = subdivisions + 1;
            var grid = new Vec3d[n, n];
            var lonGrid = new double[n, n];
            var latGrid = new double[n, n];
            var elevationGrid = new double[n, n];

            for (int i = 0; i < n; i++)
            {
                double s = (2.0 * i / subdivisions) - 1.0;
                for (int j = 0; j < n; j++)
                {
                    double t = (2.0 * j / subdivisions) - 1.0;
                    var cubePoint = face.Normal + face.U * s + face.V * t;
                    var sphereDir = cubePoint.Normalized();

                    double lat = Math.Asin(Math.Clamp(sphereDir.Y, -1.0, 1.0));
                    double lon = Math.Atan2(sphereDir.X, sphereDir.Z);

                    double elevation = 0.0;
                    double radius = baseRadius;
                    if (elevationMetresSampler != null && trueBodyRadiusMetres > 0)
                    {
                        elevation = elevationMetresSampler(lat, lon);
                        radius = baseRadius * (1.0 + elevation / trueBodyRadiusMetres * displacementScale);
                    }

                    grid[i, j] = sphereDir * radius;
                    lonGrid[i, j] = lon;
                    latGrid[i, j] = lat;
                    elevationGrid[i, j] = elevation;
                }
            }

            for (int i = 0; i < subdivisions; i++)
            {
                for (int j = 0; j < subdivisions; j++)
                {
                    EmitTriangle(grid, lonGrid, latGrid, elevationGrid, i, j, i + 1, j, i, j + 1, positions, uvs, triangles, elevations);
                    EmitTriangle(grid, lonGrid, latGrid, elevationGrid, i + 1, j, i + 1, j + 1, i, j + 1, positions, uvs, triangles, elevations);
                }
            }
        }

        return new MeshData(positions.ToArray(), uvs.ToArray(), triangles.ToArray(), elevations.ToArray());
    }

    private static void EmitTriangle(
        Vec3d[,] grid, double[,] lonGrid, double[,] latGrid, double[,] elevationGrid,
        int i0, int j0, int i1, int j1, int i2, int j2,
        List<Vec3d> positions, List<(double, double)> uvs, List<int> triangles, List<double> elevations)
    {
        var p0 = grid[i0, j0];
        var p1 = grid[i1, j1];
        var p2 = grid[i2, j2];

        double lon0 = lonGrid[i0, j0];
        double lon1 = UnwrapLongitude(lonGrid[i1, j1], lon0);
        double lon2 = UnwrapLongitude(lonGrid[i2, j2], lon0);

        double elev0 = elevationGrid[i0, j0];
        double elev1 = elevationGrid[i1, j1];
        double elev2 = elevationGrid[i2, j2];

        var uv0 = EquirectUv(latGrid[i0, j0], lon0);
        var uv1 = EquirectUv(latGrid[i1, j1], lon1);
        var uv2 = EquirectUv(latGrid[i2, j2], lon2);

        // Self-correct winding so every triangle is front-facing under Unity's convention
        // (clockwise as seen from outside, i.e. looking along the inward direction) regardless
        // of this method's own grid-traversal order. Un-normalized centroid direction is a fine
        // stand-in for "outward" here — only its sign matters, and any triangle small enough to
        // be on this mesh is far too small for the centroid to point the wrong way.
        //
        // VERIFIED IN EDITOR (regression): the original `> 0` sense rendered every
        // elevation-bearing body inside-out — visible only from within, lit backwards — which is
        // exactly the failure mode the comment above once warned about. Flipped to `< 0`, i.e.
        // Unity's front-facing convention is counter-clockwise as seen from outside, not
        // clockwise as this generator originally assumed.
        var outward = p0 + p1 + p2;
        var faceNormal = (p1 - p0).Cross(p2 - p0);
        if (faceNormal.Dot(outward) < 0)
        {
            (p1, p2) = (p2, p1);
            (uv1, uv2) = (uv2, uv1);
            (elev1, elev2) = (elev2, elev1);
        }

        int baseIndex = positions.Count;
        positions.Add(p0);
        positions.Add(p1);
        positions.Add(p2);
        uvs.Add(uv0);
        uvs.Add(uv1);
        uvs.Add(uv2);
        elevations.Add(elev0);
        elevations.Add(elev1);
        elevations.Add(elev2);
        triangles.Add(baseIndex);
        triangles.Add(baseIndex + 1);
        triangles.Add(baseIndex + 2);
    }

    /// <summary>
    /// U wraps longitude (not unwrapped here — the caller already unwrapped via
    /// <see cref="UnwrapLongitude"/>). V is 1 at the north pole (<paramref name="lat"/> = +π/2)
    /// and 0 at the south pole.
    ///
    /// VERIFIED IN EDITOR (two regressions, two independent fixes):
    ///
    /// 1. V was inverted relative to Unity's own UV convention (texture V=0 is conventionally the
    ///    *bottom* of a texture, not the top of a north-up equirectangular image) — the diffuse/
    ///    normal textures rendered upside-down on the quadsphere while correct on Unity's
    ///    primitive-sphere mesh for other bodies. Fixed by flipping V's sign.
    /// 2. U was mirrored (east/west swapped — continents appeared as their mirror image, not just
    ///    rotated to a different seam) even after the V fix. <paramref name="lon"/> is computed
    ///    upstream via <c>atan2(sphereDir.X, sphereDir.Z)</c>, an implicitly right-handed
    ///    convention; Unity is left-handed, and the same handedness mismatch already required a
    ///    correction in this file once before (EmitTriangle's winding self-correction). Fixed here
    ///    by negating <paramref name="lon"/> for the U computation specifically, rather than at
    ///    its point of computation — this keeps <paramref name="lon"/> itself, as passed to a
    ///    caller-supplied elevation sampler, unchanged (see point 3).
    ///
    /// 3. Even with 1 and 2 fixed, the texture sat on the wrong side of the body (~180° off)
    ///    compared to how the same body renders further out (Unity's primitive sphere). Sign and
    ///    mirroring are properties of the *formula*; where U=0.5 (the texture's own centre
    ///    meridian) actually points in local space is a separate, arbitrary convention that
    ///    Unity's primitive sphere UV-unwrap happens to fix at some specific direction this
    ///    generator's choice of "longitude zero" (<c>+Z</c>, from <c>atan2(sphereDir.X,
    ///    sphereDir.Z)</c> upstream) didn't match. A half-turn constant closes exactly that gap —
    ///    there is no principled way to derive the right value except by comparing against a real
    ///    render, which is what fixed this one at π.
    ///
    /// 4. None of 1–3 necessarily means BodyElevationSampler.SampleOne's own U/V computation
    ///    (which still uses none of these fixes) needs the same changes — that formula indexes the
    ///    raw elevation payload directly, bypassing Unity's texture/UV pipeline entirely, so "which
    ///    row/column of the stored byte array is north/east, and where its own longitude zero
    ///    sits" is a separate question from "what UV makes Unity display a texture right-side up,
    ///    unmirrored, and correctly rotated." Whether the elevation payload's own conventions agree
    ///    with any of these fixes is still open and is exactly what `_HeightDebug` (docs/plans/006
    ///    step 3) is for: now that the diffuse texture displays correctly on both axes and at the
    ///    right rotation, comparing `_HeightDebug`'s greyscale pattern against it (do craters/
    ///    coastlines line up, right-side up, unmirrored, same side of the body?) is the actual
    ///    test. Disagreement on any one of these three axes needs its own independent fix on that
    ///    axis — not necessarily all three.
    /// </summary>
    private static (double U, double V) EquirectUv(double lat, double lon)
    {
        // +1.0 = half-turn (remark 3) plus a full wrap that keeps u in a convenient range.
        // −0.25 = quarter-turn CCW so displacement / terrain colour line up with the
        // scaled-space diffuse on Unity's primitive sphere (editor: heightmap was 90°
        // clockwise of that texture). Keep in lockstep with BodyElevationSampler.SampleOne.
        double u = -lon / (2.0 * Math.PI) + 1.0 - 0.25;
        double v = 0.5 + lat / Math.PI;
        return (u, v);
    }

    /// <summary>
    /// Shift <paramref name="lon"/> by a multiple of 2π so it falls within π of
    /// <paramref name="reference"/> — the minimal-angular-difference branch. Applied per triangle,
    /// relative to that triangle's own first vertex, so no triangle's own three UVs ever span a
    /// wraparound, however the vertex's raw atan2 longitude and its neighbours' happen to fall.
    /// </summary>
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
