namespace Periapsis.Data.Scene;

/// <summary>
/// Body-fixed-frame elevation query (plan 006 §5), engine-agnostic so both <c>sim/</c> (radar
/// altitude, landed-state) and <c>unity/</c> can share one reader instead of acquiring two. Backed
/// by the same <see cref="BodyHeightMapCatalog"/>/<see cref="SceneMapAssetData"/> pair the
/// rendering path uses.
///
/// Nothing calls this yet — no vessel/flight simulation exists in <c>sim/</c> — but the API surface
/// ships now so it doesn't need re-deriving once a lander needs it (plan 006, Open Question 1).
/// </summary>
public sealed class BodyElevationSampler
{
    /// <summary>
    /// bodyId → the inner map name(s) bound to that body (docs/14 §7.14.5, body ids from
    /// <see cref="StockBodyConfigGenerator.BodyIdByName"/>). A hardcoded table, exactly the
    /// Milestone-1 simplification plan 006 uses for rendering — superseded once the Transform
    /// hierarchy reader (docs/14 §7.9) exists and body attribution becomes structural (Milestone 2).
    /// Bodies absent here (Gilly, Minmus, Ike, Bop, Pol, Jool, the Sun) have no `_Height` instance.
    /// Public so unity/'s rendering path (BodyRenderer) can reuse the same table this sampler
    /// uses, rather than declaring a second copy that could drift out of sync.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, string[]> BodyMapNames = new Dictionary<int, string[]>
    {
        [5] = new[] { "kerbin_height_new" },
        [3] = new[] { "eve_height_new" },
        [8] = new[] { "desertplanet_height2" }, // inner name; m_Name is "desertplanet_height" (docs/14 §7.13.2)
        [12] = new[] { "oceanmoon_height" },
        [6] = new[] { "munHeightMap2" },
        [2] = new[] { "moho_height" },
        [14] = new[] { "rockymoon_height" },
        [10] = new[] { "dwarfplanet1_height" },
        [17] = new[] { "snowydwarfplanet_height" },
        [13] = new[] { "icemoon_mountains", "genericoffset" }, // Vall stacks two (docs/14 §7.14.5)
    };

    private readonly Dictionary<string, HeightBinding> _bindingsByMapName;
    private readonly IReadOnlyList<LaunchSiteDecalBinding> _decals;

    private BodyElevationSampler(
        Dictionary<string, HeightBinding> bindingsByMapName,
        IReadOnlyList<LaunchSiteDecalBinding> decals)
    {
        _bindingsByMapName = bindingsByMapName;
        _decals = decals;
    }

    /// <summary>Launch-site bpp=2 bindings, if any. Empty when none resolved.</summary>
    public IReadOnlyList<LaunchSiteDecalBinding> Decals => _decals;

    /// <summary>Build from every `_Height` binding (and any launch-site decals) in a SerializedFile.</summary>
    public static BodyElevationSampler Build(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        return BuildFromBindings(BodyHeightMapCatalog.ReadAll(sf), LaunchSiteDecalCatalog.ReadAll(sf));
    }

    /// <summary>
    /// Build directly from already-resolved bindings, bypassing the SerializedFile container.
    /// The seam this class's own tests target; also useful to a caller that already has bindings
    /// from elsewhere (e.g. one that also needs them for something else).
    /// </summary>
    public static BodyElevationSampler BuildFromBindings(
        IReadOnlyList<HeightBinding> bindings,
        IReadOnlyList<LaunchSiteDecalBinding>? decals = null)
    {
        Guard.ThrowIfNull(bindings);

        var byName = new Dictionary<string, HeightBinding>(StringComparer.Ordinal);
        foreach (var binding in bindings)
            byName[binding.Map.Name] = binding;

        return new BodyElevationSampler(byName, decals ?? Array.Empty<LaunchSiteDecalBinding>());
    }

    /// <summary>
    /// Mitchell-Netravali bicubic elevation sample in the body-fixed frame (B=1, C=0; plan 008 —
    /// superseded what was originally a nearest-neighbour lookup). Returns false if the body has
    /// no `_Height` binding — callers fall back to the sphere radius, exactly as an
    /// unmodified-radius body does today. Sums over all of the body's instances (Vall stacks two,
    /// docs/14 §7.14.5) using the independently-designed formula from plan 006 §4:
    /// <c>elevation = texel/255 * A + B</c> per instance, where "texel" is now a bicubic-filtered
    /// value rather than one raw byte (see <see cref="SampleOne"/>). This is known to undershoot the
    /// body's true peak (plan 006 §4) — it is not a decoded formula and must not be cited as one.
    /// </summary>
    /// <param name="bodyId">Body id per <see cref="StockBodyConfigGenerator"/>.</param>
    /// <param name="latitudeRadians">Body-fixed latitude, -π/2 (south pole) to +π/2 (north pole).</param>
    /// <param name="longitudeRadians">Body-fixed longitude, wraps at ±π.</param>
    public bool TryGetElevationMetres(int bodyId, double latitudeRadians, double longitudeRadians,
        out double elevationMetres)
    {
        elevationMetres = 0;

        if (!BodyMapNames.TryGetValue(bodyId, out var mapNames))
            return false;

        bool any = false;
        double total = 0;

        foreach (var mapName in mapNames)
        {
            if (!_bindingsByMapName.TryGetValue(mapName, out var binding))
                continue;
            if (binding.Map.BytesPerTexel != 1)
                continue; // not an elevation map — colour/index/decal maps aren't this query's concern

            total += SampleOne(binding, latitudeRadians, longitudeRadians);
            any = true;
        }

        if (!any)
            return false;

        foreach (var decal in _decals)
        {
            if (decal.BodyId != bodyId)
                continue;
            var weight = decal.CoverageWeight(latitudeRadians, longitudeRadians);
            if (weight <= 0)
                continue;
            total += SampleDecal(decal, latitudeRadians, longitudeRadians) * weight;
        }

        elevationMetres = total;
        return true;
    }

    /// <summary>
    /// Mitchell-Netravali bicubic elevation sample (B=1, C=0; plan 008), replacing what was a
    /// nearest-neighbour lookup: reads a 4x4 neighbourhood of texels around the fractional sample
    /// point and returns their weighted sum rather than one texel's raw value, so displaced geometry
    /// varies continuously between texels instead of snapping between them. See plan 008 for the
    /// kernel formula, the partition-of-unity property that lets the `A`/`B` conversion be applied
    /// once at the end rather than per-tap, and why this is deliberately not interpolating (does not
    /// reproduce a texel's exact value even when the sample point sits on that texel's centre).
    ///
    /// Row order and longitude origin of the map payload were never independently verified (docs/14
    /// §7.13.1 specifies row-major with no padding but says nothing about which row is north, and
    /// these are not `Texture2D`s so Unity's own convention doesn't apply on its own). This method
    /// originally guessed "row 0 is the north pole, longitude 0 at the U origin" — its own formula,
    /// unrelated to how the mesh/shader side addresses the same bytes.
    ///
    /// <b>Correction (plan 009).</b> That guess was never actually the same convention the
    /// quadsphere mesh and `BodyLOD.shader` use to sample the *same* elevation texture for their own
    /// gradient-normal shading (`Quadsphere.EquirectUv`, `data/Geometry/Quadsphere.cs`) — the two
    /// were derived independently and, on inspection, are exact mirror images of each other on both
    /// axes (`u` negated, `v` inverted). Nothing caught this while only geometry displacement
    /// consumed this method's output, because a mirrored body still displaces "correctly" against
    /// itself. Plan 009's elevation-coloured terrain ramp made it visible for the first time:
    /// colour/displacement (this method) and the shader's own height-gradient bump shading (`i.uv`)
    /// disagreed on where the same terrain feature was. `u`/`v` below now match `EquirectUv`
    /// exactly, so every consumer of the elevation payload — displacement, colour ramp, and
    /// shader-side gradient shading — reads the same texel for the same lat/lon. Whether that
    /// shared convention is locked to <c>EquirectUv</c> (including the +0.5 meridian)
    /// so displacement, colour ramp, and shader shading stay on the same texel.
    /// </summary>
    private static double SampleOne(HeightBinding binding, double latitudeRadians, double longitudeRadians)
    {
        var map = binding.Map;

        // Matches Quadsphere.EquirectUv exactly. +lon (not negated); +0.5 so
        // lon 0 is the texture centre meridian (pad on the right landmass).
        double u = longitudeRadians / (2.0 * Math.PI) + 0.5;
        u -= Math.Floor(u); // wrap to [0, 1)

        double v = 0.5 + latitudeRadians / Math.PI;
        v = Math.Clamp(v, 0.0, 1.0); // clamp, not wrap — latitude does not wrap

        double fx = u * map.Width - 0.5;
        double fy = v * map.Height - 0.5;

        var (xOffsets, xWeights) = MitchellNetravaliFilter.GetAxisTaps(fx);
        var (yOffsets, yWeights) = MitchellNetravaliFilter.GetAxisTaps(fy);

        double weightedSum = 0;

        for (int j = 0; j < 4; j++)
        {
            // Latitude clamps, not wraps — the poles are not a loop (extends the previous
            // single-clamp behaviour to all four y-taps rather than changing its character).
            int tapY = Math.Clamp(yOffsets[j], 0, map.Height - 1);

            for (int i = 0; i < 4; i++)
            {
                // Longitude wraps per tap — a tap can cross the antimeridian seam even when the
                // sample point itself is nowhere near it, at low map widths or near the edge.
                // C#'s `%` can return a negative result for a negative operand, so re-add the
                // width and mod again to land in [0, width).
                int tapX = ((xOffsets[i] % map.Width) + map.Width) % map.Width;

                int index = (tapY * map.Width + tapX) * map.BytesPerTexel;
                byte texel = map.Payload[index];

                weightedSum += texel * xWeights[i] * yWeights[j];
            }
        }

        return weightedSum / 255.0 * binding.A + binding.B;
    }

    /// <summary>
    /// Bicubic sample of a bpp=2 unsigned 16-bit map. Little-endian first; see
    /// <see cref="LaunchSiteDecalBinding.LittleEndian"/>. Combine rule is
    /// <c>texel/65535 * MetresKnob</c> — independent design, not decoded.
    /// </summary>
    private static double SampleDecal(LaunchSiteDecalBinding decal, double latitudeRadians, double longitudeRadians)
    {
        var map = decal.Map;
        if (map.BytesPerTexel != 2 || map.Width <= 0 || map.Height <= 0)
            return 0;

        double u = longitudeRadians / (2.0 * Math.PI) + 0.5;
        u -= Math.Floor(u);
        double v = Math.Clamp(0.5 + latitudeRadians / Math.PI, 0.0, 1.0);

        double fx = u * map.Width - 0.5;
        double fy = v * map.Height - 0.5;

        var (xOffsets, xWeights) = MitchellNetravaliFilter.GetAxisTaps(fx);
        var (yOffsets, yWeights) = MitchellNetravaliFilter.GetAxisTaps(fy);

        double weightedSum = 0;
        for (int j = 0; j < 4; j++)
        {
            int tapY = Math.Clamp(yOffsets[j], 0, map.Height - 1);
            for (int i = 0; i < 4; i++)
            {
                int tapX = ((xOffsets[i] % map.Width) + map.Width) % map.Width;
                int index = (tapY * map.Width + tapX) * 2;
                ushort texel = UnpackU16(map.Payload, index, decal.LittleEndian);
                weightedSum += texel * xWeights[i] * yWeights[j];
            }
        }

        return weightedSum / 65535.0 * decal.MetresKnob;
    }

    /// <summary>
    /// Unsigned 16-bit. LE first (container is little-endian). Flip
    /// <paramref name="littleEndian"/> if Editor relief is inverted.
    /// </summary>
    internal static ushort UnpackU16(byte[] payload, int index, bool littleEndian)
    {
        byte lo = payload[index];
        byte hi = payload[index + 1];
        return littleEndian
            ? (ushort)(lo | (hi << 8))
            : (ushort)((lo << 8) | hi);
    }
}
