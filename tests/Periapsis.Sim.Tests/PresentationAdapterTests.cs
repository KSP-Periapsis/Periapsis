using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

public class PresentationAdapterTests
{
    const string TestBodies = """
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

    [Fact]
    public void CaptureFrame_has_bodies_and_vessel()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var frame = session.CaptureFrame();

        Assert.True(frame.Bodies.Count >= 1);
        Assert.True(frame.Vessels.Count >= 1);
    }

    [Fact]
    public void Primary_vessel_is_near_camera_origin()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var frame = session.CaptureFrame();
        var primary = frame.Vessels[0];

        Assert.True(primary.CameraLocalPosition.Magnitude < 1e-2f,
            $"expected near-origin vessel, got mag={primary.CameraLocalPosition.Magnitude}");
    }

    [Fact]
    public void Step_advances_universal_time_and_frame_ut()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        Assert.Equal(0, session.UniversalTime, precision: 9);

        session.Step(10.0);
        Assert.Equal(10.0, session.UniversalTime, precision: 6);

        var frame = session.CaptureFrame();
        Assert.Equal(session.UniversalTime, frame.UniversalTime, precision: 9);
        Assert.True(frame.Vessels[0].CameraLocalPosition.Magnitude < 1e-2f);
    }

    [Fact]
    public void Same_world_and_origin_yield_bit_identical_vessel_position()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var origin = SimPresentationAdapter.ResolvePrimaryVesselOrigin(session.World);
        var a = SimPresentationAdapter.Capture(session.World, origin);
        var b = SimPresentationAdapter.Capture(session.World, origin);

        Assert.Equal(a.Vessels[0].CameraLocalPosition.X, b.Vessels[0].CameraLocalPosition.X);
        Assert.Equal(a.Vessels[0].CameraLocalPosition.Y, b.Vessels[0].CameraLocalPosition.Y);
        Assert.Equal(a.Vessels[0].CameraLocalPosition.Z, b.Vessels[0].CameraLocalPosition.Z);

        var worldPos = SimPresentationAdapter.VesselInertialPosition(session.World, session.World.Vessels[0].Vessel);
        var f1 = CameraProjection.ProjectToCameraLocal(worldPos, origin);
        var f2 = CameraProjection.ProjectToCameraLocal(worldPos, origin);
        Assert.Equal(f1.X, f2.X);
        Assert.Equal(f1.Y, f2.Y);
        Assert.Equal(f1.Z, f2.Z);
    }

    [Fact]
    public void Body_radius_metres_populated_for_planet()
    {
        var session = DemoFreePlaySession.Create(bodiesConfigText: TestBodies, bodyId: 2);
        var frame = session.CaptureFrame();
        var planet = frame.Bodies.FirstOrDefault(b => b.Id == 2);
        Assert.True(planet.RadiusMetres > 0);
    }
}
