// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The impact cascade meets a part at its box, as the pad rest does (plan 095), not at its bounding sphere. A part whose
/// box is large and close to a cube (the Near Future deploying blanket arm: 12.9 x 14.4 x 13.7 m, its centre 4.2 m below
/// its origin) has a bounding sphere that reaches 4.6 m past its faces along the pad's up; the sphere met the pad before the
/// craft did and broke the arm on the pad.
/// </summary>
public sealed class DeployablePadRestTests
{
    // The arm's measured drag-cube box (the modded install, Near Future deploying blanket arm, stowed).
    private static readonly DragCube ArmCube = Cube(12.86, 14.43, 13.73, -1.21, -4.23, 0.10);

    // Up is the box's +Y side at identity attitude: the arm's lowest point is 4.23 m below its origin plus its half-height.
    private static readonly Vec3 Up = Vec3.UnitY;

    private static DragCube Cube(double x, double y, double z, double centreX, double centreY, double centreZ)
    {
        var faces = new DragCubeFace[6];
        for (var i = 0; i < faces.Length; i++)
            faces[i] = new DragCubeFace(1, 1, 1);
        return new DragCube("Default", faces, new Vec3d(centreX, centreY, centreZ), new Vec3d(x, y, z));
    }

    private static double Along(Vec3 point) => Vec3.Dot(point, Up);

    [Fact]
    public void The_arm_cascade_point_is_its_box_bottom_not_its_bounding_sphere_bottom()
    {
        var part = new CraftAssemblyPart("arm_id", "nfs-panel-deploying-blanket-arm-1", new Pose(Vec3.Zero, Quat.Identity), 1.525);

        var point = VesselCollisionShape.BoxLowestPoint(part, ArmCube, Vec3.Zero, Up, v => v);

        // The box bottom: centre -4.23 minus the half height 7.215 along +Y.
        Assert.Equal(-4.23 - 14.43 * 0.5, Along(point.CentreBodyMetres), 6);
        Assert.Equal(0.0, point.RadiusMetres, 12);

        // The bounding sphere the cascade used before: its centre is the same, its radius half the diagonal.
        var diagonal = System.Math.Sqrt(ArmCube.Extent.X * ArmCube.Extent.X + ArmCube.Extent.Y * ArmCube.Extent.Y + ArmCube.Extent.Z * ArmCube.Extent.Z);
        var sphereBottom = Along(new Vec3(-1.21, -4.23, 0.10)) - diagonal * 0.5;
        Assert.True(Along(point.CentreBodyMetres) - sphereBottom > 4.0,
            $"box bottom {Along(point.CentreBodyMetres):F3} m must sit more than 4 m above the sphere bottom {sphereBottom:F3} m");
    }

    [Fact]
    public void Box_support_matches_the_pad_rest_clearance_for_the_arm()
    {
        // The pad rest measures the box (plan 095): its clearance is the same reach the cascade point uses.
        var clearance = VesselCollisionShape.BoxSupportAlong(Quat.Identity, ArmCube, Up, v => v);

        Assert.Equal(14.43 * 0.5, clearance, 6);
    }

    [Fact]
    public void A_box_turned_about_x_reaches_along_its_own_long_side_now_sideways()
    {
        // Turned 90 degrees about X, the arm's 14.43 m side lies along Z and the 13.73 m side along Y: the support along Y is 6.865.
        var quarter = Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2.0);

        var clearance = VesselCollisionShape.BoxSupportAlong(quarter, ArmCube, Up, v => v);

        Assert.True(System.Math.Abs(clearance - 13.73 * 0.5) < 1e-6, $"support {clearance:F6}");
    }
}

/// <summary>
/// Plan 2153: the Near Future deploying blanket arm (a breakable deployable whose stowed mesh is 12.9 x 14.4 x 13.7 m, its lowest point 11.4 m under its origin) on a craft that
/// sits on the pad is not lost. The known-bugs entry that said it destroyed the part sweep's craft at launch ("Impact at 15.3 m/s", "Command lost") no longer reproduces: plan 1721
/// made the cascade meet the arm at its box, not at its bounding sphere. The craft is the sweep's: the stock probe core with the arm 5 m from it.
/// </summary>
[Trait("Tier", "Install")]
public sealed class DeployableArmPadFlightTests
{
    private const string Arm = "nfs-panel-deploying-blanket-arm-1";

    private readonly Xunit.Abstractions.ITestOutputHelper _out;

    public DeployableArmPadFlightTests(Xunit.Abstractions.ITestOutputHelper output) => _out = output;

    [ModFact("NearFutureSolar")]
    public void The_arm_on_the_pad_is_not_destroyed_in_twenty_seconds()
    {
        var root = ModTier.RootRequired("NearFutureSolar");
        var catalogue = PartCatalogue.FromDirectory(Path.Combine(root, "GameData"), SearchOption.AllDirectories).Catalogue;
        Assert.True(catalogue.TryGet("probeCoreOcto_v2", out var core), "the stock probe core must be in the modded copy");
        Assert.True(catalogue.TryGet(Arm, out var arm), "the arm must be in the modded copy");

        var draft = new EditorAssemblyDraft();
        var rootId = draft.InsertRoot(core!.Name, Pose.Identity, core.MassTonnes);
        var rootNode = new AttachmentNode("node_attach", 0, 0, 0, 0, 0, 1, null);
        var armNode = arm!.GetAttachmentNodes().FirstOrDefault(n => n.Key == "node_attach");
        draft.AttachAt(rootId, rootNode, arm.Name, armNode, new Pose(new Vec3(5, 0, 0), Quat.Identity), arm.MassTonnes);
        var craftPath = Path.Combine(TestTemp.Root, "arm-" + Guid.NewGuid().ToString("N") + ".craft");
        File.WriteAllText(craftPath, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Arm on the pad").ToConfigString());

        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root,
            Data = SharedElevation.Data(root),
            ElevationCatalog = SharedElevation.Get(root),
            CraftPath = craftPath,
            RequestRunway = false,
            SpawnOnPad = true,
        });
        var session = result.Session;
        // The head attaches the space centre's collision world (the pad's deck, trench and sides) before the first step; without it only the flattened pad disk is ground.
        var (world, _, _) = FacilityCollisionWorld263Tests.BuildRealWorld(root, session.PadBodyFixedPosition)!.Value;
        session.AttachFacilityCollision(world);
        const double dt = 1.0 / 30.0;
        for (var i = 0; i < 30 * 20; i++)
        {
            session.Step(dt);
            if (i % 15 == 0 || session.LastFlightEnd is not null)
            {
                session.TryGetPrimaryRelativeState(out var st, out _);
                var tilt = System.Math.Acos(System.Math.Clamp(Vec3.Dot(session.EffectiveAttitude.Rotate(CraftAssembly.AssemblyToBodyPosition(Vec3.UnitY)).Normalized, st.Position.Normalized), -1, 1)) * 180 / System.Math.PI;
                _out.WriteLine($"t={i * dt:F2} tilt={tilt:F1} alt={st.Position.Magnitude - 600000.0:F2} v={st.Velocity.Magnitude:F2} parts={session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts?.Count} end={session.LastFlightEnd?.Message}");
            }
            if (session.LastFlightEnd is not null)
                break;
        }

        Assert.True(session.LastFlightEnd is null, "the craft was lost on the pad: " + session.LastFlightEnd?.Message);
        var parts = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
        Assert.Contains(parts, p => p.PartName == Arm);
        Assert.Contains(parts, p => p.PartName == core.Name);
    }
}
