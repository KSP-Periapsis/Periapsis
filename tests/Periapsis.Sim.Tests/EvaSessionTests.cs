using System.IO;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 071b Verification: control switching, going outside, walking, boarding and flags, through the
/// session on a bare sphere (no elevation sampler: the ground is the sphere).
/// </summary>
public class EvaSessionTests
{
    private const double Radius = 600_000.0;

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

    private const string PodPart = """

        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
            CrewCapacity = 1
        }
        """;

    private const string PodCraft = """
        ship = Test Pod
        version = periapsis-test
        type = VAB
        description = One-seat pod (not stock), for plan 071b.

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
        }
        """;

    private static DemoFreePlaySession CreatePodOnTheGround()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-eva-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, PodCraft);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        var position = new Vec3(Radius + 1.5, 0, 0);
        session.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600),
            session.UniversalTime, session.PrimaryInventory?.TotalMassKg ?? 800));
        session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        Run(session, 3.0);
        return session;
    }

    private static void Run(DemoFreePlaySession session, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            session.Step(0.02);
    }

    private static double Altitude(DemoFreePlaySession session)
    {
        session.TryPrimaryPhys(out var phys, out _);
        return phys.Position.Magnitude - Radius;
    }

    [Fact]
    public void World_MoveToFront_KeepsEveryStateVector_AndTheCount()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2, bodiesConfigText: BodyText);
        var world = session.World;
        var first = world.Vessels[0];
        world.AddVessel(first with { Kind = VesselKind.Eva });
        world.AddVessel(first with { Kind = VesselKind.Flag });
        var before = world.Vessels.Select(v => (v.Kind, v.Vessel.UniversalTime)).ToList();

        world.MoveToFront(2, out var remap);

        Assert.Equal(3, world.Vessels.Count);
        Assert.Equal(VesselKind.Flag, world.Vessels[0].Kind);
        Assert.Equal(VesselKind.Craft, world.Vessels[1].Kind);
        Assert.Equal(VesselKind.Eva, world.Vessels[2].Kind);
        Assert.Equal(0, remap(2));
        Assert.Equal(1, remap(0));
        Assert.Equal(2, remap(1));
        for (var i = 0; i < 3; i++)
            Assert.Equal(before[i].UniversalTime, world.Vessels[remap(i)].Vessel.UniversalTime);
    }

    [Fact]
    public void Pod_IsCrewed_AtLaunch()
    {
        var session = CreatePodOnTheGround();
        var crew = session.PrimaryCrew;
        Assert.Single(crew);
        var name = crew.Values.Single().Single();
        Assert.Equal(CrewStatus.Assigned, session.Roster.Find(name)!.Status);
        Assert.Equal(CrewRole.Pilot, session.Roster.Find(name)!.Role);
    }

    [Fact]
    public void GoEva_ThenBoard_RoundTrip()
    {
        var session = CreatePodOnTheGround();
        Assert.True(session.IsLanded);
        var name = session.PrimaryCrew.Values.Single().Single();

        Assert.Null(session.GoEva(name));
        Assert.Equal(2, session.VesselCount);
        Assert.Equal(VesselKind.Eva, session.PrimaryKind);
        Assert.Equal(CrewStatus.Eva, session.Roster.Find(name)!.Status);
        Assert.Null(session.World.Vessels[1].Crew);
        Assert.NotNull(session.World.Vessels[1].LandedBodyFixed); // the pod is held where it stood

        Run(session, 1.0);
        Assert.True(session.EvaOnGround);
        Assert.InRange(Altitude(session), EvaMotion.RadiusMetres - 0.01, EvaMotion.RadiusMetres + 0.01);

        Assert.Null(session.Board());
        Assert.Equal(1, session.VesselCount);
        Assert.Equal(VesselKind.Craft, session.PrimaryKind);
        Assert.Equal(new[] { name }, session.PrimaryCrew.Values.Single());
        Assert.Equal(CrewStatus.Assigned, session.Roster.Find(name)!.Status);
    }

    [Fact]
    public void Walk_Forward_MovesSpeedTimesTime_AtConstantHeight_AndBoardingIsRefusedFarAway()
    {
        var session = CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        Run(session, 1.0);
        session.TryPrimaryPhys(out var start, out _);

        session.SetEvaInputOverride(new EvaInput(Forward: 1), 250);
        Run(session, 5.0);
        session.TryPrimaryPhys(out var end, out _);
        // Over 5 s the ground rotates under an inertial comparison; compare body-fixed positions.
        var body = session.World.Bodies.First(b => b.Id == 2);
        var a = BodyFixedFrame.FromInertial(start.Position, body.RotationAngleAt(start.UniversalTime));
        var b = BodyFixedFrame.FromInertial(end.Position, body.RotationAngleAt(end.UniversalTime));
        Assert.InRange((b - a).Magnitude, EvaMotion.WalkSpeedMetresPerSecond * 5 * 0.98, EvaMotion.WalkSpeedMetresPerSecond * 5 * 1.02);
        Assert.InRange(Altitude(session), EvaMotion.RadiusMetres - 0.01, EvaMotion.RadiusMetres + 0.01);

        Assert.NotNull(session.Board());
        Assert.Equal(VesselKind.Eva, session.PrimaryKind);
    }

    [Fact]
    public void PlantFlag_IsHeld_NotControllable_AndSurvivesASave()
    {
        var session = CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        Run(session, 1.0);
        Assert.Null(session.PlantFlag("First"));
        var flagIndex = session.VesselCount - 1;
        var flag = session.World.Vessels[flagIndex];
        Assert.Equal(VesselKind.Flag, flag.Kind);
        Assert.NotNull(flag.LandedBodyFixed);
        Assert.Equal(name, flag.FlagPlanter);
        Assert.NotNull(session.SwitchControlTo(flagIndex));

        Run(session, 2.0);
        Assert.Equal(flag.LandedBodyFixed, session.World.Vessels[flagIndex].LandedBodyFixed);

        var text = session.World.ToFlightSaveText();
        var loaded = World.World.FromFlightSave(text, session.World.Bodies);
        var loadedFlag = loaded.Vessels.Single(v => v.Kind == VesselKind.Flag);
        Assert.Equal(name, loadedFlag.FlagPlanter);
        Assert.NotNull(loadedFlag.LandedBodyFixed);
        Assert.True((loadedFlag.LandedBodyFixed!.Value - flag.LandedBodyFixed!.Value).Magnitude < 0.01);
        var loadedEva = loaded.Vessels.Single(v => v.Kind == VesselKind.Eva);
        Assert.Equal(new[] { name }, loadedEva.Crew!.Values.Single());
    }

    [Fact]
    public void SwitchControl_ToTheHeldPod_AndBack_KeepsBothWhereTheyWere()
    {
        var session = CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        Run(session, 1.0);
        session.TryPrimaryPhys(out var eva, out var body);
        var evaFixed = BodyFixedFrame.FromInertial(eva.Position, body.RotationAngleAt(eva.UniversalTime));

        Assert.Null(session.SwitchControlTo(1));
        Assert.Equal(VesselKind.Craft, session.PrimaryKind);
        Run(session, 1.0);
        Assert.InRange(Altitude(session), 0.0, 3.0);
        var heldEva = session.World.Vessels.Single(v => v.Kind == VesselKind.Eva);
        Assert.NotNull(heldEva.LandedBodyFixed);
        Assert.True((heldEva.LandedBodyFixed!.Value - evaFixed).Magnitude < 0.05);

        Assert.Null(session.SwitchControlTo(session.World.Vessels.ToList().FindIndex(v => v.Kind == VesselKind.Eva)));
        Assert.Equal(VesselKind.Eva, session.PrimaryKind);
        Run(session, 0.5);
        Assert.InRange(Altitude(session), EvaMotion.RadiusMetres - 0.02, EvaMotion.RadiusMetres + 0.02);
    }
}
