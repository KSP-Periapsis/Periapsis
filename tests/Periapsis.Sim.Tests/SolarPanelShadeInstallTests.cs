// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1677: the owner's scene with the install's own parts. A small monopropellant engine on the end of a tank, 1x6 panels on the tank's side, the sun along the tank's
/// axis beyond the engine: the engine is narrow and does not cover the panels, so they make (nearly) full power; a tank set in front of a panel still blocks it.
/// </summary>
[Trait("Tier", "Install")]
public class SolarPanelShadeInstallTests
{
    private readonly ITestOutputHelper _out;
    public SolarPanelShadeInstallTests(ITestOutputHelper output) { _out = output; }

    private const string Tank = "fuelTank";
    private const string Engine = "omsEngine";
    private const string Panel = "solarPanels4";

    private static (IReadOnlyDictionary<string, DragCube> Extents, IReadOnlyDictionary<string, Vec3d[]> Hulls) Shapes(string root)
    {
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var defs = new[] { cat.ByName[Tank], cat.ByName[Engine], cat.ByName[Panel] };
        var cubes = Periapsis.Sim.Aero.VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        var extents = new Dictionary<string, DragCube>(StringComparer.Ordinal);
        foreach (var d in defs)
            if (cubes.TryGetValue(d.JoinKey, out var set) && set.Cubes.Count > 0)
                extents[d.JoinKey] = set.Cubes[0];
        return (extents, PartHullPoints.Build(defs, root));
    }

    private static (double Min, double Max) Range(Vec3d[] pts, Func<Vec3d, double> f) => (pts.Min(f), pts.Max(f));

    /// <summary>The owner's craft: the tank upright at the origin, the engine standing on its top end, one panel on each of four sides turned <paramref name="turnDegrees"/> about its mount normal.</summary>
    private static List<CraftAssemblyPart> Craft(IReadOnlyDictionary<string, Vec3d[]> hulls, double turnDegrees, bool blockerInFront, bool sideEngine = false)
    {
        var tank = hulls[Tank];
        var (_, tankTop) = Range(tank, p => p.Y);
        var tankRadius = Range(tank, p => p.X).Max;
        var engine = hulls[Engine];
        var parts = new List<CraftAssemblyPart>
        {
            new("tank", Tank, new Pose(Vec3.Zero, Quat.Identity), MassKg: 1000.0),
        };
        // The engine's own lowest point on the tank's top end, nozzle up toward the sun, on the axis.
        var engineLow = Range(engine, p => p.Y).Min;
        parts.Add(new("engine", Engine, new Pose(new Vec3(0, tankTop - engineLow, 0), Quat.Identity), MassKg: 50.0));

        // The panel's mesh lies on its mount's outer side: it is turned so its hull's middle is outward (+X before the turn about Y), its origin on the skin.
        var panel = hulls[Panel];
        var (pMin, pMax) = Range(panel, p => p.X);
        var face = pMin + pMax >= 0 ? Quat.Identity : Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI);
        var turn = Quat.FromAxisAngle(Vec3.UnitX, turnDegrees * System.Math.PI / 180.0);
        for (var k = 0; k < 4; k++)
        {
            var round = Quat.FromAxisAngle(Vec3.UnitY, k * System.Math.PI / 2);
            var at = round.Rotate(new Vec3(tankRadius, 0, 0));
            parts.Add(new("panel" + k, Panel, new Pose(at, round * face * turn), MassKg: 10.0));
        }
        if (sideEngine)
        {
            // The engine mounted on the tank's side near its sunward end, in panel 0's column: its mesh stands out of the skin along its own +Z.
            var (ezMin, ezMax) = Range(engine, p => p.Z);
            Assert.True(ezMin + ezMax > 0, "the engine's mesh stands out along its +Z");
            var outward = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2);
            Assert.True(outward.Rotate(Vec3.UnitZ).X > 0.99, "the turn takes +Z outward");
            parts[1] = new("engine", Engine, new Pose(new Vec3(tankRadius, tankTop - 0.3, 0), outward), MassKg: 50.0);
        }
        if (blockerInFront) // a second tank standing over panel 0, a metre beyond the engine's height
            parts.Add(new("cover", Tank, new Pose(new Vec3(tankRadius + 0.3, tankTop + 2.0, 0), Quat.Identity), MassKg: 1000.0));
        return parts;
    }

    private static EcPoolSnapshot Snapshot(List<CraftAssemblyPart> parts)
    {
        var solar = new Dictionary<string, SolarPanelEntry> { [Panel] = new SolarPanelEntry(GenerationRate: 1.0, IsDeployable: false, IsTracking: false, IsRetractable: false) };
        var inv = new ResourceInventory(1.0, new[] { ResourceTank.Create(ResourceDefinition.ElectricCharge, 0, 1000, stage: 0, ecFlowMode: EcFlowMode.PoolOnly) });
        return ElectricalSystem.BuildSnapshot(parts, inv, solar, new Dictionary<string, GeneratorEntry>(), new Dictionary<string, CommandModuleEntry>(),
            new Dictionary<string, ReactionWheelEcEntry>());
    }

    /// <summary>Plan 1695: the stock 1x6 panel names its sun-catching transform, so its rays start on that surface (nine samples, the tracking pivot found).</summary>
    [InstallFact]
    public void The_stock_1x6_panel_names_a_sun_catching_surface_and_a_pivot()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var surface = Periapsis.Data.Parts.SunCatcherSurface.Resolve(cat.ByName[Panel], root);
        Assert.NotNull(surface);
        Assert.Equal(SolarPanelShade.SamplesPerPanel, surface!.Value.Samples.Count);
        Assert.NotNull(surface.Value.Pivot);
        _out.WriteLine($"{Panel}: samples {string.Join("; ", surface.Value.Samples.Select(s => $"({s.X:0.000},{s.Y:0.000},{s.Z:0.000})"))}, pivot {surface.Value.Pivot}");
    }

    [InstallFact]
    public void Panels_on_a_tank_side_with_a_small_engine_on_the_sunward_end_get_full_power_and_a_part_in_front_still_blocks()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var (extents, hulls) = Shapes(root);
        Assert.True(hulls.ContainsKey(Tank) && hulls.ContainsKey(Engine) && hulls.ContainsKey(Panel), "the three models read");
        foreach (var key in new[] { Tank, Engine, Panel })
        {
            var h = hulls[key];
            var c = extents.TryGetValue(key, out var cube) ? $"box centre ({cube.Centre.X:0.00},{cube.Centre.Y:0.00},{cube.Centre.Z:0.00}) size ({cube.Extent.X:0.00},{cube.Extent.Y:0.00},{cube.Extent.Z:0.00})" : "no box";
            _out.WriteLine($"{key}: hull x {Range(h, p => p.X)}, y {Range(h, p => p.Y)}, z {Range(h, p => p.Z)}; {c}");
        }
        var sun = CraftAssembly.AssemblyToBodyPosition(Vec3.UnitY);
        foreach (var turn in new[] { 0.0, 90.0 })
        {
            var parts = Craft(hulls, turn, blockerInFront: false);
            var snap = Snapshot(parts);
            Assert.Equal(4, snap.VariableGenerators.Count);
            var before = SolarPanelShade.Compute(parts, snap.VariableGenerators, sun, extents, null, hulls: null);
            var after = SolarPanelShade.Compute(parts, snap.VariableGenerators, sun, extents, null, hulls);
            var shares = Enumerable.Range(0, 4).Select(k => after.ShareOf("panel" + k)).ToArray();
            _out.WriteLine($"turn {turn}: drag boxes blocked {before.Blocked.Count}/4 (partly {before.LitShare.Count}); hulls shares {string.Join(", ", shares.Select(s => s.ToString("0.00")))}");
            Assert.All(shares, s => Assert.True(s >= 0.85, $"turn {turn}: share {s}"));

            // The engine on the tank's side above panel 0: its narrow body covers a strip of the panel at most, never the whole of it.
            var side = Craft(hulls, turn, blockerInFront: false, sideEngine: true);
            var sideSnap = Snapshot(side);
            var sideBefore = SolarPanelShade.Compute(side, sideSnap.VariableGenerators, sun, extents, null, hulls: null);
            var sideAfter = SolarPanelShade.Compute(side, sideSnap.VariableGenerators, sun, extents, null, hulls);
            _out.WriteLine($"turn {turn}, engine on the side over panel 0: drag boxes say {(sideBefore.Blocked.ContainsKey("panel0") ? "blocked" : "share " + sideBefore.ShareOf("panel0").ToString("0.00"))}; hulls share {sideAfter.ShareOf("panel0"):0.00}");
            Assert.True(sideAfter.ShareOf("panel0") >= 0.5, $"turn {turn}: side engine share {sideAfter.ShareOf("panel0")}");
            Assert.Equal(1.0, sideAfter.ShareOf("panel2"), 9);

            var covered = Craft(hulls, turn, blockerInFront: true);
            var coveredSnap = Snapshot(covered);
            var withCover = SolarPanelShade.Compute(covered, coveredSnap.VariableGenerators, sun, extents, null, hulls);
            _out.WriteLine($"turn {turn}: with a tank over panel 0: share {withCover.ShareOf("panel0"):0.00}, blocked by {(withCover.Blocked.TryGetValue("panel0", out var b) ? b : "-")}");
            Assert.True(withCover.ShareOf("panel0") <= 0.35, $"turn {turn}: covered share {withCover.ShareOf("panel0")}");
            Assert.Equal(1.0, withCover.ShareOf("panel2"), 9);
        }
    }

    /// <summary>
    /// Plan 1703: a panel is drawn at its deploy clip's end once extended, so its sun-catching surface is out from the mount. The model file's stored pose is the folded
    /// one against the tank; a shade cast from that pose put its rays into whatever stood beside the tank (the owner's 22 % shaded by the RA-2).
    /// </summary>
    [InstallFact]
    public void Plan1703_the_deployed_1x6_surface_lies_out_from_its_stored_pose()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var part = cat.ByName[Panel];
        var stored = Periapsis.Data.Parts.SunCatcherSurface.Resolve(part, root)!.Value;
        var deployed = Periapsis.Data.Parts.SunCatcherSurface.Resolve(part, root, Periapsis.Sim.Presentation.DeployedSurfacePose.Of)!.Value;
        Assert.Equal(SolarPanelShade.SamplesPerPanel, deployed.Samples.Count);
        var moved = System.Math.Abs(deployed.Samples.Average(s => s.X) - stored.Samples.Average(s => s.X));
        _out.WriteLine($"surface centre moved {moved:0.00} m from its stored pose; stored x {stored.Samples.Average(s => s.X):0.00}, deployed x {deployed.Samples.Average(s => s.X):0.00}");
        Assert.True(moved > 0.5, $"the deployed surface moved {moved} m");
    }

    /// <summary>
    /// Plan 1703, the owner's craft with the install's parts: four 1x6 panels round a tank (deployed, turned to the sun's side by the mirror placement), the RA-2 dish standing
    /// where the folded panel's base is, under panel 0 on the side away from the sun. Every panel reads fully lit for the sun from the side away from the dish, and the
    /// stored pose (what plan 1695 cast from) reads the dish in the way.
    /// </summary>
    [InstallFact]
    public void Plan1703_four_deployed_1x6_panels_round_a_tank_are_all_lit_past_an_RA2_dish_on_the_side_away_from_the_sun()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var (extents, hulls) = Shapes(root);
        var dishDef = cat.ByName["RelayAntenna5"];
        var dishKey = dishDef.JoinKey;
        var hullAll = new Dictionary<string, Vec3d[]>(hulls, StringComparer.Ordinal);
        foreach (var kv in PartHullPoints.Build(new[] { dishDef }, root))
            hullAll[kv.Key] = kv.Value;
        var cubes = Periapsis.Sim.Aero.VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        var extentAll = new Dictionary<string, DragCube>(extents, StringComparer.Ordinal);
        if (cubes.TryGetValue(dishKey, out var dishSet) && dishSet.Cubes.Count > 0)
            extentAll[dishKey] = dishSet.Cubes[0];

        var tankRadius = Range(hulls[Tank], p => p.X).Max;
        var (pMin, pMax) = Range(hulls[Panel], p => p.X);
        var panelFace = pMin + pMax >= 0 ? Quat.Identity : Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI);
        var parts = new List<CraftAssemblyPart> { new("tank", Tank, new Pose(Vec3.Zero, Quat.Identity), MassKg: 1000.0) };
        for (var k = 0; k < 4; k++)
        {
            var round = Quat.FromAxisAngle(Vec3.UnitY, k * System.Math.PI / 2);
            parts.Add(new CraftAssemblyPart("panel" + k, Panel, new Pose(round.Rotate(new Vec3(tankRadius, 0, 0)), round * panelFace), MassKg: 10.0));
        }
        // The dish stands beside the folded panel's base (its stored sun-catching surface, just outside the dish's box), under the deployed panel 0 (the dish's top is below it),
        // on the side away from the sun: a ray from the stored surface toward the upper right enters the dish, a ray from the deployed surface passes over it.
        parts.Add(new CraftAssemblyPart("dish", dishKey, new Pose(new Vec3(1.0, 0.5, 0), Quat.Identity), MassKg: 20.0));

        var inventory = new ResourceInventory(1.0, new[] { ResourceTank.Create(ResourceDefinition.ElectricCharge, 0, 1000, stage: 0, ecFlowMode: EcFlowMode.PoolOnly) });
        var panelTable = new Dictionary<string, SolarPanelEntry>(StringComparer.Ordinal)
        {
            [Panel] = new SolarPanelEntry(GenerationRate: 1.0, IsDeployable: true, IsTracking: false, IsRetractable: false),
        };
        var deployedTable = Periapsis.Data.Parts.SunCatcherSurface.WithSurfaces(panelTable, new[] { cat.ByName[Panel] }, root, Periapsis.Sim.Presentation.DeployedSurfacePose.Of);
        var storedTable = Periapsis.Data.Parts.SunCatcherSurface.WithSurfaces(panelTable, new[] { cat.ByName[Panel] }, root);
        var deployed = ElectricalSystem.BuildSnapshot(parts, inventory, deployedTable, new Dictionary<string, GeneratorEntry>(), new Dictionary<string, CommandModuleEntry>(), new Dictionary<string, ReactionWheelEcEntry>());
        var stored = ElectricalSystem.BuildSnapshot(parts, inventory, storedTable, new Dictionary<string, GeneratorEntry>(), new Dictionary<string, CommandModuleEntry>(), new Dictionary<string, ReactionWheelEcEntry>());
        Assert.Equal(4, deployed.VariableGenerators.Count);

        foreach (var sunAssembly in new[] { new Vec3(1, 1, 0), new Vec3(0.3, 1, -0.3), new Vec3(-0.6, 0.8, 0.2) })
        {
            var sun = CraftAssembly.AssemblyToBodyPosition(sunAssembly.Normalized);
            var shade = SolarPanelShade.Compute(parts, deployed.VariableGenerators, sun, extentAll, null, hullAll, null);
            var shares = Enumerable.Range(0, 4).Select(k => shade.ShareOf("panel" + k)).ToArray();
            var storedShade = SolarPanelShade.Compute(parts, stored.VariableGenerators, sun, extentAll, null, hullAll, null);
            var blockers = string.Join(", ", Enumerable.Range(0, 4).Select(k => $"panel{k}:{(shade.ShadedBy.TryGetValue("panel" + k, out var b1) ? b1 : shade.Blocked.TryGetValue("panel" + k, out var b2) ? b2 : "-")}"));
            _out.WriteLine($"blockers {blockers}");
            _out.WriteLine($"sun {sunAssembly}: deployed shares {string.Join(", ", shares.Select(s => s.ToString("0.00")))}; stored pose panel0 {storedShade.ShareOf("panel0"):0.00}" +
                (storedShade.ShadedBy.TryGetValue("panel0", out var by) ? $" (by {by})" : string.Empty));
            // A panel turned toward the sun must read fully lit. A panel facing away from it is dark already, and its inner face may look at the tank, so it is not asked.
            for (var k = 0; k < 4; k++)
            {
                var facing = deployed.VariableGenerators.First(g => g.PartInstanceId == "panel" + k).NormalBodyFrame.Normalized;
                if (Vec3.Dot(facing, sun) > 0.5)
                    Assert.True(System.Math.Abs(shares[k] - 1.0) < 1e-9, $"sun {sunAssembly}: panel{k} faces the sun and reads {shares[k]}");
            }
        }
        // The same sun from the upper right with the stored pose: the dish is in the way of the folded surface (what the owner saw).
        var upperRight = CraftAssembly.AssemblyToBodyPosition(new Vec3(1, 1, 0).Normalized);
        Assert.True(SolarPanelShade.Compute(parts, stored.VariableGenerators, upperRight, extentAll, null, hullAll, null).ShareOf("panel0") < 1.0,
            "the stored pose should be shaded by the dish (plan 1695's cast)");
    }

    /// <summary>
    /// Plan 1707: the deployed hull of the stock 1x6 (its deploy clip at the end, walked over the model's nodes) lies out from the folded one, where the sun-catching surface
    /// moved (plan 1703). A deployed panel's shape is the one that blocks other panels; the folded hull stays for a retracted one.
    /// </summary>
    [InstallFact]
    public void Plan1707_the_deployed_1x6_hull_lies_out_from_its_stored_hull()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var part = cat.ByName[Panel];
        var stored = PartHullPoints.Build(new[] { part }, root)[part.JoinKey];
        var deployed = PartHullPoints.BuildDeployed(new[] { part }, root, Periapsis.Sim.Presentation.DeployedSurfacePose.Of)[part.JoinKey];
        Assert.NotEmpty(deployed);
        var storedCentre = stored.Average(p => p.X);
        var deployedCentre = deployed.Average(p => p.X);
        _out.WriteLine($"hull centre x: stored {storedCentre:0.00} m, deployed {deployedCentre:0.00} m ({deployed.Length} support points)");
        Assert.True(System.Math.Abs(deployedCentre - storedCentre) > 0.5, $"the deployed hull moved {System.Math.Abs(deployedCentre - storedCentre)} m from the stored one");
    }

    /// <summary>Plan 1710: the RA-2 relay antenna (stock part "longAntenna") has a deployed hull that lies out from its stored one, so it shades a panel from there when extended.</summary>
    [InstallFact]
    public void Plan1710_the_deployed_RA2_antenna_hull_lies_out_from_its_stored_hull()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var part = cat.ByName["longAntenna"];
        Assert.True(Periapsis.Data.Parts.DeployAnimationData.TryParse(part, out _), "the antenna has a deploy clip");
        var stored = PartHullPoints.Build(new[] { part }, root)[part.JoinKey];
        var deployed = PartHullPoints.BuildDeployed(new[] { part }, root, Periapsis.Sim.Presentation.DeployedSurfacePose.Of);
        Assert.True(deployed.TryGetValue(part.JoinKey, out var deployedPoints) && deployedPoints.Length > 0, "the antenna has a deployed hull");
        var storedCentre = stored.Average(p => p.Y);
        var deployedCentre = deployedPoints.Average(p => p.Y);
        _out.WriteLine($"hull centre y: stored {storedCentre:0.00} m, deployed {deployedCentre:0.00} m ({deployedPoints.Length} support points)");
        Assert.True(System.Math.Abs(deployedCentre - storedCentre) > 0.1, $"the deployed hull moved {System.Math.Abs(deployedCentre - storedCentre)} m from the stored one");
    }
}
