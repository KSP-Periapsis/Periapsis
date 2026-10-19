// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 373: the part-light scripts of the <c>gearlights</c> scenario, chosen by the environment variable <c>PERIAPSIS_LIGHTS_SCRIPT</c> (without it the scenario is plan 280's gear-lamp
/// measurement, unchanged). Run at night (<c>-sun-elevation -15</c>) on the runway.
/// <list type="bullet">
/// <item><b>aeris</b> (<c>-craft "Ships/SPH/Aeris 4A.craft"</c>): the lights off and on from the same view, the gear lamp and flare close, the cockpit window and panel glow close, with the lens and cabin
/// emission colours read off the materials, the lights' energy and visibility, and the EC the lights draw.</item>
/// <item><b>hover</b> (the same craft): the highlight on a landing gear, the way it was (every mesh including the flare, lit) and the way it is, and a ray through the flare that must hit the leg or nothing.</item>
/// <item><b>many</b> (<c>-craft</c> a craft file with many lamps): the lamps lit at each limit of "Maximum active lights", the real lights, the GPU and frame time, and a camera walk past the limit counting
/// how often a lamp changes between real and glow only (the hysteresis).</item>
/// </list>
/// </summary>
public sealed partial class LookCheck
{
    /// <summary>The environment variable that picks a plan 373 script.</summary>
    public const string LightsScriptVariable = "PERIAPSIS_LIGHTS_SCRIPT";

    private readonly string? _lightsScript = System.Environment.GetEnvironmentVariable(LightsScriptVariable);
    private readonly List<(string Name, int Wait, Action Act)> _lightSteps = new();
    private readonly Dictionary<string, object?> _lightReport = new();
    private int _lightStep = -1;
    private int _lightWait;
    private bool _lightsReady;

    private bool LightsScript => _scenario == Harness.GearLightsScenario && !string.IsNullOrEmpty(_lightsScript);

    private void TickLightsScript()
    {
        if (!_lightsReady)
        {
            _lightsReady = true;
            BuildLightSteps();
            _session.SetAllLights(DemoFreePlaySession.PrimaryVesselIndex, false);
            _lightStep = 0;
            _lightWait = 20;
            return;
        }
        _frameHook?.Invoke();
        if (_lightWait > 0)
        {
            _lightWait--;
            return;
        }
        if (_lightStep >= _lightSteps.Count)
        {
            _report = _lightReport;
            _done = true;
            return;
        }
        var step = _lightSteps[_lightStep++];
        step.Act();
        _lightWait = step.Wait;
    }

    private void Shot(string name) => _grab().SavePng(Path.Combine(_outDir, name + ".png"));

    private Node3D? PartHolder(string partName) => _vessel.PartNodes.FirstOrDefault(n => n.Name == partName);

    private int PartIndex(string partName) => _vessel.PartNodes.ToList().FindIndex(n => n.Name == partName);

    private Vector3 NoseDirection(Vector3 up)
    {
        // The craft's nose: from the middle of the parts to the cockpit, flattened onto the ground.
        var cockpit = PartHolder("Mark1Cockpit");
        var centre = _vessel.PartNodes.Aggregate(Vector3.Zero, (sum, n) => sum + n.GlobalPosition) / Math.Max(1, _vessel.PartNodes.Count);
        var forward = cockpit is null ? -_vessel.Root.GlobalBasis.Z : cockpit.GlobalPosition - centre;
        forward -= up * forward.Dot(up);
        return forward.LengthSquared() < 1e-9 ? Vector3.Forward : forward.Normalized();
    }

    private void BuildLightSteps()
    {
        switch (_lightsScript)
        {
            case "aeris":
                BuildAerisSteps();
                break;
            case "hover":
                BuildHoverSteps();
                break;
            case "many":
                BuildManySteps();
                break;
            default:
                throw new InvalidOperationException($"{LightsScriptVariable}: unknown script '{_lightsScript}' (aeris, hover, many)");
        }
    }

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

    private Dictionary<string, object?> ReadLights(string tag)
    {
        var parts = new List<object>();
        var lit = 0;
        var visible = 0;
        double maxLens = 0, maxCabin = 0;
        for (var i = 0; i < _vessel.Lights.Count; i++)
        {
            if (_vessel.Lights[i] is not { } lights)
                continue;
            lit += lights.Lights.Count(l => l.Visible && l.LightEnergy > 0);
            visible += lights.Lights.Count(l => l.Visible);
            var lens = lights.LensColour;
            var cabin = lights.CabinColour;
            maxLens = Math.Max(maxLens, lens is { } l1 ? Math.Max(l1.R, Math.Max(l1.G, l1.B)) : 0);
            maxCabin = Math.Max(maxCabin, cabin is { } c1 ? Math.Max(c1.R, Math.Max(c1.G, c1.B)) : 0);
            parts.Add(new Dictionary<string, object?>
            {
                ["part"] = _vessel.PartNodes[i].Name.ToString(),
                ["isOn"] = lights.IsOn,
                ["level"] = Round(lights.Level),
                ["cabinLevel"] = Round(lights.ColourLevel),
                ["lightNodes"] = lights.Lights.Count,
                ["lightEnergy"] = lights.Lights.Count > 0 ? Round(lights.Lights[0].LightEnergy) : 0,
                ["lightVisible"] = lights.Lights.Count > 0 && lights.Lights[0].Visible,
                ["lightRange"] = lights.Lights.Count > 0 ? Round(lights.Range(0)) : 0,
                ["flareDrawn"] = lights.EffectMeshes.Count > 0 && lights.EffectMeshes.All(m => m.Visible),
                ["flareMeshes"] = lights.EffectMeshes.Count,
                ["glowSprites"] = lights.GlowSprites.Count(g => g.Visible),
                ["flareInfo"] = string.Join("; ", lights.EffectMeshes.Select(FlareInfo)),
                ["lensSurfaces"] = lights.LensSurfaces,
                ["lensColour"] = lens is { } lc ? $"{F(lc.R)},{F(lc.G)},{F(lc.B)}" : null,
                ["cabinSurfaces"] = lights.CabinSurfaces,
                ["cabinColour"] = cabin is { } cc ? $"{F(cc.R)},{F(cc.G)},{F(cc.B)}" : null,
            });
        }
        return new Dictionary<string, object?>
        {
            ["tag"] = tag,
            ["lightNodesVisible"] = visible,
            ["lightNodesLitWithEnergy"] = lit,
            ["maxLensEmission"] = Round(maxLens),
            ["maxCabinEmission"] = Round(maxCabin),
            ["sessionLightsOn"] = _session.LightsOn,
            ["parts"] = parts,
        };
    }

    // ---- aeris ---------------------------------------------------------------------------------------------------------

    private static string FlareInfo(MeshInstance3D m)
    {
        var box = m.Mesh!.GetAabb();
        var mat = m.GetSurfaceOverrideMaterial(0) ?? m.Mesh.SurfaceGetMaterial(0);
        var std = mat as BaseMaterial3D;
        return $"vis={m.Visible} transp={m.Transparency:F2} size=({box.Size.X:F3},{box.Size.Y:F3},{box.Size.Z:F3}) scale={m.GlobalTransform.Basis.Scale.X:F2} blend={std?.BlendMode} cull={std?.CullMode} albedo={std?.AlbedoColor} tex={(std?.AlbedoTexture is { } t ? $"{t.GetWidth()}x{t.GetHeight()}" : "none")} shading={std?.ShadingMode}";
    }

    private void BuildAerisSteps()
    {
        var up = SiteUp();
        var reads = new List<object>();
        _lightReport["reads"] = reads;
        Vector3 centre() => _vessel.PartNodes.Aggregate(Vector3.Zero, (sum, n) => sum + n.GlobalPosition) / Math.Max(1, _vessel.PartNodes.Count);
        void Overview()
        {
            var forward = NoseDirection(up);
            var side = up.Cross(forward).Normalized();
            var c = centre();
            _camera.SetFreeView(c + forward * 13.0 + side * 7.0 + up * 3.5, c + up * 0.3, up);
        }
        void Cockpit()
        {
            var forward = NoseDirection(up);
            var side = up.Cross(forward).Normalized();
            var cockpit = PartHolder("Mark1Cockpit")!.GlobalPosition;
            _camera.SetFreeView(cockpit + forward * 3.2 + side * 1.6 + up * 1.3, cockpit + up * 0.15, up);
        }
        void Gear()
        {
            var gear = _vessel.Lights.Select((l, i) => (l, i)).First(p => p.l is { } && p.l.Lights.Count > 0 && _vessel.PartNodes[p.i].Name.ToString().Contains("Gear")).l!;
            PlaceGearCamera(gear.Lights[0], close: true);
        }
        _lightSteps.Add(("overview off", 30, () => { Overview(); }));
        _lightSteps.Add(("shot off", 0, () => { Shot("lights-aeris-off"); reads.Add(ReadLights("off")); }));
        _lightSteps.Add(("lights on", 0, () => { _lightReport["toggleRefusal"] = _session.ToggleAllLights(); }));
        _lightSteps.Add(("mid fade", 12, () => { }));
        _lightSteps.Add(("read mid fade", 0, () => reads.Add(ReadLights("fading (12 frames)"))));
        _lightSteps.Add(("settle on", 90, () => { }));
        _lightSteps.Add(("shot on", 0, () => { Shot("lights-aeris-on"); reads.Add(ReadLights("on")); }));
        _lightSteps.Add(("cockpit on", 30, () => Cockpit()));
        _lightSteps.Add(("shot cockpit on", 0, () => Shot("lights-cockpit-on")));
        _lightSteps.Add(("gear on", 30, () => Gear()));
        _lightSteps.Add(("shot gear on", 0, () => Shot("lights-gear-on")));
        void GearFar(double metres)
        {
            var gear = _vessel.Lights.Select((l, i) => (l, i)).First(p => p.l is { } && p.l.Lights.Count > 0 && _vessel.PartNodes[p.i].Name.ToString().Contains("Gear")).l!;
            var at = gear.Lights[0].GlobalPosition;
            var forward = NoseDirection(up);
            var side = up.Cross(forward).Normalized();
            _camera.SetFreeView(at + forward * metres + side * (metres * 0.25) + up * 2.0, at, up);
        }
        _lightSteps.Add(("gear far 40", 30, () => GearFar(40.0)));
        _lightSteps.Add(("shot gear far 40", 0, () => Shot("lights-gear-far40-on")));
        _lightSteps.Add(("gear far 150", 30, () => GearFar(150.0)));
        _lightSteps.Add(("shot gear far 150", 0, () => { Shot("lights-gear-far150-on"); reads.Add(ReadLights("on, far")); }));
        _lightSteps.Add(("lights off", 0, () => _session.ToggleAllLights()));
        _lightSteps.Add(("settle off", 120, () => { }));
        _lightSteps.Add(("cockpit off", 20, () => Cockpit()));
        _lightSteps.Add(("shot cockpit off", 0, () => { Shot("lights-cockpit-off"); reads.Add(ReadLights("off again")); }));
        _lightSteps.Add(("gear off", 20, () => Gear()));
        _lightSteps.Add(("shot gear off", 0, () => Shot("lights-gear-off")));
    }

    // ---- hover ---------------------------------------------------------------------------------------------------------

    private void BuildHoverSteps()
    {
        var up = SiteUp();
        var index = -1;
        List<MeshInstance3D> all = new();
        void Place()
        {
            index = _vessel.Lights.Select((l, i) => (l, i)).First(p => p.l is { } && p.l.Lights.Count > 0 && _vessel.PartNodes[p.i].Name.ToString().Contains("Gear")).i;
            var light = _vessel.Lights[index]!.Lights[0];
            PlaceGearCamera(light, close: false);
            var d = (_camera.GlobalPosition - light.GlobalPosition);
            var side = up.Cross(NoseDirection(up)).Normalized();
            // Closer than the wide view: the leg and its lamp fill the frame.
            _camera.SetFreeView(light.GlobalPosition + NoseDirection(up) * 2.2 + side * (d.Dot(side) >= 0 ? 1.6 : -1.6) + up * 0.7, light.GlobalPosition - up * 0.2, up);
            all = MeshesUnder(_vessel.PartNodes[index]).Where(m => m.Mesh is not null).ToList();
        }
        _lightSteps.Add(("place", 20, Place));
        _lightSteps.Add(("lights on", 0, () => _session.SetAllLights(DemoFreePlaySession.PrimaryVesselIndex, true)));
        _lightSteps.Add(("settle", 60, () => { }));
        _lightSteps.Add(("before: legacy highlight on every mesh", 6, () =>
        {
            // What it was: the highlight on every mesh of the part, the flare quad included.
            var material = Ui.UiKit.PartHighlightMaterial();
            foreach (var mesh in all)
                mesh.MaterialOverlay = material;
        }));
        _lightSteps.Add(("shot before", 0, () => Shot("lights-hover-before")));
        _lightSteps.Add(("clear", 0, () =>
        {
            foreach (var mesh in all)
                mesh.MaterialOverlay = null;
        }));
        _lightSteps.Add(("after: the part highlight as the picker applies it", 0, () => _vessel.HeatTints[index]!.SetHighlight(true)));
        _lightSteps.Add(("wait", 8, () => { }));
        _lightSteps.Add(("shot after", 0, () =>
        {
            Shot("lights-hover-after");
            var heat = _vessel.HeatTints[index]!;
            var effects = all.Where(m => m.HasMeta(PartLightNodes.EffectMeta)).ToList();
            var lenses = all.Where(m => m.HasMeta(PartLightNodes.LensMeta)).ToList();
            _lightReport["partMeshes"] = all.Count;
            _lightReport["highlightedMeshes"] = heat.Meshes.Count;
            _lightReport["highlightOnFlare"] = effects.Count(m => m.MaterialOverlay is not null);
            _lightReport["highlightOnLens"] = lenses.Count(m => m.MaterialOverlay is not null);
            _lightReport["flareMeshes"] = effects.Count;
            _lightReport["lensMeshes"] = lenses.Count;
            // A ray from the camera through the flare's centre must not stop at the flare (or the lens): the part's own leg, or nothing.
            var cast = new MeshRayCast();
            var rays = new List<object>();
            foreach (var mesh in effects.Concat(lenses))
            {
                var target = mesh.GlobalTransform * mesh.GetAabb().GetCenter();
                var origin = _camera.GlobalPosition;
                var hit = cast.TryCast(_vessel.PickMeshes(), origin, (target - origin).Normalized(), out _, out var hitMesh);
                var blocked = hit && (hitMesh!.HasMeta(PartLightNodes.EffectMeta) || hitMesh.HasMeta(PartLightNodes.LensMeta));
                rays.Add(new Dictionary<string, object?> { ["mesh"] = mesh.Name.ToString(), ["rayHit"] = hit ? hitMesh!.Name.ToString() : null, ["hitIsLightMesh"] = blocked });
                _failed |= blocked;
            }
            _lightReport["rays"] = rays;
            _failed |= effects.Count == 0 || effects.Any(m => m.MaterialOverlay is not null) || lenses.Any(m => m.MaterialOverlay is not null);
        }));
        _lightSteps.Add(("off", 0, () => { _vessel.HeatTints[index]!.SetHighlight(false); _session.SetAllLights(DemoFreePlaySession.PrimaryVesselIndex, false); }));
        _lightSteps.Add(("settle off", 90, () => { }));
        _lightSteps.Add(("read off", 0, () =>
        {
            Shot("lights-hover-off");
            var effects = all.Where(m => m.HasMeta(PartLightNodes.EffectMeta)).ToList();
            _lightReport["flareDrawnWhenOff"] = effects.Count(m => m.IsVisibleInTree());
            _failed |= effects.Any(m => m.IsVisibleInTree());
        }));
    }

    // ---- many ----------------------------------------------------------------------------------------------------------

    private void BuildManySteps()
    {
        var up = SiteUp();
        var limits = new List<object>();
        _lightReport["limits"] = limits;
        var gpuRid = _camera.GetViewport().GetViewportRid();
        var frameMs = new List<double>();
        var gpuMs = new List<double>();
        ulong last = 0;
        var samplingLimit = 0;
        var sampling = false;
        var changeTotal = 0;
        var changeFrames = 0;
        var walking = false;
        var walkIndex = 0;
        Vector3 centre() => _vessel.PartNodes.Aggregate(Vector3.Zero, (sum, n) => sum + n.GlobalPosition) / Math.Max(1, _vessel.PartNodes.Count);
        void View()
        {
            var forward = NoseDirection(up);
            var side = up.Cross(forward).Normalized();
            var c = centre();
            _camera.SetFreeView(c + forward * 6.5 + side * 5.5 + up * 4.0, c - forward * 1.0, up);
        }
        void Begin(int limit)
        {
            _vessel.MaxActiveLights = limit;
            samplingLimit = limit;
            frameMs.Clear();
            gpuMs.Clear();
            changeTotal = 0;
            sampling = true;
            last = Time.GetTicksUsec();
            _lightReport["sampling"] = limit;
        }
        void End(string tag)
        {
            sampling = false;
            limits.Add(new Dictionary<string, object?>
            {
                ["limit"] = samplingLimit,
                ["tag"] = tag,
                ["lampsLit"] = _vessel.LightBudgetState.Lit,
                ["realLights"] = _vessel.LightBudgetState.Real,
                ["lightNodesVisible"] = _vessel.Lights.Where(l => l is not null).Sum(l => l!.Lights.Count(x => x.Visible)),
                ["glowOnly"] = _vessel.LightBudgetState.Lit - _vessel.LightBudgetState.Real,
                ["frameMsMean"] = Round(frameMs.Count > 0 ? frameMs.Average() : double.NaN),
                ["gpuMsMean"] = Round(gpuMs.Count > 0 ? gpuMs.Average() : double.NaN),
                ["gpuMsMedian"] = Round(gpuMs.Count > 0 ? gpuMs.OrderBy(v => v).ElementAt(gpuMs.Count / 2) : double.NaN),
                ["stateChanges"] = changeTotal,
            });
        }
        _frameHook = () =>
        {
            if (sampling)
            {
                var now = Time.GetTicksUsec();
                frameMs.Add((now - last) / 1000.0);
                last = now;
                gpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(gpuRid));
                changeTotal += _vessel.LightBudgetState.Changes;
            }
            if (walking)
            {
                // A walk along the row of lamps at a pace of 2 cm a frame: the nearest lamps change, one at a time.
                var forward = NoseDirection(up);
                var side = up.Cross(forward).Normalized();
                var c = centre();
                var t = walkIndex++;
                var pos = c - forward * 14.0 + forward * (t * 0.02) + side * 3.0 + up * 2.0;
                _camera.SetFreeView(pos, pos + forward * 6.0 - up * 1.5, up);
                if (_vessel.LightBudgetState.Changes > 0)
                    changeFrames++;
            }
        };
        _lightSteps.Add(("view", 20, View));
        // Three rounds over every setting, interleaved (other programs share the GPU and its load drifts): per setting the median of the rounds' medians is the reading.
        var medians = new SortedDictionary<int, List<double>>();
        var means = new SortedDictionary<int, List<double>>();
        void Record(int key)
        {
            if (!medians.TryGetValue(key, out var m)) medians[key] = m = new List<double>();
            if (!means.TryGetValue(key, out var a)) means[key] = a = new List<double>();
            if (gpuMs.Count > 0)
            {
                m.Add(gpuMs.OrderBy(v => v).ElementAt(gpuMs.Count / 2));
                a.Add(gpuMs.Average());
            }
        }
        for (var round = 0; round < 3; round++)
        {
            var r = round;
            _lightSteps.Add(($"round {r}: all lights off", 0, () => _session.SetAllLights(DemoFreePlaySession.PrimaryVesselIndex, false)));
            _lightSteps.Add(($"settle off {r}", 70, () => { }));
            _lightSteps.Add(($"sample off {r}", 90, () => Begin(64)));
            _lightSteps.Add(($"end off {r}", 0, () => { End($"lights off, round {r}"); Record(0); }));
            _lightSteps.Add(($"lights on {r}", 0, () => _lightReport["toggleRefusal"] = _session.ToggleAllLights()));
            foreach (var limit in new[] { 64, 32, 16, 8, 4 })
            {
                var l = limit;
                _lightSteps.Add(($"limit {l} round {r}", 40, () => { _vessel.MaxActiveLights = l; }));
                _lightSteps.Add(($"sample {l} round {r}", 90, () => Begin(l)));
                _lightSteps.Add(($"end {l} round {r}", 0, () => { End($"lit, round {r}"); Record(l); if (r == 0) Shot($"lights-many-limit-{l}"); }));
            }
        }
        _lightSteps.Add(("summary", 0, () =>
        {
            var summary = new List<object>();
            foreach (var (key, list) in medians)
            {
                var sorted = list.OrderBy(v => v).ToList();
                summary.Add(new Dictionary<string, object?>
                {
                    ["limit"] = key == 0 ? "lights off" : key.ToString(CultureInfo.InvariantCulture),
                    ["gpuMsMedianOfMedians"] = Round(sorted[sorted.Count / 2]),
                    ["gpuMsMinOfMedians"] = Round(sorted[0]),
                    ["gpuMsMaxOfMedians"] = Round(sorted[^1]),
                    ["gpuMsMeanOfMeans"] = Round(means[key].Average()),
                    ["rounds"] = sorted.Count,
                });
            }
            _lightReport["gpuSummary"] = summary;
        }));
        _lightSteps.Add(("walk start", 0, () => { _vessel.MaxActiveLights = 8; walking = true; walkIndex = 0; changeFrames = 0; Begin(8); }));
        _lightSteps.Add(("walk", 600, () => { }));
        _lightSteps.Add(("walk end", 0, () =>
        {
            walking = false;
            End("walk");
            _lightReport["walkFramesWithAChange"] = changeFrames;
            _lightReport["walkFrames"] = 600;
            _lightReport["walkStateChanges"] = changeTotal;
        }));
    }

    private Action? _frameHook;
}
