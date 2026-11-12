// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>Plan 333: the sea is water (not a floor) where the seabed lies at least this far under the water plane (m).</summary>
    public const double DeepWaterMetres = 2.0;

    /// <summary>Largest step (s) the water load is integrated with in one go.</summary>
    public const double WaterSubstepSeconds = 0.01;

    private bool _inWater;
    private double _waterSubmergedVolume;
    private double _waterBuoyancyNewtons;
    private OrientedBox[]? _waterBodyBoxes;
    private OrientedBox[]? _waterWorldBoxes;
    private IReadOnlyList<CraftAssemblyPart>? _waterBoxesFrom;

    /// <summary>Plan 333: the primary vessel has a part in the sea and is floating, sinking or splashing, not resting on anything.</summary>
    public bool IsInWater => _inWater;

    /// <summary>
    /// Plan 411: the controlled vessel is splashed: a part is in the sea with buoyancy acting, or it rests on the sea-level plane over deep water (the rails and
    /// warp rest keeps it "landed"). Every consumer (the situation readout, science subjects, Recover, the crew log, the canopy cut) reads this one test.
    /// </summary>
    public bool IsSplashed => IsSplashedVessel(PrimaryVesselIndex);

    /// <summary>Plan 411: <see cref="IsSplashed"/> for any vessel: the live water state for the controlled one, else a held vessel whose point lies over deep water.</summary>
    private bool IsSplashedVessel(int index)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return false;
        if (HeldHostIndex(index) is var host and >= 0)
            return IsSplashedVessel(host);
        if (index == PrimaryVesselIndex)
        {
            if (PrimaryKind == VesselKind.Eva)
                return _evaSwimming;
            if (_inWater && _waterSubmergedVolume > 0)
                return true;
            if (!IsLanded || _restingSurfaceRadiusMetres > 0)
                return false;
        }
        else if (World.Vessels[index].LandedBodyFixed is null)
        {
            return false;
        }
        if (ElevationSampler is not { } sampler)
            return false;
        var body = FindBody(World, World.Vessels[index].Vessel.DominantBodyId);
        if (body.EquatorialRadius is not double radius || radius <= 0 || PositionOf(index, body) is not { } state)
            return false;
        var bodyFixed = BodyFixedFrame.FromInertial(state.Position, body.RotationAngleAt(World.UniversalTime));
        return IsDeepWaterBelow(body, sampler, bodyFixed, radius);
    }

    /// <summary>Plan 411: the seabed under the body-fixed point <paramref name="bodyFixed"/> lies at least <see cref="DeepWaterMetres"/> under the water plane.</summary>
    private static bool IsDeepWaterBelow(BodyRecord body, BodyElevationSampler sampler, Vec3 bodyFixed, double seaRadius)
    {
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(bodyFixed);
        // Plan 1623: only a body with a sea has water.
        return sampler.FloorsContactAtDatum(body.Id) && SurfaceQuery.DrawnGroundRadius(body, sampler, lat, lon) <= seaRadius - DeepWaterMetres;
    }

    /// <summary>Plan 411: the controlled person is floating in the sea (set by the person's step).</summary>
    private bool _evaSwimming;

    /// <summary>Plan 333: volume of water the primary vessel displaces now (m3).</summary>
    public double WaterSubmergedVolumeCubicMetres => _waterSubmergedVolume;

    /// <summary>Plan 333: buoyant force on the primary vessel now (N).</summary>
    public double WaterBuoyancyNewtons => _waterBuoyancyNewtons;

    /// <summary>
    /// Plan 333: the sea acts as water. Over water at least <see cref="DeepWaterMetres"/> deep a craft is not held up
    /// by a plane at sea level: its parts displace water (<see cref="WaterBuoyancy"/>), it splashes down through the same
    /// impact cascade a ground landing runs, and it floats where weight and buoyancy balance. Returns true when this
    /// step was handled here (the caller skips the ground paths); never lands the craft. Rails and warp holds keep the
    /// old sea-level rest.
    /// </summary>
    private bool TryApplyWater(PhysicsState phys, BodyRecord body, double? previousUniversalTime)
    {
        if (_holdingOnRails || ElevationSampler is null || body.EquatorialRadius is not double R || R <= 0
            || previousUniversalTime is not double ut0 || _preStep is not { } pre
            || System.Math.Abs(pre.Phys.UniversalTime - ut0) > 1e-9 || pre.Phys.DominantBodyId != phys.DominantBodyId
            || World.Vessels.Count <= PrimaryVesselIndex)
        {
            return false;
        }

        var dt = phys.UniversalTime - ut0;
        if (dt <= 0)
            return false;

        var (lat, lon) = ElevationLatLon(phys, body);
        if (!ElevationSampler.FloorsContactAtDatum(body.Id) || SurfaceQuery.DrawnGroundRadius(body, ElevationSampler, lat, lon) > R - DeepWaterMetres)
        {
            _inWater = false;
            _waterSubmergedVolume = 0;
            _waterBuoyancyNewtons = 0;
            return false;
        }

        // Anything standing on a raised surface over the sea (a pier, a roof, the pad) is not in the water.
        if (_restingSurfaceRadiusMetres > 0 || IsOnPadDeck(phys))
            return false;

        var assemblyParts = World.Vessels[PrimaryVesselIndex].AssemblyParts;
        if (assemblyParts is null || assemblyParts.Count == 0 || _partExtentsByPartName is null)
            return false;

        var up = phys.Position.Normalized;
        var attitude = EffectiveAttitude;
        var clearance = VesselCollisionShape.BoxClearanceBelowCentre(assemblyParts, _partExtentsByPartName, attitude, up, _launchClampPartNames);
        if (clearance is not double reachBelow)
            return false;

        var comHeight = phys.Position.Magnitude - R;
        var contactHeight = comHeight - reachBelow;
        if (!_inWater && contactHeight > 0)
            return true; // above the water: free flight, nothing to hold it

        if (!_inWater)
        {
            // The lowest point reached the water this step: the same cascade a ground touchdown runs, at the speed it arrived with.
            _inWater = true;
            if (HasPartDataForImpact())
            {
                var preVelocity = pre.Phys.Velocity - BodyFixedFrame.SurfaceVelocity(pre.Phys.Position, body.RotationPeriod);
                var impact = ResolveImpactCascade(GetVesselCollisionSpheres(), preVelocity, AngularVelocity, up, ImpactFrame.Inertial);
                _lastImpact = (UniversalTime, impact.MaxClosingSpeed, Array.Empty<ImpactDestroyedEntry>(),
                    FormatImpactMessage(Array.Empty<ImpactDestroyedEntry>()));
                if (ApplyImpactResult(impact, phys, body, previousUniversalTime, R, R + reachBelow))
                {
                    if (IsCrashed)
                        return true;
                    IsLanded = false;
                    return true; // parts were lost: the survivor is measured again next step
                }
            }
        }

        if (contactHeight > 0.5 && _waterSubmergedVolume <= 0)
        {
            _inWater = false;
            return true;
        }

        IsLanded = false;
        ClearPadDeckLatch("in water");
        _groundClearanceMetres = null;
        ApplyWaterLoad(phys, body, assemblyParts, up, comHeight, dt, R, reachBelow, previousUniversalTime);
        return true;
    }

    private void ApplyWaterLoad(
        PhysicsState phys, BodyRecord body, IReadOnlyList<CraftAssemblyPart> assemblyParts, Vec3 up, double comHeight,
        double dt, double radiusR, double reachBelow, double? previousUniversalTime)
    {
        if (!ReferenceEquals(_waterBoxesFrom, assemblyParts) || _waterBodyBoxes is null)
        {
            var list = VesselCollisionShape.PartBoxes(assemblyParts, _partExtentsByPartName, Quat.Identity);
            _waterBodyBoxes = new OrientedBox[list.Count];
            for (var i = 0; i < list.Count; i++)
                _waterBodyBoxes[i] = list[i].Box;
            _waterWorldBoxes = new OrientedBox[list.Count];
            _waterBoxesFrom = assemblyParts;
        }

        var bodyBoxes = _waterBodyBoxes;
        var worldBoxes = _waterWorldBoxes!;
        var centreOfMass = CraftAssembly.ComputeCom(assemblyParts);
        var inertia = MomentOfInertia.Compute(assemblyParts, centreOfMass, _partExtentsByPartName);
        if (inertia <= 0)
            inertia = 1.0;
        var mass = phys.Mass > 0 ? phys.Mass : 1.0;
        var gravity = body.Mu / (radiusR * radiusR);
        var att = _attitude ?? _flight?.Attitude ?? new AttitudeState(EffectiveAttitude, Vec3.Zero);
        var q = att.Orientation;
        var omegaBody = att.AngularVelocity;

        var relative = phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        var n = System.Math.Max(1, (int)System.Math.Ceiling(dt / WaterSubstepSeconds - 1e-9));
        var h = dt / n;
        Vec3 dv = Vec3.Zero, dx = Vec3.Zero;
        double volume = 0, buoyancy = 0;
        for (var s = 0; s < n; s++)
        {
            for (var i = 0; i < bodyBoxes.Length; i++)
            {
                var b = bodyBoxes[i];
                worldBoxes[i] = new OrientedBox(q.Rotate(b.Centre), q.Rotate(b.AxisX), q.Rotate(b.AxisY), q.Rotate(b.AxisZ), b.HalfExtents);
            }

            var load = WaterBuoyancy.Compute(worldBoxes, up, comHeight + Vec3.Dot(dx, up), relative + dv, q.Rotate(omegaBody), gravity, mass, h);
            volume = load.SubmergedVolume;
            buoyancy = load.BuoyancyNewtons;
            dv += load.Force / mass * h;
            dx += dv * h;
            omegaBody += q.Inverse.Rotate(load.Torque) / inertia * h;
        }

        _waterSubmergedVolume = volume;
        _waterBuoyancyNewtons = buoyancy;

        var resolved = phys with { Position = phys.Position + dx, Velocity = phys.Velocity + dv };
        var spun = new AttitudeState(q, omegaBody);
        if (_attitude is not null || _flight?.Attitude is not null)
            WriteContactResult(resolved, spun);
        else
        {
            var name = _flight?.Name ?? World.Vessels[PrimaryVesselIndex].Vessel.Name;
            _flight = FlightSession.FromPhysics(resolved, _flight?.Policy, name);
        }

        // The seabed is a floor under a craft that has sunk to it.
        if (ElevationSampler is { } sampler)
        {
            var (lat, lon) = ElevationLatLon(resolved, body);
            var floor = SurfaceQuery.DrawnGroundRadius(body, sampler, lat, lon) + reachBelow;
            if (resolved.Position.Magnitude < floor)
                PinToRadius(resolved, body, floor, previousUniversalTime);
        }
    }
}
