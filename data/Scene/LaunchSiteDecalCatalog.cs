namespace Periapsis.Data.Scene;

/// <summary>
/// Reads the local-elevation-decal component (<c>C05DC8FF…</c>, docs/14 §7.14.6 / docs/17 §3.3).
/// Reports stored numbers only: disc radius, centre direction, leftover scale candidates, and
/// the bpp=2 map <c>PPtr</c>. Combining a 16-bit texel into metres is an independently designed
/// knob on <see cref="LaunchSiteDecalBinding"/>, not a decoded formula.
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
            else
                System.Diagnostics.Debug.WriteLine(
                    $"[LaunchSiteDecalCatalog] instance at {objStart} did not resolve to a binding");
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
            System.Diagnostics.Debug.WriteLine(
                $"[LaunchSiteDecalCatalog] instance at {objStart} references another file (fileId={mapFileId})");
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

        // Seed the metres knob from +48 (220 on the space-centre instance). Independent
        // design — not a decoded texel→metres rule (docs/14 §8 item 12).
        double metresKnob = scaleCandidate48;

        return new LaunchSiteDecalBinding(
            HomeBodyId,
            map,
            discRadiusMetres,
            cx, cy, cz,
            scaleCandidate48,
            scaleCandidate64,
            scaleCandidate84,
            metresKnob);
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
/// One resolved launch-site elevation decal. <see cref="MetresKnob"/> is the Inspector-seeded
/// combine scale (try stored +48 first); it is not a decoded physical constant.
/// </summary>
public sealed class LaunchSiteDecalBinding
{
    public int BodyId { get; }
    public SceneMapAssetData Map { get; }
    public double DiscRadiusMetres { get; }
    public float CentreX { get; }
    public float CentreY { get; }
    public float CentreZ { get; }
    public float ScaleCandidate48 { get; }
    public double ScaleCandidate64 { get; }
    public double ScaleCandidate84 { get; }

    /// <summary>
    /// Metres applied to a normalised 16-bit texel inside the disc
    /// (<c>elevation += texel/65535 * MetresKnob</c>). Seeded from stored +48.
    /// </summary>
    public double MetresKnob { get; set; }

    /// <summary>
    /// Unsigned 16-bit unpack. Little-endian first (the rest of the container is LE).
    /// Flip to false if Editor relief is inverted.
    /// </summary>
    public bool LittleEndian { get; set; }

    /// <summary>Soft edge width in metres so the disc does not draw a cliff.</summary>
    public double SoftEdgeMetres { get; }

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
        double metresKnob,
        bool littleEndian = true,
        double softEdgeMetres = 400.0)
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
        MetresKnob = metresKnob;
        LittleEndian = littleEndian;
        SoftEdgeMetres = softEdgeMetres;
    }

    /// <summary>
    /// Surface distance from this disc's centre to an elevation-convention lat/lon,
    /// using |centre| as the sphere radius so the test does not need a body record.
    /// </summary>
    public double SurfaceDistanceMetres(double latitudeRadians, double longitudeRadians)
    {
        double cx = CentreX, cy = CentreY, cz = CentreZ;
        double centreLen = Math.Sqrt(cx * cx + cy * cy + cz * cz);
        if (centreLen < 1e-6)
            return double.PositiveInfinity;

        ElevationLatLonToUnit(latitudeRadians, longitudeRadians, out var qx, out var qy, out var qz);
        double cosAng = (qx * cx + qy * cy + qz * cz) / centreLen;
        cosAng = Math.Clamp(cosAng, -1.0, 1.0);
        return Math.Acos(cosAng) * centreLen;
    }

    public double CoverageWeight(double latitudeRadians, double longitudeRadians)
    {
        double dist = SurfaceDistanceMetres(latitudeRadians, longitudeRadians);
        double inner = DiscRadiusMetres - SoftEdgeMetres;
        if (inner < 0)
            inner = 0;
        if (dist <= inner)
            return 1.0;
        if (dist >= DiscRadiusMetres)
            return 0.0;
        double t = (dist - inner) / (DiscRadiusMetres - inner);
        return 1.0 - t;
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
