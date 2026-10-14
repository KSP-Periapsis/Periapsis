// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The navball's manoeuvre marker is the node's burn direction — fixed in inertial space — not the
/// node's Δv re-expressed in the vessel's current prograde/normal/radial frame (playtest 2026-09-29:
/// the marker swept across the ball during the coast to a circularisation node).
/// </summary>
public class ManoeuvreMarkerFixedTests
{
    private static double AngleDegrees(Vec3 a, Vec3 b) =>
        System.Math.Acos(System.Math.Clamp(Vec3.Dot(a.Normalized, b.Normalized), -1.0, 1.0)) * 180.0 / System.Math.PI;

    [Fact]
    public void Marker_stays_fixed_while_the_vessel_coasts_toward_the_node()
    {
        var session = TestCraftHelper.CreateSession();
        Assert.True(session.TryAddManoeuvreNode(100, 0, 0, out var reason), reason);

        var before = session.BuildFlightHudSnapshot()!.Value;
        var markerBefore = before.NavReference.ManoeuvreDirection!.Value;
        var progradeBefore = before.NavReference.Prograde;

        // Node is a quarter orbit ahead, so a pure-prograde burn there points ~90° from the
        // current prograde. The old code put it exactly on the current prograde.
        Assert.InRange(AngleDegrees(markerBefore, progradeBefore), 60, 120);

        // Coast most of the way to the node (a quarter orbit is ~600 s here).
        for (int i = 0; i < 450; i++)
            session.Step(1.0);

        var after = session.BuildFlightHudSnapshot()!.Value;
        var markerAfter = after.NavReference.ManoeuvreDirection!.Value;

        Assert.True(AngleDegrees(progradeBefore, after.NavReference.Prograde) > 5,
            "the coast must turn the vessel's prograde, or this test proves nothing");
        Assert.True(AngleDegrees(markerBefore, markerAfter) < 0.01,
            $"marker moved {AngleDegrees(markerBefore, markerAfter):F3}° during the coast");

        // Past the node's epoch (~600 s): no fallback to the current basis — the marker stays on its
        // spot until the node is deleted.
        for (int i = 0; i < 450; i++)
            session.Step(1.0);
        var pastNode = session.BuildFlightHudSnapshot()!.Value;
        var markerPast = pastNode.NavReference.ManoeuvreDirection!.Value;
        Assert.True(AngleDegrees(progradeBefore, pastNode.NavReference.Prograde) > 120,
            "the vessel must be well past the node for this to test the past-node case");
        Assert.True(AngleDegrees(markerBefore, markerPast) < 0.01,
            $"marker moved {AngleDegrees(markerBefore, markerPast):F3}° after the node's epoch passed");
    }
}
