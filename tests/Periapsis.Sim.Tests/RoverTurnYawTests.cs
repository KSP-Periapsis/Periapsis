// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1744: the stock rover <c>Crater Crawler</c> (install <c>Ships/SPH</c>, ten TR-2L wheels) turning at 10 m/s on the runway. Its
/// <c>steeringCurve</c> is a flat 20 degrees, and the TR-2L's <c>steeringMaxAngleCurve</c> caps the steer at about 5.7 degrees at 10 m/s.
/// Without that cap the turn needs more sideways grip than the tyres have and the rover slides. Install-backed: the tests report nothing
/// and pass without an install.
/// </summary>
[Trait("Tier", "Install")]
public class RoverTurnYawTests
{
    private readonly ITestOutputHelper _out;
    public RoverTurnYawTests(ITestOutputHelper output) => _out = output;

    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const double G = 9.81;
    private const double Dt = 0.02;
    private const double TargetSpeed = 10.0;
    private const double RampLimitSeconds = 60.0;
    private const double WindowSeconds = 2.0;
    private const double SteadyFromSeconds = 0.5; // the first half second is the steer taking hold
    private const double SignNoiseRadPerSec = 0.05; // about 3 degrees a second: smaller yaw is not a turn either way
    private const double KerbinRotationPeriodSeconds = 21600.0;

    private readonly record struct Sample(double T, Vec3 Velocity, Vec3 Up, double YawRadPerSec, double SteerRad, double TiltDot, double Speed);

    private static double Deg(double radians) => radians * 180.0 / System.Math.PI;

    /// <summary>The Crater Crawler on the stock runway (the craft's own wheels, steering as the part config states them).</summary>
    private static DemoFreePlaySession? CraterCrawlerOnRunway(ITestOutputHelper output)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { output.WriteLine("no install"); return null; }
        var craftPath = Path.Combine(root, "Ships", "SPH", "Crater Crawler.craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        var physicsCfg = Path.Combine(root, "Physics.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase) || !File.Exists(physicsCfg))
        {
            output.WriteLine("no Crater Crawler, PartDatabase or Physics.cfg");
            return null;
        }
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var session = DemoFreePlaySession.Create(
            bodyId: Periapsis.Data.Scene.StockBodyConfigGenerator.GetBodyId("Kerbin"),
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: InstallCache.StockBodiesText(dataDir),
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: Periapsis.Data.Physics.PhysicsConfig.ParseFile(physicsCfg),
            dragCubes: Periapsis.Data.Parts.DragCubeSet.ParseFile(partDatabase));
        var spawn = session.TrySpawnCraftAtSite(craftPath, catalogue, densities, SpawnSite.Runway);
        if (!spawn.Spawned)
        {
            output.WriteLine($"runway spawn refused (fell back: {spawn.RunwayFellBack})");
            return null;
        }
        return session;
    }

    /// <summary>The velocity of the ground under a craft at rest on it, inertial frame.</summary>
    private static Vec3 GroundVelocity(Vec3 position) => BodyFixedFrame.SurfaceVelocity(position, KerbinRotationPeriodSeconds);

    private static double RelativeSpeed(DemoFreePlaySession session)
    {
        var p = session.PrimaryPhysics!.Value;
        return (p.Velocity - GroundVelocity(p.Position)).Magnitude;
    }

    private static Vec3 Horizontal(Vec3 v, Vec3 up) => v - up * Vec3.Dot(v, up);

    /// <summary>
    /// Throttles up from rest on the runway until the craft reaches <see cref="TargetSpeed"/> over the ground, cuts the throttle, and then
    /// steers full lock for <see cref="WindowSeconds"/> with no throttle. One sample per physics step over the steer window.
    /// </summary>
    private static List<Sample>? RunTurn(DemoFreePlaySession session, out double rampSeconds)
    {
        rampSeconds = 0;
        if (session.PrimaryPhysics is null)
            return null;
        // Set down at rest on the bare equatorial-radius ground (the test body has no elevation sampler, as RoverDrivingTests does): a craft
        // left at the runway's spawn height does not touch its wheels and never starts to move.
        var phys = session.PrimaryPhysics.Value;
        var ground = phys.Position.Normalized * 600_000.0;
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, ground, GroundVelocity(ground), session.UniversalTime, phys.Mass));
        session.SetControls(session.CurrentControls with { Throttle = 0, WheelSteer = 0 });
        for (var i = 0; i < (int)(1.0 / Dt); i++)
            session.Step(Dt, warpRate: 1.0);
        session.SetControls(session.CurrentControls with { Throttle = 1.0, WheelSteer = 0 });
        var steps = 0;
        while (RelativeSpeed(session) < TargetSpeed && steps < (int)(RampLimitSeconds / Dt))
        {
            session.Step(Dt, warpRate: 1.0);
            steps++;
        }
        rampSeconds = steps * Dt;
        session.SetControls(session.CurrentControls with { Throttle = 0, WheelSteer = 1.0 });

        var samples = new List<Sample>();
        var windowSteps = (int)System.Math.Round(WindowSeconds / Dt);
        for (var i = 0; i < windowSteps; i++)
        {
            session.Step(Dt, warpRate: 1.0);
            var p = session.PrimaryPhysics;
            if (p is null)
                break;
            var upNow = p.Value.Position.Normalized;
            // Yaw is the world-up component of the world-frame angular velocity (the body-frame dot was a probe bug, plan 1744 correction 1).
            var attitude = session.EffectiveAttitude;
            var yaw = Vec3.Dot(upNow, attitude.Rotate(session.AngularVelocity));
            // The craft's own up (body +Z) against the world up: 1 when it stands on its wheels, lower as it leans.
            var tilt = Vec3.Dot(upNow, attitude.Rotate(Vec3.UnitZ));
            var velocity = p.Value.Velocity - GroundVelocity(p.Value.Position);
            samples.Add(new Sample((i + 1) * Dt, velocity, upNow, yaw, session.LargestWheelSteeringAngleRadians, tilt, velocity.Magnitude));
        }
        return samples;
    }

    /// <summary>Lateral acceleration per 0.5 s block, perpendicular to the velocity at the block start, gravity removed. Returns the mean and the largest block (in g).</summary>
    private static (double Sustained, double Max) Lateral(IReadOnlyList<Sample> steady)
    {
        var blocks = new List<double>();
        const int blockSteps = 25;
        for (var start = 0; start + blockSteps < steady.Count; start += blockSteps)
        {
            var a = steady[start];
            var b = steady[start + blockSteps];
            var dt = b.T - a.T;
            var dv = Horizontal(b.Velocity - a.Velocity, a.Up);
            var vhat = Horizontal(a.Velocity, a.Up);
            if (vhat.Magnitude < 1e-6)
                continue;
            var perp = Vec3.Cross(a.Up, vhat.Normalized);
            blocks.Add(System.Math.Abs(Vec3.Dot(dv, perp)) / dt / G);
        }
        if (blocks.Count == 0)
            return (0, 0);
        return (blocks.Average(), blocks.Max());
    }

    /// <summary>How many times the yaw changes sign while it is above the noise floor.</summary>
    private static int SignFlips(IReadOnlyList<Sample> steady)
    {
        var flips = 0;
        var sign = 0;
        foreach (var s in steady)
        {
            if (System.Math.Abs(s.YawRadPerSec) < SignNoiseRadPerSec)
                continue;
            var now = System.Math.Sign(s.YawRadPerSec);
            if (sign != 0 && now != sign)
                flips++;
            sign = now;
        }
        return flips;
    }

    /// <summary>
    /// The Ackermann yaw rate for the layout's front and rear axles: the steerable wheel furthest ahead turns one way and the one furthest
    /// behind the other (the part's <c>autoSteeringAdjust</c>), so the two ends add. The wheelbase is the distance between those two axles.
    /// The Crater Crawler has five steered axles: three ahead of the centre of mass (along the nose +0.19, +1.39, +2.59 m) turn one way and
    /// two behind (-1.57, -2.77 m) the other. The middle axles take the same steer angle as the outer ones and scrub, so the centroid of each
    /// group is not a turn centre; the outer pair is the bicycle the rover actually turns about. NaN when the outer two do not counter-steer.
    /// </summary>
    private static (double WheelbaseMetres, double IdealRadPerSec, double Front, double Rear) Ackermann(DemoFreePlaySession session, double steerRad, double speed)
    {
        var front = double.NegativeInfinity;
        var rear = double.PositiveInfinity;
        var frontSign = 0.0;
        var rearSign = 0.0;
        foreach (var id in session.SteerableWheelIds(P))
        {
            var sign = session.ResolvedWheelSteerSign(P, id);
            var foot = session.WheelFootAlongNose(P, id);
            if (foot > front) { front = foot; frontSign = sign; }
            if (foot < rear) { rear = foot; rearSign = sign; }
        }
        if (frontSign * rearSign >= 0)
            return (double.NaN, double.NaN, front, rear);
        var wheelbase = front - rear;
        // Counter-steered ends: the yaw rate is v (tan front + tan rear) / L. Both ends carry the same capped angle, so each contributes tan(steer).
        var ideal = speed * 2.0 * System.Math.Tan(steerRad) / wheelbase;
        return (wheelbase, ideal, front, rear);
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Crater_Crawler_at_10_ms_on_the_runway_steers_a_few_degrees_turns_at_the_ackermann_rate_and_does_not_slide_or_roll()
    {
        var session = CraterCrawlerOnRunway(_out);
        if (session is null)
            return;
        var samples = RunTurn(session, out var rampSeconds);
        Assert.NotNull(samples);
        _out.WriteLine($"throttle ramp to {TargetSpeed} m/s: {rampSeconds:F2} s");
        var steady = samples!.Where(s => s.T >= SteadyFromSeconds - 1e-9).ToList();
        Assert.True(steady.Count > 20, "steer window too short");

        var steerDeg = steady.Average(s => System.Math.Abs(Deg(s.SteerRad)));
        var steerMin = steady.Min(s => System.Math.Abs(Deg(s.SteerRad)));
        var steerMax = steady.Max(s => System.Math.Abs(Deg(s.SteerRad)));
        var speed = steady.Average(s => s.Speed);
        var yawRad = steady.Average(s => s.YawRadPerSec);
        var steerSignedRad = steady.Average(s => s.SteerRad);
        var (sustained, maxBlock) = Lateral(steady);
        var minTilt = steady.Min(s => s.TiltDot);
        var tilt0 = steady[0].TiltDot;
        var flips = SignFlips(steady);
        var (wheelbase, ideal, front, rear) = Ackermann(session, System.Math.Abs(steerDeg) * System.Math.PI / 180.0, speed);

        _out.WriteLine($"Crater Crawler, 10 m/s, full steer: steer {steerDeg:F2} deg (window {steerMin:F2} to {steerMax:F2}), speed {speed:F2} m/s, "
            + $"yaw {Deg(yawRad):F2} deg/s, lateral sustained {sustained:F3} g (max block {maxBlock:F3} g), tilt dot start {tilt0:F3} min {minTilt:F3}, "
            + $"yaw sign flips {flips}, outer axles at {front:F3} and {rear:F3} m, wheelbase {wheelbase:F3} m, Ackermann {Deg(ideal):F2} deg/s");
        foreach (var s in steady.Where((_, i) => i % 10 == 0))
            _out.WriteLine($"  t {s.T:F2} speed {s.Speed:F2} steer {Deg(s.SteerRad):F2} yaw {Deg(s.YawRadPerSec):F2} tilt {s.TiltDot:F3}");

        Assert.InRange(steerDeg, 5.0, 9.0);
        Assert.True(sustained < 0.8, $"sustained lateral {sustained:F3} g");
        Assert.True(flips == 0, $"yaw changed sign {flips} times");
        Assert.True(minTilt > 0.5 || minTilt > 0.9 * tilt0, $"rover tipped: tilt dot {minTilt:F3} from {tilt0:F3}");
        // The steer is positive to the pilot's right, and a right turn is a negative rate about world up (plan 278's yaw convention).
        Assert.True(System.Math.Sign(yawRad) == -System.Math.Sign(steerSignedRad), "the yaw turns the other way from the steer");
        Assert.False(double.IsNaN(ideal), $"the outer axles do not counter-steer (front {front:F3} m, rear {rear:F3} m)");
        Assert.True(System.Math.Abs(System.Math.Abs(yawRad) - System.Math.Abs(ideal)) <= 0.3 * System.Math.Abs(ideal),
            $"yaw {Deg(yawRad):F2} deg/s is outside 30 % of the Ackermann {Deg(ideal):F2} deg/s");
    }
}
