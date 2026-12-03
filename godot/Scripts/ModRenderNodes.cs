// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1765: draws the mesh and line objects a mod's own code made under the parts of the controlled vessel (a KAS cable or pipe, drawn from
/// cylinders the mod scales and turns, or a line the mod sets the points of), read from <see cref="IExternalModuleProvider.RenderObjects"/>. One
/// <see cref="MeshInstance3D"/> per object, under the holder of the part that owns it, with an <see cref="ArrayMesh"/> built when the provider hands
/// over a new record for it. The provider's list is the same object between steps, so a frame with nothing changed costs one reference compare (no
/// per-part work, no mesh build). A line is drawn as a tube of its half widths, six sides, so it has a width a camera sees.
/// </summary>
/// <remarks>
/// The numbers are in the owner part's own frame: the head maps each through <see cref="GodotFrames.ModelBasis"/>, as it maps a part's model, so the
/// result sits in the holder's space. Only the controlled vessel's objects are drawn [H: the provider reads every loaded vessel's; the head holds the
/// part nodes of the controlled one only, as <see cref="ModParticleNodes"/> does].
/// </remarks>
public sealed partial class ModRenderNodes : Node
{
    /// <summary>The sides of a tube a line is drawn as.</summary>
    public const int TubeSides = 6;

    private sealed class Drawn
    {
        public required MeshInstance3D Node;
        public ExternalRenderObject? Record;
    }

    private readonly Dictionary<(string Part, int Id), Drawn> _drawn = new();
    private readonly Dictionary<string, int> _partIndex = new(StringComparer.Ordinal);

    /// <summary>
    /// Plan 1773: a material per colour, texture file and texture transform. The texture itself is loaded once per file by the shared cache (the part
    /// models' loaders), so two objects that name one file share its decode.
    /// </summary>
    private readonly Dictionary<(float, float, float, float, string, float, float, float, float), StandardMaterial3D> _materials = new();
    private readonly TextureCache _textures = new(message => GD.Print("[Periapsis.Godot] " + message));
    private static readonly float[] NoTransform = { 1f, 1f, 0f, 0f };
    private IReadOnlyList<RenderPartSnapshot>? _indexedParts;
    private IReadOnlyList<ExternalRenderObject>? _last;

    /// <summary>How many objects are drawn now (harness).</summary>
    public int DrawnCount => _drawn.Count;

    /// <summary>How many meshes were built since the flight started (harness): one per object added or changed, none for a frame with no change.</summary>
    public int Builds { get; private set; }

    /// <summary>Reads the provider's objects and draws the controlled vessel's under its part holders.</summary>
    public void Update(RenderVesselSnapshot primary, VesselNodes vessel, IReadOnlyList<(int Index, VesselNodes Nodes)>? others = null, RenderFrameSnapshot? frame = null,
        Func<int, string>? vesselKey = null)
    {
        var objects = ExternalModules.Provider?.RenderObjects();
        // Plan 2125: the other vessels' nodes count too (a cable of a winch on another craft, drawn while a person holds its end): a change of the set re-reads the list.
        // Plan 2133: so does the controlled vessel (its part list and its key): a person who boarded and went out again is a new vessel with the same objects list.
        var primaryKey = vesselKey?.Invoke(DemoFreePlaySession.PrimaryVesselIndex);
        var signature = (others?.Count ?? 0) * 17 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(primary.Parts ?? (object)this) + (primaryKey?.GetHashCode() ?? 0) * 7 + vessel.PartNodes.Count;
        if (others is not null)
            foreach (var (_, nodes) in others)
                signature = unchecked(signature * 31 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(nodes) + nodes.PartNodes.Count);
        if (ReferenceEquals(objects, _last) && signature == _othersSignature)
            return;
        _last = objects;
        _othersSignature = signature;
        if (objects is null || objects.Count == 0)
        {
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
        var seen = new HashSet<(string, int)>();
        foreach (var o in objects)
        {
            // Plan 2125: Active only says the owner part's vessel is the controlled one; an object of another vessel the head draws (a winch's cable while a person
            // outside holds its end) is drawn under that vessel's part node, and one whose vessel is not drawn finds no holder and is skipped.
            Node3D? holder = null;
            // Plan 2133: a part id is unique in a vessel, not in the world (a craft launched twice has the same ids twice), so the vessel's key picks the holder.
            if (_partIndex.TryGetValue(o.PartId, out var index) && index < vessel.PartNodes.Count && (primaryKey is null || o.VesselKey == primaryKey))
                holder = vessel.PartNodes[index];
            else if (others is not null && frame is { } snapshot)
                holder = HolderInOthers(o.PartId, o.VesselKey, others, snapshot, vesselKey);
            if (holder is null || !GodotObject.IsInstanceValid(holder))
                continue;
            var key = (o.PartId, o.Id);
            seen.Add(key);
            if (!_drawn.TryGetValue(key, out var drawn) || !GodotObject.IsInstanceValid(drawn.Node) || drawn.Node.GetParent() != holder)
            {
                if (drawn is not null && GodotObject.IsInstanceValid(drawn.Node))
                    drawn.Node.QueueFree();
                drawn = new Drawn { Node = new MeshInstance3D { Name = "ModRender" + o.Id } };
                _drawn[key] = drawn;
                holder.AddChild(drawn.Node);
            }
            if (ReferenceEquals(drawn.Record, o))
                continue;
            drawn.Record = o;
            drawn.Node.Mesh = Build(o);
            drawn.Node.MaterialOverride = MaterialFor(o);
            Builds++;
        }
        foreach (var key in _drawn.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            if (GodotObject.IsInstanceValid(_drawn[key].Node))
                _drawn[key].Node.QueueFree();
            _drawn.Remove(key);
        }
    }

    /// <summary>
    /// Harness (plan 2125): each drawn object's owner part, texture, whether its node is visible in the scene tree and the longest side of its world bounds (m), read from
    /// the nodes themselves, so a check can say the object is in the head's tree and as long as the mod's mesh.
    /// </summary>
    public IReadOnlyList<(string PartId, string? Texture, bool InTree, bool Visible, double LongestSide)> DrawnInfo()
    {
        var list = new List<(string, string?, bool, bool, double)>();
        foreach (var ((part, _), d) in _drawn)
        {
            if (!GodotObject.IsInstanceValid(d.Node))
                continue;
            var inTree = d.Node.IsInsideTree();
            var box = d.Node.Mesh is null ? new Aabb() : d.Node.GlobalTransform * d.Node.Mesh.GetAabb();
            var size = box.Size;
            list.Add((part, d.Record?.TexturePath, inTree, inTree && d.Node.IsVisibleInTree(), Math.Max(size.X, Math.Max(size.Y, size.Z))));
        }
        return list;
    }

    private int _othersSignature;
    private readonly Dictionary<object, Dictionary<string, int>> _otherIndex = new(ReferenceEqualityComparer.Instance);

    /// <summary>Plan 2125: the part node of another drawn vessel that has the part id, or null.</summary>
    private Node3D? HolderInOthers(string partId, string objectVessel, IReadOnlyList<(int Index, VesselNodes Nodes)> others, RenderFrameSnapshot frame, Func<int, string>? vesselKey)
    {
        foreach (var (vesselIndex, nodes) in others)
        {
            if (vesselIndex >= frame.Vessels.Count || frame.Vessels[vesselIndex].Parts is not { } parts)
                continue;
            if (vesselKey is not null && vesselKey(vesselIndex) != objectVessel)
                continue;
            if (!_otherIndex.TryGetValue(parts, out var map))
            {
                if (_otherIndex.Count > 64)
                    _otherIndex.Clear(); // the part lists are replaced when a craft changes: keep the table small
                map = new Dictionary<string, int>(StringComparer.Ordinal);
                for (var i = 0; i < parts.Count; i++)
                    if (parts[i].PartInstanceId is { } id)
                        map[id] = i;
                _otherIndex[parts] = map;
            }
            if (map.TryGetValue(partId, out var at) && at < nodes.PartNodes.Count)
                return nodes.PartNodes[at];
        }
        return null;
    }

    /// <summary>Removes every object (the flight ends, or nothing is drawn any more).</summary>
    public void Clear()
    {
        foreach (var d in _drawn.Values)
            if (GodotObject.IsInstanceValid(d.Node))
                d.Node.QueueFree();
        _drawn.Clear();
    }

    /// <summary>
    /// The object's material: its colour, and when the mod's material names a texture file (plan 1773), that texture (through the shared cache) with the
    /// material's texture scale and offset. A texture that does not load leaves the colour alone.
    /// </summary>
    private StandardMaterial3D MaterialFor(ExternalRenderObject o)
    {
        var colour = o.Colour;
        var uv = o.UvTransform ?? NoTransform;
        var key = (colour[0], colour[1], colour[2], colour[3], o.TexturePath ?? "", uv[0], uv[1], uv[2], uv[3]);
        if (!_materials.TryGetValue(key, out var material))
        {
            material = new StandardMaterial3D
            {
                AlbedoColor = new Color(colour[0], colour[1], colour[2], colour[3]),
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Roughness = 0.6f,
            };
            if (colour[3] < 1f)
                material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
            if (o.TexturePath is not null && _textures.Load(o.TexturePath) is { } texture)
            {
                material.AlbedoTexture = texture;
                material.Uv1Scale = new Vector3(uv[0], uv[1], 1f);
                material.Uv1Offset = new Vector3(uv[2], uv[3], 0f);
            }
            _materials[key] = material;
        }
        return material;
    }

    /// <summary>The object's triangles in the head's space, with normals; a line becomes a tube.</summary>
    private static ArrayMesh Build(ExternalRenderObject o)
    {
        var basis = GodotFrames.ModelBasis;
        Vector3[] vertices;
        int[] indices;
        if (o.IsLine)
            (vertices, indices) = Tube(o, basis);
        else
        {
            var source = o.Vertices;
            vertices = new Vector3[source.Length / 3];
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = basis * new Vector3(source[3 * i], source[3 * i + 1], source[3 * i + 2]);
            indices = o.Triangles ?? Array.Empty<int>();
        }
        var normals = new Vector3[vertices.Length];
        // Plan 1780: the model basis reflects the mesh (a determinant of -1), which turns each triangle's cross product inside out. A mod's winding is
        // outward (Procedural Parts' cap triangles agree with the normals the mod wrote, measured), so a mesh object's normals are flipped back. A line's
        // tube is built in the head's own space, so it keeps its sign.
        var sign = !o.IsLine && basis.Determinant() < 0f ? -1f : 1f;
        for (var t = 0; t + 2 < indices.Length; t += 3)
        {
            var a = vertices[indices[t]];
            var b = vertices[indices[t + 1]];
            var c = vertices[indices[t + 2]];
            var n = sign * (b - a).Cross(c - a);
            normals[indices[t]] += n;
            normals[indices[t + 1]] += n;
            normals[indices[t + 2]] += n;
        }
        for (var i = 0; i < normals.Length; i++)
            normals[i] = normals[i].LengthSquared() > 1e-12f ? normals[i].Normalized() : Vector3.Up;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        // Plan 1773: the mesh's texture coordinates, as the provider read them (the same file's rows, no flip: the head's loaders match the part models').
        if (!o.IsLine && o.Uvs is { } uvs && uvs.Length == 2 * vertices.Length)
        {
            var texCoords = new Vector2[vertices.Length];
            for (var i = 0; i < texCoords.Length; i++)
                texCoords[i] = new Vector2(uvs[2 * i], uvs[2 * i + 1]);
            arrays[(int)Mesh.ArrayType.TexUV] = texCoords;
        }
        var mesh = new ArrayMesh();
        if (vertices.Length > 0 && indices.Length > 0)
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    /// <summary>A line's points as a tube of <see cref="TubeSides"/> sides, each ring turned about the line's tangent.</summary>
    private static (Vector3[] Vertices, int[] Indices) Tube(ExternalRenderObject o, Basis basis)
    {
        var points = o.Vertices.Length / 3;
        var widths = o.Widths ?? Array.Empty<float>();
        var at = new Vector3[points];
        for (var i = 0; i < points; i++)
            at[i] = basis * new Vector3(o.Vertices[3 * i], o.Vertices[3 * i + 1], o.Vertices[3 * i + 2]);
        var vertices = new Vector3[points * TubeSides];
        var indices = new List<int>();
        Vector3 lastSide = Vector3.Right;
        for (var i = 0; i < points; i++)
        {
            var before = at[Math.Max(0, i - 1)];
            var after = at[Math.Min(points - 1, i + 1)];
            var tangent = (after - before).LengthSquared() > 1e-12f ? (after - before).Normalized() : Vector3.Up;
            // The side axis: perpendicular to the tangent, kept from the last ring where the tangent is near vertical.
            var side = tangent.Cross(Vector3.Up);
            side = side.LengthSquared() > 1e-6f ? side.Normalized() : (tangent.Cross(lastSide)).Normalized();
            lastSide = side;
            var up = side.Cross(tangent).Normalized();
            var radius = i < widths.Length ? widths[i] : 0.01f;
            for (var k = 0; k < TubeSides; k++)
            {
                var angle = 2f * MathF.PI * k / TubeSides;
                vertices[i * TubeSides + k] = at[i] + (side * MathF.Cos(angle) + up * MathF.Sin(angle)) * radius;
            }
        }
        for (var i = 0; i + 1 < points; i++)
            for (var k = 0; k < TubeSides; k++)
            {
                var a = i * TubeSides + k;
                var b = i * TubeSides + (k + 1) % TubeSides;
                var c = (i + 1) * TubeSides + k;
                var d = (i + 1) * TubeSides + (k + 1) % TubeSides;
                indices.AddRange(new[] { a, c, b, b, c, d });
            }
        return (vertices, indices.ToArray());
    }
}
