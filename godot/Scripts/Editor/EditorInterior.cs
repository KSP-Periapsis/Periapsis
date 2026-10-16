// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// The building interior of the vessel editor (plan 276): the assembly building's or the hangar's room from the install, drawn around the build volume. The room's extraction
/// (<see cref="EditorInteriorCatalogue.ExtractInterior"/>, a few hundred milliseconds) runs on a worker thread; the shared <see cref="EditorInteriorLayout"/> then works out where the room
/// goes (its shift, the floor, the build volume's anchor height, the key lights, the camera frame) and the object tree is built under a per-frame budget by <see cref="FacilityTreeBuild"/>
/// (the space centre's builder, with the batched-object rule of an interior). The room is drawn in the Unity-numbered world mirrored once in X, as the editor's parts are
/// (<see cref="EditorFrames"/>): the holder's basis is the sim-to-Godot rotation's inverse and its origin the layout's shift, mirrored. It sits on the editor's own visual layer and is lit by the kept lights alone.
/// </summary>
public sealed partial class EditorInterior : Node3D
{
    /// <summary>Per-frame budget for building room objects, in milliseconds.</summary>
    public const double BudgetMilliseconds = 6.0;

    /// <summary>The tier of the room (the Unity editor builds tier 1).</summary>
    public const int Tier = 1;

    private readonly string _dataDirectory;
    private readonly EditorFacility _facility;
    private readonly Action<string> _log;
    private Task<(FacilityModelResult Result, EditorInteriorPlan Plan)>? _extract;
    private FacilityTreeBuild? _tree;
    private FacilityTextures? _textures;
    private Node3D? _holder;
    private readonly List<Light3D> _lights = new();
    private ulong _startedMs;

    public EditorInterior(string dataDirectory, EditorFacility facility, Action<string> log)
    {
        _dataDirectory = dataDirectory;
        _facility = facility;
        _log = log;
        Name = "Interior";
    }

    /// <summary>Raised once the room is built and lit (the plan is the shared layout's).</summary>
    public event Action<EditorInteriorPlan>? RoomReady;

    /// <summary>The shared layout of the room, or null until the extraction finished.</summary>
    public EditorInteriorPlan? Plan { get; private set; }

    /// <summary>True once the room is built and lit.</summary>
    public bool IsReady { get; private set; }

    /// <summary>Objects built so far.</summary>
    public int Objects => _tree?.Objects ?? 0;

    /// <summary>The room's node (the shift applied), or null.</summary>
    public Node3D? Holder => _holder;

    /// <summary>The lights the room keeps (the shared layout's pick), in its order.</summary>
    public IReadOnlyList<Light3D> Lights => _lights;

    /// <summary>The seconds from the start of the extraction to the room being ready (0 before).</summary>
    public double ReadySeconds { get; private set; }

    /// <summary>Starts the extraction.</summary>
    public void Begin()
    {
        _startedMs = Time.GetTicksMsec();
        _extract = Task.Run(() =>
        {
            var result = EditorInteriorCatalogue.ExtractInterior(_dataDirectory, _facility, Tier);
            return (result, EditorInteriorLayout.Plan(result, _facility));
        });
    }

    public override void _Process(double delta)
    {
        if (IsReady)
            return;
        if (_tree is null)
        {
            if (_extract is not { IsCompleted: true } done)
                return;
            _extract = null;
            Start(done);
            return;
        }
        _tree.Step(Time.GetTicksUsec() + (ulong)(BudgetMilliseconds * 1000.0));
        if (_tree.Done)
            Finish();
    }

    private void Start(Task<(FacilityModelResult Result, EditorInteriorPlan Plan)> done)
    {
        if (done.IsFaulted)
        {
            _log($"[Periapsis.Godot] editor interior failed to extract: {done.Exception?.GetBaseException().Message}");
            return;
        }
        var (result, plan) = done.Result;
        if (result.RootNode is not { } root || !plan.HasRoom)
        {
            _log($"[Periapsis.Godot] editor interior: no room found for {_facility} tier {Tier}");
            return;
        }
        Plan = plan;
        // Room frame -> editor world: the Unity world mirrored once in X. A node's chain gives F·(T·v) with F = M·S the import map, so a holder with basis M^-1 and the mirrored shift
        // takes it to S·(shift + T·v).
        _holder = new Node3D
        {
            Name = $"{_facility}_Tier{Tier}",
            Transform = new Transform3D(GodotFrames.SimBasis.Inverse(), new Vector3(-(float)plan.OffsetX, (float)plan.OffsetY, (float)plan.OffsetZ)),
        };
        // The room is built detached and joins the scene when it is whole (and on the editor's layer), so no frame shows a half-built or wrongly-layered room.
        // The root object takes its own transform too (the Unity loader builds it so).
        var rootHolder = new Node3D
        {
            Name = string.IsNullOrEmpty(root.Name) ? "root" : root.Name,
            Transform = GodotFrames.ModelNodeTransform(
                new Vector3(root.Position[0], root.Position[1], root.Position[2]),
                new Quaternion(root.Rotation[0], root.Rotation[1], root.Rotation[2], root.Rotation[3]),
                new Vector3(root.Scale[0], root.Scale[1], root.Scale[2])),
        };
        _holder.AddChild(rootHolder);
        _textures = new FacilityTextures(_dataDirectory, _log);
        _tree = new FacilityTreeBuild(rootHolder, result, _textures, batchedInRootSpace: true);
        _tree.Step(Time.GetTicksUsec() + (ulong)(BudgetMilliseconds * 1000.0));
    }

    private void Finish()
    {
        if (_holder is null || Plan is null)
            return;
        SetLayer(_holder);
        AddChild(_holder);
        foreach (var kept in Plan.KeptLights)
        {
            var light = BuildLight(kept, Plan.IntensityScale);
            if (light is null)
                continue;
            AddChild(light);
            _lights.Add(light);
        }
        IsReady = true;
        ReadySeconds = (Time.GetTicksMsec() - _startedMs) / 1000.0;
        _log($"[Periapsis.Godot] editor interior ready: {_facility} tier {Tier}, {Objects} objects, {_lights.Count} lights, floor {Plan.FloorHeight.ToString("F2", CultureInfo.InvariantCulture)} m (shifted to 0), "
            + $"assembly origin {Plan.AnchorY.ToString("F1", CultureInfo.InvariantCulture)} m up, {_textures?.Unavailable ?? 0} textures without a Godot loader, {ReadySeconds.ToString("F1", CultureInfo.InvariantCulture)} s");
        RoomReady?.Invoke(Plan);
    }

    /// <summary>A light from a kept authored light: the same type, colour, range and (compensated) intensity, at its place in the mirrored world, on the editor's layer.</summary>
    private static Light3D? BuildLight(EditorKeptLight kept, double scale)
    {
        var data = kept.Node.Light;
        if (data is null)
            return null;
        var range = data.Range > 0f ? data.Range : 10f;
        var energy = (float)(data.Intensity * scale);
        var colour = new Color(data.ColorR, data.ColorG, data.ColorB);
        var position = new Vector3(-(float)kept.WorldX, (float)kept.WorldY, (float)kept.WorldZ);
        Light3D light;
        if (data.Type == 2 || data.Type == 3)
        {
            light = new OmniLight3D { OmniRange = range, OmniAttenuation = 1f };
        }
        else
        {
            var spot = new SpotLight3D { SpotRange = range, SpotAngle = Mathf.Clamp(data.SpotAngle * 0.5f, 1f, 89f), SpotAttenuation = 1f };
            light = spot;
        }
        light.Name = $"Key_{kept.Node.Name}";
        light.LightColor = colour;
        light.LightEnergy = energy;
        light.LightCullMask = EditorPartModels.EditorLayer;
        light.ShadowEnabled = false;
        if (light is SpotLight3D)
        {
            var forward = new Vector3(-(float)kept.ForwardX, (float)kept.ForwardY, (float)kept.ForwardZ);
            var up = Math.Abs(forward.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up;
            light.Transform = new Transform3D(Basis.LookingAt(forward, up), position);
        }
        else
        {
            light.Position = position;
        }
        return light;
    }

    private static void SetLayer(Node node)
    {
        if (node is VisualInstance3D visual)
            visual.Layers = EditorPartModels.EditorLayer;
        foreach (var child in node.GetChildren())
            SetLayer(child);
    }

    /// <summary>Every drawn mesh of the room (a ray can hit; the harness casts down to the floor through them).</summary>
    public IEnumerable<MeshInstance3D> Meshes() => _holder is null ? Array.Empty<MeshInstance3D>() : EditorPartModels.Meshes(_holder);
}
