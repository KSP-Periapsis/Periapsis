// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.ModHost;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>mods</c> scenario (plan 288): the three demonstrations ADR-016 rests on, in the running Godot head with no install and no game.
/// <para>Arguments: <c>-mods-fixtures &lt;dir&gt;</c> (the mods folder written by <c>dotnet run --project tests/Periapsis.Mods.Fixtures -- &lt;dir&gt;</c>, the folder that holds
/// <c>b-demo</c> and the failing mods), <c>-out &lt;dir&gt;</c>. Writes <c>harness-mods.json</c> and <c>harness-mods.png</c>. Exit 1 outside the held values.</para>
/// <para>1. A plugin DLL built against <c>Periapsis.Api</c> loads into a collectible load context, registers a module, runs, unloads; the context is collected (weak reference,
/// forced collection rounds, counted). Then 20 load/unload cycles: every context collected, managed heap growth reported.</para>
/// <para>2. The mod folder's glTF model (authored in code by the fixture builder) and text shader are loaded at runtime and drawn: vertex count, bounds, the shader's colour read
/// back from the picture, then a shader parameter changed at run time and read back again. A resource pack (<c>.pck</c>) written at run time and mounted is tried as well.</para>
/// <para>3. Every mod folder is loaded, five of them failing in five ways; the good plugin keeps working, a module that throws at run time faults only its own plugin, and every
/// failed plugin's context is collected.</para>
/// </summary>
public sealed partial class ModsCheck : Node
{
    public const string Scenario = "mods";

    private const int SettleFrames = 6;
    private const int Cycles = 20;
    private const int Steps = 100_000;
    private const double ColourTolerance = 0.04;

    private string _outDir = "";
    private string _modsRoot = "";
    private int _frames;
    private int _phase;
    private Camera3D? _camera;
    private MeshInstance3D? _model;
    private ShaderMaterial? _material;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private Dictionary<string, object?> _assets = new();
    private string _gltfPath = "";
    private string _shaderPath = "";

    /// <summary>Builds the check from the command line; null (with the reason printed) when the fixtures folder is missing.</summary>
    public static ModsCheck? Create(string[] args)
    {
        string? Arg(string name)
        {
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        var mods = Arg("-mods-fixtures");
        if (string.IsNullOrWhiteSpace(mods) || !Directory.Exists(Path.Combine(mods, "b-demo")))
        {
            GD.PushError("-harness mods needs -mods-fixtures <mods folder> (write it with: dotnet run --project tests/Periapsis.Mods.Fixtures -- <dir>; the folder holds b-demo).");
            return null;
        }
        var outDir = Arg("-out") ?? OS.GetUserDataDir();
        Directory.CreateDirectory(outDir);
        return new ModsCheck { _modsRoot = mods, _outDir = outDir };
    }

    public override void _Ready()
    {
        try
        {
            RunPluginDemonstration();
            RunIsolationDemonstration();
            BuildAssetScene();
        }
        catch (Exception ex)
        {
            Fail("exception: " + ex);
            Finish();
        }
    }

    public override void _Process(double delta)
    {
        if (_phase >= 99)
            return;
        _frames++;
        if (_frames < SettleFrames)
            return;
        try
        {
            switch (_phase)
            {
                case 0:
                    ReadBack("shaderDefault");
                    _material!.SetShaderParameter("tint", new Color(0.2f, 0.8f, 0.3f));
                    _frames = 0;
                    _phase = 1;
                    break;
                case 1:
                    ReadBack("shaderRuntimeParameter");
                    SaveShot();
                    TryResourcePack();
                    _report["assets"] = _assets;
                    Finish();
                    break;
            }
        }
        catch (Exception ex)
        {
            Fail("exception: " + ex);
            Finish();
        }
    }

    // ----- demonstration 1 -----

    private void RunPluginDemonstration()
    {
        var log = new List<string>();
        var catalogue = new ModCatalogue(log.Add);
        var dir = Path.Combine(_modsRoot, "b-demo");
        var dll = ModFolders.ListPlugins(dir).Single();
        var before = LoadedModAssemblies();

        var load = catalogue.LoadPlugin(dll, dir);
        var during = LoadedModAssemblies();
        if (!load.Success)
        {
            _report["plugin"] = new Dictionary<string, object?> { ["loaded"] = false, ["error"] = load.Error, ["log"] = log };
            Fail("demo plugin did not load: " + load.Error);
            return;
        }
        var module = catalogue.CreateModule("ModuleDemoGenerator", new Dictionary<string, string> { ["rate"] = "2.5" });
        var context = new SimpleModuleContext("demoPart") { DeltaTime = 0.02 }.WithTank("ElectricCharge", 0.0, 1_000_000.0);
        var sw = Stopwatch.StartNew();
        var ok = 0;
        for (var i = 0; i < Steps; i++)
        {
            context.UniversalTime += context.DeltaTime;
            if (module!.Step(context))
                ok++;
        }
        var stepMs = sw.Elapsed.TotalMilliseconds;
        var charge = context.GetResource("ElectricCharge");
        var expected = 2.5 * 0.02 * Steps;
        var unload = catalogue.UnloadPlugin(load.PluginId)!;
        var after = LoadedModAssemblies();

        // Repeated cycles: every context must go, the managed heap must not grow with the count.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var heapBefore = GC.GetTotalMemory(true);
        var collected = 0;
        var rounds = new List<int>();
        var loadMs = new List<double>();
        var unloadMs = new List<double>();
        for (var i = 0; i < Cycles; i++)
        {
            var l = catalogue.LoadPlugin(dll, dir);
            loadMs.Add(l.LoadMs);
            var u = catalogue.UnloadPlugin(l.PluginId)!;
            unloadMs.Add(u.Ms);
            rounds.Add(u.GcRounds);
            if (u.Collected)
                collected++;
        }
        var heapAfter = GC.GetTotalMemory(true);

        _report["plugin"] = new Dictionary<string, object?>
        {
            ["loaded"] = load.Success,
            ["pluginId"] = load.PluginId,
            ["modules"] = load.Modules,
            ["firstLoadMs"] = Math.Round(load.LoadMs, 2),
            ["modAssembliesBefore"] = before,
            ["modAssembliesWhileLoaded"] = during,
            ["modAssembliesAfterUnload"] = after,
            ["steps"] = Steps,
            ["stepsOk"] = ok,
            ["stepMsTotal"] = Math.Round(stepMs, 2),
            ["stepMicrosecondsEach"] = Math.Round(stepMs * 1000.0 / Steps, 3),
            ["charge"] = charge,
            ["chargeExpected"] = expected,
            ["unloadCollected"] = unload.Collected,
            ["unloadGcRounds"] = unload.GcRounds,
            ["unloadMs"] = Math.Round(unload.Ms, 2),
            ["moduleActiveAfterUnload"] = module!.Active,
            ["cycles"] = Cycles,
            ["cyclesCollected"] = collected,
            ["cycleGcRoundsMax"] = rounds.Max(),
            ["cycleLoadMsMedian"] = Math.Round(Median(loadMs), 2),
            ["cycleUnloadMsMedian"] = Math.Round(Median(unloadMs), 2),
            ["heapBeforeBytes"] = heapBefore,
            ["heapAfterBytes"] = heapAfter,
            ["heapGrowthBytes"] = heapAfter - heapBefore,
            ["log"] = log,
        };

        Check(load.Success, "demo plugin did not load: " + load.Error);
        Check(before == 0 && during >= 1 && after == 0, $"plugin assemblies before/while/after = {before}/{during}/{after}, expected 0/>=1/0");
        Check(ok == Steps && Math.Abs(charge - expected) < 1e-6, $"module charge {charge} vs {expected}");
        Check(unload.Collected, $"context not collected after {unload.GcRounds} GC rounds");
        Check(!module.Active, "module still active after unload");
        Check(collected == Cycles, $"{collected} of {Cycles} cycles collected");
        Check(heapAfter - heapBefore < 4_000_000, $"managed heap grew {heapAfter - heapBefore} bytes over {Cycles} cycles");
    }

    private static int LoadedModAssemblies() =>
        AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name?.StartsWith("Periapsis.Mods.", StringComparison.Ordinal) == true
            && a.GetName().Name != "Periapsis.Mods.Fixtures");

    private static double Median(List<double> v)
    {
        var s = v.OrderBy(x => x).ToList();
        return s[s.Count / 2];
    }

    // ----- demonstration 3 -----

    private void RunIsolationDemonstration()
    {
        var log = new List<string>();
        var catalogue = new ModCatalogue(log.Add);
        var results = ModFolders.LoadAll(catalogue, _modsRoot);
        var perMod = results.Select(r => new Dictionary<string, object?>
        {
            ["mod"] = r.Mod,
            ["file"] = r.File,
            ["success"] = r.Result.Success,
            ["error"] = r.Result.Error,
            ["loadMs"] = Math.Round(r.Result.LoadMs, 2),
        }).ToList();

        var good = catalogue.CreateModule("ModuleDemoGenerator", new Dictionary<string, string>());
        var bad = catalogue.CreateModule("ModuleThrowingOnStep", new Dictionary<string, string>());
        var context = new SimpleModuleContext("p") { DeltaTime = 1.0 }.WithTank("ElectricCharge", 0.0, 100.0);
        var badResults = new List<bool>();
        for (var i = 0; i < 4; i++)
            badResults.Add(bad!.Step(context));
        var goodAfterFault = good!.Step(context);
        var reaped = catalogue.ReapFaulted();
        var goodAfterReap = good.Step(context);

        _report["isolation"] = new Dictionary<string, object?>
        {
            ["mods"] = perMod,
            ["throwingStepResults"] = badResults,
            ["goodStepAfterFault"] = goodAfterFault,
            ["goodStepAfterReap"] = goodAfterReap,
            ["faults"] = catalogue.Faults,
            ["faultedPluginCollected"] = reaped.Count == 1 && reaped[0].Collected,
            ["pluginsLeft"] = catalogue.PluginIds,
            ["modulesLeft"] = catalogue.ModuleNames,
            ["log"] = log,
        };

        var byMod = results.ToDictionary(r => r.Mod, r => r.Result);
        Check(byMod["b-demo"].Success, "the good plugin must load");
        foreach (var name in new[] { "a-fail-load", "bb-fail-clash", "d-fail-level", "e-fail-corrupt" })
            Check(!byMod[name].Success, name + " must be rejected");
        Check(byMod["c-fail-step"].Success, "the step-failing plugin loads (it fails later)");
        Check(badResults.SequenceEqual(new[] { true, true, false, false }), "the throwing module must run twice, throw on the third step and stay disabled");
        Check(goodAfterFault && goodAfterReap, "the good module must keep running after the other plugin faulted and was unloaded");
        Check(reaped.Count == 1 && reaped[0].Collected, "the faulted plugin's context must be collected");
        Check(catalogue.PluginIds.SequenceEqual(new[] { "periapsis.demo-generator" }), "only the good plugin must be left");
        // Every rejected plugin's context is collected too (logged by the catalogue as it unloads the half-loaded plugin).
        var rejectedCollected = log.Count(l => l.Contains("context collected: True"));
        ((Dictionary<string, object?>)_report["isolation"]!)["rejectedCollected"] = rejectedCollected;
        Check(rejectedCollected == 4, $"{rejectedCollected} of 4 rejected plugins' contexts collected");
    }

    // ----- demonstration 2 -----

    private void BuildAssetScene()
    {
        var assets = Path.Combine(_modsRoot, "b-demo", ModFolders.AssetsFolder);
        _gltfPath = Path.Combine(assets, "demo-part.gltf");
        _shaderPath = Path.Combine(assets, "demo-part.gdshader");

        var sw = Stopwatch.StartNew();
        var doc = new GltfDocument();
        var state = new GltfState();
        var error = doc.AppendFromFile(_gltfPath, state);
        Check(error == Error.Ok, "glTF load failed: " + error);
        var root = doc.GenerateScene(state);
        var gltfMs = sw.Elapsed.TotalMilliseconds;
        AddChild(root);
        _model = FindMesh(root);
        Check(_model is not null, "the glTF scene has no mesh");
        if (_model is null)
            return;

        var arrays = _model.Mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
        var aabb = _model.Mesh.GetAabb();
        // glTF colours are linear; Godot's albedo colour is the display (sRGB) form.
        var original = (_model.Mesh.SurfaceGetMaterial(0) as BaseMaterial3D)?.AlbedoColor.SrgbToLinear();

        sw.Restart();
        var shader = new Shader { Code = File.ReadAllText(_shaderPath) };
        _material = new ShaderMaterial { Shader = shader };
        _model.MaterialOverride = _material;
        var shaderMs = sw.Elapsed.TotalMilliseconds;

        _camera = new Camera3D { Position = new Vector3(0, 0, 3) };
        AddChild(_camera);
        _camera.MakeCurrent();
        RenderingServer.SetDefaultClearColor(new Color(0, 0, 0));

        _assets = new Dictionary<string, object?>
        {
            ["gltfLoadMs"] = Math.Round(gltfMs, 2),
            ["shaderCompileMsApi"] = Math.Round(shaderMs, 2),
            ["meshInstances"] = CountMeshes(root),
            ["vertices"] = vertices.Length,
            ["indices"] = indices.Length,
            ["aabbSize"] = new[] { aabb.Size.X, aabb.Size.Y, aabb.Size.Z },
            ["materialAlbedo"] = original is { } c ? new[] { c.R, c.G, c.B } : null,
            ["shaderMode"] = shader.GetMode().ToString(),
            ["shaderParameters"] = shader.GetShaderUniformList().Select(v => v.ToString()).ToList(),
        };
        Check(vertices.Length == 24 && indices.Length == 36, $"model has {vertices.Length} vertices and {indices.Length} indices, expected 24 and 36");
        Check(Math.Abs(aabb.Size.X - 1f) < 1e-4 && Math.Abs(aabb.Size.Y - 1f) < 1e-4 && Math.Abs(aabb.Size.Z - 1f) < 1e-4, "model bounds are not a unit cube");
        Check(original is { } o && Math.Abs(o.R - 0.2f) < 0.01 && Math.Abs(o.G - 0.4f) < 0.01 && Math.Abs(o.B - 0.9f) < 0.01, "the glTF material colour was not read");
    }

    private static MeshInstance3D? FindMesh(Node n)
    {
        if (n is MeshInstance3D m)
            return m;
        foreach (var child in n.GetChildren())
        {
            if (FindMesh(child) is { } found)
                return found;
        }
        return null;
    }

    private static int CountMeshes(Node n) => (n is MeshInstance3D ? 1 : 0) + n.GetChildren().Sum(CountMeshes);

    private void ReadBack(string key)
    {
        var image = GetViewport().GetTexture().GetImage();
        var centre = image.GetPixel(image.GetWidth() / 2, image.GetHeight() / 2);
        var corner = image.GetPixel(4, 4);
        var expected = key == "shaderDefault" ? new Color(0.9f, 0.1f, 0.1f) : new Color(0.2f, 0.8f, 0.3f);
        var error = Math.Max(Math.Abs(centre.R - expected.R), Math.Max(Math.Abs(centre.G - expected.G), Math.Abs(centre.B - expected.B)));
        _assets[key] = new Dictionary<string, object?>
        {
            ["centre"] = new[] { centre.R, centre.G, centre.B },
            ["expected"] = new[] { expected.R, expected.G, expected.B },
            ["maxChannelError"] = Math.Round(error, 4),
            ["background"] = new[] { corner.R, corner.G, corner.B },
        };
        Check(error < ColourTolerance, $"{key}: centre pixel ({centre.R:F3}, {centre.G:F3}, {centre.B:F3}) is not the shader's colour ({expected.R:F2}, {expected.G:F2}, {expected.B:F2})");
        Check(corner.R + corner.G + corner.B < 0.05f, key + ": background is not black");
    }

    private void SaveShot()
    {
        var image = GetViewport().GetTexture().GetImage();
        image.SavePng(Path.Combine(_outDir, "harness-mods.png"));
    }

    /// <summary>Writes a resource pack at run time, mounts it and loads the shader from it (no import step: a text shader is a plain resource).</summary>
    private void TryResourcePack()
    {
        var pck = new Dictionary<string, object?>();
        _assets["resourcePack"] = pck;
        try
        {
            var path = Path.Combine(_outDir, "demo-mod.pck");
            if (File.Exists(path))
                File.Delete(path);
            var packer = new PckPacker();
            var start = packer.PckStart(path);
            var add = packer.AddFile("res://mods/b-demo/demo-part.gdshader", _shaderPath);
            var flush = packer.Flush(true);
            var mounted = ProjectSettings.LoadResourcePack(path);
            var shader = ResourceLoader.Load<Shader>("res://mods/b-demo/demo-part.gdshader");
            pck["start"] = start.ToString();
            pck["addFile"] = add.ToString();
            pck["flush"] = flush.ToString();
            pck["mounted"] = mounted;
            pck["bytes"] = new FileInfo(path).Length;
            pck["shaderLoaded"] = shader is not null;
            pck["shaderCodeMatches"] = shader is not null && shader.Code == File.ReadAllText(_shaderPath);
        }
        catch (Exception ex)
        {
            pck["error"] = ex.GetType().Name + ": " + ex.Message;
        }
    }

    private void Check(bool ok, string message)
    {
        if (!ok)
            _failures.Add(message);
    }

    private void Fail(string message) => _failures.Add(message);

    private void Finish()
    {
        _phase = 99;
        _report["failures"] = _failures;
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-mods.json"), JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        foreach (var f in _failures)
            GD.PushError("mods: " + f);
        GD.Print($"mods: {(_failures.Count == 0 ? "passed" : _failures.Count + " failure(s)")}");
        GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
