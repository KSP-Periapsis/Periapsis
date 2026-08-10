using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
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
        ArgumentNullException.ThrowIfNull(craft);
        ArgumentNullException.ThrowIfNull(partCatalogue);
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
        ArgumentNullException.ThrowIfNull(partCatalogue);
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
    /// Free-play surface / pad spawn: place at <c>R + clearance</c> on +X in the body-centred frame,
    /// velocity ≈ 0 (static pad). Rails elements are re-elementised from that state for bookkeeping;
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
        int currentStage = 0)
    {
        ArgumentNullException.ThrowIfNull(craft);
        ArgumentNullException.ThrowIfNull(partCatalogue);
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

        // Toy pad: fixed point on +X, non-rotating body frame.
        // Rails bookkeeping uses circular elements at pad radius (Kepler coast is not the pad model).
        // Free-play physics uses SurfacePhysicsState (r = R+clearance, v = 0).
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

        var vessel = new RailsVessel(body.Id, elements, universalTime, name: craft.Ship);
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
        int currentStage = 0)
    {
        ArgumentNullException.ThrowIfNull(partCatalogue);
        return ToSurface(
            craft, partCatalogue.ByName, body, universalTime, padClearanceMetres,
            allowMissingParts, useAssemblyCom, resourceDensities, currentStage);
    }

    /// <summary>
    /// Continuous body-relative pad state (r = R+clearance on +X, v = 0) for physics free-play.
    /// </summary>
    public static PhysicsState SurfacePhysicsState(
        BodyRecord body,
        double universalTime,
        double mass,
        double padClearanceMetres = DefaultPadClearanceMetres)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "SurfacePhysicsState requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));
        if (padClearanceMetres < 0)
            throw new ArgumentOutOfRangeException(nameof(padClearanceMetres));
        if (mass <= 0)
            throw new ArgumentOutOfRangeException(nameof(mass));

        var radius = R + padClearanceMetres;
        return new PhysicsState(
            body.Id,
            new Vec3(radius, 0, 0),
            Vec3.Zero,
            universalTime,
            mass);
    }
}
