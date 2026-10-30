// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 645: braking a rolling buggy moves load to the front axle, so the front springs compress and the rear ones extend.</summary>
[Trait("Tier", "Install")]
public class BrakingLoadTransfer645Tests
{
    private readonly ITestOutputHelper _out;
    public BrakingLoadTransfer645Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Braking_compresses_the_front_suspension_and_unloads_the_rear()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "SPH", "Bug-E Buggy.craft"), Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), AltitudeMetres = 100_000,
        });
        var session = result.Session;
        Assert.True(session.DebugLandOnSurface(result.BodyId, -0.5, -74.7, out var message), message);
        session.UnlimitedPropellant = true;
        for (var i = 0; i < 150; i++)
            session.Step(0.02, warpRate: 1.0);
        var speed = 0.0;
        for (var i = 0; i < 1500 && speed < 10.0; i++)
        {
            session.SetControls(session.CurrentControls with { Throttle = 1.0, PitchRate = 0 });
            session.Step(0.02, warpRate: 1.0);
            session.TryGetPrimaryViewSpeed(out speed, out _);
        }
        // Cruise at about 10 m/s a moment, then record.
        string Line()
        {
            var rd = session.ContactReadouts.Where(c => c.Kind != Periapsis.Data.Parts.WheelKind.Leg).ToArray();
            return string.Join(" ", rd.Select(c => (c.InContact ? c.CompressionMetres.ToString("F3", CultureInfo.InvariantCulture) : "air") + "/" + c.LoadNewtons.ToString("F0", CultureInfo.InvariantCulture) + "N@" + c.AnchorVesselFrame.X.ToString("F2", CultureInfo.InvariantCulture) + "," + c.AnchorVesselFrame.Y.ToString("F2", CultureInfo.InvariantCulture) + "," + c.AnchorVesselFrame.Z.ToString("F2", CultureInfo.InvariantCulture)));
        }
        double[] Comp() => session.ContactReadouts.Where(c => c.Kind != Periapsis.Data.Parts.WheelKind.Leg).Select(c => c.CompressionMetres).ToArray();
        for (var i = 0; i < 50; i++)
        {
            session.SetControls(session.CurrentControls with { Throttle = speed < 10 ? 1.0 : 0.0, PitchRate = 0 });
            session.Step(0.02, warpRate: 1.0);
            session.TryGetPrimaryViewSpeed(out speed, out _);
        }
        var before = Comp();
        _out.WriteLine($"cruise v {speed:F1}: {Line()}");
        // The buggy's wheels sit on both sides of a long axis (vessel-frame Y); the front pair is the one at the lowest Y (the cruise leads with it).
        var wheelsNow = session.ContactReadouts.Where(c => c.Kind != Periapsis.Data.Parts.WheelKind.Leg).ToArray();
        var minY = wheelsNow.Min(c => c.AnchorVesselFrame.Y);
        var maxY = wheelsNow.Max(c => c.AnchorVesselFrame.Y);
        var front = Enumerable.Range(0, wheelsNow.Length).Where(k => wheelsNow[k].AnchorVesselFrame.Y < minY + 0.1).ToArray();
        var rear = Enumerable.Range(0, wheelsNow.Length).Where(k => wheelsNow[k].AnchorVesselFrame.Y > maxY - 0.1).ToArray();
        Assert.NotEmpty(front);
        Assert.NotEmpty(rear);
        var frontBefore = front.Average(k => before[k]);
        var rearBefore = rear.Average(k => before[k]);
        double frontPeak = 0, rearLowest = double.MaxValue;
        for (var i = 0; i < 25; i++)
        {
            session.SetControls(session.CurrentControls with { Throttle = 0.0, Brake = 1.0, PitchRate = 0 });
            session.Step(0.02, warpRate: 1.0);
            var c = Comp();
            frontPeak = System.Math.Max(frontPeak, front.Average(k => c[k]));
            rearLowest = System.Math.Min(rearLowest, rear.Average(k => c[k]));
            if (i % 5 == 0)
                _out.WriteLine($"brake t {i * 0.02:F2}: {Line()}");
        }
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "front compression {0:F3} -> {1:F3} m, rear {2:F3} -> {3:F3} m", frontBefore, frontPeak, rearBefore, rearLowest));
        Assert.True(frontPeak > frontBefore + 0.03, $"front compression {frontBefore:F3} -> {frontPeak:F3}");
        Assert.True(rearLowest < rearBefore - 0.02, $"rear compression {rearBefore:F3} -> {rearLowest:F3}");
    }
}
