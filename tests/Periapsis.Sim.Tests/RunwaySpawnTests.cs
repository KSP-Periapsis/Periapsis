using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// A craft launched from the spaceplane hangar starts on the runway, lying level along the strip
/// — not stood on its tail on the launch pad. These pin the three things that differ from a pad
/// spawn: where it is, which way it points, and that the pad's raised deck does not claim it.
/// </summary>
public class RunwaySpawnTests
{
    private const string BodiesText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
        }
        """;

    private static DemoFreePlaySession CreateSession(
        Vec3? surfaceSpawnBodyFixed = null,
        Vec3? surfaceSpawnNose = null)
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var dir = Path.Combine(Path.GetTempPath(), "periapsis-runway-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "test-craft.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);

        return DemoFreePlaySession.Create(
            bodyId: 2,
            bodiesConfigText: BodiesText,
            spawnOnPad: true,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            surfaceSpawnBodyFixed: surfaceSpawnBodyFixed,
            surfaceSpawnNoseBodyFixed: surfaceSpawnNose);
    }

    /// <summary>A point on the surface well clear of the pad, with a heading along the strip.</summary>
    private static (Vec3 Position, Vec3 Nose) RunwayFixture(DemoFreePlaySession padSession)
    {
        var pad = padSession.PadBodyFixedPosition;
        var radialOut = pad.Normalized;

        // Any direction perpendicular to radial-out is a level heading; pick one deterministically
        // and step a kilometre along it, staying at the pad's radius.
        var east = Vec3.Cross(Vec3.UnitY, radialOut);
        east = east.SqrMagnitude > 1e-12 ? east.Normalized : Vec3.Cross(Vec3.UnitZ, radialOut).Normalized;
        var displaced = pad + east * 1000.0;
        return (displaced.Normalized * pad.Magnitude, east);
    }

    [Fact]
    public void PadSpawn_standsTheCraftOnItsTail()
    {
        // Control: the existing behaviour this must not disturb. Nose (body +Z) radial-out.
        var session = CreateSession();
        var phys = session.PrimaryPhysics;
        Assert.NotNull(phys);

        var nose = session.EffectiveAttitude.Rotate(Vec3.UnitZ).Normalized;
        var radialOut = phys!.Value.Position.Normalized;
        Assert.True(Vec3.Dot(nose, radialOut) > 0.999,
            $"pad spawn should point the nose radially out, got dot={Vec3.Dot(nose, radialOut):F4}");
    }

    [Fact]
    public void RunwaySpawn_laysTheCraftLevelAlongTheStrip()
    {
        var pad = CreateSession();
        var (position, nose) = RunwayFixture(pad);

        var session = CreateSession(position, nose);
        var phys = session.PrimaryPhysics;
        Assert.NotNull(phys);

        var radialOut = phys!.Value.Position.Normalized;
        var noseWorld = session.EffectiveAttitude.Rotate(Vec3.UnitZ).Normalized;

        // Level: the nose has no radial component to speak of.
        Assert.True(System.Math.Abs(Vec3.Dot(noseWorld, radialOut)) < 1e-6,
            $"runway spawn should be level, got radial component {Vec3.Dot(noseWorld, radialOut):E3}");

        // And pointing along the strip we asked for.
        Assert.True(Vec3.Dot(noseWorld, nose.Normalized) > 0.999,
            $"runway spawn should face along the strip, got dot={Vec3.Dot(noseWorld, nose.Normalized):F4}");

        // Wheels-down, not rolled: the craft's own up is radial-out.
        var up = session.EffectiveAttitude.Rotate(Vec3.UnitY).Normalized;
        Assert.True(Vec3.Dot(up, radialOut) > 0.999,
            $"runway spawn should sit upright, got dot={Vec3.Dot(up, radialOut):F4}");
    }

    [Fact]
    public void RunwaySpawn_placesTheCraftAtTheRequestedPointNotThePad()
    {
        var pad = CreateSession();
        var (position, nose) = RunwayFixture(pad);

        var session = CreateSession(position, nose);
        var phys = session.PrimaryPhysics;
        Assert.NotNull(phys);

        // Spawned where asked (a kilometre from the pad), not dragged back to it.
        var distanceFromPad = (BodyFixedOf(session, phys!.Value) - session.PadBodyFixedPosition).Magnitude;
        Assert.True(distanceFromPad > 900,
            $"runway spawn should sit clear of the pad, got {distanceFromPad:F1} m");
    }

    [Fact]
    public void RunwaySpawn_isNotHeldUpByThePadDeck()
    {
        var pad = CreateSession();
        var (position, nose) = RunwayFixture(pad);
        var session = CreateSession(position, nose);

        // The pad deck is a raised 10 m-footprint slab at the pad. A craft on the runway is held
        // by the terrain, which is also the path wheels need — IsRestingOnPad must not claim it.
        Assert.False(session.IsRestingOnPad,
            "a runway spawn must not report resting on the pad deck");
    }

    [Fact]
    public void RunwayAndPad_sitOnTheSameRaisedSpaceCentrePlatform()
    {
        // The space centre is drawn on a platform ~24.8 m above the sampled-terrain datum:
        // SpaceCenterController anchors the site so the LaunchPad_spawn marker, at site-frame
        // y = 24.835, lands on PadBodyFixedPosition = terrain + 24.835, which pins site y = 0 to
        // the terrain. A runway spawn measured from the terrain instead of from the platform put
        // the craft ~23 m underground. Both heights must therefore be platform-relative and
        // within a metre or so of each other.
        var delta = System.Math.Abs(
            DemoFreePlaySession.StockRunwayHeightAbovePlateauMetres
            - DemoFreePlaySession.StockPadHeightAbovePlateauMetres);

        Assert.True(delta < 1.0,
            "runway and pad heights are both measured from the space centre's platform datum, so "
            + $"they must agree to within about a metre; got {delta:F3} m apart. If this fails, "
            + "check whether one of them was measured from sampled terrain by mistake.");
    }

    [Fact]
    public void PadSpawn_stillReportsRestingOnThePad()
    {
        var session = CreateSession();
        Assert.True(session.IsRestingOnPad,
            "the ordinary pad spawn must keep its deck behaviour");
    }

    private static Vec3 BodyFixedOf(DemoFreePlaySession session, Periapsis.Sim.Physics.PhysicsState phys)
    {
        var body = session.World.Bodies.First(b => b.Id == phys.DominantBodyId);
        return Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(
            phys.Position, body.RotationAngleAt(session.UniversalTime));
    }
}
