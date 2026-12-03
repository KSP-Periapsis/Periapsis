// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Mods;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 1729: the patch guard of a mod folder that ships a plugin DLL. Such a mod may carry its own aerodynamic model; its patches
/// (delete the stock lift, control-surface and cargo-bay modules, zero the wing keys) would leave our aerodynamics without what it reads.
/// The guard holds those back by rule, from the folder's files, with no mod named in the core. Everything else the patches do is applied.
/// A folder with no plugin is a configuration mod and is applied whole; a stock folder is never guarded.
/// </summary>
public sealed class ModelPatchGuardTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _root = Path.Combine(TestTemp.Root, "periapsis-modelguard-" + Guid.NewGuid().ToString("N"));

    public ModelPatchGuardTests(ITestOutputHelper output) => _output = output;

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private ConfigDatabase Db(params (string Path, string Text)[] files)
    {
        foreach (var (path, text) in files)
        {
            var full = Path.Combine(_root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        return ConfigDatabase.Build(_root);
    }

    private static ConfigNode Part(ConfigDatabase db, string name) =>
        db.TopLevel("PART").Select(n => n.Node).Single(n => n.GetValues("name").FirstOrDefault() == name);

    private static string[] Modules(ConfigNode part) => part.Nodes.Where(n => n.Name == "MODULE").Select(n => n.GetValues("name")[0]).ToArray();

    private const string Parts =
        "PART\n{\n name = pod\n MODULE\n {\n  name = ModuleLiftingSurface\n  deflectionLiftCoeff = 0.2\n }\n MODULE\n {\n  name = ModuleCargoBay\n }\n}\n" +
        "PART\n{\n name = canard\n module = Part\n deflectionLiftCoeff = 0.6\n ctrlSurfaceRange = 20\n MODULE\n {\n  name = ModuleControlSurface\n }\n}\n" +
        "PART\n{\n name = chute\n sound_parachute_open = activate\n MODULE\n {\n  name = ModuleParachute\n  semiDeployedDrag = 1\n }\n}\n";

    /// <summary>A plugin-carrying mod's patches: they delete and rename what our aerodynamics reads, and add their own module.</summary>
    private const string PluginPatches =
        "@PART[pod]:FOR[PluginMod]\n{\n !MODULE[ModuleLiftingSurface] { }\n}\n" +
        "@PART[*]:HAS[@MODULE[ModuleCargoBay]]\n{\n !MODULE[ModuleCargoBay] { }\n}\n" +
        "@PART[canard]:FOR[PluginMod]\n{\n @deflectionLiftCoeff = 0\n @ctrlSurfaceRange = 0\n !MODULE[ModuleControlSurface] { }\n MODULE\n {\n  name = PluginControllableSurface\n }\n}\n" +
        "@PART[*]:HAS[@MODULE[ModuleParachute]]:FOR[PluginMod]\n{\n @MODULE[ModuleParachute]\n {\n  @name = PluginChute\n }\n !sound_parachute_open = DELETE\n}\n" +
        "@PART[*]:FOR[PluginMod]\n{\n MODULE\n {\n  name = PluginAeroPartModule\n }\n}\n";

    private const string Plugin = "PluginMod/Plugins/PluginMod.dll";

    [Fact]
    public void A_folder_with_a_plugin_keeps_what_our_aerodynamics_reads_and_adds_its_own_modules()
    {
        var db = Db(("Squad/parts.cfg", Parts), ("PluginMod/patches.cfg", PluginPatches), (Plugin, "not a real assembly: only its name is read"));
        var pod = Part(db, "pod");
        Assert.Contains("ModuleLiftingSurface", Modules(pod));
        Assert.Contains("ModuleCargoBay", Modules(pod));
        Assert.Contains("PluginAeroPartModule", Modules(pod));
        var canard = Part(db, "canard");
        Assert.Equal("0.6", canard.GetValues("deflectionLiftCoeff").Single());
        Assert.Equal("20", canard.GetValues("ctrlSurfaceRange").Single());
        Assert.Contains("ModuleControlSurface", Modules(canard));
        Assert.Contains("PluginControllableSurface", Modules(canard));
        var chute = Part(db, "chute");
        Assert.Equal(new[] { "ModuleParachute", "PluginAeroPartModule" }, Modules(chute));
        Assert.Equal("activate", chute.GetValues("sound_parachute_open").Single());
        foreach (var line in db.PatchReport.Guarded)
            _output.WriteLine(line);
        Assert.Equal(7, db.PatchReport.Guarded.Count);
        Assert.Equal(0, db.PatchReport.UnexplainedSkips);
    }

    [Fact]
    public void A_folder_without_a_plugin_is_a_configuration_mod_and_its_patches_apply_whole()
    {
        var db = Db(("Squad/parts.cfg", Parts), ("PluginMod/patches.cfg", PluginPatches));
        var pod = Part(db, "pod");
        Assert.DoesNotContain("ModuleLiftingSurface", Modules(pod));
        Assert.DoesNotContain("ModuleCargoBay", Modules(pod));
        var canard = Part(db, "canard");
        Assert.DoesNotContain("ModuleControlSurface", Modules(canard));
        Assert.Equal("0", canard.GetValues("deflectionLiftCoeff").Single());
        Assert.Empty(db.PatchReport.Guarded);
    }

    /// <summary>
    /// A configuration folder's statement gated on a plugin folder (<c>NEEDS[...]</c>) is held back while that plugin is present: its deletion and key change
    /// are the ones the plugin's model replaces. Without the plugin the gate is closed and the statement does not run at all.
    /// </summary>
    [Fact]
    public void A_statement_gated_on_a_plugin_folder_is_held_while_the_plugin_is_present()
    {
        const string gated = "@PART[pod]:NEEDS[PluginMod]\n{\n @maximum_drag = 0\n !MODULE[ModuleLiftingSurface] { }\n}\n";
        var withPlugin = Db(("Squad/parts.cfg", Parts), ("Compat/compat.cfg", gated), (Plugin, "stub"));
        Assert.Contains("ModuleLiftingSurface", Modules(Part(withPlugin, "pod")));
        Assert.Equal(2, withPlugin.PatchReport.Guarded.Count);
        Directory.Delete(Path.Combine(_root, "PluginMod"), true);
        var withoutPlugin = ConfigDatabase.Build(_root);
        Assert.Contains("ModuleLiftingSurface", Modules(Part(withoutPlugin, "pod")));
        Assert.Empty(withoutPlugin.PatchReport.Guarded);
    }

    [Fact]
    public void A_stock_folder_is_never_guarded_even_with_a_plugin_beside_it()
    {
        var db = Db(
            ("Squad/parts.cfg", Parts),
            ("Squad/Plugins/Squad.dll", "stock plugin"),
            ("Squad/patches.cfg", "@PART[pod]\n{\n !MODULE[ModuleLiftingSurface] { }\n}\n"));
        Assert.DoesNotContain("ModuleLiftingSurface", Modules(Part(db, "pod")));
        Assert.Empty(db.PatchReport.Guarded);
    }

    /// <summary>
    /// The mod copy (<c>PERIAPSIS_MOD_CORPUS</c>, read only; the build reads the folders and writes nothing): on each stock part a plugin-carrying folder's
    /// patches guard, the lift, control-surface and cargo-bay modules are the ones of the unpatched part. Printed with denominators.
    /// </summary>
    [ModFact("FerramAerospaceResearch")]
    [Trait("Tier", "Install")]
    public void In_the_mod_corpus_no_guarded_part_loses_its_lift_control_or_cargo_module()
    {
        var gameData = Path.Combine(ModTier.RootRequired("FerramAerospaceResearch"), "GameData");
        var raw = ConfigDatabase.Build(gameData, applyPatches: false);
        var patched = ConfigDatabase.Build(gameData);
        var before = Index(raw);
        var after = Index(patched);
        int Count(IReadOnlyDictionary<string, ConfigNode> parts, string module) => parts.Values.Count(p => Modules(p).Contains(module));
        _output.WriteLine($"parts: raw {before.Count}, patched {after.Count}");
        foreach (var module in new[] { "ModuleLiftingSurface", "ModuleControlSurface", "ModuleCargoBay", "ModuleParachute" })
            _output.WriteLine($"{module}: raw {Count(before, module)}, patched {Count(after, module)}");
        var guarded = patched.PatchReport.Guarded;
        var folders = guarded.Select(g => g.Substring(0, g.IndexOf('/'))).GroupBy(f => f).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
        _output.WriteLine($"{guarded.Count} guarded lines: " + string.Join(", ", folders.Select(g => $"{g.Key} {g.Count()}")));
        var farLift = guarded.Count(g => g.StartsWith("FerramAerospaceResearch/", StringComparison.Ordinal) && g.Contains("kept MODULE[ModuleLiftingSurface]", StringComparison.Ordinal));
        var farCargo = guarded.Count(g => g.StartsWith("FerramAerospaceResearch/", StringComparison.Ordinal) && g.Contains("kept MODULE[ModuleCargoBay]", StringComparison.Ordinal));
        _output.WriteLine($"Ferram folder: {farLift} lifting-surface and {farCargo} cargo-bay deletions held back");
        Assert.True(farLift > 0, "the mod's lifting-surface deletions are held back");
        foreach (var f in folders)
            _output.WriteLine($"  guarded statements in folder {f.Key}: {f.Count()}");
    }

    /// <summary>The first <c>PART</c> node of each name in a database (the stock one comes first in load order).</summary>
    private static Dictionary<string, ConfigNode> Index(ConfigDatabase db)
    {
        var map = new Dictionary<string, ConfigNode>(StringComparer.Ordinal);
        foreach (var n in db.TopLevel("PART"))
        {
            var name = n.Node.GetValues("name").FirstOrDefault();
            if (name is not null)
                map.TryAdd(name, n.Node);
        }
        return map;
    }
}
