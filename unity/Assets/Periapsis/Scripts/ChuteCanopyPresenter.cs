// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using UnityEngine;
using ModelClip = Periapsis.Data.Model.AnimationClip;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 054: draws one chute part's cap and canopy from its sim <see cref="ParachuteState"/>.
    /// Visibility and clip choice come from <see cref="ChuteCanopyPose"/>; the canopy's scale is the
    /// model's own deploy clip sampled on the sim's Hermite evaluator, so it is deterministic from sim
    /// state and never uses Unity's animation clock. The open canopy is turned to trail along the
    /// surface-relative airflow.
    /// </summary>
    public sealed class ChuteCanopyPresenter : MonoBehaviour
    {
        /// <summary>Below this airspeed the canopy holds its last direction (m/s).</summary>
        private const float HoldBelowAirspeed = 1.0f;

        /// <summary>Airflow smoothing rate, 1/s (exponential).</summary>
        private const float TurnRate = 4.0f;

        private Transform _cap;
        private Transform _canopy;
        private ModelClip _semi;
        private ModelClip _full;
        private string _canopyName;
        private Quaternion _canopyRestLocalRotation;
        private (double X, double Y, double Z) _canopyRestScale;
        private Vector3 _trailDirection;
        private bool _haveTrail;

        /// <summary>
        /// Attach to a freshly built part clone. Returns null when the clone lacks the transform the
        /// module names as its canopy.
        /// </summary>
        public static ChuteCanopyPresenter Attach(GameObject clone, ParachuteVisualSpec spec, ModelExtract model)
        {
            var canopy = FindDeep(clone.transform, spec.CanopyName);
            if (canopy == null)
            {
                Debug.LogWarning($"[ChuteCanopyPresenter] '{clone.name}': canopy '{spec.CanopyName}' not found");
                return null;
            }

            var presenter = clone.AddComponent<ChuteCanopyPresenter>();
            presenter._canopy = canopy;
            presenter._cap = FindDeep(clone.transform, spec.CapName);
            presenter._canopyName = spec.CanopyName;
            presenter._canopyRestLocalRotation = canopy.localRotation;
            var s = canopy.localScale;
            presenter._canopyRestScale = (s.x, s.y, s.z);
            if (model != null)
            {
                foreach (var anim in model.Animations)
                {
                    presenter._semi ??= anim.FindClip(spec.SemiDeployedAnimation);
                    presenter._full ??= anim.FindClip(spec.FullyDeployedAnimation);
                }
            }
            if (presenter._semi == null || presenter._full == null)
                Debug.LogWarning($"[ChuteCanopyPresenter] '{clone.name}': clip missing (semi={presenter._semi != null}, full={presenter._full != null})");

            presenter.Apply(null, null, 0.0, 0f);
            return presenter;
        }

        /// <summary>
        /// Pose the chute for this frame.
        /// </summary>
        /// <param name="state">The part's chute state; null reads as packed.</param>
        /// <param name="airflowWorld">Unit world direction the air moves past the vessel, or null.</param>
        /// <param name="airspeed">Surface-relative airspeed, m/s.</param>
        /// <param name="deltaTime">Frame time, s, for smoothing.</param>
        public void Apply(ParachuteState? state, Vector3? airflowWorld, double airspeed, float deltaTime)
        {
            var pose = ChuteCanopyPose.From(state ?? default);

            if (_cap != null && _cap.gameObject.activeSelf != pose.CapVisible)
                _cap.gameObject.SetActive(pose.CapVisible);
            if (_canopy.gameObject.activeSelf != pose.CanopyVisible)
                _canopy.gameObject.SetActive(pose.CanopyVisible);

            if (!pose.CanopyVisible)
            {
                _canopy.localRotation = _canopyRestLocalRotation;
                _haveTrail = false;
                return;
            }

            var clip = pose.Clip == ChuteCanopyClip.Semi ? _semi : _full;
            if (clip != null)
            {
                var sc = ChuteCanopyPose.SampleScale(clip, _canopyName, pose.ClipFraction, _canopyRestScale);
                _canopy.localScale = new Vector3((float)sc.X, (float)sc.Y, (float)sc.Z);
            }

            Orient(airflowWorld, airspeed, deltaTime);
        }

        /// <summary>
        /// Turn the canopy so its long axis (local +Z: the axis the deploy clips stretch, and at rest
        /// the part's +Y for the stack chutes — from the chute dump) points downstream along the
        /// airflow. <c>invertCanopy</c> is not applied: its meaning is unestablished ([H]).
        /// </summary>
        private void Orient(Vector3? airflowWorld, double airspeed, float deltaTime)
        {
            if (airflowWorld is Vector3 flow && airspeed >= HoldBelowAirspeed && flow.sqrMagnitude > 1e-6f)
            {
                flow.Normalize();
                if (!_haveTrail)
                {
                    _trailDirection = flow;
                    _haveTrail = true;
                }
                else
                {
                    var k = 1f - Mathf.Exp(-TurnRate * Mathf.Max(0f, deltaTime));
                    _trailDirection = Vector3.Slerp(_trailDirection, flow, k).normalized;
                }
            }

            var parent = _canopy.parent;
            var restWorld = (parent != null ? parent.rotation : Quaternion.identity) * _canopyRestLocalRotation;
            if (!_haveTrail)
            {
                _canopy.rotation = restWorld;
                return;
            }
            var restAxis = restWorld * Vector3.forward;
            _canopy.rotation = Quaternion.FromToRotation(restAxis, _trailDirection) * restWorld;
        }

        private static Transform FindDeep(Transform root, string name)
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
