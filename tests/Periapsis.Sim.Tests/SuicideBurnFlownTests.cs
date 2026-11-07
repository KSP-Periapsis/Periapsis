// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1551: the landing aid's suicide-burn cue flown. A lander falls straight down onto the airless moon, a pilot waits for the cue (and a reaction time of his own), burns at full
/// throttle until the craft is stopped, then lets it down at a few m/s. Measured: the height the burn stopped at (negative: it did not stop in time) and the speed at touchdown (the
/// owner's report, 2026-11-07: 31 m/s with the cue followed).
/// </summary>
[Trait("Tier", "Install")]
public class SuicideBurnFlownTests
{
    private readonly ITestOutputHelper _out;
    public SuicideBurnFlownTests(ITestOutputHelper o) => _out = o;

    internal readonly record struct Flight(double StopHeight, double StopSpeed, double ContactSpeed, bool Crashed, double BurnStartHeight);

    /// <summary>Flies the descent. <paramref name="pilotDelaySeconds"/>: how long after the cue reads "now" the throttle goes to full.</summary>
    internal static Flight Fly(string root, string craft, double startHeight, double fallSpeed, double pilotDelaySeconds, double stopMargin, double reaction, Action<string>? trace = null)
    {
        var moonId = Periapsis.Data.Scene.StockBodyConfigGenerator.GetBodyId("Mun");
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root,
            Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root),
            CraftPath = craft,
            RequestRunway = false,
            SpawnOnPad = false,
            BodyId = moonId,
            AltitudeMetres = startHeight,
            LandingStopMarginMetres = stopMargin,
            LandingReactionSeconds = reaction,
        });
        var s = result.Session;
        s.SasRuleEnforced = false;
        s.StabilityAssistEnabled = true;
        s.StabilityHoldMode = StabilityHoldMode.Retrograde;
        for (var i = 0; i < 120; i++) s.Step(1.0 / 60.0);
        s.SetControls(new FlightControls(0.0, s.EffectiveAttitude, StageRequested: true));
        s.Step(1.0 / 60.0);
        s.SetControls(new FlightControls(0.0, s.EffectiveAttitude));
        s.TryPrimaryPhys(out var phys, out var body);
        var surface = BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        s.SetPrimaryPhysics(phys with { Velocity = surface + phys.Position.Normalized * -fallSpeed });
        for (var i = 0; i < 60; i++) s.Step(1.0 / 60.0);

        const double dt = 1.0 / 60.0;
        var g = body.Mu / (body.EquatorialRadius!.Value * body.EquatorialRadius!.Value);
        double? cueAt = null;
        var burnStartHeight = double.NaN;
        var stopped = false;
        var stopHeight = double.NaN;
        var stopSpeed = double.NaN;
        var lastSpeed = fallSpeed;
        var maxAcceleration = 10.0;
        for (var step = 0; step < 60 * 600; step++)
        {
            var hud = s.BuildFlightHudSnapshot()!.Value;
            s.TryPrimaryPhys(out var now, out _);
            var relative = now.Velocity - BodyFixedFrame.SurfaceVelocity(now.Position, body.RotationPeriod);
            var speed = relative.Magnitude;
            var down = -Vec3.Dot(relative, now.Position.Normalized);
            var height = hud.RadarAltitudeMetres;
            if (s.IsCrashed || s.IsLanded)
                return new Flight(stopHeight, stopSpeed, lastSpeed, s.IsCrashed, burnStartHeight);
            lastSpeed = speed;
            if (trace is not null && step % 30 == 0)
                trace($"t{step / 60.0:F1}: h {height:F1} v {speed:F1} cue {(hud.SuicideBurn is { } b ? $"{b.SecondsUntilStart:F2}s late {b.Late}" : "none")} thrust {s.AppliedThrustNewtons:F0}");
            if (hud.SuicideBurn is { } cue && !stopped)
            {
                maxAcceleration = cue.Deceleration;
                if (cueAt is null && (cue.Late || cue.SecondsUntilStart <= 0.0))
                    cueAt = step * dt;
            }
            var throttle = 0.0;
            if (!stopped && cueAt is { } at && step * dt >= at + pilotDelaySeconds)
            {
                if (double.IsNaN(burnStartHeight))
                    burnStartHeight = height;
                throttle = 1.0;
                if (speed < 1.0)
                {
                    stopped = true;
                    stopHeight = height;
                    stopSpeed = speed;
                }
            }
            if (stopped)
                throttle = System.Math.Clamp((g + (down - 2.0)) / System.Math.Max(1.0, maxAcceleration), 0.0, 1.0);
            s.SetControls(new FlightControls(throttle, s.EffectiveAttitude));
            s.Step(dt);
        }
        return new Flight(stopHeight, stopSpeed, lastSpeed, false, burnStartHeight);
    }

    private static readonly string[] Landers = { "Two-Stage Lander.craft", "Super-Heavy Lander.craft" };

    [InstallFact]
    public void A_pilot_who_reacts_in_half_a_second_stops_above_the_ground_and_touches_down_gently()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        foreach (var name in Landers)
        {
            var craft = Path.Combine(root, "Ships", "VAB", name);
            Assert.True(File.Exists(craft), "missing in the install: " + craft);
            var r = Fly(root, craft, 6000.0, 80.0, pilotDelaySeconds: 0.5, stopMargin: 10.0, reaction: 0.5);
            _out.WriteLine($"{name}: burn started {r.BurnStartHeight:F1} m up; stopped at {r.StopHeight:F1} m ({r.StopSpeed:F2} m/s); touchdown {r.ContactSpeed:F2} m/s; crashed {r.Crashed}");
            Assert.False(r.Crashed, $"{name}: crashed at {r.ContactSpeed:F1} m/s");
            Assert.InRange(r.StopHeight, 0.0, 40.0);
            Assert.True(r.ContactSpeed < 5.0, $"{name}: {r.ContactSpeed:F1} m/s at touchdown");
        }
    }

    [InstallFact]
    public void A_pilot_who_burns_the_instant_the_cue_reads_zero_still_stops_above_the_ground()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        foreach (var name in Landers)
        {
            var craft = Path.Combine(root, "Ships", "VAB", name);
            var r = Fly(root, craft, 6000.0, 80.0, pilotDelaySeconds: 0.0, stopMargin: 10.0, reaction: 0.5);
            _out.WriteLine($"{name}: burn started {r.BurnStartHeight:F1} m up; stopped at {r.StopHeight:F1} m; touchdown {r.ContactSpeed:F2} m/s; crashed {r.Crashed}");
            Assert.False(r.Crashed);
            Assert.InRange(r.StopHeight, 0.0, 90.0);
            Assert.True(r.ContactSpeed < 5.0, $"{name}: {r.ContactSpeed:F1} m/s at touchdown");
        }
    }

    [Fact]
    public void The_cue_countdown_runs_down_with_the_clock_between_recomputations()
    {
        var burn = new SuicideBurnTiming(12.0, false, false, 90.0, 20.0);
        Assert.Equal(9.5, DemoFreePlaySession.AgedBurn(burn, 100.0, 102.5)!.Value.SecondsUntilStart, 9);
        Assert.Equal(0.0, DemoFreePlaySession.AgedBurn(burn, 100.0, 120.0)!.Value.SecondsUntilStart, 9);
        Assert.Equal(12.0, DemoFreePlaySession.AgedBurn(burn, 100.0, 100.0)!.Value.SecondsUntilStart, 9);
        var late = burn with { Late = true, SecondsUntilStart = 0.0 };
        Assert.Equal(late, DemoFreePlaySession.AgedBurn(late, 100.0, 105.0));
        Assert.Null(DemoFreePlaySession.AgedBurn(null, 100.0, 105.0));
    }
}
