// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using Xunit;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1489: a craft that waits on the pad. Rails warp stays allowed through repeated warp starts and stops and after a save and load (owner report 2026-11-04: once refused
/// "inside the atmosphere" on the pad, not reproduced), and the launch-window readout says LAUNCH NOW only when the exact crossing is within a second.
/// </summary>
public sealed class PadWarpAndLaunchWindow1489Tests
{
    private const string HomeBody = """
        BODY
        {
            id = 2
            name = Homelike
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21549.425
            atmTop = 70000
            warpAltitudeLimits = 0 30000 30000 60000 120000 240000 480000 600000
        }
        """;

    private static DemoFreePlaySession OnPad() =>
        TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2, bodiesConfigText: HomeBody, physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());

    private static void WarpFor(DemoFreePlaySession session, double rate, double seconds)
    {
        var done = 0.0;
        while (done < seconds)
        {
            var granted = session.ClampWarpRate(rate);
            Assert.True(granted >= rate - 1e-9, $"warp {rate}x refused on the pad after {done:F0} s: {session.WarpRefusalReason}");
            session.Step(0.05 * granted, granted);
            done += 0.05 * granted;
        }
    }

    [Fact]
    public void Rails_warp_is_allowed_on_the_pad_through_repeated_starts_and_stops()
    {
        var session = OnPad();
        session.Step(1.0 / 30.0);
        Assert.True(session.IsLanded);
        for (var round = 0; round < 6; round++)
        {
            session.StabilityAssistEnabled = round % 2 == 0;
            WarpFor(session, round % 3 == 0 ? 100.0 : 10.0, 120.0);
            for (var i = 0; i < 90; i++)
                session.Step(1.0 / 30.0); // a few seconds at 1x, physics again
            Assert.True(session.IsLanded, $"round {round}: not landed after the warp");
            Assert.Equal(10.0, session.ClampWarpRate(10.0), 6);
            Assert.Null(session.WarpRefusalReason);
        }
    }

    [Fact]
    public void Rails_warp_is_allowed_on_the_pad_after_a_save_and_load()
    {
        var session = OnPad();
        WarpFor(session, 10.0, 60.0);
        session.Step(1.0 / 30.0);
        Assert.True(session.IsLanded);

        session.PrepareWorldForSave();
        var text = session.World.ToFlightSaveText();
        var loaded = SimWorld.FromFlightSave(text, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities);
        while (session.World.Vessels.Count > 0)
            session.World.RemoveVessel(session.World.Vessels.Count - 1);
        foreach (var v in loaded.Vessels)
            session.World.AddVessel(v);
        session.World.SetUniversalTime(loaded.UniversalTime);
        session.ApplyLoadedVesselState();
        session.Step(1.0 / 30.0);

        Assert.True(session.IsLanded, "not landed after the load");
        Assert.Equal(10.0, session.ClampWarpRate(10.0), 6);
        Assert.Equal(100.0, session.ClampWarpRate(100.0), 6);
        WarpFor(session, 10.0, 60.0);
    }

    // ---- launch window readout ----------------------------------------------------------------------------------------------

    private const double Mu = 3.5316e12;
    private const double R = 600000.0;
    private const double Period = 21600.0;
    private static readonly double Omega = 2.0 * System.Math.PI / Period;

    private static OrbitalElements Orbit() =>
        new(R + 160000, 0.0, 0.0, 0.0, 0.0, 90.0 * System.Math.PI / 180.0, 0.0, 1);

    private static Vec3 Turned(Vec3 v, double angle) =>
        new(System.Math.Cos(angle) * v.X - System.Math.Sin(angle) * v.Y, System.Math.Sin(angle) * v.X + System.Math.Cos(angle) * v.Y, v.Z);

    [Fact]
    public void The_last_ten_seconds_change_angle_countdown_and_launch_now_together()
    {
        var options = PadRendezvous.DefaultsFor(Mu, R, Period);
        var site0 = new Vec3(R, 0, 0);
        var crossing = PadRendezvous.Compute(Mu, R, Period, site0, 0.0, Orbit(), options)!.Value.Best!.Value.UniversalTime;

        var previousPhase = "";
        for (var lead = 10.0; lead >= 0.0; lead -= 1.0)
        {
            var ut = crossing - lead;
            var r = PadRendezvous.Compute(Mu, R, Period, Turned(site0, Omega * ut), ut, Orbit(), options)!.Value;
            var wait = r.Best!.Value.UniversalTime - ut;
            var snapshot = new FlightHudSnapshot { PadRendezvous = r, PadRendezvousUniversalTime = ut };
            var (headline, _, phase) = HudText.PadRendezvousLines(snapshot)!.Value;
            if (lead >= 2.0)
            {
                Assert.True(System.Math.Abs(wait - lead) < 1e-3, $"lead {lead}: wait {wait}");
                Assert.StartsWith("LAUNCH IN", headline);
            }
            else if (lead >= 1.0)
                Assert.True(System.Math.Abs(wait - lead) < 1e-3, $"lead {lead}: wait {wait}");
            if (lead >= 1.0 + 1e-9)
                Assert.DoesNotContain("NOW", headline); // never early: the countdown still has a second or more
            if (lead <= 0.0)
                Assert.StartsWith("LAUNCH NOW", headline);
            // The angle shown has a decimal this close, and changes every second of the approach.
            Assert.Matches(@"phase [+-]\d+\.\d°", phase);
            Assert.NotEqual(previousPhase, phase);
            previousPhase = phase;
        }
    }

    [Fact]
    public void Warp_to_a_launch_window_drops_to_1x_before_the_window_never_past_it()
    {
        var session = OnPad();
        session.Step(1.0 / 30.0);
        Assert.True(session.IsLanded);
        session.World.AddVessel(new RailsVessel(2, new OrbitalElements(R + 160000, 0.0, 0.0, 0.0, 0.0, 90.0 * System.Math.PI / 180.0, 0.0, 2), session.UniversalTime, "Target"));
        Assert.Null(session.SetTarget(session.World.Vessels.Count - 1));
        var window = session.PadRendezvousNow()!.Value.Best!.Value.UniversalTime;
        Assert.True(window - session.UniversalTime > 200.0, "the window should be well ahead");

        var granted = 100.0;
        while (granted > 1.0 + 1e-9)
        {
            granted = session.ClampWarpRate(100.0);
            Assert.True(window - session.UniversalTime > 0.0, $"warp passed the window: granted {granted}, ut {session.UniversalTime}, window {window}, now best {session.PadRendezvousNow()?.Best?.UniversalTime}, landed {session.IsLanded}");
            session.Step(0.05 * granted, granted);
        }
        var left = window - session.UniversalTime;
        Assert.InRange(left, 10.0, 60.0); // stepped down at the same lead as a manoeuvre burn (at least 10 s, half a second of wall time at the rate)
        Assert.Contains("launch window", session.WarpRefusalReason);
    }

    [Fact]
    public void Far_from_the_needed_angle_the_phase_stays_whole_degrees()
    {
        var options = PadRendezvous.DefaultsFor(Mu, R, Period);
        var site0 = new Vec3(R, 0, 0);
        var r = PadRendezvous.Compute(Mu, R, Period, site0, 0.0, Orbit(), options)!.Value;
        var snapshot = new FlightHudSnapshot { PadRendezvous = r, PadRendezvousUniversalTime = 0.0 };
        var (_, _, phase) = HudText.PadRendezvousLines(snapshot)!.Value;
        Assert.Matches(@"phase [+-]\d+°   need [+-]\d+°", phase);
    }
}
