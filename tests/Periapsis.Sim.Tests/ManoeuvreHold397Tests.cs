// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Math;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

[Trait("Tier", "Install")]
public class ManoeuvreHold397Tests
{
    private readonly ITestOutputHelper _out;
    public ManoeuvreHold397Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void ManoeuvreHold_CentresTheNodeMarker()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", "VAB", "Kerbal X.craft"), Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), AltitudeMetres = 100_000,
        });
        var s = result.Session;
        Assert.True(s.TryAddManoeuvreNode(300, 0, 0, out var reason), reason);
        s.StabilityAssistEnabled = true;
        s.StabilityHoldMode = Periapsis.Sim.Physics.StabilityHoldMode.Manoeuvre;
        var m = typeof(DemoFreePlaySession).GetMethod("NodeBurnDirection", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        double worst = 0;
        for (var i = 0; i < 60 * 50; i++)
        {
            s.Step(0.02, warpRate: 1.0);
            if (i % 250 == 249)
            {
                var dir = (Vec3?)m.Invoke(s, new object[] { 0 });
                var nose = s.ControlAttitude.Rotate(Vec3.UnitZ);
                var angle = dir is { } d ? System.Math.Acos(System.Math.Clamp(Vec3.Dot(d.Normalized, nose.Normalized), -1, 1)) * 180 / System.Math.PI : double.NaN;
                _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "ANG t={0:F0} angle={1:F2} dir={2}", i * 0.02, angle, dir));
                worst = angle;
            }
        }
        Assert.True(worst < 2.0, "angle " + worst);
    }
}
