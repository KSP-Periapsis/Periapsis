// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;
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

    /// <summary>Plan 270: the planned orbit after a manoeuvre node (one per node, <see cref="OrbitLine.OwnerId"/> is the node index).</summary>
    GhostCurrent,

    /// <summary>Plan 270: the planned patch about the body a planned orbit enters (one per node).</summary>
    GhostPatch,

    /// <summary>Plan 270: the planned transfer arc about the parent body after leaving a sphere of influence (one per node).</summary>
    GhostTransfer,

    /// <summary>Plan 384: a patch after the first one (the path leaves the encounter sphere and goes on). <see cref="OrbitLine.OwnerId"/> is vessel index * 8 + the patch index.</summary>
    PatchLater,

    /// <summary>Plan 384: the same for a planned orbit: node index * 8 + the patch index.</summary>
    GhostPatchLater,

    /// <summary>Plan 426: the ghost orbit of a contract's orbit target. <see cref="OrbitLine.OwnerId"/> is <see cref="ContractOrbitTarget.OwnerId"/>; <see cref="OrbitLine.Matched"/> is true while the controlled vessel meets it.</summary>
    Contract,
}

/// <summary>Periapsis or apoapsis.</summary>
public enum OrbitMarkerKind
{
    Periapsis,
    Apoapsis,

    /// <summary>Plan 384: where the path enters a sphere of influence (labelled with the time to it).</summary>
    Encounter,

    /// <summary>Plan 384: where the path leaves a sphere of influence.</summary>
    Escape,

    /// <summary>Plan 739: where the vessel's orbit crosses the target's orbital plane going up (relative ascending node); the label carries the relative inclination.</summary>
    AscendingNode,

    /// <summary>Plan 739: the opposite crossing (relative descending node).</summary>
    DescendingNode,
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

    /// <summary>Plan 382: strength 0..1 of a body orbit (a moon orbit too small on screen is faint rather than hidden).</summary>
    public float Alpha { get; internal set; } = 1f;

    /// <summary>Plan 426: for a <see cref="OrbitLineKind.Contract"/> line, true while the controlled vessel meets the orbit.</summary>
    public bool Matched { get; internal set; }

    /// <summary>Plan 1655: the brightness (0..1, multiplies the colour) at the first and the last point of a line on a long path; 1 and 1 for no gradient.</summary>
    public float FadeStart { get; internal set; } = 1f;

    public float FadeEnd { get; internal set; } = 1f;
}

/// <summary>Which limit of a contract's orbit a ghost orbit's marker stands for (plan 426).</summary>
public enum ContractMarkerKind
{
    Periapsis,

    Apoapsis,

    /// <summary>The inclination: marked at the orbit's highest point.</summary>
    Inclination,

    /// <summary>Plan 636: where the orbit crosses the equator going north.</summary>
    AscendingNode,

    /// <summary>Plan 636: where the orbit crosses the equator going south.</summary>
    DescendingNode,

    /// <summary>Plan 636: a chevron on the line; <see cref="ContractOrbitMarker.Direction"/> is the way the orbit is travelled there.</summary>
    Direction,
}

/// <summary>Plan 426: a marker of a contract's ghost orbit: inertial metres from the set's origin, its text, the limit it stands for and whether the orbit is matched. Plan 636: <see cref="Direction"/> is the unit velocity direction at a <see cref="ContractMarkerKind.Direction"/> marker.</summary>
public readonly record struct ContractOrbitMarker(string Key, Vec3 Position, string Label, bool Matched, ContractMarkerKind Kind, Vec3 Direction = default);

/// <summary>A periapsis or apoapsis marker: its position (inertial metres from the set's origin), its height above the attractor's equatorial radius and its label.</summary>
/// <remarks>Plan 331: <see cref="NodeIndex"/> is the manoeuvre node whose planned orbit the marker is on, -1 for the vessel's own orbit.</remarks>
/// <remarks>Plan 334: <see cref="VesselIndex"/> is the vessel the marker belongs to (the query's one in a flight; any of them in the tracking station).</remarks>
/// <remarks>Plan 384: <see cref="PatchIndex"/> is the patch (0 the first about the encounter body) of a marker in <see cref="OrbitLineSet.PatchMarkers"/>; <see cref="Ut"/> is the time of an encounter or escape.</remarks>
public readonly record struct OrbitMarker(OrbitMarkerKind Kind, Vec3 Position, double AltitudeMetres, string Label, int NodeIndex = -1, int VesselIndex = -1, int PatchIndex = -1, double Ut = 0.0);

/// <summary>What <see cref="OrbitLines.Sample"/> returns: the lines and markers to draw this frame.</summary>
public sealed class OrbitLineSet
{
    public Vec3 Origin { get; internal set; }
    public OrbitLodTier Tier { get; internal set; }
    public List<OrbitLine> Lines { get; } = new();
    public List<OrbitMarker> Markers { get; } = new();

    /// <summary>Plan 331: the periapsis and apoapsis of each planned orbit (after a manoeuvre node), as <see cref="Markers"/> are of the vessel's own; <see cref="OrbitMarker.NodeIndex"/> says which node.</summary>
    public List<OrbitMarker> PlannedMarkers { get; } = new();

    /// <summary>
    /// Plan 384: the markers on encounter patches, the vessel's own (<see cref="OrbitMarker.NodeIndex"/> -1) and each planned orbit's: encounter and escape at the sphere crossings
    /// with their times, the closest approach (periapsis, with altitude) and, for a closed orbit inside, the apoapsis.
    /// </summary>
    public List<OrbitMarker> PatchMarkers { get; } = new();

    /// <summary>Plan 270: one marker per manoeuvre node of the query's plan (empty without a plan).</summary>
    public List<ManoeuvreNodeMarker> NodeMarkers { get; } = new();

    /// <summary>Plan 270: the sampled paths a node can be placed on or retimed along, for <see cref="ManoeuvreEditing.TryClosestOnPath"/>.</summary>
    public List<PickPath> PickPaths { get; } = new();

    /// <summary>Plan 426: the markers of the contract ghost orbits drawn (two for each: periapsis, apoapsis).</summary>
    public List<ContractOrbitMarker> ContractMarkers { get; } = new();

    /// <summary>
    /// Plan 1654: each moon's far-zoom fade this frame (<see cref="OrbitLines.MoonScreenFade"/>, 1 for a kept moon), keyed by body id; a body not in it (a planet, the star, or a
    /// moon outside the map view) is not faded by it. The head fades the moon's marker and name with it.
    /// </summary>
    public Dictionary<int, float> MoonFade { get; } = new();
}

/// <summary>
/// Plan 270: where a manoeuvre node is and which way its burn points. <see cref="Position"/> is inertial metres from the set's origin; <see cref="BurnDirection"/>
/// is a unit inertial vector (the node's Δv in the orbital frame at its own epoch) or null when the Δv is zero or the frame is undefined.
/// </summary>
public readonly record struct ManoeuvreNodeMarker(int Index, bool Selected, Vec3 Position, Vec3? BurnDirection, double DeltaVMagnitude);

/// <summary>
/// Plan 270: a sampled path with its UTs, for picking. <see cref="Index"/> is the path a node starts from: 0 is the vessel's own path, i + 1 the planned
/// orbit after node i (so the path node i is on, and is retimed along, is the one with index i). The points are attractor-relative; <see cref="Centre"/> is
/// the attractor's position in inertial metres from the set's origin. One index can have up to three entries (the orbit, a patch, a transfer arc).
/// </summary>
public sealed class PickPath
{
    internal PickPath(int index, IReadOnlyList<ForwardOrbitPath.Point> points, Vec3 centre, bool loop, int attractorId = -1, bool later = false)
    {
        Index = index;
        Points = points;
        Centre = centre;
        Loop = loop;
        AttractorId = attractorId;
        Later = later;
    }

    public int Index { get; }
    public IReadOnlyList<ForwardOrbitPath.Point> Points { get; }
    public Vec3 Centre { get; }
    public bool Loop { get; }

    /// <summary>Plan 1562: the body the points are relative to (-1 when not recorded).</summary>
    public int AttractorId { get; }

    /// <summary>Plan 1562: true for a patch after the path's own first segment (an encounter, what follows it, a transfer arc): a node on it starts from a body other than the vessel's.</summary>
    public bool Later { get; }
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

    /// <summary>
    /// Plan 705: while the first node is being burned, the vessel state right after that node as planned when the burn began. The planned path starts from it, so it stays as planned
    /// while the current path changes with the burn (without it the plan was rebuilt from the vessel's changing state and the node's shrinking Δv, and its later patches drifted).
    /// </summary>
    public RailsVessel? PinnedFirstPostBurn;

    /// <summary>Plan 382: viewport height in pixels over twice the tangent of half the vertical field of view (0 when unknown: every moon orbit then counts as tiny on screen).</summary>
    public double PixelsPerRadian;

    /// <summary>Plan 382: the parent of <see cref="FocusBodyId"/> (0 or less when none or unknown).</summary>
    public int FocusParentId;

    /// <summary>Plan 417: true while the tracking station's level draws orbits only: the patches after the current orbit (the encounter, the escape) and the planned ones are not drawn.</summary>
    public bool NoPatchedConics;

    /// <summary>The vessel whose path is drawn (the primary one); -1 for none.</summary>
    public int VesselIndex;

    /// <summary>The vessel rests or has crashed: its elements are bookkeeping, no path is drawn (plan 011).</summary>
    public bool VesselLandedOrCrashed;

    /// <summary>The vessel is under thrust: the path is sampled coarsely.</summary>
    public bool Burning;

    /// <summary>Real time in seconds, for the rebuild throttle.</summary>
    public double NowSeconds;

    /// <summary>
    /// Plan 385: more than 0 while a manoeuvre node is being dragged, and then the milliseconds a frame the planned-orbit rebuild may use (from the graphics preset, <c>GraphicsQualityRules.NodeDragBudgetMs</c>):
    /// the preview is rebuilt as often as that allows, with <see cref="OrbitLines.DragSamplesPerSegment"/> samples, and rebuilt in full quality once the drag ends.
    /// </summary>
    public double DragBudgetMs;

    /// <summary>Plan 385 diagnostic (the before pictures and numbers): a node sits at the planned orbit's own first sample, which lags a drag until the next rebuild, as before the plan.</summary>
    public bool LegacyNodeMarker;

    /// <summary>Close-up multiple of the focus radius (default 8).</summary>
    public double CloseMultiplier;

    /// <summary>SOI multiple of the focus radius (default 15).</summary>
    public double SoiMultiplier;

    /// <summary>Camera-to-craft distance below which the craft's own path is hidden (default 400 m).</summary>
    public double CraftOrbitHideMetres;

    /// <summary>
    /// Plan 334 (the tracking station): draw the path and apsides of every vessel of the world, not only <see cref="VesselIndex"/>; no manoeuvre plan is sampled. A released clamp has none,
    /// and neither has a vessel on the ground (a held vessel, or one in <see cref="LandedVessels"/>).
    /// </summary>
    public bool AllVessels;

    /// <summary>
    /// Plan 334: with <see cref="AllVessels"/>, the vessel drawn at full resolution (the selected one; -1 for none). Every other vessel's path is sampled with <see cref="OtherVesselSamples"/> points when that is
    /// above zero: a station with 30 vessels would otherwise copy and draw 30 times 2,048 points every frame, for lines the player is not looking at.
    /// </summary>
    public int DetailVessel;

    /// <summary>Plan 334: samples per orbit of the vessels that are not <see cref="DetailVessel"/> (0: the same as the others).</summary>
    public int OtherVesselSamples;

    /// <summary>Plan 334: with <see cref="AllVessels"/>, the indices of vessels that rest on the ground and so have no path drawn (their elements are bookkeeping).</summary>
    public ISet<int>? LandedVessels;

    /// <summary>Plan 270: the manoeuvre plan whose planned orbits, node markers and burn directions are sampled; null for none.</summary>
    public ManoeuvrePlan? Plan;

    /// <summary>Plan 416: another vessel whose own path is drawn as well (the target vessel in a flight's map); -1 for none. Without <see cref="AllVessels"/> only <see cref="VesselIndex"/> was sampled.</summary>
    public int TargetVessel;

    /// <summary>Plan 739: the target body (-1 for none); its orbit about the vessel's own body gives relative nodes as a vessel target's does.</summary>
    public int TargetBody;

    /// <summary>Plan 426: the orbits the contracts ask for, drawn as ghost orbits about their bodies with a marker at periapsis and apoapsis; null for none.</summary>
    public IReadOnlyList<ContractOrbitTarget>? ContractOrbits;

    /// <summary>
    /// Plan 1654: the moons never hidden by the far-zoom rule (<see cref="OrbitLines.MoonScreenFade"/>): the focus, the target, the body the craft is in, a body its path enters. Null: none kept.
    /// </summary>
    public IReadOnlyCollection<int>? KeepMoonIds;

    public static OrbitLineQuery Default => new()
    {
        FocusBodyId = -1,
        VesselIndex = -1,
        TargetVessel = -1,
        TargetBody = -1,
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

    /// <summary>
    /// Where the next body is, in inertial metres, at the crossing the current segment ends at: the centre that puts the patch's first point on the current
    /// segment's last point (plan 298; both heads draw the patch about it, so it starts where the line ends on a moving body).
    /// </summary>
    public static Vec3 PatchCentre(Vec3 currentCentre, IReadOnlyList<ForwardOrbitPath.Point> current, IReadOnlyList<ForwardOrbitPath.Point> next) =>
        currentCentre + current[current.Count - 1].Relative - next[0].Relative;

    /// <summary>Plan 1587: the same for a result, whose crossing is on its current segment (an encounter some revolutions on, the segment one revolution drawn once) or at its end.</summary>
    public static Vec3 PatchCentre(Vec3 currentCentre, ForwardOrbitPath.Result path) =>
        path.Crossing is { } crossing ? currentCentre + crossing.Relative - path.Next[0].Relative : PatchCentre(currentCentre, path.Current, path.Next);

    public const double DefaultCraftOrbitHideMetres = 400.0;

    /// <summary>Minimum seconds between vessel path rebuilds (~20 Hz).</summary>
    public const double VesselPathRebuildIntervalSeconds = 0.05;

    /// <summary>Relative tolerance for element comparison: the rails step round-trips the state every tick and leaves ~1e-12 noise a burn dwarfs.</summary>
    public const double ElementsRelativeTolerance = 1e-9;

    /// <summary>The body id of the star in stock content (planet orbits are the ones whose parent is it).</summary>
    public const int StarBodyId = 1;

    /// <summary>A vessel path being built on a worker (plan 1724): the inputs it was started with, so the result is installed as what it is.</summary>
    private sealed class PendingVesselPath
    {
        public System.Threading.Tasks.Task<ForwardOrbitPath.Result>? Task;
        public OrbitalElements Elements;
        public int AttractorId, Samples, Revolutions;
        public double NowSeconds;
    }

    private sealed class CachedVesselPath
    {
        public ForwardOrbitPath.Result? Path;
        public double SemiMajorAxis, Eccentricity, Inclination, Lan, Aop;
        public int AttractorId, Samples, Revolutions;
        public double LastRebuildTime;
        public PendingVesselPath? Pending;

        public bool Matches(in OrbitalElements el, int attractorId, int samples, int revolutions) =>
            Path is not null
            && Samples == samples
            && Revolutions == revolutions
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

    /// <summary>
    /// Plan 1724: a rebuild of a vessel path that is already drawn runs on a worker thread, and the line keeps the path it has until the new one is ready (one
    /// rebuild interval late at most). The first path of a vessel, or one the old path no longer covers, is still built at once. Off by default (the sim's
    /// answers are then the same in the same frame); the map view turns it on.
    /// </summary>
    public bool RebuildOnWorker { get; set; }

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

    /// <summary>Moon orbits are not drawn farther out than this (sim metres; the Unity head's 120 display units at its 1e-6 map factor). Legacy: the Unity head (frozen) still uses <see cref="IsBodyOrbitVisible"/>; plan 382 replaced it for the Godot map by <see cref="BodyOrbitAlpha"/>.</summary>
    public const double MoonOrbitFarthestMetres = 1.2e8;

    /// <summary>Legacy rule of plans 269 (see <see cref="MoonOrbitFarthestMetres"/>); not used by <see cref="Sample"/>.</summary>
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

    /// <summary>Plan 382: a moon orbit this many pixels across (radius on screen) or more is drawn at full strength, and its moon can be picked.</summary>
    public const double MoonOrbitFullPixels = 25.0;

    /// <summary>Plan 382: at or below this many pixels a moon orbit is only a faint line (<see cref="MoonOrbitFaintAlpha"/>).</summary>
    public const double MoonOrbitFaintPixels = 8.0;

    /// <summary>Plan 382: under this many pixels a moon orbit (outside the focus's family) is not drawn at all; the faint line fades in from here.</summary>
    public const double MoonOrbitInvisiblePixels = 3.0;

    /// <summary>Plan 382: the strength of a moon orbit too small to read on screen.</summary>
    public const float MoonOrbitFaintAlpha = 0.12f;

    /// <summary>Plan 382: the pixel radius from which a moon is a separate pick target and marker (below it the parent stands for it).</summary>
    public const double MoonPickPixels = 20.0;

    /// <summary>Plan 1654: in the map, a moon whose orbit is at most this many pixels of radius on screen is hidden (line, marker, name), its own family's moons too, unless kept.</summary>
    public const double MoonHidePixels = 6.0;

    /// <summary>Plan 1654: from this many pixels of orbit radius a moon is shown in full again (smooth between <see cref="MoonHidePixels"/> and this).</summary>
    public const double MoonShowPixels = 12.0;

    /// <summary>
    /// Plan 1654: how much of a moon the far-zoom rule leaves, 0 to 1, from its orbit's apparent radius in pixels: 0 at or under <see cref="MoonHidePixels"/>, 1 from
    /// <see cref="MoonShowPixels"/>, smooth between. With the planets in view a moon's orbit is a speck on its planet and its name and marker sit over the planet's.
    /// </summary>
    public static float MoonScreenFade(double apparentPixels)
    {
        var t = System.Math.Clamp((apparentPixels - MoonHidePixels) / (MoonShowPixels - MoonHidePixels), 0.0, 1.0);
        return (float)(t * t * (3.0 - (2.0 * t)));
    }

    /// <summary>How big an orbit of <paramref name="orbitRadiusMetres"/> about a centre <paramref name="centreDistanceMetres"/> from the focus looks, in pixels of radius (the camera is <paramref name="cameraMetres"/> from the focus).</summary>
    public static double ApparentOrbitPixels(double orbitRadiusMetres, double centreDistanceMetres, double cameraMetres, double pixelsPerRadian)
    {
        if (pixelsPerRadian <= 0.0)
            return 0.0;
        var distance = System.Math.Sqrt((cameraMetres * cameraMetres) + (centreDistanceMetres * centreDistanceMetres));
        return distance <= 0.0 ? 0.0 : orbitRadiusMetres / distance * pixelsPerRadian;
    }

    /// <summary>Plan 1565: in the map, a vessel (not the active one, the target or the selected one) about a planet or moon is hidden (marker and orbit line) while that body's sphere of influence is under this many pixels of radius.</summary>
    public const double FarVesselHideSoiPixels = 5.0;

    /// <summary>
    /// Plan 1565: how big body <paramref name="bodyId"/>'s sphere of influence looks, in pixels of radius, from a camera <paramref name="cameraMetres"/> from the focus at <paramref name="origin"/>.
    /// <see cref="double.MaxValue"/> when it cannot be told (unknown body or projection), so nothing is hidden on a guess.
    /// </summary>
    public static double SoiApparentPixels(SimWorld world, int bodyId, Vec3 origin, double cameraMetres, double pixelsPerRadian)
    {
        if (pixelsPerRadian <= 0.0 || Find(world.Bodies, bodyId) is not BodyRecord body || !world.BodyPositions.TryGetValue(bodyId, out var centre))
            return double.MaxValue;
        return ApparentOrbitPixels(body.SphereOfInfluenceRadius, (centre - origin).Magnitude, cameraMetres, pixelsPerRadian);
    }

    /// <summary>Plan 1565: true when a vessel's marker and orbit line are left out because the camera is so far out that its parent sphere is a few pixels wide (a vessel about the star always stays; <paramref name="keep"/> for the active vessel, the target and the selected one).</summary>
    public static bool HideVesselAtFarZoom(bool mapView, bool keep, bool starOrbit, double parentSoiPixels) =>
        mapView && !keep && !starOrbit && parentSoiPixels < FarVesselHideSoiPixels;

    /// <summary>Plan 382: the body whose moons are the focus's family: the focus body itself, or (focus is a moon) its parent. -1 for none.</summary>
    public static int FamilyBodyId(int focusBodyId, int focusParentId) =>
        focusBodyId < 0 ? -1 : focusParentId > 0 && focusParentId != StarBodyId ? focusParentId : focusBodyId;

    /// <summary>
    /// Plan 382: how strongly a body's orbit is drawn, 0 (not at all) to 1. A planet's orbit (parent is the star) always, in the map; in a flight view only
    /// at the system tier. A moon's orbit in full when its parent is the focus's family (the focused body, or a moon of the focused body's parent), else by its
    /// apparent size: full from <see cref="MoonOrbitFullPixels"/>, fading smoothly to <see cref="MoonOrbitFaintAlpha"/> at <see cref="MoonOrbitFaintPixels"/> and below it, and not drawn under <see cref="MoonOrbitInvisiblePixels"/>.
    /// With a craft focus in a flight view only the focus body's moons. <paramref name="dimmed"/> for the focused body's own orbit.
    /// </summary>
    public static float BodyOrbitAlpha(
        OrbitLodTier tier, bool mapView, int bodyId, int parentId, int focusBodyId, int familyBodyId, bool hasCraftFocus, double apparentPixels, out bool dimmed, float systemFade = 1f)
    {
        var alpha = BodyOrbitAlphaUnfaded(tier, mapView, bodyId, parentId, focusBodyId, familyBodyId, hasCraftFocus, apparentPixels, out dimmed);
        // Plan 508: lines outside the focused system's family fade out while the camera is close on that system.
        var outsideFamily = parentId == StarBodyId || familyBodyId < 0 || parentId != familyBodyId;
        return outsideFamily ? alpha * systemFade : alpha;
    }

    /// <summary>Plan 508: the camera distance, in the focused system's extents, inside which the lines outside the system are hidden entirely.</summary>
    public const double SystemLinesHiddenExtents = 3.0;

    /// <summary>Plan 508: the camera distance, in the focused system's extents, from which the lines outside the system are drawn in full again (smooth between).</summary>
    public const double SystemLinesShownExtents = 6.0;

    /// <summary>Plan 508: the system a focused planet's moons make is at least this many of its radii across (a planet with no or very near moons).</summary>
    public const double SystemMinRadii = 6.0;

    /// <summary>Plan 508: how far a planet's system reaches: the farthest point of its moons' orbits, never under <see cref="SystemMinRadii"/> of its radii.</summary>
    public static double SystemExtentMetres(SimWorld world, int planetId)
    {
        var extent = 0.0;
        foreach (var body in world.Bodies)
        {
            if (body.Id == planetId && body.EquatorialRadius is double radius)
                extent = SystemMinRadii * radius;
        }
        foreach (var body in world.Bodies)
        {
            if (body.ParentId == planetId && body.Ephemeris is BodyEphemeris eph)
                extent = System.Math.Max(extent, System.Math.Abs(eph.Elements.SemiMajorAxis) * (1.0 + eph.Elements.Eccentricity));
        }
        return extent;
    }

    /// <summary>Plan 508: 0 while the camera is close on the system (<paramref name="systemExtentMetres"/> its radius), 1 when pulled back, smooth between.</summary>
    public static float SystemLinesFade(double cameraMetres, double systemExtentMetres)
    {
        if (systemExtentMetres <= 0.0)
            return 1f;
        var t = System.Math.Clamp((cameraMetres / systemExtentMetres - SystemLinesHiddenExtents) / (SystemLinesShownExtents - SystemLinesHiddenExtents), 0.0, 1.0);
        return (float)(t * t * (3.0 - (2.0 * t)));
    }

    private static float BodyOrbitAlphaUnfaded(
        OrbitLodTier tier, bool mapView, int bodyId, int parentId, int focusBodyId, int familyBodyId, bool hasCraftFocus, double apparentPixels, out bool dimmed)
    {
        dimmed = false;
        if (parentId == StarBodyId)
        {
            // Plan 435: the planet the view is about (the focused body, or the parent of the focused moon) is at the middle of its own system, and its orbit round the star is a straight
            // line through it there; it shows at the system scale only.
            if (mapView && bodyId >= 0 && bodyId == familyBodyId && tier != OrbitLodTier.System)
                return 0f;
            return mapView || tier == OrbitLodTier.System ? 1f : 0f;
        }
        if (!mapView)
        {
            if (tier == OrbitLodTier.System)
                return 0f;
            if (hasCraftFocus)
                return parentId == focusBodyId ? 1f : 0f;
        }
        if (familyBodyId >= 0 && parentId == familyBodyId)
        {
            dimmed = bodyId == focusBodyId && tier == OrbitLodTier.Soi;
            return 1f;
        }
        if (apparentPixels < MoonOrbitInvisiblePixels)
            return 0f; // a speck on its parent: nothing to read, and not worth a mesh
        var t = System.Math.Clamp((apparentPixels - MoonOrbitFaintPixels) / (MoonOrbitFullPixels - MoonOrbitFaintPixels), 0.0, 1.0);
        t = t * t * (3.0 - (2.0 * t));
        return (float)(MoonOrbitFaintAlpha + ((1.0 - MoonOrbitFaintAlpha) * t));
    }

    /// <summary>Plan 382: true when a moon is its own pick target and marker: its orbit is in the focus's family or wide enough on screen not to sit on its parent.</summary>
    public static bool IsMoonPickable(int parentId, int familyBodyId, double apparentPixels) =>
        parentId == StarBodyId || (familyBodyId >= 0 && parentId == familyBodyId) || apparentPixels >= MoonPickPixels;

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
            return ut < path.ValidUntilUt;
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
    public ForwardOrbitPath.Result? GetVesselPath(SimWorld world, int key, RailsVessel vessel, int samples, double nowSeconds, int revolutions = ForwardOrbitPath.DefaultRevolutions)
    {
        var el = vessel.Elements;
        _vesselCache.TryGetValue(key, out var cached);
        // Plan 1724: a worker's rebuild that finished is taken now (its inputs were the ones it was started with).
        if (cached?.Pending is { Task: { IsCompleted: true } } done)
        {
            cached.Pending = null;
            if (done.Task!.Status == System.Threading.Tasks.TaskStatus.RanToCompletion)
                cached = Install(key, cached, done.Task.Result, done.Elements, done.AttractorId, done.Samples, done.Revolutions, done.NowSeconds);
        }

        if (cached is not null && cached.Matches(el, vessel.DominantBodyId, samples, revolutions) && PathStillValid(cached.Path, world.UniversalTime))
            return cached.Path;

        if (cached is not null
            && cached.Path is not null
            && cached.AttractorId == vessel.DominantBodyId
            && cached.Samples == samples
            && cached.Revolutions == revolutions
            && nowSeconds - cached.LastRebuildTime < VesselPathRebuildIntervalSeconds
            && PathStillValid(cached.Path, world.UniversalTime))
            return cached.Path;

        // Plan 1724: the rebuild is due and the drawn path still covers the present: the worker builds the next one, the line keeps this one meanwhile.
        if (RebuildOnWorker
            && cached is not null
            && cached.Path is not null
            && cached.AttractorId == vessel.DominantBodyId
            && cached.Samples == samples
            && cached.Revolutions == revolutions
            && PathStillValid(cached.Path, world.UniversalTime))
        {
            cached.Pending ??= StartRebuild(world, vessel, samples, revolutions, nowSeconds);
            return cached.Path;
        }

        var path = ForwardOrbitPath.Sample(
            vessel, world.Bodies, world.BodyPositions, world.BodyVelocities, world.UniversalTime, samples, revolutions: revolutions);
        return Install(key, cached, path, el, vessel.DominantBodyId, samples, revolutions, nowSeconds)?.Path;
    }

    /// <summary>Plan 1724: a vessel path built on a worker, from copies of what the walk reads (the bodies and their places, taken now, and the vessel, which is immutable).</summary>
    private static PendingVesselPath StartRebuild(SimWorld world, RailsVessel vessel, int samples, int revolutions, double nowSeconds)
    {
        var bodies = new List<BodyRecord>(world.Bodies);
        var positions = new Dictionary<int, Vec3>(world.BodyPositions);
        var velocities = world.BodyVelocities is null ? null : new Dictionary<int, Vec3>(world.BodyVelocities);
        var ut = world.UniversalTime;
        var pending = new PendingVesselPath
        {
            Elements = vessel.Elements,
            AttractorId = vessel.DominantBodyId,
            Samples = samples,
            Revolutions = revolutions,
            NowSeconds = nowSeconds,
        };
        pending.Task = System.Threading.Tasks.Task.Run(() => ForwardOrbitPath.Sample(vessel, bodies, positions, velocities, ut, samples, revolutions: revolutions));
        return pending;
    }

    /// <summary>Stores a built path for <paramref name="key"/>; null (and the entry dropped) when it has fewer than two points.</summary>
    private CachedVesselPath? Install(
        int key, CachedVesselPath? previous, ForwardOrbitPath.Result path, OrbitalElements el, int attractorId, int samples, int revolutions, double nowSeconds)
    {
        if (previous is not null)
            VesselCacheMisses++;
        if (path.Current.Count < 2)
        {
            _vesselCache.Remove(key);
            return null;
        }

        var entry = new CachedVesselPath
        {
            Path = path,
            SemiMajorAxis = el.SemiMajorAxis,
            Eccentricity = el.Eccentricity,
            Inclination = el.Inclination,
            Lan = el.LongitudeOfAscendingNode,
            Aop = el.ArgumentOfPeriapsis,
            AttractorId = attractorId,
            Samples = samples,
            Revolutions = revolutions,
            LastRebuildTime = nowSeconds,
        };
        _vesselCache[key] = entry;
        return entry;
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

    // ---- Manoeuvre planning (plan 270; was in the Unity head's OrbitLineRenderer) ----------------------------------------------------

    /// <summary>A planned-orbit preview younger than this is served as it is, whatever the plan did not change (the path keeps up with the vessel).</summary>
    public const double GhostRefreshSeconds = 0.25;

    /// <summary>Minimum seconds between two preview rebuilds while the plan changes (a Δv handle drag, a burn): 200 ms is not told from continuous.</summary>
    public const double GhostLaunchThrottleSeconds = 0.2;

    /// <summary>Samples per planned segment.</summary>
    public const int GhostSamplesPerSegment = 1024;

    /// <summary>Plan 385: samples per planned segment while a node is dragged (a quarter of the full count: a line that follows the pointer needs the shape, not the detail).</summary>
    public const int DragSamplesPerSegment = 48;

    /// <summary>
    /// Plan 439: during a handle or retime drag the preview is rebuilt at most once in this many seconds of wall time (owner: every frame at 200 fps is too much). The throttle only
    /// defers: the plan hash is compared on every call, so the last dragged value is built as soon as the interval has passed, and the release builds the full one at once.
    /// </summary>
    public const double DragRebuildIntervalSeconds = 0.1;

    /// <summary>
    /// Plan 385: the shortest time between two rebuilds that keeps the average rebuild cost within the per-frame budget: a rebuild that costs <paramref name="costMs"/> against a budget of
    /// <paramref name="budgetMs"/> a frame is spread over <c>ceil(cost / budget)</c> frames of <paramref name="frameSeconds"/> each, so one that fits the budget runs every frame and a chain
    /// of interplanetary segments that costs ten times the budget runs every tenth frame (the interval is half a frame short of the whole number of frames, so frame-time jitter does not push
    /// a rebuild to the frame after). Zero for a cost that fits (or none measured yet).
    /// </summary>
    public static double MinRebuildIntervalSeconds(double costMs, double budgetMs, double frameSeconds)
    {
        if (budgetMs <= 0.0 || costMs <= budgetMs)
            return 0.0;
        var frames = System.Math.Ceiling(costMs / budgetMs);
        return (frames - 0.5) * System.Math.Clamp(frameSeconds, 1.0 / 240.0, 0.1);
    }

    /// <summary>
    /// Content hash of the plan: every node's burn epoch and all three Δv components. Any edit changes it, which is what forces the preview to be rebuilt
    /// (it used to key on the vessel and the node count alone, so editing a Δv never refreshed the line).
    /// </summary>
    public static int ComputePlanHash(ManoeuvrePlan plan, RailsVessel? pinnedFirstPostBurn = null)
    {
        unchecked
        {
            var h = 17;
            var nodes = plan.Nodes;
            for (var i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                h = h * 31 + n.UniversalTime.GetHashCode();
                // Plan 705: a pinned first node is what the burn began with, whatever Δv it has left.
                if (i == 0 && pinnedFirstPostBurn is not null)
                {
                    h = h * 31 + pinnedFirstPostBurn.Elements.GetHashCode();
                    h = h * 31 + pinnedFirstPostBurn.UniversalTime.GetHashCode();
                    continue;
                }
                h = h * 31 + n.DeltaVPrograde.GetHashCode();
                h = h * 31 + n.DeltaVNormal.GetHashCode();
                h = h * 31 + n.DeltaVRadial.GetHashCode();
            }
            return h;
        }
    }

    /// <summary>
    /// Whether a cached planned-orbit preview is still good: it exists (a failed build counts, so it is not retried every frame), it was built for this vessel,
    /// node count and plan content, and it is younger than <see cref="GhostRefreshSeconds"/>.
    /// </summary>
    public static bool GhostCacheValid(
        bool haveResult, int cachedVessel, int vessel, int cachedNodeCount, int nodeCount, int cachedHash, int hash, double ageSeconds) =>
        haveResult
        && cachedVessel == vessel
        && cachedNodeCount == nodeCount
        && cachedHash == hash
        && ageSeconds >= 0.0
        && ageSeconds < GhostRefreshSeconds;

    /// <summary>
    /// The position a path has at <paramref name="nodeUt"/>, interpolated between the two samples either side (the first or last sample when the time is outside
    /// the path); <see cref="Vec3.Zero"/> for a path of fewer than two points. Same frame as the points.
    /// </summary>
    public static Vec3 NodePosition(IReadOnlyList<ForwardOrbitPath.Point> points, double nodeUt)
    {
        if (points is null || points.Count < 2 || nodeUt < 0)
            return Vec3.Zero;
        var idx = StartIndex(points, nodeUt);
        if (idx <= 0)
            return points[0].Relative;
        if (idx >= points.Count)
            return points[points.Count - 1].Relative;
        var p0 = points[idx - 1];
        var p1 = points[idx];
        var span = p1.Ut - p0.Ut;
        var t = span > 1e-9 ? (nodeUt - p0.Ut) / span : 0.0;
        t = System.Math.Max(0.0, System.Math.Min(1.0, t));
        return new Vec3(
            p0.Relative.X + (p1.Relative.X - p0.Relative.X) * t,
            p0.Relative.Y + (p1.Relative.Y - p0.Relative.Y) * t,
            p0.Relative.Z + (p1.Relative.Z - p0.Relative.Z) * t);
    }

    /// <summary>Planned-orbit rebuilds so far (a coasting, unedited plan should not add to it).</summary>
    public int GhostRebuilds { get; private set; }

    private IReadOnlyList<ForwardOrbitPath.Result>? _ghostSegments;
    private OrbitalBasis?[]? _ghostBases;
    private IReadOnlyList<RailsVessel>? _ghostStates;
    private readonly CachedBodyOrbit _ghostElements = new();
    private bool _ghostHaveResult;
    private int _ghostVessel = -1, _ghostNodeCount = -1, _ghostHash;
    private double _ghostCalcSeconds = double.NegativeInfinity, _ghostLaunchSeconds = double.NegativeInfinity;
    private int _ghostSamples = GhostSamplesPerSegment;
    private double _ghostCostMs;
    private double _ghostDragCostMs;
    private double _lastNowSeconds = double.NaN, _frameSeconds = 1.0 / 60.0;

    /// <summary>Plan 385: the measured cost of the last planned-orbit rebuild, milliseconds (smoothed).</summary>
    public double GhostCostMs => _ghostDragCostMs > 0.0 ? _ghostDragCostMs : _ghostCostMs;

    /// <summary>Plan 385: the samples per segment of the planned orbit as built last.</summary>
    public int GhostSamples => _ghostSamples;

    private void ResetGhost()
    {
        _ghostSegments = null;
        _ghostBases = null;
        _ghostStates = null;
        _ghostHaveResult = false;
        _ghostNodeCount = -1;
        _ghostCalcSeconds = double.NegativeInfinity;
        _ghostLaunchSeconds = double.NegativeInfinity;
    }

    private void RefreshGhost(SimWorld world, ManoeuvrePlan plan, int index, RailsVessel vessel, double nowSeconds, double dragBudgetMs, RailsVessel? pinned = null)
    {
        var hash = ComputePlanHash(plan, pinned);
        var dragging = dragBudgetMs > 0.0;
        var samples = dragging ? DragSamplesPerSegment : GhostSamplesPerSegment;
        // Plan 385: a drag that ended leaves a cheap preview behind; the full-quality one is built at once.
        var sameQuality = samples == _ghostSamples;
        if (sameQuality && GhostCacheValid(_ghostHaveResult, _ghostVessel, index, _ghostNodeCount, plan.Count, _ghostHash, hash, nowSeconds - _ghostCalcSeconds))
            return;
        // Plan 331: the chain of planned orbits is Keplerian from the vessel's elements to the node and on, so while the plan and those elements are the same it is the
        // same whatever the clock says (the lines are anchored to the bodies' present places when drawn, not when built). The age limit only served to follow a changing vessel.
        if (sameQuality && _ghostHaveResult && _ghostVessel == index && _ghostNodeCount == plan.Count && _ghostHash == hash && (pinned is not null || _ghostElements.Matches(vessel.Elements, vessel.DominantBodyId, 0)))
            return;
        // While the plan keeps changing do not rebuild more often than the throttle; the old segments stay on screen unless the node count changed
        // (the markers would then index past the new plan). Plan 385: during a node drag the interval is the one the measured rebuild cost needs to stay within the per-frame
        // budget (every frame when it fits), and ending the drag lifts the throttle for the one full-quality rebuild.
        if (_ghostHaveResult && _ghostSegments is not null && _ghostNodeCount == plan.Count && _ghostVessel == index && sameQuality)
        {
            var interval = dragging ? System.Math.Max(DragRebuildIntervalSeconds, MinRebuildIntervalSeconds(_ghostDragCostMs, dragBudgetMs, _frameSeconds)) : GhostLaunchThrottleSeconds;
            if (nowSeconds - _ghostLaunchSeconds < interval)
                return;
        }
        if (_ghostNodeCount != plan.Count)
            _ghostSegments = null;

        GhostRebuilds++;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            // The chain is folded once and shared: the segments, the burn frames and the post-burn elements all start from it.
            _ghostStates = plan.GetChainedStates(vessel, world.Bodies, world.BodyPositions, world.BodyVelocities, pinned);
            _ghostSegments = _ghostStates is null ? null : plan.GetChainedSegments(_ghostStates, world.Bodies, world.BodyPositions, world.BodyVelocities, samples);
            _ghostBases = _ghostStates is null ? null : plan.GetAllNodeBasesAtEpoch(_ghostStates, world.Bodies, world.BodyPositions, world.BodyVelocities);
        }
        catch (ArgumentException)
        {
            _ghostSegments = null;
            _ghostBases = null;
            _ghostStates = null;
        }
        var costMs = (System.Diagnostics.Stopwatch.GetTimestamp() - started) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        // Plan 435: the preview's cost is tracked on its own; a full-quality rebuild (4 times the samples) must not set the pace of the cheap ones.
        if (dragging)
            _ghostDragCostMs = _ghostDragCostMs <= 0.0 ? costMs : 0.5 * _ghostDragCostMs + 0.5 * costMs;
        else
        {
            _ghostCostMs = _ghostCostMs <= 0.0 ? costMs : 0.5 * _ghostCostMs + 0.5 * costMs;
            _ghostDragCostMs = 0.0;
        }
        _ghostSamples = samples;
        _ghostHaveResult = true;
        _ghostElements.Remember(vessel.Elements, vessel.DominantBodyId, 0);
        _ghostVessel = index;
        _ghostNodeCount = plan.Count;
        _ghostHash = hash;
        _ghostCalcSeconds = nowSeconds;
        _ghostLaunchSeconds = nowSeconds;
    }

    private static Vec3 Centre(SimWorld world, int bodyId) =>
        world.BodyPositions.TryGetValue(bodyId, out var c) ? c : Vec3.Zero;

    private void SampleManoeuvres(SimWorld world, in OrbitLineQuery query, int index, OrbitLineSet set)
    {
        var plan = query.Plan;
        if (plan is null || plan.Count == 0 || query.VesselLandedOrCrashed)
        {
            ResetGhost();
            return;
        }
        var vessel = world.Vessels[index].Vessel;
        if (!double.IsNaN(_lastNowSeconds) && query.NowSeconds > _lastNowSeconds)
            _frameSeconds = 0.8 * _frameSeconds + 0.2 * System.Math.Min(query.NowSeconds - _lastNowSeconds, 0.1);
        _lastNowSeconds = query.NowSeconds;
        RefreshGhost(world, plan, index, vessel, query.NowSeconds, query.DragBudgetMs, query.PinnedFirstPostBurn);
        var segments = _ghostSegments;
        if (segments is null || segments.Count == 0)
            return;

        var ut = world.UniversalTime;
        var planHash = ComputePlanHash(plan, query.PinnedFirstPostBurn);
        var count = System.Math.Min(segments.Count, plan.Count);
        for (var i = 0; i < count; i++)
        {
            var segment = segments[i];
            if (segment is null || segment.Current.Count < 2)
                continue;
            var attractor = segment.Current[0].AttractorId;
            var centre = Centre(world, attractor);
            var node = plan.Nodes[i];
            // Plan 1562: a node on a later patch of the path it starts from (the encounter, an orbit of the star after an escape) puts its planned orbit about that patch's body where the path
            // got to it (the anchor the patch is drawn about), not where the body is now: the orbit starts at the node on the line.
            if (!query.NoPatchedConics && !query.LegacyNodeMarker && LaterPatch(set, i, node.UniversalTime, attractor) is { } later)
                centre = later.Centre + query.Origin + NodePosition(later.Points, node.UniversalTime) - segment.Current[0].Relative;

            var firstLine = set.Lines.Count;
            var main = Line(OrbitLineKind.GhostCurrent, i);
            FillPath(main, segment.Current, attractor, centre, query.Origin, ut, segment.Loop);
            if (main.Count >= 2)
                set.Lines.Add(main);
            set.PickPaths.Add(new PickPath(i + 1, segment.Current, centre - query.Origin, segment.Loop, attractor));

            if (!query.NoPatchedConics && segment.Next.Count >= 2 && segment.NextBodyId is int nextId)
            {
                // About the next body where it will be at the crossing (the same anchoring as the vessel's own patch).
                // Plan 615: a patch about the parent of the body just left (a moon's escape) is about that parent itself, which does not move with the crossing; anchoring it from the moon's place now put it a moon-travel off.
                var leavesToParent = Find(world.Bodies, attractor)?.ParentId == nextId;
                var nextCentre = query.FocusBodyId == nextId || leavesToParent ? Centre(world, nextId) : PatchCentre(centre, segment);
                var patch = Line(OrbitLineKind.GhostPatch, i);
                FillPath(patch, segment.Next, nextId, nextCentre, query.Origin, ut, loop: false);
                if (patch.Count >= 2)
                    set.Lines.Add(patch);
                set.PickPaths.Add(new PickPath(i + 1, segment.Next, nextCentre - query.Origin, false, nextId, later: true));
                AddPatchChain(world, set, query.Origin, segment, attractor, centre, nextCentre, OrbitLineKind.GhostPatchLater, i, i, i + 1, ut, query.FocusBodyId);
            }

            if (!query.NoPatchedConics && segment.Transfer.Count >= 2 && segment.TransferAttractorId is int transferId)
            {
                var transferCentre = Centre(world, transferId);
                var transfer = Line(OrbitLineKind.GhostTransfer, i);
                FillPath(transfer, segment.Transfer, transferId, transferCentre, query.Origin, ut, loop: false);
                if (transfer.Count >= 2)
                    set.Lines.Add(transfer);
                set.PickPaths.Add(new PickPath(i + 1, segment.Transfer, transferCentre - query.Origin, false, transferId, later: true));
            }
            OrbitLapRules.ApplyGradient(set.Lines, firstLine, set.Lines.Count); // plan 1655

            // The node: where the planned orbit starts, and the direction of its burn in the frame at its own epoch.
            var position = centre + NodePosition(segment.Current, node.UniversalTime) - query.Origin;
            // Plan 385: while the planned orbit lags the plan (a node being dragged), the node sits on the path it starts from, which the drag does not change, so the handle follows the pointer every frame.
            if (!query.LegacyNodeMarker && _ghostHash != planHash && PrePath(set, i, node.UniversalTime) is { } onPath)
                position = onPath.Centre + NodePosition(onPath.Points, node.UniversalTime);
            Vec3? direction = null;
            var dvMagnitude = ManoeuvreEditing.DeltaVMagnitude(node);
            if (_ghostBases is { } bases && i < bases.Length && bases[i] is { } basis)
            {
                var inertial = basis.ToInertial(node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial);
                if (inertial.Magnitude > 1e-6)
                    direction = inertial / inertial.Magnitude;
            }
            set.NodeMarkers.Add(new ManoeuvreNodeMarker(i, i == plan.SelectedIndex, position, direction, dvMagnitude));
            if (dvMagnitude >= UnchangedOrbitDeltaV)
                AddPlannedApsides(world, query, i, centre - query.Origin, set);
        }
    }

    /// <summary>
    /// Plan 1562: the later patch (an encounter, what follows it, a transfer arc) of the path node <paramref name="i"/> starts from that covers <paramref name="ut"/> and is about
    /// <paramref name="attractorId"/>, or null (the node is on the path's own first segment).
    /// </summary>
    private static PickPath? LaterPatch(OrbitLineSet set, int i, double ut, int attractorId)
    {
        foreach (var path in set.PickPaths)
        {
            if (path.Index != i || !path.Later || path.AttractorId != attractorId || path.Points.Count < 2)
                continue;
            if (path.Points[0].Ut <= ut && ut <= path.Points[path.Points.Count - 1].Ut)
                return path;
        }
        return null;
    }

    /// <summary>Plan 385: the picking path node <paramref name="i"/> starts from (index i) that covers <paramref name="ut"/>, or null.</summary>
    private static PickPath? PrePath(OrbitLineSet set, int i, double ut)
    {
        foreach (var path in set.PickPaths)
        {
            if (path.Index != i || path.Points.Count < 2)
                continue;
            if (path.Points[0].Ut <= ut && ut <= path.Points[path.Points.Count - 1].Ut)
                return path;
        }
        return null;
    }

    /// <summary>
    /// Plan 331: the periapsis and apoapsis of the orbit after node <paramref name="i"/> (its post-burn elements about the body it is then in), as the vessel's own
    /// orbit has them. <paramref name="shift"/> is the attractor's position from the set's origin.
    /// </summary>
    private void AddPlannedApsides(SimWorld world, in OrbitLineQuery query, int i, Vec3 shift, OrbitLineSet set)
    {
        if (_ghostStates is not { } states || i + 1 >= states.Count)
            return;
        var after = states[i + 1];
        if (Find(world.Bodies, after.DominantBodyId) is not BodyRecord attractor || attractor.Mu <= 0)
            return;
        // The planned orbit's line is anchored at the body the segment starts in (plan 1562: where the path got to it, for a node on a later patch), which is the one the caller's shift is about.
        var elements = after.Elements;
        if (!double.IsFinite(elements.SemiMajorAxis) || !double.IsFinite(elements.Eccentricity))
            return;
        var radius = attractor.EquatorialRadius ?? 0.0;
        ApsisPositions(attractor.Mu, elements, out var pe, out var ap);
        // A node that does not change the orbit (no Δv) would repeat the markers of the orbit before it on top of them: only a marker that is not already there is added.
        if (!AlreadyMarked(set, i - 1, OrbitMarkerKind.Periapsis, shift + pe))
            set.PlannedMarkers.Add(new OrbitMarker(OrbitMarkerKind.Periapsis, shift + pe, pe.Magnitude - radius,
                MarkerLabel(OrbitMarkerKind.Periapsis, pe.Magnitude - radius), i));
        if (ap is Vec3 apPosition && !AlreadyMarked(set, i - 1, OrbitMarkerKind.Apoapsis, shift + apPosition))
            set.PlannedMarkers.Add(new OrbitMarker(OrbitMarkerKind.Apoapsis, shift + apPosition, apPosition.Magnitude - radius,
                MarkerLabel(OrbitMarkerKind.Apoapsis, apPosition.Magnitude - radius), i));
        AddPlannedNodes(world, query, i, attractor, after, shift, set);
    }

    /// <summary>The plane normal an orbit's nodes are taken against when there is no target: the equator's (the pole axis).</summary>
    public static readonly Vec3 EquatorNormal = new(0.0, 0.0, 1.0);

    /// <summary>
    /// Plan 1427: the ascending and descending nodes of the orbit after node <paramref name="i"/> and its inclination: against the target's orbital plane when there is a target
    /// (live while the node is dragged, as the planned orbit is), else against the equator.
    /// </summary>
    private static void AddPlannedNodes(SimWorld world, in OrbitLineQuery query, int i, BodyRecord attractor, RailsVessel after, Vec3 shift, OrbitLineSet set)
    {
        var ut = world.UniversalTime;
        var normal = TargetPlaneNormal(world, query, query.VesselIndex, after.DominantBodyId, attractor.Mu, ut) ?? EquatorNormal;
        if (RelativeNodes.Compute(attractor.Mu, after.Elements, normal, ut) is not { } nodes)
            return;
        var radius = attractor.EquatorialRadius ?? 0.0;
        var degrees = nodes.RelativeInclinationRadians * 180.0 / System.Math.PI;
        var angle = degrees.ToString(degrees < 10.0 ? "0.0" : "0", System.Globalization.CultureInfo.InvariantCulture) + "°";
        set.PlannedMarkers.Add(new OrbitMarker(OrbitMarkerKind.AscendingNode, shift + nodes.AscendingPosition, nodes.AscendingPosition.Magnitude - radius, "AN " + angle, i));
        set.PlannedMarkers.Add(new OrbitMarker(OrbitMarkerKind.DescendingNode, shift + nodes.DescendingPosition, nodes.DescendingPosition.Magnitude - radius, "DN " + angle, i));
    }

    /// <summary>
    /// Plan 384: the patches of a path after its current segment: the lines of every patch after the first (the first is drawn by the caller), the pick paths of those, and
    /// the markers of all of them. A patch is drawn about its body where the path got to it (the encounter patch about the moon as it was at the crossing, so the flyby
    /// distance reads against that position), or, with that body focused in the map, about the body where it is now (the view then centres on it and the flyby reads there);
    /// a patch back about the body the path started in is drawn about that body itself.
    /// </summary>
    /// <summary>Plan 1655: metres within which a later lap counts as the same as an earlier one, from the zoom (<see cref="OrbitLapRules.DuplicateLapPixels"/>); 0 never hides a lap.</summary>
    private double _duplicateMarginMetres;

    /// <summary>Plan 1655: the deviation of a later lap from an earlier one, worked out once per pair of sampled paths (they are replaced, never edited, when the path is sampled again).</summary>
    private readonly Dictionary<(object Later, object Earlier), double> _lapDeviation = new();

    /// <summary>Plan 1655: true when patch <paramref name="k"/> (about the starting body) stays within the margin of the first segment or of an earlier patch about the same body.</summary>
    private bool RepeatsEarlierLap(ForwardOrbitPath.Result path, int k, int startAttractorId)
    {
        if (_duplicateMarginMetres <= 0.0)
            return false;
        var later = path.Patches[k].Points;
        if (path.Current.Count >= 2 && path.Current[0].AttractorId == startAttractorId && Deviation(later, path.Current, path.Loop) <= _duplicateMarginMetres)
            return true;
        for (var j = 1; j < k; j++)
            if (path.Patches[j].BodyId == startAttractorId && Deviation(later, path.Patches[j].Points, false) <= _duplicateMarginMetres)
                return true;
        return false;
    }

    private double Deviation(IReadOnlyList<ForwardOrbitPath.Point> later, IReadOnlyList<ForwardOrbitPath.Point> earlier, bool loop)
    {
        if (_lapDeviation.TryGetValue((later, earlier), out var known))
            return known;
        if (_lapDeviation.Count > 256)
            _lapDeviation.Clear();
        var deviation = OrbitLapRules.MaxDeviation(later, earlier, loop);
        _lapDeviation[(later, earlier)] = deviation;
        return deviation;
    }

    private void AddPatchChain(
        SimWorld world, OrbitLineSet set, Vec3 origin, ForwardOrbitPath.Result path, int startAttractorId, Vec3 startCentre, Vec3 firstAnchor,
        OrbitLineKind laterKind, int owner, int nodeIndex, int pickIndex, double ut, int focusBodyId)
    {
        var patches = path.Patches;
        if (patches.Count == 0)
            return;
        var anchors = new Vec3[patches.Count];
        anchors[0] = firstAnchor;
        for (var k = 0; k < patches.Count; k++)
        {
            var patch = patches[k];
            if (k > 0)
            {
                anchors[k] = patch.BodyId == startAttractorId
                    ? startCentre
                    : patch.BodyId == focusBodyId ? Centre(world, patch.BodyId) : PatchCentre(anchors[k - 1], patches[k - 1].Points, patch.Points);
                var line = Line(laterKind, owner * 8 + k);
                FillPath(line, patch.Points, patch.BodyId, anchors[k], origin, ut, loop: false);
                // Plan 1655: a lap back about the starting body that runs on top of an earlier one (a flyby that barely bends the path) is not drawn twice; its pick path stays.
                if (line.Count >= 2 && !(patch.BodyId == startAttractorId && RepeatsEarlierLap(path, k, startAttractorId)))
                    set.Lines.Add(line);
                set.PickPaths.Add(new PickPath(pickIndex, patch.Points, anchors[k] - origin, false, patch.BodyId, later: true));
            }

            if (Find(world.Bodies, patch.BodyId) is not BodyRecord body || patch.Points.Count < 2)
                continue;
            var shift = anchors[k] - origin;
            var radius = body.EquatorialRadius ?? 0.0;
            var entry = shift + patch.Points[0].Relative;
            // Coming back into the parent of the body just left is that body's Escape (already marked), not an encounter of its own.
            var returning = k > 0 && Find(world.Bodies, patches[k - 1].BodyId) is BodyRecord previousBody && previousBody.ParentId == patch.BodyId;
            if (!returning)
                set.PatchMarkers.Add(new OrbitMarker(OrbitMarkerKind.Encounter, entry, 0.0,
                    "Encounter in " + FlightToolText.WaitTime(System.Math.Max(0.0, patch.EntryUt - world.UniversalTime)), nodeIndex, nodeIndex < 0 ? owner : -1, k, patch.EntryUt));
            if (patch.ExitUt is double exitUt)
            {
                var exit = shift + patch.Points[patch.Points.Count - 1].Relative;
                set.PatchMarkers.Add(new OrbitMarker(OrbitMarkerKind.Escape, exit, 0.0,
                    "Escape in " + FlightToolText.WaitTime(System.Math.Max(0.0, exitUt - world.UniversalTime)), nodeIndex, nodeIndex < 0 ? owner : -1, k, exitUt));
            }
            if (PatchGeometry.TryPeriapsis(body.Mu, patch, out var peRadius, out var peUt, out var pePosition))
                set.PatchMarkers.Add(new OrbitMarker(OrbitMarkerKind.Periapsis, shift + pePosition, peRadius - radius,
                    peRadius < radius ? "Impact (Pe " + HudText.FormatDistance(peRadius - radius) + ")" : MarkerLabel(OrbitMarkerKind.Periapsis, peRadius - radius), nodeIndex, nodeIndex < 0 ? owner : -1, k, peUt));
            if (patch.Elements.Eccentricity < 1.0 - 1e-10 && PatchGeometry.TryApoapsis(body.Mu, patch, out var apRadius, out var apUt, out var apPosition))
                set.PatchMarkers.Add(new OrbitMarker(OrbitMarkerKind.Apoapsis, shift + apPosition, apRadius - radius,
                    MarkerLabel(OrbitMarkerKind.Apoapsis, apRadius - radius), nodeIndex, nodeIndex < 0 ? owner : -1, k, apUt));
        }
    }

    /// <summary>Metres within which two apsis markers are the same place.</summary>
    public const double SameMarkerMetres = 1.0;

    /// <summary>
    /// Plan 705: a node with less Δv than this (m/s) leaves the orbit as it is: it adds no apsis markers of its own. Its planned orbit is the one before it, rebuilt from a state a little older
    /// or newer than the vessel's, and on a steep path (the periapsis deep inside the body) a metre of difference in the elements moves the apsides by far more than <see cref="SameMarkerMetres"/>,
    /// so the duplicate markers came and went from frame to frame.
    /// </summary>
    public const double UnchangedOrbitDeltaV = 0.01;

    /// <summary>True when the orbit before node i (the vessel's own for <paramref name="previousNode"/> -1) has a marker of this kind at this place.</summary>
    private static bool AlreadyMarked(OrbitLineSet set, int previousNode, OrbitMarkerKind kind, Vec3 position)
    {
        var list = previousNode < 0 ? set.Markers : set.PlannedMarkers;
        foreach (var m in list)
        {
            if (m.Kind == kind && m.NodeIndex == previousNode && (m.Position - position).Magnitude < SameMarkerMetres)
                return true;
        }
        return false;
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
        line.FadeStart = line.FadeEnd = 1f;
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
        line.FadeStart = line.FadeEnd = 1f;
    }

    /// <summary>
    /// The lines and markers to draw for this world (plan 269). Body orbits by <see cref="BodyOrbitAlpha"/>, then the query's vessel: its path (and the one
    /// patch it leads to, anchored at the crossing) unless hidden, with periapsis and apoapsis markers. Positions are inertial doubles relative to <see cref="OrbitLineQuery.Origin"/>;
    /// the result and its lines are reused by the next call.
    /// </summary>
    public OrbitLineSet Sample(SimWorld world, in OrbitLineQuery query, OrbitLineSet? reuse = null)
    {
        var set = reuse ?? new OrbitLineSet();
        set.Lines.Clear();
        set.Markers.Clear();
        set.PlannedMarkers.Clear();
        set.PatchMarkers.Clear();
        set.NodeMarkers.Clear();
        set.PickPaths.Clear();
        set.ContractMarkers.Clear();
        set.MoonFade.Clear();
        set.Origin = query.Origin;
        var closeMultiple = query.CloseMultiplier > 0 ? query.CloseMultiplier : DefaultCloseMultiplier;
        var soiMultiple = query.SoiMultiplier > 0 ? query.SoiMultiplier : DefaultSoiMultiplier;
        var tier = ComputeTier(query.OrbitMetres, query.FocusBodyRadiusMetres, closeMultiple, soiMultiple);
        set.Tier = tier;
        _duplicateMarginMetres = OrbitLapRules.DuplicateLapPixels * OrbitLapRules.MetresPerPixel(query.OrbitMetres, query.PixelsPerRadian);

        var bodySamples = System.Math.Max(MinBodyOrbitSamples, SamplesPerOrbit);
        var seen = new HashSet<int>();
        var familyId = FamilyBodyId(query.FocusBodyId, query.FocusParentId);
        var systemFade = query.MapView && familyId >= 0 && familyId != StarBodyId
            ? SystemLinesFade(query.OrbitMetres, SystemExtentMetres(world, familyId))
            : 1f;
        foreach (var body in world.Bodies)
        {
            if (body.Ephemeris is not BodyEphemeris eph || body.ParentId is not int parentId)
                continue;
            seen.Add(body.Id);
            if (Find(world.Bodies, parentId) is not BodyRecord parent)
                continue;
            world.BodyPositions.TryGetValue(parentId, out var centre);
            var pixels = parentId == StarBodyId ? 0.0
                : ApparentOrbitPixels(System.Math.Abs(eph.Elements.SemiMajorAxis), (centre - query.Origin).Magnitude, query.OrbitMetres, query.PixelsPerRadian);
            var alpha = BodyOrbitAlpha(tier, query.MapView, body.Id, parentId, query.FocusBodyId, FamilyBodyId(query.FocusBodyId, query.FocusParentId), query.HasCraftFocus, pixels, out var dimmed, systemFade);
            // Plan 1654: zoomed out until the moons' orbits are specks on their planets, the moons go (one screen-size test each, no sampling), but for the kept ones.
            if (query.MapView && parentId != StarBodyId && query.PixelsPerRadian > 0.0) // no projection: nothing is hidden on a guess
            {
                var moonFade = query.KeepMoonIds is { } keep && keep.Contains(body.Id) ? 1f : MoonScreenFade(pixels);
                set.MoonFade[body.Id] = moonFade;
                alpha *= moonFade;
            }
            if (alpha <= 0.003f)
                continue;
            var cache = GetBodyOrbit(body.Id, parent.Mu, eph.Elements, parentId, bodySamples);
            if (cache is null)
                continue;
            var line = Line(OrbitLineKind.Body, body.Id);
            Fill(line, cache.ParentRelative, cache.Count, centre, query.Origin, cache.Loop, parentId);
            line.Dimmed = dimmed;
            line.Alpha = alpha;
            set.Lines.Add(line);
        }
        RemoveBodyOrbitsExcept(seen);

        var index = query.VesselIndex;
        var vesselKeep = new HashSet<int>();
        if (query.AllVessels)
        {
            ResetGhost();
            for (var i = 0; i < world.Vessels.Count; i++)
            {
                var entry = world.Vessels[i];
                if (entry.Kind == VesselKind.GroundFixture)
                    continue;
                // Plan 688: an object nobody tracks has no known orbit (docs/41 §5 [P]): no line for it, and it is not sampled.
                if (entry.Kind == VesselKind.SpaceObject && entry.SpaceObject is not { IsTracked: true })
                    continue;
                var onGround = entry.LandedBodyFixed is not null || (query.LandedVessels?.Contains(i) ?? false)
                    || (i == index && query.VesselLandedOrCrashed);
                vesselKeep.Add(i);
                SampleVessel(world, query, tier, i, set, onGround);
            }
        }
        else if (index >= 0 && index < world.Vessels.Count)
        {
            vesselKeep.Add(index);
            SampleVessel(world, query, tier, index, set, query.VesselLandedOrCrashed);
            SampleManoeuvres(world, query, index, set);
            // Plan 416: the target vessel's own orbit as well (not on the ground: its elements are bookkeeping there).
            if (query.TargetVessel >= 0 && query.TargetVessel != index && query.TargetVessel < world.Vessels.Count
                && world.Vessels[query.TargetVessel].Kind != VesselKind.GroundFixture)
            {
                vesselKeep.Add(query.TargetVessel);
                SampleVessel(world, query, tier, query.TargetVessel, set, world.Vessels[query.TargetVessel].LandedBodyFixed is not null);
            }
        }
        else
        {
            ResetGhost();
        }
        RemoveVesselPathsExcept(vesselKeep);
        AddRelativeNodes(world, query, set);
        if (query.ContractOrbits is { Count: > 0 } contractOrbits)
            SampleContractOrbits(world, query, contractOrbits, set);
        return set;
    }

    /// <summary>Plan 426: the points of each contract ghost orbit, kept while its elements stay the same (the shape does not change; only the body it goes round moves).</summary>
    private readonly Dictionary<int, (OrbitalElements Elements, double Mu, Vec3[] Points, int Count)> _contractOrbitCache = new();

    /// <summary>Samples per ghost orbit.</summary>
    public const int ContractOrbitSamples = 180;

    /// <summary>Plan 636: direction chevrons along a ghost orbit, spaced evenly in true anomaly. [H]</summary>
    public const int ContractDirectionChevrons = 6;

    private void SampleContractOrbits(SimWorld world, in OrbitLineQuery query, IReadOnlyList<ContractOrbitTarget> targets, OrbitLineSet set)
    {
        foreach (var target in targets)
        {
            if (Find(world.Bodies, target.BodyId) is not BodyRecord body || body.Mu <= 0.0 || !world.BodyPositions.TryGetValue(target.BodyId, out var centre))
                continue;
            var key = target.OwnerId;
            if (!_contractOrbitCache.TryGetValue(key, out var cached) || cached.Elements != target.Elements || cached.Mu != body.Mu)
            {
                if (!TryBuildBodyOrbit(body.Mu, target.Elements, ContractOrbitSamples, null, out var points, out var loop) || !loop)
                    continue;
                cached = (target.Elements, body.Mu, points, points.Length);
                _contractOrbitCache[key] = cached;
            }
            var line = Line(OrbitLineKind.Contract, key);
            Fill(line, cached.Points, cached.Count, centre, query.Origin, true, target.BodyId);
            line.Matched = target.Matched;
            set.Lines.Add(line);
            var shift = centre - query.Origin;
            var periapsis = TwoBody.StateFromTrueAnomaly(body.Mu, target.Elements, 0.0).Position;
            var apoapsis = TwoBody.StateFromTrueAnomaly(body.Mu, target.Elements, System.Math.PI).Position;
            set.ContractMarkers.Add(new ContractOrbitMarker("cp" + key, shift + periapsis, target.PeriapsisLabel, target.Matched, ContractMarkerKind.Periapsis));
            set.ContractMarkers.Add(new ContractOrbitMarker("ca" + key, shift + apoapsis, target.ApoapsisLabel, target.Matched, ContractMarkerKind.Apoapsis));
            var omega = target.Elements.ArgumentOfPeriapsis;
            // Plan 636: the nodes (the orbit's plane against the equator) and chevrons along the line that say which way it is travelled.
            // Plan 642: the inclination the contract asks for is on the ascending node ("AN 30°"), not a marker of its own.
            set.ContractMarkers.Add(new ContractOrbitMarker("cn" + key, shift + TwoBody.StateFromTrueAnomaly(body.Mu, target.Elements, -omega).Position, target.InclinationLabel.Length > 0 ? target.InclinationLabel : "AN", target.Matched, ContractMarkerKind.AscendingNode));
            set.ContractMarkers.Add(new ContractOrbitMarker("cd" + key, shift + TwoBody.StateFromTrueAnomaly(body.Mu, target.Elements, System.Math.PI - omega).Position, "DN", target.Matched, ContractMarkerKind.DescendingNode));
            for (var i = 0; i < ContractDirectionChevrons; i++)
            {
                var anomaly = ((i + 0.5) / ContractDirectionChevrons * 2.0 * System.Math.PI) - omega;
                var state = TwoBody.StateFromTrueAnomaly(body.Mu, target.Elements, anomaly);
                set.ContractMarkers.Add(new ContractOrbitMarker("cv" + key + "_" + i, shift + state.Position, "", target.Matched, ContractMarkerKind.Direction, state.Velocity.Normalized));
            }
        }
    }

    /// <summary>Plan 739: the relative ascending and descending nodes of the controlled vessel's orbit against its target's (a vessel about the same body, or a body orbiting it), with the relative inclination.</summary>
    private static void AddRelativeNodes(SimWorld world, in OrbitLineQuery query, OrbitLineSet set)
    {
        var index = query.VesselIndex;
        if (index < 0 || index >= world.Vessels.Count || query.VesselLandedOrCrashed || world.Vessels[index].LandedBodyFixed is not null)
            return;
        var vessel = world.Vessels[index].Vessel;
        if (Find(world.Bodies, vessel.DominantBodyId) is not BodyRecord attractor || attractor.Mu <= 0.0 || !world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var centre))
            return;
        var ut = world.UniversalTime;
        if (TargetPlaneNormal(world, query, index, vessel.DominantBodyId, attractor.Mu, ut) is not Vec3 targetNormal)
            return;
        if (RelativeNodes.Compute(attractor.Mu, vessel.Elements, targetNormal, ut) is not { } nodes)
            return;
        var shift = centre - query.Origin;
        var degrees = nodes.RelativeInclinationRadians * 180.0 / System.Math.PI;
        var angle = degrees.ToString(degrees < 10.0 ? "0.0" : "0", System.Globalization.CultureInfo.InvariantCulture) + "°";
        set.Markers.Add(new OrbitMarker(OrbitMarkerKind.AscendingNode, shift + nodes.AscendingPosition, nodes.AscendingPosition.Magnitude - (attractor.EquatorialRadius ?? 0.0), "AN " + angle, VesselIndex: index));
        set.Markers.Add(new OrbitMarker(OrbitMarkerKind.DescendingNode, shift + nodes.DescendingPosition, nodes.DescendingPosition.Magnitude - (attractor.EquatorialRadius ?? 0.0), "DN " + angle, VesselIndex: index));
    }

    /// <summary>Plan 739: the normal of the target's orbital plane about body <paramref name="bodyId"/> (a vessel about it, or a moon orbiting it), or null without such a target.</summary>
    private static Vec3? TargetPlaneNormal(SimWorld world, in OrbitLineQuery query, int index, int bodyId, double mu, double ut)
    {
        if (query.TargetVessel >= 0 && query.TargetVessel != index && query.TargetVessel < world.Vessels.Count
            && world.Vessels[query.TargetVessel].Kind != VesselKind.GroundFixture && world.Vessels[query.TargetVessel].LandedBodyFixed is null
            && world.Vessels[query.TargetVessel].Vessel.DominantBodyId == bodyId
            && world.Vessels[query.TargetVessel].Vessel.Elements.Eccentricity < 1.0)
            return RelativeNodes.AngularMomentum(mu, world.Vessels[query.TargetVessel].Vessel.Elements, ut);
        if (query.TargetBody >= 0 && Find(world.Bodies, query.TargetBody) is BodyRecord moon && moon.ParentId == bodyId && moon.Ephemeris is BodyEphemeris eph)
            return RelativeNodes.AngularMomentum(mu, eph.Elements, ut);
        return null;
    }

    private void SampleVessel(SimWorld world, in OrbitLineQuery query, OrbitLodTier tier, int index, OrbitLineSet set, bool landedOrCrashed)
    {
        var hideMetres = query.CraftOrbitHideMetres > 0 ? query.CraftOrbitHideMetres : DefaultCraftOrbitHideMetres;
        if (landedOrCrashed
            || HideVesselOrbitForCloseCamera(query.HasCraftFocus, query.MapView, query.OrbitMetres, hideMetres))
            return;
        var vessel = world.Vessels[index].Vessel;
        if (!IsVesselOrbitVisible(vessel.DominantBodyId == StarBodyId, query.MapView, tier))
            return;
        // Plan 1565: zoomed far out, a vessel about a planet or moon crowds the body's marker.
        var keep = index == query.VesselIndex || index == query.TargetVessel || (query.AllVessels && index == query.DetailVessel);
        if (query.MapView && !keep && vessel.DominantBodyId != StarBodyId
            && HideVesselAtFarZoom(true, false, false, SoiApparentPixels(world, vessel.DominantBodyId, query.Origin, query.OrbitMetres, query.PixelsPerRadian)))
            return;

        var samples = System.Math.Max(3, query.Burning ? SamplesWhileBurning : SamplesPerOrbit);
        if (query.AllVessels && query.OtherVesselSamples > 0 && index != query.DetailVessel)
            samples = System.Math.Max(3, System.Math.Min(samples, query.OtherVesselSamples));
        // Plan 1587: a burning vessel's path is rebuilt at 20 Hz while its orbit changes; the later turns are searched once the burn is over (the orbit is a moving target mid-burn).
        var path = GetVesselPath(world, index, vessel, samples, query.NowSeconds, query.Burning ? 1 : ForwardOrbitPath.DefaultRevolutions);
        if (path is null || path.Current.Count < 2)
            return;

        var ut = world.UniversalTime;
        world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var centre);
        var firstLine = set.Lines.Count;
        var current = Line(OrbitLineKind.Vessel, index);
        FillPath(current, path.Current, vessel.DominantBodyId, centre, query.Origin, ut, path.Loop);
        if (current.Count >= 2)
            set.Lines.Add(current);
        set.PickPaths.Add(new PickPath(0, path.Current, centre - query.Origin, path.Loop, vessel.DominantBodyId));

        if (!query.NoPatchedConics && path.Next.Count >= 2 && path.NextBodyId is int nextId)
        {
            // The patch is about the next body where it will be when the path gets there, not where it is now: the centre that makes the patch's first
            // point the crossing, which is the last point of the current segment. (The Unity head draws it about the body's present position.)
            // Plan 615: a moon's escape into its parent is about the parent itself (see SampleManoeuvres).
            var leavesToParent = Find(world.Bodies, vessel.DominantBodyId)?.ParentId == nextId;
            var nextCentre = query.FocusBodyId == nextId || leavesToParent ? Centre(world, nextId) : PatchCentre(centre, path);
            var patch = Line(OrbitLineKind.Patch, index);
            FillPath(patch, path.Next, nextId, nextCentre, query.Origin, ut, loop: false);
            if (patch.Count >= 2)
                set.Lines.Add(patch);
            set.PickPaths.Add(new PickPath(0, path.Next, nextCentre - query.Origin, false, nextId, later: true));
            AddPatchChain(world, set, query.Origin, path, vessel.DominantBodyId, centre, nextCentre, OrbitLineKind.PatchLater, index, -1, 0, ut, query.FocusBodyId);
        }

        if (!query.NoPatchedConics && path.Transfer.Count >= 2 && path.TransferAttractorId is int transferId)
        {
            world.BodyPositions.TryGetValue(transferId, out var transferCentre);
            var escape = Line(OrbitLineKind.Escape, index);
            FillPath(escape, path.Transfer, transferId, transferCentre, query.Origin, ut, loop: false);
            if (escape.Count >= 2)
                set.Lines.Add(escape);
            set.PickPaths.Add(new PickPath(0, path.Transfer, transferCentre - query.Origin, false, transferId, later: true));
        }
        OrbitLapRules.ApplyGradient(set.Lines, firstLine, set.Lines.Count); // plan 1655

        if (Find(world.Bodies, vessel.DominantBodyId) is BodyRecord attractor && attractor.Mu > 0)
        {
            var radius = attractor.EquatorialRadius ?? 0.0;
            ApsisPositions(attractor.Mu, vessel.Elements, out var pe, out var ap);
            var shift = centre - query.Origin;
            set.Markers.Add(new OrbitMarker(OrbitMarkerKind.Periapsis, shift + pe, pe.Magnitude - radius,
                MarkerLabel(OrbitMarkerKind.Periapsis, pe.Magnitude - radius), VesselIndex: index));
            if (ap is Vec3 apPosition)
                set.Markers.Add(new OrbitMarker(OrbitMarkerKind.Apoapsis, shift + apPosition, apPosition.Magnitude - radius,
                    MarkerLabel(OrbitMarkerKind.Apoapsis, apPosition.Magnitude - radius), VesselIndex: index));
        }
    }
}
