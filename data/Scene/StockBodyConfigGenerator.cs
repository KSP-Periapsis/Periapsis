// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
    /// Child node name carrying the decoded atmosphere temperature curve (docs/16 §3), one <c>key</c> line
    /// per keyframe in the 4-field <c>time value inTangent outTangent</c> form <c>CurveNode</c> parses.
    /// Shared with <c>sim/Config/BodyCatalogueConfig.cs</c>, which must recognise the same name.
    /// </summary>
    public const string AtmTemperatureCurveNode = "ATM_TEMPERATURE_CURVE";

    /// <summary>
    /// Child node holding the stored pressure-against-altitude curve (kilopascals against metres, docs/16 §5.5).
    /// Optional: a catalogue generated before it existed has none and keeps the scale-height fallback.
    /// </summary>
    public const string AtmPressureCurveNode = "ATM_PRESSURE_CURVE";

    /// <summary>
    /// Config keys carrying the shell's decoded wavelength triple, micrometres (docs/16 §9.3, plan 240). Written only
    /// for a body with an atmosphere shell in the install. Keys are data literals the loader must byte-match.
    /// Shared with <c>sim/Config/BodyCatalogueConfig.cs</c>.
    /// </summary>
    public const string AtmWavelengthRKey = "atmWavelengthR";
    public const string AtmWavelengthGKey = "atmWavelengthG";
    public const string AtmWavelengthBKey = "atmWavelengthB";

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

    /// <summary>One row of <see cref="RotationPeriods"/>: a body's sidereal day and where the number came from.</summary>
    /// <param name="BodyName">Data literal of the body.</param>
    /// <param name="PeriodSeconds">Sidereal day in seconds.</param>
    /// <param name="Source">Provenance of the number. A row with no source does not belong in the table.</param>
    public sealed record RotationPeriod(string BodyName, double PeriodSeconds, string Source);

    /// <summary>
    /// Plan 341: sidereal days by body, the single place rotation periods enter the project. Every body listed here spins in the sim and in the
    /// drawing (the body config's <c>rotPeriod</c>); a body that is absent does not rotate. Rotation is not among the fields decoded from the install
    /// (<c>docs/15</c>; a probe of the body objects in <c>sharedassets9.assets</c> found no per-body period field, plan 341), so only the home body has a
    /// row, from the interactive scene's own value. <b>Owner measurement needed: one sidereal day per other body</b>, as an observation record; add a row
    /// with that record as its source and the body turns everywhere, no other change.
    /// </summary>
    public static readonly IReadOnlyList<RotationPeriod> RotationPeriods = new[]
    {
        new RotationPeriod("Kerbin", HomeBodySiderealDaySeconds, "project value of the interactive scene (6 h); not decoded from the install"),
    };

    /// <summary>The sidereal day of <paramref name="bodyName"/> from <see cref="RotationPeriods"/>, or null when none is known.</summary>
    public static double? RotationPeriodSeconds(string bodyName)
    {
        foreach (var row in RotationPeriods)
            if (string.Equals(row.BodyName, bodyName, StringComparison.Ordinal))
                return row.PeriodSeconds;
        return null;
    }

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
    /// Generate BODY config text from a body catalogue. When <paramref name="kspDataDirectory"/> names a
    /// directory holding <c>sharedassets9.assets</c>, the five atmosphere-bearing bodies also get real
    /// sea-level pressure, molar mass, adiabatic index and temperature-curve keys (via
    /// <see cref="AtmosphereReader"/>), on top of the existing <c>atmTop</c> line. Omitting it (the
    /// default) reproduces the previous atmTop-only output unchanged.
    /// </summary>
    public static string Generate(BodyCatalogue catalog, string? kspDataDirectory = null)
    {
        Guard.ThrowIfNull(catalog);

        var (atmospheresByName, visualsByName) = LoadAtmospheres(kspDataDirectory);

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
            WriteBody(sb, body, id, atmospheresByName, visualsByName);
            sb.AppendLine();
        }

        return sb.ToString();
    }

    /// <summary>
    /// Loads the decoded atmosphere blocks (docs/16) keyed by body name, the same way
    /// <see cref="BodyCatalogue.BuildFromInstall"/> loads <c>sharedassets9.assets</c>. Returns an empty
    /// map when <paramref name="kspDataDirectory"/> is null/blank or the assets file isn't there — callers
    /// then fall back to the atmTop-only output, unchanged from before this method existed.
    /// </summary>
    private static (IReadOnlyDictionary<string, AtmosphereData> Atmospheres,
        IReadOnlyDictionary<string, AtmosphereShellVisual> Visuals) LoadAtmospheres(string? kspDataDirectory)
    {
        var emptyAtmospheres = new Dictionary<string, AtmosphereData>(StringComparer.Ordinal);
        var emptyVisuals = new Dictionary<string, AtmosphereShellVisual>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(kspDataDirectory))
            return (emptyAtmospheres, emptyVisuals);

        var assetsPath = Path.Combine(kspDataDirectory, "sharedassets9.assets");
        if (!File.Exists(assetsPath))
            return (emptyAtmospheres, emptyVisuals);

        var data = File.ReadAllBytes(assetsPath);
        var sf = SerializedFile.Parse(data);
        var atmospheres = AtmosphereReader.ReadAtmospheres(sf);

        var byName = new Dictionary<string, AtmosphereData>(StringComparer.Ordinal);
        foreach (var atm in atmospheres)
            byName[atm.Name] = atm;

        var visuals = new Dictionary<string, AtmosphereShellVisual>(StringComparer.Ordinal);
        foreach (var shell in AtmosphereVisualReader.ReadShells(sf))
        {
            if (shell.BodyName is string name)
                visuals[name] = shell;
        }
        return (byName, visuals);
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

    private static void WriteBody(
        StringBuilder sb, FullBodyData body, int id,
        IReadOnlyDictionary<string, AtmosphereData> atmospheresByName,
        IReadOnlyDictionary<string, AtmosphereShellVisual> visualsByName)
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

        // Plan 341: every body with a row in RotationPeriods spins; the others do not until their periods are measured.
        if (RotationPeriodSeconds(body.Name) is double rotationPeriod)
            sb.AppendLine($"	rotPeriod = {FormatDouble(rotationPeriod)}");

        if (AtmosphereTopMetresByName.TryGetValue(body.Name, out var atmTop))
        {
            sb.AppendLine($"	atmTop = {FormatDouble(atmTop)}");

            if (visualsByName.TryGetValue(body.Name, out var shell))
            {
                sb.AppendLine($"	{AtmWavelengthRKey} = {FormatDouble(shell.WavelengthRMicrometres)}");
                sb.AppendLine($"	{AtmWavelengthGKey} = {FormatDouble(shell.WavelengthGMicrometres)}");
                sb.AppendLine($"	{AtmWavelengthBKey} = {FormatDouble(shell.WavelengthBMicrometres)}");
            }

            if (atmospheresByName.TryGetValue(body.Name, out var atmData))
            {
                sb.AppendLine($"	atmSeaLevelPressureKPa = {FormatDouble(atmData.SeaLevelPressureKPa)}");
                sb.AppendLine($"	atmMolarMass = {FormatDouble(atmData.MeanMolarMass)}");
                sb.AppendLine($"	atmAdiabaticIndex = {FormatDouble(atmData.AdiabaticIndex)}");
                sb.AppendLine($"	{AtmTemperatureCurveNode}");
                sb.AppendLine("	{");
                foreach (var kf in atmData.TemperatureCurve)
                {
                    sb.AppendLine(
                        $"		key = {FormatDouble(kf.Time)} {FormatDouble(kf.Value)} " +
                        $"{FormatDouble(kf.InTangent)} {FormatDouble(kf.OutTangent)}");
                }
                sb.AppendLine("	}");

                if (atmData.PressureCurve is { Count: > 0 } pressureCurve)
                {
                    sb.AppendLine($"	{AtmPressureCurveNode}");
                    sb.AppendLine("	{");
                    foreach (var kf in pressureCurve)
                    {
                        sb.AppendLine(
                            $"		key = {FormatDouble(kf.Time)} {FormatDouble(kf.Value)} " +
                            $"{FormatDouble(kf.InTangent)} {FormatDouble(kf.OutTangent)}");
                    }
                    sb.AppendLine("	}");
                }
            }
        }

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
