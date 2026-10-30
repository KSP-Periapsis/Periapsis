// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 323: a person walking on the ground meets the landed craft where it is drawn (the part boxes of the craft as built), from every side.</summary>
[Trait("Tier", "Install")]
public class EvaVesselCollision323Tests
{
    private readonly ITestOutputHelper _out;
    public EvaVesselCollision323Tests(ITestOutputHelper o) => _out = o;

    private const string PodCraft = """
        ship = eva collide pod
        version = Periapsis 0.1
        type = VAB
        rot = 0,0,0,1
        PART
        {
        	part = mk1pod_v2_1
        	pos = 0,0,0
        	rot = 0,0,0,1
        	istg = -1
        	dstg = 0
        	sqor = -1
        }
        """;

    private static readonly int BodyId = StockBodyConfigGenerator.GetBodyId("Kerbin");

    /// <summary>
    /// The person walks at the landed pod from four sides (90 degrees apart, 5 m out) and must stop at the pod's drawn hull (its part boxes, the
    /// shape the heads draw the craft by) with their own radius left, within 0.2 m, at 50 and at 60 frames a second. Before the fix: the pod's rails record was
    /// one step old (175 m/s of ground speed = 3.5 m at 50 Hz), so the walkers stopped 2.1 m from where the record said it was, two of the four walked
    /// straight through the drawn pod, and the person was a 1 m sphere against the pod's 1.14 m bounding sphere.
    /// </summary>
    [InstallTheory]
    [InlineData(0.02)]
    [InlineData(1.0 / 60.0)]
    public void Person_walking_at_a_landed_pod_stops_at_the_drawn_hull_from_every_side(double dt)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var bodiesText = InstallCache.StockBodiesText(dataDir);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-eva323-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var craftPath = Path.Combine(dir, "pod.craft");
            File.WriteAllText(craftPath, PodCraft);
            var set = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
            var s = DemoFreePlaySession.Create(
                bodyId: BodyId, bodiesConfigText: bodiesText, spawnOnPad: false,
                externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
                physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")), dragCubes: set);
            var body = s.World.Bodies.First(b => b.Id == BodyId);
            var radius = body.EquatorialRadius!.Value;
            var position = new Vec3(radius + 1.2, 0, 0);
            s.SetPrimaryPhysics(new PhysicsState(BodyId, position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod), s.UniversalTime, 800));
            s.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
            for (var i = 0; i < 150; i++) s.Step(0.02);
            s.EvaStartsOnLadder = false; /* plan 428: plain hatch exit */ Assert.Null(s.GoEva(s.PrimaryCrew.Values.Single().Single()));
            for (var i = 0; i < 50; i++) s.Step(0.02);

            var pod = s.World.Vessels[1];
            Assert.NotNull(pod.LandedBodyFixed);
            var podBf = pod.LandedBodyFixed!.Value;
            var cubes = Periapsis.Sim.Aero.VesselAeroSampler.ResolveByPartName(set);
            var extents = cubes.ToDictionary(kv => kv.Key, kv => kv.Value.Cubes[0]);
            var boxes = VesselCollisionShape.PartBoxes(pod.AssemblyParts, extents, pod.Attitude ?? Quat.Identity);
            Assert.NotEmpty(boxes);
            s.TryPrimaryPhys(out var person0, out _);
            var up = podBf.Normalized;
            var e1 = Vec3.Cross(up, Vec3.UnitZ).Normalized;
            var e2 = Vec3.Cross(up, e1).Normalized;
            for (var k = 0; k < 4; k++)
            {
                var angle = k * System.Math.PI / 2;
                var direction = e1 * System.Math.Cos(angle) + e2 * System.Math.Sin(angle);
                var start = (podBf + direction * 5.0).Normalized * (radius + EvaMotion.RadiusMetres);
                var th = body.RotationAngleAt(s.UniversalTime);
                var startInertial = BodyFixedFrame.ToInertial(start, th);
                var upHere = start.Normalized;
                var baseAttitude = EvaMotion.AlignUp(Quat.Identity, upHere);
                var facing = baseAttitude;
                var bestDot = -2.0;
                for (var d = 0; d < 720; d++)
                {
                    var q = (Quat.FromAxisAngle(upHere, d * System.Math.PI / 360) * baseAttitude).Normalized;
                    var dot = Vec3.Dot(q.Rotate(Vec3.UnitZ), direction * -1);
                    if (dot > bestDot) { bestDot = dot; facing = q; }
                }
                s.SetPrimaryPhysics(new PhysicsState(BodyId, startInertial, BodyFixedFrame.SurfaceVelocity(startInertial, body.RotationPeriod), s.UniversalTime, person0.Mass));
                s.SetPrimaryAttitude((Quat.FromAxisAngle(Vec3.UnitZ, th) * facing).Normalized);
                var steps = (int)(10.0 / dt);
                for (var i = 0; i < steps; i++)
                {
                    s.SetEvaInputOverride(new EvaInput(Forward: 1), 2);
                    s.Step(dt);
                }
                s.TryPrimaryPhys(out var p, out _);
                var offset = BodyFixedFrame.FromInertial(p.Position, body.RotationAngleAt(s.UniversalTime)) - podBf;
                var along = Vec3.Dot(offset, direction);
                // The hull's reach along the approach direction (boxes are centre-relative in the vessel frame carried into the world; the ground is flat to a millimetre here).
                var hull = 0.0;
                foreach (var b in boxes)
                {
                    var reach = Vec3.Dot(b.Box.Centre, direction)
                        + System.Math.Abs(Vec3.Dot(b.Box.AxisX, direction)) * b.Box.HalfExtents.X
                        + System.Math.Abs(Vec3.Dot(b.Box.AxisY, direction)) * b.Box.HalfExtents.Y
                        + System.Math.Abs(Vec3.Dot(b.Box.AxisZ, direction)) * b.Box.HalfExtents.Z;
                    hull = System.Math.Max(hull, reach);
                }
                _out.WriteLine($"dt={dt:F4} direction {k}: stopped {along:F3} m from the pod centre along the approach, hull edge {hull:F3} m, person radius {EvaMotion.RadiusMetres} m");
                Assert.InRange(along, hull + EvaMotion.RadiusMetres - 0.2, hull + EvaMotion.RadiusMetres + 0.2);
            }
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Plan 323: the board key's rule is readable without acting (the flight screen's prompt), and the part window of the landed pod offers Board to a person standing beside it, disabled with the reason when out of reach.</summary>
    [InstallFact]
    public void A_person_beside_the_pod_can_board_it_from_the_part_window_and_the_prompt_rule_agrees()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        Assert.Null(session.GoEva(session.PrimaryCrew.Values.Single().Single()));
        for (var i = 0; i < 50; i++) session.Step(0.02);
        var partId = session.World.Vessels[1].AssemblyParts![0].PartInstanceId;

        Assert.Null(session.WhyCannotBoard());
        var board = session.GetAvailableActions(1, partId).Single(a => a.ActionId == DemoFreePlaySession.ActionBoard);
        Assert.True(board.Enabled);

        // Walk away: out of reach, the prompt rule and the window both say why.
        session.SetEvaInputOverride(new EvaInput(Forward: -1), 600);
        for (var i = 0; i < 600; i++) session.Step(0.02);
        Assert.NotNull(session.WhyCannotBoard());
        var far = session.GetAvailableActions(1, partId).Single(a => a.ActionId == DemoFreePlaySession.ActionBoard);
        Assert.False(far.Enabled);
        Assert.NotNull(far.DisabledReason);
        Assert.NotNull(session.ExecuteAction(1, partId, DemoFreePlaySession.ActionBoard));

        // Back beside it: the window's button boards.
        session.SetEvaInputOverride(new EvaInput(Forward: 1), 600);
        for (var i = 0; i < 600; i++) session.Step(0.02);
        Assert.Null(session.ExecuteAction(1, partId, DemoFreePlaySession.ActionBoard));
        Assert.Equal(Periapsis.Sim.World.VesselKind.Craft, session.PrimaryKind);
    }

    /// <summary>Hand values: a sphere against one 2 x 2 x 2 box centred at the origin. A miss is no contact; from the side it is pushed to the face plus its radius; from inside it leaves by the nearest face.</summary>
    [InstallFact]
    public void Sphere_against_a_box_stops_at_the_face_and_leaves_by_the_nearest_face()
    {
        var box = new PartBox("b", new OrientedBox(Vec3.Zero, Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(1, 1, 1)));
        var held = new PhysicsState(2, Vec3.Zero, Vec3.Zero, 0, 1e9);
        PhysicsState Person(Vec3 at) => new(2, at, Vec3.Zero, 0, 100);

        Assert.False(VesselPartCollision.TrySphereAgainstBoxes(Person(new Vec3(2.0, 0, 0)), 0.35, held, new[] { box }, null, out _, out _, out _, out _));
        Assert.True(VesselPartCollision.TrySphereAgainstBoxes(Person(new Vec3(1.25, 0, 0)), 0.35, held, new[] { box }, null, out var push, out _, out _, out _));
        Assert.InRange(push.X, 0.0999, 0.1001);
        Assert.InRange(System.Math.Abs(push.Y) + System.Math.Abs(push.Z), 0.0, 1e-9);
        Assert.True(VesselPartCollision.TrySphereAgainstBoxes(Person(new Vec3(0.2, 0.9, 0.1)), 0.35, held, new[] { box }, null, out var inside, out _, out _, out _));
        Assert.InRange(inside.Y, 0.4499, 0.4501);
    }
}
