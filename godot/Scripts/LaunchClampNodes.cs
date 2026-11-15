// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// One launch clamp's tower, unfolded to the ground (plan 264). The unfold rule is the Unity head's <c>LaunchClampPresenter.Unfold</c>
/// over the same shared numbers (<see cref="LaunchClampRule"/>): head H is the truss node's own origin; ground G is the first drawn
/// surface below H along radial down; the anchor is set upright with its box top just above G; the truss is turned about its own origin so
/// its local up is radial up, and stretched along its length so its mesh reaches G. The release clip is not played here: this head does not
/// spawn a ground fixture when the clamps are released (a staged clamp leaves the part list and its node is rebuilt away).
/// </summary>
/// <remarks>
/// A model node's imported basis is F·R·F⁻¹, so the Unity "local up" (+Y) of a node is <c>basis * F·(0,1,0)</c> = <c>basis * (0,0,-1)</c> in the
/// parent space, and a scale along the Unity local Y is a scale along the Godot local Z (the permutation M makes). Both facts are exact for
/// any node, see <see cref="GodotFrames.ModelNodeTransform"/>.
/// </remarks>
public sealed class LaunchClampNodes
{
    /// <summary>Plan 410 harness switch: <c>PERIAPSIS_CLAMP_STRETCH=1</c> draws the old single stretched lattice, for before and after pictures from one build.</summary>
    private static readonly bool LegacyStretch = System.Environment.GetEnvironmentVariable("PERIAPSIS_CLAMP_STRETCH") == "1";

    private readonly Node3D _anchor;
    private readonly Node3D _truss;
    private readonly string _label;
    private Vector3 _lastHead;
    private Vector3 _lastUp;
    private double? _anchorTop;
    // Plan 410: the lattice section is the truss node's own mesh children; a tower taller than one section stacks copies of them below.
    private readonly List<Node3D> _sections = new();
    private readonly List<Node3D> _copies = new();
    private int _sectionCount = 1;
    private double _meshLength = LaunchClampRule.TowerMeshLengthMetres;
    // Plan 1580: the distance from one stacked section to the next (the lattice node spacing); the mesh length for a texture tube.
    private double _pitch = LaunchClampRule.TowerMeshLengthMetres;

    /// <summary>Last head, ground and truss scale used by the unfold (for the harness readout). Godot world space.</summary>
    public Vector3 HeadWorld { get; private set; }
    public Vector3 GroundWorld { get; private set; }
    public double TrussScale { get; private set; }
    public bool HasUnfolded { get; private set; }

    /// <summary>Plan 1487: true while the last ground probe found nothing and the next try is not due (see <see cref="Unfold"/>).</summary>
    public bool WaitingForGround => _probeFailed && !HasUnfolded && Time.GetTicksMsec() - _probeFailedMsec < ProbeRetryMsec;

    private const ulong ProbeRetryMsec = 500;
    private bool _probeFailed;
    private ulong _probeFailedMsec;
    private Vector3 _probeFailedHead;
    private Vector3 _probeFailedUp;
    public Node3D Anchor => _anchor;
    public Node3D Truss => _truss;
    public string Label => _label;

    private LaunchClampNodes(Node3D anchor, Node3D truss, string label)
    {
        _anchor = anchor;
        _truss = truss;
        _label = label;
    }

    /// <summary>The clamp's anchor and truss under a freshly built part, or null when the part is not a clamp or a node is missing.</summary>
    public static LaunchClampNodes? Capture(Node3D holder, PartDefinition definition)
    {
        if (!LaunchClampData.TryParse(definition, out var entry) || entry.AnchorName is null || entry.TowerStretchName is null)
            return null;
        if (holder.FindChild(entry.AnchorName, true, false) is not Node3D anchor
            || holder.FindChild(entry.TowerStretchName, true, false) is not Node3D stretch)
            return null;
        // Plan 1568: a mod that names a girder (ReStock: obj_stretch is a measuring dummy, obj_girder the drawn girder) stretches the girder.
        var truss = entry.TowerGirderName is { } girderName && holder.FindChild(girderName, true, false) is Node3D girder ? girder : stretch;
        var clamp = new LaunchClampNodes(anchor, truss, definition.Name);
        if (truss != stretch)
            stretch.Visible = false;
        foreach (var child in truss.GetChildren())
        {
            if (child is Node3D section && (section is MeshInstance3D || Meshes(section).Any()))
                clamp._sections.Add(section);
        }
        clamp._meshLength = clamp.MeasureMeshLength();
        clamp._pitch = clamp.MeasureSectionPitch();
        return clamp;
    }

    /// <summary>
    /// Plan 1568: the girder mesh's reach down from the truss node's origin in the truss's own unscaled units (the model's -Y, the Godot local +Z), read from the
    /// meshes. The stock girder is 2.54 m (<see cref="LaunchClampRule.TowerMeshLengthMetres"/>); ReStock's is 3.1 m, and a rule that assumed 2.54 left its girder 0.4 to 2 m short.
    /// </summary>
    private double MeasureMeshLength()
    {
        var far = 0.0;
        foreach (var mesh in Meshes(_truss))
        {
            var box = mesh.Mesh.GetAabb();
            var m = InTrussSpace(mesh);
            for (var k = 0; k < 8; k++)
            {
                var corner = new Vector3(
                    (k & 1) != 0 ? box.End.X : box.Position.X,
                    (k & 2) != 0 ? box.End.Y : box.Position.Y,
                    (k & 4) != 0 ? box.End.Z : box.Position.Z);
                far = Math.Max(far, (m * corner).Z);
            }
        }
        return far > 0.5 ? far : LaunchClampRule.TowerMeshLengthMetres;
    }

    /// <summary>
    /// Plan 1702: a node's transform in the truss's own space, multiplied from the local transforms between the two. This is what
    /// <c>truss.GlobalTransform.AffineInverse() * node.GlobalTransform</c> gives inside the tree; outside it the global transform is an engine
    /// error (<c>!is_inside_tree()</c>), and the template probe (<c>VesselNodes.ProbeCaptures</c>) measures a holder that is not in the tree yet.
    /// </summary>
    private Transform3D InTrussSpace(Node3D node)
    {
        var t = Transform3D.Identity;
        for (Node? n = node; n is not null && n != _truss; n = n.GetParent())
        {
            if (n is Node3D local)
                t = local.Transform * t;
        }
        return t;
    }

    /// <summary>
    /// Plan 1580: the spacing of stacked sections, from the girder's own lattice (<see cref="LaunchClampRule.SectionPitch"/>): every vertex of the truss meshes as its distance below the
    /// truss origin and its distance from the tower's axis (the origin), in the truss's own unscaled units. The ReStock girder is three 1 m bays whose last bay is a bare stub, so the
    /// next section starts 2 m down, on the last bracket, and every bracket of the stack is 1 m from the next (stacked 3 m apart, the lattice broke at every join).
    /// </summary>
    private double MeasureSectionPitch()
    {
        var points = new List<(double Z, double Reach)>();
        foreach (var mesh in Meshes(_truss))
        {
            var m = InTrussSpace(mesh);
            for (var s = 0; s < mesh.Mesh.GetSurfaceCount(); s++)
            {
                if (mesh.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array() is not { Length: > 0 } vertices)
                    continue;
                foreach (var v in vertices)
                {
                    var p = m * v;
                    points.Add((p.Z, Math.Max(Math.Abs(p.X), Math.Abs(p.Y))));
                }
            }
        }
        return LaunchClampRule.SectionPitch(points, _meshLength);
    }

    /// <summary>The spacing of stacked sections (plan 1580).</summary>
    public double SectionPitch => _pitch;

    /// <summary>Reach of the truss mesh in its own unscaled units (plan 1568).</summary>
    public double MeshLength => _meshLength;

    /// <summary>
    /// Every frame while attached (the first frames can come before the vessel has its final pose). <paramref name="up"/> is radial up in
    /// the Godot world; <paramref name="groundProbe"/> returns the first surface hit from an origin along a direction (world space).
    /// </summary>
    public bool Unfold(Vector3 up, Func<Vector3, Vector3, Vector3?> groundProbe)
    {
        if (up.LengthSquared() < 1e-6)
            return false;
        up = up.Normalized();

        var head = _truss.GlobalPosition;
        // Plan 391: a clamp that is still where it was unfolded (the craft stands on the pad) has nothing to redo; the ground probe, the mesh walk and
        // the node writes cost about 2.5 ms per clamp per frame, and a launch tower craft has several.
        if (HasUnfolded && !NeedsUnfold(head, up))
            return false;
        // Plan 1487: a clamp with no ground under it (the probe found nothing) asked every frame, a ray cast and the pending-transform settling of its chain before it; where the ground can
        // still appear (its collision is built later) the probe is asked again every half second, or at once when the clamp moved.
        var nowMsec = Time.GetTicksMsec();
        if (_probeFailed && !HasUnfolded && nowMsec - _probeFailedMsec < ProbeRetryMsec && head.DistanceSquaredTo(_probeFailedHead) < 1e-4 && up.Dot(_probeFailedUp) > 1.0 - 2.5e-7)
            return false;
        var origin = head + up * LaunchClampRule.GroundProbeStartMetres;
        if (groundProbe(origin, -up) is not { } ground)
        {
            _probeFailed = true;
            _probeFailedMsec = nowMsec;
            _probeFailedHead = head;
            _probeFailedUp = up;
            return false;
        }
        _probeFailed = false;

        // Anchor: upright (its model up on radial up, yaw kept), box top at ground + protrusion.
        var anchorGlobal = _anchor.GlobalTransform;
        anchorGlobal.Basis = FromTo(ModelUp(_anchor), up) * anchorGlobal.Basis;
        _anchor.GlobalTransform = anchorGlobal;
        // Plan 401: the box's own top is a property of the model (the anchor's mesh in its own frame), measured once; it cost most of the unfold.
        _anchorTop ??= AnchorTopModelY();
        var topLocal = _anchorTop.Value;
        var topWorld = _anchor.GlobalTransform * (GodotFrames.ModelBasis * new Vector3(0, topLocal, 0));
        var targetTop = ground + up * LaunchClampRule.AnchorProtrusionMetres;
        _anchor.GlobalPosition += targetTop - topWorld;

        // Truss: turned about its own origin, model Y on radial up, stretched so the mesh hangs from the head down to ground.
        var length = head.DistanceTo(ground);
        // Plan 410: whole copies of the lattice section, each scaled a little so the stack ends on the ground.
        var count = LegacyStretch ? 1 : LaunchClampRule.TowerStackCount(length, _pitch, _meshLength);
        var scale = LegacyStretch ? LaunchClampRule.TowerScale(length, meshLengthMetres: _meshLength) : LaunchClampRule.TowerStackScale(length, count, _pitch, _meshLength);
        var trussGlobal = _truss.GlobalTransform;
        trussGlobal.Basis = FromTo(ModelUp(_truss), up) * trussGlobal.Basis;
        _truss.GlobalTransform = trussGlobal;
        // Unity sets localScale.y to the scale; that is the Godot local Z column.
        var local = _truss.Transform;
        var basis = local.Basis;
        basis.Z = basis.Z.Normalized() * scale;
        _truss.Transform = new Transform3D(basis, local.Origin);
        SetSectionCount(count);

        _lastHead = head;
        _lastUp = up;
        HeadWorld = head;
        GroundWorld = ground;
        TrussScale = scale;
        HasUnfolded = true;
        return true;
    }

    /// <summary>The number of lattice sections drawn in the tower (plan 410).</summary>
    public int SectionCount => _sectionCount;

    /// <summary>Makes the stack <paramref name="count"/> sections tall: the model's own section plus copies of it, one section length below each other along the tower's local down.</summary>
    private void SetSectionCount(int count)
    {
        if (_sections.Count == 0)
            return;
        if (count != _sectionCount || _copies.Count != (count - 1) * _sections.Count)
        {
            foreach (var copy in _copies)
                copy.QueueFree();
            _copies.Clear();
            for (var k = 1; k < count; k++)
            {
                foreach (var section in _sections)
                {
                    if (section.Duplicate() is not Node3D copy)
                        continue;
                    // The truss hangs along its Unity local -Y, which is the Godot local +Z (ModelBasis maps Y to -Z).
                    var t = section.Transform;
                    t.Origin += GodotFrames.ModelBasis * new Vector3(0, (float)(-_pitch * k), 0);
                    copy.Transform = t;
                    _truss.AddChild(copy);
                    _copies.Add(copy);
                }
            }
            _sectionCount = count;
        }
    }

    /// <summary>Plan 401: true when the clamp has moved or turned since its last unfold by more than the unfold's tolerance (the ground probe of the redo costs about 3 ms a clamp).</summary>
    public bool NeedsUnfold(Vector3 up) => up.LengthSquared() >= 1e-6 && (!HasUnfolded || NeedsUnfold(_truss.GlobalPosition, up.Normalized()));

    private bool NeedsUnfold(Vector3 head, Vector3 up) => head.DistanceSquaredTo(_lastHead) >= 1e-4 || up.Dot(_lastUp) <= 1.0 - 2.5e-7;

    /// <summary>The node's Unity local up (+Y) as a unit world direction: its basis applied to F·(0,1,0).</summary>
    private static Vector3 ModelUp(Node3D node) =>
        (node.GlobalBasis * GodotFrames.ModelBasis * Vector3.Up).Normalized();

    /// <summary>The model-space Y of the anchor's own mesh top (meshes not under the truss), in the anchor's local units. Our measure of the box.</summary>
    private double AnchorTopModelY()
    {
        var top = double.NegativeInfinity;
        var toAnchor = _anchor.GlobalTransform.AffineInverse();
        foreach (var mesh in Meshes(_anchor))
        {
            if (IsUnder(mesh, _truss))
                continue;
            var box = mesh.Mesh.GetAabb();
            var m = toAnchor * mesh.GlobalTransform;
            for (var k = 0; k < 8; k++)
            {
                var corner = new Vector3(
                    (k & 1) != 0 ? box.End.X : box.Position.X,
                    (k & 2) != 0 ? box.End.Y : box.Position.Y,
                    (k & 4) != 0 ? box.End.Z : box.Position.Z);
                // Mesh space is F·v, so the model's Y is minus the Godot local Z.
                var y = -(m * corner).Z;
                if (y > top)
                    top = y;
            }
        }
        return double.IsNegativeInfinity(top) ? 0.0 : top;
    }

    private static IEnumerable<MeshInstance3D> Meshes(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Mesh is not null)
                yield return mi;
            foreach (var deeper in Meshes(child))
                yield return deeper;
        }
    }

    private static bool IsUnder(Node node, Node ancestor)
    {
        for (var p = node; p is not null; p = p.GetParent())
        {
            if (p == ancestor)
                return true;
        }
        return false;
    }

    /// <summary>The smallest rotation taking direction <paramref name="from"/> to <paramref name="to"/> (both unit).</summary>
    public static Basis FromTo(Vector3 from, Vector3 to)
    {
        var axis = from.Cross(to);
        var sin = axis.Length();
        var cos = from.Dot(to);
        if (sin < 1e-12)
        {
            if (cos > 0)
                return Basis.Identity;
            var perpendicular = Math.Abs(from.X) < 0.9 ? Vector3.Right : Vector3.Up;
            return new Basis(from.Cross(perpendicular).Normalized(), Math.PI);
        }
        return new Basis(axis / sin, Math.Atan2(sin, cos));
    }
}
