// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 302: the sun light's direction source, and how far a sun direction error moves the sky.</summary>
public class SunLightRulesTests
{
    private readonly ITestOutputHelper _out;
    public SunLightRulesTests(ITestOutputHelper output) => _out = output;

    private static Vec3 Sun(double elevationDegrees)
    {
        var e = elevationDegrees * System.Math.PI / 180.0;
        return new Vec3(System.Math.Cos(e), System.Math.Sin(e), 0);
    }

    [Fact]
    public void Snapshot_IsPreferredOverTheFallback()
    {
        var snap = new Float3(0f, 0f, 1f);
        var d = SunLightRules.DirectionToSun(snap, new Vec3(1, 0, 0), double.NaN);
        Assert.NotNull(d);
        Assert.Equal(1.0, d!.Value.Z, 9);
        Assert.Equal(0.0, d.Value.X, 9);
    }

    [Fact]
    public void Fallback_IsUsedWithoutASnapshot_AndNormalised()
    {
        var d = SunLightRules.DirectionToSun(null, new Vec3(0, 3, 4), double.NaN);
        Assert.Equal(0.6, d!.Value.Y, 9);
        Assert.Equal(0.8, d.Value.Z, 9);
    }

    [Fact]
    public void NoDirection_IsNull()
    {
        Assert.Null(SunLightRules.DirectionToSun(null, Vec3.Zero, double.NaN));
    }

    [Fact]
    public void DisplayAngle_TurnsTheDirectionLikeBodyFixedPositions()
    {
        var theta = 0.7;
        var v = new Vec3(0.6, 0.0, 0.8);
        var d = SunLightRules.DirectionToSun(new Float3(0.6f, 0f, 0.8f), Vec3.Zero, theta)!.Value;
        var expected = BodyFixedFrame.FromInertial(v, theta);
        Assert.Equal(expected.X, d.X, 6);
        Assert.Equal(expected.Y, d.Y, 6);
        Assert.Equal(expected.Z, d.Z, 6);
    }

    [Fact]
    public void SiteSunElevation_FromTheSnapshot_IsTheSharedRulesElevation()
    {
        // A site whose up is +Z and whose sun is 70 degrees up (in the XZ plane): the light's elevation is the rule's, theta NaN or turning up with the site.
        var toSun = new Vec3(System.Math.Cos(70 * System.Math.PI / 180), 0, System.Math.Sin(70 * System.Math.PI / 180));
        var theta = 1.1;
        var snap = new Float3((float)toSun.X, (float)toSun.Y, (float)toSun.Z);
        var up = new Vec3(0, 0, 1); // the spin axis is Z, so turning about it leaves this up unchanged
        var light = SunLightRules.DirectionToSun(snap, Vec3.Zero, theta)!.Value;
        Assert.Equal(70.0, SunLightRules.Elevation(up, light) * 180 / System.Math.PI, 3);
    }

    // The shell shader adds the sun halo's wide lobe (0.15 * c^30 * 6, tinted by the sunlight) wherever the view meets the sky, then tone-maps the sum.
    private static Vec3 SkyWithHalo(Vec3 cam, Vec3 view, Vec3 sun, AtmosphereScatter s)
    {
        var camDistance = cam.Magnitude;
        var sky = AtmosphereRules.SkyColour(cam, view, sun, s); // tone-mapped without the halo
        var c = System.Math.Clamp(Vec3.Dot(view, sun), 0.0, 1.0);
        var lobes = System.Math.Pow(c, AtmosphereRules.SunHaloSharpness) + 0.15 * System.Math.Pow(c, AtmosphereRules.SunHaloSharpness * 0.05);
        var white = AtmosphereRules.SunlightColour(cam, sun, s);
        var halo = white * (AtmosphereRules.SunHaloIntensity * lobes);
        // Un-tone-map the sky back to radiance, add the halo, tone-map again (the shader adds before the tone map).
        Vec3 Back(double v) => new Vec3(0, 0, 0) + new Vec3(-System.Math.Log(1.0 - System.Math.Min(v, 0.999999)) / s.Exposure, 0, 0);
        var radiance = new Vec3(Back(sky.X).X, Back(sky.Y).X, Back(sky.Z).X) + halo;
        _ = camDistance;
        return new Vec3(1 - System.Math.Exp(-s.Exposure * radiance.X), 1 - System.Math.Exp(-s.Exposure * radiance.Y), 1 - System.Math.Exp(-s.Exposure * radiance.Z));
    }

    [Fact]
    public void SunElevationError_ShowsAsANeutralGlowThatStopsAtTheTopOfTheAir()
    {
        // Plan 302: looking 75 degrees up away from the sun (the top-centre of the capture), the sun's wide halo lobe is nothing at 70 degrees and a neutral
        // ~10 levels at about 79; Unity's light read 88. The halo is zero from outside the air, as the measured offset was.
        var s = AtmosphereRules.Settings(BodyAtmosphereVisual.Create(0, 0, 0, 70_000.0), 600_000.0);
        var e75 = 75 * System.Math.PI / 180.0;
        var view = new Vec3(-System.Math.Cos(e75), System.Math.Sin(e75), 0);
        foreach (var sunElevation in new[] { 70.0, 79.0, 88.0 })
            foreach (var altitude in new[] { 15.0, 40_000.0 })
            {
                var cam = new Vec3(0, 0.5 * (1.0 + altitude / 600_000.0), 0);
                var plain = AtmosphereRules.SkyColour(cam, view, Sun(sunElevation), s);
                var withHalo = SkyWithHalo(cam, view, Sun(sunElevation), s);
                _out.WriteLine($"sun {sunElevation,3:F0}  {altitude,7:F0} m  sky {plain.X * 255:F1} {plain.Y * 255:F1} {plain.Z * 255:F1}  with halo {withHalo.X * 255:F1} {withHalo.Y * 255:F1} {withHalo.Z * 255:F1}");
            }
        var c40 = new Vec3(0, 0.5 * (1.0 + 40_000.0 / 600_000.0), 0);
        var at70 = SkyWithHalo(c40, view, Sun(70), s);
        var at88 = SkyWithHalo(c40, view, Sun(88), s);
        Assert.True((at70.X - AtmosphereRules.SkyColour(c40, view, Sun(70), s).X) * 255 < 2.0, "the right sun leaves the halo's tail under two levels");
        Assert.True((at88.X - AtmosphereRules.SkyColour(c40, view, Sun(88), s).X) * 255 > 8.0, "the wrong sun adds a clearly visible neutral glow");
    }
}
