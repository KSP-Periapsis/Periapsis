using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// One celestial body in a camera-local presentation frame (docs/10 §1.1).
/// No engine types.
/// </summary>
public readonly struct RenderBodySnapshot
{
    public RenderBodySnapshot(int id, string? name, Float3 cameraLocalPosition, float radiusMetres, double rotationAngle = 0.0)
    {
        Id = id;
        Name = name;
        CameraLocalPosition = cameraLocalPosition;
        RadiusMetres = radiusMetres;
        RotationAngle = rotationAngle;
    }

    public int Id { get; }
    public string? Name { get; }

    /// <summary>float32 position relative to the frame camera origin.</summary>
    public Float3 CameraLocalPosition { get; }

    /// <summary>
    /// Equatorial radius in metres when known; 0 if unknown.
    /// Presentation may apply a log/clamp scale for display.
    /// </summary>
    public float RadiusMetres { get; }

    /// <summary>
    /// Body rotation angle (radians) around the polar axis at the snapshot's UT.
    /// 0 when rotation is not defined for this body. Stored as double so callers can use it
    /// without precision loss — see plan 041.
    /// </summary>
    public double RotationAngle { get; }
}

/// <summary>
/// One part in a vessel-body-local render frame (vessel-body axes: +Z forward, +Y up).
/// Position is in metres from the vessel origin (first part at local origin after rebase).
/// Orientation is the part's own rotation in the vessel body frame.
/// </summary>
public readonly struct RenderPartSnapshot
{
    public RenderPartSnapshot(
        string partName,
        Vec3 vesselBodyLocalPosition,
        Quat vesselBodyLocalRotation,
        double wheelSteeringAngleRadians = 0.0,
        double wheelSpinAngleRadians = 0.0,
        double wheelCompressionMetres = 0.0,
        bool engineRunning = false,
        bool hasStackChildBelow = false,
        Craft.ParachuteState? parachute = null,
        string? partInstanceId = null,
        double? deployFraction = null)
    {
        Parachute = parachute;
        PartName = partName;
        PartInstanceId = partInstanceId;
        VesselBodyLocalPosition = vesselBodyLocalPosition;
        VesselBodyLocalRotation = vesselBodyLocalRotation;
        WheelSteeringAngleRadians = wheelSteeringAngleRadians;
        WheelSpinAngleRadians = wheelSpinAngleRadians;
        WheelCompressionMetres = wheelCompressionMetres;
        EngineRunning = engineRunning;
        HasStackChildBelow = hasStackChildBelow;
        DeployFraction = deployFraction;
    }

    /// <summary>
    /// True when another part is stack-attached directly beneath this one in the part tree: a
    /// child whose origin lies on this part's own stack axis, below it. Drives engine shroud
    /// visibility (shown only when something is mounted underneath, as in the editor). Surface
    /// children off to the side, such as radial decouplers, do not count.
    /// </summary>
    public bool HasStackChildBelow { get; }

    public string PartName { get; }

    /// <summary>Part instance id (plan 072), or null when unavailable.</summary>
    public string? PartInstanceId { get; }

    public Vec3 VesselBodyLocalPosition { get; }
    public Quat VesselBodyLocalRotation { get; }

    /// <summary>
    /// This part's own live wheel state (plan 039e), zero for a non-wheel part. Per-part, unlike
    /// <see cref="RenderVesselSnapshot.GimbalPitchRadians"/>/<see cref="RenderVesselSnapshot.GimbalYawRadians"/>,
    /// because a vessel's wheels genuinely differ from each other (steering angle, spin phase,
    /// suspension compression), where the project's existing gimbal scalars are a single
    /// vessel-wide value applied to every gimbal transform alike.
    /// </summary>
    public double WheelSteeringAngleRadians { get; }

    /// <summary>This part's own live wheel spin angle, radians. Zero for a non-wheel part.</summary>
    public double WheelSpinAngleRadians { get; }

    /// <summary>This part's own live suspension compression, metres. Zero for a non-wheel part.</summary>
    public double WheelCompressionMetres { get; }

    /// <summary>
    /// True when this part is an activated engine that is currently firing (plan 046 Phase C).
    /// The renderer uses this to control per-part exhaust plumes — only activated engines with
    /// fuel show exhaust, regardless of vessel-wide throttle.
    /// </summary>
    public bool EngineRunning { get; }

    /// <summary>
    /// This part's parachute state (plan 054), or null when the part has no chute or the vessel
    /// carries no chute states. Drives the canopy presenter.
    /// </summary>
    public Craft.ParachuteState? Parachute { get; }

    /// <summary>
    /// This part's deploy fraction toward extended (plan 074 Block C), or null when the part is
    /// not deployable. 0 = fully retracted, 1 = fully extended. Drives the deploy animation
    /// presenter. Filled by <see cref="SimPresentationAdapter"/> from the vessel's deploy states
    /// with 072c's defaults (legs and gear extended, panels and antennas retracted).
    /// </summary>
    public double? DeployFraction { get; }
}

/// <summary>
/// One vessel in a camera-local presentation frame.
/// Orientation is a presentation placeholder (identity in body-inertial when unknown).
/// </summary>
public readonly struct RenderVesselSnapshot
{
    public RenderVesselSnapshot(
        int index,
        string? name,
        Float3 cameraLocalPosition,
        Float3 cameraLocalForward,
        Float3 cameraLocalUp,
        IReadOnlyList<string>? partNames = null,
        IReadOnlyList<RenderPartSnapshot>? parts = null,
        double aftClearanceMetres = 0.0,
        double gimbalPitchRadians = 0.0,
        double gimbalYawRadians = 0.0,
        VesselForceSnapshot? forceSnapshot = null,
        Float3? cameraLocalAirflow = null,
        double airspeedMetresPerSecond = 0.0,
        Float3? cameraLocalSunDirection = null)
    {
        CameraLocalAirflow = cameraLocalAirflow;
        AirspeedMetresPerSecond = airspeedMetresPerSecond;
        Index = index;
        Name = name;
        CameraLocalPosition = cameraLocalPosition;
        CameraLocalForward = cameraLocalForward;
        CameraLocalUp = cameraLocalUp;
        PartNames = partNames;
        Parts = parts;
        AftClearanceMetres = aftClearanceMetres;
        GimbalPitchRadians = gimbalPitchRadians;
        GimbalYawRadians = gimbalYawRadians;
        ForceSnapshot = forceSnapshot;
        CameraLocalSunDirection = cameraLocalSunDirection;
    }

    public int Index { get; }
    public string? Name { get; }
    public Float3 CameraLocalPosition { get; }

    /// <summary>Camera-local unit forward (placeholder prograde or +Z).</summary>
    public Float3 CameraLocalForward { get; }

    /// <summary>Camera-local unit up (placeholder +Y when attitude not modelled).</summary>
    public Float3 CameraLocalUp { get; }

    /// <summary>Part names for this vessel; null when unknown (e.g. probe fallback).</summary>
    public IReadOnlyList<string>? PartNames { get; }

    /// <summary>
    /// Per-part vessel-body-local poses (name + position + orientation).
    /// Null when no assembly was supplied (probe fallback). Empty list is not used —
    /// null means "no assembly data", a populated list means "draw these parts".
    /// </summary>
    public IReadOnlyList<RenderPartSnapshot>? Parts { get; }

    /// <summary>
    /// The sim's own placement assumption (Block 6): distance, along the vessel-body stack axis,
    /// from the presentation root (true CoM, per <see cref="Parts"/>' rebase) back to where the
    /// aft-most part's origin is assumed to sit — see <see cref="Craft.CraftAssembly.AftClearance"/>
    /// for the exact formula (recomputed here from the same <c>assemblyParts</c>/CoM inputs
    /// <c>CraftSpawn.ToSurface</c> used at spawn, so this is guaranteed consistent with the value
    /// that placed the vessel, not an independent measurement). 0 when no assembly data is
    /// available (probe fallback) or the vessel has a single part.
    /// <para>
    /// This is a part-origin approximation, not a real-mesh-bounds measurement — Block 13
    /// (docs/plans/020-vessel-attitude-dynamics-task.md) uses it as the baseline a Unity-side
    /// real-mesh measurement is compared against to correct for geometry (e.g. an engine bell)
    /// that extends past its own part origin.
    /// </para>
    /// </summary>
    public double AftClearanceMetres { get; }

    /// <summary>
    /// Last-applied engine gimbal deflection pitch, in radians (Block 5 of
    /// docs/plans/024-engine-gimbal-thrust-vectoring-task.md). Zero when no gimbal is active.
    /// </summary>
    public double GimbalPitchRadians { get; }

    /// <summary>
    /// Last-applied engine gimbal deflection yaw, in radians. Zero when no gimbal is active.
    /// </summary>
    public double GimbalYawRadians { get; }

    /// <summary>
    /// Per-source force and torque vectors from the most recent physics step (Block 3 of
    /// docs/plans/025-force-vector-overlay-task.md). Null when no physics step has been completed
    /// or when the vessel is on rails. Frames are documented on the snapshot type itself.
    /// </summary>
    public VesselForceSnapshot? ForceSnapshot { get; }

    /// <summary>
    /// Unit direction the surface-relative air moves past the vessel (minus the surface-relative
    /// velocity), camera-local (plan 054). Null when unknown. A deployed canopy trails along it.
    /// </summary>
    public Float3? CameraLocalAirflow { get; }

    /// <summary>Surface-relative speed, m/s, that <see cref="CameraLocalAirflow"/> came from.</summary>
    public double AirspeedMetresPerSecond { get; }

    /// <summary>
    /// Camera-local unit direction toward the sun (plan 074 Block D). Null when unknown.
    /// Used by deploy-animation presenters for sun tracking on panels and radiators.
    /// </summary>
    public Float3? CameraLocalSunDirection { get; }
}

/// <summary>
/// Full sim→render snapshot for one tick (docs/10 §1.1, ADR-001).
/// Camera origin is float64 world (inertial); all render positions are float32 local.
/// </summary>
public sealed class RenderFrameSnapshot
{
    public RenderFrameSnapshot(
        double universalTime,
        Vec3 cameraOriginInertial,
        IReadOnlyList<RenderBodySnapshot> bodies,
        IReadOnlyList<RenderVesselSnapshot> vessels)
    {
        UniversalTime = universalTime;
        CameraOriginInertial = cameraOriginInertial;
        Bodies = bodies ?? throw new ArgumentNullException(nameof(bodies));
        Vessels = vessels ?? throw new ArgumentNullException(nameof(vessels));
    }

    public double UniversalTime { get; }
    public Vec3 CameraOriginInertial { get; }
    public IReadOnlyList<RenderBodySnapshot> Bodies { get; }
    public IReadOnlyList<RenderVesselSnapshot> Vessels { get; }
}
