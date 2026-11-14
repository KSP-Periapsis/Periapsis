// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using SimVec3 = Periapsis.Sim.Math.Vec3;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 333: the head's side of <see cref="Periapsis.Sim.Presentation.CameraClearance"/>. It answers the rule's two questions in the home
/// body's frame: the height of a point above the terrain (the shared elevation sampler, the surface the terrain mesh draws; plan 709: the sea is not a floor, the camera may go under water) and the first building along a ray (the space centre's collision world). Godot world points go to the body's
/// spin node and from there to the sim's body-fixed axes, <c>(x, y, z)</c> to <c>(x, -z, y)</c>.
/// </summary>
public sealed class CameraCollision
{
    private readonly Func<Node3D?> _bodyNode;
    private readonly Func<BodyRecord?> _body;
    private readonly Func<BodyElevationSampler?> _sampler;
    private readonly Func<SpaceCentreNodes?> _site;

    /// <summary>What the last <see cref="Constrain"/> did, for the harness: how far the camera was moved (m).</summary>
    public double LastMovedMetres { get; private set; }

    private readonly Func<bool> _inHub;

    public CameraCollision(Func<Node3D?> bodyNode, Func<BodyRecord?> body, Func<BodyElevationSampler?> sampler, Func<SpaceCentreNodes?> site, Func<bool>? inHub = null)
    {
        _inHub = inHub ?? (() => false);
        _bodyNode = bodyNode;
        _body = body;
        _sampler = sampler;
        _site = site;
    }

    /// <summary>Height (m) of a Godot world point above the terrain under it (the sea counts as ground); null when the rule has no body to measure against.</summary>
    public double? HeightAboveGround(Vector3 world)
    {
        if (_bodyNode() is not { } node || _body() is not { } body || _sampler() is not { } sampler || body.EquatorialRadius is not > 0)
            return null;
        var local = node.ToLocal(world);
        var (lat, lon, radius) = BodyFixedFrame.ToElevationSpherical(new SimVec3(local.X, -local.Z, local.Y));
        return radius - SurfaceQuery.DrawnGroundRadius(body, sampler, lat, lon);
    }

    /// <summary>Plan 709: height (m) of a Godot world point above the sea level of the home body (negative under water); null with no body to measure against.</summary>
    public double? HeightAboveSea(Vector3 world)
    {
        if (_bodyNode() is not { } node || _body() is not { } body || body.EquatorialRadius is not > 0)
            return null;
        var local = node.ToLocal(world);
        return new SimVec3(local.X, -local.Z, local.Y).Magnitude - body.EquatorialRadius.Value;
    }

    /// <summary>The camera position the rule allows for an orbit that wants <paramref name="desired"/> around <paramref name="target"/> (Godot world).</summary>
    public Vector3 Constrain(Vector3 target, Vector3 desired)
    {
        LastMovedMetres = 0;
        if (_bodyNode() is not { } node || _body() is not { } body || _sampler() is not { } sampler || body.EquatorialRadius is not > 0)
            return desired;

        SimVec3 ToSim(Vector3 world)
        {
            var local = node.ToLocal(world);
            return new SimVec3(local.X, -local.Z, local.Y);
        }

        double HeightAboveGround(SimVec3 p)
        {
            var (lat, lon, radius) = BodyFixedFrame.ToElevationSpherical(p);
            // Plan 709: the drawn ground, not the contact surface: the sea is no floor for the camera (it may go under water, as in the original).
            return radius - SurfaceQuery.DrawnGroundRadius(body, sampler, lat, lon);
        }

        var targetSim = ToSim(target);
        var desiredSim = ToSim(desired);
        var site = _site();
        Func<SimVec3, SimVec3, double, double?>? obstacle = null;
        if (site is { Done: true })
        {
            obstacle = (origin, direction, maxDistance) =>
                site.CollisionWorld.TryRaycast(origin, direction, maxDistance, out var hit) ? hit.Distance : null;
        }

        var up = targetSim.Magnitude > 1e-6 ? targetSim.Normalized : new SimVec3(0, 0, 1);
        if (_inHub())
        {
            // Plan 1671: in the space centre only the camera body collides; a building between it and its target does not pull it in.
            Func<SimVec3, SimVec3, double, (double, SimVec3)?>? hitter = null;
            if (site is { Done: true })
            {
                hitter = (origin, direction, maxDistance) =>
                    site.CollisionWorld.TryRaycast(origin, direction, maxDistance, out var hit) ? (hit.Distance, hit.Normal) : null;
            }
            var previous = _previousHubSim ?? desiredSim;
            var placed = Periapsis.Sim.Presentation.CameraClearance.ConstrainBody(previous, desiredSim, up, HeightAboveGround, hitter);
            _previousHubSim = placed;
            return ToWorld(placed);
        }
        _previousHubSim = null;
        // The point on the line of sight a short way off the target: a target resting on the ground or a roof starts its cast inside
        // the thing it stands on, which would read as blocked at once.
        var allowed = Periapsis.Sim.Presentation.CameraClearance.Constrain(targetSim, desiredSim, up, HeightAboveGround, obstacle);
        return ToWorld(allowed);

        Vector3 ToWorld(SimVec3 allowedSim)
        {
            var moved = allowedSim - desiredSim;
            if (moved.SqrMagnitude < 1e-12)
                return desired;
            LastMovedMetres = moved.Magnitude;
            var delta = new Vector3((float)moved.X, (float)moved.Z, (float)-moved.Y);
            return desired + node.GlobalBasis * delta;
        }
    }

    /// <summary>Plan 1671, for the harness: true when a space centre building stands between <paramref name="target"/> and <paramref name="camera"/> (Godot world).</summary>
    public bool LineOfSightBlocked(Vector3 target, Vector3 camera)
    {
        if (_bodyNode() is not { } node || _site() is not { Done: true } site)
            return false;
        var a = node.ToLocal(target);
        var b = node.ToLocal(camera);
        var from = new SimVec3(a.X, -a.Z, a.Y);
        var to = new SimVec3(b.X, -b.Z, b.Y);
        var d = to - from;
        var length = d.Magnitude;
        return length > 1e-6 && site.CollisionWorld.TryRaycast(from, d / length, length, out _);
    }

    /// <summary>Plan 1671: where the hub camera was last placed (body-fixed sim frame), the start of its next sweep; null outside the hub.</summary>
    private SimVec3? _previousHubSim;
}
