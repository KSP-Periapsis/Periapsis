namespace Periapsis.Data.Scene;

/// <summary>
/// Reads orbital elements from the orbit-holding component (scriptId 241C2ADF..., docs/15 §7).
/// This is a separate MonoBehaviour from CelestialBody, attached to the same GameObject.
/// Present on all 16 orbiting bodies (absent on the Sun). Six contiguous doubles at customDataStart+60.
/// Cross-checked against public reference for all seven planets.
/// </summary>
public static class OrbitReader
{
    /// <summary>Orbit component scriptId (docs/15 §7). One per orbiting body, absent on the Sun.</summary>
    public static readonly byte[] OrbitScriptId = CelestialBodyReader.ParseHex("241C2ADF73FBC321A567D170381CDE18");

    // Orbital element offsets from customDataStart (docs/15 §7).
    private const int InclinationOffset = 60;
    private const int EccentricityOffset = 68;
    private const int SemiMajorAxisOffset = 76;
    private const int LANOffset = 84;
    private const int ArgOfPeriapsisOffset = 92;
    private const int MeanAnomalyOffset = 100;

    /// <summary>
    /// Read all orbit components from a SerializedFile.
    /// Returns orbital elements with customDataStart for debugging.
    /// </summary>
    public static IReadOnlyList<OrbitData> ReadOrbits(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);

        var results = new List<OrbitData>();

        foreach (var (obj, _) in sf.EnumerateByClassId(114))
        {
            long objStart = sf.GetObjectOffset(obj);
            long objEnd = objStart + obj.ByteSize;

            if (!CelestialBodyReader.MatchesScript(sf, obj, OrbitScriptId))
                continue;

            var mbBase = CelestialBodyReader.ParseMonoBehaviourBase(sf.RawBytes, objStart, objEnd);
            if (mbBase == null)
                continue;

            var elements = TryReadElements(sf.RawBytes, mbBase.Value.CustomDataStart, objEnd);
            if (elements == null)
                continue;

            // Resolve the owning GameObject name for identification
            string ownerName = ResolveGameObjectName(sf, mbBase.Value.GameObjectFileId, mbBase.Value.GameObjectPathId);

            // Debug: log all orbit components found
            System.Diagnostics.Debug.WriteLine(
                $"[OrbitReader] Found orbit component: ownerName='{ownerName}' objStart={objStart} customDataStart={mbBase.Value.CustomDataStart}");

            // Debug: log what we're reading
            System.Diagnostics.Debug.WriteLine(
                $"[OrbitReader] body={ownerName} objStart={objStart} customDataStart={mbBase.Value.CustomDataStart} " +
                $"inc={elements.Value.InclinationDeg} ecc={elements.Value.Eccentricity} sma={elements.Value.SemiMajorAxisMetres}");

            results.Add(new OrbitData(
                ownerName,
                mbBase.Value.CustomDataStart,
                new OrbitalElements(
                    ownerName,
                    elements.Value.InclinationDeg,
                    elements.Value.Eccentricity,
                    elements.Value.SemiMajorAxisMetres,
                    elements.Value.LANDeg,
                    elements.Value.ArgOfPeriapsisDeg,
                    elements.Value.MeanAnomalyRad)));
        }

        return results;
    }

    private static (double InclinationDeg, double Eccentricity, double SemiMajorAxisMetres,
                     double LANDeg, double ArgOfPeriapsisDeg, double MeanAnomalyRad)? TryReadElements(
        byte[] data, long customDataStart, long objEnd)
    {
        // Need 6 doubles starting at +60, ending at +108
        long basePos = customDataStart + InclinationOffset;
        if (basePos + 48 > objEnd) // 6 × 8 bytes
            return null;

        double inc = BitConverter.ToDouble(data, (int)(customDataStart + InclinationOffset));
        double ecc = BitConverter.ToDouble(data, (int)(customDataStart + EccentricityOffset));
        double sma = BitConverter.ToDouble(data, (int)(customDataStart + SemiMajorAxisOffset));
        double lan = BitConverter.ToDouble(data, (int)(customDataStart + LANOffset));
        double aop = BitConverter.ToDouble(data, (int)(customDataStart + ArgOfPeriapsisOffset));
        double mna = BitConverter.ToDouble(data, (int)(customDataStart + MeanAnomalyOffset));

        // Basic plausibility checks
        if (!double.IsFinite(sma) || sma < 0 || sma > 1e15) return null;
        if (!double.IsFinite(ecc) || ecc < 0 || ecc >= 1) return null;
        if (!double.IsFinite(inc) || inc < -180 || inc > 180) return null;

        return (inc, ecc, sma, lan, aop, mna);
    }

    private static string ResolveGameObjectName(SerializedFile sf, int fileId, long pathId)
    {
        if (fileId != 0 || pathId == 0) return "";

        foreach (var obj in sf.Objects)
        {
            if (obj.PathId != pathId) continue;
            if (obj.TypeId < 0 || obj.TypeId >= sf.Types.Count) continue;
            if (sf.Types[obj.TypeId].ClassId != 1) continue;

            var objStart = sf.GetObjectOffset(obj);
            var r = new LittleEndianReader(sf.RawBytes, (int)objStart);
            int limit = (int)(objStart + obj.ByteSize);

            int componentCount = r.ReadInt32();
            if (componentCount < 0 || componentCount > 1000) continue;
            r.Position += componentCount * 12;
            r.ReadUInt32(); // m_Layer

            try { return r.ReadAlignedString(limit); }
            catch { continue; }
        }
        return "";
    }
}

/// <summary>
/// Six classical orbital elements for a body, extracted from the reference install (docs/15 §7).
/// </summary>
public sealed class OrbitalElements
{
    /// <summary>Owning body name (from the GameObject, e.g. "Kerbin").</summary>
    public string BodyName { get; }

    /// <summary>Inclination in degrees.</summary>
    public double InclinationDeg { get; }

    /// <summary>Eccentricity (unitless, 0..1).</summary>
    public double Eccentricity { get; }

    /// <summary>Semi-major axis in metres.</summary>
    public double SemiMajorAxisMetres { get; }

    /// <summary>Longitude of ascending node in degrees.</summary>
    public double LANDeg { get; }

    /// <summary>Argument of periapsis in degrees.</summary>
    public double ArgOfPeriapsisDeg { get; }

    /// <summary>Mean anomaly at epoch in radians (0.0 for all stock bodies — docs/15 §7).</summary>
    public double MeanAnomalyRad { get; }

    public OrbitalElements(string bodyName, double inc, double ecc, double sma,
                           double lan, double aop, double mna)
    {
        BodyName = bodyName;
        InclinationDeg = inc;
        Eccentricity = ecc;
        SemiMajorAxisMetres = sma;
        LANDeg = lan;
        ArgOfPeriapsisDeg = aop;
        MeanAnomalyRad = mna;
    }

    public override string ToString() =>
        $"{BodyName}: sma={SemiMajorAxisMetres:E4}m, ecc={Eccentricity:F4}, inc={InclinationDeg:F2}°";
}

/// <summary>
/// Orbit data with customDataStart offset for debugging.
/// </summary>
public sealed class OrbitData
{
    public string BodyName { get; }
    public long CustomDataStart { get; }
    public OrbitalElements Elements { get; }

    public OrbitData(string bodyName, long customDataStart, OrbitalElements elements)
    {
        BodyName = bodyName;
        CustomDataStart = customDataStart;
        Elements = elements;
    }
}
