// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1872: a node's burn vector is what is left to burn. The stock node's delta-v falls as the vessel burns, and a mod's burn cut (MechJeb's node
/// executor: the burn ends under 0.1 m/s left) depends on it. The stand-in kept the planned value, so no burn ended by it.
/// </summary>
[Collection("NativeWorld")]
public sealed class ManeuverNodeRemainingBurnTests
{
    private const double Radius = 600000;
    private const double Mu = 3.5316e12;

    /// <summary>A circular orbit at 80 km, its state at time 0, and a node at time 0 for <paramref name="prograde"/> m/s.</summary>
    private static (Orbit Orbit, ManeuverNode Node) PlannedBurn(double prograde)
    {
        Orbit.PeriapsisInertialToWorld = null;
        Orbit.PeriapsisWorldToInertial = null;
        var body = new GameObject("Body").AddComponent<CelestialBody>();
        body.PeriapsisSetGravity(Radius, Mu);
        const double r = Radius + 80000;
        var orbit = new Orbit();
        orbit.UpdateFromStateVectors(new Vector3d(r, 0, 0), new Vector3d(0, Math.Sqrt(Mu / r), 0), body, 0);
        var node = new ManeuverNode { UT = 0, DeltaV = new Vector3d(0, 0, prograde), patch = orbit };
        return (orbit, node);
    }

    /// <summary>Burns <paramref name="dv"/> m/s along the velocity at time <paramref name="t"/>: the orbit's state moves by it from that time.</summary>
    private static void Burn(Orbit orbit, double dv, double t = 0)
    {
        var pos = orbit.getRelativePositionAtUT(t);
        var vel = orbit.getOrbitalVelocityAtUT(t);
        var body = orbit.referenceBody;
        orbit.UpdateFromStateVectors(pos, vel + vel.normalized * dv, body, t);
    }

    [Fact]
    public void A_node_already_in_the_past_still_falls_only_as_the_burn_is_made()
    {
        // The node is at time 0; the vessel has coasted to 2 s before it burns, so the burn starts after the node's time.
        var (orbit, node) = PlannedBurn(100);
        node.GetBurnVector(orbit);
        var pos = orbit.getRelativePositionAtUT(2);
        orbit.UpdateFromStateVectors(pos, orbit.getOrbitalVelocityAtUT(2), orbit.referenceBody, 2);
        Assert.True(Math.Abs(node.GetBurnVector(orbit).magnitude - 100) < 0.5, $"coasting: {node.GetBurnVector(orbit).magnitude}");

        Burn(orbit, 50, 2);

        Assert.True(Math.Abs(node.GetBurnVector(orbit).magnitude - 50) < 0.5, $"after 50 m/s: {node.GetBurnVector(orbit).magnitude}");
    }

    [Fact]
    public void Before_any_burn_the_remaining_burn_is_the_planned_one()
    {
        var (orbit, node) = PlannedBurn(100);

        Assert.True(Math.Abs(node.GetBurnVector(orbit).magnitude - 100) < 0.01, $"{node.GetBurnVector(orbit).magnitude}");
    }

    [Fact]
    public void The_remaining_burn_falls_by_what_has_been_burnt()
    {
        var (orbit, node) = PlannedBurn(100);
        node.GetBurnVector(orbit); // the first reading takes the planned post-burn velocity

        Burn(orbit, 50);

        Assert.True(Math.Abs(node.GetBurnVector(orbit).magnitude - 50) < 1e-3, $"{node.GetBurnVector(orbit).magnitude}");
    }

    [Fact]
    public void The_remaining_burn_is_under_the_cutoff_when_the_planned_burn_is_done()
    {
        var (orbit, node) = PlannedBurn(100);
        node.GetBurnVector(orbit);

        Burn(orbit, 100);

        Assert.True(node.GetBurnVector(orbit).magnitude < 0.1, $"{node.GetBurnVector(orbit).magnitude}");
    }

    [Fact]
    public void An_overshoot_turns_the_remaining_burn_round()
    {
        var (orbit, node) = PlannedBurn(100);
        var planned = node.GetBurnVector(orbit).normalized;

        Burn(orbit, 120);

        var left = node.GetBurnVector(orbit);
        Assert.True(Math.Abs(left.magnitude - 20) < 1e-3, $"{left.magnitude}");
        Assert.True(Vector3d.Dot(left.normalized, planned) < 0, "the remaining burn points back against the planned direction");
    }

    [Fact]
    public void Changing_the_planned_delta_v_plans_it_again_from_the_orbit_now()
    {
        var (orbit, node) = PlannedBurn(100);
        node.GetBurnVector(orbit);
        Burn(orbit, 30);

        node.DeltaV = new Vector3d(0, 0, 40);

        Assert.True(Math.Abs(node.GetBurnVector(orbit).magnitude - 40) < 1e-3, $"{node.GetBurnVector(orbit).magnitude}");
    }
}
