// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Text;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using UnityEngine;
using ModelClip = Periapsis.Data.Model.AnimationClip;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 074 Block D: applies a deploy animation clip's pose to each animated transform,
    /// sampled from the sim's deploy fraction. The pose is a pure function of sim state —
    /// Unity's animation system and clock are never used. The clip is sampled on the sim's
    /// Hermite evaluator (<see cref="ClipPose"/>), so poses are deterministic, save-consistent
    /// and testable headless.
    /// <para>
    /// The presenter resolves target transforms under the clip's anchor once at attach time,
    /// records their stored poses, and each frame applies the sampled pose — skipping work while
    /// the fraction is unchanged and no tracking is in progress. Components the clip does not
    /// drive keep the stored value.
    /// </para>
    /// <para>
    /// The clip is applied in both settled states as well (docs/21 §3.3, §4): retracted gear
    /// shows the clip's stowed key even though its model is stored extended.
    /// </para>
    /// <para>
    /// Sun tracking (plan 074 Block D) turns the pivot about one of its local axes toward the
    /// sun, on top of the clip pose, only while fully extended; otherwise it eases back to zero.
    /// </para>
    /// </summary>
    public sealed class DeployAnimationPresenter : MonoBehaviour
    {
        // ── Tuning ([H] / our choice) ─────────────────────────────────────────────

        /// <summary>
        /// Our choice for the panel tracking rate (rad/s) when the cfg names none. [H]
        /// </summary>
        public static double DefaultPanelTrackingRate = 0.5;

        /// <summary>
        /// The pivot's local axis tracking turns about. Not in the data: [H], chosen from the
        /// live check recorded in plan 074's outcome.
        /// </summary>
        public static Vector3 TrackingAxisLocal = Vector3.up;

        /// <summary>
        /// The pivot's local axis that should face the sun. Not in the data: [H], chosen from the
        /// live check recorded in plan 074's outcome.
        /// </summary>
        public static Vector3 FacingAxisLocal = Vector3.forward;

        /// <summary>
        /// Harness switch: when set, transition times scale the tracking rate (degrees) by this
        /// factor so screenshots settle quickly. 1 = normal.
        /// </summary>
        public static double TrackingRateScale = 1.0;

        // ── State ────────────────────────────────────────────────────────────────

        private ModelClip _clip;
        private DeployAnimationSpec _spec;
        private readonly List<AnimatedTransform> _targets = new List<AnimatedTransform>();
        private readonly Dictionary<Transform, int> _targetIndex = new Dictionary<Transform, int>();
        private double _lastFraction = -1.0;
        private string _partName;
        private Transform _anchor;
        private Transform _pivot;
        private Quaternion _pivotClipRotation = Quaternion.identity;
        private double _trackAngle;   // radians about TrackingAxisLocal, applied on top of the clip
        private double _trackTarget;
        private bool _hasSun;
        private double _lastSettled = -1.0;

        /// <summary>Harness: when set, overrides the sim's deploy fraction for this part.</summary>
        public double? OverrideFraction;

        /// <summary>
        /// World direction the sim says this panel faces (primary vessel), including its tracking
        /// turn. When set, the pivot turns to face it at once instead of seeking the sun, so the
        /// picture matches the EC the sim computes. The sim's angle itself is not used: its zero
        /// (part +Z) is not the model pivot's zero, which sat 90° off on `solarPanels2` (2026-10-08).
        /// </summary>
        public Vector3? SimFacingWorld;

        /// <summary>The transform panels track with when the cfg names no pivotName (docs/21 §6.1).</summary>
        public const string PanelPivotName = "sunPivot";

        private struct AnimatedTransform
        {
            public Transform Transform;
            public string TargetPath;
            public Vector3 RestLocalPosition;
            public Quaternion RestLocalRotation;
            public Vector3 RestLocalScale;
            public Vector3 PosedLocalPosition;
            public Quaternion PosedLocalRotation;
            public Vector3 PosedLocalScale;
            /// <summary>Clip position at the deployed end minus the stowed end (parent space).</summary>
            public Vector3 Stroke;
        }

        public string PartName => _partName;
        public string ClipName => _clip?.Name;
        public double LastFraction => _lastFraction;
        public bool TracksSun => _spec.TracksSun && _pivot != null;
        public bool SpecTracksSun => _spec.TracksSun;

        /// <summary>
        /// Harness: use the named transform as the tracking pivot (panels name none, docs/21 §6.1).
        /// Returns false when the part does not track or the name does not resolve.
        /// </summary>
        public bool SetTrialPivot(string name)
        {
            if (!_spec.TracksSun)
                return false;
            var t = FindDeep(transform, name);
            if (t == null)
                return false;
            if (_pivot != null && _trackAngle != 0.0)
                _pivot.localRotation = _pivotClipRotation;
            _pivot = t;
            _trackAngle = 0.0;
            _pivotClipRotation = _targetIndex.TryGetValue(_pivot, out var pi) ? _targets[pi].PosedLocalRotation : _pivot.localRotation;
            return true;
        }
        public string PivotName => _pivot != null ? _pivot.name : null;
        public double TrackAngleRadians => _trackAngle;

        /// <summary>
        /// Fraction used when the sim carries no deploy state for this part: the session's launch
        /// default (legs retracted, wheeled gear extended, panels, antennas and radiators retracted),
        /// passed in at attach.
        /// </summary>
        public double DefaultFraction { get; private set; }

        /// <summary>
        /// Attach to a freshly built part clone. Returns null when the clip cannot be found in
        /// the model or no target transforms resolve.
        /// </summary>
        public static DeployAnimationPresenter Attach(
            GameObject clone,
            DeployAnimationSpec spec,
            ModelExtract model,
            string partName,
            double defaultFraction = 0.0)
        {
            if (spec.ClipName == null || model == null)
                return null;

            ModelClip clip = null;
            ModelAnimation owner = null;
            foreach (var anim in model.Animations)
            {
                clip = anim.FindClip(spec.ClipName);
                if (clip != null) { owner = anim; break; }
            }
            if (clip == null)
            {
                Debug.LogWarning($"[DeployAnimationPresenter] '{partName}': clip '{spec.ClipName}' not found in model");
                return null;
            }

            // Anchor: the object that carries the clip. Wheel deployment names it
            // (animationTrfName); otherwise it is the chunk's owner path (docs/21 §3.4).
            Transform anchor;
            if (!string.IsNullOrEmpty(spec.AnchorTransformName))
                anchor = FindDeep(clone.transform, spec.AnchorTransformName);
            else
                anchor = ResolveOwner(clone.transform, owner.OwnerPath);
            if (anchor == null)
            {
                Debug.LogWarning($"[DeployAnimationPresenter] '{partName}': anchor '{spec.AnchorTransformName ?? owner.OwnerPath}' not found");
                return null;
            }

            var targetPaths = new HashSet<string>(System.StringComparer.Ordinal);
            foreach (var curve in clip.Curves)
            {
                if (curve.Kind != AnimationCurveKind.Transform || curve.Keys.Count == 0)
                    continue;
                targetPaths.Add(curve.TargetPath);
            }
            if (targetPaths.Count == 0)
                return null;

            var presenter = clone.AddComponent<DeployAnimationPresenter>();
            presenter._clip = clip;
            presenter._spec = spec;
            presenter._partName = partName;
            presenter._anchor = anchor;
            presenter.DefaultFraction = defaultFraction;

            foreach (var path in targetPaths)
            {
                // Strict under the anchor; leaf-name fallback for the docs/21 §3.4 exceptions,
                // searched from the part root since those targets are siblings, not children.
                var target = ResolveTarget(anchor, path) ?? FindDeepByLeaf(clone.transform, path);
                if (target == null)
                {
                    Debug.LogWarning($"[DeployAnimationPresenter] '{partName}': target '{path}' not found under anchor");
                    continue;
                }
                if (presenter._targetIndex.ContainsKey(target))
                    continue;

                presenter._targetIndex[target] = presenter._targets.Count;
                presenter._targets.Add(new AnimatedTransform
                {
                    Transform = target,
                    TargetPath = path,
                    RestLocalPosition = target.localPosition,
                    RestLocalRotation = target.localRotation,
                    RestLocalScale = target.localScale,
                    PosedLocalPosition = target.localPosition,
                    PosedLocalRotation = target.localRotation,
                    PosedLocalScale = target.localScale,
                });
            }

            if (presenter._targets.Count == 0)
            {
                Destroy(presenter);
                return null;
            }

            presenter.MeasureStrokes();

            if (spec.TracksSun)
            {
                // Panels name no pivotName; every deployable panel has `sunPivot` (docs/21 §6.1, [P]).
                var pivotName = !string.IsNullOrEmpty(spec.PivotName) ? spec.PivotName : PanelPivotName;
                presenter._pivot = FindDeep(clone.transform, pivotName);
                if (presenter._pivot == null)
                    Debug.LogWarning($"[DeployAnimationPresenter] '{partName}': pivot '{pivotName}' not found; no tracking");
                else if (presenter._targetIndex.TryGetValue(presenter._pivot, out var pi))
                    presenter._pivotClipRotation = presenter._targets[pi].PosedLocalRotation;
                else
                    presenter._pivotClipRotation = presenter._pivot.localRotation;
            }

            return presenter;
        }

        /// <summary>
        /// Apply the deploy animation for this frame. <paramref name="deployFraction"/> is the
        /// sim's fraction toward extended (null: launch default). <paramref name="sunWorld"/> is the
        /// world-space direction to the sun, if known. Call before wheel offsets, which compose
        /// onto <see cref="TryGetPosed"/>.
        /// </summary>
        public void Apply(double? deployFraction, Vector3? sunWorld, float deltaTime)
        {
            if (_clip == null || _targets.Count == 0)
                return;

            var fraction = OverrideFraction ?? deployFraction ?? DefaultFraction;
            fraction = System.Math.Max(0.0, System.Math.Min(1.0, fraction));

            if (System.Math.Abs(fraction - _lastFraction) >= 1e-9)
            {
                _lastFraction = fraction;
                SampleClip(fraction);
            }

            if (TracksSun)
                ApplyTracking(fraction, sunWorld, deltaTime);
        }

        /// <summary>
        /// Sample the clip at both ends once and record each target's position stroke, the
        /// direction a strut slides on deploy (wheel suspension compresses back along it).
        /// </summary>
        private void MeasureStrokes()
        {
            var rest = RestPoses();
            var a = ClipPose.SampleAll(_clip, 0.0, rest, out _);
            var b = ClipPose.SampleAll(_clip, _clip.Duration, rest, out _);
            var deployedAtEnd = _spec.DeployedPosition >= 0.5;
            for (var i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                if (!a.TryGetValue(t.TargetPath, out var pa) || !b.TryGetValue(t.TargetPath, out var pb))
                    continue;
                var d = new Vector3((float)(pb.Position.X - pa.Position.X), (float)(pb.Position.Y - pa.Position.Y),
                    (float)(pb.Position.Z - pa.Position.Z));
                t.Stroke = deployedAtEnd ? d : -d;
                _targets[i] = t;
            }
        }

        private Dictionary<string, ClipTransformPose> RestPoses()
        {
            var restPoses = new Dictionary<string, ClipTransformPose>(System.StringComparer.Ordinal);
            foreach (var t in _targets)
            {
                restPoses[t.TargetPath] = new ClipTransformPose(
                    new Periapsis.Sim.Math.Vec3(t.RestLocalPosition.x, t.RestLocalPosition.y, t.RestLocalPosition.z),
                    new Periapsis.Sim.Math.Quat(
                        t.RestLocalRotation.x, t.RestLocalRotation.y,
                        t.RestLocalRotation.z, t.RestLocalRotation.w),
                    new Periapsis.Sim.Math.Vec3(t.RestLocalScale.x, t.RestLocalScale.y, t.RestLocalScale.z));
            }
            return restPoses;
        }

        /// <summary>
        /// The deploy stroke of <paramref name="t"/> (parent space, stowed → deployed), when the clip
        /// slides it at least 1 cm. Wheel suspension compresses back along this axis, capped at its
        /// length, instead of the generic local −Y (docs/21 §3.5: the clip and the suspension share
        /// the strut on all three legs).
        /// </summary>
        public bool TryGetStroke(Transform t, out Vector3 stroke)
        {
            if (t != null && _targetIndex.TryGetValue(t, out var i) && _targets[i].Stroke.sqrMagnitude > 1e-4f)
            {
                stroke = _targets[i].Stroke;
                return true;
            }
            stroke = default;
            return false;
        }

        private void SampleClip(double fraction)
        {
            // Map fraction to clip time. deployedPosition = 0 reverses the mapping (docs/21 §3.3).
            var clipTime = _spec.DeployedPosition >= 0.5
                ? fraction * _clip.Duration
                : (1.0 - fraction) * _clip.Duration;

            var sampled = ClipPose.SampleAll(_clip, clipTime, RestPoses(), out _);

            for (var i = 0; i < _targets.Count; i++)
            {
                var t = _targets[i];
                if (!sampled.TryGetValue(t.TargetPath, out var pose))
                    continue;

                t.PosedLocalPosition = new Vector3(
                    (float)pose.Position.X, (float)pose.Position.Y, (float)pose.Position.Z);
                t.PosedLocalRotation = new Quaternion(
                    (float)pose.Rotation.X, (float)pose.Rotation.Y,
                    (float)pose.Rotation.Z, (float)pose.Rotation.W);
                t.PosedLocalScale = new Vector3(
                    (float)pose.Scale.X, (float)pose.Scale.Y, (float)pose.Scale.Z);
                _targets[i] = t;

                t.Transform.localPosition = t.PosedLocalPosition;
                t.Transform.localRotation = t.PosedLocalRotation;
                t.Transform.localScale = t.PosedLocalScale;
            }

            if (_pivot != null)
            {
                _pivotClipRotation = _targetIndex.TryGetValue(_pivot, out var pi)
                    ? _targets[pi].PosedLocalRotation
                    : _pivot.localRotation;
                // The clip just rewrote the pivot; re-apply tracking on top of it.
                if (_trackAngle != 0.0)
                    _pivot.localRotation = _pivotClipRotation * Quaternion.AngleAxis((float)(_trackAngle * Mathf.Rad2Deg), TrackingAxisLocal);
            }
        }

        private void ApplyTracking(double fraction, Vector3? sunWorld, float deltaTime)
        {
            if (_lastFraction < 0)
                return;

            _hasSun = sunWorld.HasValue;
            var extended = fraction >= 1.0 - 1e-9;
            var target = 0.0;
            if (SimFacingWorld.HasValue)
                sunWorld = SimFacingWorld;
            if (extended && sunWorld is Vector3 sun && sun.sqrMagnitude > 1e-12f)
            {
                // The angle about the pivot axis that brings the facing axis closest to the sun,
                // measured in the pivot's clip-posed frame (tracking angle zero).
                var parentRot = _pivot.parent != null ? _pivot.parent.rotation : Quaternion.identity;
                var baseRot = parentRot * _pivotClipRotation;
                var sunLocal = Quaternion.Inverse(baseRot) * sun.normalized;
                var axis = TrackingAxisLocal.normalized;
                var sunPlane = sunLocal - Vector3.Dot(sunLocal, axis) * axis;
                var facePlane = FacingAxisLocal - Vector3.Dot(FacingAxisLocal, axis) * axis;
                if (sunPlane.sqrMagnitude > 1e-8f && facePlane.sqrMagnitude > 1e-8f)
                    target = Vector3.SignedAngle(facePlane, sunPlane, axis) * Mathf.Deg2Rad;
            }
            _trackTarget = target;

            var rate = SimFacingWorld.HasValue
                ? double.MaxValue
                : (_spec.TrackingSpeed > 0 ? _spec.TrackingSpeed : DefaultPanelTrackingRate) * TrackingRateScale;
            var maxStep = rate * deltaTime;
            var delta = WrapPi(target - _trackAngle);
            if (System.Math.Abs(delta) < 1e-6 && _trackAngle == target)
                return;
            _trackAngle = System.Math.Abs(delta) <= maxStep
                ? target
                : WrapPi(_trackAngle + System.Math.Sign(delta) * maxStep);

            _pivot.localRotation = _pivotClipRotation * Quaternion.AngleAxis((float)(_trackAngle * Mathf.Rad2Deg), TrackingAxisLocal);
        }

        private static double WrapPi(double a)
        {
            while (a > System.Math.PI) a -= 2 * System.Math.PI;
            while (a < -System.Math.PI) a += 2 * System.Math.PI;
            return a;
        }

        /// <summary>
        /// True once each time the pose settles at a new end (fraction 0 or 1), including the first
        /// pose after attach. The renderer then resizes the part's pick box, which was measured on
        /// the stored pose (gear is stored extended, panels stowed).
        /// </summary>
        public bool ConsumeSettledChange()
        {
            if (_lastFraction != 0.0 && _lastFraction != 1.0)
                return false;
            if (_lastFraction == _lastSettled)
                return false;
            _lastSettled = _lastFraction;
            return true;
        }

        /// <summary>
        /// The clip-posed local position and rotation of <paramref name="t"/>, when the clip drives
        /// it. Wheel offsets compose onto this instead of the stored pose (docs/21 §3.5).
        /// </summary>
        public bool TryGetPosed(Transform t, out Vector3 localPosition, out Quaternion localRotation)
        {
            if (t != null && _targetIndex.TryGetValue(t, out var i) && _lastFraction >= 0)
            {
                localPosition = _targets[i].PosedLocalPosition;
                localRotation = _targets[i].PosedLocalRotation;
                return true;
            }
            localPosition = default;
            localRotation = Quaternion.identity;
            return false;
        }

        /// <summary>
        /// Angle in degrees between the pivot's facing axis and the sun, or NaN without a pivot or sun.
        /// </summary>
        public double SunErrorDegrees(Vector3? sunWorld)
        {
            if (_pivot == null || !(sunWorld is Vector3 sun) || sun.sqrMagnitude < 1e-12f)
                return double.NaN;
            var face = _pivot.TransformDirection(FacingAxisLocal);
            return Vector3.Angle(face, sun);
        }

        /// <summary>Harness readout: each animated transform's local pose against the sampler's value.</summary>
        public string Describe(Vector3? sunWorld)
        {
            var sb = new StringBuilder();
            sb.AppendFormat("{0} clip='{1}' dur={2:F3} anchor='{3}' fraction={4:F3} deployedPos={5} targets={6}",
                _partName, _clip?.Name, _clip?.Duration ?? 0, _anchor != null ? _anchor.name : "-",
                _lastFraction, _spec.DeployedPosition, _targets.Count);
            if (_spec.TracksSun)
                sb.AppendFormat(" track pivot='{0}' angle={1:F1}° target={2:F1}° sunErr={3:F1}° sun={4}",
                    PivotName ?? "(none)", _trackAngle * Mathf.Rad2Deg, _trackTarget * Mathf.Rad2Deg,
                    SunErrorDegrees(sunWorld), _hasSun);
            sb.Append('\n');
            var maxErr = 0f;
            foreach (var t in _targets)
            {
                var dp = (t.Transform.localPosition - t.PosedLocalPosition).magnitude;
                var dr = Quaternion.Angle(t.Transform.localRotation, t.PosedLocalRotation);
                var isPivot = t.Transform == _pivot;
                if (!isPivot) maxErr = Mathf.Max(maxErr, dp * 1000f + dr);
                sb.AppendFormat("    {0,-40} pos={1} rot={2} dPos={3:F4} dRot={4:F2}°{5}\n",
                    t.TargetPath, t.Transform.localPosition.ToString("F3"),
                    t.Transform.localRotation.eulerAngles.ToString("F1"), dp, dr, isPivot ? " (pivot)" : "");
            }
            return sb.ToString();
        }

        // ── Resolution helpers ───────────────────────────────────────────────────

        /// <summary>
        /// Resolve the chunk owner's hierarchy path (root name first) inside the clone. The clone
        /// root may or may not be the model's root object, so try both.
        /// </summary>
        private static Transform ResolveOwner(Transform cloneRoot, string ownerPath)
        {
            if (string.IsNullOrEmpty(ownerPath))
                return cloneRoot;
            var slash = ownerPath.IndexOf('/');
            var rootName = slash < 0 ? ownerPath : ownerPath.Substring(0, slash);
            var rest = slash < 0 ? "" : ownerPath.Substring(slash + 1);

            // Clone root is the model root.
            var hit = ResolveTarget(cloneRoot, rest);
            if (hit != null && (rest.Length > 0 || cloneRoot.name == rootName || cloneRoot.name.StartsWith(rootName)))
                return hit;
            // Model root is somewhere below the clone root.
            var modelRoot = FindDeep(cloneRoot, rootName);
            if (modelRoot != null)
            {
                hit = ResolveTarget(modelRoot, rest);
                if (hit != null) return hit;
            }
            // Last resort: the owner's leaf name.
            return FindDeepByLeaf(cloneRoot, ownerPath) ?? cloneRoot;
        }

        private static Transform ResolveTarget(Transform anchor, string path)
        {
            if (string.IsNullOrEmpty(path))
                return anchor;

            var parts = path.Split('/');
            var current = anchor;
            for (var i = 0; i < parts.Length; i++)
            {
                if (string.IsNullOrEmpty(parts[i]))
                    continue;
                Transform child = null;
                for (var c = 0; c < current.childCount; c++)
                {
                    if (current.GetChild(c).name == parts[i])
                    {
                        child = current.GetChild(c);
                        break;
                    }
                }
                if (child == null)
                    return null;
                current = child;
            }
            return current;
        }

        private static Transform FindDeepByLeaf(Transform root, string path)
        {
            var leaf = path;
            var slash = path.LastIndexOf('/');
            if (slash >= 0)
                leaf = path.Substring(slash + 1);
            if (string.IsNullOrEmpty(leaf))
                return null;
            return FindDeep(root, leaf);
        }

        internal static Transform FindDeep(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name))
                return null;
            if (root.name == name)
                return root;
            for (var i = 0; i < root.childCount; i++)
            {
                var hit = FindDeep(root.GetChild(i), name);
                if (hit != null)
                    return hit;
            }
            return null;
        }
    }
}
