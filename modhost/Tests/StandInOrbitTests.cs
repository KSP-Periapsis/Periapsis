// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>Plan 1628: the stand-in orbit's timing members (SCANsat, RasterPropMonitor) agree with the closed-form two-body answers.</summary>
[Collection("NativeWorld")]
public sealed class StandInOrbitTests
{
    private static Orbit Make(double e, double meanAnomalyAtEpoch)
    {
        Orbit.PeriapsisInertialToWorld = null; // a flight world sets the host's turn; these tests use the plain frame
        Orbit.PeriapsisWorldToInertial = null;
        var body = new GameObject("Body").AddComponent<CelestialBody>();
        body.PeriapsisSetGravity(600000, 3.5316e12);
        return new Orbit { semiMajorAxis = 700000, eccentricity = e, inclination = 10, LAN = 30, argumentOfPeriapsis = 40, epoch = 0, meanAnomalyAtEpoch = meanAnomalyAtEpoch, referenceBody = body };
    }

    private static double Period(Orbit o) => 2 * Math.PI * Math.Sqrt(Math.Pow(o.semiMajorAxis, 3) / o.referenceBody.gravParameter);

    [Fact]
    public void Periapsis_and_apoapsis_times_follow_the_mean_anomaly()
    {
        var o = Make(0.1, 0);
        var p = Period(o);
        Assert.True(Math.Abs(o.GetNextPeriapsisTime(1.0) - p) < 1e-6);
        Assert.True(Math.Abs(o.GetNextApoapsisTime(0.0) - p / 2) < 1e-6);
        o.PeriapsisRefresh(p / 4);
        Assert.True(Math.Abs(o.timeToAp - p / 4) < 1e-6);
        Assert.True(Math.Abs(o.timeToPe - 3 * p / 4) < 1e-6);
        Assert.True(Math.Abs(o.getObtAtUT(p * 2.5) - p / 2) < 1e-6);
    }

    [Fact]
    public void True_anomaly_time_and_radius_agree()
    {
        var o = Make(0.2, 0);
        // At the apoapsis the true anomaly is pi.
        Assert.True(Math.Abs(o.TimeOfTrueAnomaly(Math.PI, 0) - Period(o) / 2) < 1e-6);
        var t = o.GetNextTimeOfRadius(0, 700000);
        Assert.True(Math.Abs(o.getRelativePositionAtUT(t).magnitude - 700000) < 1e-3);
        // The periapsis direction has true anomaly 0, and the apoapsis direction pi.
        var pe = o.getRelativePositionAtUT(0);
        Assert.True(o.TrueAnomalyFromVector(pe) < 1e-6 || o.TrueAnomalyFromVector(pe) > 2 * Math.PI - 1e-6);
        Assert.True(Math.Abs(o.TrueAnomalyFromVector(o.getRelativePositionAtUT(Period(o) / 2)) - Math.PI) < 1e-6);
        o.PeriapsisRefresh(0);
        Assert.True(Math.Abs(o.eccVec.magnitude - 0.2) < 1e-9);
    }

    [Fact]
    public void State_vectors_give_back_the_elements()
    {
        var o = Make(0.15, 1.0);
        const double ut = 123.0;
        var pos = o.getRelativePositionAtUT(ut);
        var dt = 0.01;
        var vel = (o.getRelativePositionAtUT(ut + dt) - o.getRelativePositionAtUT(ut - dt)) / (2 * dt);
        var back = new Orbit();
        back.UpdateFromStateVectors(pos, vel, o.referenceBody, ut);
        Assert.True(Math.Abs(back.semiMajorAxis - o.semiMajorAxis) < 1.0);
        Assert.True(Math.Abs(back.eccentricity - o.eccentricity) < 1e-5);
        Assert.True(Math.Abs(back.inclination - o.inclination) < 1e-4);
        Assert.True((back.getRelativePositionAtUT(ut + 500) - o.getRelativePositionAtUT(ut + 500)).magnitude < 50.0);
        // Plan 1686: the mean motion and the time since periapsis at the epoch follow (an autopilot's apoapsis time divides by the first).
        Assert.True(Math.Abs(back.meanMotion - 2 * Math.PI / Period(o)) < 1e-9);
        Assert.True(Math.Abs((back.ObTAtEpoch + 500) * back.meanMotion % (2 * Math.PI) - (back.meanAnomalyAtEpoch + 500 * back.meanMotion) % (2 * Math.PI)) < 1e-6);
    }

    [Fact]
    public void Repeating_invoke_runs_every_period_until_cancelled()
    {
        var runtime = Periapsis.ModHost.Native.Engine.EngineRuntime.Reset();
        var counter = new GameObject("Counter").AddComponent<InvokeCounter>();
        counter.InvokeRepeating("Count", 0.05f, 0.1f);
        for (var i = 0; i < 26; i++)
            runtime.Tick(0.02f);
        Assert.Equal(5, counter.Calls); // 0.06, 0.16, 0.26, 0.36, 0.46 (ticks of 0.02 s up to 0.52)
        counter.CancelInvoke("Count");
        for (var i = 0; i < 20; i++)
            runtime.Tick(0.02f);
        Assert.Equal(5, counter.Calls);
    }

    private sealed class InvokeCounter : MonoBehaviour
    {
        public int Calls;

        private void Count() => Calls++;
    }
}
