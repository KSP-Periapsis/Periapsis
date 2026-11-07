// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// Plays the legacy <c>Animation</c> component of one scene object (plan 398, docs/17 section 8.5): the flag poles' cloth and rope (twenty bone curves a clip), and the island airfield's beacon
/// (the alpha of its flare). The object is the animation's root; the clip's curve paths are names from it. The pose comes from the shared <see cref="FigureAnimator"/> (the same player the
/// crew figure uses, bound to the object's subtree), written to the built nodes as the Unity-authored local transform <see cref="GodotFrames.ModelNodeTransform"/> converts, and the
/// skinned meshes under the same facility are re-skinned from the new bone transforms in the same frame.
/// </summary>
/// <remarks>
/// <para>The clip plays on its own from the moment the object is built and loops when the clip's or the component's wrap mode says so (<see cref="FacilityNodeAnimation.Loops"/>), as the
/// original's component does with <c>m_PlayAutomatically</c>. Only the nodes a curve drives are written. A curve whose path matches no built node (an inactive or left-out object) is ignored.</para>
/// <para>A float curve named <c>_Color.a</c> sets the alpha of the colour of the object's own mesh materials. The materials of that mesh are copied first, so the colour is this object's and
/// not that of every object that shares the material. Other float curves are not played (none occurs in the install's facilities: docs/17 section 8.5).</para>
/// </remarks>
public sealed partial class FacilityAnimator : Node
{
    /// <summary>The attribute of the one float curve the install's facilities carry.</summary>
    public const string ColourAlphaAttribute = "_Color.a";

    private readonly FigureAnimator _animator;
    private readonly FigurePose _pose;
    private readonly Node3D?[] _nodes;
    private readonly int[] _driven;
    private readonly FigureClip _clip;
    private readonly List<(FigureFloatCurve Curve, List<StandardMaterial3D> Materials)> _floats = new();
    private readonly Func<SkinNodes?> _skin;

    /// <summary>The owner's name in the install's data (the harness lists it).</summary>
    public string OwnerName { get; }

    /// <summary>The clip playing.</summary>
    public FigureClip Clip => _clip;

    /// <summary>The name of the clip playing.</summary>
    public string ClipName => _clip.Name;

    /// <summary>Seconds into the clip.</summary>
    public float ClipTime => _animator.CurrentTime;

    /// <summary>The clip's length, seconds.</summary>
    public float ClipLength => _clip.Length;

    /// <summary>True when the clip repeats (it is not held at its last pose).</summary>
    public bool Looping { get; }

    /// <summary>How many built nodes the clip's transform curves drive.</summary>
    public int DrivenNodes => _driven.Length;

    /// <summary>The built nodes the clip's transform curves drive (the harness reads their places).</summary>
    public IEnumerable<Node3D> DrivenNodeList()
    {
        foreach (var i in _driven)
            yield return _nodes[i]!;
    }

    /// <summary>How many of the clip's transform curves name a node that was not built and so are ignored.</summary>
    public int UnboundCurves { get; }

    /// <summary>How many material copies the alpha curves drive.</summary>
    public int AlphaMaterials { get; private set; }

    /// <summary>The value the clip's alpha curve wrote last, or null when it has none.</summary>
    public float? Alpha { get; private set; }

    /// <summary>Playback speed, 1 normally; 0 holds the pose (a harness can step by <see cref="Advance"/> instead).</summary>
    public float Speed { get; set; } = 1f;

    /// <summary>The owner's built node.</summary>
    public Node3D OwnerNode { get; }

    private FacilityAnimator(ObjectNode owner, FacilityNodeAnimation animation, Node3D ownerNode, IReadOnlyDictionary<ObjectNode, Node3D> holders, Func<SkinNodes?> skin)
    {
        Name = "Animator_" + owner.Name;
        OwnerName = owner.Name;
        OwnerNode = ownerNode;
        _skin = skin;
        _clip = animation.DefaultClip!;
        Looping = animation.Loops;
        var clips = new Dictionary<string, FigureClip>(StringComparer.Ordinal) { [_clip.Name] = _clip };
        var model = new CrewFigureModel { Name = owner.Name, Model = new FacilityModelResult { RootNode = owner }, Clips = clips, ClipOrder = new[] { _clip.Name } };
        _animator = new FigureAnimator(model);
        _pose = new FigurePose(_animator.NodeCount);

        // The built node of every object of the owner's subtree, in the order the player numbers them (depth first, the owner is 0).
        var nodes = new List<Node3D?>();
        void Collect(ObjectNode node)
        {
            nodes.Add(holders.TryGetValue(node, out var holder) ? holder : null);
            foreach (var child in node.Children)
                Collect(child);
        }
        Collect(owner);
        _nodes = nodes.ToArray();

        var driven = new SortedSet<int>();
        var unbound = 0;
        foreach (var curve in _clip.Curves)
        {
            var index = _animator.NodeIndex(curve.Path);
            if (index > 0 && _nodes[index] is not null)
                driven.Add(index);
            else
                unbound++;
        }
        _driven = new int[driven.Count];
        driven.CopyTo(_driven);        UnboundCurves = unbound;

        foreach (var floatCurve in _clip.FloatCurves)
        {
            if (floatCurve.Attribute != ColourAlphaAttribute)
                continue;
            var index = _animator.NodeIndex(floatCurve.Path);
            if (index < 0 || _nodes[index] is not { } target)
                continue;
            var copies = new List<StandardMaterial3D>();
            foreach (var child in target.GetChildren())
            {
                if (child is not MeshInstance3D { Mesh: ArrayMesh mesh })
                    continue;
                for (var s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    if (mesh.SurfaceGetMaterial(s) is not StandardMaterial3D source)
                        continue;
                    var copy = (StandardMaterial3D)source.Duplicate();
                    mesh.SurfaceSetMaterial(s, copy);
                    copies.Add(copy);
                }
            }
            if (copies.Count > 0)
                _floats.Add((floatCurve, copies));
            AlphaMaterials += copies.Count;
        }

        _animator.Play(_clip.Name, Looping, 1f, 0f);
        Apply();
    }

    /// <summary>
    /// The animator for <paramref name="owner"/>'s component, or null when it has nothing to play on its own (no default clip, not started automatically, or the owner was not built).
    /// </summary>
    /// <param name="owner">The object that carries the component.</param>
    /// <param name="holders">The built node of every object that was built.</param>
    /// <param name="skin">The facility's skinned meshes, re-skinned after each pose (null when it has none).</param>
    public static FacilityAnimator? Create(ObjectNode owner, IReadOnlyDictionary<ObjectNode, Node3D> holders, Func<SkinNodes?> skin)
    {
        if (owner.Animation is not { PlayAutomatically: true, DefaultClip: not null } animation || !holders.TryGetValue(owner, out var ownerNode))
            return null;
        return new FacilityAnimator(owner, animation, ownerNode, holders, skin);
    }

    /// <summary>Every animator under <paramref name="root"/> (a facility's holder, or a whole site).</summary>
    public static List<FacilityAnimator> Under(Node root)
    {
        var found = new List<FacilityAnimator>();
        void Walk(Node node)
        {
            if (node is FacilityAnimator animator)
                found.Add(animator);
            foreach (var child in node.GetChildren())
                Walk(child);
        }
        Walk(root);
        return found;
    }

    /// <summary>Within this distance of the camera the pose is written every frame, metres (a close look at the cloth is smooth).</summary>
    public const double NearMetres = 60.0;

    /// <summary>Within this distance the pose is written at <see cref="MidHertz"/>, metres; beyond it at <see cref="FarHertz"/>.</summary>
    public const double MidMetres = 1500.0;

    /// <summary>Beyond this distance the pose is not written at all (the clock still runs), metres.</summary>
    public const double FarMetres = 4000.0;

    public const double MidHertz = 30.0, FarHertz = 12.0;

    private double _owed;

    /// <summary>
    /// Plan 398, the presentation performance rule (AGENTS.md): re-skinning the cloth rebuilds its mesh, which costs about half a millisecond for a flag and rope, so the pose is written
    /// every frame only close to the camera, at 30 Hz out to <see cref="MidMetres"/> (the clip was authored at 24 frames a second), at 12 Hz out to <see cref="FarMetres"/>, and not at all beyond
    /// it. An animator that drives no bone (the beacon's alpha) runs every frame. The clip's clock runs the whole time (the time owed is played when the next pose is written), so a flag seen again is where it would have been.
    /// </summary>
    public override void _Process(double delta)
    {
        // Plan 1561: a clip that plays once and has reached its last key holds that pose: nothing moves, so nothing is re-skinned (a planted flag stands for ever).
        if (Speed <= 0f || Settled)
            return;
        _owed += delta * Speed;
        if (_driven.Length == 0)
        {
            // Only a material colour moves (the beacon): free, and seen from far away, so it runs every frame.
            Advance((float)_owed);
            _owed = 0.0;
            return;
        }
        var camera = GetViewport()?.GetCamera3D();
        var distance = camera is null ? 0.0 : camera.GlobalPosition.DistanceTo(OwnerNode.GlobalPosition);
        if (distance > FarMetres)
            return;
        var interval = distance <= NearMetres ? 0.0 : 1.0 / (distance <= MidMetres ? MidHertz : FarHertz);
        if (_owed < interval)
            return;
        Advance((float)_owed);
        _owed = 0.0;
    }

    /// <summary>Moves the clip on by <paramref name="seconds"/> and writes the pose.</summary>
    public void Advance(float seconds)
    {
        _animator.Advance(seconds);
        Apply();
    }

    /// <summary>Puts the clock at <paramref name="seconds"/> into the clip (the harness steps to known times).</summary>
    public void Seek(float seconds)
    {
        _animator.Play(_clip.Name, Looping, 1f, 0f, restart: true, time: seconds);
        Apply();
    }

    /// <summary>What the last pose cost in the skin (re-deriving the cloth and rope from the bones), microseconds (the harness reads it).</summary>
    public ulong LastSkinMicroseconds { get; private set; }

    /// <summary>True when the clip plays once and has reached its last key (the pose is held and no longer written; <see cref="Seek"/> to an earlier time plays it again).</summary>
    public bool Settled { get; private set; }

    private void Apply()
    {
        Settled = !Looping && _animator.Finished;
        _animator.Evaluate(_pose);
        foreach (var i in _driven)
        {
            _nodes[i]!.Transform = GodotFrames.ModelNodeTransform(
                new Vector3(_pose.Position[i * 3], _pose.Position[i * 3 + 1], _pose.Position[i * 3 + 2]),
                new Quaternion(_pose.Rotation[i * 4], _pose.Rotation[i * 4 + 1], _pose.Rotation[i * 4 + 2], _pose.Rotation[i * 4 + 3]),
                new Vector3(_pose.Scale[i * 3], _pose.Scale[i * 3 + 1], _pose.Scale[i * 3 + 2]));
        }
        var posed = Time.GetTicksUsec();
        if (_driven.Length > 0)
            _skin()?.Refresh();
        LastSkinMicroseconds = Time.GetTicksUsec() - posed;
        if (_floats.Count > 0)
        {
            Span<float> value = stackalloc float[1];
            foreach (var (curve, materials) in _floats)
            {
                curve.Curve.Evaluate(_animator.CurrentTime, value);
                Alpha = value[0];
                foreach (var material in materials)
                {
                    var colour = material.AlbedoColor;
                    colour.A = Math.Clamp(value[0], 0f, 1f);
                    material.AlbedoColor = colour;
                }
            }
        }
    }
}
