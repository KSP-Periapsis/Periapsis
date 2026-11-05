// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 1492: the controlled person stands and walks on the parts of nearby craft (a roof, a tank top, a wing), and is carried by one that moves.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>How much further than the craft's own reach a person is looked for as a stand-on candidate, m (the ray starts 2 m above them).</summary>
    private const double EvaPartGroundBroadPhaseMarginMetres = 3.0;

    /// <summary>The part boxes of a part list in the craft's own frame (no attitude), per list: a list is replaced, never edited, when the craft changes.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, IReadOnlyList<PartBox>> _standBoxCache = new();

    /// <summary>Reused between steps: the platforms of the person's last ground query (the probe reads it during the step only).</summary>
    private readonly List<StandPlatform> _standPlatforms = new();

    /// <summary>
    /// Plan 1492: <paramref name="inner"/> with the part boxes of the craft near the person added, or null when no craft is within reach of them (nothing to add, and the person's
    /// step costs only this scan of the vessel list). A craft held on the ground stands still in the body-fixed frame; an unpacked one (rolling, drifting) carries its velocity there.
    /// </summary>
    private PartSurfaceProbe? EvaPartProbe(IGroundProbe inner, BodyRecord body, Vec3 posBf, double theta)
    {
        _standPlatforms.Clear();
        var undo = Quat.FromAxisAngle(Vec3.UnitZ, -theta);
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (i == PrimaryVesselIndex)
                continue;
            var entry = World.Vessels[i];
            if (entry.Kind is VesselKind.Eva or VesselKind.Flag or VesselKind.GroundFixture or VesselKind.SpaceObject
                || entry.AssemblyParts is not { Count: > 0 } parts || entry.Vessel.DominantBodyId != body.Id)
                continue;
            Vec3 position, velocity;
            Quat attitude;
            if (entry.LandedBodyFixed is { } fixedPoint)
            {
                position = fixedPoint;
                velocity = Vec3.Zero;
                attitude = _heldAttitudeBodyFixed.TryGetValue(i, out var stored) ? stored : (undo * (entry.Attitude ?? Quat.Identity)).Normalized;
            }
            else if (_rolling.Contains(i) && _unpacked.TryGetValue(i, out var phys)) // a craft rolling on the ground; one falling or drifting is no floor (the person's chute would be cut)
            {
                position = BodyFixedFrame.FromInertial(phys.Position, theta);
                velocity = BodyFixedFrame.FromInertial(phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta);
                attitude = (undo * (entry.Attitude ?? Quat.Identity)).Normalized;
            }
            else
                continue;
            var reach = CollisionReach(parts) + EvaPartGroundBroadPhaseMarginMetres;
            if ((position - posBf).SqrMagnitude >= reach * reach)
                continue;
            var boxes = _standBoxCache.GetValue(parts, p => CollisionBoxesOf(p, Quat.Identity));
            if (boxes.Count == 0)
                continue;
            _standPlatforms.Add(new StandPlatform(i, boxes, position, attitude, velocity));
        }
        return _standPlatforms.Count == 0 ? null : new PartSurfaceProbe(inner, _standPlatforms, posBf, EvaMotion.RadiusMetres);
    }
}
