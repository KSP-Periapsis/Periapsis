// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The orbit lines of the map (plan 269): one mesh per <see cref="OrbitLine"/> of the shared sampler, each a triangle strip a fixed number of screen
/// pixels wide, rebuilt every frame from the sampler's inertial points. Godot has no thick lines, so the ribbon is built on the CPU: at each point the
/// side offset is the line's tangent crossed with the view direction, scaled by that point's distance to the camera so the stroke keeps its pixel width
/// from near to far. The points are scaled by the map factor only here, at the last step, from the sampler's double-precision output. Colours and widths
/// are <see cref="UiTheme"/>'s.
/// </summary>
public sealed class OrbitLineNodes
{
    private sealed class Entry
    {
        public MeshInstance3D Node = null!;
        public ArrayMesh Mesh = null!;
        public StandardMaterial3D Material = null!;
        public Vector3[] Vertices = Array.Empty<Vector3>();
        public int PointCount;
        public bool Closed;
        public int AttractorId;
        public OrbitLineKind Kind;
        public int OwnerId;
    }

    private readonly Node3D _parent;
    private readonly Dictionary<long, Entry> _entries = new();
    private readonly HashSet<long> _used = new();

    public OrbitLineNodes(Node3D parent) => _parent = parent;

    /// <summary>Lines drawn at the last <see cref="Update"/>.</summary>
    public int DrawnCount => _used.Count;

    private static long Key(OrbitLineKind kind, int ownerId) => ((long)kind << 32) | (uint)ownerId;

    private static Color ColorOf(OrbitLine line)
    {
        var color = line.Kind switch
        {
            OrbitLineKind.Body => UiTheme.MapBodyOrbit,
            OrbitLineKind.Vessel => UiTheme.MapVesselOrbit,
            OrbitLineKind.Patch => UiTheme.MapPatch,
            OrbitLineKind.GhostCurrent => UiTheme.MapGhost,
            OrbitLineKind.GhostPatch => UiTheme.MapGhostPatch,
            OrbitLineKind.GhostTransfer => UiTheme.MapGhostTransfer,
            _ => UiTheme.MapEscape,
        };
        if (line.Dimmed)
            color.A *= UiTheme.MapDimmedAlpha;
        return color;
    }

    private static float WidthOf(OrbitLine line) =>
        UiTheme.Px(line.Kind == OrbitLineKind.Body ? UiTheme.MapBodyOrbitWidth : UiTheme.MapVesselOrbitWidth);

    /// <summary>Rebuilds every line of <paramref name="set"/> for the camera as it stands now and hides the lines that are no longer drawn.</summary>
    /// <param name="set">What the sampler returned (inertial metres from the focus).</param>
    /// <param name="camera">The map camera (position and field of view).</param>
    /// <param name="viewportHeightPixels">The viewport height, for the pixel width.</param>
    /// <param name="scale">Display units per metre.</param>
    public void Update(OrbitLineSet set, Camera3D camera, double viewportHeightPixels, double scale)
    {
        _used.Clear();
        var tanHalf = System.Math.Tan(camera.Fov * System.Math.PI / 360.0);
        var camPos = camera.GlobalPosition;
        foreach (var line in set.Lines)
        {
            if (line.Count < 2)
                continue;
            var key = Key(line.Kind, line.OwnerId);
            if (!_entries.TryGetValue(key, out var entry))
            {
                entry = Create(line);
                _entries[key] = entry;
            }
            _used.Add(key);
            entry.Node.Visible = true;
            entry.Material.AlbedoColor = ColorOf(line);
            Build(entry, line, camPos, tanHalf, viewportHeightPixels, scale);
        }
        foreach (var pair in _entries)
        {
            if (!_used.Contains(pair.Key))
                pair.Value.Node.Visible = false;
        }
    }

    private Entry Create(OrbitLine line)
    {
        var mesh = new ArrayMesh();
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            AlbedoColor = ColorOf(line),
        };
        var node = new MeshInstance3D
        {
            Name = "OrbitLine_" + line.Kind + "_" + line.OwnerId,
            Mesh = mesh,
            MaterialOverride = material,
            Layers = MapView.MapLayerMask,
            // The ribbon is rebuilt about the focus every frame: no culling by its bounds.
            ExtraCullMargin = 1.0e7f,
        };
        _parent.AddChild(node);
        return new Entry { Node = node, Mesh = mesh, Material = material, Kind = line.Kind, OwnerId = line.OwnerId };
    }

    private static void Build(Entry entry, OrbitLine line, Vector3 camPos, double tanHalf, double viewportHeight, double scale)
    {
        var count = line.Count;
        var total = line.Closed ? count + 1 : count;
        if (entry.Vertices.Length != total * 2)
            entry.Vertices = new Vector3[total * 2];
        var pixelWidth = WidthOf(line);
        var perPixel = 2.0 * tanHalf / System.Math.Max(viewportHeight, 1.0);

        Vector3 P(int i) => GodotFrames.Position(line.Points[line.Closed ? i % count : i]) * scale;

        for (var i = 0; i < total; i++)
        {
            var p = P(i);
            Vector3 prev, next;
            if (line.Closed)
            {
                prev = P((i - 1 + count) % count);
                next = P((i + 1) % count);
            }
            else
            {
                prev = P(System.Math.Max(i - 1, 0));
                next = P(System.Math.Min(i + 1, total - 1));
            }
            var view = p - camPos;
            var side = (next - prev).Cross(view);
            var length = side.Length();
            var half = 0.5 * pixelWidth * perPixel * view.Length();
            side = length > 1e-30 ? side / length * half : Vector3.Zero;
            entry.Vertices[2 * i] = p + side;
            entry.Vertices[2 * i + 1] = p - side;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = entry.Vertices;
        entry.Mesh.ClearSurfaces();
        entry.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.TriangleStrip, arrays);
        entry.PointCount = total;
        entry.Closed = line.Closed;
        entry.AttractorId = line.AttractorId;
    }

    /// <summary>
    /// The centre line of a drawn line as the mesh holds it (display units): read back from the uploaded vertices, the middle of each pair of ribbon vertices.
    /// For a closed line the repeated first point is dropped. False when that line is not drawn.
    /// </summary>
    public bool TryReadCentreLine(OrbitLineKind kind, int ownerId, out Vector3[] points, out int attractorId, out bool closed)
    {
        points = Array.Empty<Vector3>();
        attractorId = -1;
        closed = false;
        if (!_entries.TryGetValue(Key(kind, ownerId), out var entry) || !entry.Node.Visible || entry.Mesh.GetSurfaceCount() == 0)
            return false;
        var arrays = entry.Mesh.SurfaceGetArrays(0);
        var vertices = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var n = vertices.Length / 2 - (entry.Closed ? 1 : 0);
        points = new Vector3[n];
        for (var i = 0; i < n; i++)
            points[i] = (vertices[2 * i] + vertices[2 * i + 1]) * 0.5;
        attractorId = entry.AttractorId;
        closed = entry.Closed;
        return true;
    }

    /// <summary>The ribbon's width at its first point in display units and that point's distance to the camera (for the pixel-width check).</summary>
    public bool TryReadWidth(OrbitLineKind kind, int ownerId, Vector3 camPos, out double width, out double distance)
    {
        width = 0;
        distance = 0;
        if (!_entries.TryGetValue(Key(kind, ownerId), out var entry) || !entry.Node.Visible || entry.Vertices.Length < 2)
            return false;
        width = (entry.Vertices[0] - entry.Vertices[1]).Length();
        distance = ((entry.Vertices[0] + entry.Vertices[1]) * 0.5 - camPos).Length();
        return true;
    }
}
