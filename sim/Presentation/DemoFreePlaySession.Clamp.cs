// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 078 Block B: launch clamps hold the craft on the ground.
/// <para>
/// While a clamp is attached and the craft is standing, position and attitude are pinned at any throttle,
/// nothing is drawn from the craft's tanks or EC pool, and the clamps' mass does not count. Generation still
/// runs. A released clamp becomes a <see cref="VesselKind.GroundFixture"/>: it stays where it stood until the
/// active vessel is far away, and it is never stepped, collided with or saved.
/// </para>
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Distance (m) from the active vessel beyond which a released clamp fixture is removed (plan 078,
    /// decision 1). Our choice: out of view at normal zoom. Public and tunable.
    /// </summary>
    public const double ClampFixtureRemoveDistanceMetres = 2500.0;

    /// <summary>Body-fixed attitude the held craft is pinned to. Set when the hold begins; null when not held.</summary>
    private Quat? _clampHeldAttitudeBodyFixed;

    /// <summary>True while any launch clamp is still a part of the primary vessel.</summary>
    public bool IsClampAttached
    {
        get
        {
            if (_launchClampPartNames is null || World.Vessels.Count <= PrimaryVesselIndex)
                return false;
            var parts = World.Vessels[PrimaryVesselIndex].AssemblyParts;
            if (parts is null)
                return false;
            foreach (var part in parts)
            {
                if (part.PartName is not null && _launchClampPartNames.Contains(part.PartName))
                    return true;
            }
            return false;
        }
    }

    /// <summary>
    /// True while the craft is held: a clamp is attached and the craft is standing. Only this state pins the
    /// craft and stops resource draw. A clamped craft that is somehow airborne keeps flying, so it can never be
    /// left with no fuel and no way to move.
    /// </summary>
    public bool IsClampHeld => IsLanded && !IsCrashed && IsClampAttached;

    /// <summary>
    /// Plan 078: the held orientation is taken at the head of the step, before anything integrates. Taken
    /// later, the first held step would bake its own torque into the reference and keep it.
    /// </summary>
    private void CaptureClampHeldAttitude()
    {
        // Reset here too, not only in ApplySurfaceHold: a release can leave a powered step with no surface hold.
        if (!IsClampHeld)
        {
            _clampHeldAttitudeBodyFixed = null;
            return;
        }
        if (_clampHeldAttitudeBodyFixed is not null || !TryPrimaryPhys(out var phys, out var body))
            return;
        var current = _attitude?.Orientation ?? _controls.Attitude;
        var thetaNow = body.RotationAngleAt(phys.UniversalTime);
        _clampHeldAttitudeBodyFixed = (Quat.FromAxisAngle(Vec3.UnitZ, -thetaNow) * current).Normalized;
    }

    /// <summary>
    /// Pin a held craft's position and attitude (plan 078, decision 2). The position is pinned exactly as the
    /// landed branch pins it. The attitude is held at the orientation it had when the hold began, carried
    /// body-fixed so it co-rotates with the ground, with its rates zeroed. Thrust and torque are still
    /// integrated during the step, and are thrown away here.
    /// </summary>
    private void HoldClampedPose(PhysicsState phys, BodyRecord body, double contact, bool onPadDeck, double? previousUniversalTime)
    {
        if (onPadDeck)
            PinToPad(phys, body, previousUniversalTime);
        else
            PinToRadius(phys, body, contact, previousUniversalTime);

        var thetaNow = body.RotationAngleAt(phys.UniversalTime);
        var current = _attitude?.Orientation ?? _controls.Attitude;
        _clampHeldAttitudeBodyFixed ??= (Quat.FromAxisAngle(Vec3.UnitZ, -thetaNow) * current).Normalized;
        var orientation = (Quat.FromAxisAngle(Vec3.UnitZ, thetaNow) * _clampHeldAttitudeBodyFixed.Value).Normalized;
        _controls = _controls with { Attitude = orientation };
        if (_attitude is not null)
        {
            _attitude = new AttitudeState(orientation, Vec3.Zero);
            _flight = _flight?.WithAttitude(_attitude);
            // The hold is inertial and the pinned craft co-rotates with the ground: the hold at release is the
            // craft's own attitude, not the one it had when it was last seated.
            _holdAttitude = orientation;
        }
    }

    /// <summary>
    /// Plan 078, decision 1: a piece a split just made from launch clamps alone is a ground fixture, frozen
    /// where it stands. Called with the index of the first piece the split added.
    /// </summary>
    private void MarkClampFixtures(int firstNewIndex)
    {
        if (_launchClampPartNames is null)
            return;
        for (var i = System.Math.Max(firstNewIndex, PrimaryVesselIndex + 1); i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            if (entry.Kind != VesselKind.Craft || entry.AssemblyParts is not { Count: > 0 } parts)
                continue;
            if (!parts.All(p => p.PartName is not null && _launchClampPartNames.Contains(p.PartName)))
                continue;

            var body = FindBody(World, entry.Vessel.DominantBodyId);
            var theta = body.RotationAngleAt(entry.Vessel.UniversalTime);
            var position = entry.Vessel.RelativeState(body.Mu).Position;
            World.SetKind(i, VesselKind.GroundFixture);
            World.SetLandedBodyFixed(i, BodyFixedFrame.FromInertial(position, theta));
        }
    }

    /// <summary>
    /// Plan 078, decision 1: drop each fixture the active vessel has got farther than
    /// <see cref="ClampFixtureRemoveDistanceMetres"/> from. Runs at the head of every step, so it works on
    /// rails and under warp too.
    /// </summary>
    private void RemoveDistantClampFixtures()
    {
        if (!TryGetPrimaryRelativeState(out var rel, out var body))
            return;
        for (var i = World.Vessels.Count - 1; i > PrimaryVesselIndex; i--)
        {
            if (World.Vessels[i].Kind != VesselKind.GroundFixture)
                continue;
            var vessel = World.Vessels[i].Vessel;
            var far = vessel.DominantBodyId != body.Id
                || (vessel.RelativeState(body.Mu).Position - rel.Position).Magnitude > ClampFixtureRemoveDistanceMetres;
            if (far)
                RemoveVesselAt(i);
        }
    }

    /// <summary>
    /// Plan 078, decision 1: drop every released clamp fixture. Called on a vessel switch. Scene end, recover
    /// and revert need no call of their own: each one rebuilds the world through <see cref="TrySpawnCraftOnSurface"/>,
    /// which clears every vessel first.
    /// </summary>
    private void RemoveAllClampFixtures()
    {
        for (var i = World.Vessels.Count - 1; i > PrimaryVesselIndex; i--)
        {
            if (World.Vessels[i].Kind == VesselKind.GroundFixture)
                RemoveVesselAt(i);
        }
    }

    /// <summary>
    /// True when some non-primary vessel can be targeted. A released clamp fixture cannot be targeted, so it
    /// does not count.
    /// </summary>
    private bool HasTargetableVessel()
    {
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (i != PrimaryVesselIndex && World.Vessels[i].Kind != VesselKind.GroundFixture)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Plan 078, decision 3: a pad spawn's dry mass leaves out its launch clamps. The split recomputes each
    /// piece's dry mass from its own parts, so at release the clamps' mass goes back to the fixture and the
    /// craft gets none of it. The parts stay in the part tree.
    /// </summary>
    private static ResourceInventory WithoutLaunchClampMass(
        ResourceInventory inventory,
        IReadOnlyList<CraftAssemblyPart> parts,
        PartCatalogue catalogue)
    {
        var clampNames = LaunchClampData.BuildByPartName(catalogue.Parts);
        var clampMass = 0.0;
        foreach (var part in parts)
        {
            if (part.PartName is not null && clampNames.ContainsKey(part.PartName) && part.MassKg is double m && m > 0)
                clampMass += m;
        }
        var dry = inventory.DryMassKg - clampMass;
        if (clampMass <= 0 || dry <= 0)
            return inventory;
        return new ResourceInventory(dry, inventory.Tanks, inventory.CurrentStage);
    }
}
