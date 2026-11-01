// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 831: navball marker names name the speed frame for prograde and retrograde only.</summary>
public sealed class NavMarkerNameTests
{
    [Theory]
    [InlineData("Prograde", FlightViewMode.Docking, "Prograde (target)")]
    [InlineData("Retrograde", FlightViewMode.Surface, "Retrograde (surface)")]
    [InlineData("Prograde", FlightViewMode.Orbit, "Prograde (orbit)")]
    [InlineData("Target", FlightViewMode.Docking, "Target")]
    [InlineData("Anti-target", FlightViewMode.Orbit, "Anti-target")]
    public void Names(string name, FlightViewMode view, string expected) => Assert.Equal(expected, HudText.NavMarkerName(name, view));
}

/// <summary>Plan 831: hold target points the nose at the target vessel at any distance, and stays on while a target is set.</summary>
[Trait("Tier", "Install")]
public sealed class TargetHoldTests
{
    private const string BodiesText = """
        BODY
        {
            id = 2
            name = Home
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21549.425
        }
        """;

    private readonly ITestOutputHelper _out;

    public TargetHoldTests(ITestOutputHelper output) => _out = output;

    private static Periapsis.Data.Physics.PhysicsConfig? InstallPhysics()
    {
        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory;
        foreach (var candidate in new[] { dataDir, System.IO.Path.GetDirectoryName(dataDir) })
        {
            if (string.IsNullOrEmpty(candidate))
                continue;
            var path = System.IO.Path.Combine(candidate!, "Physics.cfg");
            if (System.IO.File.Exists(path))
                return Periapsis.Data.Physics.PhysicsConfig.ParseFile(path);
        }
        return null;
    }

    private static double AngleDeg(Vec3 a, Vec3 b) =>
        System.Math.Acos(System.Math.Clamp(Vec3.Dot(a.Normalized, b.Normalized), -1.0, 1.0)) * 180.0 / System.Math.PI;

    [InstallTheory]
    [InlineData(200.0)]
    [InlineData(20000.0)]
    public void Hold_target_points_the_nose_at_the_target_at_any_distance(double distance)
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2, bodiesConfigText: BodiesText, physicsConfig: InstallPhysics());
        session.StabilityAssistEnabled = true;
        session.SasRuleEnforced = false;
        session.SetControls(new FlightControls(Throttle: 0, Attitude: session.EffectiveAttitude));
        if (!session.AttitudeDynamicsAvailableForTests)
            return;
        Assert.True(session.TryGetPrimaryRelativeState(out var self, out var body));
        var elements = TwoBody.ElementsFromState(body.Mu, new StateVector(self.Position + new Vec3(0.6, 0.5, -0.62).Normalized * distance, self.Velocity), session.UniversalTime, body.Id);
        session.World.AddVessel(new WorldVessel(new RailsVessel(body.Id, elements, session.UniversalTime, "Other"), null));
        Assert.Null(session.SetTarget(session.World.Vessels.Count - 1));
        session.StabilityHoldMode = StabilityHoldMode.Target;

        for (var i = 0; i < 600; i++)
            session.Step(0.05, warpRate: 1.0);

        Assert.Equal(StabilityHoldMode.Target, session.StabilityHoldMode);
        Assert.True(session.TryGetTargetRelativeMotion(out var delta, out _));
        // The test craft has no torque to speak of, so measure what the hold steers to: the nose of the held attitude.
        var nose = (session.HoldAttitude!.Value * session.ControlFrame).Rotate(Vec3.UnitZ);
        var error = AngleDeg(nose, delta);
        _out.WriteLine($"distance {distance} m: held nose {error:F3} deg off the target, hold resolved {session.DirectionalHoldResolved}");
        Assert.True(session.DirectionalHoldResolved);
        Assert.True(error < 1.0, $"nose {error:F2} deg off the target at {distance} m");
    }
}
