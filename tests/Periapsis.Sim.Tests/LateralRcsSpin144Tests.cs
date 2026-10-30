// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Text;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 144: is the yaw a full "right" RCS translate gives the stock <c>Super-Heavy Lander</c> physical? Builds the real
/// thrusters through the session's own join (<see cref="DemoFreePlaySession.BuildRcsThrusters"/>) and lists, per firing
/// nozzle, the arm, the direction and the r x F it contributes (corpus-guarded).
/// </summary>
public class LateralRcsSpin144Tests
{
    private readonly ITestOutputHelper _out;
    public LateralRcsSpin144Tests(ITestOutputHelper o) => _out = o;

    private sealed class Loaded
    {
        public IReadOnlyList<CraftAssemblyPart> Parts = null!;
        public IReadOnlyDictionary<string, RcsData.RcsEntry> Rcs = null!;
        public IReadOnlyDictionary<string, DragCube> Extents = null!;
    }

    private Loaded? Load(string craftName)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return null; }
        var ships = Path.Combine(root, "Ships");
        var craftPath = Directory.Exists(ships)
            ? Directory.GetFiles(ships, craftName + ".craft", SearchOption.AllDirectories).FirstOrDefault()
            : null;
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        if (craftPath == null || !File.Exists(partDatabase)) { _out.WriteLine("no craft or PartDatabase"); return null; }
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var assembly = CraftAssembly.Build(CraftDocument.Parse(File.ReadAllText(craftPath)), catalogue, densities);

        var rcs = RcsData.ResolveDirections(RcsData.BuildByPartName(catalogue.Parts), root);

        var cubesByName = new Dictionary<string, PartDragCubes>(System.StringComparer.Ordinal);
        foreach (var pair in VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(partDatabase)))
            cubesByName[pair.Key] = pair.Value;
        foreach (var def in catalogue.Parts)
        {
            var cubes = def.TryGetDragCubes();
            if (cubes is { Count: > 0 } && !cubesByName.ContainsKey(def.JoinKey))
                cubesByName[def.JoinKey] = new PartDragCubes($"part://{def.Name}", cubes);
        }
        var extents = new Dictionary<string, DragCube>(System.StringComparer.Ordinal);
        foreach (var pair in cubesByName)
            if (pair.Value.Cubes.Count > 0)
                extents[pair.Key] = pair.Value.Cubes[0];

        return new Loaded { Parts = assembly.Parts, Rcs = rcs, Extents = extents };
    }

    // Mass-weighted CoM, the same rule as the (internal) CraftAssembly.ComputeCom.
    private static Vec3 Com(IReadOnlyList<CraftAssemblyPart> parts)
    {
        double sum = 0;
        var w = Vec3.Zero;
        foreach (var p in parts)
            if (p.MassKg is double m && m > 0) { sum += m; w += p.LocalPose.Position * m; }
        return w / sum;
    }

    private static string V(Vec3 v) => $"({v.X,7:F2},{v.Y,7:F2},{v.Z,7:F2})";

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Corpus_SuperHeavyLander_right_translate_torque_by_hand()
    {
        var s = Load("Super-Heavy Lander");
        Assert.NotNull(s);

        var com = Com(s.Parts);
        var inertia = MomentOfInertia.Compute(s.Parts, com, s.Extents);
        var thrusters = DemoFreePlaySession.BuildRcsThrusters(s.Parts, com, s.Rcs);
        var mass = s.Parts.Sum(p => p.MassKg ?? 0);
        _out.WriteLine($"parts {s.Parts.Count}, rcs parts {s.Parts.Count(p => s.Rcs.ContainsKey(p.PartName!))}, thrusters {thrusters.Count}, mass {mass:F0} kg, I {inertia:F0} kg m^2, CoM(assembly) {V(com)}");

        var controls = new FlightControls { TranslateRight = 1 };
        var result = FlightControls.TranslationForce(controls, thrusters, true, Quat.Identity);
        Assert.NotNull(result.FiringThrusters);

        var handForce = Vec3.Zero;
        var handTorque = Vec3.Zero;
        var firing = 0;
        for (var i = 0; i < thrusters.Count; i++)
        {
            var t = thrusters[i];
            var duty = result.FiringThrusters![i];
            var f = t.Direction * (t.ThrustNewtons * duty);
            var tau = Vec3.Cross(t.ComRelativePosition, f);
            handForce += f;
            handTorque += tau;
            if (duty > 0) firing++;
            _out.WriteLine($"  #{i,2} arm {V(t.ComRelativePosition)} dir {V(t.Direction)} F={t.ThrustNewtons:F0} duty {duty:F2}  r x F {V(tau)}");
        }
        _out.WriteLine($"firing {firing}; hand sum F {V(handForce)}, TranslationForce.BodyForce {V(result.BodyForce)}");
        _out.WriteLine($"hand sum r x F {V(handTorque)} vs coupledTorque {V(result.CoupledTorque)}");
        _out.WriteLine($"PLAN145 net torque {V(handTorque)} N m (plan 144, part-origin arms: (12, -20, -1286))");
        _out.WriteLine($"expected rate after 5 s = |tau|/I*5 = {handTorque.Magnitude / inertia * 5:F3} rad/s (before plan 144: 1.38 measured)");
        _out.WriteLine($"translation dv over 5 s = {handForce.Magnitude / mass * 5:F2} m/s");

        Assert.True((handTorque - result.CoupledTorque).Magnitude < 1e-6 * (1 + handTorque.Magnitude));
        Assert.True((handForce - result.BodyForce).Magnitude < 1e-6 * (1 + handForce.Magnitude));
        // A right command pushes right, and mostly right: the force is not smeared across the other axes. The pilot's right is body -X (plan 278).
        Assert.True(result.BodyForce.X < 0);
        Assert.True(System.Math.Abs(result.BodyForce.X) > 2 * System.Math.Abs(result.BodyForce.Y));
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Corpus_stock_linear_ports_resolve_a_direction_and_the_ring_does_not_all_push_one_way()
    {
        var s = Load("Super-Heavy Lander");
        Assert.NotNull(s);
        var linear = s.Rcs["linearRcs"];
        Assert.False(string.IsNullOrEmpty(linear.ModelPath));
        Assert.Single(linear.ResolvedDirections);

        var thrusters = DemoFreePlaySession.BuildRcsThrusters(s.Parts, Com(s.Parts), s.Rcs);
        var distinct = thrusters.Where(t => t.Direction.SqrMagnitude > 0)
            .Select(t => (System.Math.Round(t.Direction.X, 1), System.Math.Round(t.Direction.Y, 1), System.Math.Round(t.Direction.Z, 1)))
            .Distinct().Count();
        Assert.True(distinct >= 4, $"only {distinct} distinct port directions across {thrusters.Count} ports");
    }

    [Fact]
    public void A_turned_block_pushes_along_its_turned_direction()
    {
        // One block whose model-frame push direction is body -Y, placed with its pose turned 90 degrees about assembly +Y
        // (assembly +Y is the stack axis, body +Z). Body -Y is assembly +Z; turning +Z about +Y by 90 degrees gives assembly
        // +X, the craft's right as built, which is body -X (plan 281: the body frame is right-handed, its X is the pilot's left).
        var rcs = new Dictionary<string, RcsData.RcsEntry>
        {
            ["blk"] = new RcsData.RcsEntry("blk", 1000, "MonoPropellant", 240,
                Directions: new[] { new Periapsis.Data.Geometry.Vec3d(0, -1, 0) }),
        };
        Periapsis.Sim.Math.Pose Pose(Quat q) => new(new Vec3(0, 1, 0), q);
        var turned = new CraftAssemblyPart("a", "blk", Pose(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2)), 100, 0, 0);
        var plain = new CraftAssemblyPart("b", "blk", Pose(Quat.Identity), 100, 0, 0);

        var t = DemoFreePlaySession.BuildRcsThrusters(new[] { turned, plain }, Vec3.Zero, rcs);

        Assert.Equal(2, t.Count);
        Assert.True((t[0].Direction - new Vec3(-1, 0, 0)).Magnitude < 1e-9, $"turned block direction {V(t[0].Direction)}");
        Assert.True((t[1].Direction - new Vec3(0, -1, 0)).Magnitude < 1e-9, $"plain block direction {V(t[1].Direction)}");
    }
}
