// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using UnityEngine;
using ModelClip = Periapsis.Data.Model.AnimationClip;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 078 Block C: a launch clamp's tower and release animation, on its rendered clone.
    /// <para>
    /// Roles ([P], derived from the module's key names, the owner's visual reference and the corrected object
    /// tree, plan 079; the geometry below is in the part frame): <c>trf_anchor_name</c> (obj_ground) is the grey
    /// ground anchor box, spanning y -3.75 to -1.59; <c>trf_towerStretch_name</c> (obj_girder) is the lattice
    /// truss, whose mesh hangs 2.54 m from its origin at y 0.66 along its local -Y; the cap
    /// (obj_girdercap_mesh) spans y 0.66 to 1.25 under the head; the head <c>base</c> is at (0, 1.348, -1.116);
    /// the arm <c>clamp</c> runs horizontally along +Z to a pad at the node (0, 1.354, 0.807), where it meets
    /// the hull; the tower column (anchor, truss, cap) stands at x 0, z about -0.95. The arm and hose are the
    /// clip's targets (<c>anim_decouple_name</c>).
    /// </para>
    /// <para>
    /// Unfold rule, applied every frame while attached (docs/21 §3.6, plan 079): head H is the truss
    /// transform's own origin in world space, where the model puts it under the cap; the presenter never sets
    /// the truss position. Ground G is the first surface below H along radial down, ignoring this vessel's own
    /// colliders. The anchor is set upright with its box top just above G. The truss is turned about its own
    /// origin so its local up is radial up, and scaled along its length so its mesh reaches G. "Up" is radial
    /// from the body centre, never world Y (docs/23 §1.2a).
    /// </para>
    /// <para>
    /// A released clamp (a ground fixture) plays the release clip from 0 to 1 once; attached clamps keep the
    /// rest pose, which the clip's time 0 equals (measured, docs/21 §3.6).
    /// </para>
    /// </summary>
    public sealed class LaunchClampPresenter : MonoBehaviour
    {
        // ── Tuning ([H] / our choice) ─────────────────────────────────────────────

        /// <summary>How far the grey anchor box's top stands above the ground (m). Our choice.</summary>
        public static float ClampAnchorProtrusionMetres = (float)LaunchClampRule.AnchorProtrusionMetres;

        /// <summary>Shortest truss scale along its length. Our choice; keeps a clamp mounted at ground level visible.</summary>
        public static float ClampMinTowerScale = (float)LaunchClampRule.MinTowerScale;

        /// <summary>Stored length of the truss mesh along its local -Y (m), from the install's mesh bounds (docs/21 §3.6).</summary>
        public const float TowerMeshLengthMetres = (float)LaunchClampRule.TowerMeshLengthMetres;

        /// <summary>How far above H the ground probe starts (m). Our choice.</summary>
        public const float GroundProbeStartMetres = (float)LaunchClampRule.GroundProbeStartMetres;

        /// <summary>Ground probe length (m). Our choice.</summary>
        public const float GroundProbeLengthMetres = (float)LaunchClampRule.GroundProbeLengthMetres;

        // ── State ─────────────────────────────────────────────────────────────────

        private LaunchClampEntry _entry;
        private Transform _anchor;
        private Transform _truss;
        private ModelClip _clip;
        private readonly List<Transform> _clipTargets = new List<Transform>();
        private readonly List<ClipTransformPose> _clipRest = new List<ClipTransformPose>();
        private readonly List<string> _clipPaths = new List<string>();
        private bool _stretched;
        private bool _released;
        private double _releaseTime;

        /// <summary>Last head, ground and truss length used by the unfold rule (for the harness readout).</summary>
        public Vector3 HeadWorld { get; private set; }
        public Vector3 GroundWorld { get; private set; }
        public float TrussScale { get; private set; }
        public bool HasUnfolded => _stretched;
        public bool ReleasePlayed => _released;
        public double ReleaseTime => _releaseTime;
        public Transform Anchor => _anchor;
        public Transform Truss => _truss;
        public int ClipTargetCount => _clipTargets.Count;
        public ModelClip Clip => _clip;

        /// <summary>
        /// Attach to a fresh clone. Returns null when the anchor, truss or release clip cannot be resolved.
        /// </summary>
        public static LaunchClampPresenter Attach(GameObject clone, LaunchClampEntry entry, ModelExtract model)
        {
            if (clone == null || model == null || entry.AnchorName == null || entry.TowerStretchName == null
                || entry.DecoupleAnimationName == null)
                return null;

            var anchor = DeployAnimationPresenter.FindDeep(clone.transform, entry.AnchorName);
            var truss = DeployAnimationPresenter.FindDeep(clone.transform, entry.TowerStretchName);
            if (anchor == null || truss == null)
            {
                Debug.LogWarning($"[LaunchClamp] '{clone.name}': anchor '{entry.AnchorName}' or truss '{entry.TowerStretchName}' not found");
                return null;
            }

            ModelClip clip = null;
            foreach (var anim in model.Animations)
            {
                clip = anim.FindClip(entry.DecoupleAnimationName);
                if (clip != null) break;
            }
            if (clip == null)
            {
                Debug.LogWarning($"[LaunchClamp] '{clone.name}': release clip '{entry.DecoupleAnimationName}' not in model");
                return null;
            }

            var presenter = clone.AddComponent<LaunchClampPresenter>();
            presenter._entry = entry;
            presenter._anchor = anchor;
            presenter._truss = truss;
            presenter._clip = clip;

            var seen = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var curve in clip.Curves)
            {
                if (curve.Kind != AnimationCurveKind.Transform || curve.Keys.Count == 0) continue;
                if (!seen.Add(curve.TargetPath)) continue;
                var leaf = curve.TargetPath.Contains("/")
                    ? curve.TargetPath.Substring(curve.TargetPath.LastIndexOf('/') + 1)
                    : curve.TargetPath;
                var t = DeployAnimationPresenter.FindDeep(clone.transform, leaf);
                if (t == null) continue;
                presenter._clipPaths.Add(curve.TargetPath);
                presenter._clipTargets.Add(t);
                presenter._clipRest.Add(new ClipTransformPose(
                    new Periapsis.Sim.Math.Vec3(t.localPosition.x, t.localPosition.y, t.localPosition.z),
                    new Periapsis.Sim.Math.Quat(t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w),
                    new Periapsis.Sim.Math.Vec3(t.localScale.x, t.localScale.y, t.localScale.z)));
            }
            return presenter;
        }

        /// <summary>
        /// Every frame while attached: unfold the clamp against the ground under its head. Needs the body
        /// transform (radial up comes from the body centre). Release: a ground fixture plays the clip once from
        /// 0 to 1.
        /// </summary>
        public void Apply(Transform bodyTransform, bool isFixture, float deltaSeconds)
        {
            // Every frame, not once: the first frames can come before the vessel root has its final pose, and a
            // pose set in world space then turns with the root (the tower stood upside down above the craft,
            // 2026-10-08). That holds for a released fixture too: it is a fresh clone on its own vessel, and an
            // unfold on its first frame stood the tower 11 m tall from an unposed root (plan 080 review). Plan 080
            // places the fixture where the clamp stood, and the ground probe ignores every vessel, so the
            // departing craft is never "the ground".
            if (bodyTransform != null)
                Unfold(bodyTransform);

            if (isFixture && !_released)
            {
                _released = true;
                _releaseTime = 0;
            }
            if (_released && _releaseTime < _clip.Duration)
            {
                _releaseTime = LaunchClampRule.AdvanceReleaseTime(_releaseTime, deltaSeconds, _clip.Duration);
                SampleClip(_releaseTime);
            }
        }

        /// <summary>Set once the "no ground" warning has been logged, so a per-frame unfold logs it once.</summary>
        private bool _noGroundLogged;

        private void Unfold(Transform bodyTransform)
        {
            var up = RadialUp(bodyTransform);
            if (up.sqrMagnitude < 1e-6f)
                return;

            // H is where the model puts the truss; the presenter never moves the truss origin.
            var head = _truss.position;
            if (!TryFindGround(head, up, out var ground))
            {
                if (!_noGroundLogged)
                    Debug.LogWarning($"[LaunchClamp] '{name}': no ground under head {head}");
                _noGroundLogged = true;
                return;
            }

            // Anchor: upright (its up on radial up, yaw kept), box top at ground + protrusion.
            _anchor.rotation = Quaternion.FromToRotation(_anchor.up, up) * _anchor.rotation;
            var topLocal = AnchorTopLocalY();
            var topWorld = _anchor.TransformPoint(new Vector3(0f, topLocal, 0f));
            var targetTop = ground + up * ClampAnchorProtrusionMetres;
            _anchor.position += targetTop - topWorld;

            // Truss: turned about its own origin (which does not move it), local Y on radial up, and scaled so
            // the mesh hangs from the head down to ground.
            var length = Vector3.Distance(head, ground);
            var scale = LaunchClampRule.TowerScale(length, ClampMinTowerScale, TowerMeshLengthMetres);
            _truss.rotation = Quaternion.FromToRotation(_truss.up, up) * _truss.rotation;
            var ls = _truss.localScale;
            _truss.localScale = new Vector3(ls.x, (float)scale, ls.z);

            HeadWorld = head;
            GroundWorld = ground;
            TrussScale = (float)scale;
            _stretched = true;
        }

        /// <summary>Radial up at this clamp: from the body centre through the part's own origin.</summary>
        private Vector3 RadialUp(Transform bodyTransform)
        {
            return (transform.position - bodyTransform.position).normalized;
        }

        /// <summary>
        /// Local Y of the anchor's own mesh top (its child meshes not under the truss). Our measure of the box.
        /// </summary>
        private float AnchorTopLocalY()
        {
            var top = float.MinValue;
            foreach (var mf in _anchor.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null || IsUnder(mf.transform, _truss)) continue;
                var b = mf.sharedMesh.bounds;
                var m = _anchor.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                for (var k = 0; k < 8; k++)
                {
                    var c = new Vector3((k & 1) != 0 ? b.max.x : b.min.x, (k & 2) != 0 ? b.max.y : b.min.y, (k & 4) != 0 ? b.max.z : b.min.z);
                    var p = m.MultiplyPoint3x4(c);
                    if (p.y > top) top = p.y;
                }
            }
            return top == float.MinValue ? 0f : top;
        }

        /// <summary>
        /// First hit on the way down from H along radial down, ignoring the colliders of every vessel root
        /// (<c>Vessel_N</c> siblings under the renderer, plan 080): the clamp's own pick boxes, the craft it
        /// stood on and any craft that is departing or still overlapping. Terrain and facilities still hit.
        /// </summary>
        private bool TryFindGround(Vector3 head, Vector3 up, out Vector3 ground)
        {
            ground = Vector3.zero;
            var origin = head + up * GroundProbeStartMetres;
            var hits = Physics.RaycastAll(origin, -up, GroundProbeStartMetres + GroundProbeLengthMetres);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var vesselRoot = transform.parent != null ? transform.parent : transform;
            var container = vesselRoot.parent;
            foreach (var hit in hits)
            {
                if (IsUnder(hit.collider.transform, vesselRoot) || IsUnderAnyVesselRoot(hit.collider.transform, container))
                    continue;
                ground = hit.point;
                return true;
            }
            return false;
        }

        private void SampleClip(double time)
        {
            var rest = new Dictionary<string, ClipTransformPose>(System.StringComparer.Ordinal);
            for (var i = 0; i < _clipPaths.Count; i++)
                rest[_clipPaths[i]] = _clipRest[i];
            var sampled = ClipPose.SampleAll(_clip, time, rest, out _);
            for (var i = 0; i < _clipPaths.Count; i++)
            {
                if (!sampled.TryGetValue(_clipPaths[i], out var pose)) continue;
                var t = _clipTargets[i];
                t.localPosition = new Vector3((float)pose.Position.X, (float)pose.Position.Y, (float)pose.Position.Z);
                t.localRotation = new Quaternion((float)pose.Rotation.X, (float)pose.Rotation.Y, (float)pose.Rotation.Z, (float)pose.Rotation.W);
                t.localScale = new Vector3((float)pose.Scale.X, (float)pose.Scale.Y, (float)pose.Scale.Z);
            }
        }

        /// <summary>True when <paramref name="t"/> is under a direct child of <paramref name="container"/> named <c>Vessel_N</c>.</summary>
        private static bool IsUnderAnyVesselRoot(Transform t, Transform container)
        {
            if (t == null || container == null) return false;
            for (var p = t; p != null; p = p.parent)
            {
                if (p.parent == container && p.name.StartsWith("Vessel_", System.StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private static bool IsUnder(Transform t, Transform ancestor)
        {
            if (t == null || ancestor == null) return false;
            for (var p = t; p != null; p = p.parent)
            {
                if (p == ancestor) return true;
            }
            return false;
        }
    }
}
