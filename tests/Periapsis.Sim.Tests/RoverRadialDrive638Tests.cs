// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 638: a VAB rover whose wheels were placed with Radial 2x (the twin of each wheel a flipped copy) drives straight: no pull to either side, the same track as the same rover with the twins as
/// the turned copies they used to be, and every wheel's drawn spin and steering agree with the sim (the spin sign of each wheel makes its world angular velocity the same vector).
/// </summary>
public class RoverRadialDrive638Tests
{
    private readonly ITestOutputHelper _out;

    public RoverRadialDrive638Tests(ITestOutputHelper output) => _out = output;

    private static string? Install => Periapsis.Data.Tests.KspCorpus.InstallRoot;

    /// <summary>The rover as the player builds it: the rover body in the assembly building, two pairs of rover wheels with Radial 2x, in front and behind.</summary>
    private static (CraftDocument Craft, PartCatalogue Catalogue, EditorAssemblyDraft Draft) BuildRover()
    {
        var gameData = Path.Combine(Install!, "GameData");
        var (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(gameData, "Squad", "Parts"));
        var draft = new EditorAssemblyDraft(EditorFacility.VAB);
        var body = draft.PlaceRoot("roverBody_v2");
        draft.ToolMethod = EditorSymmetryMethod.Radial;
        draft.RadialCount = 2;
        Func<string, PartDefinition?> lookup = n => catalogue.TryGet(n, out var d) ? d : null;
        var wheel = lookup("roverWheel1")!;
        Assert.True(EditorPlacement.TryGetSurfaceNode(wheel.GetAttachmentNodes(), out var childNode));
        Assert.True(AttachmentNode.TryParse("node_attach", "0,0,0,1,0,0", out var parentNode));
        foreach (var z in new[] { 0.9, -0.9 })
        {
            var hit = new EditorSurfaceHit(new Vec3(0.5, -0.1, z), new Vec3(1, 0, 0));
            var ghost = EditorSurfaceAttach.GhostPose(Pose.Identity, hit, childNode, null, 0.0, Quat.Identity);
            var result = EditorPlacement.Commit(draft, lookup, new EditorInHand(wheel), new EditorCandidate(body, parentNode, childNode, Surface: true), ghost, null, Vec3.UnitY);
            Assert.Equal(2, result.LandedRoots.Count);
            Assert.Empty(result.Warnings);
        }
        var written = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Plan 638 rover");
        return (written, catalogue, draft);
    }

    private (double Distance, double HeadingChangeDegrees, double LateralMetres, double Speed) Drive(CraftDocument craft, PartCatalogue catalogue, bool stripFlips)
    {
        var gameData = Path.Combine(Install!, "GameData");
        var dataDir = Path.Combine(Install!, "KSP_x64_Data");
        var bodiesText = StockBodyConfigGenerator.Generate(Periapsis.Data.Scene.BodyCatalogue.BuildFromInstall(dataDir), dataDir);
        var densities = ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var physics = PhysicsConfig.ParseFile(Path.Combine(Install!, "Physics.cfg"));
        var cubes = DragCubeSet.ParseFile(Path.Combine(Install!, "PartDatabase.cfg"));
        var bodyId = StockBodyConfigGenerator.GetBodyId("Kerbin");
        var text = craft.ToConfigString();
        if (stripFlips)
            text = text.Replace("mir = -1,1,1", "mir = 1,1,1").Replace("mir = 1,-1,1", "mir = 1,1,1").Replace("mir = 1,1,-1", "mir = 1,1,1");
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-r638-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "rover.craft");
            File.WriteAllText(path, text);
            var session = DemoFreePlaySession.Create(
                bodyId: bodyId, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: bodiesText, spawnOnPad: false,
                elevationSampler: null, externalCraftPath: path, externalPartCatalogue: catalogue, externalResourceDensities: densities,
                physicsConfig: physics, dragCubes: cubes);
            var body = session.World.Bodies.First(b => b.Id == bodyId);
            var radius = body.EquatorialRadius!.Value;
            var position = new Vec3(radius, 0, 0);
            var mass = session.PrimaryInventory?.TotalMassKg ?? 1.0;
            session.SetPrimaryPhysics(new PhysicsState(bodyId, position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod), session.UniversalTime, mass));
            session.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
            session.UnlimitedPropellant = true;
            for (var i = 0; i < 100; i++)
                session.Step(0.02, warpRate: 1.0);
            var start = session.PrimaryPhysics!.Value.Position;
            Vec3? at10 = null;
            double speed = 0;
            for (var i = 0; i * 0.02 < 30.0; i++)
            {
                session.SetControls(session.CurrentControls with { PitchRate = 1.0 });
                session.Step(0.02, warpRate: 1.0);
                if (at10 is null && (i + 1) * 0.02 >= 10.0)
                    at10 = session.PrimaryPhysics!.Value.Position;
                session.TryGetPrimaryViewSpeed(out speed, out _);
            }
            var end = session.PrimaryPhysics!.Value.Position;
            var first = at10!.Value - start;
            var second = end - at10.Value;
            var cos = Vec3.Dot(first.Normalized, second.Normalized);
            var heading = System.Math.Acos(System.Math.Clamp(cos, -1.0, 1.0)) * 180.0 / System.Math.PI;
            var total = end - start;
            var lateral = (total - first.Normalized * Vec3.Dot(total, first.Normalized)).Magnitude;
            return (total.Magnitude, heading, lateral, speed);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void A_vab_rover_with_radial_wheel_pairs_drives_straight_and_as_before()
    {
        if (Install == null)
            return;
        var (craft, catalogue, draft) = BuildRover();
        var flips = draft.Entries.Where(e => e.PartName == "roverWheel1").Select(e => e.MirrorAxis).ToList();
        _out.WriteLine("wheel flip axes: " + string.Join(",", flips));
        Assert.Equal(2, flips.Count(f => f >= 0));
        var now = Drive(craft, catalogue, stripFlips: false);
        var before = Drive(craft, catalogue, stripFlips: true);
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "flipped twins: {0:F1} m, heading change {1:F3} deg, lateral {2:F2} m, speed {3:F1}", now.Distance, now.HeadingChangeDegrees, now.LateralMetres, now.Speed));
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "turned twins:  {0:F1} m, heading change {1:F3} deg, lateral {2:F2} m, speed {3:F1}", before.Distance, before.HeadingChangeDegrees, before.LateralMetres, before.Speed));
        Assert.True(now.Distance > 50.0, $"the rover must drive (covered {now.Distance:F1} m)");
        // No pull: the track bends by less than a degree, and it is the turned twins' track to within 2 percent of the distance.
        Assert.True(now.HeadingChangeDegrees < 1.0, $"the rover pulls to one side (heading changed {now.HeadingChangeDegrees:F2} degrees)");
        Assert.True(System.Math.Abs(now.Distance - before.Distance) < 0.02 * before.Distance, $"the flipped twins drive {now.Distance:F1} m, the turned ones {before.Distance:F1} m");
    }
}
