// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1350: a docking port of another vessel as the target. The target stays a vessel (<see cref="TargetKind.Vessel"/>, <see cref="TargetVesselIndex"/>) and carries the part instance id of one of its
/// docking ports: the relative position every consumer reads (the navball markers, the target-relative velocity, the HUD distance, the Hold Target lead, the flight marker) is the port's, not the
/// vessel's centre of mass, and the port's outward axis is the docking axis. When the port is gone (docked, decoupled, shot off) the target is the vessel again, as in the original.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private string? _targetPartId;
    private IReadOnlyList<CraftAssemblyPart>? _portCacheParts;
    private IReadOnlyList<DockingMagnet.Port>? _portCache;

    /// <summary>The part instance id of the targeted docking port, or null when the target is a whole vessel (or not a vessel). Falls back to null when the port no longer exists.</summary>
    public string? TargetPortPartId
    {
        get
        {
            if (_targetPartId is null)
                return null;
            if (_targetVesselIndex is int i && i >= 0 && i < World.Vessels.Count && i != PrimaryVesselIndex && FindPort(i, _targetPartId) is not null)
                return _targetPartId;
            _targetPartId = null;
            return null;
        }
    }

    private DockingMagnet.Port? FindPort(int vesselIndex, string partInstanceId)
    {
        var parts = World.Vessels[vesselIndex].AssemblyParts;
        if (!ReferenceEquals(parts, _portCacheParts))
        {
            _portCache = DockingMagnet.PortsOn(parts, World.DockNodeOf);
            _portCacheParts = parts;
        }
        if (_portCache is null)
            return null;
        foreach (var port in _portCache)
        {
            if (string.Equals(port.PartInstanceId, partInstanceId, StringComparison.Ordinal))
                return port;
        }
        return null;
    }

    /// <summary>True when part <paramref name="partInstanceId"/> of vessel <paramref name="vesselIndex"/> is a docking port that can be targeted (the vessel is not the controlled one).</summary>
    public bool IsTargetablePort(int vesselIndex, string? partInstanceId) =>
        partInstanceId is not null && vesselIndex > PrimaryVesselIndex && vesselIndex < World.Vessels.Count
        && World.Vessels[vesselIndex].Kind != Periapsis.Sim.World.VesselKind.GroundFixture && FindPort(vesselIndex, partInstanceId) is not null;

    /// <summary>
    /// Makes the docking port <paramref name="partInstanceId"/> of vessel <paramref name="vesselIndex"/> the target. Returns null, or why not (the vessel refusals of <see cref="SetTarget"/>, or
    /// "not a docking port").
    /// </summary>
    public string? SetTargetPort(int vesselIndex, string partInstanceId)
    {
        if (SetTarget(vesselIndex) is { } refusal)
            return refusal;
        if (FindPort(vesselIndex, partInstanceId) is null)
            return "not a docking port";
        _targetPartId = partInstanceId;
        ResetTargetApproachCache();
        return null;
    }

    /// <summary>
    /// The targeted port's position relative to its vessel's centre of mass and its outward axis, both in the world (inertial) axes, or null unless a port is the target.
    /// </summary>
    public (Vec3 Offset, Vec3 Axis)? TargetPortGeometry()
    {
        if (TargetPortPartId is not { } id || _targetVesselIndex is not int i || FindPort(i, id) is not { } port)
            return null;
        var attitude = World.Vessels[i].Attitude ?? EffectiveAttitude;
        return (attitude.Rotate(port.BodyPosition), attitude.Rotate(port.BodyOut).Normalized);
    }

    /// <summary>The offset of the target from its vessel's centre of mass: the port's, or zero with a whole vessel as the target.</summary>
    private Vec3 TargetPortOffset() => TargetPortGeometry()?.Offset ?? Vec3.Zero;

    /// <summary>
    /// How far the controlled vessel's first docking port is from lined up with the targeted port, degrees (0 = the two axes face each other exactly); null without a port target or a port of its own.
    /// </summary>
    public double? TargetPortAlignmentDegrees()
    {
        if (TargetPortGeometry() is not { } target || World.Vessels.Count <= PrimaryVesselIndex)
            return null;
        var own = DockingMagnet.PortsOn(World.Vessels[PrimaryVesselIndex].AssemblyParts, World.DockNodeOf);
        if (own.Count == 0)
            return null;
        var axis = EffectiveAttitude.Rotate(own[0].BodyOut);
        var cosine = System.Math.Clamp(Vec3.Dot(axis, target.Axis * -1.0), -1.0, 1.0);
        return System.Math.Acos(cosine) * 180.0 / System.Math.PI;
    }
}
