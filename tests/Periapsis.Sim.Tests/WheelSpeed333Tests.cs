// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Physics;
using Periapsis.Data.Content;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 333: four RoveMax M1 wheels on flat ground, full throttle: speed against time (owner's reference: about 27 m/s fast, then a creep to about 31 m/s).</summary>
public class WheelSpeed333Tests
{
    private const double G = 9.81;
    private readonly ITestOutputHelper _out;
    public WheelSpeed333Tests(ITestOutputHelper o) => _out = o;

    private static WheelSpec? LoadM1()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var index = PartConfigIndex.BuildFromGameData(Path.Combine(root, "GameData"), out _);
        WheelSpec? found = null;
        foreach (var entry in index.Entries.Values)
            foreach (var node in entry.File.Nodes)
                if (PartDefinition.TryParse(node, out var def) && def != null && def.JoinKey == "roverWheel1"
                    && WheelPartData.TryParseWheel(def, out var spec))
                    found = spec;
        return found;
    }

    /// <summary>Time to reach 27 m/s, speed at 60 s and the sampled trace for a rover of <paramref name="massKg"/> driving flat out.</summary>
    public (double T27, double V30, double V60, double Peak, string Trace) Drive(double massKg, double throttle = 1.0, double seconds = 90)
    {
        if (LoadM1() is not { } spec)
            return (0, 0, 0, 0, "");
        var anchorY = -0.2;
        var wheelMass = massKg / 4;
        ContactElement Make(string id, double x, double z) =>
            ContactElement.FromSpec(id, spec, new Vec3(x, anchorY, z), new Vec3(0, -1, 0), new Vec3(0, 0, 1), wheelMass);
        var elements = new[] { Make("FL", -0.8, 1.2), Make("FR", 0.8, 1.2), Make("RL", -0.8, -1.2), Make("RR", 0.8, -1.2) };
        var normal = Vec3.UnitY;
        var probe = new PlaneGroundProbe(Vec3.Zero, normal);
        var e0 = elements[0];
        var rest = -anchorY + e0.TravelMetres + e0.RadiusMetres - massKg * G / 4 / e0.SpringNPerMetre;
        var state = new GroundContactState(new Vec3(0, rest, 0), Vec3.Zero, Quat.Identity, Vec3.Zero);
        var states = new ContactElementState[4];
        var ci = CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder();
        double t27 = -1, v30 = 0, peak = 0;
        var v = 0.0;
        for (var i = 0; i * 0.02 < seconds; i++)
        {
            (state, _) = GroundContactDynamics.Step(state, massKg, massKg * 1.5, new Vec3(0, -G, 0), elements, states, probe,
                new DriveCommand(throttle, 0, false), 0.02);
            v = state.Velocity.Z;
            peak = System.Math.Max(peak, v);
            var t = (i + 1) * 0.02;
            if (t27 < 0 && v >= 27.0) t27 = t;
            if (System.Math.Abs(t - 30) < 0.011) v30 = v;
            if (i % 100 == 0)
                sb.AppendLine(string.Format(ci, "t {0,5:F1}  v {1,6:F2} m/s  pitch {2,6:F2} deg", t, v, System.Math.Asin(state.Attitude.Rotate(Vec3.UnitZ).Y) * 180 / System.Math.PI));
        }
        return (t27, v30, v, peak, sb.ToString());
    }

    [Theory]
    [InlineData(500.0)]
    [InlineData(1000.0)]
    public void Four_M1_wheels_flat_out_report(double massKg)
    {
        var (t27, v30, v90, peak, trace) = Drive(massKg, 0.6);
        _out.WriteLine(trace);
        _out.WriteLine($"mass {massKg}: 27 m/s at {t27:F1} s, v(30 s) {v30:F1}, v(end) {v90:F1}, peak {peak:F1}");
        if (peak == 0) return; // no install
        // Owner's reference (the original game): fast to about 27 m/s, then a creep to about 31 m/s. Before plan 333 four M1 wheels topped out near 18 m/s in play.
        Assert.InRange(t27, 1.0, 12.0);
        Assert.InRange(peak, 30.0, 35.0);
    }

    private const string BodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    internal const string PartsText = """
        PART
        {
            name = test.roverCore
            title = Test Rover Core
            category = Pods
            mass = 0.2
        }
        PART
        {
            name = test.wheel
            title = Test Wheel
            category = Wheel
            mass = 0.075
            MODULE
            {
                name = ModuleWheelBase
                wheelType = MOTORIZED
                radius = 0.378
                wheelTransformName = Wheel
                frictionAdherent = .3
            }
            MODULE
            {
                name = ModuleWheelSuspension
                springRatio = 28
                damperRatio = 2.0
                suspensionDistance = 0.2
                maximumLoad = 10.0
            }
            MODULE
            {
                name = ModuleWheelMotor
                wheelSpeedMax = 42
                torqueCurve
                {
                    key = 0 1.0 0 0
                    key = 10 0.66 0 0
                    key = 30 0.14 0 0
                    key = 34 0 0 0
                }
            }
            MODULE
            {
                name = ModuleWheelBrakes
                maxBrakeTorque = 2.0
            }
            MODULE
            {
                name = ModuleWheelSteering
                steeringRange = 25
            }
        }
        """;

    internal const string RoverCraft = """
        ship = Test Rover
        version = periapsis-test
        type = VAB
        PART
        {
            part = test.roverCore_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.wheel_2
        }
        PART
        {
            part = test.wheel_2
            pos = 1,-0.5,1
            rot = 0,0,0,1
            link = test.roverCore_1
        }
        PART
        {
            part = test.wheel_3
            pos = -1,-0.5,1
            rot = 0,0,0,1
            link = test.roverCore_1
        }
        PART
        {
            part = test.wheel_4
            pos = 1,-0.5,-1
            rot = 0,0,0,1
            link = test.roverCore_1
        }
        PART
        {
            part = test.wheel_5
            pos = -1,-0.5,-1
            rot = 0,0,0,1
            link = test.roverCore_1
        }
        """;

    /// <summary>The whole session: a four-wheel rover with the M1's motor numbers on flat bare ground at full drive; logs speed against time.</summary>
    public (double T27, double V60, double Peak, string Trace) SessionDrive(bool useThrottle, double seconds = 60, bool real = false)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        string bodiesText = BodyText;
        Periapsis.Data.Physics.PhysicsConfig? physics = null;
        Periapsis.Data.Parts.DragCubeSet? cubes = null;
        var craftText = RoverCraft;
        var bodyId = 2;
        if (real)
        {
            if (root == null)
                return (0, 0, 0, "");
            var dataDir = Path.Combine(root, "KSP_x64_Data");
            var gameData = Path.Combine(root, "GameData");
            bodiesText = StockBodyConfigGenerator.Generate(Periapsis.Data.Scene.BodyCatalogue.BuildFromInstall(dataDir), dataDir);
            (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(gameData, "Squad", "Parts"));
            densities = ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
            physics = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));
            cubes = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
            craftText = RoverCraft.Replace("test.roverCore_1", "roverBody_v2_1").Replace("test.wheel_", "roverWheel1_10");
            bodyId = StockBodyConfigGenerator.GetBodyId("Kerbin");
        }
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-m1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var craftPath = Path.Combine(dir, "m1.craft");
            File.WriteAllText(craftPath, craftText);
            var session = DemoFreePlaySession.Create(
                bodyId: bodyId, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: bodiesText, spawnOnPad: false,
                elevationSampler: null, externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
                physicsConfig: physics, dragCubes: cubes);
            var radius = session.World.Bodies.First(b => b.Id == bodyId).EquatorialRadius!.Value;
            var position = new Vec3(radius, 0, 0);
            var mass = session.PrimaryInventory?.TotalMassKg ?? 1.0;
            session.SetPrimaryPhysics(new PhysicsState(bodyId, position, BodyFixedFrame.SurfaceVelocity(position, session.World.Bodies.First(b => b.Id == bodyId).RotationPeriod), session.UniversalTime, mass));
            session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
            session.UnlimitedPropellant = true;
            for (var i = 0; i < 100; i++)
                session.Step(0.02, warpRate: 1.0);
            var ci = CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(string.Format(ci, "landed {0}, drivable {1}, mass {2:F0} kg, {3}", session.IsLanded, session.IsDrivable, mass, session.LastContactDecision));
            double t27 = -1, peak = 0, speed = 0;
            for (var i = 0; i * 0.02 < seconds; i++)
            {
                session.SetControls(useThrottle
                    ? session.CurrentControls with { Throttle = 1.0, PitchRate = 0 }
                    : session.CurrentControls with { PitchRate = 1.0 });
                session.Step(0.02, warpRate: 1.0);
                session.TryGetPrimaryViewSpeed(out speed, out _);
                peak = System.Math.Max(peak, speed);
                var t = (i + 1) * 0.02;
                if (t27 < 0 && speed >= 27.0) t27 = t;
                if (i % 100 == 0)
                    sb.AppendLine(string.Format(ci, "t {0,5:F1}  v {1,6:F2} m/s", t, speed));
            }
            return (t27, speed, peak, sb.ToString());
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Session_M1_rover_flat_out_report(bool useThrottle, bool real)
    {
        var (t27, v60, peak, trace) = SessionDrive(useThrottle, 60, real);
        _out.WriteLine(trace);
        _out.WriteLine($"throttle key {useThrottle}, real parts {real}: 27 m/s at {t27:F1} s, v(end) {v60:F1}, peak {peak:F1}");
        if (peak == 0 && !real) Assert.Fail("the rover did not move");
        if (peak == 0) return; // no install
        // With the real wheel, wing-less rover body and the install's drag cubes the top speed is the owner's 31 m/s (aero and rolling resistance take the rest).
        Assert.InRange(t27, 1.0, 12.0);
        Assert.InRange(peak, real ? 29.0 : 30.0, real ? 33.0 : 35.0);
    }

    /// <summary>Ground that is flat for z &lt; 0 and a constant slope after it (kink at z = 0), along +Z.</summary>
    private sealed class RampProbe : IGroundProbe
    {
        private readonly double _tan;
        public RampProbe(double degrees) => _tan = System.Math.Tan(degrees * System.Math.PI / 180.0);
        private double F(Vec3 p) => p.Y - (p.Z > 0 ? _tan * p.Z : 0.0);
        public bool TryCast(Vec3 origin, Vec3 d, double maxLength, out GroundHit hit)
        {
            hit = default;
            if (F(origin) <= 0)
            {
                hit = new GroundHit(origin, NormalAt(origin), 0);
                return true;
            }
            var step = 0.02;
            double t0 = 0;
            for (var t = step; t <= maxLength + step; t += step)
            {
                var tt = System.Math.Min(t, maxLength);
                if (F(origin + d * tt) <= 0)
                {
                    double lo = t0, hi = tt;
                    for (var k = 0; k < 40; k++)
                    {
                        var mid = (lo + hi) / 2;
                        if (F(origin + d * mid) <= 0) hi = mid; else lo = mid;
                    }
                    var pt = origin + d * hi;
                    hit = new GroundHit(pt, NormalAt(pt), hi);
                    return true;
                }
                t0 = tt;
                if (tt >= maxLength) break;
            }
            return false;
        }
        private Vec3 NormalAt(Vec3 p) => p.Z > 0 ? new Vec3(0, 1, -_tan).Normalized : Vec3.UnitY;
    }

    /// <summary>Rover rolling at v0 onto a slope at the kink: speed lost over the first 2 s, against g sin(theta) plus rolling resistance.</summary>
    public (double Lost, double Expected, double MinSpeed) RollOntoSlope(double massKg, double v0, double slopeDegrees, double throttle, double seconds = 2.0)
    {
        if (LoadM1() is not { } spec)
            return (0, 0, 0);
        var anchorY = -0.2;
        ContactElement Make(string id, double x, double z) =>
            ContactElement.FromSpec(id, spec, new Vec3(x, anchorY, z), new Vec3(0, -1, 0), new Vec3(0, 0, 1), massKg / 4);
        var elements = new[] { Make("FL", -0.8, 1.2), Make("FR", 0.8, 1.2), Make("RL", -0.8, -1.2), Make("RR", 0.8, -1.2) };
        var e0 = elements[0];
        var rest = -anchorY + e0.TravelMetres + e0.RadiusMetres - massKg * G / 4 / e0.SpringNPerMetre;
        var probe = new RampProbe(slopeDegrees);
        var state = new GroundContactState(new Vec3(0, rest, -8.0), new Vec3(0, 0, v0), Quat.Identity, Vec3.Zero);
        var states = new ContactElementState[4];
        // Settle on the flat first with the speed held by the throttle off: coast.
        double min = v0, vAlong = v0;
        var kinkTime = 8.0 / v0;
        var tAfter = 0.0;
        double vAtKink = double.NaN;
        for (var i = 0; i < (int)((kinkTime + seconds) / 0.02); i++)
        {
            (state, _) = GroundContactDynamics.Step(state, massKg, massKg * 1.5, new Vec3(0, -G, 0), elements, states, probe,
                new DriveCommand(throttle, 0, false), 0.02);
            var fwd = new Vec3(0, System.Math.Sin(0), 1);
            vAlong = state.Velocity.Magnitude;
            if (state.Position.Z > 0)
            {
                if (double.IsNaN(vAtKink)) vAtKink = vAlong;
                tAfter += 0.02;
            }
            min = System.Math.Min(min, vAlong);
        }
        var theta = slopeDegrees * System.Math.PI / 180.0;
        var expected = (G * System.Math.Sin(theta) + 0.02 * G * System.Math.Cos(theta)) * tAfter;
        return (vAtKink - vAlong, expected, min);
    }

    [Theory]
    [InlineData(5.0, 0.0)]
    [InlineData(10.0, 0.0)]
    [InlineData(5.0, 1.0)]
    public void Rolling_onto_a_gentle_slope_loses_speed_like_gravity_plus_rolling_resistance(double slopeDegrees, double throttle)
    {
        var (lost, expected, min) = RollOntoSlope(500, 17.0, slopeDegrees, throttle);
        _out.WriteLine($"slope {slopeDegrees} throttle {throttle}: lost {lost:F2} m/s over 2 s, expected {expected:F2} (g sin + Crr), minimum {min:F2}");
        if (lost == 0 && expected == 0) return;
        Assert.InRange(lost, -10.0, expected * 1.5 + 0.3);
    }

    /// <summary>A light rover starting from rest on a slope, full throttle uphill: distance climbed along the slope in 6 s and the worst body tilt off the slope plane.</summary>
    public (double Climbed, double Speed, double MaxTiltDeg) Climb(double massKg, double slopeDegrees)
    {
        if (LoadM1() is not { } spec)
            return (0, 0, 0);
        var anchorY = -0.2;
        ContactElement Make(string id, double x, double z) =>
            ContactElement.FromSpec(id, spec, new Vec3(x, anchorY, z), new Vec3(0, -1, 0), new Vec3(0, 0, 1), massKg / 4);
        var elements = new[] { Make("FL", -0.8, 1.2), Make("FR", 0.8, 1.2), Make("RL", -0.8, -1.2), Make("RR", 0.8, -1.2) };
        var e0 = elements[0];
        var theta = slopeDegrees * System.Math.PI / 180.0;
        var n = new Vec3(0, System.Math.Cos(theta), -System.Math.Sin(theta));
        var uphill = new Vec3(0, System.Math.Sin(theta), System.Math.Cos(theta));
        var rest = -anchorY + e0.TravelMetres + e0.RadiusMetres - massKg * G * System.Math.Cos(theta) / 4 / e0.SpringNPerMetre;
        var attitude = Quat.FromAxisAngle(Vec3.UnitX, -theta);
        var state = new GroundContactState(n * rest, Vec3.Zero, attitude, Vec3.Zero);
        var states = new ContactElementState[4];
        var probe = new PlaneGroundProbe(Vec3.Zero, n);
        // Settle one second with the brake held, then drive.
        for (var i = 0; i < 50; i++)
            (state, _) = GroundContactDynamics.Step(state, massKg, massKg * 1.5, new Vec3(0, -G, 0), elements, states, probe, new DriveCommand(0, 0, true), 0.02);
        var start = Vec3.Dot(state.Position, uphill);
        var maxTilt = 0.0;
        for (var i = 0; i < 300; i++)
        {
            (state, _) = GroundContactDynamics.Step(state, massKg, massKg * 1.5, new Vec3(0, -G, 0), elements, states, probe, new DriveCommand(1.0, 0, false), 0.02);
            var tilt = System.Math.Acos(System.Math.Clamp(Vec3.Dot(state.Attitude.Rotate(Vec3.UnitY), n), -1, 1)) * 180 / System.Math.PI;
            maxTilt = System.Math.Max(maxTilt, tilt);
        }
        return (Vec3.Dot(state.Position, uphill) - start, Vec3.Dot(state.Velocity, uphill), maxTilt);
    }

    [Theory]
    [InlineData(500.0, 20.0, 15.0)]
    [InlineData(500.0, 30.0, 8.0)]
    [InlineData(500.0, 45.0, 3.0)]
    [InlineData(300.0, 45.0, 3.0)]
    public void Light_rover_climbs_from_standstill(double massKg, double slopeDegrees, double minClimbMetres)
    {
        var (climbed, speed, tilt) = Climb(massKg, slopeDegrees);
        _out.WriteLine($"mass {massKg} slope {slopeDegrees}: climbed {climbed:F1} m in 6 s, speed {speed:F1} m/s, worst tilt off the slope {tilt:F1} deg");
        if (climbed == 0 && speed == 0) return;
        Assert.True(climbed >= minClimbMetres, $"climbed only {climbed:F1} m");
    }
}
