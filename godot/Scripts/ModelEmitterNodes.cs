// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The particle emitters embedded in an effect model (plan 1444, item F2 of plan 1387): a part's <c>EFFECTS</c> entry <c>MODEL_MULTI_PARTICLE</c> names a
/// <c>.mu</c> whose objects carry tag-31 emitters (<see cref="MuParticleEmitter"/>, docs/02 section 8.8.4). Each becomes one <see cref="GpuParticles3D"/> hung under the
/// part's own transform node, so it follows the part and its gimbal with no per-frame write; <see cref="Apply"/> only touches a node when the quantised power
/// moved (<see cref="ParticleEmitterMapping.Quantise"/>), and an idle emitter costs nothing (the particle system stops itself when its last particle dies).
/// The field mapping is <see cref="ParticleEmitterMapping"/> and the entry parsing <see cref="ModelEmitterEffects"/>; this class only builds and drives nodes.
/// </summary>
/// <remarks>
/// Particles are simulated in the emitter's local space (the effect's own default; world-space emitters are drawn the same way, so a plume moves with the craft and
/// the floating origin cannot tear it). The texture is a soft disc, not the model's own (a texture catalogue read per effect model is a follow-up in plan 1444).
/// </remarks>
public sealed class ModelEmitterNodes
{
    /// <summary>One drawn emitter.</summary>
    public sealed class Emitter
    {
        internal GpuParticles3D Node = null!;
        internal ParticleProcessMaterial Process = null!;
        internal ModelEmitterEntry Entry = null!;
        internal EmitterParticleParams Params = null!;
        internal System.Numerics.Quaternion Rotation = System.Numerics.Quaternion.Identity;

        /// <summary>0: only the primary mode draws it, 1: only the secondary, 2: both.</summary>
        internal int Mode = 2;

        internal double LastRatio = -1.0;
        internal double LastSpeed = -1.0;

        /// <summary>The live share of the emitter's particles at the last <see cref="Apply"/> (0 off).</summary>
        public double Ratio => LastRatio < 0 ? 0.0 : LastRatio;

        /// <summary>Whether the drawn particle node is emitting right now (harness: the node's own state, not what <c>Apply</c> last asked for).</summary>
        public bool NodeEmitting => Node.Emitting;
    }

    /// <summary>True when any emitter would draw at <paramref name="power"/> while <paramref name="firing"/> (the emission curve is zero at low power, so a thruster at a trickle draws nothing; harness).</summary>
    public bool WouldEmit(double power, bool firing)
    {
        foreach (var e in _emitters)
        {
            if (e.Mode != -1 && ParticleEmitterMapping.EmissionRatio(e.Entry, power, firing) > 0.0)
                return true;
        }
        return false;
    }

    /// <summary>One emitter object of a loaded effect model, as the model stores it (before the entry's own placement).</summary>
    private sealed record Template(EmitterParticleParams Params, System.Numerics.Vector3 Position, System.Numerics.Quaternion Rotation, bool Emit);

    private static readonly ConcurrentDictionary<string, Template[]> Templates = new();
    private static StandardMaterial3D? _additive;
    private static StandardMaterial3D? _mixed;
    private static GradientTexture2D? _disc;

    private readonly List<Emitter> _emitters = new();

    /// <summary>The emitters (empty when the part has none).</summary>
    public IReadOnlyList<Emitter> Emitters => _emitters;

    /// <summary>True when at least one emitter was built.</summary>
    public bool Any => _emitters.Count > 0;

    /// <summary>Plan 1444: <c>PERIAPSIS_MODEL_EMITTERS=off</c> builds none (the baseline of a frame-time comparison).</summary>
    private static readonly bool Disabled = string.Equals(System.Environment.GetEnvironmentVariable("PERIAPSIS_MODEL_EMITTERS"), "off", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Builds the emitters of an engine part's effects under the transforms they name in <paramref name="clone"/> (the part model root).
    /// <paramref name="fallback"/> are the nodes used when an entry names no transform or none of that name exists (the engine's thrust transforms).
    /// Returns null when the part has no model emitter (every stock part) or the install has no such model.
    /// </summary>
    public static ModelEmitterNodes? ForEngine(Node3D clone, PartDefinition definition, string? gameDataDirectory, IReadOnlyList<Node3D> fallback)
    {
        if (gameDataDirectory is null || Disabled)
            return null;
        var primary = ModelEmitterEffects.ForEngine(definition, false);
        var secondary = ModelEmitterEffects.ForEngine(definition, true);
        if (primary.Count == 0 && secondary.Count == 0)
            return null;
        var nodes = new ModelEmitterNodes();
        var modelToLocal = GodotFrames.ModelBasis;
        foreach (var entry in primary)
            nodes.AddEntry(entry, ModeOf(entry, secondary, true), gameDataDirectory, Parents(clone, entry, fallback), modelToLocal);
        foreach (var entry in secondary)
        {
            if (!Contains(primary, entry))
                nodes.AddEntry(entry, 1, gameDataDirectory, Parents(clone, entry, fallback), modelToLocal);
        }
        return nodes.Any ? nodes : null;
    }

    /// <summary>
    /// Builds one RCS thruster's emitters under <paramref name="parent"/> (a node of the vessel root's frame at the thruster). A thruster transform's push axis is its local -Y
    /// (<c>RcsData</c>, plan 148), so an effect model's +Y is the exhaust: model +Y is mapped onto <paramref name="exhaustLocal"/>, the exhaust direction in the parent's frame.
    /// Returns null when there is nothing to draw.
    /// </summary>
    public static ModelEmitterNodes? ForRcsThruster(IReadOnlyList<ModelEmitterEntry> entries, string gameDataDirectory, Node3D parent, Vector3 exhaustLocal)
    {
        if (entries.Count == 0 || Disabled)
            return null;
        var y = exhaustLocal.LengthSquared() > 1e-12f ? exhaustLocal.Normalized() : Vector3.Down;
        var helper = Mathf.Abs(y.Y) < 0.9f ? Vector3.Up : Vector3.Right;
        var x = helper.Cross(y).Normalized();
        var z = x.Cross(y);
        var nodes = new ModelEmitterNodes();
        foreach (var entry in entries)
            nodes.AddEntry(entry, 2, gameDataDirectory, new List<Node3D> { parent }, new Basis(x, y, z));
        return nodes.Any ? nodes : null;
    }

    /// <summary>
    /// One frame. <paramref name="power"/> is the throttle (an RCS thruster: its duty), <paramref name="firing"/> whether the part burns. Writes a node only when the quantised
    /// emission share or speed scale changed.
    /// </summary>
    public void Apply(double power, bool firing, bool secondaryMode)
    {
        foreach (var e in _emitters)
        {
            var show = e.Mode == 2 || e.Mode == (secondaryMode ? 1 : 0);
            var ratio = show ? ParticleEmitterMapping.EmissionRatio(e.Entry, power, firing) : 0.0;
            var speed = ParticleEmitterMapping.SpeedScale(e.Entry, power);
            if (ratio > 0.0 && Math.Abs(speed - e.LastSpeed) > 1e-9)
            {
                e.LastSpeed = speed;
                var p = e.Params;
                e.Process.InitialVelocityMin = (float)(p.SpeedMin * speed);
                e.Process.InitialVelocityMax = (float)(p.SpeedMax * speed);
            }
            if (Math.Abs(ratio - e.LastRatio) < 1e-9)
                continue;
            e.LastRatio = ratio;
            if (ratio <= 0.0)
            {
                e.Node.Emitting = false;
                continue;
            }
            e.Node.AmountRatio = (float)ratio;
            if (!e.Node.Visible)
                e.Node.Visible = true; // plan 1554: ClearStopped hides a stopped emitter
            e.Node.Emitting = true;
        }
    }

    /// <summary>The scene group every emitter node is in (<see cref="ClearStopped"/> finds them there, whichever vessel or thruster owns them).</summary>
    public const string Group = "model-emitter";

    /// <summary>
    /// Plan 1554: Godot simulates a particle system only while some camera draws it, and the map's camera draws only the map's layer, so the particles of an emitter that stopped
    /// while the map was open stay frozen where they were and play out their remaining life (a flame of up to the effect's lifetime) on the first frames after the map closes.
    /// Called when the map closes: every emitter that is not emitting loses its particles and is hidden until <see cref="Apply"/> starts it again.
    /// </summary>
    public static void ClearStopped(SceneTree tree)
    {
        foreach (var node in tree.GetNodesInGroup(Group))
        {
            if (node is GpuParticles3D { Emitting: false } particles)
            {
                particles.Restart();
                particles.Emitting = false;
                particles.Visible = false;
            }
        }
    }

    /// <summary>Stops every emitter at once (the part is gone or effects are off).</summary>
    public void HideAll()
    {
        foreach (var e in _emitters)
        {
            e.Node.Emitting = false;
            e.LastRatio = 0.0;
        }
    }

    // ---- building --------------------------------------------------------------------------------------------

    private static int ModeOf(ModelEmitterEntry entry, IReadOnlyList<ModelEmitterEntry> other, bool isPrimary) =>
        Contains(other, entry) ? 2 : isPrimary ? 0 : 1;

    private static bool Contains(IReadOnlyList<ModelEmitterEntry> list, ModelEmitterEntry entry)
    {
        foreach (var o in list)
        {
            if (o.ModelName == entry.ModelName && o.TransformName == entry.TransformName)
                return true;
        }
        return false;
    }

    private static IReadOnlyList<Node3D> Parents(Node3D clone, ModelEmitterEntry entry, IReadOnlyList<Node3D> fallback)
    {
        if (!string.IsNullOrEmpty(entry.TransformName))
        {
            var found = new List<Node3D>();
            PlumeNodes.CollectByName(clone, entry.TransformName!, found);
            if (found.Count > 0)
                return found;
        }
        return fallback.Count > 0 ? fallback : new List<Node3D> { clone };
    }

    private void AddEntry(ModelEmitterEntry entry, int mode, string gameData, IReadOnlyList<Node3D> parents, Basis modelToLocal)
    {
        var templates = TemplatesOf(gameData, entry.ModelName);        if (templates.Length == 0)
            return;
        foreach (var parent in parents)
        {
            foreach (var t in templates)
            {
                var node = new GpuParticles3D { Name = "ModelEmitter", Emitting = false };
                node.AddToGroup(Group);
                var e = new Emitter { Node = node, Process = new ParticleProcessMaterial(), Entry = entry, Params = t.Params, Mode = mode };
                var entryRotation = UnityEuler(entry.LocalRotationDegrees);
                var position = Rotate(entryRotation, t.Position) + new System.Numerics.Vector3((float)entry.LocalPosition.X, (float)entry.LocalPosition.Y, (float)entry.LocalPosition.Z);
                node.Position = modelToLocal * new Vector3(position.X, position.Y, position.Z);
                parent.AddChild(node);
                e.Rotation = System.Numerics.Quaternion.Normalize(System.Numerics.Quaternion.Multiply(entryRotation, t.Rotation));
                Build(e);
                Configure(e, modelToLocal);
                if (!t.Emit)
                    e.Mode = -1;
                _emitters.Add(e);
            }
        }
    }

    private static void Build(Emitter e)
    {
        var p = e.Params;
        var node = e.Node;
        var process = e.Process;
        node.Amount = p.Amount;
        node.Lifetime = p.LifetimeSeconds;
        node.OneShot = false;
        node.Explosiveness = 0f;
        node.LocalCoords = true;
        node.DrawPass1 = new QuadMesh { Size = Vector2.One, Material = p.Additive ? Additive : Mixed };
        node.ProcessMaterial = process;
        node.AmountRatio = 1f;
        node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        // The particles travel up to speed x life (plus what the force adds), so the box that keeps them from being culled is that far every way.
        var reach = (float)(p.SpeedMax * p.LifetimeSeconds + 0.5 * Math.Sqrt(p.Force.X * p.Force.X + p.Force.Y * p.Force.Y + p.Force.Z * p.Force.Z) * p.LifetimeSeconds * p.LifetimeSeconds + p.SizeEnd + 1.0);
        node.VisibilityAabb = new Aabb(new Vector3(-reach, -reach, -reach), new Vector3(2 * reach, 2 * reach, 2 * reach));
        process.Spread = (float)p.SpreadDegrees;
        process.Flatness = 0f;
        process.InitialVelocityMin = (float)p.SpeedMin;
        process.InitialVelocityMax = (float)p.SpeedMax;
        process.ScaleMin = (float)p.SizeStart;
        process.ScaleMax = (float)p.SizeStart;
        if (p.SizeStart > 1e-6 && Math.Abs(p.SizeEnd - p.SizeStart) > 1e-6)
        {
            var ratio = (float)(p.SizeEnd / p.SizeStart);
            var curve = new Curve { MinValue = 0f, MaxValue = Math.Max(1f, ratio) };
            curve.AddPoint(new Vector2(0f, 1f));
            curve.AddPoint(new Vector2(1f, ratio));
            process.ScaleCurve = new CurveTexture { Curve = curve };
        }
        // The gradient's arrays are copies on read, so they are filled first and assigned whole.
        var keys = p.Colour;
        var offsets = new float[keys.Length];
        var colours = new Color[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            offsets[i] = (float)keys[i].T;
            colours[i] = new Color((float)keys[i].R, (float)keys[i].G, (float)keys[i].B, (float)keys[i].A);
        }
        process.ColorRamp = new GradientTexture1D { Gradient = new Gradient { Offsets = offsets, Colors = colours } };
        e.LastRatio = 0.0;
    }

    /// <summary>Sets what depends on the frame the emitter's vectors are drawn in (direction, force, damping).</summary>
    private static void Configure(Emitter e, Basis unityToLocal)
    {
        var p = e.Params;
        var d = Rotate(e.Rotation, new System.Numerics.Vector3((float)p.Direction.X, (float)p.Direction.Y, (float)p.Direction.Z));
        var f = Rotate(e.Rotation, new System.Numerics.Vector3((float)p.Force.X, (float)p.Force.Y, (float)p.Force.Z));
        e.Process.Direction = unityToLocal * new Vector3(d.X, d.Y, d.Z);
        e.Process.Gravity = unityToLocal * new Vector3(f.X, f.Y, f.Z);
        var mean = 0.5 * (p.SpeedMin + p.SpeedMax);
        e.Process.DampingMin = (float)(p.DampingPerSecond * mean);
        e.Process.DampingMax = (float)(p.DampingPerSecond * mean);
    }

    // ---- effect models ---------------------------------------------------------------------------------------

    private static Template[] TemplatesOf(string gameData, string modelName)
    {
        var path = Path.Combine(gameData, modelName.Replace('/', Path.DirectorySeparatorChar) + ".mu");
        return Templates.GetOrAdd(path, Load);
    }

    private static Template[] Load(string path)
    {
        if (!File.Exists(path))
            return Array.Empty<Template>();
        ModelExtract extract;
        try
        {
            extract = ModelExtractCache.ExtractFile(path);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException)
        {
            GD.PushWarning($"effect model {path} unreadable: {ex.Message}");
            return Array.Empty<Template>();
        }
        var additive = true;
        foreach (var m in extract.Materials)
        {
            additive = m.Family != MaterialFamily.Transparent;
            break;
        }
        var found = new List<Template>();
        if (extract.RootObject is { } root)
            Walk(root, System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity, true, additive, found);
        return found.ToArray();
    }

    private static void Walk(ObjectNode node, System.Numerics.Vector3 position, System.Numerics.Quaternion rotation, bool isRoot, bool additive, List<Template> into)
    {
        if (!isRoot)
        {
            // The model's root is placed by the effect entry, so its own offset is not applied; a child keeps its offset in the root's frame.
            var local = new System.Numerics.Vector3(node.Position[0], node.Position[1], node.Position[2]);
            position += Rotate(rotation, local);
            rotation = System.Numerics.Quaternion.Normalize(System.Numerics.Quaternion.Multiply(rotation, new System.Numerics.Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3])));
        }
        if (node.ParticleEmitter is { } emitter)
            into.Add(new Template(ParticleEmitterMapping.Map(emitter, additive), position, rotation, emitter.Emit));
        foreach (var child in node.Children)
            Walk(child, position, rotation, false, additive, into);
    }

    /// <summary>Unity's Euler order (Z, then X, then Y), degrees.</summary>
    internal static System.Numerics.Quaternion UnityEuler((double X, double Y, double Z) degrees)
    {
        var q = System.Numerics.Quaternion.Identity;
        q = System.Numerics.Quaternion.Multiply(System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, (float)(degrees.Y * Math.PI / 180.0)), q);
        q = System.Numerics.Quaternion.Multiply(q, System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX, (float)(degrees.X * Math.PI / 180.0)));
        q = System.Numerics.Quaternion.Multiply(q, System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ, (float)(degrees.Z * Math.PI / 180.0)));
        return q;
    }

    private static System.Numerics.Vector3 Rotate(System.Numerics.Quaternion q, System.Numerics.Vector3 v) => System.Numerics.Vector3.Transform(v, q);

    // ---- shared look ------------------------------------------------------------------------------------------

    private static StandardMaterial3D Additive => _additive ??= MakeMaterial(true);

    private static StandardMaterial3D Mixed => _mixed ??= MakeMaterial(false);

    private static StandardMaterial3D MakeMaterial(bool add)
    {
        _disc ??= new GradientTexture2D
        {
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
            Gradient = new Gradient
            {
                Offsets = new[] { 0f, 0.35f, 1f },
                Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.5f), new Color(1, 1, 1, 0) },
            },
        };
        return new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = add ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            VertexColorUseAsAlbedo = true,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            AlbedoTexture = _disc,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            DisableReceiveShadows = true,
        };
    }
}
