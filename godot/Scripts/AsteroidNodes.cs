// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.World;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Asteroids in the flight view (plan 688, docs/41): each asteroid vessel of the frame within <see cref="DrawRangeMetres"/> of the controlled vessel is a <see cref="MeshInstance3D"/>
/// with a rock shape made from its seed (<see cref="RockShape"/>, built once per seed and kept) scaled to its class's radius, in the install's own asteroid material (the
/// <c>Asteroid_D</c> and <c>Asteroid_N</c> textures of <c>sharedassets0.assets</c>, applied triplanar because the shape has no UV layout). A rock does no work while it is out of range: the
/// loop reads one distance per asteroid and touches no node. Nodes are pooled by world index and freed with a short delay, as <see cref="OtherVesselNodes"/>' are.
/// </summary>
public sealed class AsteroidNodes
{
    /// <summary>Asteroids farther than this from the controlled vessel are not drawn, metres [H]: the biggest class is 125 m across at its radius, under a pixel past this.</summary>
    public const double DrawRangeMetres = 100_000.0;

    private readonly Node3D _parent;
    private readonly Func<BodyTextureCatalog?> _catalog;
    private readonly Action<string> _log;
    private readonly Dictionary<int, ArrayMesh> _meshes = new();
    private readonly Dictionary<int, MeshInstance3D> _nodes = new();
    private StandardMaterial3D? _material;
    private bool _materialTried;

    public AsteroidNodes(Node3D parent, Func<BodyTextureCatalog?> catalog, Action<string> log)
    {
        _parent = parent;
        _catalog = catalog;
        _log = log;
    }

    /// <summary>How many asteroids were drawn at the last <see cref="Update"/>.</summary>
    public int Count { get; private set; }

    /// <summary>How many different rock meshes have been built.</summary>
    public int MeshCount => _meshes.Count;

    /// <summary>The node drawing the asteroid with world index <paramref name="index"/>, or null (the harness reads where it is).</summary>
    public MeshInstance3D? NodeFor(int index) => _nodes.TryGetValue(index, out var node) && node.Visible ? node : null;

    /// <summary>True when the install's asteroid textures were found and applied.</summary>
    public bool UsesInstallTextures { get; private set; }

    /// <summary>Hides every rock (the flight is put away behind the hub).</summary>
    public void HideAll()
    {
        foreach (var node in _nodes.Values)
            node.Visible = false;
        Count = 0;
    }

    /// <summary>Poses a node per asteroid of the frame within range; every other node is hidden.</summary>
    public void Update(RenderFrameSnapshot frame, SimWorld world)
    {
        var used = 0;
        var seen = new HashSet<int>();
        for (var i = DemoFreePlaySession.PrimaryVesselIndex + 1; i < frame.Vessels.Count && i < world.Vessels.Count; i++)
        {
            var entry = world.Vessels[i];
            if (entry.Kind != VesselKind.SpaceObject || entry.SpaceObject is not { } rock)
                continue;
            var vessel = frame.Vessels[i];
            var p = vessel.CameraLocalPositionExact;
            // Plan 1093: a comet is drawn from its own range (the install's vesselRange overrides), with the unload margin once drawn.
            var drawn = _nodes.TryGetValue(i, out var existing) && existing.Visible;
            if (p.Magnitude > CometRules.DrawRange(rock.IsComet, drawn, DrawRangeMetres))
                continue;
            if (!_nodes.TryGetValue(i, out var node))
            {
                node = new MeshInstance3D { Name = "Asteroid" };
                node.Mesh = MeshFor(rock.ShapeSeed);
                node.MaterialOverride = Material();
                _parent.AddChild(node);
                _nodes[i] = node;
            }
            else if (node.GetMeta("seed").AsInt32() != rock.ShapeSeed)
                node.Mesh = MeshFor(rock.ShapeSeed);
            node.SetMeta("seed", rock.ShapeSeed);
            var radius = (float)rock.RadiusMetres;
            var turn = TurnOf(rock.ShapeSeed);
            node.Transform = new Transform3D(turn.Scaled(new Vector3(radius, radius, radius)), GodotFrames.Position(vessel));
            node.Visible = true;
            seen.Add(i);
            used++;
        }
        foreach (var pair in _nodes)
        {
            if (!seen.Contains(pair.Key) && pair.Value.Visible)
                pair.Value.Visible = false;
        }
        Count = used;
    }

    /// <summary>
    /// Plan 697: a rock a craft holds, as a node the vessel's part loop poses (the held asteroid is a part with no model file): the seeded shape in the shared rock material, turned as a free
    /// rock of that seed is and scaled to <paramref name="radiusMetres"/>. Its own node each call; the mesh and the material are shared.
    /// </summary>
    public Node3D BuildHeld(int seed, double radiusMetres)
    {
        var node = new MeshInstance3D { Name = "HeldAsteroid", Mesh = MeshFor(seed), MaterialOverride = Material() };
        var radius = (float)radiusMetres;
        node.Transform = new Transform3D(TurnOf(seed).Scaled(new Vector3(radius, radius, radius)), Vector3.Zero);
        return node;
    }

    /// <summary>
    /// Plan 711: the rock's fixed turn (<see cref="RockShape.Turn"/>, in the sim frame, the one <see cref="RockCollider"/> bakes into its hull) as a Godot basis over the mesh, which is already in
    /// Godot axes: each Godot axis is the sim axis it stands for, turned, and mapped back.
    /// </summary>
    internal static Basis TurnOf(int seed)
    {
        var q = RockShape.Turn(seed);
        return new Basis(
            GodotFrames.Direction(q.Rotate(new Vec3(1, 0, 0))),
            GodotFrames.Direction(q.Rotate(new Vec3(0, 0, 1))),
            GodotFrames.Direction(q.Rotate(new Vec3(0, -1, 0))));
    }

    /// <summary>Frees every node and mesh (the host leaves the flight scene).</summary>
    public void Release()
    {
        foreach (var node in _nodes.Values)
            node.QueueFree();
        _nodes.Clear();
        Count = 0;
    }

    private ArrayMesh MeshFor(int seed)
    {
        if (_meshes.TryGetValue(seed, out var cached))
            return cached;
        var shape = RockShape.Build(seed);
        var vertices = new Vector3[shape.Positions.Length];
        var normals = new Vector3[shape.Positions.Length];
        for (var v = 0; v < vertices.Length; v++)
        {
            vertices[v] = GodotFrames.Position(shape.Positions[v]);
            normals[v] = GodotFrames.Direction(shape.Normals[v]);
        }
        // The shape's triangles run counter-clockwise from outside; Godot's front faces are clockwise.
        var indices = new int[shape.Triangles.Length];
        for (var t = 0; t < indices.Length; t += 3)
        {
            indices[t] = shape.Triangles[t];
            indices[t + 1] = shape.Triangles[t + 2];
            indices[t + 2] = shape.Triangles[t + 1];
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        _meshes[seed] = mesh;
        return mesh;
    }

    /// <summary>The shared rock material: the install's <c>Asteroid_D</c> albedo and <c>Asteroid_N</c> normal map, triplanar; a plain grey rock when the install has no such texture.</summary>
    private StandardMaterial3D Material()
    {
        if (_material is not null && _materialTried)
            return _material;
        _materialTried = true;
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.55f, 0.52f, 0.48f),
            Roughness = 0.95f,
            Metallic = 0.0f,
            Uv1Triplanar = true,
            Uv1Scale = new Vector3(0.12f, 0.12f, 0.12f),
        };
        var catalog = _catalog();
        var albedo = Texture(catalog, DiffuseName, normalMap: false);
        if (albedo is not null)
        {
            material.AlbedoTexture = albedo;
            material.AlbedoColor = Colors.White;
            UsesInstallTextures = true;
        }
        if (Texture(catalog, NormalName, normalMap: true) is { } normal)
        {
            material.NormalEnabled = true;
            material.NormalTexture = normal;
        }
        _material = material;
        return material;
    }

    /// <summary>The install's procedural asteroid albedo (<c>resources.assets</c>: 2048 and 1024 pixels square; the larger is used).</summary>
    public const string DiffuseName = "proceduralAsteroidDiffuse";

    /// <summary>The install's procedural asteroid normal map (1024 pixels square, Unity's DXT5nm packing: x in alpha, y in green).</summary>
    public const string NormalName = "proceduralAsteroidNRM";

    private Texture2D? Texture(BodyTextureCatalog? catalog, string name, bool normalMap)
    {
        TextureEntry? entry = null;
        if (catalog is not null)
        {
            foreach (var candidate in catalog.FindByName(name))
            {
                if (entry is null || candidate.Width > entry.Width)
                    entry = candidate;
            }
        }
        if (catalog is null || entry is null)
        {
            _log($"[Periapsis.Godot] asteroid texture '{name}' not found in the install's textures; plain rock");
            return null;
        }
        var image = CatalogImages.Decode(catalog, entry, name, _log);
        if (image is null)
            return null;
        if (normalMap)
        {
            if (image.IsCompressed())
                image.Decompress();
            UnpackNormalMap(image);
            image.GenerateMipmaps();
        }
        else if (!image.IsCompressed() && !image.HasMipmaps())
            image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Unity's DXT5nm keeps a normal's x in the alpha channel and y in green; Godot's normal map is the plain RGB vector. z is rebuilt from the two.</summary>
    internal static void UnpackNormalMap(Image image)
    {
        image.ClearMipmaps(); // plan 697: a decompressed image keeps its mip chain, and SetData below takes the top level only
        image.Convert(Image.Format.Rgba8);
        var data = image.GetData();
        for (var i = 0; i + 3 < data.Length; i += 4)
        {
            var x = data[i + 3] / 255f * 2f - 1f;
            var y = data[i + 1] / 255f * 2f - 1f;
            var z = Mathf.Sqrt(Mathf.Max(0f, 1f - x * x - y * y));
            data[i] = data[i + 3];
            data[i + 2] = (byte)Mathf.Clamp((z * 0.5f + 0.5f) * 255f, 0f, 255f);
            data[i + 3] = 255;
        }
        image.SetData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, data);
    }
}
