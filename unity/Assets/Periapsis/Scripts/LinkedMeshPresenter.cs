// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 237: lays a compound part's line (fuel line, strut) from its mount to the point it was linked to. One
    /// shared helper for the flight renderer and the editor preview.
    /// <para>
    /// The model is authored in a rest pose: <c>obj_line</c> is a mesh about one unit long starting at its own origin,
    /// <c>obj_anchorCap</c> sits at its start, <c>obj_targetAnchor</c> (with <c>obj_targetCap</c> under it) at its far
    /// end. The craft's <c>PARTDATA</c> gives the far end (<c>pos</c>, in the part's own frame) and the target anchor's
    /// rotation (<c>rot</c>). <b>[H]</b> the rule: the main anchor moves so its cap is on the part origin, the target
    /// anchor goes to <c>pos</c> with <c>rot</c>, and the line is turned to run from the origin to <c>pos</c> and
    /// stretched along its long axis (read once from the mesh bounds) so its far end meets <c>pos</c>. A part with no
    /// <c>PARTDATA</c> (a line placed in the editor and not linked yet) keeps the rest pose.
    /// </para>
    /// </summary>
    public sealed class LinkedMeshPresenter : MonoBehaviour
    {
        /// <summary>A line shorter than this (metres) is a zero-length strut: its mesh collapses to nothing.</summary>
        private const float ZeroLength = 1e-3f;

        private Transform _line;
        private Transform _mainAnchor;
        private Transform _targetAnchor;
        private Transform _anchorCap;
        private Vector3 _linePos, _lineScale, _mainPos, _targetPos;
        private Quaternion _lineRot, _targetRot;
        private int _axis;
        private float _axisSign = 1f;
        private float _farDistance;
        private bool _ready;

        /// <summary>
        /// Pose <paramref name="clone"/>'s linked mesh from <paramref name="link"/> (null: the rest pose). Does nothing for
        /// a part whose definition has no <c>CModuleLinkedMesh</c>. Safe to call again on the same clone: every call starts
        /// from the rest pose.
        /// </summary>
        public static void TryApply(GameObject clone, PartDefinition definition, LinkedMeshAttachment? link)
        {
            if (clone == null || definition == null || !LinkedMeshData.TryParse(definition, out var spec))
                return;
            var presenter = clone.GetComponent<LinkedMeshPresenter>();
            if (presenter == null)
            {
                presenter = clone.AddComponent<LinkedMeshPresenter>();
                presenter.Capture(spec);
            }

            presenter.Apply(link);
        }

        private void Capture(LinkedMeshSpec spec)
        {
            var root = transform;
            _line = Find(root, spec.LineName);
            _mainAnchor = Find(root, spec.MainAnchorName);
            _targetAnchor = Find(root, spec.TargetAnchorName);
            _anchorCap = Find(root, spec.AnchorCapName);
            if (_line == null || _targetAnchor == null)
            {
                Debug.LogWarning($"[LinkedMesh] '{name}': line or target anchor transform missing; left in the rest pose.");
                return;
            }

            _linePos = _line.localPosition;
            _lineRot = _line.localRotation;
            _lineScale = _line.localScale;
            _targetPos = _targetAnchor.localPosition;
            _targetRot = _targetAnchor.localRotation;
            if (_mainAnchor != null)
                _mainPos = _mainAnchor.localPosition;

            // The line's long axis and reach, from the mesh bounds in the line's own (unscaled) local space.
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
            var any = false;
            foreach (var mf in _line.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null)
                    continue;
                var toLine = RelativeTo(mf.transform, _line);
                var b = mf.sharedMesh.bounds;
                for (var c = 0; c < 8; c++)
                {
                    var corner = b.center + Vector3.Scale(b.extents,
                        new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f));
                    var p = toLine.MultiplyPoint3x4(corner);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                    any = true;
                }
            }

            if (!any)
            {
                Debug.LogWarning($"[LinkedMesh] '{name}': line has no mesh; left in the rest pose.");
                return;
            }

            var extent = new Vector3(
                (max.x - min.x) * Mathf.Abs(_lineScale.x),
                (max.y - min.y) * Mathf.Abs(_lineScale.y),
                (max.z - min.z) * Mathf.Abs(_lineScale.z));
            _axis = extent.x >= extent.y && extent.x >= extent.z ? 0 : extent.y >= extent.z ? 1 : 2;
            var lo = min[_axis];
            var hi = max[_axis];
            _axisSign = Mathf.Abs(hi) >= Mathf.Abs(lo) ? 1f : -1f;
            _farDistance = Mathf.Max(Mathf.Abs(lo), Mathf.Abs(hi));
            _ready = _farDistance > 1e-6f && Mathf.Abs(_lineScale[_axis]) > 1e-9f;
        }

        private void Apply(LinkedMeshAttachment? link)
        {
            if (!_ready)
                return;

            _line.localPosition = _linePos;
            _line.localRotation = _lineRot;
            _line.localScale = _lineScale;
            _targetAnchor.localPosition = _targetPos;
            _targetAnchor.localRotation = _targetRot;
            if (_mainAnchor != null)
                _mainAnchor.localPosition = _mainPos;
            if (link is not { } l)
                return;

            var root = transform;
            var start = Vector3.zero;
            var end = new Vector3((float)l.Position.X, (float)l.Position.Y, (float)l.Position.Z);

            // Main anchor: move it so its cap sits on the part origin.
            if (_mainAnchor != null && _anchorCap != null)
            {
                var capNow = RelativeTo(_anchorCap, root).MultiplyPoint3x4(Vector3.zero);
                var parentRel = RelativeTo(_mainAnchor.parent, root);
                _mainAnchor.localPosition = _mainPos + parentRel.inverse.MultiplyVector(start - capNow);
            }

            // Target anchor: at pos, turned by rot.
            var targetParentRel = RelativeTo(_targetAnchor.parent, root);
            _targetAnchor.localPosition = targetParentRel.inverse.MultiplyPoint3x4(end);
            var q = new Quaternion((float)l.Rotation.X, (float)l.Rotation.Y, (float)l.Rotation.Z, (float)l.Rotation.W);
            _targetAnchor.localRotation = Quaternion.Inverse(targetParentRel.rotation) * q;

            // Line: from the origin to pos, stretched so its far end meets pos.
            var lineParentRel = RelativeTo(_line.parent, root);
            var from = lineParentRel.inverse.MultiplyPoint3x4(start);
            var to = lineParentRel.inverse.MultiplyPoint3x4(end);
            var span = to - from;
            var length = span.magnitude;
            var scale = _lineScale;
            if (length < ZeroLength)
            {
                scale[_axis] = _lineScale[_axis] * 1e-4f;
                _line.localPosition = from;
                _line.localScale = scale;
                return;
            }

            var axisLocal = Vector3.zero;
            axisLocal[_axis] = _axisSign;
            var restAxis = _lineRot * axisLocal;
            _line.localRotation = Quaternion.FromToRotation(restAxis, span / length) * _lineRot;
            _line.localPosition = from;
            scale[_axis] = _lineScale[_axis] * length / (_farDistance * Mathf.Abs(_lineScale[_axis]));
            _line.localScale = scale;
        }

        /// <summary>
        /// Harness (plan 237): the line's world length (its origin to its far end) and the gap between its far end and the
        /// target anchor, both in world metres. False when the part kept the rest pose for lack of a line.
        /// </summary>
        public bool TryMeasure(out float lineLength, out float gapToTarget)
        {
            lineLength = 0f;
            gapToTarget = 0f;
            if (!_ready)
                return false;
            var axisLocal = Vector3.zero;
            axisLocal[_axis] = _axisSign * _farDistance;
            var far = _line.TransformPoint(axisLocal);
            lineLength = Vector3.Distance(_line.position, far);
            gapToTarget = Vector3.Distance(far, _targetAnchor.position);
            return true;
        }

        /// <summary>Maps <paramref name="t"/>'s local space into <paramref name="root"/>'s local space.</summary>
        private static Matrix4x4 RelativeTo(Transform t, Transform root)
        {
            var m = Matrix4x4.identity;
            while (t != null && t != root)
            {
                m = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * m;
                t = t.parent;
            }

            return m;
        }

        private static Transform Find(Transform root, string transformName)
        {
            if (string.IsNullOrEmpty(transformName))
                return null;
            if (root.name == transformName)
                return root;
            var direct = root.Find(transformName);
            if (direct != null)
                return direct;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == transformName)
                    return t;
            }

            return null;
        }
    }
}
