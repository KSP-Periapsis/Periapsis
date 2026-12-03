// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1872: the stand-in orbit's apsides, eccentricity and radius stay right near a circular orbit, where MechJeb's cutoff reads them (the ascent's
/// apoapsis and periapsis) and where an eccentricity near zero makes the angles of the orbit noisy. The state each frame is what the sim gave.
/// </summary>
[Collection("NativeWorld")]
public sealed class StandInOrbitNearCircularTests
{
    private const double Radius = 600000;
    private const double Mu = 3.5316e12;

    private static CelestialBody Body()
    {
        Orbit.PeriapsisInertialToWorld = null; // the plain frame, as the other stand-in orbit tests use
        Orbit.PeriapsisWorldToInertial = null;
        var body = new GameObject("Body").AddComponent<CelestialBody>();
        body.PeriapsisSetGravity(Radius, Mu);
        return body;
    }

    private static double CircularSpeed(double r) => Math.Sqrt(Mu / r);

    [Fact]
    public void A_circular_state_gives_equal_apsides_and_zero_eccentricity()
    {
        var body = Body();
        const double r = Radius + 80000;
        var o = new Orbit();
        o.UpdateFromStateVectors(new Vector3d(r, 0, 0), new Vector3d(0, CircularSpeed(r), 0), body, 0);

        Assert.True(o.eccentricity < 1e-9, $"eccentricity {o.eccentricity}");
        Assert.True(Math.Abs(o.semiMajorAxis - r) < 1.0, $"sma {o.semiMajorAxis}");
        Assert.True(Math.Abs(o.ApA - 80000) < 1.0, $"ApA {o.ApA}");
        Assert.True(Math.Abs(o.PeA - 80000) < 1.0, $"PeA {o.PeA}");
    }

    [Fact]
    public void A_near_circular_state_gives_the_apsides_its_elements_say()
    {
        var body = Body();
        const double sma = 700000;
        const double e = 1e-6;
        var made = new Orbit { semiMajorAxis = sma, eccentricity = e, inclination = 10, LAN = 30, argumentOfPeriapsis = 40, epoch = 0, meanAnomalyAtEpoch = 1.0, referenceBody = body };
        const double ut = 123.0;
        var pos = made.getRelativePositionAtUT(ut);
        const double dt = 0.01;
        var vel = (made.getRelativePositionAtUT(ut + dt) - made.getRelativePositionAtUT(ut - dt)) / (2 * dt);

        var o = new Orbit();
        o.UpdateFromStateVectors(pos, vel, body, ut);

        Assert.True(Math.Abs(o.eccentricity - e) < 1e-9, $"eccentricity {o.eccentricity}");
        Assert.True(Math.Abs(o.semiMajorAxis - sma) < 0.5, $"sma {o.semiMajorAxis}");
        Assert.True(Math.Abs(o.ApR - sma * (1 + e)) < 0.5, $"ApR {o.ApR}");
        Assert.True(Math.Abs(o.PeR - sma * (1 - e)) < 0.5, $"PeR {o.PeR}");
        Assert.True(Math.Abs(o.ApA - (sma * (1 + e) - Radius)) < 0.5, $"ApA {o.ApA}");
    }

    [Fact]
    public void A_circular_orbit_keeps_its_radius_through_a_period()
    {
        var body = Body();
        const double r = Radius + 80000;
        var o = new Orbit();
        o.UpdateFromStateVectors(new Vector3d(r, 0, 0), new Vector3d(0, CircularSpeed(r), 0), body, 0);
        var period = 2 * Math.PI * Math.Sqrt(Math.Pow(r, 3) / Mu);

        for (var i = 0; i <= 20; i++)
        {
            var t = period * i / 20.0;
            Assert.True(Math.Abs(o.getRelativePositionAtUT(t).magnitude - r) < 1.0, $"radius at {t}: {o.getRelativePositionAtUT(t).magnitude}");
        }
    }

    [Fact]
    public void Each_frames_state_updates_the_apsides()
    {
        var body = Body();
        const double r = Radius + 80000;
        var v = CircularSpeed(r);
        var o = new Orbit();
        o.UpdateFromStateVectors(new Vector3d(r, 0, 0), new Vector3d(0, v, 0), body, 0);
        Assert.True(o.ApA < 80001 && o.ApA > 79999);

        // A 10 m/s prograde kick at the periapsis (the circular state's radius): the new apoapsis radius is 2a - r by the vis-viva relation.
        var kicked = new Orbit();
        kicked.UpdateFromStateVectors(new Vector3d(r, 0, 0), new Vector3d(0, v + 10, 0), body, 0);
        var a = 1 / (2 / r - (v + 10) * (v + 10) / Mu);
        Assert.True(Math.Abs(kicked.ApR - (2 * a - r)) < 1.0, $"ApR {kicked.ApR} expected {2 * a - r}");
        Assert.True(kicked.ApA > o.ApA + 1000, "the apoapsis rose with the kick");
        Assert.True(Math.Abs(kicked.PeR - r) < 1.0, $"PeR {kicked.PeR}");

        // Reused in place (the sim updates the vessel's orbit each frame): the same object follows the state back to circular.
        kicked.UpdateFromStateVectors(new Vector3d(r, 0, 0), new Vector3d(0, v, 0), body, 0);
        Assert.True(Math.Abs(kicked.ApA - 80000) < 1.0 && kicked.eccentricity < 1e-9, $"ApA {kicked.ApA} e {kicked.eccentricity}");
    }
}
