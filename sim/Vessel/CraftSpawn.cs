// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
/// <param name="AssemblyCentreOfMass">
/// Assembly-frame centre of mass computed when <c>useAssemblyCom</c> was requested. For
/// <c>CraftSpawn.ToSurface</c> this is no longer purely inert bookkeeping: it (via
/// <see cref="CraftAssembly.AftClearance"/>) is consumed to correct the pad-placement radius so
/// <see cref="Vessel"/>'s tracked position sits at true CoM rather than at an arbitrary
/// ground-clearance point (docs/plans/020-vessel-attitude-dynamics-task.md, Block 6).
/// <c>CraftSpawn.ToCircularOrbit</c>/<c>ToCircularOrbitRadius</c> still do not use it — see those
/// methods' doc comments for why.
/// </param>
public readonly record struct CraftSpawnResult(
    RailsVessel Vessel,
    ResourceInventory Inventory,
    double DryMassKg,
    int PartCount,
    CraftAssembly? Assembly,
    Vec3? AssemblyCentreOfMass,
    IReadOnlyList<string>? ResourceWarnings = null)
{
    public double WetMassKg => Inventory.TotalMassKg;
    public double PropellantMassKg => Inventory.TotalMassKg - DryMassKg;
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
    /// records CoM (orbit still places the single point-mass vessel at radius \(R+h\); CoM is
    /// assembly bookkeeping). Unlike <see cref="ToSurface"/>, no aft-clearance correction is
    /// applied here: an orbital spawn has no ground-clearance constraint, so any point along the
    /// chosen circular orbit is an equally valid definition of "where CoM starts" — this asymmetry
    /// with <see cref="ToSurface"/> is intentional, not an oversight.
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
        int currentStage = 0,
        double meanAnomalyRadians = 0,
        string? vesselName = null)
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
            currentStage,
            meanAnomalyRadians,
            vesselName);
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
        int currentStage = 0,
        double meanAnomalyRadians = 0,
        string? vesselName = null)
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
            assembly = CraftAssembly.Build(craft, partCatalogue, resourceDensities);
            com = assembly.CentreOfMass;
        }

        var built = CraftResourceBuilder.BuildInventory(craft, partCatalogue, resourceDensities, currentStage);
        var inventory = built.Inventory;
        var dryMass = built.DryMassKg;

        var elements = new OrbitalElements(
            SemiMajorAxis: radiusFromCentre,
            Eccentricity: 0,
            Inclination: 0,
            ArgumentOfPeriapsis: 0,
            LongitudeOfAscendingNode: 0,
            MeanAnomaly: meanAnomalyRadians,
            Epoch: universalTime,
            BodyRefId: body.Id);

        var vessel = new RailsVessel(body.Id, elements, universalTime, name: vesselName ?? craft.Ship);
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
        int currentStage = 0,
        double meanAnomalyRadians = 0,
        string? vesselName = null)
    {
        Guard.ThrowIfNull(partCatalogue);
        return ToCircularOrbit(
            craft, partCatalogue.ByName, body, altitudeAboveSurface, universalTime,
            allowMissingParts, useAssemblyCom, resourceDensities, currentStage, meanAnomalyRadians, vesselName);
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
    /// <remarks>
    /// <para>
    /// <paramref name="padClearanceMetres"/> (and, when given, <paramref name="bodyFixedPosition"/>)
    /// describe where the craft's aft (engine) end should sit above the pad, not where its centre
    /// of mass should sit. When <paramref name="useAssemblyCom"/> is true, the vessel's *tracked*
    /// position — what <see cref="CraftSpawnResult.Vessel"/> reports, and therefore what the
    /// render root sits at (docs/plans/020-vessel-attitude-dynamics-task.md, Block 1) — is true
    /// CoM. Left uncorrected, this would put the craft's aft end
    /// <see cref="CraftAssembly.AftClearance"/> metres *below* the intended clearance point (the
    /// bug this remark exists to prevent a regression back to: the craft rotating about a point
    /// outside its own mesh). To keep the aft end at the originally-intended clearance point while
    /// the tracked point sits at CoM, this method adds <see cref="CraftAssembly.AftClearance"/> to
    /// the placement radius, along the same direction (+X, or
    /// <c>bodyFixedPosition.Normalized</c>) — i.e. the final tracked magnitude is
    /// <c>originalMagnitude + aftClearance</c>.
    /// </para>
    /// <para>
    /// This assumes the craft's stack axis (assembly +Y) points along the radial "up" direction at
    /// spawn: the pad's rocket-on-its-tail start, and since plan 088 the runway's too (planes sit on
    /// their gear with assembly +Y up). A craft spawned with another axis up would not get a correct
    /// correction from this method; the session adds a sphere-clearance correction for those.
    /// </para>
    /// <para>
    /// When <paramref name="useAssemblyCom"/> is false, this correction does not apply and
    /// placement is byte-identical to before Block 6 — no regression for callers that don't use
    /// assembly CoM.
    /// </para>
    /// </remarks>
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
        Vec3? bodyFixedPosition = null,
        string? vesselName = null)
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
            assembly = CraftAssembly.Build(craft, partCatalogue, resourceDensities);
            com = assembly.CentreOfMass;
        }

        var built = CraftResourceBuilder.BuildInventory(craft, partCatalogue, resourceDensities, currentStage);
        var inventory = built.Inventory;
        var dryMass = built.DryMassKg;

        // Aft-clearance correction (Block 6): padClearanceMetres/bodyFixedPosition describe where
        // the craft's aft end sits, but the tracked point (this method's return value, and hence
        // the render root) is CoM when useAssemblyCom is true. Push the tracked radius out by
        // AftClearance, along the same direction, so the aft end still sits at the originally
        // intended clearance point. See the ToSurface doc remarks above for the full rationale
        // and the nose-points-radially-outward assumption this relies on.
        // Plan 088: this applies on the runway too. A runway spawn now stands the craft on its own up
        // (assembly +Y, or its wheels' down), so the stack axis is radial-out there as on the pad and
        // AftClearance is the radial distance from CoM to the aft end. (A craft whose wheel override turned
        // it off assembly +Y gets a further sphere-clearance correction from the session, not from here.)
        var aftClearance = useAssemblyCom && assembly is not null
            ? assembly.AftClearance
            : 0.0;

        // Default toy pad: fixed point on +X, non-rotating body frame. Explicit position
        // uses the same circular bookkeeping fiction through that point instead.
        // Free-play physics uses SurfacePhysicsState (v = 0).
        RailsVessel vessel;
        if (bodyFixedPosition is { } padPos)
        {
            var correctedPadPos = aftClearance != 0.0
                ? padPos.Normalized * (padPos.Magnitude + aftClearance)
                : padPos;
            vessel = CircularBookkeepingAt(body, correctedPadPos, universalTime, vesselName ?? craft.Ship);
        }
        else
        {
            var radius = R + padClearanceMetres + aftClearance;
            var elements = new OrbitalElements(
                SemiMajorAxis: radius,
                Eccentricity: 0,
                Inclination: 0,
                ArgumentOfPeriapsis: 0,
                LongitudeOfAscendingNode: 0,
                MeanAnomaly: 0,
                Epoch: universalTime,
                BodyRefId: body.Id);
            vessel = new RailsVessel(body.Id, elements, universalTime, name: vesselName ?? craft.Ship);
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
        Vec3? bodyFixedPosition = null,
        string? vesselName = null)
    {
        Guard.ThrowIfNull(partCatalogue);
        return ToSurface(
            craft, partCatalogue.ByName, body, universalTime, padClearanceMetres,
            allowMissingParts, useAssemblyCom, resourceDensities, currentStage,
            bodyFixedPosition, vesselName);
    }

    /// <summary>
    /// Continuous body-relative pad state for physics free-play.
    /// Velocity is the surface velocity of a rotating body (<c>ω × r</c>), or
    /// zero when the body has no rotation period. Default position is
    /// <c>R + clearance</c> on +X; an explicit <paramref name="bodyFixedPosition"/>
    /// wins when supplied.
    /// <para>
    /// CORRECTION: <paramref name="bodyFixedPosition"/> — as its name says — is body-fixed
    /// (rotating-frame) coordinates, but <see cref="PhysicsState.Position"/> is documented and
    /// used everywhere as INERTIAL ("same convention as rails/SOI"). This used to store the raw
    /// body-fixed value straight into <c>Position</c> unconverted, which is invisible at
    /// <paramref name="universalTime"/> == 0 (the two frames coincide there — every fresh
    /// <c>Create()</c> launch starts a brand-new world at UT 0) but wrong by the body's full
    /// rotation since UT 0 at any other time — exactly what a mid-session respawn (Revert to
    /// launch site, or the per-frame pad re-pin) does. The generic landed-vessel render path
    /// (<c>PartVesselRenderer.TryAttachLanded</c>'s non-pad branch) takes this "inertial" position
    /// at face value and de-spins it AGAIN by the current rotation angle, so the craft rendered
    /// kilometres from where it actually was told to spawn — the size of the error being exactly
    /// the body's own rotation arc-length over the elapsed universal time. The pad-deck render
    /// path never showed this because it bypasses <see cref="PhysicsState.Position"/> entirely and
    /// reads the session's own pad point directly.
    /// </para>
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

        Vec3 bodyFixed;
        if (bodyFixedPosition is { } padPos)
        {
            if (padPos.SqrMagnitude == 0)
                throw new ArgumentException("Pad position must be non-zero.", nameof(bodyFixedPosition));
            bodyFixed = padPos;
        }
        else
        {
            bodyFixed = new Vec3(R + padClearanceMetres, 0, 0);
        }

        // Position stored on PhysicsState must be inertial — see the CORRECTION above for why it is not the
        // body-fixed vector once universalTime is nonzero.
        var inertialPosition = BodyFixedFrame.ToInertial(bodyFixed, body.RotationAngleAt(universalTime));

        // CORRECTION (plan 221): this used to pass the BODY-FIXED point to SurfaceVelocity. SurfaceVelocity is
        // omega x r for an INERTIAL r, so the old velocity was the right vector rotated by -theta: correct only
        // while theta is ~0 (UT 0), a full 2*surface-speed (~330 m/s at theta = pi) wrong against the position at a
        // later start. The first contact step then read that as 330 m/s of relative ground speed and kicked the craft.
        return new PhysicsState(
            body.Id,
            inertialPosition,
            BodyFixedFrame.SurfaceVelocity(inertialPosition, body.RotationPeriod),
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
