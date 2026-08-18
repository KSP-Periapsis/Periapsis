using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Result of spawning a craft as a point-mass on-rails vessel (no joint graph).
/// </summary>
public readonly record struct CraftSpawnResult(
    RailsVessel Vessel,
    ResourceInventory Inventory,
    double DryMass,
    int PartCount,
    CraftAssembly? Assembly,
    Vec3? AssemblyCentreOfMass,
    IReadOnlyList<string>? ResourceWarnings = null)
{
    public double WetMass => Inventory.TotalMass;
    public double PropellantMass => Inventory.TotalMass - DryMass;
}

/// <summary>
/// Smoke bridge: craft document + part catalogue → single circular rails vessel.
/// Multi-body structural craft is out of scope.
/// </summary>
public static class CraftSpawn
{
    /// <summary>
    /// Circular orbit at altitude <paramref name="altitudeAboveSurface"/> above
    /// <see cref="BodyRecord.EquatorialRadius"/>. Requires body radius.
    /// When <paramref name="useAssemblyCom"/> is true, builds <see cref="CraftAssembly"/> and
    /// records CoM (orbit still places the single point-mass vessel at radius \(R+h\); CoM is assembly bookkeeping).
    /// </summary>
    public static CraftSpawnResult ToCircularOrbit(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        BodyRecord body,
        double altitudeAboveSurface,
        double universalTime,
        bool allowMissingParts = false,
        bool useAssemblyCom = false,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        int currentStage = 0)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "ToCircularOrbit requires BodyRecord.EquatorialRadius > 0 (use ToCircularOrbitRadius for absolute radius).",
                nameof(body));
        if (altitudeAboveSurface < 0)
            throw new ArgumentOutOfRangeException(nameof(altitudeAboveSurface), "Altitude must be ≥ 0.");

        return ToCircularOrbitRadius(
            craft,
            partCatalogue,
            body,
            radiusFromCentre: R + altitudeAboveSurface,
            universalTime,
            allowMissingParts,
            useAssemblyCom,
            resourceDensities,
            currentStage);
    }

    /// <summary>Circular orbit at absolute radius from body centre.</summary>
    public static CraftSpawnResult ToCircularOrbitRadius(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        BodyRecord body,
        double radiusFromCentre,
        double universalTime,
        bool allowMissingParts = false,
        bool useAssemblyCom = false,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        int currentStage = 0)
    {
        Guard.ThrowIfNull(craft);
        Guard.ThrowIfNull(partCatalogue);
        if (body.Mu <= 0)
            throw new ArgumentException("Body μ must be > 0.", nameof(body));
        if (radiusFromCentre <= 0)
            throw new ArgumentOutOfRangeException(nameof(radiusFromCentre));
        if (craft.Parts.Count == 0)
            throw new InvalidOperationException("Craft has no PART nodes; cannot spawn.");

        var est = CraftMassEstimate.EstimateDryMass(craft, partCatalogue);
        if (est.HasMissing && !allowMissingParts)
            throw new InvalidOperationException(
                "Craft parts missing from catalogue: " + string.Join(", ", est.MissingNames));

        CraftAssembly? assembly = null;
        Vec3? com = null;
        if (useAssemblyCom)
        {
            assembly = CraftAssembly.Build(craft, partCatalogue);
            com = assembly.CentreOfMass;
        }

        var built = CraftResourceBuilder.BuildInventory(craft, partCatalogue, resourceDensities, currentStage);
        var inventory = built.Inventory;
        var dryMass = built.DryMass;

        var elements = new OrbitalElements(
            SemiMajorAxis: radiusFromCentre,
            Eccentricity: 0,
            Inclination: 0,
            ArgumentOfPeriapsis: 0,
            LongitudeOfAscendingNode: 0,
            MeanAnomaly: 0,
            Epoch: universalTime,
            BodyRefId: body.Id);

        var vessel = new RailsVessel(body.Id, elements, universalTime, name: craft.Ship);
        return new CraftSpawnResult(
            vessel, inventory, dryMass, craft.Parts.Count, assembly, com, built.Warnings);
    }

    /// <summary>Overload using <see cref="PartCatalogue.ByName"/>.</summary>
    public static CraftSpawnResult ToCircularOrbit(
        CraftDocument craft,
        PartCatalogue partCatalogue,
        BodyRecord body,
        double altitudeAboveSurface,
        double universalTime,
        bool allowMissingParts = false,
        bool useAssemblyCom = false,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        int currentStage = 0)
    {
        Guard.ThrowIfNull(partCatalogue);
        return ToCircularOrbit(
            craft, partCatalogue.ByName, body, altitudeAboveSurface, universalTime,
            allowMissingParts, useAssemblyCom, resourceDensities, currentStage);
    }

    /// <summary>
    /// Default pad clearance above equatorial radius (m). Toy pad in body-centred inertial frame;
    /// non-rotating body (no planetary spin this brief).
    /// </summary>
    public const double DefaultPadClearanceMetres = 2.0;

    /// <summary>
    /// Free-play surface / pad spawn: place at <paramref name="bodyFixedPosition"/>, or at
    /// <c>R + clearance</c> on +X when that is omitted. Velocity ≈ 0 (static pad).
    /// Rails elements are a circular-orbit bookkeeping set through that point;
    /// physics free-play should prefer continuous (r,v) over Kepler coast on the pad.
    /// </summary>
    public static CraftSpawnResult ToSurface(
        CraftDocument craft,
        IReadOnlyDictionary<string, PartDefinition> partCatalogue,
        BodyRecord body,
        double universalTime,
        double padClearanceMetres = DefaultPadClearanceMetres,
        bool allowMissingParts = false,
        bool useAssemblyCom = false,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        int currentStage = 0,
        Vec3? bodyFixedPosition = null)
    {
        Guard.ThrowIfNull(craft);
        Guard.ThrowIfNull(partCatalogue);
        if (body.Mu <= 0)
            throw new ArgumentException("Body μ must be > 0.", nameof(body));
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "ToSurface requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));
        if (padClearanceMetres < 0)
            throw new ArgumentOutOfRangeException(nameof(padClearanceMetres), "Clearance must be ≥ 0.");
        if (craft.Parts.Count == 0)
            throw new InvalidOperationException("Craft has no PART nodes; cannot spawn.");

        var est = CraftMassEstimate.EstimateDryMass(craft, partCatalogue);
        if (est.HasMissing && !allowMissingParts)
            throw new InvalidOperationException(
                "Craft parts missing from catalogue: " + string.Join(", ", est.MissingNames));

        CraftAssembly? assembly = null;
        Vec3? com = null;
        if (useAssemblyCom)
        {
            assembly = CraftAssembly.Build(craft, partCatalogue);
            com = assembly.CentreOfMass;
        }

        var built = CraftResourceBuilder.BuildInventory(craft, partCatalogue, resourceDensities, currentStage);
        var inventory = built.Inventory;
        var dryMass = built.DryMass;

        // Default toy pad: fixed point on +X, non-rotating body frame. Explicit position
        // uses the same circular bookkeeping fiction through that point instead.
        // Free-play physics uses SurfacePhysicsState (v = 0).
        RailsVessel vessel;
        if (bodyFixedPosition is { } padPos)
        {
            vessel = CircularBookkeepingAt(body, padPos, universalTime, craft.Ship);
        }
        else
        {
            var radius = R + padClearanceMetres;
            var elements = new OrbitalElements(
                SemiMajorAxis: radius,
                Eccentricity: 0,
                Inclination: 0,
                ArgumentOfPeriapsis: 0,
                LongitudeOfAscendingNode: 0,
                MeanAnomaly: 0,
                Epoch: universalTime,
                BodyRefId: body.Id);
            vessel = new RailsVessel(body.Id, elements, universalTime, name: craft.Ship);
        }

        return new CraftSpawnResult(
            vessel, inventory, dryMass, craft.Parts.Count, assembly, com, built.Warnings);
    }

    /// <summary>Overload using <see cref="PartCatalogue.ByName"/>.</summary>
    public static CraftSpawnResult ToSurface(
        CraftDocument craft,
        PartCatalogue partCatalogue,
        BodyRecord body,
        double universalTime,
        double padClearanceMetres = DefaultPadClearanceMetres,
        bool allowMissingParts = false,
        bool useAssemblyCom = false,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        int currentStage = 0,
        Vec3? bodyFixedPosition = null)
    {
        Guard.ThrowIfNull(partCatalogue);
        return ToSurface(
            craft, partCatalogue.ByName, body, universalTime, padClearanceMetres,
            allowMissingParts, useAssemblyCom, resourceDensities, currentStage,
            bodyFixedPosition);
    }

    /// <summary>
    /// Continuous body-relative pad state for physics free-play.
    /// Velocity is the surface velocity of a rotating body (<c>ω × r</c>), or
    /// zero when the body has no rotation period. Default position is
    /// <c>R + clearance</c> on +X; an explicit <paramref name="bodyFixedPosition"/>
    /// wins when supplied.
    /// </summary>
    public static PhysicsState SurfacePhysicsState(
        BodyRecord body,
        double universalTime,
        double mass,
        double padClearanceMetres = DefaultPadClearanceMetres,
        Vec3? bodyFixedPosition = null)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "SurfacePhysicsState requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));
        if (padClearanceMetres < 0)
            throw new ArgumentOutOfRangeException(nameof(padClearanceMetres));
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass));

        Vec3 position;
        if (bodyFixedPosition is { } padPos)
        {
            if (padPos.SqrMagnitude == 0)
                throw new ArgumentException("Pad position must be non-zero.", nameof(bodyFixedPosition));
            position = padPos;
        }
        else
        {
            position = new Vec3(R + padClearanceMetres, 0, 0);
        }

        return new PhysicsState(
            body.Id,
            position,
            BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod),
            universalTime,
            mass);
    }

    /// <summary>
    /// Circular-orbit rails bookkeeping through <paramref name="bodyFixedPosition"/>.
    /// Kepler coast is not the pad model — this exists so a World vessel has a valid
    /// element set at that point when the true physics velocity is zero or radial
    /// (which <see cref="TwoBody.ElementsFromState"/> rejects as h = 0).
    /// </summary>
    public static RailsVessel CircularBookkeepingAt(
        BodyRecord body,
        Vec3 bodyFixedPosition,
        double universalTime,
        string? name = null)
    {
        if (body.Mu <= 0)
            throw new ArgumentException("Body μ must be > 0.", nameof(body));
        var rMag = bodyFixedPosition.Magnitude;
        if (rMag <= 0)
            throw new ArgumentException("Pad position must be non-zero.", nameof(bodyFixedPosition));

        // Prefer +Z as the orbit pole so a +X position recovers equatorial
        // (inc = 0, LAN = 0, MA = 0) bookkeeping, matching ToSurface's default.
        var pole = System.Math.Abs(Vec3.Dot(bodyFixedPosition / rMag, Vec3.UnitZ)) > 0.99
            ? Vec3.UnitX
            : Vec3.UnitZ;
        var vDir = Vec3.Cross(pole, bodyFixedPosition);
        if (vDir.SqrMagnitude == 0)
            vDir = Vec3.UnitY;
        var vCirc = System.Math.Sqrt(body.Mu / rMag);
        var state = new StateVector(bodyFixedPosition, vDir.Normalized * vCirc);
        var elements = TwoBody.ElementsFromState(body.Mu, state, universalTime, body.Id);
        return new RailsVessel(body.Id, elements, universalTime, name);
    }
}
