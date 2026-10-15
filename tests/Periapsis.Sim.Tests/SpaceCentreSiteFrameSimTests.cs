// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using GVec = Periapsis.Data.Geometry.Vec3d;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 262: the data-layer site frame against the positions the sim itself uses. The pad anchor is the sim's pad position, and
/// the runway ends the frame gives (from the install's marker offsets, written out here) land where the sim's own measured
/// threshold and far end are.
/// </summary>
public class SpaceCentreSiteFrameSimTests
{
    private static readonly (double X, double Y, double Z) PadMarkerLocal = (447.36, 29.70, 0.0);
    private static readonly (double X, double Y, double Z) End09Local = (-1303.03, 24.94, 496.88);
    private static readonly (double X, double Y, double Z) End27Local = (1124.73, 24.86, 496.70);

    private static BodyRecord HomeBody()
    {
        var session = DemoFreePlaySession.Create(bodyId: 2, bodiesConfigText: TestCraftHelper.TestBodiesText, spawnOnPad: true);
        return session.World.Bodies.First(b => b.Id == session.PadBodyId);
    }

    private static GVec ToGeometry(Vec3 v) => new(v.X, v.Y, v.Z);

    private static SpaceCentreSiteFrame FrameAtSimPad(BodyRecord body) =>
        SpaceCentreSiteFrame.Create(ToGeometry(DemoFreePlaySession.ResolvePadBodyFixedPosition(body)), PadMarkerLocal);

    [Fact]
    public void TheAnchor_IsThePadPositionTheSimUses()
    {
        var body = HomeBody();
        var pad = DemoFreePlaySession.ResolvePadBodyFixedPosition(body);
        var frame = FrameAtSimPad(body);

        var d = frame.AnchorBodyFixed - ToGeometry(pad);
        Assert.True(d.Length < 1e-9, $"anchor differs from the sim pad by {d.Length} m");
        var marker = frame.LocalToBodyFixed(PadMarkerLocal) - ToGeometry(pad);
        Assert.True(marker.Length < 1e-9);

        // Up is the pad's radial direction, as the sim's own up at the pad is.
        var up = pad.Normalized;
        Assert.True((frame.Up - new GVec(up.X, up.Y, up.Z)).Length < 1e-12);
    }

    [Fact]
    public void TheRunwayEnds_LandWhereTheSimsMeasuredThresholdAndFarEndAre()
    {
        var body = HomeBody();
        var frame = FrameAtSimPad(body);
        var threshold = ToGeometry(DemoFreePlaySession.ResolveRunwayBodyFixedPosition(body));
        var nose = DemoFreePlaySession.ResolveRunwayNoseBodyFixed(DemoFreePlaySession.ResolveRunwayBodyFixedPosition(body));

        // Compare on the site plane (east, north): the vertical differs by the plane/sphere curvature (about 2.5 m at 1.8 km).
        var thresholdLocal = frame.BodyFixedToLocal(threshold);
        Assert.True(System.Math.Abs(thresholdLocal.X - End09Local.X) < 3.0, $"threshold east {thresholdLocal.X:F2} vs frame {End09Local.X:F2}");
        Assert.True(System.Math.Abs(thresholdLocal.Z - End09Local.Z) < 3.0, $"threshold north {thresholdLocal.Z:F2} vs frame {End09Local.Z:F2}");

        // The runway axis the sim aims the craft along heads east, as the frame's End09 to End27 does.
        var frameHeading = frame.HeadingDegrees(frame.LocalToBodyFixed(End27Local) - frame.LocalToBodyFixed(End09Local));
        var simHeading = frame.HeadingDegrees(new GVec(nose.X, nose.Y, nose.Z));
        Assert.InRange(frameHeading, 90.0 - 0.5, 90.0 + 0.5);
        Assert.InRange(simHeading, 90.0 - 0.5, 90.0 + 0.5);
        Assert.True(System.Math.Abs(frameHeading - simHeading) < 0.5, $"frame {frameHeading:F3} vs sim {simHeading:F3} deg");
    }
}
