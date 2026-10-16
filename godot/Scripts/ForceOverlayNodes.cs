// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The force-vector overlay (plan 286, the Godot counterpart of the Unity head's plan 025 overlay), toggled by F10. One arrow per source of the controlled vessel's force snapshot, from
/// the shared <see cref="ForceArrowRules"/>: thrust, drag, lift and gravity as forces (a shaft from the point the force acts at, along the force, and a head), the reaction wheels,
/// the gimbals and the RCS as torque axes through the centre of mass. The lengths are log-scaled (a note says so). The arrows are drawn through the geometry (no depth test), because
/// most of them start inside the craft.
/// </summary>
/// <remarks>
/// <para><b>Frames.</b> The arrows are children of the vessel root, whose local frame is the body frame as <see cref="GodotFrames.Position(Periapsis.Sim.Math.Vec3)"/> maps it. A force is in the
/// snapshot's world frame (the sim's inertial axes, camera-local): its direction goes to the Godot world by the sim-to-Godot map and from there into the root's local frame by the inverse of the
/// root's basis. A torque is body-frame already, so it is only mapped by the same sim-to-Godot rule. No axis is mirrored (plan 281). A torque is a line, not a vector: the sense of the turn is not drawn.</para>
/// </remarks>
public sealed class ForceOverlayNodes
{
    private const float ShaftRadius = 0.07f;
    private const float HeadLength = 0.7f;
    private const float HeadRadius = 0.22f;

    private sealed class Arrow
    {
        public Node3D Root = null!;
        public MeshInstance3D Shaft = null!;
        public MeshInstance3D? Head;
        public Label3D Label = null!;
        public bool IsTorque;
        public Vector3 StartLocal, EndLocal;
    }

    private readonly Node3D _vesselRoot;
    private readonly Node3D _group;
    private readonly Dictionary<string, Arrow> _arrows = new();

    public ForceOverlayNodes(Node3D vesselRoot)
    {
        _vesselRoot = vesselRoot;
        _group = new Node3D { Name = "ForceOverlay", Visible = false };
        // A sibling of the vessel root, posed with it each update: the vessel root's children are rebuilt (and freed) whenever the craft changes.
        (vesselRoot.GetParent() ?? vesselRoot).AddChild(_group);
    }

    /// <summary>True while the overlay is shown.</summary>
    public bool Visible
    {
        get => _group.Visible;
        set => _group.Visible = value;
    }

    /// <summary>The keys of the arrows drawn at the last update (those the rules gave).</summary>
    public IReadOnlyCollection<string> DrawnKeys => _drawn;

    private readonly List<string> _drawn = new();

    /// <summary>The line an arrow is drawn along at the last update, in the vessel root's local frame (start and end), or null.</summary>
    public (Vector3 Start, Vector3 End)? LineOf(string key) =>
        _drawn.Contains(key) && _arrows.TryGetValue(key, out var arrow) ? (arrow.StartLocal, arrow.EndLocal) : null;

    /// <summary>The same line in the Godot world.</summary>
    public (Vector3 Start, Vector3 End)? WorldLineOf(string key) =>
        LineOf(key) is { } line ? (_vesselRoot.ToGlobal(line.Start), _vesselRoot.ToGlobal(line.End)) : null;

    /// <summary>The label of an arrow as drawn, or null.</summary>
    public string? LabelOf(string key) => _drawn.Contains(key) && _arrows.TryGetValue(key, out var arrow) ? arrow.Label.Text : null;

    /// <summary>Draws the arrows of a vessel's force snapshot (the vessel root must be posed for this frame already).</summary>
    public void Update(RenderVesselSnapshot vessel)
    {
        _drawn.Clear();
        _group.Transform = _vesselRoot.Transform;
        foreach (var arrow in _arrows.Values)
            arrow.Root.Visible = false;
        if (!Visible || vessel.ForceSnapshot is not { } snapshot)
            return;

        var inverse = _vesselRoot.GlobalBasis.Inverse();
        foreach (var rule in ForceArrowRules.Build(snapshot))
        {
            if (!_arrows.TryGetValue(rule.Key, out var arrow))
            {
                arrow = Create(rule);
                _arrows[rule.Key] = arrow;
            }
            Vector3 start, end;
            if (rule.IsTorque)
            {
                // The body-frame axis, through the centre of mass, both ways.
                var axis = GodotFrames.Position(rule.Vector).Normalized();
                var half = (float)rule.LengthMetres * 0.5f;
                start = -axis * half;
                end = axis * half;
            }
            else
            {
                // The world-frame force: the sim-to-Godot rotation, then the root's local frame. It starts at the point the force acts at.
                var direction = inverse * GodotFrames.Direction(rule.Vector).Normalized();
                start = GodotFrames.Position(rule.PointBody);
                end = start + direction * (float)rule.LengthMetres;
            }
            Place(arrow, start, end, rule);
            _drawn.Add(rule.Key);
        }
    }

    private Arrow Create(ForceArrow rule)
    {
        var color = new Color((float)rule.Colour.R, (float)rule.Colour.G, (float)rule.Colour.B);
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = color,
            NoDepthTest = true,
            RenderPriority = 20,
        };
        var root = new Node3D { Name = (rule.IsTorque ? "Torque_" : "Force_") + rule.Key };
        var shaft = new MeshInstance3D { Name = "Shaft", Mesh = new CylinderMesh { TopRadius = ShaftRadius, BottomRadius = ShaftRadius, Height = 1f, RadialSegments = 8 }, MaterialOverride = material };
        root.AddChild(shaft);
        MeshInstance3D? head = null;
        if (!rule.IsTorque)
        {
            head = new MeshInstance3D { Name = "Head", Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = HeadRadius, Height = HeadLength, RadialSegments = 10 }, MaterialOverride = material };
            root.AddChild(head);
        }
        var label = new Label3D
        {
            Name = "Label",
            Text = rule.Label,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            // The same size on screen at any camera distance (a 30 m view and a 3 m one both read it).
            FixedSize = true,
            PixelSize = 0.0007f,
            FontSize = 28,
            Modulate = color,
            OutlineSize = 6,
            RenderPriority = 21,
        };
        root.AddChild(label);
        _group.AddChild(root);
        return new Arrow { Root = root, Shaft = shaft, Head = head, Label = label, IsTorque = rule.IsTorque };
    }

    private static void Place(Arrow arrow, Vector3 start, Vector3 end, ForceArrow rule)
    {
        arrow.StartLocal = start;
        arrow.EndLocal = end;
        arrow.Root.Visible = true;
        var along = end - start;
        var length = along.Length();
        if (length < 1e-6f)
        {
            arrow.Root.Visible = false;
            return;
        }
        var dir = along / length;
        var basis = new Basis(AlignUp(dir));
        // The shaft stops where the head begins (a force) so the two do not overlap.
        var shaftLength = arrow.Head is null ? length : Mathf.Max(length - HeadLength, 0.05f);
        arrow.Shaft.Transform = new Transform3D(basis * Basis.FromScale(new Vector3(1f, shaftLength, 1f)), start + dir * (shaftLength * 0.5f));
        if (arrow.Head is { } head)
            head.Transform = new Transform3D(basis, end - dir * (HeadLength * 0.5f));
        arrow.Label.Text = rule.Label;
        arrow.Label.Position = end + new Vector3(0.4f, 0.4f, 0f);
    }

    /// <summary>The rotation that turns +Y onto <paramref name="direction"/> (a unit vector) by the shortest way.</summary>
    private static Quaternion AlignUp(Vector3 direction)
    {
        var dot = Vector3.Up.Dot(direction);
        if (dot > 0.999999f)
            return Quaternion.Identity;
        if (dot < -0.999999f)
            return new Quaternion(Vector3.Right, Mathf.Pi);
        var axis = Vector3.Up.Cross(direction).Normalized();
        return new Quaternion(axis, Mathf.Acos(Mathf.Clamp(dot, -1f, 1f)));
    }
}
