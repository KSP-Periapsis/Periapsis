// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Reads the local-elevation-decal component (<c>C05DC8FF…</c>, docs/14 §7.14.6 / docs/17 §3.3).
/// Reports stored numbers: disc radius, centre direction, leftover scalars, and the bpp=2 map
/// <c>PPtr</c>. How texels become height is <see cref="DecalCombine"/>, observed per map (plan 066).
///
/// v1 treats every resolved instance as the home body (id 5): stock ships this component on
/// that body's space-centre and island-airfield nodes only.
/// </summary>
public static class LaunchSiteDecalCatalog
{
    /// <summary>docs/14 §7.14.6 / docs/17 §3.3.</summary>
    public static readonly byte[] DecalComponentScriptId =
        CelestialBodyReader.ParseHex("C05DC8FF1BFE2755789E2FC8FB2A6240");

    /// <summary>Home body id in <see cref="StockBodyConfigGenerator.BodyIdByName"/>.</summary>
    public const int HomeBodyId = 5;

    /// <summary>
    /// Combine rules by map name, a string the reader must byte-match. Only the space centre has one:
    /// fitted against OBS-2026-10-03 (docs/14 §7.14.6.4) — orientation 330° mirrored (RMS 37.7 m over 29
    /// points, flat across 328.5-330.5°), plateau 64.785 m, the height observed at the pad, both runway
    /// ends and the 2-4 km ring. The island's fit did not converge (RMS 47-75 m, orientation inconsistent
    /// between models), so its decal changes nothing.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, DecalCombine> CombinesByMapName =
        new Dictionary<string, DecalCombine>(StringComparer.Ordinal)
        {
            ["ksc_decal_heightMap"] = new DecalCombine(330.0, Mirrored: true, PlateauMetres: 64.785),
        };

    public static IReadOnlyList<LaunchSiteDecalBinding> ReadAll(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<LaunchSiteDecalBinding>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            if (!CelestialBodyReader.MatchesScript(sf, obj, DecalComponentScriptId))
                continue;

            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            var binding = TryReadBinding(sf, objStart, objEnd);
            if (binding != null)
                results.Add(binding);
        }

        return results;
    }

    private static LaunchSiteDecalBinding? TryReadBinding(SerializedFile sf, long objStart, long objEnd)
    {
        var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
        if (mbBase == null)
            return null;

        long customDataStart = mbBase.Value.CustomDataStart;
        // Need through the map PPtr at +52 (12 bytes) at minimum.
        if (objEnd - customDataStart < 64)
            return null;

        var r = new LittleEndianReader(sf.RawBytes, (int)customDataStart);
        r.Position += 12; // sphere PPtr
        r.Position += 4;  // flags
        int enabled = r.ReadInt32();
        r.Position += 4;  // order
        r.Position += 4;  // +24: 0 on both corpus instances

        if (enabled == 0)
            return null;

        double discRadiusMetres = BitConverter.ToDouble(sf.RawBytes, (int)(customDataStart + 28));
        float cx = BitConverter.ToSingle(sf.RawBytes, (int)(customDataStart + 36));
        float cy = BitConverter.ToSingle(sf.RawBytes, (int)(customDataStart + 40));
        float cz = BitConverter.ToSingle(sf.RawBytes, (int)(customDataStart + 44));
        float scaleCandidate48 = BitConverter.ToSingle(sf.RawBytes, (int)(customDataStart + 48));

        r.Position = (int)(customDataStart + 52);
        int mapFileId = r.ReadInt32();
        long mapPathId = r.ReadInt64();

        if (mapFileId != 0)
        {
            // Cross-file reference — resolvable through AssetWorkspace (docs/14 §7.17).
            return null;
        }

        double scaleCandidate64 = 0;
        double scaleCandidate84 = 0;
        if (customDataStart + 72 <= objEnd)
            scaleCandidate64 = BitConverter.ToDouble(sf.RawBytes, (int)(customDataStart + 64));
        if (customDataStart + 92 <= objEnd)
            scaleCandidate84 = BitConverter.ToDouble(sf.RawBytes, (int)(customDataStart + 84));

        var map = ResolveMapAsset(sf, mapPathId);
        if (map == null || map.BytesPerTexel != 2)
            return null;

        return new LaunchSiteDecalBinding(
            HomeBodyId,
            map,
            discRadiusMetres,
            cx, cy, cz,
            scaleCandidate48,
            scaleCandidate64,
            scaleCandidate84,
            CombinesByMapName.TryGetValue(map.Name, out var combine) ? combine : null);
    }

    private static SceneMapAssetData? ResolveMapAsset(SerializedFile sf, long pathId)
    {
        foreach (var obj in sf.Objects)
        {
            if (obj.PathId != pathId)
                continue;
            if (!SceneMapAsset.IsMapAssetScript(sf, obj))
                return null;

            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
            if (mbBase == null)
                return null;

            return SceneMapAsset.Parse(sf.RawBytes, mbBase.Value.CustomDataStart, objEnd, mbBase.Value.Name);
        }

        return null;
    }
}

/// <summary>
/// How a decal's texels become ground height (plan 066, docs/14 §7.14.6.1-§7.14.6.4). <b>Observed, not
/// decoded: <c>[P]</c> at most.</b> The orientation and plateau height were fitted against the terrain
/// observation OBS-2026-10-03 (workshop <c>format-docs/observations/</c>), which carries a provenance
/// exception the project owner granted (§0 of that record). The decal is a blend toward a flat plateau:
/// <c>elevation = natural + α·(PlateauMetres − natural)</c>, with α from byte 0 of the texel.
/// </summary>
/// <param name="OrientationDegrees">Rotation of the image against local east/north, after <paramref name="Mirrored"/>.</param>
/// <param name="Mirrored">East is negated before the rotation.</param>
/// <param name="PlateauMetres">Height the decal blends the ground toward where α = 1.</param>
public sealed record DecalCombine(double OrientationDegrees, bool Mirrored, double PlateauMetres);

/// <summary>
/// One resolved launch-site elevation decal. The texel is two 8-bit channels, not a 16-bit height
/// (docs/14 §7.14.6.1, <c>[C]</c>). Only a decal with a <see cref="Combine"/> changes the terrain; the rest
/// are carried for diagnostics.
/// </summary>
public sealed class LaunchSiteDecalBinding
{
    /// <summary>
    /// Metres per radian of surface used to place the image: the home body's radius. The stored centre
    /// vector is a direction only (docs/17 §3.2: |v| = 591,227.5 m for the space centre), so its length
    /// cannot stand in. Matches the observation's 10,472 m per degree.
    /// </summary>
    public const double SurfaceRadiusMetres = 600_000.0;

    public int BodyId { get; }
    public SceneMapAssetData Map { get; }
    public double DiscRadiusMetres { get; }
    public float CentreX { get; }
    public float CentreY { get; }
    public float CentreZ { get; }
    public float ScaleCandidate48 { get; }
    public double ScaleCandidate64 { get; }
    public double ScaleCandidate84 { get; }

    /// <summary>The combine rule, or null when this decal's has not been determined (it then changes nothing).</summary>
    public DecalCombine? Combine { get; }

    // Centre in the corpus convention (y-polar, docs/17 §3.2): geodetic latitude and longitude.
    private readonly double _centreLatitude;
    private readonly double _centreLongitude;

    public LaunchSiteDecalBinding(
        int bodyId,
        SceneMapAssetData map,
        double discRadiusMetres,
        float centreX,
        float centreY,
        float centreZ,
        float scaleCandidate48,
        double scaleCandidate64,
        double scaleCandidate84,
        DecalCombine? combine = null)
    {
        BodyId = bodyId;
        Map = map;
        DiscRadiusMetres = discRadiusMetres;
        CentreX = centreX;
        CentreY = centreY;
        CentreZ = centreZ;
        ScaleCandidate48 = scaleCandidate48;
        ScaleCandidate64 = scaleCandidate64;
        ScaleCandidate84 = scaleCandidate84;
        Combine = combine;

        double len = Math.Sqrt((double)centreX * centreX + (double)centreY * centreY + (double)centreZ * centreZ);
        _centreLatitude = len > 1e-6 ? Math.Asin(centreY / len) : 0;
        _centreLongitude = Math.Atan2(centreZ, centreX);
    }

    /// <summary>
    /// Surface distance from this disc's centre to an elevation-convention lat/lon.
    /// <para>
    /// CORRECTION (plan 066 step 2): this used to dot the corpus vector, which is y-polar (docs/17 §3.2),
    /// straight against <see cref="ElevationLatLonToUnit"/>, which is z-polar, so the space-centre disc
    /// landed near the south pole and its terrain was never drawn. The centre now goes through its
    /// geodetic latitude and longitude, the same conversion <c>CorpusFrame.ToBodyFixed</c> makes in
    /// <c>sim/</c> (<c>(x, z, y)</c> order); <c>data/</c> cannot reference <c>sim/</c>.
    /// </para>
    /// </summary>
    public double SurfaceDistanceMetres(double latitudeRadians, double longitudeRadians)
    {
        ElevationLatLonToUnit(latitudeRadians, longitudeRadians, out var qx, out var qy, out var qz);
        ElevationLatLonToUnit(_centreLatitude, Math.PI / 2 - _centreLongitude, out var cx, out var cy, out var cz);
        double cosAng = Math.Clamp(qx * cx + qy * cy + qz * cz, -1.0, 1.0);
        return Math.Acos(cosAng) * SurfaceRadiusMetres;
    }

    /// <summary>1 inside the disc (<see cref="DiscRadiusMetres"/> is its radius, docs/14 §7.14.6.2), else 0.</summary>
    public double CoverageWeight(double latitudeRadians, double longitudeRadians) =>
        SurfaceDistanceMetres(latitudeRadians, longitudeRadians) <= DiscRadiusMetres ? 1.0 : 0.0;

    /// <summary>
    /// Blend weight α at an elevation-convention lat/lon: <c>(255 − byte 0) / 19</c>, bilinear, clamped
    /// to [0, 1]. 0 outside the image and for a decal without a <see cref="Combine"/>. Byte 0 is 255 on
    /// all 4,092 border texels of the space-centre map, so the blend fades to nothing at the disc edge
    /// on its own (docs/14 §7.14.6.1).
    /// </summary>
    public double BlendWeight(double latitudeRadians, double longitudeRadians)
    {
        if (Combine is not { } combine || Map.BytesPerTexel != 2 || Map.Width <= 1 || Map.Height <= 1)
            return 0;

        // Elevation longitude is 90° − geodetic (BodyFixedFrame.ToElevationSpherical).
        double longitude = Math.PI / 2 - longitudeRadians;
        double dLon = Math.IEEERemainder(longitude - _centreLongitude, 2 * Math.PI);
        double east = dLon * Math.Cos(_centreLatitude) * SurfaceRadiusMetres;
        double north = (latitudeRadians - _centreLatitude) * SurfaceRadiusMetres;
        // Plan 337: the image is square, the disc is a circle inside it, so the weight is not 0 where the disc ends (0.16 measured, a 100 m wall on
        // the 7.5 km circle). Fade it to 0 over the last DiscEdgeFadeMetres.
        double edgeFade = SmoothStep((DiscRadiusMetres - Math.Sqrt(east * east + north * north)) / DiscEdgeFadeMetres);
        if (edgeFade <= 0)
            return 0;
        if (combine.Mirrored)
            east = -east;

        double th = combine.OrientationDegrees * Math.PI / 180.0;
        double a = Math.Cos(th) * east + Math.Sin(th) * north;
        double b = Math.Sin(th) * east - Math.Cos(th) * north;
        double metresPerTexel = 2 * DiscRadiusMetres / Map.Width;
        double u = Map.Width / 2.0 + a / metresPerTexel - 0.5;
        double v = Map.Height / 2.0 + b / metresPerTexel - 0.5;
        if (u < 0 || v < 0 || u > Map.Width - 1 || v > Map.Height - 1)
            return 0;

        var alpha = SmoothedAlpha;
        int x0 = (int)u, y0 = (int)v;
        int x1 = Math.Min(x0 + 1, Map.Width - 1), y1 = Math.Min(y0 + 1, Map.Height - 1);
        double fx = u - x0, fy = v - y0;
        double a00 = alpha[y0 * Map.Width + x0], a10 = alpha[y0 * Map.Width + x1];
        double a01 = alpha[y1 * Map.Width + x0], a11 = alpha[y1 * Map.Width + x1];
        return edgeFade * ((a00 * (1 - fx) + a10 * fx) * (1 - fy) + (a01 * (1 - fx) + a11 * fx) * fy);
    }

    /// <summary>Width of the fade to zero at the disc's edge (plan 337).</summary>
    public const double DiscEdgeFadeMetres = 1000.0;

    private static double SmoothStep(double x) => x <= 0 ? 0 : x >= 1 ? 1 : x * x * (3 - 2 * x);

    /// <summary>
    /// Texels of box-blur radius, applied three times (about a 4.5-texel gaussian, 66 m on the space-centre image), to the blend weight
    /// before it is read (plan 337). The weight is <c>(255 - byte) / 19</c>, so it takes about 19 levels; read bilinearly each level
    /// change is a ramp one texel wide (15 m), and multiplied by the 20 to 120 m between the natural ground and the plateau it made
    /// terraces 1 to 5 m high with 45 degree risers on open ground 2 to 5 km from the space centre.
    /// </summary>
    public const int AlphaBlurRadiusTexels = 4;

    private float[]? _smoothedAlpha;

    private float[] SmoothedAlpha => _smoothedAlpha ??= BuildSmoothedAlpha();

    private float[] BuildSmoothedAlpha()
    {
        int w = Map.Width, h = Map.Height;
        var a = new float[w * h];
        for (int i = 0; i < a.Length; i++)
            a[i] = (float)Math.Clamp((255.0 - Map.Payload[2 * i]) / 19.0, 0.0, 1.0);
        var b = new float[a.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlur(a, b, w, h, true);
            BoxBlur(b, a, w, h, false);
        }
        return a;
    }

    // Edges read as the nearest texel (the image's border is weight 0, so the blur fades out on its own).
    private static void BoxBlur(float[] src, float[] dst, int w, int h, bool horizontal)
    {
        int r = AlphaBlurRadiusTexels;
        float inv = 1f / (2 * r + 1);
        int lines = horizontal ? h : w, len = horizontal ? w : h;
        for (int line = 0; line < lines; line++)
        {
            int Idx(int k) => horizontal ? line * w + Math.Clamp(k, 0, len - 1) : Math.Clamp(k, 0, len - 1) * w + line;
            double sum = 0;
            for (int k = -r; k <= r; k++)
                sum += src[Idx(k)];
            for (int k = 0; k < len; k++)
            {
                dst[Idx(k)] = (float)(sum * inv);
                sum += src[Idx(k + r + 1)] - src[Idx(k - r)];
            }
        }
    }

    /// <summary>
    /// Inverse of <c>BodyFixedFrame.ToElevationSpherical</c>: lon = atan2(X, Y), lat = asin(Z).
    /// Duplicated here so <c>data/</c> does not reference <c>sim/</c>.
    /// </summary>
    public static void ElevationLatLonToUnit(double lat, double lon, out double x, out double y, out double z)
    {
        double cosLat = Math.Cos(lat);
        x = cosLat * Math.Sin(lon);
        y = cosLat * Math.Cos(lon);
        z = Math.Sin(lat);
    }
}
