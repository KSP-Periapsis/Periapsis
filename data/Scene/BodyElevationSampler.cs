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

    private BodyElevationSampler(Dictionary<string, HeightBinding> bindingsByMapName)
    {
        _bindingsByMapName = bindingsByMapName;
    }

    /// <summary>Build from every `_Height` binding in a SerializedFile (docs/14 §7.14.5).</summary>
    public static BodyElevationSampler Build(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        return BuildFromBindings(BodyHeightMapCatalog.ReadAll(sf));
    }

    /// <summary>
    /// Build directly from already-resolved bindings, bypassing the SerializedFile container.
    /// The seam this class's own tests target; also useful to a caller that already has bindings
    /// from elsewhere (e.g. one that also needs them for something else).
    /// </summary>
    public static BodyElevationSampler BuildFromBindings(IReadOnlyList<HeightBinding> bindings)
    {
        Guard.ThrowIfNull(bindings);

        var byName = new Dictionary<string, HeightBinding>(StringComparer.Ordinal);
        foreach (var binding in bindings)
            byName[binding.Map.Name] = binding;

        return new BodyElevationSampler(byName);
    }

    /// <summary>
    /// Nearest-neighbour elevation sample in the body-fixed frame. Returns false if the body has
    /// no `_Height` binding — callers fall back to the sphere radius, exactly as an
    /// unmodified-radius body does today. Sums over all of the body's instances (Vall stacks two,
    /// docs/14 §7.14.5) using the independently-designed formula from plan 006 §4:
    /// <c>elevation = texel/255 * A + B</c> per instance. This is known to undershoot the body's
    /// true peak (plan 006 §4) — it is not a decoded formula and must not be cited as one.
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

        elevationMetres = total;
        return true;
    }

    /// <summary>
    /// Row order and longitude origin are unverified (docs/14 §7.13.1 specifies row-major with no
    /// padding but says nothing about which row is north) — this assumes row 0 is the north pole
    /// and longitude 0 at the U origin. Plan 006 settles this visually via `_HeightDebug` before
    /// anything depends on it; if that flips the row order, this method is the one place to fix.
    /// </summary>
    private static double SampleOne(HeightBinding binding, double latitudeRadians, double longitudeRadians)
    {
        var map = binding.Map;

        double u = longitudeRadians / (2.0 * Math.PI) + 0.5;
        u -= Math.Floor(u); // wrap to [0, 1)

        double v = 0.5 - latitudeRadians / Math.PI;
        v = Math.Clamp(v, 0.0, 1.0); // clamp, not wrap — latitude does not wrap

        int x = Math.Min((int)(u * map.Width), map.Width - 1);
        int y = Math.Min((int)(v * map.Height), map.Height - 1);

        int index = (y * map.Width + x) * map.BytesPerTexel;
        byte texel = map.Payload[index];

        return texel / 255.0 * binding.A + binding.B;
    }
}
