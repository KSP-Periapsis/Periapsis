// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;

namespace Periapsis.Data.Scene;

/// <summary>Plan 1645: an RGBA image laid out like the body's elevation map (<see cref="Periapsis.Data.Geometry.EquirectMap"/>: row 0 is the south).</summary>
public sealed record BodyImage(int Width, int Height, byte[] Rgba);

/// <summary>
/// Plan 1645: a flat ring around a body (a planet pack's ring config). Radii in metres from the body's centre; the tilt (degrees) turns the ring plane
/// about the body's prime-meridian axis; <see cref="Strip"/> is the radial texture (its first column the inner edge), null to draw in <see cref="Colour"/>.
/// </summary>
public sealed record BodyRing(double InnerRadiusMetres, double OuterRadiusMetres, double TiltDegrees, double[] Colour, BodyImage? Strip)
{
    /// <summary>Plan 1664: the config colour's alpha (its fourth channel), multiplying the strip's alpha; 1 when the colour gives three.</summary>
    public double Alpha { get; init; } = 1.0;

    /// <summary>Plan 1664: the config's <c>unlit</c>: true draws the ring at full brightness everywhere; false lights it by the sun and darkens it in the body's shadow.</summary>
    public bool Unlit { get; init; }

    /// <summary>Plan 1664: the config's <c>penumbraMultipler</c> (the pack's spelling): how wide the soft edge of the body's shadow on the ring is; 1 when absent.</summary>
    public double PenumbraMultiplier { get; init; } = 1.0;

    /// <summary>Plan 1664: the radius (metres) of the body that shades the ring; 0 casts no shadow.</summary>
    public double BodyRadiusMetres { get; init; }
}

/// <summary>
/// Plan 1664: the rim colour of a body's far-away look (a planet pack's scaled material <c>Gradient</c>, <c>rimPower</c>, <c>rimBlend</c>): a colour ramp read
/// by how far a point of the globe is turned from the viewer, position 0 at the limb and 1 facing the viewer [P: every pack ramp runs from a bright colour at 0
/// to near black at 1, which reads as a glow added at the limb], added in <see cref="Blend"/> parts and lit like the globe.
/// </summary>
/// <param name="Keys">The ramp's keys, sorted by position (0 to 1), each an RGBA colour 0 to 1.</param>
/// <param name="Power">The exponent on (1 - facing): the ramp position is 1 - (1 - facing)^Power.</param>
/// <param name="Blend">The share of the ramp colour added.</param>
public sealed record BodyRim(IReadOnlyList<(double Position, double[] Rgba)> Keys, double Power, double Blend);

/// <summary>
/// Plan 1645: what a body system source gives one body's surface: its terrain (added to the elevation sampler as a procedural terrain, so contact,
/// altitude and the terrain mesh all follow it), its biome map, its far-away colour map and its rings. Every part is optional.
/// </summary>
public sealed record BodySurface(int BodyId, string BodyName)
{
    public ProceduralBodyTerrain? Terrain { get; init; }

    public BiomeMapData? Biomes { get; init; }

    public BodyImage? ColourMap { get; init; }

    public IReadOnlyList<BodyRing> Rings { get; init; } = Array.Empty<BodyRing>();

    /// <summary>Plan 1664: the far-away look's rim colour ramp, or null when the config gives none.</summary>
    public BodyRim? Rim { get; init; }

    /// <summary>
    /// Plan 1646: the body has a sea at its datum (a planet pack's ocean config). It joins the stock sea bodies' rule
    /// (<see cref="Periapsis.Data.Geometry.TerrainDisplayRule.IsOceanBody"/>): the heads draw water over its terrain and the sim floors contact at the
    /// datum, with buoyancy where the ground is below it.
    /// </summary>
    public bool HasOcean { get; init; }
}

/// <summary>
/// Plan 1645: the installed body system sources' surfaces, read once per config database and kept for the process (the elevation catalogue reads the
/// terrain and biomes, a head the colour maps and rings). With no source installed this is empty and costs nothing.
/// </summary>
public static class BodySurfaces
{
    private static readonly object Gate = new();
    private static ConfigDatabase? _database;
    private static IReadOnlyDictionary<int, BodySurface> _byId = new Dictionary<int, BodySurface>();

    /// <summary>The surfaces read last (by body id); empty before a read or with no source.</summary>
    public static IReadOnlyDictionary<int, BodySurface> Current
    {
        get { lock (Gate) return _byId; }
    }

    /// <summary>The surface of a body, or null.</summary>
    public static BodySurface? For(int bodyId)
    {
        lock (Gate)
            return _byId.TryGetValue(bodyId, out var s) ? s : null;
    }

    /// <summary>Reads the surfaces of <paramref name="database"/> (once per database; a second call returns the kept ones).</summary>
    public static IReadOnlyDictionary<int, BodySurface> ForDatabase(ConfigDatabase database, Action<string>? log = null, Action<string>? warn = null)
    {
        Guard.ThrowIfNull(database);
        lock (Gate)
        {
            if (ReferenceEquals(_database, database))
                return _byId;
            var infos = new List<string>();
            var warnings = new List<string>();
            var result = new Dictionary<int, BodySurface>();
            foreach (var source in BodySystemSources.Installed)
            {
                try
                {
                    if (source.ExtendSurfaces(database, infos, warnings) is { } surfaces)
                        foreach (var s in surfaces)
                            result[s.BodyId] = s;
                }
                catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or KeyNotFoundException or IOException or InvalidDataException)
                {
                    warnings.Add($"[Periapsis] body system source {source.GetType().FullName} surfaces failed, those bodies keep plain spheres: {e.Message}");
                }
            }
            foreach (var i in infos) log?.Invoke(i);
            foreach (var w in warnings) warn?.Invoke(w);
            _database = database;
            _byId = result;
            return result;
        }
    }

    /// <summary>Reads the surfaces of the install's shared config database when any source is installed; empty otherwise.</summary>
    public static IReadOnlyDictionary<int, BodySurface> ForInstall(string installRoot, Action<string>? log = null, Action<string>? warn = null)
    {
        if (BodySystemSources.Installed.Count == 0 || !Directory.Exists(Path.Combine(installRoot, "GameData")))
            return new Dictionary<int, BodySurface>();
        return ForDatabase(ConfigDatabase.ForInstall(installRoot), log, warn);
    }
}
