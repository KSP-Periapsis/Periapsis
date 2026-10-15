// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Presentation;

/// <summary>How much of the system the camera is looking at (plan 269; was the Unity head's <c>BodyLodTier</c>).</summary>
public enum OrbitLodTier
{
    /// <summary>Whole system: planet orbits, no moon orbits.</summary>
    System = 0,

    /// <summary>One body and its moons.</summary>
    Soi = 1,

    /// <summary>Close up: no body orbits.</summary>
    Close = 2,
}

/// <summary>What a drawn orbit line is.</summary>
public enum OrbitLineKind
{
    /// <summary>A celestial body's own orbit round its parent.</summary>
    Body,

    /// <summary>The vessel's path about its current dominant body.</summary>
    Vessel,

    /// <summary>The patched segment about the body the path enters (one only).</summary>
    Patch,

    /// <summary>A transfer arc about the parent body after leaving a sphere of influence.</summary>
    Escape,
}

/// <summary>Periapsis or apoapsis.</summary>
public enum OrbitMarkerKind
{
    Periapsis,
    Apoapsis,
}

/// <summary>
/// One polyline to draw (plan 269). Points are inertial metres relative to <see cref="OrbitLineSet.Origin"/>. When <see cref="Closed"/> the last point is
/// NOT repeated: the drawer joins the end to the first. A line object is reused by the next <see cref="OrbitLines.Sample"/> call.
/// </summary>
public sealed class OrbitLine
{
    internal OrbitLine(OrbitLineKind kind, int ownerId)
    {
        Kind = kind;
        OwnerId = ownerId;
    }

    public OrbitLineKind Kind { get; }

    /// <summary>The body id (<see cref="OrbitLineKind.Body"/>) or the vessel index (the others).</summary>
    public int OwnerId { get; }

    /// <summary>The body the points orbit.</summary>
    public int AttractorId { get; internal set; }

    public Vec3[] Points { get; internal set; } = Array.Empty<Vec3>();

    /// <summary>Number of valid entries of <see cref="Points"/>.</summary>
    public int Count { get; internal set; }

    public bool Closed { get; internal set; }

    /// <summary>True for a moon orbit drawn dimmed because it belongs to the focused body itself.</summary>
    public bool Dimmed { get; internal set; }
}

/// <summary>A periapsis or apoapsis marker: its position (inertial metres from the set's origin), its height above the attractor's equatorial radius and its label.</summary>
public readonly record struct OrbitMarker(OrbitMarkerKind Kind, Vec3 Position, double AltitudeMetres, string Label);

/// <summary>What <see cref="OrbitLines.Sample"/> returns: the lines and markers to draw this frame.</summary>
public sealed class OrbitLineSet
{
    public Vec3 Origin { get; internal set; }
    public OrbitLodTier Tier { get; internal set; }
    public List<OrbitLine> Lines { get; } = new();
    public List<OrbitMarker> Markers { get; } = new();
}

/// <summary>Everything <see cref="OrbitLines.Sample"/> needs besides the world.</summary>
public struct OrbitLineQuery
{
    /// <summary>Inertial position the output is relative to.</summary>
    public Vec3 Origin;

    /// <summary>The body the LOD tier is measured about (the focused body, or a focused craft's dominant body); -1 for none.</summary>
    public int FocusBodyId;

    /// <summary>Equatorial radius of <see cref="FocusBodyId"/> in metres (0 when none).</summary>
    public double FocusBodyRadiusMetres;

    public bool HasCraftFocus;
    public bool MapView;

    /// <summary>Camera distance from its focus in sim metres.</summary>
    public double OrbitMetres;

    /// <summary>The vessel whose path is drawn (the primary one); -1 for none.</summary>
    public int VesselIndex;

    /// <summary>The vessel rests or has crashed: its elements are bookkeeping, no path is drawn (plan 011).</summary>
    public bool VesselLandedOrCrashed;

    /// <summary>The vessel is under thrust: the path is sampled coarsely.</summary>
    public bool Burning;

    /// <summary>Real time in seconds, for the rebuild throttle.</summary>
    public double NowSeconds;

    /// <summary>Close-up multiple of the focus radius (default 8).</summary>
    public double CloseMultiplier;

    /// <summary>SOI multiple of the focus radius (default 15).</summary>
    public double SoiMultiplier;

    /// <summary>Camera-to-craft distance below which the craft's own path is hidden (default 400 m).</summary>
    public double CraftOrbitHideMetres;

    public static OrbitLineQuery Default => new()
    {
        FocusBodyId = -1,
        VesselIndex = -1,
        CloseMultiplier = OrbitLines.DefaultCloseMultiplier,
        SoiMultiplier = OrbitLines.DefaultSoiMultiplier,
        CraftOrbitHideMetres = OrbitLines.DefaultCraftOrbitHideMetres,
    };
}

/// <summary>A body orbit cached in parent-relative metres (the shape does not change while the elements do not).</summary>
public sealed class CachedBodyOrbit
{
    internal CachedBodyOrbit() { }

    public Vec3[] ParentRelative { get; internal set; } = Array.Empty<Vec3>();
    public int Count { get; internal set; }
    public bool Loop { get; internal set; }
    internal double SemiMajorAxis, Eccentricity, Inclination, Lan, Aop;
    internal int AttractorId, Samples;

    internal bool Matches(in OrbitalElements el, int attractorId, int samples) =>
        Samples == samples
        && AttractorId == attractorId
        && OrbitLines.ElementsNearlyEqual(SemiMajorAxis, el.SemiMajorAxis)
        && OrbitLines.ElementsNearlyEqual(Eccentricity, el.Eccentricity)
        && OrbitLines.ElementsNearlyEqual(Inclination, el.Inclination)
        && OrbitLines.ElementsNearlyEqual(Lan, el.LongitudeOfAscendingNode)
        && OrbitLines.ElementsNearlyEqual(Aop, el.ArgumentOfPeriapsis);

    internal void Remember(in OrbitalElements el, int attractorId, int samples)
    {
        SemiMajorAxis = el.SemiMajorAxis;
        Eccentricity = el.Eccentricity;
        Inclination = el.Inclination;
        Lan = el.LongitudeOfAscendingNode;
        Aop = el.ArgumentOfPeriapsis;
        AttractorId = attractorId;
        Samples = samples;
    }
}

/// <summary>
/// The orbit-line rules both heads draw from (plan 269): which orbits are drawn at which LOD tier, when the vessel's path is hidden, the sampled
/// geometry of body orbits and of the vessel's patched-conic path, the cache that decides when a path is rebuilt, and the apoapsis/periapsis markers.
/// Moved out of the Unity head's <c>OrbitLineRenderer</c> unchanged; that renderer keeps the <c>LineRenderer</c> upload, widths and colours. The Godot head
/// takes whole polylines from <see cref="Sample"/>.
/// </summary>
public sealed class OrbitLines
{
    /// <summary>Floor for body ellipses: a 128-gon on a home-body year has a sagitta of ~4100 km.</summary>
    public const int MinBodyOrbitSamples = 2048;

    public const int DefaultSamplesPerOrbit = 2048;

    /// <summary>Samples for the vessel's own path while it burns (its elements change every tick, so it cannot be served from the cache).</summary>
    public const int DefaultSamplesWhileBurning = 256;

    public const double DefaultCloseMultiplier = 8.0;
    public const double DefaultSoiMultiplier = 15.0;
    public const double DefaultCraftOrbitHideMetres = 400.0;

    /// <summary>Moon orbits are not drawn farther out than this (sim metres; the Unity head's 120 display units at its 1e-6 map factor).</summary>
    public const double MoonOrbitFarthestMetres = 1.2e8;

    /// <summary>Minimum seconds between vessel path rebuilds (~20 Hz).</summary>
    public const double VesselPathRebuildIntervalSeconds = 0.05;

    /// <summary>Relative tolerance for element comparison: the rails step round-trips the state every tick and leaves ~1e-12 noise a burn dwarfs.</summary>
    public const double ElementsRelativeTolerance = 1e-9;

    /// <summary>The body id of the star in stock content (planet orbits are the ones whose parent is it).</summary>
    public const int StarBodyId = 1;

    private sealed class CachedVesselPath
    {
        public ForwardOrbitPath.Result? Path;
        public double SemiMajorAxis, Eccentricity, Inclination, Lan, Aop;
        public int AttractorId, Samples;
        public double LastRebuildTime;

        public bool Matches(in OrbitalElements el, int attractorId, int samples) =>
            Path is not null
            && Samples == samples
            && AttractorId == attractorId
            && ElementsNearlyEqual(SemiMajorAxis, el.SemiMajorAxis)
            && ElementsNearlyEqual(Eccentricity, el.Eccentricity)
            && ElementsNearlyEqual(Inclination, el.Inclination)
            && ElementsNearlyEqual(Lan, el.LongitudeOfAscendingNode)
            && ElementsNearlyEqual(Aop, el.ArgumentOfPeriapsis);
    }

    private readonly Dictionary<int, CachedBodyOrbit> _bodyCache = new();
    private readonly Dictionary<int, CachedVesselPath> _vesselCache = new();
    private readonly Dictionary<long, OrbitLine> _lines = new();

    /// <summary>Samples per body orbit and per coasting vessel path.</summary>
    public int SamplesPerOrbit { get; set; } = DefaultSamplesPerOrbit;

    /// <summary>Samples for the vessel path while it burns.</summary>
    public int SamplesWhileBurning { get; set; } = DefaultSamplesWhileBurning;

    /// <summary>Vessel path cache misses so far (a coasting path should not add to it).</summary>
    public int VesselCacheMisses { get; private set; }

    // ---- Rules (static) ----------------------------------------------------------------------------------------------------------------

    /// <summary>The LOD tier for a camera <paramref name="distance"/> from the focus. Any one unit for both (the ratio is what counts); a focus with no radius is <see cref="OrbitLodTier.System"/>.</summary>
    public static OrbitLodTier ComputeTier(double distance, double focusBodyRadius, double closeMultiplier, double soiMultiplier)
    {
        if (focusBodyRadius <= 0.0)
            return OrbitLodTier.System;
        if (distance <= closeMultiplier * focusBodyRadius)
            return OrbitLodTier.Close;
        if (distance <= soiMultiplier * focusBodyRadius)
            return OrbitLodTier.Soi;
        return OrbitLodTier.System;
    }

    /// <summary>
    /// Whether a body's orbit is drawn. Planet orbits (parent is the star) only at <see cref="OrbitLodTier.System"/>; moon orbits never there, with a craft focus
    /// when their parent is the focus body, otherwise only within <see cref="MoonOrbitFarthestMetres"/> and at the SOI tier for the focused body's own moons
    /// (<paramref name="dimmed"/> for the focused body's own orbit).
    /// </summary>
    public static bool IsBodyOrbitVisible(
        OrbitLodTier tier, int bodyId, int parentId, int focusBodyId, bool hasCraftFocus, double orbitMetres, out bool dimmed)
    {
        dimmed = false;
        if (parentId == StarBodyId)
            return tier == OrbitLodTier.System;
        if (tier == OrbitLodTier.System)
            return false;
        if (hasCraftFocus)
            return parentId == focusBodyId;
        if (orbitMetres > MoonOrbitFarthestMetres)
            return false;
        if (tier == OrbitLodTier.Soi)
        {
            dimmed = bodyId == focusBodyId;
            return parentId == focusBodyId && focusBodyId >= 0;
        }
        return false;
    }

    /// <summary>True when the craft's own path is hidden because the camera is on the craft (the path is then a huge arc through the camera).</summary>
    public static bool HideVesselOrbitForCloseCamera(bool hasCraftFocus, bool mapView, double orbitMetres, double hideMetres) =>
        hasCraftFocus && !mapView && orbitMetres < hideMetres;

    /// <summary>True when the vessel's path is drawn at this tier: in a star orbit, in map view, or at any tier but <see cref="OrbitLodTier.System"/>.</summary>
    public static bool IsVesselOrbitVisible(bool solarOrbit, bool mapView, OrbitLodTier tier) =>
        solarOrbit || mapView || tier != OrbitLodTier.System;

    public static bool ElementsNearlyEqual(double a, double b) =>
        System.Math.Abs(a - b) <= ElementsRelativeTolerance * System.Math.Max(1.0, System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

    /// <summary>A cached path is good while it loops, or while its last sample is not already in the past.</summary>
    public static bool PathStillValid(ForwardOrbitPath.Result? path, double ut)
    {
        if (path is null || path.Current.Count == 0)
            return false;
        if (path.Loop)
            return true;
        return path.Current[path.Current.Count - 1].Ut >= ut - 1e-3;
    }

    /// <summary>Index of the first sample at or after <paramref name="ut"/>; <c>Count</c> when none is.</summary>
    public static int StartIndex(IReadOnlyList<ForwardOrbitPath.Point> pts, double ut)
    {
        for (var i = 0; i < pts.Count; i++)
        {
            if (pts[i].Ut >= ut - 1e-6)
                return i;
        }
        return pts.Count;
    }

    /// <summary>
    /// A body's Keplerian orbit in parent-relative metres. Bound: one closed period at equal true-anomaly steps (equal-time steps cluster at apoapsis);
    /// hyperbolic: an open arc about periapsis. False for a degenerate input.
    /// </summary>
    public static bool TryBuildBodyOrbit(double mu, OrbitalElements elements, int samples, Vec3[]? reuse, out Vec3[] points, out bool loop)
    {
        points = Array.Empty<Vec3>();
        loop = false;
        if (samples < 3 || mu <= 0.0)
            return false;

        var dest = reuse is not null && reuse.Length == samples ? reuse : new Vec3[samples];
        var a = elements.SemiMajorAxis;
        var e = elements.Eccentricity;
        try
        {
            if (a > 0.0 && e < 1.0)
            {
                for (var i = 0; i < samples; i++)
                {
                    var nu = System.Math.PI * 2.0 * i / samples;
                    var state = TwoBody.StateFromTrueAnomaly(mu, elements, nu);
                    if (!IsFinite(state.Position))
                        return false;
                    dest[i] = state.Position;
                }
                points = dest;
                loop = true;
                return true;
            }

            if (a < 0.0 && e > 1.0)
            {
                var n = TwoBody.MeanMotion(mu, a);
                if (n <= 0.0 || double.IsNaN(n) || double.IsInfinity(n))
                    return false;
                var tPeri = elements.Epoch - elements.MeanAnomaly / n;
                const double span = 6.0;
                var half = span / n;
                var denom = samples - 1;
                for (var i = 0; i < samples; i++)
                {
                    var t = tPeri + half * (2.0 * i / denom - 1.0);
                    var state = TwoBody.StateFromElements(mu, elements, t);
                    if (!IsFinite(state.Position))
                        return false;
                    dest[i] = state.Position;
                }
                points = dest;
                loop = false;
                return true;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
        return false;
    }

    /// <summary>
    /// Periapsis and (for a bound orbit, e below 1) apoapsis positions relative to the attractor, in metres, from the elements: the true-anomaly 0 and pi states.
    /// </summary>
    public static void ApsisPositions(double mu, OrbitalElements elements, out Vec3 periapsis, out Vec3? apoapsis)
    {
        if (elements.Eccentricity < 1.0 - 1e-10)
        {
            periapsis = TwoBody.StateFromTrueAnomaly(mu, elements, 0.0).Position;
            apoapsis = TwoBody.StateFromTrueAnomaly(mu, elements, System.Math.PI).Position;
            return;
        }
        // Open orbit: the state at the time of periapsis passage (the true-anomaly entry point needs a bound ellipse).
        var n = TwoBody.MeanMotion(mu, elements.SemiMajorAxis);
        periapsis = TwoBody.StateFromElements(mu, elements, elements.Epoch - elements.MeanAnomaly / n).Position;
        apoapsis = null;
    }

    /// <summary>The label of a marker: "Pe 150.0 km" / "Ap 1,234 m".</summary>
    public static string MarkerLabel(OrbitMarkerKind kind, double altitudeMetres) =>
        (kind == OrbitMarkerKind.Periapsis ? "Pe " : "Ap ") + HudText.FormatDistance(altitudeMetres);

    private static bool IsFinite(Vec3 v) =>
        double.IsFinite(v.X) && double.IsFinite(v.Y) && double.IsFinite(v.Z);

    // ---- Cached geometry (shared by both heads) --------------------------------------------------------------------------------------

    /// <summary>
    /// A body's parent-relative orbit, rebuilt only when the shape elements, attractor or sample count change. Null for a degenerate orbit.
    /// </summary>
    public CachedBodyOrbit? GetBodyOrbit(int bodyId, double mu, OrbitalElements elements, int attractorId, int samples)
    {
        if (_bodyCache.TryGetValue(bodyId, out var cached) && cached.Matches(elements, attractorId, samples))
            return cached;

        var reuse = cached is not null && cached.ParentRelative.Length == samples ? cached.ParentRelative : null;
        if (!TryBuildBodyOrbit(mu, elements, samples, reuse, out var points, out var loop))
        {
            _bodyCache.Remove(bodyId);
            return null;
        }

        cached ??= new CachedBodyOrbit();
        cached.ParentRelative = points;
        cached.Count = points.Length;
        cached.Loop = loop;
        cached.Remember(elements, attractorId, samples);
        _bodyCache[bodyId] = cached;
        return cached;
    }

    /// <summary>
    /// The vessel's forward path (patched conic), served from the cache while the shape elements are unchanged and the path still reaches the present, and
    /// rebuilt at most every <see cref="VesselPathRebuildIntervalSeconds"/> of <paramref name="nowSeconds"/> while they change (a burn). Null when there is
    /// no path of two or more points.
    /// </summary>
    public ForwardOrbitPath.Result? GetVesselPath(SimWorld world, int key, RailsVessel vessel, int samples, double nowSeconds)
    {
        var el = vessel.Elements;
        _vesselCache.TryGetValue(key, out var cached);
        if (cached is not null && cached.Matches(el, vessel.DominantBodyId, samples) && PathStillValid(cached.Path, world.UniversalTime))
            return cached.Path;

        if (cached is not null
            && cached.Path is not null
            && cached.AttractorId == vessel.DominantBodyId
            && cached.Samples == samples
            && nowSeconds - cached.LastRebuildTime < VesselPathRebuildIntervalSeconds
            && PathStillValid(cached.Path, world.UniversalTime))
            return cached.Path;

        if (cached is not null)
            VesselCacheMisses++;

        var path = ForwardOrbitPath.Sample(
            vessel, world.Bodies, world.BodyPositions, world.BodyVelocities, world.UniversalTime, samples);
        if (path.Current.Count < 2)
        {
            _vesselCache.Remove(key);
            return null;
        }

        _vesselCache[key] = new CachedVesselPath
        {
            Path = path,
            SemiMajorAxis = el.SemiMajorAxis,
            Eccentricity = el.Eccentricity,
            Inclination = el.Inclination,
            Lan = el.LongitudeOfAscendingNode,
            Aop = el.ArgumentOfPeriapsis,
            AttractorId = vessel.DominantBodyId,
            Samples = samples,
            LastRebuildTime = nowSeconds,
        };
        return path;
    }

    /// <summary>Drops cached body orbits whose id is not in <paramref name="keep"/>.</summary>
    public void RemoveBodyOrbitsExcept(ISet<int> keep) => RemoveExcept(_bodyCache, keep);

    /// <summary>Drops cached vessel paths whose vessel index is not in <paramref name="keep"/>.</summary>
    public void RemoveVesselPathsExcept(ISet<int> keep) => RemoveExcept(_vesselCache, keep);

    private static void RemoveExcept<T>(Dictionary<int, T> dict, ISet<int> keep)
    {
        List<int>? stale = null;
        foreach (var key in dict.Keys)
        {
            if (!keep.Contains(key))
                (stale ??= new List<int>()).Add(key);
        }
        if (stale is null)
            return;
        foreach (var key in stale)
            dict.Remove(key);
    }

    // ---- The whole set (the Godot head) ----------------------------------------------------------------------------------------------

    private static BodyRecord? Find(IReadOnlyList<BodyRecord> bodies, int id)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Id == id)
                return bodies[i];
        }
        return null;
    }

    private OrbitLine Line(OrbitLineKind kind, int ownerId)
    {
        var key = ((long)kind << 32) | (uint)ownerId;
        if (!_lines.TryGetValue(key, out var line))
        {
            line = new OrbitLine(kind, ownerId);
            _lines[key] = line;
        }
        return line;
    }

    private static void Fill(OrbitLine line, IReadOnlyList<Vec3> relative, int count, Vec3 centre, Vec3 origin, bool closed, int attractorId)
    {
        if (line.Points.Length < count)
            line.Points = new Vec3[count];
        var shift = centre - origin;
        for (var i = 0; i < count; i++)
            line.Points[i] = shift + relative[i];
        line.Count = count;
        line.Closed = closed;
        line.AttractorId = attractorId;
    }

    private void FillPath(
        OrbitLine line, IReadOnlyList<ForwardOrbitPath.Point> pts, int attractorId, Vec3 centre, Vec3 origin, double ut, bool loop)
    {
        var start = StartIndex(pts, ut);
        var n = loop ? pts.Count : pts.Count - start;
        line.Count = 0;
        if (n < 2)
            return;
        if (line.Points.Length < n)
            line.Points = new Vec3[n];
        var shift = centre - origin;
        for (var i = 0; i < n; i++)
            line.Points[i] = shift + (loop ? pts[(start + i) % pts.Count] : pts[start + i]).Relative;
        line.Count = n;
        line.Closed = loop;
        line.AttractorId = attractorId;
    }

    /// <summary>
    /// The lines and markers to draw for this world (plan 269). Body orbits by <see cref="IsBodyOrbitVisible"/>, then the query's vessel: its path (and the one
    /// patch it leads to, anchored at the crossing) unless hidden, with periapsis and apoapsis markers. Positions are inertial doubles relative to <see cref="OrbitLineQuery.Origin"/>;
    /// the result and its lines are reused by the next call.
    /// </summary>
    public OrbitLineSet Sample(SimWorld world, in OrbitLineQuery query, OrbitLineSet? reuse = null)
    {
        var set = reuse ?? new OrbitLineSet();
        set.Lines.Clear();
        set.Markers.Clear();
        set.Origin = query.Origin;
        var closeMultiple = query.CloseMultiplier > 0 ? query.CloseMultiplier : DefaultCloseMultiplier;
        var soiMultiple = query.SoiMultiplier > 0 ? query.SoiMultiplier : DefaultSoiMultiplier;
        var tier = ComputeTier(query.OrbitMetres, query.FocusBodyRadiusMetres, closeMultiple, soiMultiple);
        set.Tier = tier;

        var bodySamples = System.Math.Max(MinBodyOrbitSamples, SamplesPerOrbit);
        var seen = new HashSet<int>();
        foreach (var body in world.Bodies)
        {
            if (body.Ephemeris is not BodyEphemeris eph || body.ParentId is not int parentId)
                continue;
            seen.Add(body.Id);
            if (!IsBodyOrbitVisible(tier, body.Id, parentId, query.FocusBodyId, query.HasCraftFocus, query.OrbitMetres, out var dimmed))
                continue;
            if (Find(world.Bodies, parentId) is not BodyRecord parent)
                continue;
            var cache = GetBodyOrbit(body.Id, parent.Mu, eph.Elements, parentId, bodySamples);
            if (cache is null)
                continue;
            world.BodyPositions.TryGetValue(parentId, out var centre);
            var line = Line(OrbitLineKind.Body, body.Id);
            Fill(line, cache.ParentRelative, cache.Count, centre, query.Origin, cache.Loop, parentId);
            line.Dimmed = dimmed;
            set.Lines.Add(line);
        }
        RemoveBodyOrbitsExcept(seen);

        var index = query.VesselIndex;
        var vesselKeep = new HashSet<int>();
        if (index >= 0 && index < world.Vessels.Count)
        {
            vesselKeep.Add(index);
            SampleVessel(world, query, tier, index, set);
        }
        RemoveVesselPathsExcept(vesselKeep);
        return set;
    }

    private void SampleVessel(SimWorld world, in OrbitLineQuery query, OrbitLodTier tier, int index, OrbitLineSet set)
    {
        var hideMetres = query.CraftOrbitHideMetres > 0 ? query.CraftOrbitHideMetres : DefaultCraftOrbitHideMetres;
        if (query.VesselLandedOrCrashed
            || HideVesselOrbitForCloseCamera(query.HasCraftFocus, query.MapView, query.OrbitMetres, hideMetres))
            return;
        var vessel = world.Vessels[index].Vessel;
        if (!IsVesselOrbitVisible(vessel.DominantBodyId == StarBodyId, query.MapView, tier))
            return;

        var samples = System.Math.Max(3, query.Burning ? SamplesWhileBurning : SamplesPerOrbit);
        var path = GetVesselPath(world, index, vessel, samples, query.NowSeconds);
        if (path is null || path.Current.Count < 2)
            return;

        var ut = world.UniversalTime;
        world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var centre);
        var current = Line(OrbitLineKind.Vessel, index);
        FillPath(current, path.Current, vessel.DominantBodyId, centre, query.Origin, ut, path.Loop);
        if (current.Count >= 2)
            set.Lines.Add(current);

        if (path.Next.Count >= 2 && path.NextBodyId is int nextId)
        {
            // The patch is about the next body where it will be when the path gets there, not where it is now: the centre that makes the patch's first
            // point the crossing, which is the last point of the current segment. (The Unity head draws it about the body's present position.)
            var crossing = path.Current[path.Current.Count - 1].Relative;
            var nextCentre = centre + crossing - path.Next[0].Relative;
            var patch = Line(OrbitLineKind.Patch, index);
            FillPath(patch, path.Next, nextId, nextCentre, query.Origin, ut, loop: false);
            if (patch.Count >= 2)
                set.Lines.Add(patch);
        }

        if (path.Transfer.Count >= 2 && path.TransferAttractorId is int transferId)
        {
            world.BodyPositions.TryGetValue(transferId, out var transferCentre);
            var escape = Line(OrbitLineKind.Escape, index);
            FillPath(escape, path.Transfer, transferId, transferCentre, query.Origin, ut, loop: false);
            if (escape.Count >= 2)
                set.Lines.Add(escape);
        }

        if (Find(world.Bodies, vessel.DominantBodyId) is BodyRecord attractor && attractor.Mu > 0)
        {
            var radius = attractor.EquatorialRadius ?? 0.0;
            ApsisPositions(attractor.Mu, vessel.Elements, out var pe, out var ap);
            var shift = centre - query.Origin;
            set.Markers.Add(new OrbitMarker(OrbitMarkerKind.Periapsis, shift + pe, pe.Magnitude - radius,
                MarkerLabel(OrbitMarkerKind.Periapsis, pe.Magnitude - radius)));
            if (ap is Vec3 apPosition)
                set.Markers.Add(new OrbitMarker(OrbitMarkerKind.Apoapsis, shift + apPosition, apPosition.Magnitude - radius,
                    MarkerLabel(OrbitMarkerKind.Apoapsis, apPosition.Magnitude - radius)));
        }
    }
}
