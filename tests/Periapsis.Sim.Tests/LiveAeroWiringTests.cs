// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using StockBodyCatalogue = Periapsis.Data.Scene.BodyCatalogue;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The data-wiring the live session depends on for aerodynamics to exist at all. Every aero
/// evaluator in <c>019</c>–<c>021b</c> was correct and tested in isolation while the game had no
/// drag whatsoever, because the two inputs those evaluators need never reached them: the body
/// catalogue was generated without atmosphere data, and drag cubes were read from part <c>.cfg</c>
/// files that mostly do not carry them. Both are corpus facts, so both are checked here.
/// </summary>
[Trait("Tier", "Install")]
public sealed class LiveAeroWiringTests
{
    private static string? InstallRoot()
    {
        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory;
        return dataDir == null ? null : System.IO.Path.GetDirectoryName(dataDir);
    }

    [InstallFact]
    public void Stock_body_config_carries_atmospheres_only_when_given_the_data_directory()
    {
        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory;
        if (dataDir == null)
            return; // No reference install on this machine.

        var bodies = StockBodyCatalogue.BuildFromInstall(dataDir);

        // Without the data directory only `atmTop` is written — the space/camera line. That parses
        // without error and yields a catalogue with ZERO AtmosphereSources, so every physics step
        // runs with atmosphere: null. This is the shape the Unity host shipped with.
        var withoutData = BodyCatalogueConfig.Parse(StockBodyConfigGenerator.Generate(bodies));
        Assert.Empty(withoutData.Atmospheres);

        // With it, the five atmosphere-bearing bodies get real pressure/molar-mass/temperature keys.
        var withData = BodyCatalogueConfig.Parse(StockBodyConfigGenerator.Generate(bodies, dataDir));
        Assert.Equal(
            StockBodyConfigGenerator.AtmosphereTopMetresByName.Count,
            withData.Atmospheres.Count);
    }

    [InstallFact]
    public void Drag_cubes_come_from_part_database_not_from_part_cfg_files()
    {
        var root = InstallRoot();
        if (root == null)
            return;

        var partsPath = System.IO.Path.Combine(root, "GameData", "Squad", "Parts");
        var partDbPath = System.IO.Path.Combine(root, "PartDatabase.cfg");
        if (!System.IO.Directory.Exists(partsPath) || !System.IO.File.Exists(partDbPath))
            return;

        var (catalogue, _) = InstallCache.PartCatalogueFrom(partsPath);

        var inline = 0;
        foreach (var def in catalogue.Parts)
        {
            if (def.TryGetDragCubes() is { Count: > 0 })
                inline++;
        }

        var fromDatabase = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(partDbPath));
        var joined = 0;
        foreach (var def in catalogue.Parts)
        {
            if (fromDatabase.ContainsKey(def.JoinKey))
                joined++;
        }

        // Report both numerators against the same denominator. The inline source covers a small
        // minority; building the join from it alone leaves most of any craft with no drag data.
        Assert.True(
            joined > inline * 5,
            $"PartDatabase.cfg joined {joined} of {catalogue.Parts.Count} parts, inline .cfg cubes "
            + $"only {inline} — the database must be the primary source");
    }

    [InstallFact]
    public void Aerodynamic_torque_at_speed_overwhelms_a_small_craft_reaction_wheels()
    {
        // The user-facing symptom this file exists for: flying broadside at speed in thick air must
        // not be something a command pod's reaction wheels can simply ignore.
        var root = InstallRoot();
        if (root == null)
            return;

        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory!;
        var partsPath = System.IO.Path.Combine(root, "GameData", "Squad", "Parts");
        var partDbPath = System.IO.Path.Combine(root, "PartDatabase.cfg");
        var physicsPath = System.IO.Path.Combine(root, "Physics.cfg");
        if (!System.IO.Directory.Exists(partsPath)
            || !System.IO.File.Exists(partDbPath)
            || !System.IO.File.Exists(physicsPath))
            return;

        var bodies = StockBodyCatalogue.BuildFromInstall(dataDir);
        var catalogue = BodyCatalogueConfig.Parse(StockBodyConfigGenerator.Generate(bodies, dataDir));
        var homeBodyId = StockBodyConfigGenerator.BodyIdByName["Kerbin"];
        Assert.True(
            catalogue.Atmospheres.TryGetValue(homeBodyId, out var atmosphere),
            "the home body must have a usable atmosphere");

        var physics = Periapsis.Data.Physics.PhysicsConfig.ParseFile(physicsPath);
        var dragCubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(partDbPath));
        var (parts, _) = InstallCache.PartCatalogueFrom(partsPath);
        var wheelsByPart = ReactionWheelData.BuildByPartName(parts.Parts);

        // A pod-and-tank stack, its long axis across the airflow.
        const string PodName = "mk1pod_v2";
        const string TankName = "fuelTank";
        Assert.True(dragCubes.ContainsKey(PodName), $"no drag cube for {PodName}");
        Assert.True(dragCubes.ContainsKey(TankName), $"no drag cube for {TankName}");

        var assembly = new[]
        {
            new CraftAssemblyPart("p1", PodName, new Pose(new Vec3(0, -1, 0), Quat.Identity), 840.0),
            new CraftAssemblyPart("p2", TankName, new Pose(new Vec3(0, 1, 0), Quat.Identity), 4500.0),
        };

        var sample = atmosphere.SampleAltitude(5000);
        Assert.True(sample.Density > 0, "5 km on the home body must have air");

        var result = VesselAeroSampler.Sample(
            Quat.Identity,
            velocityRelativeToAtmosphere: new Vec3(500, 0, 0),
            mach: 1.5,
            density: sample.Density,
            comRelativeParts: assembly,
            dragCubesByPartName: dragCubes,
            physics: physics);

        var wheelTorque = ReactionWheelData.SumForParts(wheelsByPart, new[] { PodName }).Pitch;
        Assert.True(wheelTorque > 0, $"{PodName} should carry a reaction wheel");

        Assert.True(
            result.NetTorque.Magnitude > wheelTorque * 2,
            $"aero torque {result.NetTorque.Magnitude:F0} N·m must dominate the pod's "
            + $"{wheelTorque:F0} N·m of wheel authority at 500 m/s broadside, 5 km up");
    }
}
