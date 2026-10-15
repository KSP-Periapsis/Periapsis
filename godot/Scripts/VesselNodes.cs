// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Config;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The primary vessel: one root node and one child per render part, plus the part models built by <see cref="ModelBuilder"/>.
/// </summary>
/// <remarks>
/// <para><b>Frame chain, sim part pose → Godot node transform.</b> Every step is exact, and each one has a self-test in
/// <see cref="GodotFrames.SelfTest"/>.</para>
/// <list type="number">
/// <item>Model vertex <c>m</c> (the <c>.mu</c> numbers, Unity-authored) → sim-assembly numbers <c>s = S·m</c>, the one
/// reflection of the import (<see cref="GodotFrames.MeshPosition"/>). Parts are authored in the assembly frame, whose stack
/// axis is +Y, so <c>s</c> is a right-handed assembly-frame point.</item>
/// <item>Assembly → body: the snapshot already carries <c>VesselBodyLocalPosition = B·p_a</c> and
/// <c>VesselBodyLocalRotation = B·q·B⁻¹</c> (<c>CraftAssembly.AssemblyToBodyPose</c>, with B the 90° about X
/// <c>AssemblyToBodyBasis</c>). The body-frame point is therefore <c>b = P + (B·q·B⁻¹)·B·s = P + (B·q)·s</c>, which is what
/// Unity's <c>ToUnityPartRotation</c> recovers as <c>VesselBodyLocalRotation · B</c>. This head uses the same composition, <c>Q = VesselBodyLocalRotation · B</c>.</item>
/// <item>Part node: basis <c>Rotation(Q)</c> and origin <c>Position(P)</c>, both through <see cref="GodotFrames"/>. Its
/// local frame is the model frame mapped by M, so a model point <c>F·s</c> with <c>F = M·S</c> sits at <c>M·(P + Q·s)</c>.</item>
/// <item>Vessel root: position <c>Position(cameraLocal)</c>, basis <see cref="GodotFrames.RotationFromBodyAxes(Periapsis.Sim.Math.Float3, Periapsis.Sim.Math.Float3)"/>
/// from the snapshot's nose (body +Z) and up (body +Y). That is <c>M·R·M⁻¹</c>, the conjugation of the sim attitude, so a body
/// point <c>b</c> sits at <c>M·(pos + R·b)</c>.</item>
/// <item>Model nodes inside a part (<c>.mu</c> object tree): each Unity local TRS becomes <c>F·T·F⁻¹</c>
/// (<see cref="GodotFrames.ModelNodeTransform"/>), so a child of the model keeps its own authored pose under the same frame.</item>
/// </list>
/// <para><b>Why this differs from the Unity head on X.</b> Unity casts body-frame numbers straight into the root's local
/// space, while its root is a proper rotation built with <c>LookRotation</c>. That makes the root's local X the negative of
/// the body X (docs/23 §1.2, open [H]). The Godot root is the conjugation <c>M·R·M⁻¹</c> with no X flip, so a
/// part on body +X stays on +X. An asymmetric craft is the test that says which head is right.</para>
/// <para>Part poses are the snapshot's; no gimbal, wheel, deploy or plume animation is applied yet (the milestone table).</para>
/// </remarks>
public sealed class VesselNodes
{
    private readonly Node3D _parent;
    private readonly ModelBuilder _models;
    private readonly PartCatalogue? _catalogue;
    private readonly string? _gameDataDirectory;
    private readonly Action<string> _log;
    private readonly Dictionary<string, Node3D> _templates = new(StringComparer.Ordinal);
    private readonly HashSet<string> _placeholderLogged = new(StringComparer.Ordinal);
    private readonly List<Node3D> _partNodes = new();
    private const string ProbeLayout = "probe";
    private string? _layout;

    /// <summary>The vessel root (body frame origin = centre of mass).</summary>
    public Node3D Root { get; }

    /// <summary>
    /// Lowest point of the built vessel along the body's up axis, in metres relative to the root (negative: below the centre of
    /// mass). Measured from the rendered geometry once the parts are posed. NaN until the first update.
    /// </summary>
    public double LowestPointMetres { get; private set; } = double.NaN;

    public VesselNodes(Node3D parent, PartCatalogue? catalogue, string? gameDataDirectory, Action<string> log)
    {
        _parent = parent;
        _catalogue = catalogue;
        _gameDataDirectory = gameDataDirectory;
        _log = log;
        _models = new ModelBuilder(new TextureCache(log));
        Root = new Node3D { Name = "Vessel" };
        _parent.AddChild(Root);
    }

    /// <summary>Poses the root and every part for this frame, rebuilding the parts when the layout changes.</summary>
    public void Update(RenderVesselSnapshot vessel)
    {
        if (vessel.Parts is not { Count: > 0 } parts)
        {
            // Probe fallback (no assembly): a stand-in column along the nose axis, as the Unity head draws it.
            if (_layout != ProbeLayout)
            {
                ClearChildren();
                var column = new MeshInstance3D
                {
                    Name = "probe",
                    Mesh = new BoxMesh { Size = new Vector3(1.6, 6.0, 1.6) },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.5f, 0.2f) },
                };
                Root.AddChild(column);
                _layout = ProbeLayout;
                LowestPointMetres = -3.0;
            }
            Root.Transform = new Transform3D(
                GodotFrames.RotationFromBodyAxes(vessel.CameraLocalForward, vessel.CameraLocalUp),
                GodotFrames.Position(vessel.CameraLocalPosition));
            return;
        }

        var layout = string.Join("|", parts.Select(p => p.PartName)) + "#" + parts.Count;
        var rebuilt = false;
        if (layout != _layout)
        {
            Rebuild(parts);
            _layout = layout;
            rebuilt = true;
        }

        Root.Transform = new Transform3D(
            GodotFrames.RotationFromBodyAxes(vessel.CameraLocalForward, vessel.CameraLocalUp),
            GodotFrames.Position(vessel.CameraLocalPosition));

        for (var i = 0; i < parts.Count && i < _partNodes.Count; i++)
        {
            var part = parts[i];
            var q = part.VesselBodyLocalRotation * CraftAssembly.AssemblyToBodyBasis;
            _partNodes[i].Transform = new Transform3D(
                new Basis(GodotFrames.Rotation(q)),
                GodotFrames.Position(part.VesselBodyLocalPosition));
        }

        if (rebuilt)
            LowestPointMetres = MeasureLowestPoint();
    }

    private void ClearChildren()
    {
        foreach (var child in Root.GetChildren().ToList())
        {
            Root.RemoveChild(child);
            child.Free();
        }
        _partNodes.Clear();
    }

    private void Rebuild(IReadOnlyList<RenderPartSnapshot> parts)
    {
        ClearChildren();

        foreach (var part in parts)
        {
            var holder = new Node3D { Name = part.PartName };
            Root.AddChild(holder);
            holder.AddChild(InstancePart(part.PartName));
            _partNodes.Add(holder);
        }
    }

    /// <summary>A fresh copy of the part's model (shares meshes and materials with the template).</summary>
    private Node3D InstancePart(string partName)
    {
        if (!_templates.TryGetValue(partName, out var template))
        {
            template = BuildTemplate(partName);
            _templates[partName] = template;
        }
        return (Node3D)template.Duplicate();
    }

    private Node3D BuildTemplate(string partName)
    {
        if (_catalogue is not null && _catalogue.TryGet(partName, out var def) && def is not null)
        {
            var path = PartModelPath.Resolve(def, _gameDataDirectory);
            if (path is not null && File.Exists(path))
            {
                try
                {
                    var model = MuMeshExtractor.ExtractFile(path);
                    return _models.Build(model, Path.GetDirectoryName(path)!, def.ModelScale);
                }
                catch (Exception ex)
                {
                    LogOnce(partName, $"part '{partName}': model '{path}' failed to parse ({ex.GetType().Name}: {ex.Message}); placeholder");
                }
            }
            else
            {
                LogOnce(partName, $"part '{partName}': no model file resolved; placeholder");
            }
        }
        else
        {
            LogOnce(partName, $"part '{partName}': not in the part catalogue; placeholder");
        }

        var placeholder = new Node3D { Name = "placeholder" };
        placeholder.AddChild(new MeshInstance3D
        {
            Name = "box",
            Mesh = new BoxMesh { Size = new Vector3(1, 1, 1) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.5f, 0.5f) },
        });
        return placeholder;
    }

    private void LogOnce(string key, string message)
    {
        if (_placeholderLogged.Add(key))
            _log("[Periapsis.Godot] " + message);
    }

    /// <summary>
    /// Lowest vertex of the posed geometry along the root's up axis (= body +Z = Godot +Y in the root frame), in metres.
    /// Vertices are taken in the root's local frame, so the value is the height of the contact below the centre of mass.
    /// </summary>
    private double MeasureLowestPoint()
    {
        var inverse = Root.GlobalTransform.AffineInverse();
        var lowest = double.PositiveInfinity;
        foreach (var mi in AllMeshInstances(Root))
        {
            var toRoot = inverse * mi.GlobalTransform;
            foreach (var v in mi.Mesh.GetFaces())
            {
                var y = (toRoot * v).Y;
                if (y < lowest)
                    lowest = y;
            }
        }
        return double.IsPositiveInfinity(lowest) ? double.NaN : lowest;
    }

    private static IEnumerable<MeshInstance3D> AllMeshInstances(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Mesh is not null)
                yield return mi;
            foreach (var deeper in AllMeshInstances(child))
                yield return deeper;
        }
    }
}

/// <summary>
/// Where a part's <c>.mu</c> model lives, following the Unity <c>PartLoader.ExtractModelPath</c> rules: a PART-level
/// <c>model</c> key (GameData-rooted, no extension), else a <c>model</c> key inside a MODEL node, else the legacy <c>mesh</c>
/// key (relative to the part's config directory). The <c>_v2</c> and single-file fallbacks are kept.
/// </summary>
public static class PartModelPath
{
    public static string? Resolve(PartDefinition def, string? gameDataDirectory)
    {
        var node = def.SourceNode;
        if (node.Name != PartDefinition.NodeName)
            node = FindPartNode(node) ?? node;

        string? modelRef = null;
        var isMeshKey = false;
        var direct = node.GetValues("model");
        if (direct.Count > 0 && !string.IsNullOrEmpty(direct[0]))
            modelRef = direct[0];

        if (modelRef is null)
        {
            foreach (var child in node.Nodes)
            {
                if (child.Name != "MODEL")
                    continue;
                var inner = child.GetValues("model");
                if (inner.Count > 0 && !string.IsNullOrEmpty(inner[0]))
                {
                    modelRef = inner[0];
                    break;
                }
            }
        }

        if (modelRef is null)
        {
            var mesh = node.GetValues("mesh");
            if (mesh.Count > 0 && !string.IsNullOrEmpty(mesh[0]))
            {
                modelRef = mesh[0];
                isMeshKey = true;
            }
        }

        if (modelRef is null)
            return null;

        var relative = modelRef.Replace('/', Path.DirectorySeparatorChar);
        if (isMeshKey)
        {
            var configDir = def.ConfigDirectory ?? gameDataDirectory ?? string.Empty;
            var full = Path.Combine(configDir, relative);
            if (Path.GetExtension(relative).Length == 0)
                full += ".mu";
            if (File.Exists(full))
                return full;

            var dir = Path.GetDirectoryName(full) ?? configDir;
            var parent = Path.GetDirectoryName(dir) ?? dir;
            var folder = Path.GetFileName(dir);
            var v2 = Path.Combine(parent, folder + "_v2", Path.GetFileNameWithoutExtension(full) + "_v2" + Path.GetExtension(full));
            if (File.Exists(v2))
                return v2;

            var single = Directory.Exists(configDir) ? Directory.GetFiles(configDir, "*.mu") : Array.Empty<string>();
            return single.Length == 1 ? single[0] : full;
        }

        if (gameDataDirectory is null)
            return null;
        var model = Path.Combine(gameDataDirectory, relative + ".mu");
        if (File.Exists(model))
            return model;

        var modelDir = Path.GetDirectoryName(model) ?? gameDataDirectory;
        var modelParent = Path.GetDirectoryName(modelDir) ?? modelDir;
        var modelFolder = Path.GetFileName(modelDir);
        var modelV2 = Path.Combine(modelParent, modelFolder + "_v2", Path.GetFileNameWithoutExtension(model) + "_v2.mu");
        return File.Exists(modelV2) ? modelV2 : model;
    }

    private static ConfigNode? FindPartNode(ConfigNode node)
    {
        if (node.Name == PartDefinition.NodeName)
            return node;
        foreach (var child in node.Nodes)
        {
            var found = FindPartNode(child);
            if (found is not null)
                return found;
        }
        return null;
    }
}
