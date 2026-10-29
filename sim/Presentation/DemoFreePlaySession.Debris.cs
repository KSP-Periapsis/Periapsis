// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 067: every non-primary vessel comes to rest on the ground (or is destroyed by it), held
/// pieces are solid, and chutes on debris work.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Mass given to a held piece in a sphere collision: it does not move, the primary does.
    /// </summary>
    private const double HeldPieceCollisionMassKg = 1e30;

    /// <summary>
    /// Periapsis margin above the equatorial radius under which a rails vessel is checked against
    /// the ground — the same pre-check <see cref="PrimaryWouldIntersectSurface"/> uses, so ordinary
    /// orbits pay nothing.
    /// </summary>
    private const double RailsGroundCheckMarginMetres = 1_000;

    private readonly Dictionary<int, (IReadOnlyList<CraftAssemblyPart> Parts, Aero.VesselDragOcclusion? Occlusion)>
        _debrisOcclusion = new();

    private readonly Dictionary<int, (IReadOnlyList<CraftAssemblyPart> Parts, double Inertia)> _debrisInertia = new();

    /// <summary>Debris vessels destroyed by the ground since the session started (plan 067).</summary>
    public int DebrisDestroyedCount { get; private set; }

    /// <summary>
    /// The last debris loss: universal time and a line for the HUD ("Stage debris destroyed"). Null
    /// until one happens.
    /// </summary>
    public (double Time, string Message)? LastDebrisLoss { get; private set; }

    /// <summary>
    /// One bubble step for unpacked debris <paramref name="index"/>: chutes, per-part drag (the
    /// primary's aero path, at the piece's stored attitude, which is not integrated), then gravity.
    /// Stops at the first sub-step whose CoM is at or below the piece's rest radius — the surface
    /// plus its own clearance (plan 065) — and reports <paramref name="touchedDown"/>.
    /// </summary>
    private PhysicsState StepDebrisInBubble(
        int index, PhysicsState phys, BodyRecord body, double deltaTime, out bool touchedDown)
    {
        touchedDown = false;
        var dbLap = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        var entry = World.Vessels[index];
        var parts = entry.AssemblyParts;
        var attitude = entry.Attitude ?? Quat.Identity;
        var atmosphere = _atmospheresByBodyId is { Count: > 0 } && _atmospheresByBodyId.TryGetValue(body.Id, out var atm)
            ? (Aero.AtmosphereSource?)atm
            : null;
        var clearance = PieceClearance(parts, attitude, phys.Position);
        DebrisLaps.Lap(0, ref dbLap);

        Dictionary<string, Data.Parts.DragCube>? chuteCubes = null;
        if (parts is { Count: > 0 })
        {
            var radar = phys.Position.Magnitude - (SurfaceRadiusUnder(phys.Position, body, phys.UniversalTime) ?? 0.0);
            chuteCubes = StepParachutes(parts, entry.ActivatedPartIds, atmosphere, phys, deltaTime,
                index, radar, isLanded: false);
        }
        DebrisLaps.Lap(1, ref dbLap);

        var aeroReady = parts is { Count: > 0 } && atmosphere is not null
            && _dragCubesByPartName is not null && _physicsConfig is not null;
        IReadOnlyList<CraftAssemblyPart>? bodyParts = null;
        Aero.VesselDragOcclusion? occlusion = null;
        if (aeroReady)
        {
            bodyParts = ToBodyFrameAboutCom(parts!, CraftAssembly.ComputeCom(parts!));
            occlusion = DebrisOcclusion(index, parts!);
            if (occlusion is not null)
                occlusion = ApplyEnclosures(occlusion, entry);
            if (occlusion is not null && DeployCubeOverrides(index, parts!, chuteCubes) is { } cubeOverrides)
                occlusion = occlusion with { CubeOverrides = cubeOverrides };
        }

        DebrisLaps.Lap(2, ref dbLap);
        var mass = phys.Mass > 0 ? phys.Mass : 1.0;
        // Plan 608: the piece turns. It keeps the rate it had at separation (a stored body-frame rate, plus whatever the push of a decoupler gave),
        // and in air the aerodynamic torque turns it (the heavy end leads, as in the original), damped by the config's angular drag.
        var omega0 = entry.AngularVelocity ?? Vec3.Zero;
        // Plan 677: a piece with a lit engine, propellant and a throttle (or a solid motor) burns: thrust along its own attitude, its propellant used.
        var burning = TryPrepareDebrisBurn(entry, out var burnGroups, out var burnAxis, out var burnGate);
        var burnInventory = burning ? entry.Inventory : null;
        var turning = omega0.SqrMagnitude > 0 || aeroReady || burning;
        var att = new AttitudeState(attitude, omega0);
        var inertia = turning ? DebrisInertia(index, parts) : 1.0;
        var angularDrag = _physicsConfig?.AngularDragMultiplier ?? 0.0;
        DebrisLaps.Lap(3, ref dbLap);
        var remaining = deltaTime;
        while (remaining > 0)
        {
            var dt = remaining < PhysicsMaxStep ? remaining : PhysicsMaxStep;
            if (burnInventory is not null && ActiveEngines.LiveGroups(burnGroups, burnInventory).Count > 0)
            {
                var thrustDirection = att.Orientation.Rotate(burnAxis);
                if (aeroReady)
                {
                    (phys, burnInventory, _, att, _, _, _) = PoweredPhysics.StepWithAttitude(
                        phys, burnInventory, body.Mu, dt, att, bodyParts!, _dragCubesByPartName!, _physicsConfig!, inertia,
                        Vec3.Zero, burnGroups[0].Thruster, firing: true, atmosphere: atmosphere, throttle: burnGate,
                        thrustDirectionOverride: thrustDirection, rotationPeriodSeconds: body.RotationPeriod,
                        liftingSurfacesByPartName: _liftingSurfacesByPartName, dragOcclusion: occlusion, thrusterGroups: burnGroups);
                }
                else
                {
                    (phys, burnInventory, _) = PoweredPhysics.Step(
                        phys, burnInventory, body.Mu, dt, burnGroups[0].Thruster, firing: true, throttle: burnGate,
                        thrustDirectionOverride: thrustDirection, rotationPeriodSeconds: body.RotationPeriod, thrusterGroups: burnGroups);
                    if (turning)
                        att = AttitudeState.Integrate(att, Vec3.Zero, inertia, dt);
                }
            }
            else if (aeroReady)
            {
                (phys, att, _) = PhysicsIntegrator.StepWithAttitude(
                    phys, att, body.Mu, dt, mass,
                    thrustAcceleration: Vec3.Zero, controlTorque: Vec3.Zero,
                    momentOfInertia: inertia, angularDragMultiplier: angularDrag,
                    atmosphere: atmosphere, bodyFrameParts: bodyParts,
                    dragCubesByPartName: _dragCubesByPartName, physics: _physicsConfig,
                    rotationPeriodSeconds: body.RotationPeriod,
                    liftingSurfacesByPartName: _liftingSurfacesByPartName,
                    dragOcclusion: occlusion);
            }
            else
            {
                phys = PhysicsIntegrator.Step(phys, body.Mu, dt);
                if (turning)
                    att = AttitudeState.Integrate(att, Vec3.Zero, inertia, dt); // free turning, nothing to slow it
            }
            remaining -= dt;

            if (SurfaceRadiusUnder(phys.Position, body, phys.UniversalTime) is double surface
                && phys.Position.Magnitude <= surface + clearance)
            {
                touchedDown = true;
                break;
            }
        }

        DebrisLaps.Lap(4, ref dbLap);
        if (burning && burnInventory is not null && parts is { Count: > 0 })
        {
            var stepBefore = entry.Inventory!;
            var live = LiveDebrisEngineIds(burnGroups, burnInventory, parts);
            if (live is not null)
                _debrisBurning[index] = live;
            else if (_debrisEngineScans.TryGetValue(parts, out var scan))
                scan.Dry = true; // the last of the propellant went in this step
            if (!UnlimitedPropellant && !ReferenceEquals(burnInventory, stepBefore) && index < World.Vessels.Count)
                World.ReplaceInventory(index, burnInventory);
            else if (UnlimitedPropellant)
                phys = phys with { Mass = stepBefore.TotalMassKg };
        }
        if (turning && index < World.Vessels.Count)
        {
            var omegaOut = att.AngularVelocity.SqrMagnitude > 1e-12 ? att.AngularVelocity : (Vec3?)null;
            World.SetAttitudeState(index, att.Orientation, omegaOut);
        }
        DebrisLaps.Lap(5, ref dbLap);
        return phys;
    }

    /// <summary>Plan 618: where one debris piece's bubble step spends its time (clearance, chutes, occlusion and cubes, inertia, the integration loop, the stored attitude); given to the profiler once a frame.</summary>
    private static readonly Periapsis.Sim.Diagnostics.LapSet DebrisLaps = new(
        "db.clearance", "db.chutes", "db.occlusion", "db.inertia", "db.integrate", "db.store-attitude");

    /// <summary>Plan 608: the scalar moment of inertia of debris <paramref name="index"/> (floored so a light piece cannot take an infinite turning rate), kept for the part list.</summary>
    private double DebrisInertia(int index, IReadOnlyList<CraftAssemblyPart>? parts)
    {
        if (parts is not { Count: > 0 })
            return 1.0;
        if (_debrisInertia.TryGetValue(index, out var cached) && ReferenceEquals(cached.Parts, parts))
            return cached.Inertia;
        var inertia = System.Math.Max(0.1, MomentOfInertia.Compute(parts, CraftAssembly.ComputeCom(parts), _partExtentsByPartName));
        _debrisInertia[index] = (parts, inertia);
        return inertia;
    }

    /// <summary>
    /// Plan 608: after a rails step, a vessel that is not the primary and has a turning rate (debris in vacuum or out of range) carries on turning:
    /// its stored attitude moves on at its stored rate, so unpacking it later, or saving and resuming, finds it where a physics step would have left it.
    /// Air drag on the rate is not applied on rails (a piece above the flying pack range is out of the air in practice).
    /// </summary>
    private void AdvanceDebrisAttitudeOnRails(HashSet<int>? skip, double deltaTime)
    {
        if (deltaTime <= 0)
            return;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (i == PrimaryVesselIndex || (skip?.Contains(i) ?? false))
                continue;
            var entry = World.Vessels[i];
            if (entry.AngularVelocity is not { } omega || omega.SqrMagnitude <= 0 || entry.LandedBodyFixed is not null)
                continue;
            // A free turn of the fixed body-frame rate over the whole step, in one go: exact for a constant rate.
            var next = AttitudeState.Integrate(new AttitudeState(entry.Attitude ?? Quat.Identity, omega), Vec3.Zero, 1.0, deltaTime);
            World.SetAttitudeState(i, next.Orientation, omega);
        }
    }

    /// <summary>
    /// Debris <paramref name="index"/> has reached the ground: run the impact cascade on its own parts
    /// (plan 062's rule, with the piece's tolerances), hold what survives on the surface and remove a
    /// total loss. Pieces it breaks into are held where they are. Removing a vessel shifts the indices
    /// after it, so callers go highest index first.
    /// </summary>
    private void LandDebris(int index, BodyRecord body)
    {
        if (index <= PrimaryVesselIndex || index >= World.Vessels.Count)
            return;
        var entry = World.Vessels[index];
        var phys = _unpacked.TryGetValue(index, out var live)
            ? live
            : PhysicsState.FromRails(entry.Vessel, body.Mu, entry.Inventory?.TotalMassKg ?? 1.0);
        _unpacked.Remove(index);
        _debrisOcclusion.Remove(index);
        if (entry.AngularVelocity is not null)
        {
            World.SetAttitudeState(index, entry.Attitude ?? Quat.Identity, null); // plan 608: what lands stops turning
            entry = World.Vessels[index];
        }

        var parts = entry.AssemblyParts;
        if (parts is not { Count: > 0 } || _crashToleranceByPartId is null)
        {
            HoldPieceOnSurface(index, body, 0);
            return;
        }

        var attitude = entry.Attitude ?? Quat.Identity;
        var (spheres, _) = VesselCollisionShape.Derive(parts, partExtentsByPartName: _partExtentsByPartName);
        var rotated = new CollisionSphere[spheres.Count];
        for (var i = 0; i < spheres.Count; i++)
        {
            var s = spheres[i];
            rotated[i] = new CollisionSphere(
                attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(s.CentreBodyMetres)), s.RadiusMetres, s.PartInstanceId);
        }

        var up = phys.Position.SqrMagnitude > 0 ? phys.Position.Normalized : Vec3.UnitY;
        var surfaceRelative = phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        var result = ImpactResolution.Resolve(rotated, surfaceRelative, Vec3.Zero, up, BuildToleranceByInstanceId(index));

        switch (result.Verdict)
        {
            case ImpactVerdict.None:
                HoldPieceOnSurface(index, body, 0);
                break;
            case ImpactVerdict.Partial:
            {
                var ids = new List<string>(result.Destroyed.Count);
                foreach (var d in result.Destroyed)
                    ids.Add(d.PartInstanceId);
                RecordDestruction(index, phys.Position, ids, primary: false); // plan 480
                var pieces = World.RemoveParts(index, ids, BuildDryMassByInstanceId(index));
                HoldPieceOnSurface(index, body, 0);
                ClassifyNewPieces(World.Vessels.Count - pieces); // plan 626
                AdoptCrashPieces(index, World.Vessels.Count - pieces); // plan 729: pieces of a crash piece go with it
                for (var k = World.Vessels.Count - pieces; k < World.Vessels.Count; k++)
                    HoldPieceOnSurface(k, body, 0);
                break;
            }
            default:
                _debrisImpactPosition = phys.Position;
                RemoveDebrisVessel(index, $"Stage debris destroyed ({result.MaxClosingSpeed:F1} m/s)", result.MaxClosingSpeed);
                break;
        }
    }

    /// <summary>
    /// Rails vessels that can reach the ground this step (plan 067 §B): not the primary, not held,
    /// not in the bubble, periapsis under the surface margin. Radius and radial speed are taken
    /// before the step so a step that carries a vessel through its periapsis can be caught.
    /// </summary>
    private List<(int Index, double RadialSpeed)>? CaptureRailsDebrisRadii(HashSet<int>? skip)
    {
        List<(int, double)>? candidates = null;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (i == PrimaryVesselIndex || (skip?.Contains(i) ?? false))
                continue;
            var entry = World.Vessels[i];
            if (entry.Kind == VesselKind.GroundFixture)
                continue;
            if (entry.LandedBodyFixed is not null)
                continue;
            var vessel = entry.Vessel;
            var body = FindBody(World, vessel.DominantBodyId);
            if (body.EquatorialRadius is not double R || R <= 0)
                continue;
            var el = vessel.Elements;
            if (el.Eccentricity < 0)
                continue;
            if (TwoBody.PeriapsisRadius(el.SemiMajorAxis, el.Eccentricity) >= R + RailsGroundCheckMarginMetres)
                continue;
            var rel = vessel.RelativeState(body.Mu);
            var radial = rel.Position.SqrMagnitude > 0 ? Vec3.Dot(rel.Velocity, rel.Position.Normalized) : 0.0;
            (candidates ??= new List<(int, double)>()).Add((i, radial));
        }
        return candidates;
    }

    /// <summary>
    /// After a rails step: destroy every candidate now under the ground under it, or carried through
    /// a periapsis below the surface by the step (plan 067 §B). Nobody is watching, and it hit at
    /// orbital-ish speed.
    /// </summary>
    private void DestroyRailsDebrisBelowSurface(List<(int Index, double RadialSpeed)>? candidates)
    {
        if (candidates is null)
            return;
        for (var c = candidates.Count - 1; c >= 0; c--)
        {
            var (index, radialBefore) = candidates[c];
            if (index >= World.Vessels.Count)
                continue;
            var vessel = World.Vessels[index].Vessel;
            var body = FindBody(World, vessel.DominantBodyId);
            var rel = vessel.RelativeState(body.Mu);
            var surface = SurfaceRadiusUnder(rel.Position, body, vessel.UniversalTime) ?? body.EquatorialRadius ?? 0.0;
            var radialAfter = rel.Position.SqrMagnitude > 0 ? Vec3.Dot(rel.Velocity, rel.Position.Normalized) : 0.0;
            var pe = TwoBody.PeriapsisRadius(vessel.Elements.SemiMajorAxis, vessel.Elements.Eccentricity);
            var below = rel.Position.Magnitude <= surface;
            var throughPeriapsis = radialBefore < 0 && radialAfter >= 0 && pe < (body.EquatorialRadius ?? 0.0);
            if (below || throughPeriapsis)
                RemoveDebrisVessel(index, "Stage debris destroyed");
        }
    }

    /// <summary>
    /// Rails step for everything but the primary-driven paths, with the ground check above. The one
    /// place the session advances rails, so no path can let debris orbit underground.
    /// </summary>
    private void AdvanceRailsWithGround(HashSet<int>? skip, double deltaTime, double maxStep)
    {
        var candidates = CaptureRailsDebrisRadii(skip);
        if (skip is null)
            World.AdvanceRails(deltaTime, maxStep);
        else
            World.AdvanceRailsSkipping(skip, deltaTime, maxStep);
        AdvanceDebrisAttitudeOnRails(skip, deltaTime);
        DestroyRailsDebrisBelowSurface(candidates);
    }

    /// <summary>
    /// Plan 323: the inertial position and attitude at <paramref name="ut"/> of vessel <paramref name="index"/>, which is held on the ground (<c>LandedBodyFixed</c>):
    /// its body-fixed point carried round by the body to that time, and its stored body-fixed attitude turned the same way (else its record's attitude).
    /// </summary>
    private (Vec3 Position, Quat Attitude) HeldPieceAt(int index, BodyRecord body, double ut)
    {
        var entry = World.Vessels[index];
        if (entry.LandedBodyFixed is not { } fixedPoint)
            return (entry.Vessel.RelativeState(body.Mu).Position, entry.Attitude ?? Quat.Identity);
        var theta = body.RotationAngleAt(ut);
        var attitude = _heldAttitudeBodyFixed.TryGetValue(index, out var stored)
            ? (Quat.FromAxisAngle(Vec3.UnitZ, theta) * stored).Normalized
            : entry.Attitude ?? Quat.Identity;
        return (BodyFixedFrame.ToInertial(fixedPoint, theta), attitude);
    }

    /// <summary>
    /// Held pieces are solid (plan 067 §C): each is a static bounding sphere the primary bounces off.
    /// Static means it takes no impulse — a held piece has no velocity of its own in the body frame.
    /// </summary>
    private void ResolveHeldPieceCollisions(BodyRecord body, HashSet<int> skip)
    {
        if (_flight?.ActivePhysics is not { } primary)
            return;
        // Plan 454: a standing person the primary strikes at speed is thrown or killed instead of acting as a static solid.
        var strikes = new List<PersonStrike>();
        var primaryRadius = CollisionReach(World.Vessels[PrimaryVesselIndex].AssemblyParts);
        var changed = false;
        // Plan 090: resolve every held piece against the primary at the start of the pass, then apply
        // the summed corrections once, so the result does not depend on the order of the vessels.
        var snapshot = primary;
        var primaryAttitude = EffectiveAttitude;
        var primaryPosition = Vec3.Zero;
        var primaryVelocity = Vec3.Zero;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (i == PrimaryVesselIndex || World.Vessels[i].LandedBodyFixed is null
                || World.Vessels[i].Kind == VesselKind.GroundFixture)
                continue;
            var entry = World.Vessels[i];
            if (entry.Vessel.DominantBodyId != primary.DominantBodyId)
                continue;
            // Plan 323: where the held piece is at the primary's time, not where its rails record was last written. The record is one step old and a
            // point on a turning body moves 175 m/s (home body), so a person walking to a landed pod met it about 3.5 m (one 20 ms step) to the side of where it is drawn.
            var (pos, heldAttitude) = HeldPieceAt(i, body, primary.UniversalTime);
            var otherRadius = CollisionReach(entry.AssemblyParts);
            if ((pos - primary.Position).Magnitude >= primaryRadius + otherRadius)
            {
                // Out of reach: a separating piece resting clear of the primary is a normal piece from now on.
                EndSeparationExemption(i);
                continue;
            }
            var separating = IsSeparating(i); // plan 639: exempt only while the part boxes touch
            var held = new PhysicsState(body.Id, pos, BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod),
                primary.UniversalTime, HeldPieceCollisionMassKg);
            if (!TryComputeVesselCollision(
                    snapshot, primaryAttitude, World.Vessels[PrimaryVesselIndex].AssemblyParts, primaryRadius,
                    held, heldAttitude, entry.AssemblyParts, otherRadius,
                    out var positionA, out var velocityA, out _, out _))
            {
                if (separating)
                    EndSeparationExemption(i);
                continue;
            }
            if (separating)
                continue;
            if (PrimaryKind != VesselKind.Eva)
                TryStrikeHeldPerson(i, entry, snapshot, held, ref positionA, ref velocityA, strikes);
            primaryPosition += positionA;
            primaryVelocity += velocityA;
            changed = true;
        }

        if (changed)
        {
            primary = primary with
            {
                Position = primary.Position + primaryPosition,
                Velocity = primary.Velocity + primaryVelocity,
            };
            _flight = FlightSession.FromPhysics(primary, _flight.Policy, _flight.Name)
                .WithAttitude(_flight.Attitude ?? _attitude);
        }

        if (strikes.Count > 0)
            ApplyPersonStrikes(strikes, body, skip);
    }

    /// <summary>
    /// Plan 639: true when vessel <paramref name="index"/> is flying inside an atmosphere (below its top), not held on the ground, and on a path that falls
    /// (slower than a circular orbit there): the original destroys such a vessel when it is unloaded (it goes on rails, or the flight is left).
    /// </summary>
    private bool IsDoomedWhenUnloaded(int index)
    {
        var entry = World.Vessels[index];
        if (entry.Kind is VesselKind.GroundFixture or VesselKind.Flag || entry.LandedBodyFixed is not null)
            return false;
        var body = FindBody(World, entry.Vessel.DominantBodyId);
        if (body.AtmosphereTopAltitude is not double top || top <= 0 || body.EquatorialRadius is not double radius || radius <= 0 || body.Mu <= 0)
            return false;
        if (PositionOf(index, body) is not { } state || state.Position.SqrMagnitude <= 0)
            return false;
        var r = state.Position.Magnitude;
        if (r - radius >= top)
            return false;
        return state.Velocity.SqrMagnitude < body.Mu / r;
    }

    /// <summary>
    /// Plan 639: destroys the vessels that are unloaded inside an atmosphere on a falling path (<see cref="IsDoomedWhenUnloaded"/>). With
    /// <paramref name="leavingFlight"/> every vessel but the controlled one counts, and the controlled one too when it is debris (a recovery
    /// leaves debris as the session's vessel); otherwise only those outside the physics bubble. Returns how many were destroyed.
    /// </summary>
    public int DestroyDoomedUnloadedVessels(bool leavingFlight)
    {
        var destroyed = 0;
        for (var i = World.Vessels.Count - 1; i > PrimaryVesselIndex; i--)
        {
            if (!leavingFlight && _unpacked.ContainsKey(i))
                continue;
            if (!IsDoomedWhenUnloaded(i))
                continue;
            RemoveDebrisVessel(i, "Stage debris destroyed (unloaded in the air)");
            destroyed++;
        }
        while (leavingFlight && World.Vessels.Count > PrimaryVesselIndex && IsUncontrollableVessel(PrimaryVesselIndex) && IsDoomedWhenUnloaded(PrimaryVesselIndex))
        {
            RemoveControlledVessel();
            DebrisDestroyedCount++;
            destroyed++;
        }
        return destroyed;
    }

    /// <summary>
    /// Remove debris vessel <paramref name="index"/> and shift every per-index reference after it.
    /// </summary>
    /// <param name="index">The vessel's index.</param>
    /// <param name="message">The toast line ("Stage debris destroyed").</param>
    /// <param name="impactSpeedMetresPerSecond">The closing speed of the impact inside the loaded area, or null for a rails vessel whose path met the ground (plan 364: the message's reason).</param>
    private void RemoveDebrisVessel(int index, string message, double? impactSpeedMetresPerSecond = null)
    {
        if (index <= PrimaryVesselIndex || index >= World.Vessels.Count)
            return;
        // Plan 480: where it hit (set by LandDebris; a rails piece has none and is placed from its orbit), for the explosion the head draws.
        RecordDestruction(index, _debrisImpactPosition, null, primary: false);
        _debrisImpactPosition = null;
        var name = World.Vessels[index].Vessel.Name ?? "";
        var routine = IsDebrisVessel(index);
        var hasAtmosphere = FindBody(World, World.Vessels[index].Vessel.DominantBodyId).AtmosphereTopAltitude is > 0;
        // Plan 071a: anyone aboard a piece the ground destroys is lost with it.
        RecordCrewLoss(World.LoseAllCrew(index), name);
        RemoveVesselCore(index);
        // Plan 364: a dropped stage is routine and says nothing; any other vessel that is lost while nobody controls it says why.
        if (!routine)
            PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, MessageTexts.LostTitle(name),
                impactSpeedMetresPerSecond is double speed ? MessageTexts.HitGroundBody(name, speed) : MessageTexts.CameDownBody(name, hasAtmosphere));

        DebrisDestroyedCount++;
        LastDebrisLoss = (UniversalTime, message);
    }

    /// <summary>
    /// Radius of the surface under an inertial position (plan 087): the terrain contact radius, raised
    /// to the pad deck radius (<see cref="PadBodyFixedPosition"/>'s magnitude, the plane the primary's
    /// aft end rests on, not <see cref="PadRestBodyFixedPosition"/> which includes the primary's own
    /// clearance) when the position is on the pad body inside the deck footprint. The deck is in the
    /// world whether or not the primary spawned on it, so this needs only a resolved pad position.
    /// Null when the body has no radius.
    /// </summary>
    private double? SurfaceRadiusUnder(Vec3 positionInertial, BodyRecord body, double universalTime)
    {
        if (body.EquatorialRadius is not double R || R <= 0 || positionInertial.SqrMagnitude == 0)
            return null;
        var bodyFixed = BodyFixedFrame.FromInertial(positionInertial, body.RotationAngleAt(universalTime));
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(bodyFixed);
        var terrain = SurfaceQuery.ContactRadius(body, ElevationSampler, lat, lon);
        if (IsInPadFootprint(positionInertial, universalTime, body.Id))
        {
            var deck = PadBodyFixedPosition.Magnitude;
            if (deck > terrain)
                return deck;
        }
        return terrain;
    }

    /// <summary>
    /// How far a piece reaches below its CoM along local up (plan 065's rule for a non-primary, on part boxes since
    /// plan 095, launch clamps left out). Falls back to the collision spheres when there are no part extents.
    /// </summary>
    private double PieceClearance(IReadOnlyList<CraftAssemblyPart>? parts, Quat attitude, Vec3 positionInertial)
    {
        if (parts is not { Count: > 0 } || positionInertial.SqrMagnitude == 0)
            return 0.0;
        var up = positionInertial.Normalized;
        if (VesselCollisionShape.BoxClearanceBelowCentre(
                parts, _partExtentsByPartName, attitude, up, _launchClampPartNames) is { } box)
            return box;
        var (spheres, _) = VesselCollisionShape.Derive(parts, partExtentsByPartName: _partExtentsByPartName);
        return VesselCollisionShape.ClearanceBelowCentre(spheres, attitude, up) ?? 0.0;
    }

    private Aero.VesselDragOcclusion? DebrisOcclusion(int index, IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_debrisOcclusion.TryGetValue(index, out var cached) && ReferenceEquals(cached.Parts, parts))
            return cached.Occlusion;
        var occlusion = _partCatalogueByName is not null && _dragCubesByPartName is not null
            ? Aero.DragOcclusion.Compute(parts, _partCatalogueByName, _dragCubesByPartName,
                Aero.VesselAeroSampler.DefaultDragCubeLabel, _liftingSurfacesByPartName,
                World.Vessels[index].SelectedVariants, ServoFractions(World.Vessels[index], ServoParts))
            : null;
        _debrisOcclusion[index] = (parts, occlusion);
        return occlusion;
    }
}
