// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 607: a wheeled craft its crew left on EVA keeps full wheel physics (suspension, slopes, brakes) while the person is within about 200 m, and hands over to plan 586's slide beyond.</summary>
[Trait("Tier", "Install")]
public class LeftCraftWheels607Tests
{
    private readonly ITestOutputHelper _out;
    public LeftCraftWheels607Tests(ITestOutputHelper o) => _out = o;

    private static DemoFreePlaySession? Landed(string craftFile, double lat, double lon)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, CraftPath = Path.Combine(root, "Ships", craftFile), Data = SharedElevation.Data(root), ElevationCatalog = SharedElevation.Get(root), AltitudeMetres = 100_000,
        });
        var session = result.Session;
        var moon = session.DebugBodies().First(b => b.ParentId == result.BodyId).Id;
        Assert.True(session.DebugLandOnSurface(moon, lat, lon, out var message), message);
        for (var i = 0; i < 300; i++)
            session.Step(0.02, warpRate: 1.0);
        Assert.True(session.IsLanded);
        return session;
    }

    private static int CraftIndex(DemoFreePlaySession s) => Enumerable.Range(0, s.World.Vessels.Count).First(i => s.World.Vessels[i].Kind == VesselKind.Craft);

    private static Vec3 BodyFixedPosition(DemoFreePlaySession s, int index)
    {
        var body = s.World.Bodies.First(b => b.Id == s.World.Vessels[index].Vessel.DominantBodyId);
        var v = s.World.Vessels[index].Vessel;
        return BodyFixedFrame.FromInertial(v.RelativeState(body.Mu).Position, body.RotationAngleAt(v.UniversalTime));
    }

    private static double Height(DemoFreePlaySession s, int index)
    {
        var body = s.World.Bodies.First(b => b.Id == s.World.Vessels[index].Vessel.DominantBodyId);
        var v = s.World.Vessels[index].Vessel;
        var bf = BodyFixedFrame.FromInertial(v.RelativeState(body.Mu).Position, body.RotationAngleAt(v.UniversalTime));
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(bf);
        return bf.Magnitude - Periapsis.Sim.Bodies.SurfaceQuery.ContactRadius(body, s.ElevationSampler, lat, lon);
    }

    private static void Walk(DemoFreePlaySession s, double metres)
    {
        Assert.True(s.TryPrimaryPhys(out var phys, out var body));
        var up = phys.Position.Normalized;
        var along = Vec3.Cross(up, Vec3.UnitZ).Normalized;
        var angle = metres / phys.Position.Magnitude;
        var position = (up * System.Math.Cos(angle) + along * System.Math.Sin(angle)) * phys.Position.Magnitude;
        s.SetPrimaryPhysicsOnGround(phys with { Position = position, Velocity = BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod) });
    }

    private (DemoFreePlaySession Session, int Craft)? Left(bool brake, double lat = 10.0, double lon = 20.0)
    {
        var s = Landed("SPH/Prospector Rover.craft", lat, lon);
        if (s == null)
            return null;
        s.BrakeLatched = brake;
        var crew = s.PrimaryCrew.Values.SelectMany(n => n).First();
        Assert.Null(s.GoEva(crew));
        return (s, CraftIndex(s));
    }

    [InstallFact]
    public void A_rover_left_parked_on_a_slope_with_its_brakes_on_stays_put()
    {
        if (Left(brake: true) is not { } left)
            return;
        var (s, craft) = left;
        Assert.True(s.IsLeftCraftOnWheels(craft));
        var p0 = BodyFixedPosition(s, craft);
        for (var i = 0; i < 1500; i++) // 30 s
            s.Step(0.02);
        var moved = (BodyFixedPosition(s, craft) - p0).Magnitude;
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "braked rover moved {0:F4} m in 30 s, wheels on the ground {1}", moved, s.LeftCraftContacts(craft).Count(c => c.InContact)));
        Assert.True(s.IsLeftCraftOnWheels(craft));
        Assert.True(s.LeftCraftContacts(craft).Any(c => c.InContact), "no wheel carries the craft");
        Assert.True(moved < 0.15, $"the braked rover crept {moved:F3} m");
    }

    [InstallFact]
    public void An_unbraked_rover_rolls_like_the_active_one_does()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return;
        // The same rover, the same slope, no brake: once driven by a person (control stays), once left behind.
        var active = Landed("SPH/Prospector Rover.craft", 10.0, 20.0)!;
        active.BrakeLatched = false;
        var a0 = BodyFixedPosition(active, 0);
        for (var i = 0; i < 1500; i++)
            active.Step(0.02);
        var activeMoved = (BodyFixedPosition(active, 0) - a0).Magnitude;

        var (s, craft) = Left(brake: false)!.Value;
        Assert.True(s.IsLeftCraftOnWheels(craft));
        var p0 = BodyFixedPosition(s, craft);
        for (var i = 0; i < 1500; i++)
            s.Step(0.02);
        var leftMoved = (BodyFixedPosition(s, craft) - p0).Magnitude;
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "unbraked rover over 30 s: controlled moved {0:F3} m, left behind moved {1:F3} m", activeMoved, leftMoved));
        Assert.True(s.IsLeftCraftOnWheels(craft));
        Assert.InRange(leftMoved, activeMoved * 0.7 - 0.2, activeMoved * 1.3 + 0.2);
    }

    [InstallFact]
    public void Crossing_200_m_hands_over_to_the_slide_and_back_without_a_jump()
    {
        if (Left(brake: false, 10.0, 20.0) is not { } left)
            return;
        var (s, craft) = left;
        for (var i = 0; i < 250; i++)
            s.Step(0.02);
        Assert.True(s.IsLeftCraftOnWheels(craft));
        var heightOnWheels = Height(s, craft);

        // The person goes 230 m off: the craft leaves the wheel physics. It keeps its height, and its speed is what the wheels gave it.
        double SpeedOf()
        {
            var body = s.World.Bodies.First(b => b.Id == s.World.Vessels[craft].Vessel.DominantBodyId);
            var rel = s.World.Vessels[craft].Vessel.RelativeState(body.Mu);
            return (rel.Velocity - BodyFixedFrame.SurfaceVelocity(rel.Position, body.RotationPeriod)).Magnitude;
        }
        var speedOnWheels = SpeedOf();
        Assert.True(speedOnWheels > 0.2, $"the unbraked rover should be rolling on this slope ({speedOnWheels:F3} m/s)");
        Walk(s, 230.0);
        s.Step(0.02);
        var speedAfterHandOver = SpeedOf();
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "hand-over speed {0:F3} m/s -> {1:F3} m/s", speedOnWheels, speedAfterHandOver));
        Assert.InRange(speedAfterHandOver, speedOnWheels - 0.1, speedOnWheels + 0.1);
        var before = BodyFixedPosition(s, craft);
        var worstJump = 0.0;
        var lastHeight = heightOnWheels;
        for (var i = 0; i < 100; i++)
        {
            s.Step(0.02);
            var h = Height(s, craft);
            worstJump = System.Math.Max(worstJump, System.Math.Abs(h - lastHeight));
            lastHeight = h;
        }
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "far: on wheels {0}, rolling {1}, height on wheels {2:F3} m, after {3:F3} m, worst step change {4:F4} m, moved {5:F3} m",
            s.IsLeftCraftOnWheels(craft), s.IsRolling(craft), heightOnWheels, lastHeight, worstJump, (BodyFixedPosition(s, craft) - before).Magnitude));
        Assert.False(s.IsLeftCraftOnWheels(craft));
        Assert.True(worstJump < 0.1, $"the craft jumped {worstJump:F3} m at the hand-over");
        Assert.InRange(lastHeight - heightOnWheels, -0.1, 0.1);

        // The person comes back: the wheels take it again from where it stands.
        Walk(s, -230.0);
        for (var i = 0; i < 250; i++)
        {
            s.Step(0.02);
            worstJump = System.Math.Max(worstJump, System.Math.Abs(Height(s, craft) - lastHeight));
            lastHeight = Height(s, craft);
        }
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "back: on wheels {0}, held {1}, height {2:F3} m, worst step change {3:F4} m", s.IsLeftCraftOnWheels(craft), s.World.Vessels[craft].LandedBodyFixed is not null, lastHeight, worstJump));
        Assert.True(worstJump < 0.1, $"the craft jumped {worstJump:F3} m when the wheels took it back");
        Assert.InRange(lastHeight - heightOnWheels, -0.15, 0.15);
    }

    [InstallTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Boarding_after_wheel_physics_or_the_slide_does_not_jump(bool brake, bool farAway)
    {
        if (Left(brake) is not { } left)
            return;
        var (s, craft) = left;
        Assert.True(s.TryPrimaryPhys(out var person0, out var body0));
        var offsetFromCraft = BodyFixedFrame.FromInertial(person0.Position, body0.RotationAngleAt(person0.UniversalTime)) - BodyFixedPosition(s, craft);
        for (var i = 0; i < 250; i++)
            s.Step(0.02);
        var heightBefore = Height(s, craft);
        if (farAway)
        {
            Walk(s, 400.0); // past the slide's range: the craft is held where it stands
            for (var i = 0; i < 100; i++)
                s.Step(0.02);
            Assert.NotNull(s.World.Vessels[craft].LandedBodyFixed);
            Walk(s, -400.0);
            for (var i = 0; i < 100; i++)
                s.Step(0.02);
        }
        // The person steps back to the craft (it may have rolled away from where they stood).
        Assert.True(s.TryPrimaryPhys(out var person, out var personBody));
        var beside = BodyFixedFrame.ToInertial(BodyFixedPosition(s, craft) + offsetFromCraft, personBody.RotationAngleAt(person.UniversalTime));
        s.SetPrimaryPhysicsOnGround(person with { Position = beside, Velocity = BodyFixedFrame.SurfaceVelocity(beside, personBody.RotationPeriod) });
        Assert.Null(s.Board());
        double minH = double.MaxValue, maxH = double.MinValue, peakV = 0;
        for (var i = 0; i < 300; i++)
        {
            s.Step(0.02);
            Assert.True(s.TryPrimaryPhys(out var phys, out var body));
            var rel = phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
            peakV = System.Math.Max(peakV, System.Math.Abs(Vec3.Dot(rel, phys.Position.Normalized)));
            s.TryGetPrimaryContactRadius(out var contact);
            var h = phys.Position.Magnitude - contact;
            minH = System.Math.Min(minH, h);
            maxH = System.Math.Max(maxH, h);
        }
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "brake {0}, far {1}: height before {2:F3}, after {3:F3}..{4:F3} m, peak vertical speed {5:F3} m/s", brake, farAway, heightBefore, minH, maxH, peakV));
        Assert.True(peakV < 0.3, $"vertical speed {peakV:F3} m/s after boarding");
        Assert.InRange(maxH - heightBefore, -0.15, 0.15);
        Assert.InRange(minH - heightBefore, -0.15, 0.15);
    }
}
