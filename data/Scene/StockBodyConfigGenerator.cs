using System.Globalization;
using System.Text;

namespace Periapsis.Data.Scene;

/// <summary>
/// Generates Periapsis BODY config text from a <see cref="BodyCatalogue"/> extracted from the
/// reference install (docs/15). Output is compatible with <c>BodyCatalogueConfig.Parse()</c>
/// in the sim layer.
///
/// Body name → integer ID mapping is fixed (docs/06 terminology → stable sim IDs).
/// </summary>
public static class StockBodyConfigGenerator
{
    /// <summary>
    /// Fixed body name → ID mapping. The star is always 1 (root), then inner→outer
    /// planets, then moons by parent. Keys are data literals (docs/06 §3) — strings the
    /// loader must byte-match from the install, not project-chosen names.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> BodyIdByName = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        { "Sun", 1 },
        { "Moho", 2 },
        { "Eve", 3 },
        { "Gilly", 4 },
        { "Kerbin", 5 },
        { "Mun", 6 },
        { "Minmus", 7 },
        { "Duna", 8 },
        { "Ike", 9 },
        { "Dres", 10 },
        { "Jool", 11 },
        { "Laythe", 12 },
        { "Vall", 13 },
        { "Tylo", 14 },
        { "Bop", 15 },
        { "Pol", 16 },
        { "Eeloo", 17 },
    };

    /// <summary>
    /// Sidereal day of the home body (data literal <c>Kerbin</c>), in seconds.
    /// Six hours — not decoded from the install (CelestialBody rotation is not
    /// in the current field set); this is the period the interactive scene uses.
    /// </summary>
    public const double HomeBodySiderealDaySeconds = 6.0 * 3600.0;

    /// <summary>
    /// Atmosphere outer altitude (m, sea-level) from docs/16 §3.3. Written as
    /// <c>atmTop</c> so the space / camera line uses the real depth. Keys are
    /// data literals the loader must byte-match. Not a full aero model (no ρ0 / H).
    /// </summary>
    public static readonly IReadOnlyDictionary<string, double> AtmosphereTopMetresByName =
        new Dictionary<string, double>(StringComparer.Ordinal)
        {
            { "Kerbin", 70_000 },
            { "Eve", 90_000 },
            { "Duna", 50_000 },
            { "Jool", 200_000 },
            { "Laythe", 50_000 },
        };

    /// <summary>
    /// Generate BODY config text from a body catalogue.
    /// </summary>
    public static string Generate(BodyCatalogue catalog)
    {
        Guard.ThrowIfNull(catalog);

        var sb = new StringBuilder();
        sb.AppendLine("// Auto-generated from reference install via BodyCatalogue (docs/15).");
        sb.AppendLine("// Real SI values — no spatial or time scaling applied.");
        sb.AppendLine();

        // Sort by ID for deterministic output
        var bodies = catalog.AllBodies
            .Select(b => (Body: b, Id: GetBodyId(b.Name)))
            .Where(x => x.Id > 0) // Skip bodies not in the ID mapping
            .Where(x => x.Body.Orbit != null || x.Body.Name == "Sun") // Skip bodies without orbit data (except Sun)
            .OrderBy(x => x.Id)
            .ToList();

        var skippedBodies = catalog.AllBodies
            .Where(b => b.Orbit == null && b.Name != "Sun")
            .Select(b => b.Name)
            .ToList();

        if (skippedBodies.Count > 0)
        {
            sb.AppendLine($"// WARNING: Skipped {skippedBodies.Count} bodies without orbit data: {string.Join(", ", skippedBodies)}");
            sb.AppendLine();
        }

        foreach (var (body, id) in bodies)
        {
            WriteBody(sb, body, id);
            sb.AppendLine();
        }

        return sb.ToString();
    }

    /// <summary>
    /// Get the integer ID for a body name. Returns -1 if not in the fixed mapping.
    /// </summary>
    public static int GetBodyId(string name)
    {
        return BodyIdByName.TryGetValue(name, out var id) ? id : -1;
    }

    /// <summary>
    /// Get the body name for an integer ID. Returns null if not found.
    /// </summary>
    public static string? GetBodyName(int id)
    {
        foreach (var kv in BodyIdByName)
        {
            if (kv.Value == id)
                return kv.Key;
        }
        return null;
    }

    private static void WriteBody(StringBuilder sb, FullBodyData body, int id)
    {
        var physical = body.Physical;
        var orbit = body.Orbit;
        var parentId = body.Parent != null ? GetBodyId(body.Parent.Name) : 0;

        sb.AppendLine("BODY");
        sb.AppendLine("{");
        sb.AppendLine($"	id = {id}");
        sb.AppendLine($"	name = {body.Name}");
        sb.AppendLine($"	mu = {FormatDouble(physical.GravitationalParameter)}");
        sb.AppendLine($"	radius = {FormatDouble(physical.RadiusMetres)}");

        var soi = body.SphereOfInfluence;
        sb.AppendLine($"	soi = {FormatDouble(soi ?? 1e18)}"); // fallback for Sun
        sb.AppendLine($"	parent = {parentId}");

        // Home body only — other bodies stay non-rotating until their periods are decoded.
        if (string.Equals(body.Name, "Kerbin", StringComparison.Ordinal))
            sb.AppendLine($"	rotPeriod = {FormatDouble(HomeBodySiderealDaySeconds)}");

        if (AtmosphereTopMetresByName.TryGetValue(body.Name, out var atmTop))
            sb.AppendLine($"	atmTop = {FormatDouble(atmTop)}");

        if (orbit != null)
        {
            sb.AppendLine();
            sb.AppendLine($"	sma = {FormatDouble(orbit.SemiMajorAxisMetres)}");
            sb.AppendLine($"	ecc = {FormatDouble(orbit.Eccentricity)}");
            sb.AppendLine($"	inc = {FormatDouble(orbit.InclinationDeg)}");
            sb.AppendLine($"	lpe = {FormatDouble(orbit.ArgOfPeriapsisDeg)}");
            sb.AppendLine($"	lan = {FormatDouble(orbit.LANDeg)}");
            sb.AppendLine($"	mna = {FormatDouble(orbit.MeanAnomalyRad)}");
            sb.AppendLine($"	epoch = 0");
        }

        sb.AppendLine("}");
    }

    private static string FormatDouble(double value)
    {
        // Use "G" format for full precision, invariant culture
        return value.ToString("G17", CultureInfo.InvariantCulture);
    }
}
