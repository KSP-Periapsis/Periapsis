// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.Json;
using Periapsis.ModHost;
using Periapsis.Mods.Fixtures;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 288: the plugin host. The plugins are built from <c>tests/Periapsis.Mods.*</c> and written into temp mod folders by the fixture builder.</summary>
[Trait("Tier", "Slow")]
public sealed class ModHostTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "periapsis-modhost-" + Guid.NewGuid().ToString("N"));
    private readonly string _mods;

    public ModHostTests()
    {
        _mods = ModFixtures.Write(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string Dll(string mod) => ModFolders.ListPlugins(Path.Combine(_mods, mod)).Single();

    [Fact]
    public void Load_register_run_unload_and_the_context_is_collected()
    {
        var catalogue = new ModCatalogue();
        var load = catalogue.LoadPlugin(Dll(ModFixtures.GoodMod), Path.Combine(_mods, ModFixtures.GoodMod));
        Assert.True(load.Success, load.Error);
        Assert.Equal("periapsis.demo-generator", load.PluginId);
        Assert.Equal(new[] { "ModuleDemoGenerator" }, catalogue.ModuleNames);

        var module = catalogue.CreateModule("ModuleDemoGenerator", new Dictionary<string, string> { ["rate"] = "2.5" });
        Assert.NotNull(module);
        var context = new SimpleModuleContext("demoPart") { DeltaTime = 0.5 }.WithTank("ElectricCharge", 0.0, 100.0);
        for (var i = 0; i < 10; i++)
            Assert.True(module!.Step(context));
        Assert.True(System.Math.Abs(context.GetResource("ElectricCharge") - 12.5) < 1e-9);

        var report = catalogue.UnloadPlugin("periapsis.demo-generator");
        Assert.NotNull(report);
        Assert.True(report!.Collected, $"context still alive after {report.GcRounds} GC rounds");
        Assert.Empty(catalogue.ModuleNames);
        Assert.False(module!.Active);
        Assert.False(module.Step(context));
    }

    [Fact]
    public void Repeated_load_and_unload_collects_every_context()
    {
        var catalogue = new ModCatalogue();
        for (var i = 0; i < 10; i++)
        {
            Assert.True(catalogue.LoadPlugin(Dll(ModFixtures.GoodMod), Path.Combine(_mods, ModFixtures.GoodMod)).Success);
            var report = catalogue.UnloadPlugin("periapsis.demo-generator");
            Assert.True(report!.Collected, "cycle " + i);
        }
    }

    [Fact]
    public void Failing_plugins_are_rejected_and_the_good_one_keeps_working()
    {
        var log = new List<string>();
        var catalogue = new ModCatalogue(log.Add);
        var results = ModFolders.LoadAll(catalogue, _mods).ToDictionary(r => r.Mod);

        Assert.True(results["b-demo"].Result.Success);
        Assert.Contains("deliberate failure in OnLoad", results["a-fail-load"].Result.Error);
        Assert.Contains("needs API level 99", results["d-fail-level"].Result.Error);
        Assert.False(results["e-fail-corrupt"].Result.Success);
        Assert.Contains("already registered", results["bb-fail-clash"].Result.Error);
        Assert.True(results["c-fail-step"].Result.Success); // it only fails later, at run time

        // Each of the four rejected plugins was unloaded and its load context collected, whichever way it failed (corrupt file, level, OnLoad throw, name clash).
        Assert.Equal(4, log.Count(l => l.Contains("context collected: True")));

        // The clash registered nothing and did not take the demo module's name away.
        Assert.Equal(new[] { "ModuleDemoGenerator", "ModuleThrowingOnStep" }, catalogue.ModuleNames);

        var good = catalogue.CreateModule("ModuleDemoGenerator", new Dictionary<string, string>());
        var bad = catalogue.CreateModule("ModuleThrowingOnStep", new Dictionary<string, string>());
        var context = new SimpleModuleContext("p") { DeltaTime = 1.0 }.WithTank("ElectricCharge", 0.0, 100.0);
        Assert.True(bad!.Step(context));
        Assert.True(bad.Step(context));
        Assert.False(bad.Step(context)); // third step throws, the plugin faults
        Assert.True(good!.Step(context)); // the demo plugin is unaffected
        Assert.Single(catalogue.Faults);

        var reaped = catalogue.ReapFaulted();
        Assert.Single(reaped);
        Assert.True(reaped[0].Collected);
        Assert.Equal(new[] { "ModuleDemoGenerator" }, catalogue.ModuleNames);
        Assert.False(bad.Active);
        Assert.True(good.Step(context));
        Assert.Equal(new[] { "periapsis.demo-generator" }, catalogue.PluginIds);
    }

    [Fact]
    public void The_demo_model_is_a_valid_gltf_cube()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(_mods, ModFixtures.GoodMod, "assets", ModFixtures.GltfFile)));
        var accessors = doc.RootElement.GetProperty("accessors");
        Assert.Equal(DemoGltf.VertexCount, accessors[0].GetProperty("count").GetInt32());
        Assert.Equal(DemoGltf.IndexCount, accessors[2].GetProperty("count").GetInt32());
        var uri = doc.RootElement.GetProperty("buffers")[0].GetProperty("uri").GetString()!;
        var bytes = Convert.FromBase64String(uri.Substring(uri.IndexOf(',') + 1));
        Assert.Equal(doc.RootElement.GetProperty("buffers")[0].GetProperty("byteLength").GetInt32(), bytes.Length);
        // Every index is below the vertex count, and every triangle winds counter-clockwise about its flat normal.
        var posBytes = DemoGltf.VertexCount * 12;
        var idxOffset = posBytes * 2;
        for (var t = 0; t < DemoGltf.IndexCount / 3; t++)
        {
            var v = new float[3][];
            for (var k = 0; k < 3; k++)
            {
                var index = BitConverter.ToUInt16(bytes, idxOffset + (t * 3 + k) * 2);
                Assert.True(index < DemoGltf.VertexCount);
                v[k] = new[] { BitConverter.ToSingle(bytes, index * 12), BitConverter.ToSingle(bytes, index * 12 + 4), BitConverter.ToSingle(bytes, index * 12 + 8) };
            }
            var e1 = new[] { v[1][0] - v[0][0], v[1][1] - v[0][1], v[1][2] - v[0][2] };
            var e2 = new[] { v[2][0] - v[0][0], v[2][1] - v[0][1], v[2][2] - v[0][2] };
            var cross = new[] { e1[1] * e2[2] - e1[2] * e2[1], e1[2] * e2[0] - e1[0] * e2[2], e1[0] * e2[1] - e1[1] * e2[0] };
            var centre = new[] { (v[0][0] + v[1][0] + v[2][0]) / 3, (v[0][1] + v[1][1] + v[2][1]) / 3, (v[0][2] + v[1][2] + v[2][2]) / 3 };
            Assert.True(cross[0] * centre[0] + cross[1] * centre[1] + cross[2] * centre[2] > 0.0, "triangle " + t + " faces inward");
        }
    }
}
