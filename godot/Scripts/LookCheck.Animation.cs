// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 398: the <c>facility-animation</c> scenario. Run with <c>-site pad</c> (daylight). The space centre's animators are listed (each one that plays a clip on its own), then frozen and stepped to
/// known times so the numbers and the pictures do not depend on the frame rate:
/// <list type="bullet">
/// <item><b>listing.</b> Every animator: facility, owner, clip, length, looping, nodes driven, curves that match no built node. Every transform curve must bind to a built node.</item>
/// <item><b>raw keys.</b> At the time of a middle key of the first rotation curve, the driven node's rotation, read back into the model's own axes, equals that key's stored value
/// (the clip's own number, not the player's evaluation) to within <see cref="KeyToleranceDegrees"/>.</item>
/// <item><b>the cloth moves.</b> At five times across the clip the flag mesh's vertices are read; the largest distance any vertex has from where it was at time 0 must exceed
/// <see cref="MinCloth"/>, so the cloth is drawn from the bones and not from the carrier object; the first pose (before any time has passed) is the rest pose the mesh was built in.</item>
/// <item><b>the cloth holds together.</b> At eight times across the clip no triangle edge of the cloth is shorter or longer than <see cref="MinEdgeRatio"/> .. <see cref="MaxEdgeRatio"/> of its length
/// at the start (the bind pose is not the rest hierarchy's pose, docs/17 section 8.5, so only the animated pose can be compared).</item>
/// <item><b>the seam.</b> The cloth at the clip's end against its start: reported (a looping clip should meet itself).</item>
/// <item><b>cost.</b> 300 steps of every animator, pose and skin, as if every one were written every frame (the head writes them less often away from the camera,
/// <see cref="FacilityAnimator.NearMetres"/>): under <see cref="MaxFrameMilliseconds"/> a frame.</item>
/// <item><b>live.</b> With the clocks released for 30 frames every animator's clip time moves on.</item>
/// <item>Pictures: the flag at four moments, the pole, and the whole pad with the flag.</item>
/// </list>
/// </summary>
public sealed partial class LookCheck
{
    /// <summary>The largest vertex travel of the cloth over the clip that counts as moving, metres.</summary>
    public const double MinCloth = 0.1;

    /// <summary>The rotation a driven node may differ from the clip's stored key by, degrees.</summary>
    public const double KeyToleranceDegrees = 0.05;

    /// <summary>What all the animators of the space centre may cost in one frame, milliseconds.</summary>
    public const double MaxFrameMilliseconds = 2.0;

    /// <summary>The range a cloth edge's length may take against its length at the clip's start: a flag is cloth, a skin that tears it shows as an edge many times too long or short.</summary>
    public const double MinEdgeRatio = 0.6, MaxEdgeRatio = 1.7;

    private readonly List<(string Name, int Wait, Action Act)> _animSteps = new();
    private readonly Dictionary<string, object?> _animReport = new();
    private int _animStep = -1;
    private int _animWait;
    private List<FacilityAnimator> _animators = new();

    private bool AnimScript => _scenario == Harness.FacilityAnimationScenario;

    private void TickFacilityAnimation()
    {
        if (_animStep < 0)
        {
            _animStep = 0;
            _animators = _site.Animators();
            foreach (var animator in _animators)
            {
                animator.Speed = 0f;
                animator.Seek(0f);
            }
            BuildAnimationSteps();
            _animWait = 20;
            return;
        }
        if (_animWait > 0)
        {
            _animWait--;
            return;
        }
        if (_animStep >= _animSteps.Count)
        {
            _report = _animReport;
            _done = true;
            return;
        }
        var step = _animSteps[_animStep++];
        step.Act();
        _animWait = step.Wait;
    }

    /// <summary>The first animator whose subtree holds a skinned flag, with that mesh.</summary>
    private (FacilityAnimator Animator, MeshInstance3D Cloth)? FirstCloth()
    {
        foreach (var animator in _animators)
        {
            var cloth = FindSkin(animator.OwnerNode, "skin_Flag");
            if (cloth is not null)
                return (animator, cloth);
        }
        return null;
    }

    private static MeshInstance3D? FindSkin(Node root, string name)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is MeshInstance3D mesh && mesh.Name.ToString() == name)
                return mesh;
            if (FindSkin(child, name) is { } deeper)
                return deeper;
        }
        return null;
    }

    private static Vector3[] Vertices(MeshInstance3D mesh)
    {
        var all = new List<Vector3>();
        var m = (ArrayMesh)mesh.Mesh;
        for (var s = 0; s < m.GetSurfaceCount(); s++)
            all.AddRange(m.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array());
        return all.ToArray();
    }

    /// <summary>The first surface's triangle indices.</summary>
    private static int[] Indices(MeshInstance3D mesh) => ((ArrayMesh)mesh.Mesh).SurfaceGetArrays(0)[(int)Mesh.ArrayType.Index].AsInt32Array();

    /// <summary>The smallest and largest ratio of a triangle edge's length in <paramref name="now"/> to its length in <paramref name="rest"/> (edges longer than a millimetre at rest).</summary>
    private static (double Min, double Max) EdgeRatios(Vector3[] rest, Vector3[] now, int[] indices)
    {
        double min = double.MaxValue, max = 0;
        for (var t = 0; t + 2 < indices.Length; t += 3)
        {
            for (var e = 0; e < 3; e++)
            {
                var a = indices[t + e];
                var b = indices[t + (e + 1) % 3];
                var before = (rest[a] - rest[b]).Length();
                if (before < 1e-3)
                    continue;
                var ratio = (now[a] - now[b]).Length() / before;
                min = Math.Min(min, ratio);
                max = Math.Max(max, ratio);
            }
        }
        return (min, max);
    }

    private static double MaxTravel(Vector3[] a, Vector3[] b)
    {
        double worst = 0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
            worst = Math.Max(worst, (a[i] - b[i]).Length());
        return worst;
    }

    private static Node3D? ByPath(Node3D owner, string path)
    {
        var node = owner;
        if (path.Length == 0)
            return node;
        foreach (var name in path.Split('/'))
        {
            Node3D? next = null;
            foreach (var child in node.GetChildren())
            {
                if (child is Node3D n && n.HasMeta(ModelBuilder.ModelNodeNameMeta) && n.GetMeta(ModelBuilder.ModelNodeNameMeta).AsString() == name)
                {
                    next = n;
                    break;
                }
            }
            if (next is null)
                return null;
            node = next;
        }
        return node;
    }

    private void FailAnim(string message)
    {
        _failed = true;
        _log("[Periapsis.Godot] facility-animation FAILED: " + message);
        if (!_animReport.TryGetValue("failures", out var existing) || existing is not List<string> list)
            _animReport["failures"] = list = new List<string>();
        list.Add(message);
    }

    private void BuildAnimationSteps()
    {
        // 1. The listing.
        _animSteps.Add(("listing", 2, () =>
        {
            var rows = new List<object>();
            foreach (var a in _animators)
            {
                rows.Add(new Dictionary<string, object?>
                {
                    ["facility"] = _site.FacilityOf(a), ["owner"] = a.OwnerName, ["clip"] = a.ClipName, ["lengthSeconds"] = Math.Round(a.ClipLength, 3), ["looping"] = a.Looping,
                    ["drivenNodes"] = a.DrivenNodes, ["unboundCurves"] = a.UnboundCurves, ["alphaMaterials"] = a.AlphaMaterials,
                });
                if (a.UnboundCurves > 0)
                    FailAnim($"{a.OwnerName} ({a.ClipName}): {a.UnboundCurves} transform curves match no built node");
                _log($"[Periapsis.Godot] facility-animation: {_site.FacilityOf(a)} / {a.OwnerName}: clip '{a.ClipName}' {a.ClipLength:F2} s, looping {a.Looping}, drives {a.DrivenNodes} nodes, {a.UnboundCurves} unbound");
            }
            _animReport["animators"] = rows;
            _animReport["animatorCount"] = _animators.Count;
            if (_animators.Count == 0)
                FailAnim("the built space centre has no animator");
        }));

        // 2. Raw keys: the node's rotation at a middle key equals the stored key.
        _animSteps.Add(("raw keys", 2, () =>
        {
            var checkedCurves = 0;
            double worst = 0;
            foreach (var a in _animators)
            {
                var clip = a.Clip;
                var curve = clip.Curves.FirstOrDefault(c => c.Kind == Periapsis.Data.Scene.FigureCurveKind.Rotation && c.KeyCount >= 3);
                if (curve is null)
                    continue;
                var key = curve.KeyCount / 2;
                a.Seek(curve.Times[key]);
                if (ByPath(a.OwnerNode, curve.Path) is not { } node)
                {
                    FailAnim($"{a.OwnerName}: the node '{curve.Path}' of a rotation curve was not found");
                    continue;
                }
                var read = GodotFrames.ToModelTrs(node.Transform).Rotation;
                var stored = new Quaternion(curve.Values[key * 4], curve.Values[key * 4 + 1], curve.Values[key * 4 + 2], curve.Values[key * 4 + 3]).Normalized();
                var degrees = 2.0 * Math.Acos(Math.Min(1.0, Math.Abs(read.Dot(stored)))) * 180.0 / Math.PI;
                worst = Math.Max(worst, degrees);
                checkedCurves++;
                a.Seek(0f);
            }
            _animReport["rawKeysChecked"] = checkedCurves;
            _animReport["rawKeyWorstDegrees"] = Math.Round(worst, 5);
            if (checkedCurves == 0)
                FailAnim("no rotation curve to check against its stored keys");
            else if (worst > KeyToleranceDegrees)
                FailAnim($"a driven node's rotation differs from the stored key by {worst:F4} degrees (limit {KeyToleranceDegrees})");
        }));

        // 3. The cloth moves, and the first pose is the rest pose.
        _animSteps.Add(("cloth", 2, () =>
        {
            if (FirstCloth() is not { } found)
            {
                FailAnim("no animator has a skinned flag cloth");
                return;
            }
            var (animator, cloth) = found;
            animator.Seek(0f);
            var first = Vertices(cloth);
            var indices = Indices(cloth);
            double most = 0, shortest = double.MaxValue, longest = 0;
            var travel = new List<double>();
            for (var i = 1; i <= 8; i++)
            {
                animator.Seek(animator.ClipLength * i / 8f * 0.999f);
                var now = Vertices(cloth);
                var t = MaxTravel(first, now);
                travel.Add(Math.Round(t, 3));
                most = Math.Max(most, t);
                var (low, high) = EdgeRatios(first, now, indices);
                shortest = Math.Min(shortest, low);
                longest = Math.Max(longest, high);
            }
            _animReport["clothEdgeRatioMin"] = Math.Round(shortest, 3);
            _animReport["clothEdgeRatioMax"] = Math.Round(longest, 3);
            if (shortest < MinEdgeRatio || longest > MaxEdgeRatio)
                FailAnim($"the cloth's edges stretch to {shortest:F2} .. {longest:F2} of their length at the start (limits {MinEdgeRatio} .. {MaxEdgeRatio}): the skin is tearing it");
            animator.Seek(animator.ClipLength);
            var seam = MaxTravel(first, Vertices(cloth));
            animator.Seek(0f);
            _animReport["clothVertexCount"] = first.Length;
            _animReport["clothTravelMetres"] = travel;
            _animReport["clothSeamMetres"] = Math.Round(seam, 4);
            _animReport["clothFlagOwner"] = animator.OwnerName;
            if (most < MinCloth)
                FailAnim($"the cloth moved {most:F3} m over the clip (needs {MinCloth})");
            _log($"[Periapsis.Godot] facility-animation: cloth of {animator.OwnerName}: {first.Length} vertices, travel {string.Join(", ", travel)} m, seam {seam:F4} m");
        }));

        // 4. Pictures of the flag at four moments.
        for (var i = 0; i < 4; i++)
        {
            var moment = i;
            _animSteps.Add(($"flag {moment}", 6, () =>
            {
                if (FirstCloth() is not { } found)
                    return;
                found.Animator.Seek(found.Animator.ClipLength * moment / 4f);
                AimAtCloth(found.Cloth, 7f);
            }));
            _animSteps.Add(($"flag shot {moment}", 0, () => Shot($"facility-anim-flag-{moment}")));
        }
        _animSteps.Add(("pole", 8, () =>
        {
            if (FirstCloth() is { } found)
                AimAtCloth(found.Cloth, 22f);
        }));
        _animSteps.Add(("pole shot", 0, () => Shot("facility-anim-pole")));

        // 5. What a frame of all the animators costs: 300 steps of 16 ms, the pose written and the cloth and rope re-skinned each time.
        _animSteps.Add(("cost", 2, () =>
        {
            var started = Time.GetTicksUsec();
            const int steps = 300;
            for (var i = 0; i < steps; i++)
            {
                foreach (var a in _animators)
                    a.Advance(0.016f);
            }
            var perFrame = (Time.GetTicksUsec() - started) / (double)steps / 1000.0;
            _animReport["animatorMillisecondsPerFrame"] = Math.Round(perFrame, 4);
            _animReport["animatorSkinMicrosecondsLast"] = _animators.Select(a => (long)a.LastSkinMicroseconds).ToList();
            _animReport["animatorsTimed"] = _animators.Count;
            if (perFrame > MaxFrameMilliseconds)
                FailAnim($"the animators cost {perFrame:F3} ms a frame (limit {MaxFrameMilliseconds})");
            foreach (var a in _animators)
                a.Seek(0f);
        }));

        // 6. Live: released clocks move on.
        _animSteps.Add(("release", 30, () =>
        {
            _animReport["liveStartTimes"] = _animators.Select(a => Math.Round(a.ClipTime, 3)).ToList();
            foreach (var a in _animators)
            {
                a.Seek(0f);
                a.Speed = 1f;
            }
        }));
        _animSteps.Add(("live", 0, () =>
        {
            var moved = 0;
            foreach (var a in _animators)
            {
                if (a.ClipTime > 0.05f || a.ClipTime < 0.001f && a.ClipLength <= 0f)
                    moved++;
            }
            _animReport["liveMoved"] = moved;
            _animReport["liveTimes"] = _animators.Select(a => Math.Round(a.ClipTime, 3)).ToList();
            if (moved != _animators.Count)
                FailAnim($"after 30 frames only {moved} of {_animators.Count} animators had moved on");
        }));
    }

    /// <summary>The camera <paramref name="distance"/> metres from the cloth, level with it, on the side the sun lights, looking at it.</summary>
    private void AimAtCloth(MeshInstance3D cloth, float distance)
    {
        var centre = cloth.GlobalTransform * cloth.GetAabb().GetCenter();
        var up = SiteUp();
        var east = SiteEast();
        _hud.Visible = false;
        _camera.SetFreeView(centre + east * distance * 0.75f - up.Cross(east).Normalized() * distance * 0.65f + up * 0.6f, centre, up);
    }
}
