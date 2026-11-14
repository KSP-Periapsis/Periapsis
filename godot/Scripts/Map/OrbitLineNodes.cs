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
        public Color[] Colors = Array.Empty<Color>();
        public double[] Pos = Array.Empty<double>();
        public int Stride = 1;
        public bool Shown;
        public Color Color;
        public int PointCount;
        public bool Closed;
        public int AttractorId;
        public OrbitLineKind Kind;
        public int OwnerId;
        // Plan 334: what the ribbon was last built from; a line whose inputs are all the same needs no new mesh (a still camera, a vessel on rails seen from the same place).
        public double[] Signature = new double[SignatureLength];
        public bool HaveSignature;
    }

    private readonly Node3D _parent;
    private readonly Dictionary<long, Entry> _entries = new();
    private readonly HashSet<long> _used = new();

    public OrbitLineNodes(Node3D parent) => _parent = parent;

    /// <summary>Lines drawn at the last <see cref="Update"/>.</summary>
    public int DrawnCount => _used.Count;

    /// <summary>Plan 331 (the frame-cost report): microseconds the last <see cref="Update"/> spent handing meshes to the renderer, and the points of the lines it built.</summary>
    public static ulong SubmitUsec;
    public static int PointsBuilt;
    public static ulong MathUsec;

    private static long Key(OrbitLineKind kind, int ownerId) => ((long)kind << 32) | (uint)ownerId;

    /// <summary>
    /// Plan 334 (the tracking station): the vessel whose lines are drawn as the selected one; every other vessel's lines are fainter and thinner. -1 (a flight's map) draws them all alike.
    /// </summary>
    public int EmphasisedVessel { get; set; } = -1;

    /// <summary>Plan 416: the target vessel (its lines are drawn in the target colour) and the target body (its own orbit line the same); -1 for none.</summary>
    public int TargetVessel { get; set; } = -1;

    public int TargetBody { get; set; } = -1;

    private bool IsTargetLine(OrbitLine line) =>
        (line.Kind == OrbitLineKind.Body && TargetBody >= 0 && line.OwnerId == TargetBody)
        || (TargetVessel >= 0 && line.Kind is OrbitLineKind.Vessel or OrbitLineKind.Patch or OrbitLineKind.Escape && line.OwnerId == TargetVessel)
        || (TargetVessel >= 0 && line.Kind == OrbitLineKind.PatchLater && line.OwnerId / 8 == TargetVessel);

    private bool IsOtherVessel(OrbitLine line) =>
        EmphasisedVessel >= 0 && line.Kind is OrbitLineKind.Vessel or OrbitLineKind.Patch or OrbitLineKind.Escape or OrbitLineKind.PatchLater
        && (line.Kind == OrbitLineKind.PatchLater ? line.OwnerId / 8 : line.OwnerId) != EmphasisedVessel;

    private Color ColorOf(OrbitLine line)
    {
        var color = line.Kind switch
        {
            OrbitLineKind.Body => UiTheme.MapBodyOrbit,
            OrbitLineKind.Vessel => UiTheme.MapVesselOrbit,
            OrbitLineKind.Patch or OrbitLineKind.PatchLater => UiTheme.MapPatch,
            OrbitLineKind.GhostCurrent => UiTheme.MapGhost,
            OrbitLineKind.GhostPatch or OrbitLineKind.GhostPatchLater => UiTheme.MapGhostPatch,
            OrbitLineKind.GhostTransfer => UiTheme.MapGhostTransfer,
            OrbitLineKind.Contract => line.Matched ? UiTheme.MapContractMatched : UiTheme.MapContractOrbit,
            _ => UiTheme.MapEscape,
        };
        if (IsTargetLine(line))
            color = UiTheme.MapTargetOrbit;
        if (line.Dimmed)
            color.A *= UiTheme.MapDimmedAlpha;
        color.A *= line.Alpha; // plan 382: a moon orbit too small on screen fades instead of vanishing
        if (IsOtherVessel(line))
            color.A *= UiTheme.StationOtherOrbitAlpha;
        return color;
    }

    private float WidthOf(OrbitLine line) =>
        UiTheme.Px(line.Kind == OrbitLineKind.Body ? UiTheme.MapBodyOrbitWidth : UiTheme.MapVesselOrbitWidth * (IsOtherVessel(line) ? UiTheme.StationOtherOrbitWidth : 1f));

    /// <summary>Rebuilds every line of <paramref name="set"/> for the camera as it stands now and hides the lines that are no longer drawn.</summary>
    /// <param name="set">What the sampler returned (inertial metres from the focus).</param>
    /// <param name="camera">The map camera (position and field of view).</param>
    /// <param name="viewportHeightPixels">The viewport height, for the pixel width.</param>
    /// <param name="scale">Display units per metre.</param>
    public void Update(OrbitLineSet set, Camera3D camera, double viewportHeightPixels, double scale)
    {
        _used.Clear();
        SubmitUsec = 0;
        MathUsec = 0;
        PointsBuilt = 0;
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
            // Engine calls only on a change: each is a round trip into the engine, and a line is rebuilt every frame.
            if (!entry.Shown)
            {
                entry.Node.Visible = true;
                entry.Shown = true;
            }
            var color = ColorOf(line);
            if (color != entry.Color)
            {
                entry.Material.AlbedoColor = color;
                entry.Color = color;
            }
            if (!Unchanged(entry, line, camPos, tanHalf, viewportHeightPixels, scale))
                Build(entry, line, camPos, tanHalf, viewportHeightPixels, scale);
        }
        foreach (var pair in _entries)
        {
            if (!_used.Contains(pair.Key) && pair.Value.Shown)
            {
                pair.Value.Node.Visible = false;
                pair.Value.Shown = false;
            }
        }
    }

    /// <summary>Plan 334: true when the ribbon of <paramref name="line"/> would come out as it is (same camera, size, width and the same first, middle and last points); remembers the inputs otherwise.</summary>
    private bool Unchanged(Entry entry, OrbitLine line, Vector3 camPos, double tanHalf, double viewportHeight, double scale)
    {
        var count = line.Count;
        var a = line.Points[0];
        var m = line.Points[count / 2];
        var z = line.Points[count - 1];
        Span<double> now = stackalloc double[SignatureLength];
        now[0] = camPos.X; now[1] = camPos.Y; now[2] = camPos.Z; now[3] = tanHalf; now[4] = viewportHeight; now[5] = scale; now[6] = count; now[7] = WidthOf(line);
        now[8] = a.X; now[9] = a.Y; now[10] = a.Z; now[11] = m.X; now[12] = m.Y; now[13] = m.Z; now[14] = z.X; now[15] = line.Closed ? 1 : 0; now[16] = z.Y; now[17] = z.Z;
        now[18] = line.FadeStart; now[19] = line.FadeEnd; // plan 1655: the gradient is baked into the vertex colours
        var same = entry.HaveSignature && entry.PointCount > 0;
        // The camera, the size, the width, the point count and closedness must be the same to the bit.
        for (var i = 0; i < 8 && same; i++)
            same = BitConverter.DoubleToInt64Bits(entry.Signature[i]) == BitConverter.DoubleToInt64Bits(now[i]);
        same = same && entry.Signature[15] == now[15];
        for (var i = 18; i < SignatureLength && same; i++)
            same = BitConverter.DoubleToInt64Bits(entry.Signature[i]) == BitConverter.DoubleToInt64Bits(now[i]);
        // Plan 1578: the three sample points may have moved by less than a fraction of a pixel (where they are drawn, from this camera). A line seen from a focus that moves
        // (rails warp: 100s of game seconds a frame, so every line shifted by a hair in every frame and every ribbon was rebuilt, 2 ms for a handful of lines) is rebuilt when it
        // has moved a visible amount; the comparison is against the last build, so the error never builds up past the bound.
        if (same)
        {
            var perPixel = 2.0 * tanHalf / System.Math.Max(viewportHeight, 1.0);
            same = PointStill(entry.Signature, now, 8, 9, 10, camPos, scale, perPixel)
                && PointStill(entry.Signature, now, 11, 12, 13, camPos, scale, perPixel)
                && PointStill(entry.Signature, now, 14, 16, 17, camPos, scale, perPixel);
        }
        if (same)
            return true;
        for (var i = 0; i < SignatureLength; i++)
            entry.Signature[i] = now[i];
        entry.HaveSignature = true;
        return false;
    }

    /// <summary>Plan 1578: the number of values in a ribbon's signature (see <see cref="Unchanged"/>).</summary>
    private const int SignatureLength = 20;

    /// <summary>Plan 1578: how far (pixels, as drawn from the camera) a line's sample point may move before its ribbon is built again.</summary>
    public const double StillPixels = 0.2;

    /// <summary>True when the point held at the three indices of <paramref name="before"/> and of <paramref name="now"/> (sim metres) draws less than <see cref="StillPixels"/> apart.</summary>
    private static bool PointStill(double[] before, ReadOnlySpan<double> now, int ix, int iy, int iz, Vector3 camPos, double scale, double perPixel)
    {
        double dx = (now[ix] - before[ix]) * scale, dy = (now[iz] - before[iz]) * scale, dz = (now[iy] - before[iy]) * scale; // sim (x, y, z) to Godot (x, z, -y): lengths only
        var moved = System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
        if (moved <= 0.0)
            return true;
        double px = now[ix] * scale - camPos.X, py = now[iz] * scale - camPos.Y, pz = -now[iy] * scale - camPos.Z;
        var distance = System.Math.Sqrt(px * px + py * py + pz * pz);
        return moved < StillPixels * perPixel * distance;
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
            VertexColorUseAsAlbedo = true, // plan 1655: a long path's brightness gradient, baked per vertex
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

    /// <summary>Plan 331: a segment of the drawn line is about this many pixels long at most; a line with more points than that needs is drawn with every n-th point.</summary>
    public const double TargetSegmentPixels = 3.0;

    /// <summary>Plan 331: never fewer points than this per line, and never skip more than this many (the sampler's exact apsis points stay within the 0.1 % of the checks).</summary>
    public const int MinPointsPerLine = 48;
    public const int MaxStride = 8;

    /// <summary>Points the line's ribbon needs for its size on screen: the line is measured through a few evenly taken points (screen length of their chords).</summary>
    private static int StrideFor(OrbitLine line, Vector3 camPos, double perPixel, double scale)
    {
        var count = line.Count;
        if (count < MinPointsPerLine * 2)
            return 1;
        const int probes = 32;
        double lengthPixels = 0, px = 0, py = 0, pz = 0;
        for (var k = 0; k <= probes; k++)
        {
            var index = (int)((long)(count - 1) * k / probes);
            var v = line.Points[index];
            // Godot axes: (x, z, -y), then the display scale.
            double x = v.X * scale, y = v.Z * scale, z = -v.Y * scale;
            if (k > 0)
            {
                double dx = x - px, dy = y - py, dz = z - pz;
                double mx = 0.5 * (x + px) - camPos.X, my = 0.5 * (y + py) - camPos.Y, mz = 0.5 * (z + pz) - camPos.Z;
                var distance = System.Math.Sqrt(mx * mx + my * my + mz * mz);
                lengthPixels += System.Math.Sqrt(dx * dx + dy * dy + dz * dz) / System.Math.Max(distance * perPixel, 1e-30);
            }
            px = x; py = y; pz = z;
        }
        // The chords undershoot the curve a little; a line that is mostly off screen is still as long, so it keeps its points.
        var needed = System.Math.Max(MinPointsPerLine, (int)(lengthPixels * 1.15 / TargetSegmentPixels));
        return System.Math.Clamp(count / needed, 1, MaxStride);
    }

    private void Build(Entry entry, OrbitLine line, Vector3 camPos, double tanHalf, double viewportHeight, double scale)
    {
        var count = line.Count;
        PointsBuilt += count;
        var tLoop = Time.GetTicksUsec();
        var pixelWidth = WidthOf(line);
        var perPixel = 2.0 * tanHalf / System.Math.Max(viewportHeight, 1.0);
        var stride = StrideFor(line, camPos, perPixel, scale);
        // The points drawn: every stride-th, and the last of an open line (a closed line is closed by its first point repeated).
        var used = (count - 1) / stride + 1;
        var closed = line.Closed;
        if (!closed && (used - 1) * stride != count - 1)
            used++;
        var total = closed ? used + 1 : used;
        entry.Stride = stride;
        if (entry.Vertices.Length != total * 2)
            entry.Vertices = new Vector3[total * 2];
        if (entry.Pos.Length < total * 3)
            entry.Pos = new double[total * 3];

        // Plain doubles in tight loops: the engine's vector type is a slow detour in a debug build (this loop was 0.4 microseconds a point).
        var pos = entry.Pos;
        var points = line.Points;
        for (var i = 0; i < total; i++)
        {
            int index = closed ? (i % used) * stride : System.Math.Min(i * stride, count - 1);
            var v = points[index];
            pos[3 * i] = v.X * scale;
            pos[3 * i + 1] = v.Z * scale;
            pos[3 * i + 2] = -v.Y * scale;
        }
        var cx = camPos.X;
        var cy = camPos.Y;
        var cz = camPos.Z;
        var halfPixels = 0.5 * pixelWidth * perPixel;
        var vertices = entry.Vertices;
        for (var i = 0; i < total; i++)
        {
            int prev, next;
            if (closed)
            {
                // Total points = used + 1 with the first repeated: the neighbours wrap over the distinct ones.
                var k = i % used;
                prev = (k - 1 + used) % used;
                next = (k + 1) % used;
            }
            else
            {
                prev = System.Math.Max(i - 1, 0);
                next = System.Math.Min(i + 1, total - 1);
            }
            double x = pos[3 * i], y = pos[3 * i + 1], z = pos[3 * i + 2];
            double tx = pos[3 * next] - pos[3 * prev], ty = pos[3 * next + 1] - pos[3 * prev + 1], tz = pos[3 * next + 2] - pos[3 * prev + 2];
            double vx = x - cx, vy = y - cy, vz = z - cz;
            // side = tangent x view
            double sx = ty * vz - tz * vy, sy = tz * vx - tx * vz, sz = tx * vy - ty * vx;
            var length = System.Math.Sqrt(sx * sx + sy * sy + sz * sz);
            if (length > 1e-30)
            {
                var half = halfPixels * System.Math.Sqrt(vx * vx + vy * vy + vz * vz) / length;
                sx *= half; sy *= half; sz *= half;
            }
            else
            {
                sx = sy = sz = 0.0;
            }
            vertices[2 * i] = new Vector3(x + sx, y + sy, z + sz);
            vertices[2 * i + 1] = new Vector3(x - sx, y - sy, z - sz);
        }

        var tMath = Time.GetTicksUsec();
        MathUsec += tMath - tLoop;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = entry.Vertices;
        // Plan 1655: the brightness along a long path (1 everywhere for a line without a gradient), multiplied with the line's colour by the material.
        if (entry.Colors.Length != total * 2)
            entry.Colors = new Color[total * 2];
        for (var i = 0; i < total; i++)
        {
            var f = OrbitLapRules.BrightnessAt(line.FadeStart, line.FadeEnd, closed ? 0 : i, total);
            var c = new Color(f, f, f, 1f);
            entry.Colors[2 * i] = c;
            entry.Colors[2 * i + 1] = c;
        }
        arrays[(int)Mesh.ArrayType.Color] = entry.Colors;
        entry.Mesh.ClearSurfaces();
        entry.Mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.TriangleStrip, arrays);
        SubmitUsec += Time.GetTicksUsec() - tMath;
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
