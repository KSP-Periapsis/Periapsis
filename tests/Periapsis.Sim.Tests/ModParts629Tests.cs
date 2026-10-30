// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 629 (phase 3 of plan 623), on the modded copy of the install (<c>KspCorpus.RealInstallRoot</c>; the tests return early on an install with no mod folder): every part of a
/// third-party folder is in the catalogue, resolves its model, textures and resources, can be the root of a craft, and sits on the pad and flies a few seconds.
/// </summary>
[Trait("Tier", "Install")]
public class ModParts629Tests
{
    private readonly ITestOutputHelper _out;

    public ModParts629Tests(ITestOutputHelper output) => _out = output;

    private static readonly Lazy<Periapsis.Data.Scene.BodyElevationCatalog?> Elevation =
        new(() => Periapsis.Data.Scene.BodyElevationCatalog.Load(KspCorpus.RealInstallRoot!));

    private static string? ModRoot()
    {
        var real = KspCorpus.RealInstallRoot;
        return real != null && ModFolderReport.HasModFolders(Path.Combine(real, "GameData")) ? real : null;
    }

    private static IEnumerable<PartDefinition> PartsOf(PartCatalogue catalogue, string folder) =>
        catalogue.Parts.Where(p => p.SourceNode.SourceFile is { } s && s.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));

    private static bool TryFlyOnPad(string root, PartCatalogue catalogue, PartDefinition part, string craftPath, out string failure)
    {
        failure = "";
        var draft = new EditorAssemblyDraft();
        draft.InsertRoot(part.Name, Pose.Identity, massTonnes: part.MassTonnes);
        File.WriteAllText(craftPath, EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "mod-" + part.Name).ToConfigString());
        var result = FlightSessionBootstrap.Create(new FlightSessionRequest
        {
            InstallRoot = root, ElevationCatalog = Elevation.Value, CraftPath = craftPath, SpawnOnPad = true,
        });
        var s = result.Session;
        for (var i = 0; i < 60 * 4; i++)
            s.Step(1.0 / 60);
        if (!s.TryPrimaryPhys(out var ph, out var body))
        {
            failure = "no primary vessel";
            return false;
        }
        var finite = !double.IsNaN(ph.Position.X) && !double.IsNaN(ph.Velocity.X) && !double.IsInfinity(ph.Position.X) && ph.Mass > 0;
        var speed = (ph.Velocity - Sim.Frames.BodyFixedFrame.SurfaceVelocity(ph.Position, body.RotationPeriod)).Magnitude;
        if (!finite || speed > 20)
        {
            failure = $"finite {finite}, speed over the ground {speed:F1} m/s";
            return false;
        }
        return true;
    }

    /// <summary>Catalogue level: listed, model, textures, resources, tech node, drag cube, per folder (the numbers of the plan's outcome).</summary>
    [InstallFact]
    public void Mod_parts_are_listed_resolve_their_assets_and_have_a_drag_cube()
    {
        var root = ModRoot();
        if (root == null)
            return;
        var gameData = Path.Combine(root, "GameData");
        var database = ConfigDatabase.ForInstall(root);
        var catalogue = PartCatalogue.FromDatabase(database).Catalogue;
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnit(database);
        var tree = Periapsis.Data.Science.TechTreeCatalogue.FromDatabase(database);
        var cubes = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
        var computedNames = new List<string>();
        var withCubes = ComputedDragCube.AddForModParts(cubes, catalogue.Parts, root, computedNames);
        var cubeKeys = new HashSet<string>(withCubes.Parts.Select(p => Periapsis.Sim.Aero.VesselAeroSampler.UrlToPartName(p.Url)), StringComparer.Ordinal);
        foreach (var folder in new[] { "FuelTanksPlus", "Mk2Expansion" })
        {
            var parts = PartsOf(catalogue, folder).ToList();
            if (parts.Count == 0)
                continue;
            int listed = 0, noModel = 0, parseFail = 0, textures = 0, unresolved = 0, unknownResource = 0, unknownTech = 0, noTech = 0, noCube = 0, b9 = 0;
            var knownModules = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in parts)
            {
                if (catalogue.ListedParts.Contains(part))
                    listed++;
                foreach (var resource in part.SourceNode.Nodes.Where(n => n.Name == "RESOURCE"))
                    if (resource.GetValues("name") is { Count: > 0 } n && !densities.ContainsKey(n[0].Trim()))
                        unknownResource++;
                if (part.TechRequired is null)
                    noTech++;
                else if (part.TechRequired != Periapsis.Data.Science.TechTreeCatalogue.Unresearchable && tree.Find(part.TechRequired) is null)
                    unknownTech++;
                if (!cubeKeys.Contains(part.JoinKey) && part.TryGetDragCubes() is not { Count: > 0 })
                {
                    noCube++;
                    _out.WriteLine("  no cube: " + part.Name + " (" + part.SourceNode.SourceFile + ")");
                }
                if (part.SourceNode.Nodes.Any(n => n.Name == "MODULE" && n.GetValues("name") is { Count: > 0 } v && v[0].Trim().StartsWith("ModuleB9PartSwitch", StringComparison.Ordinal)))
                    b9++;
                var resolution = PartModelPathResolver.Resolve(part, gameData);
                if (resolution is null || !File.Exists(resolution.Value.Path))
                {
                    noModel++;
                    continue;
                }
                try
                {
                    var model = MuMeshExtractor.ExtractFile(resolution.Value.Path);
                    var map = PartTextureMap.Read(part, gameData);
                    var dir = Path.GetDirectoryName(resolution.Value.Path)!;
                    foreach (var reference in model.TextureRefs)
                    {
                        textures++;
                        if (!PartAssetResolver.ResolveTexture(dir, reference, map).Success)
                            unresolved++;
                    }
                }
                catch (Exception)
                {
                    parseFail++;
                }
            }
            _out.WriteLine($"{folder}: {parts.Count} parts; listed {listed}; without a model file {noModel}; model parse failures {parseFail}; texture references {textures}, unresolved {unresolved}; resources unknown {unknownResource}; "
                + $"tech node unknown {unknownTech}, none {noTech}; without a drag cube {noCube}; drag cubes computed {parts.Count(p => computedNames.Contains(p.Name))}, inline {parts.Count(p => p.TryGetDragCubes() is { Count: > 0 })}; parts with a B9 switch module {b9}");
            Assert.Equal(0, noModel);
            Assert.Equal(0, parseFail);
            Assert.Equal(0, unresolved);
            Assert.Equal(0, unknownResource);
            Assert.Equal(0, noCube);
            if (folder == "FuelTanksPlus")
            {
                Assert.Equal(parts.Count, listed);
                Assert.Equal(48, parts.Count);
            }
        }
    }

    /// <summary>Every FuelTanksPlus part alone on the pad: the session builds, the vessel stays put for four seconds.</summary>
    [InstallFact]
    public void Every_FuelTanksPlus_part_spawns_on_the_pad_and_stays_there()
    {
        var root = ModRoot();
        if (root == null)
            return;
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;
        var parts = PartsOf(catalogue, "FuelTanksPlus").ToList();
        if (parts.Count == 0)
            return;
        var folder = Path.Combine(Path.GetTempPath(), "periapsis-629-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var failures = new List<string>();
        foreach (var part in parts)
        {
            try
            {
                if (!TryFlyOnPad(root, catalogue, part, Path.Combine(folder, part.Name + ".craft"), out var why))
                    failures.Add(part.Name + ": " + why);
            }
            catch (Exception ex)
            {
                failures.Add(part.Name + ": " + ex.GetType().Name + " " + ex.Message);
            }
        }
        _out.WriteLine($"FuelTanksPlus on the pad: {parts.Count - failures.Count} of {parts.Count} spawn and stay; failures: {string.Join(" | ", failures)}");
        Assert.Empty(failures);
    }
}
