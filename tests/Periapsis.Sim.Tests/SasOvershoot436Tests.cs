// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 436, item 3: a direction hold turned through 90 and 180 degrees in orbit does not overshoot and swing back (install-backed; skipped without the install).</summary>
[Trait("Tier", "Install")]
public sealed class SasOvershoot436Tests
{
    private readonly ITestOutputHelper _out;

    public SasOvershoot436Tests(ITestOutputHelper output) => _out = output;

    /// <summary>Turns a craft <paramref name="degrees"/> off prograde at rest, holds prograde, and reports the largest angle after the nose first came within half a degree, and when it last was over a degree out.</summary>
    internal static (double OvershootDegrees, double SettleSeconds, double ArriveSeconds) Measure(string craft, double degrees, ITestOutputHelper? output = null)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return (double.NaN, double.NaN, double.NaN);
        var path = Path.Combine(root, "Ships", craft.StartsWith("SPH/", StringComparison.Ordinal) ? "SPH" : "VAB", craft.Replace("SPH/", "") + ".craft");
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = path, Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), AltitudeMetres = 100_000,
        });
        var s = result.Session;
        s.StabilityAssistEnabled = true;
        s.SasRuleEnforced = false;
        s.StabilityHoldMode = StabilityHoldMode.Prograde;
        for (var i = 0; i < 50 * 40; i++)
            s.Step(0.02, warpRate: 1.0);
        Assert.True(s.TryGetPrimaryRelativeState(out var state0, out _));
        var nose = s.ControlAttitude.Rotate(Vec3.UnitZ).Normalized;
        var axis = Vec3.Cross(nose, state0.Position.Normalized);
        if (axis.SqrMagnitude < 1e-9)
            axis = Vec3.UnitX;
        s.SetPrimaryAttitude(Quat.FromAxisAngle(axis.Normalized, degrees * System.Math.PI / 180.0) * s.EffectiveAttitude);
        var dt = 0.02;
        double arrive = double.NaN, settle = 0.0, overshoot = 0.0;
        var steps = (int)(240.0 / dt);
        for (var i = 1; i <= steps; i++)
        {
            s.Step(dt, warpRate: 1.0);
            Assert.True(s.TryGetPrimaryRelativeState(out var state, out _));
            var n = s.ControlAttitude.Rotate(Vec3.UnitZ).Normalized;
            var angle = System.Math.Acos(System.Math.Clamp(Vec3.Dot(n, state.Velocity.Normalized), -1.0, 1.0)) * 180.0 / System.Math.PI;
            var t = i * dt;
            if (double.IsNaN(arrive) && angle < 0.5)
                arrive = t;
            else if (!double.IsNaN(arrive))
                overshoot = System.Math.Max(overshoot, angle);
            if (angle > 1.0)
                settle = t;
        }
        output?.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} {1} deg: arrive {2:F1} s, overshoot {3:F2} deg, settled (under 1 deg for good) {4:F1} s", craft, degrees, arrive, overshoot, settle));
        return (overshoot, settle, arrive);
    }

    public static IEnumerable<object[]> Cases()
    {
        foreach (var craft in new[] { "Kerbal X", "Kerbal 1", "Science Jr", "Orbiter One" })
            foreach (var degrees in new[] { 90.0, 180.0 })
                yield return new object[] { craft, degrees };
    }

    [InstallTheory]
    [MemberData(nameof(Cases))]
    public void A_direction_hold_turns_without_overshooting_and_settles_quickly(string craft, double degrees)
    {
        var (overshoot, settle, arrive) = Measure(craft, degrees, _out);
        if (double.IsNaN(arrive) && double.IsNaN(overshoot))
            return;   // no install
        Assert.False(double.IsNaN(arrive), "the nose never came within half a degree of the target");
        Assert.True(overshoot < 2.0, $"overshoot {overshoot:F2} deg");
        Assert.True(settle < 150.0, $"settled only after {settle:F1} s");
    }
}
