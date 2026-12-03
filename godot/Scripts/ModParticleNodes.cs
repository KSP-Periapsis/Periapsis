// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1633: draws the particles a mod's own code recorded in its particle systems (SmokeScreen's engine smoke from its DLL), read from
/// <see cref="IExternalModuleProvider.Particles"/>. One <see cref="MultiMesh"/> per system (cloud), under the holder of the part that owns it, with
/// <see cref="NativeCap"/> instances made once; the instance buffer is rewritten only when the provider has stepped (a new list), so a frame between two
/// steps costs one reference compare, and a frame with nothing emitting (an empty list, the same one each time) costs the same: no per-part work.
/// </summary>
/// <remarks>
/// A particle's position is in its part's own model frame (the <c>.mu</c> numbers); the part's holder draws the model through
/// <see cref="GodotFrames.ModelBasis"/>, so the point is that map of the numbers, in the holder's space. The quads face the camera (the shared puff shader of
/// our own smoke, <see cref="EffectShaders.Puff"/>). Only the controlled vessel's clouds are drawn [H: the provider reads every loaded vessel's, but the head
/// holds the part nodes of the controlled one only].
/// </remarks>
public sealed partial class ModParticleNodes : Node
{
    /// <summary>The instances one cloud's multimesh holds (the provider's cap per cloud).</summary>
    public const int NativeCap = 512;

    private const int FloatsPerInstance = 20; // 12 transform, 4 colour, 4 custom

    private sealed class Cloud
    {
        public required MultiMeshInstance3D Node;
        public required MultiMesh Multi;
        public readonly float[] Buffer = new float[NativeCap * FloatsPerInstance];
        public bool Seen;
    }

    private readonly Dictionary<(string Part, int Emitter), Cloud> _clouds = new();
    private readonly Dictionary<string, int> _partIndex = new(System.StringComparer.Ordinal);
    private IReadOnlyList<RenderPartSnapshot>? _indexedParts;
    private IReadOnlyList<ExternalParticleCloud>? _last;
    private ShaderMaterial? _material;

    /// <summary>How many clouds are drawn now (harness).</summary>
    public int CloudCount => _clouds.Count;

    /// <summary>How many particles are drawn now (harness).</summary>
    public int ParticleCount { get; private set; }

    /// <summary>The most particles drawn at once since the flight started (harness).</summary>
    public int ParticleCountMax { get; private set; }

    /// <summary>Reads the provider's clouds after a step and writes them into the multimeshes under the controlled vessel's part holders.</summary>
    public void Update(RenderVesselSnapshot primary, VesselNodes vessel)
    {
        var clouds = ExternalModules.Provider?.Particles();
        if (ReferenceEquals(clouds, _last))
            return;
        _last = clouds;
        if (clouds is null || clouds.Count == 0)
        {
            if (_clouds.Count > 0)
                Clear();
            return;
        }
        if (!ReferenceEquals(primary.Parts, _indexedParts))
        {
            _indexedParts = primary.Parts;
            _partIndex.Clear();
            if (primary.Parts is { } parts)
                for (var i = 0; i < parts.Count; i++)
                    if (parts[i].PartInstanceId is { } id)
                        _partIndex[id] = i;
        }
        foreach (var c in _clouds.Values)
            c.Seen = false;
        var total = 0;
        var basis = GodotFrames.ModelBasis;
        foreach (var cloud in clouds)
        {
            if (!cloud.Active || !_partIndex.TryGetValue(cloud.PartId, out var index) || index >= vessel.PartNodes.Count)
                continue;
            var holder = vessel.PartNodes[index];
            if (!GodotObject.IsInstanceValid(holder))
                continue;
            var key = (cloud.PartId, cloud.Emitter);
            if (!_clouds.TryGetValue(key, out var drawn) || !GodotObject.IsInstanceValid(drawn.Node) || drawn.Node.GetParent() != holder)
            {
                if (drawn is not null && GodotObject.IsInstanceValid(drawn.Node))
                    drawn.Node.QueueFree();
                _clouds[key] = drawn = Make(holder);
            }
            drawn.Seen = true;
            var count = System.Math.Min(cloud.Count, NativeCap);
            var data = cloud.Data;
            var buffer = drawn.Buffer;
            for (var i = 0; i < count; i++)
            {
                var s = i * ExternalParticleCloud.Stride;
                var at = basis * new Vector3(data[s], data[s + 1], data[s + 2]);
                var size = data[s + 3];
                var o = i * FloatsPerInstance;
                buffer[o + 0] = size; buffer[o + 1] = 0f; buffer[o + 2] = 0f; buffer[o + 3] = (float)at.X;
                buffer[o + 4] = 0f; buffer[o + 5] = size; buffer[o + 6] = 0f; buffer[o + 7] = (float)at.Y;
                buffer[o + 8] = 0f; buffer[o + 9] = 0f; buffer[o + 10] = size; buffer[o + 11] = (float)at.Z;
                buffer[o + 12] = data[s + 4]; buffer[o + 13] = data[s + 5]; buffer[o + 14] = data[s + 6]; buffer[o + 15] = data[s + 7];
                buffer[o + 16] = i * 0.37f; buffer[o + 17] = 0f; buffer[o + 18] = 0f; buffer[o + 19] = 0f;
            }
            drawn.Multi.VisibleInstanceCount = count;
            if (count > 0)
                drawn.Multi.Buffer = buffer;
            total += count;
        }
        List<(string, int)>? gone = null;
        foreach (var (key, c) in _clouds)
            if (!c.Seen)
                (gone ??= new()).Add(key);
        if (gone is not null)
            foreach (var key in gone)
            {
                if (GodotObject.IsInstanceValid(_clouds[key].Node))
                    _clouds[key].Node.QueueFree();
                _clouds.Remove(key);
            }
        ParticleCount = total;
        if (total > ParticleCountMax)
            ParticleCountMax = total;
    }

    /// <summary>Removes every cloud (the flight ends, or nothing emits any more).</summary>
    public void Clear()
    {
        foreach (var c in _clouds.Values)
            if (GodotObject.IsInstanceValid(c.Node))
                c.Node.QueueFree();
        _clouds.Clear();
        ParticleCount = 0;
    }

    private Cloud Make(Node3D holder)
    {
        _material ??= new ShaderMaterial { Shader = new Shader { Code = EffectShaders.Puff } };
        var multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One },
            InstanceCount = NativeCap,
            VisibleInstanceCount = 0,
            // The particles move away from the part (an exhaust stream tens of metres long): a generous box, so the cloud is not culled with its holder.
            CustomAabb = new Aabb(new Vector3(-500f, -500f, -500f), new Vector3(1000f, 1000f, 1000f)),
        };
        var node = new MultiMeshInstance3D
        {
            Name = "ModParticles",
            Multimesh = multi,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        holder.AddChild(node);
        return new Cloud { Node = node, Multi = multi };
    }
}
