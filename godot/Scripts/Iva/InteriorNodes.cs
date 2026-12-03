// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Interior;
using Periapsis.Data.Model;

namespace Periapsis.GodotHead.Iva;

/// <summary>
/// A part's internal space as Godot nodes (plan 403): the space's models and its placed props, built from the install's files with the model builder the parts use, under one node that
/// carries <see cref="InteriorFrame.InteriorToPart"/> so the room sits in its part's frame (a child of the part's holder, beside the part's model). The room is drawn into the one world: its
/// windows look out at the real craft, ground and sky. Everything is in the model axes of the part models (<see cref="GodotFrames.ModelNodeTransform"/>), so a seat is a node found by its
/// name in the built tree and a person seated there is a child of it.
/// <para>Left out on purpose: the overlay models (the original's picture-in-picture frame), and the surfaces that are depth masks (the original's way of carving the outside away, which would
/// hide the very window view this draws). The gauges move (<see cref="Gauges"/>, plan 787); a switch or a screen does not.</para>
/// </summary>
public sealed class InteriorNodes
{
    /// <summary>Plan 1130 <c>[H]</c>: the cabin lamps' colour, a warm white.</summary>
    public static readonly Color CabinLampWarmWhite = new(1.0f, 0.94f, 0.84f);

    /// <summary>Plan 1130 <c>[H]</c>: how much of the model lamp's own colour is kept, 0 (all warm white) to 1 (the model's).</summary>
    public const float CabinLampOwnColourShare = 0.0f;

    /// <summary>Plan 1130 <c>[H]</c>: a factor on the model lamps' energy.</summary>
    public const float CabinLampEnergyScale = 1.0f;

    /// <summary>The root node, named for the space; carries the room-to-part turn.</summary>
    public Node3D Root { get; }

    /// <summary>The space this is built from.</summary>
    public InternalSpaceDefinition Space { get; }

    /// <summary>The node each seat is at, in the space's seat order; null where the model has no such transform.</summary>
    public IReadOnlyList<Node3D?> SeatNodes => _seatNodes;

    private readonly List<Node3D?> _seatNodes = new();

    /// <summary>Plan 1647: the holder of each placed prop in the space's PROP order (null where the prop's model could not be built).</summary>
    public IReadOnlyList<Node3D?> PropHolders => _propHolders;

    private readonly List<Node3D?> _propHolders = new();

    /// <summary>The moving gauges of the room's props (plan 787).</summary>
    public InteriorGauges Gauges { get; } = new();

    /// <summary>Props placed, and props whose model could not be built.</summary>
    public int PropsBuilt { get; private set; }

    public int PropsMissing { get; private set; }

    /// <summary>Mesh instances and lights under the root (harness).</summary>
    public int MeshCount { get; private set; }

    public int LightCount { get; private set; }

    /// <summary>Wall time of the build, milliseconds.</summary>
    public double BuildMilliseconds { get; private set; }

    private InteriorNodes(InternalSpaceDefinition space)
    {
        Space = space;
        Root = new Node3D { Name = "Interior_" + space.Name };
    }

    /// <summary>
    /// Builds <paramref name="space"/>. <paramref name="models"/> is the builder (its <see cref="ModelBuilder.SkipDepthMask"/> must be set) and <paramref name="propTemplates"/> holds each prop's built
    /// model once so a prop placed thirty times is parsed once.
    /// </summary>
    public static InteriorNodes Build(InternalSpaceDefinition space, InternalSpaceCatalogue catalogue, string gameData, ModelBuilder models, Dictionary<string, Node3D?> propTemplates, Action<string> log)
    {
        var started = Time.GetTicksUsec();
        var result = new InteriorNodes(space);
        var q = InteriorFrame.InteriorToPart;
        result.Root.Transform = GodotFrames.ModelNodeTransform(Vector3.Zero, new Quaternion(q.X, q.Y, q.Z, q.W), Vector3.One);

        // Plan 683: a window's collider may be a collision mesh (kept hidden by the builder) or a primitive (read from the object tree below).
        var wanted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var camera in space.CameraSwitches)
            wanted.Add(camera.ColliderTransformName);
        var primitives = new Dictionary<string, (Mesh Mesh, Transform3D Local)>(StringComparer.Ordinal);
        models.BuildColliders = wanted.Count > 0;
        foreach (var (block, path) in InternalSpaceCatalogue.ModelFiles(space, gameData))
        {
            if (path is null)
            {
                log($"[Periapsis.Godot] interior '{space.Name}': a model file is missing ({block?.Model ?? "model.mu"})");
                continue;
            }
            try
            {
                var extract = MuMeshExtractor.ExtractFile(path);
                var clone = models.Build(extract, Path.GetDirectoryName(path)!, 1.0, null, false, TextureMap(block, gameData));
                result.Root.AddChild(Placed("Model", block, clone));
                if (wanted.Count > 0 && extract.RootObject is { } rootObject)
                    CollectPrimitives(rootObject, wanted, primitives);
            }
            catch (Exception ex)
            {
                log($"[Periapsis.Godot] interior '{space.Name}': model '{path}' failed ({ex.GetType().Name}: {ex.Message})");
            }
        }

        models.BuildColliders = false;
        result.BuildWindows(space, primitives);

        foreach (var placed in space.Props)
        {
            var template = PropTemplate(placed.Name, catalogue, gameData, models, propTemplates, log);
            if (template is null)
            {
                result.PropsMissing++;
                result._propHolders.Add(null);
                continue;
            }
            var holder = new Node3D { Name = "Prop_" + placed.Name };
            holder.Transform = GodotFrames.ModelNodeTransform(
                new Vector3(placed.Position[0], placed.Position[1], placed.Position[2]),
                new Quaternion(placed.Rotation[0], placed.Rotation[1], placed.Rotation[2], placed.Rotation[3]).Normalized(),
                new Vector3(placed.Scale[0], placed.Scale[1], placed.Scale[2]));
            holder.AddChild((Node3D)template.Duplicate());
            result.Root.AddChild(holder);
            result._propHolders.Add(holder);
            result.PropsBuilt++;
            if (catalogue.TryGetProp(placed.Name, out var propDefinition) && propDefinition.Modules.Count > 0)
                result.Gauges.Bind(holder, propDefinition);
        }

        foreach (var seat in space.Seats)
            result._seatNodes.Add(FindModelNode(result.Root, seat.SeatTransformName));

        foreach (var light in result.Root.FindChildren("*", "Light3D", true, false))
        {
            if (light is Light3D l)
            {
                l.Visible = true;
                l.ShadowEnabled = false;
                // Plan 1130: the models' lamps are tinted (the Mk1-3's cast the whole cabin cyan); the cabin is lit warm white, the lamp's own colour only a little.
                // PERIAPSIS_IVA_LAMP_SHARE=1 (harness) keeps the models' own colour, the picture before this plan.
                var share = float.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_IVA_LAMP_SHARE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s) ? s : CabinLampOwnColourShare;
                l.LightColor = CabinLampWarmWhite.Lerp(l.LightColor, share);
                l.LightEnergy *= CabinLampEnergyScale;
                result.LightCount++;
            }
        }
        result.MeshCount = result.Root.FindChildren("*", "MeshInstance3D", true, false).Count;
        result.BuildMilliseconds = (Time.GetTicksUsec() - started) / 1000.0;
        return result;
    }

    private static void CollectPrimitives(ObjectNode node, HashSet<string> wanted, Dictionary<string, (Mesh Mesh, Transform3D Local)> found)
    {
        if (wanted.Contains(node.Name ?? "") && !found.ContainsKey(node.Name ?? "") && IvaWindow.FromPrimitive(node) is { } shape)
            found[node.Name ?? ""] = shape;
        foreach (var child in node.Children)
            CollectPrimitives(child, wanted, found);
    }

    /// <summary>The window cameras of the space in file order (plan 683); one entry per <c>InternalCameraSwitch</c>, usable or not.</summary>
    public IReadOnlyList<IvaWindow> Windows => _windows;

    private readonly List<IvaWindow> _windows = new();

    private void BuildWindows(InternalSpaceDefinition space, Dictionary<string, (Mesh Mesh, Transform3D Local)> primitives)
    {
        var index = 0;
        foreach (var camera in space.CameraSwitches)
        {
            var collider = FindRoomNode(camera.ColliderTransformName);
            var window = new IvaWindow(index++, camera.ColliderTransformName, camera.CameraTransformName, collider, FindRoomNode(camera.CameraTransformName));
            if (collider is not null)
            {
                // A collision mesh the builder kept (hidden), the mesh of a collider that is drawn, or the primitive the node carries.
                foreach (var child in collider.GetChildren())
                {
                    if (child is MeshInstance3D { Mesh: { } mesh } instance && child.Name != "WindowHighlight" && (instance.HasMeta(ModelBuilder.ColliderMeta) || instance.Visible))
                        window.AddShape(mesh, instance.Transform);
                }
                if (window.Shapes.Count == 0 && primitives.TryGetValue(camera.ColliderTransformName, out var primitive))
                    window.AddShape(primitive.Mesh, primitive.Local);
            }
            _windows.Add(window);
        }
    }

    /// <summary>A node of the room's own models by model object name (the props' models are not searched: their object names repeat).</summary>
    private Node3D? FindRoomNode(string name)
    {
        foreach (var child in Root.GetChildren())
        {
            if (child.Name.ToString().StartsWith("Prop_", StringComparison.Ordinal))
                continue;
            if (child is Node3D n && n.HasMeta(ModelBuilder.ModelNodeNameMeta) && n.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() == name)
                return n;
            if (FindModelNode(child, name) is { } hit)
                return hit;
        }
        return null;
    }

    /// <summary>The first node under <paramref name="node"/> (depth first, props included) whose model object name is <paramref name="name"/>; the wrapper nodes of this class have none.</summary>
    public static Node3D? FindModelNode(Node node, string name)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is not Node3D n)
                continue;
            if (n.HasMeta(ModelBuilder.ModelNodeNameMeta) && n.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() == name)
                return n;
            if (FindModelNode(n, name) is { } hit)
                return hit;
        }
        return null;
    }

    private static Dictionary<string, string>? TextureMap(InternalModelRef? block, string gameData)
    {
        if (block is null || block.Textures.Count == 0)
            return null;
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in block.Textures)
            map[pair.Key] = Path.Combine(gameData, pair.Value.Replace('/', Path.DirectorySeparatorChar));
        return map;
    }

    /// <summary>A model clone wrapped in a node carrying the block's own placement (position and Euler angles in degrees, Unity's order), or the clone's own when the block has none.</summary>
    private static Node3D Placed(string name, InternalModelRef? block, Node3D clone)
    {
        var holder = new Node3D { Name = name };
        if (block is not null)
        {
            var euler = new Vector3(Mathf.DegToRad(block.EulerDegrees[0]), Mathf.DegToRad(block.EulerDegrees[1]), Mathf.DegToRad(block.EulerDegrees[2]));
            var rotation = new Quaternion(Basis.FromEuler(euler, EulerOrder.Yxz));
            holder.Transform = GodotFrames.ModelNodeTransform(new Vector3(block.Position[0], block.Position[1], block.Position[2]), rotation, Vector3.One);
        }
        holder.AddChild(clone);
        return holder;
    }

    private static Node3D? PropTemplate(string name, InternalSpaceCatalogue catalogue, string gameData, ModelBuilder models, Dictionary<string, Node3D?> templates, Action<string> log)
    {
        if (templates.TryGetValue(name, out var cached))
            return cached;
        Node3D? built = null;
        if (catalogue.TryGetProp(name, out var prop) && prop.ResolveModelPath(gameData) is { } path)
        {
            try
            {
                var extract = MuMeshExtractor.ExtractFile(path);
                var clone = models.Build(extract, Path.GetDirectoryName(path)!, 1.0, null, false, TextureMap(prop.Model, gameData));
                built = Placed("Model", prop.Model, clone);
            }
            catch (Exception ex)
            {
                log($"[Periapsis.Godot] interior prop '{name}': model '{path}' failed ({ex.GetType().Name}: {ex.Message})");
            }
        }
        else
        {
            log($"[Periapsis.Godot] interior prop '{name}': no model found");
        }
        templates[name] = built;
        return built;
    }
}
