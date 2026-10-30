// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// The outline of a craft as the air sees it (plan 646): the largest radius round the flow axis at 32 steps from the front to the tail (<see cref="Radius"/>), the
/// sharpest steps going aft where the diameter grows (the transonic collars sit behind them, <see cref="Collars"/>), and how far out each of 8 sectors reaches
/// (the plasma's rim streamers start there, so a fin or flap gets its own streak). Worked from the drawn meshes' boxes in the vessel's own frame, so it costs a few
/// thousand operations and is redone only when the part count changes, every few seconds, or when the flow turns by a couple of degrees relative to the craft.
/// </summary>
public sealed class CraftFlowProfile
{
    /// <summary>Steps along the craft from its front.</summary>
    public const int Bins = 32;

    /// <summary>Sectors round the axis.</summary>
    public const int Sectors = 8;

    /// <summary>A step where the diameter grows going aft: where it is on the axis, how big the larger side is and the step's height, metres.</summary>
    /// <param name="Centre">Where the craft's own cross-section at this step is centred, across the axis (perpendicular to the flow, in the vessel root's frame; plan 757).</param>
    public readonly record struct Step(float U, float Radius, float Height, Vector3 Centre);

    /// <summary>The largest radius at each step, metres, lightly smoothed.</summary>
    public readonly float[] Radius = new float[Bins];

    /// <summary>The farthest each sector reaches from the axis, metres, and how far behind the front that is.</summary>
    public readonly float[] SectorRadius = new float[Sectors];

    /// <summary>See <see cref="SectorRadius"/>.</summary>
    public readonly float[] SectorU = new float[Sectors];

    /// <summary>The sharpest growing steps (at most three, at least three bins apart), sharpest first.</summary>
    public readonly List<Step> Collars = new();

    /// <summary>Length from the front point to the tail along the flow, metres.</summary>
    public float Length { get; private set; } = 1f;

    /// <summary>The front point on the axis, in the vessel root's frame.</summary>
    public Vector3 FrontLocal { get; private set; }

    /// <summary>The flow direction (towards the tail) this was worked for, in the vessel root's frame.</summary>
    public Vector3 AxisLocal { get; private set; } = Vector3.Down;

    /// <summary>The largest radius of the whole outline.</summary>
    public float MaxRadius { get; private set; } = 1f;

    /// <summary>The largest radius within the first quarter of the length (the size of the bow).</summary>
    public float NoseRadius { get; private set; } = 0.5f;

    /// <summary>True when there is a drawn craft to measure.</summary>
    public bool Valid { get; private set; }

    /// <summary>Increases each time the numbers were redone (a user of them refreshes its texture on a change).</summary>
    public int Version { get; private set; }

    private readonly List<Vector3[]> _boxes = new(); // per mesh: 8 corners then 6 face centres, in the root's frame
    private int _partCount = -1;
    private int _boxAge;
    private int _profileAge;

    /// <summary>Forgets the cached boxes (a new craft).</summary>
    public void Clear()
    {
        _boxes.Clear();
        _partCount = -1;
        Valid = false;
        _profileAge = 1000;
    }

    /// <summary>
    /// Brings the outline up to date for the flow direction <paramref name="flowWorld"/> (the way the air moves past the craft). Cheap when nothing changed.
    /// Returns true when the numbers were redone.
    /// </summary>
    public bool Update(VesselNodes vessel, Vector3 flowWorld)
    {
        var rootBasis = vessel.Root.GlobalTransform.Basis;
        var flow = (rootBasis.Inverse() * flowWorld).Normalized();
        var parts = vessel.PartNodes.Count;
        var boxesNew = false;
        if (parts != _partCount || ++_boxAge > 240 || _boxes.Count == 0)
        {
            RebuildBoxes(vessel);
            _partCount = parts;
            _boxAge = 0;
            boxesNew = true;
        }
        if (_boxes.Count == 0)
        {
            Valid = false;
            return false;
        }
        _profileAge++;
        var turned = flow.Dot(AxisLocal) < 0.9994f;
        if (!boxesNew && Valid && !(turned && _profileAge >= 5) && _profileAge < 240)
            return false;
        Compute(flow);
        _profileAge = 0;
        return true;
    }

    private void RebuildBoxes(VesselNodes vessel)
    {
        _boxes.Clear();
        var toRoot = vessel.Root.GlobalTransform.AffineInverse();
        foreach (var mesh in vessel.PickMeshes())
        {
            if (mesh.Mesh is not { } m)
                continue;
            var box = m.GetAabb();
            if (box.Size.LengthSquared() < 1e-8f)
                continue;
            var to = toRoot * mesh.GlobalTransform;
            var pts = new Vector3[14];
            for (var i = 0; i < 8; i++)
                pts[i] = to * box.GetEndpoint(i);
            var c = box.GetCenter();
            var h = box.Size * 0.5f;
            pts[8] = to * (c + new Vector3(h.X, 0, 0));
            pts[9] = to * (c - new Vector3(h.X, 0, 0));
            pts[10] = to * (c + new Vector3(0, h.Y, 0));
            pts[11] = to * (c - new Vector3(0, h.Y, 0));
            pts[12] = to * (c + new Vector3(0, 0, h.Z));
            pts[13] = to * (c - new Vector3(0, 0, h.Z));
            _boxes.Add(pts);
        }
    }

    private void Compute(Vector3 axis)
    {
        var helper = Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right;
        var e1 = helper.Cross(axis).Normalized();
        var e2 = axis.Cross(e1).Normalized();
        // Extents along the axis and across it (the axis passes through the middle of the cross-section's box).
        float sMin = float.MaxValue, sMax = float.MinValue, aMin = float.MaxValue, aMax = float.MinValue, bMin = float.MaxValue, bMax = float.MinValue;
        foreach (var pts in _boxes)
        {
            for (var i = 0; i < 8; i++)
            {
                var p = pts[i];
                var s = (float)p.Dot(axis);
                sMin = Math.Min(sMin, s);
                sMax = Math.Max(sMax, s);
                var a = (float)p.Dot(e1);
                var b = (float)p.Dot(e2);
                aMin = Math.Min(aMin, a);
                aMax = Math.Max(aMax, a);
                bMin = Math.Min(bMin, b);
                bMax = Math.Max(bMax, b);
            }
        }
        var ca = 0.5f * (aMin + aMax);
        var cb = 0.5f * (bMin + bMax);
        var length = Math.Max(sMax - sMin, 0.5f);
        Array.Clear(Radius, 0, Bins);
        // Plan 757: per step, the centroid of the parts' cross-sections (each box's centre line at that height, weighted by the box's area), across the axis.
        var sliceWeight = new float[Bins];
        var sliceSum = new Vector3[Bins];
        var defaultCentre = e1 * ca + e2 * cb;
        for (var k = 0; k < Sectors; k++)
        {
            SectorRadius[k] = 0f;
            SectorU[k] = 0f;
        }
        foreach (var pts in _boxes)
        {
            float u0 = float.MaxValue, u1 = float.MinValue, rCorner = 0f, rFace = 0f;
            for (var i = 0; i < pts.Length; i++)
            {
                var p = pts[i];
                var u = (float)p.Dot(axis) - sMin;
                var x = (float)p.Dot(e1) - ca;
                var y = (float)p.Dot(e2) - cb;
                var r = (float)Math.Sqrt(x * x + y * y);
                if (i < 8)
                {
                    u0 = Math.Min(u0, u);
                    u1 = Math.Max(u1, u);
                    rCorner = Math.Max(rCorner, r);
                }
                else
                {
                    rFace = Math.Max(rFace, r);
                }
                // The sectors: where each reaches farthest.
                var sector = ((int)Math.Floor((Math.Atan2(y, x) + Math.PI) / (2.0 * Math.PI) * Sectors)) % Sectors;
                if (r > SectorRadius[sector] + 1e-3f || (r > SectorRadius[sector] - 1e-3f && u < SectorU[sector]))
                {
                    SectorRadius[sector] = r;
                    SectorU[sector] = u;
                }
            }
            // A round part's box has its corners 41 % out; a flat fin's face centre misses its tip: the larger of the face centre and 3/4 of the corner.
            var rBox = Math.Max(rFace, 0.75f * rCorner);
            var b0 = Math.Clamp((int)Math.Floor(u0 / length * Bins), 0, Bins - 1);
            var b1 = Math.Clamp((int)Math.Floor(u1 / length * Bins - 1e-4f), 0, Bins - 1);
            // The box's centre line: the farthest-apart pair of opposite face centres.
            var cl0 = pts[8];
            var cl1 = pts[9];
            for (var f = 10; f <= 12; f += 2)
            {
                if ((pts[f] - pts[f + 1]).LengthSquared() > (cl0 - cl1).LengthSquared())
                {
                    cl0 = pts[f];
                    cl1 = pts[f + 1];
                }
            }
            var s0 = (float)cl0.Dot(axis) - sMin;
            var s1 = (float)cl1.Dot(axis) - sMin;
            for (var b = b0; b <= b1; b++)
            {
                Radius[b] = Math.Max(Radius[b], rBox);
                var uBin = (b + 0.5f) * length / Bins;
                var t = Math.Abs(s1 - s0) < 1e-3f ? 0.5f : Math.Clamp((uBin - s0) / (s1 - s0), 0f, 1f);
                var centre = cl0.Lerp(cl1, t);
                var w = rBox * rBox + 1e-4f;
                sliceWeight[b] += w;
                sliceSum[b] += (centre - axis * (float)centre.Dot(axis)) * w;
            }
        }
        // Gaps (a bin no box reaches) take the larger neighbour; then one smoothing pass that keeps the steps.
        for (var b = 1; b < Bins - 1; b++)
        {
            if (Radius[b] <= 0f)
                Radius[b] = Math.Min(Radius[b - 1], Math.Max(Radius[b + 1], 0f));
        }
        var smooth = new float[Bins];
        for (var b = 0; b < Bins; b++)
        {
            var a = Radius[Math.Max(b - 1, 0)];
            var c = Radius[Math.Min(b + 1, Bins - 1)];
            smooth[b] = 0.2f * a + 0.6f * Radius[b] + 0.2f * c;
        }
        // Collars: the sharpest growth of the radius going aft, not from a point (a nose tip is not a step).
        Collars.Clear();
        var candidates = new List<(float Height, int Bin)>();
        for (var b = 1; b < Bins; b++)
        {
            var fore = Radius[b - 1];
            var aft = Radius[b];
            var height = aft - fore;
            if (fore > 0.12f && aft > 0.35f && aft > fore * 1.28f && height > 0.12f)
                candidates.Add((height, b));
        }
        candidates.Sort((x, y) => y.Height.CompareTo(x.Height));
        foreach (var (height, bin) in candidates)
        {
            var near = false;
            foreach (var chosen in Collars)
            {
                if (Math.Abs(chosen.U / length * Bins - bin) < 3f)
                    near = true;
            }
            if (near)
                continue;
            var sliceCentre = sliceWeight[bin] > 0f ? sliceSum[bin] / sliceWeight[bin] : defaultCentre;
            Collars.Add(new Step(bin * length / Bins, Radius[bin], height, sliceCentre));
            if (Collars.Count == 3)
                break;
        }
        Array.Copy(smooth, Radius, Bins);
        var max = 0f;
        var nose = 0f;
        for (var b = 0; b < Bins; b++)
        {
            max = Math.Max(max, Radius[b]);
            if (b < Bins / 4)
                nose = Math.Max(nose, Radius[b]);
        }
        MaxRadius = Math.Max(max, 0.3f);
        NoseRadius = Math.Max(nose, 0.25f * MaxRadius);
        Length = length;
        AxisLocal = axis;
        FrontLocal = axis * sMin + e1 * ca + e2 * cb;
        Valid = true;
        Version++;
    }
}
