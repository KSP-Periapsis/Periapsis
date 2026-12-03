// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Units;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 1942: an item that left a craft (a part an inventory let go of, not a part of the craft's own assembly) as a free-floating one-part vessel. Its
    /// part is <paramref name="partName"/> with its own mass from the catalogue; its state is <paramref name="sourcePartId"/>'s point moved by
    /// <paramref name="offsetAssemblyMetres"/> (the source's assembly frame), with the source's velocity. Near the craft it unpacks like debris and falls to
    /// rest. Plan 1943: its turn is <paramref name="rotationInSourcePart"/> (the item's rotation in the source part's frame; null: the source's attitude), and it
    /// never starts below the ground under it plus its own clearance (the rest radius a debris piece comes to), so it falls and does not start inside the ground.
    /// Returns the new vessel's part instance id, or null when the part is unknown or the source is not a part of vessel <paramref name="sourceVesselIndex"/>.
    /// </summary>
    public string? SpawnDroppedPart(string vesselName, string partName, int sourceVesselIndex, string sourcePartId, Vec3 offsetAssemblyMetres,
        Quat? rotationInSourcePart = null)
    {
        if (PartDefinitionByName(partName) is not { } def)
            return null;
        var massKg = MassUnits.PartMassKg(def) ?? 1.0;
        var partId = partName + "_dropped_" + Periapsis.Sim.World.World.NewPid()[..12];
        var item = new CraftAssemblyPart(partId, partName, new Pose(Vec3.Zero, Quat.Identity), massKg);
        // Plan 1943: a live primary's state is its physics state (the World's rails record of a landed craft is not its state: a pad drop read 2,400 m/s from it),
        // so the item starts from the craft as it is.
        var sourceState = sourceVesselIndex == PrimaryVesselIndex && PrimaryPhysics is { } live ? live.RelativeState : (StateVector?)null;
        var bodyId = sourceVesselIndex >= 0 && sourceVesselIndex < World.Vessels.Count ? World.Vessels[sourceVesselIndex].Vessel.DominantBodyId : -1;
        var index = World.AddDroppedPart(sourceVesselIndex, sourcePartId, offsetAssemblyMetres, vesselName, partName, partId, massKg, VesselTypes.Probe,
            rotationInSourcePart, (position, attitude) => DroppedRestRadius(bodyId, position, attitude, item), sourceState,
            // The offset a mod gives is in the frame the stand-in shows the controlled vessel in (its effective attitude), which the World's record of it lags once a person has turned.
            sourceVesselIndex == PrimaryVesselIndex ? EffectiveAttitude : (Quat?)null);
        if (index < 0 || World.LastDroppedItemState is not { } state)
            return null;
        // The bubble holds the item from this state while it is near (its rails orbit may not be storable, see World.AddDroppedPart).
        _unpacked[index] = new PhysicsState(bodyId, state.Position, state.Velocity, World.UniversalTime, massKg);
        return partId;
    }

    /// <summary>
    /// Plan 1943: the smallest radius an item at inertial <paramref name="position"/> may have: the ground under it (the sea-level sphere where the body floors
    /// at its datum) plus the item's own clearance below its centre, the same rest a debris piece comes to. 0 for an unknown body.
    /// </summary>
    private double DroppedRestRadius(int bodyId, Vec3 position, Quat attitude, CraftAssemblyPart item)
        => DroppedRestRadius(bodyId, position, attitude, new[] { item });

    /// <summary>The same rest for a vessel of several parts a mod put down (a base with a part joined to it): the clearance of all its parts.</summary>
    private double DroppedRestRadius(int bodyId, Vec3 position, Quat attitude, IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (position.SqrMagnitude == 0)
            return 0.0;
        var body = FindBody(World, bodyId);
        if (body.EquatorialRadius is not double radius || radius <= 0)
            return 0.0;
        // The surface a debris piece rests on (the pad deck inside its footprint, else the drawn ground), plus the item's own clearance: the bubble's rest.
        var surface = SurfaceRadiusUnder(position, body, World.UniversalTime) ?? radius;
        return surface + PieceClearance(parts, attitude, position.Normalized * surface);
    }

    /// <summary>
    /// Plan 2140 (harness): the drawn ground's height at points around vessel <paramref name="index"/> measured from the ground under it, in metres: for each
    /// distance, the height at that distance due north and due east (the terrain the flat ground plane of the head's ray cast does not show). Null for an
    /// unknown index or body. Reads only.
    /// </summary>
    public IReadOnlyList<(double Metres, double NorthMetres, double EastMetres)>? GroundReliefAround(int index, IReadOnlyList<double> metres)
    {
        if (VesselAboveGround(index) is not { } at || index < 0 || index >= World.Vessels.Count)
            return null;
        var body = FindBody(World, World.Vessels[index].Vessel.DominantBodyId);
        if (body.EquatorialRadius is not double radius || radius <= 0)
            return null;
        var lat = at.LatitudeDegrees * System.Math.PI / 180.0;
        var lon = at.LongitudeDegrees * System.Math.PI / 180.0;
        var here = SurfaceQuery.ContactRadius(body, ElevationSampler, lat, lon);
        var list = new List<(double, double, double)>();
        foreach (var d in metres)
        {
            var north = SurfaceQuery.ContactRadius(body, ElevationSampler, lat + d / radius, lon) - here;
            var east = SurfaceQuery.ContactRadius(body, ElevationSampler, lat, lon + d / (radius * System.Math.Cos(lat))) - here;
            list.Add((d, north, east));
        }
        return list;
    }

    /// <summary>Plan 1943 (harness): the pad deck's height above the drawn ground under it, metres; null when there is no pad position. Reads only.</summary>
    public double? PadDeckAboveGroundMetres()
    {
        if (PadBodyFixedPosition.SqrMagnitude == 0)
            return null;
        var body = FindBody(World, PadBodyId);
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(PadBodyFixedPosition);
        return PadBodyFixedPosition.Magnitude - SurfaceQuery.ContactRadius(body, ElevationSampler, lat, lon);
    }

    /// <summary>
    /// Plan 1943 (harness and tests): where vessel <paramref name="index"/> is now, measured from the drawn ground under it: its height above that ground (metres),
    /// its speed (m/s), its latitude and longitude (degrees), and whether the bubble holds it unpacked (it falls there). Null for an unknown index or body.
    /// Reads only.
    /// </summary>
    public (double AboveGroundMetres, double SpeedMetresPerSecond, double LatitudeDegrees, double LongitudeDegrees, bool Unpacked)? VesselAboveGround(int index)
        => VesselHeight(index, surfaceAware: false);

    /// <summary>
    /// Plan 1951 (harness and tests): the same reading as <see cref="VesselAboveGround"/>, measured from the surface the vessel rests on: the pad deck when
    /// the vessel stands inside the pad footprint (the radar and landing rule, <see cref="SurfaceRadiusUnder"/>), else the drawn ground. Reads only.
    /// </summary>
    public (double AboveSurfaceMetres, double SpeedMetresPerSecond, double LatitudeDegrees, double LongitudeDegrees, bool Unpacked)? VesselAboveSurface(int index)
        => VesselHeight(index, surfaceAware: true);

    private (double AboveMetres, double SpeedMetresPerSecond, double LatitudeDegrees, double LongitudeDegrees, bool Unpacked)? VesselHeight(int index, bool surfaceAware)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[index];
        var body = FindBody(World, entry.Vessel.DominantBodyId);
        if (body.EquatorialRadius is not double radius || radius <= 0)
            return null;
        var ut = World.UniversalTime;
        var unpacked = _unpacked.TryGetValue(index, out var phys);
        Vec3 position;
        Vec3 velocity;
        if (index == PrimaryVesselIndex && PrimaryPhysics is { } live)
        {
            position = live.Position;
            velocity = live.Velocity;
        }
        else if (unpacked)
        {
            position = phys.Position;
            velocity = phys.Velocity;
        }
        else if (entry.LandedBodyFixed is Vec3 landed)
        {
            position = BodyFixedFrame.ToInertial(landed, body.RotationAngleAt(ut));
            velocity = Vec3.Zero;
        }
        else if (World.RelativeStateNow(index) is { } state)
        {
            position = state.Position;
            velocity = state.Velocity;
        }
        else
            return null;
        var fixedPoint = BodyFixedFrame.FromInertial(position, body.RotationAngleAt(ut));
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(fixedPoint);
        double ground;
        if (surfaceAware)
            ground = SurfaceRadiusUnder(position, body, ut) ?? radius;
        else
            ground = ElevationSampler is { } sampler ? SurfaceQuery.DrawnGroundRadius(body, sampler, lat, lon) : radius;
        return (position.Magnitude - ground, velocity.Magnitude, lat * 180.0 / System.Math.PI, lon * 180.0 / System.Math.PI, unpacked);
    }
}
