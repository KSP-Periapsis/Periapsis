using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// One celestial body in a camera-local presentation frame (docs/10 §1.1).
/// No engine types.
/// </summary>
public readonly struct RenderBodySnapshot
{
    public RenderBodySnapshot(int id, string? name, Float3 cameraLocalPosition, float radiusMetres, float rotationAngle = 0f)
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
    /// 0 when rotation is not defined for this body.
    /// </summary>
    public float RotationAngle { get; }
}

/// <summary>
/// One part in a vessel-body-local render frame (vessel-body axes: +Z forward, +Y up).
/// Position is in metres from the vessel origin (first part at local origin after rebase).
/// Orientation is the part's own rotation in the vessel body frame.
/// </summary>
public readonly struct RenderPartSnapshot
{
    public RenderPartSnapshot(string partName, Vec3 vesselBodyLocalPosition, Quat vesselBodyLocalRotation)
    {
        PartName = partName;
        VesselBodyLocalPosition = vesselBodyLocalPosition;
        VesselBodyLocalRotation = vesselBodyLocalRotation;
    }

    public string PartName { get; }
    public Vec3 VesselBodyLocalPosition { get; }
    public Quat VesselBodyLocalRotation { get; }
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
        IReadOnlyList<RenderPartSnapshot>? parts = null)
    {
        Index = index;
        Name = name;
        CameraLocalPosition = cameraLocalPosition;
        CameraLocalForward = cameraLocalForward;
        CameraLocalUp = cameraLocalUp;
        PartNames = partNames;
        Parts = parts;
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
