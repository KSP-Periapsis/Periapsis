// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2119 (slice 5): draws what a mod shows in the world (<see cref="IExternalModuleProvider.WorldObjects"/>: KIS's placement pointer, the part in hand at the place
/// it would go, tinted by what KIS says about it). The model is the part's own, made once per part name from the shared part templates; the object is moved every
/// frame (a handful of objects, no per-part work) and tinted only when its colour changed. Asked only while the mod has the keyboard (a person with KIS is
/// controlled), so a game without one pays nothing.
/// </summary>
public sealed class ExternalWorldObjectNodes
{
    private sealed class Drawn
    {
        public Node3D Node = null!;
        public string Part = "";
        public (float R, float G, float B, float A) Tint;
        public StandardMaterial3D Material = null!;
    }

    private readonly Node3D _parent;
    private readonly VesselNodes _models;
    private readonly Dictionary<string, Drawn> _drawn = new(StringComparer.Ordinal);

    public ExternalWorldObjectNodes(Node3D parent, VesselNodes models)
    {
        _parent = parent;
        _models = models;
    }

    /// <summary>The nodes drawn now (the harness reads them).</summary>
    public IEnumerable<(string Id, Node3D Node, string Part, (float R, float G, float B, float A) Tint)> Nodes
    {
        get
        {
            foreach (var d in _drawn)
                yield return (d.Key, d.Value.Node, d.Value.Part, d.Value.Tint);
        }
    }

    /// <summary>
    /// The transform of an object of the provider's world in the scene: its origin is <paramref name="position"/> (the sim's axes, from the controlled vessel) and its
    /// basis turns the part's own (<c>.mu</c>) axes as <paramref name="rotation"/> does in the provider's world. The provider's world is the sim's with the second and
    /// third axes swapped, the scene's is the sim's turned (x, z, -y): from the provider's world to the scene a point goes (x, y, -z). The part's meshes are baked by the
    /// import (<see cref="GodotFrames.ModelBasis"/>), which that basis undoes first.
    /// </summary>
    public static Transform3D SceneTransform((double X, double Y, double Z) position, (double X, double Y, double Z, double W) rotation)
    {
        var turn = new Basis(new Quaternion((float)rotation.X, (float)rotation.Y, (float)rotation.Z, (float)rotation.W).Normalized());
        var basis = Basis.FromScale(new Vector3(1, 1, -1)) * turn * GodotFrames.ModelBasis.Inverse();
        return new Transform3D(basis, GodotFrames.SceneOrigin + GodotFrames.Position(new Vec3(position.X, position.Y, position.Z)));
    }

    /// <summary>Draws the provider's objects when <paramref name="active"/>, and nothing otherwise.</summary>
    public void Update(IExternalModuleProvider? provider, bool active)
    {
        if (!active || provider is null)
        {
            Clear();
            return;
        }
        var objects = provider.WorldObjects();
        if (objects.Count == 0)
        {
            Clear();
            return;
        }
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in objects)
        {
            seen.Add(o.Id);
            if (!_drawn.TryGetValue(o.Id, out var d) || d.Part != o.PartName)
            {
                if (d is not null)
                    d.Node.QueueFree();
                d = Make(o);
                _drawn[o.Id] = d;
            }
            d.Node.Transform = SceneTransform(o.Position, o.Rotation);
            if (o.Tinted && d.Tint != o.Tint)
            {
                d.Tint = o.Tint;
                d.Material.AlbedoColor = new Color(o.Tint.R, o.Tint.G, o.Tint.B, o.Tint.A);
            }
        }
        foreach (var id in new List<string>(_drawn.Keys))
        {
            if (seen.Contains(id))
                continue;
            _drawn[id].Node.QueueFree();
            _drawn.Remove(id);
        }
    }

    private Drawn Make(ExternalWorldObject o)
    {
        var holder = new Node3D { Name = "ExternalObject_" + o.Id };
        var model = _models.CreatePreviewModel(o.PartName);
        holder.AddChild(model);
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            AlbedoColor = new Color(o.Tint.R, o.Tint.G, o.Tint.B, o.Tint.A),
            NoDepthTest = false,
        };
        // An item held on the person is drawn as it is; only the pointer is tinted.
        if (o.Tinted)
            Tint(model, material);
        _parent.AddChild(holder);
        return new Drawn { Node = holder, Part = o.PartName, Tint = o.Tint, Material = material };
    }

    private static void Tint(Node node, StandardMaterial3D material)
    {
        if (node is GeometryInstance3D geometry)
        {
            geometry.MaterialOverlay = material;
            geometry.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        }
        foreach (var child in node.GetChildren())
            Tint(child, material);
    }

    private void Clear()
    {
        if (_drawn.Count == 0)
            return;
        foreach (var d in _drawn.Values)
            d.Node.QueueFree();
        _drawn.Clear();
    }
}
