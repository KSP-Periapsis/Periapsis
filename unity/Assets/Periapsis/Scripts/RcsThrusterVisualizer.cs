// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 029 Block 8: visualizes RCS thruster firing with small smoke puffs.
    /// Shows brief, fading effects at each firing thruster's position, oriented along its thrust direction.
    /// Uses pooled LineRenderers with the Periapsis/DebugMarker shader for visibility through geometry.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [RequireComponent(typeof(PartVesselRenderer))]
    [DefaultExecutionOrder(20)]
    public class RcsThrusterVisualizer : MonoBehaviour
    {
        /// <summary>
        /// Duration of each smoke puff in seconds before it fully fades.
        /// </summary>
        [SerializeField]
        private float puffDuration = 0.3f;

        /// <summary>
        /// Length of the line segment representing the smoke puff, in metres.
        /// </summary>
        [SerializeField]
        private float puffLength = 0.5f;

        /// <summary>
        /// Width of the line segment, in display metres.
        /// </summary>
        [SerializeField]
        private float lineWidth = 0.15f;

        /// <summary>
        /// Colour of the smoke puffs. Cyan for visibility against most backgrounds.
        /// </summary>
        [SerializeField]
        private Color puffColor = new Color(0.5f, 1.0f, 1.0f, 1.0f);

        /// <summary>
        /// Draw puffs through solid part geometry (ZTest Always).
        /// On by default: RCS thrusters are often buried inside the vessel structure.
        /// </summary>
        [SerializeField]
        private bool drawThroughGeometry = true;

        private DemoFreePlayHost _host;
        private PartVesselRenderer _vesselRenderer;

        /// <summary>
        /// Pool of active smoke puffs. Each puff tracks its age and associated thruster.
        /// </summary>
        private readonly List<SmokePuff> _activePuffs = new List<SmokePuff>();

        /// <summary>
        /// Pool of inactive (recycled) smoke puffs to avoid per-frame allocation.
        /// </summary>
        private readonly Stack<SmokePuff> _puffPool = new Stack<SmokePuff>();

        /// <summary>
        /// Template material for smoke puffs. Individual puffs get their own instance
        /// because the DebugMarker shader ignores vertex colour — fade must go through
        /// the material's _Color.
        /// </summary>
        private Material _puffMaterialTemplate;

        private void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _vesselRenderer = GetComponent<PartVesselRenderer>();
            CreatePuffMaterial();
        }

        private bool _loggedStartup;
        private bool _loggedFiring;

        private void LateUpdate()
        {
            if (_host == null || _vesselRenderer == null) return;

            var session = _host.Session;
            if (session == null) return;

            // Get the firing thrusters arrays from the session
            var translationFiring = session.LastRcsTranslationFiringThrusters;
            var torqueFiring = session.LastRcsTorqueFiringThrusters;

            // Get the thruster list from the session
            var thrusters = session.LastRcsThrusters;

            if (!_loggedStartup)
            {
                Debug.Log($"[RcsViz] thrusters={thrusters?.Count ?? -1} " +
                    $"trans={translationFiring?.Length ?? -1} " +
                    $"torque={torqueFiring?.Length ?? -1}");
                _loggedStartup = true;
            }

            if (thrusters == null || thrusters.Count == 0)
            {
                FadeOutAllPuffs();
                return;
            }

            // Get the vessel root transform for the primary vessel
            var vesselRoot = _vesselRenderer.GetVesselRootTransform(0);
            if (vesselRoot == null)
            {
                FadeOutAllPuffs();
                return;
            }

            // Combine firing arrays (take max per thruster)
            var combinedFiring = CombineFiringArrays(translationFiring, torqueFiring, thrusters.Count);

            // Spawn or update puffs for firing thrusters
            for (int i = 0; i < thrusters.Count; i++)
            {
                var duty = combinedFiring[i];
                if (duty <= 0.001f) continue; // Not firing

                var thruster = thrusters[i];
                var thrusterPos = thruster.ComRelativePosition;
                var thrusterDir = thruster.Direction;

                if (!_loggedFiring)
                {
                    Debug.Log($"[RcsViz] puff i={i} duty={duty:F3} pos=({thrusterPos.X:F2},{thrusterPos.Y:F2},{thrusterPos.Z:F2}) dir=({thrusterDir.X:F2},{thrusterDir.Y:F2},{thrusterDir.Z:F2})");
                    _loggedFiring = true;
                }

                // Convert sim coordinates (right-handed, Y-up) to Unity coordinates (left-handed, Z-forward)
                // The vessel root transform already handles the vessel's world position and orientation,
                // so we just need to convert the body-frame thruster positions/directions to Unity local space.
                var localPos = SimToUnityPosition(thrusterPos);
                var localDir = SimToUnityDirection(thrusterDir);

                // Handle zero direction (omnidirectional fallback) — use a default direction
                if (localDir.sqrMagnitude < 0.001f)
                {
                    localDir = Vector3.up; // Fallback direction
                }

                // Find or create a puff for this thruster
                var puff = FindPuffForThruster(i);
                if (puff == null)
                {
                    puff = AcquirePuff(vesselRoot);
                    puff.ThrusterIndex = i;
                    puff.GameObject.SetActive(true);
                    _activePuffs.Add(puff);
                }

                // Update puff position, direction, and reset its age
                puff.Age = 0f;
                puff.Duty = (float)duty;
                UpdatePuffTransform(puff, vesselRoot, localPos, localDir);
            }

            // Age and fade all active puffs
            UpdateActivePuffs();
        }

        /// <summary>
        /// Convert sim body-frame position to Unity vessel-local space.
        /// Per PartVesselRenderer convention: (X, Y, Z) directly, no swap.
        /// The vessel root's local space IS the sim body frame.
        /// </summary>
        private Vector3 SimToUnityPosition(Periapsis.Sim.Math.Vec3 simPos)
        {
            return new Vector3((float)simPos.X, (float)simPos.Y, (float)simPos.Z);
        }

        /// <summary>
        /// Convert sim body-frame direction to Unity vessel-local direction.
        /// Same convention as positions: direct mapping, no axis swap.
        /// </summary>
        private Vector3 SimToUnityDirection(Periapsis.Sim.Math.Vec3 simDir)
        {
            return new Vector3((float)simDir.X, (float)simDir.Y, (float)simDir.Z);
        }

        /// <summary>
        /// Combine translation and torque firing arrays, taking the max per thruster.
        /// Handles null arrays and length mismatches gracefully.
        /// </summary>
        private double[] CombineFiringArrays(double[]? translation, double[]? torque, int thrusterCount)
        {
            var combined = new double[thrusterCount];

            for (int i = 0; i < thrusterCount; i++)
            {
                var trans = (translation != null && i < translation.Length) ? translation[i] : 0.0;
                var torq = (torque != null && i < torque.Length) ? torque[i] : 0.0;
                combined[i] = System.Math.Max(trans, torq);
            }

            return combined;
        }

        /// <summary>
        /// Find an active puff associated with the given thruster index.
        /// </summary>
        private SmokePuff FindPuffForThruster(int thrusterIndex)
        {
            for (int i = 0; i < _activePuffs.Count; i++)
            {
                if (_activePuffs[i].ThrusterIndex == thrusterIndex)
                    return _activePuffs[i];
            }
            return null;
        }

        /// <summary>
        /// Acquire a puff from the pool or create a new one.
        /// </summary>
        private SmokePuff AcquirePuff(Transform vesselRoot)
        {
            if (_puffPool.Count > 0)
            {
                var pooled = _puffPool.Pop();
                pooled.GameObject.transform.SetParent(vesselRoot, false);
                return pooled;
            }

            // Create a new puff with its own material instance (DebugMarker ignores
            // vertex colour, so each puff needs an independent material for alpha fade).
            var go = new GameObject("RcsSmokePuff");
            go.transform.SetParent(vesselRoot, false);

            var puffMat = new Material(_puffMaterialTemplate);

            var lineRenderer = go.AddComponent<LineRenderer>();
            lineRenderer.useWorldSpace = false;
            lineRenderer.startWidth = lineWidth;
            lineRenderer.endWidth = lineWidth;
            lineRenderer.positionCount = 2;
            lineRenderer.material = puffMat;

            var puff = new SmokePuff
            {
                GameObject = go,
                LineRenderer = lineRenderer,
                Material = puffMat,
                ThrusterIndex = -1,
                Age = 0f,
                Duty = 0f
            };

            return puff;
        }

        /// <summary>
        /// Update the transform of a puff to position it at the thruster location,
        /// oriented along the thrust direction.
        /// </summary>
        /// <summary>
        /// Plan 150 harness readout: each live puff's thruster index, age, and its start and end in world space.
        /// </summary>
        public string DescribePuffs()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append($"active puffs {_activePuffs.Count}");
            foreach (var p in _activePuffs)
            {
                if (p.LineRenderer == null) continue;
                var t = p.LineRenderer.transform;
                var a = t.TransformPoint(p.LineRenderer.GetPosition(0));
                var b = t.TransformPoint(p.LineRenderer.GetPosition(1));
                sb.AppendLine();
                sb.Append($"  [{p.ThrusterIndex}] age {p.Age:F2} s duty {p.Duty:F2} start {a} end {b}");
            }
            return sb.ToString();
        }

        private void UpdatePuffTransform(SmokePuff puff, Transform vesselRoot, Vector3 localPos, Vector3 localDir)
        {
            if (puff.LineRenderer == null) return;

            // Normalize direction
            if (localDir.sqrMagnitude > 0.001f)
            {
                localDir.Normalize();
            }
            else
            {
                localDir = Vector3.up;
            }

            // Plan 150: the direction is where the nozzle PUSHES the craft (RcsThruster.Direction); the exhaust leaves
            // the other way. Drawn along the push, every puff pointed back into the craft.
            var startPos = localPos;
            var endPos = localPos - localDir * puffLength;

            puff.LineRenderer.SetPosition(0, startPos);
            puff.LineRenderer.SetPosition(1, endPos);
        }

        /// <summary>
        /// Age all active puffs and fade them out. Remove puffs that have exceeded their duration.
        /// </summary>
        private void UpdateActivePuffs()
        {
            for (int i = _activePuffs.Count - 1; i >= 0; i--)
            {
                var puff = _activePuffs[i];
                puff.Age += Time.deltaTime;

                if (puff.Age >= puffDuration)
                {
                    puff.GameObject.SetActive(false);
                    _puffPool.Push(puff);
                    _activePuffs.RemoveAt(i);
                }
                else
                {
                    // DebugMarker ignores vertex colour — fade via the material's _Color.
                    var alpha = 1.0f - (puff.Age / puffDuration);
                    puff.Material.color = new Color(puffColor.r, puffColor.g, puffColor.b, alpha);
                }
            }
        }

        /// <summary>
        /// Fade out all active puffs (called when there are no thrusters or no firing).
        /// </summary>
        private void FadeOutAllPuffs()
        {
            for (int i = _activePuffs.Count - 1; i >= 0; i--)
            {
                var puff = _activePuffs[i];
                puff.Age += Time.deltaTime;

                if (puff.Age >= puffDuration)
                {
                    puff.GameObject.SetActive(false);
                    _puffPool.Push(puff);
                    _activePuffs.RemoveAt(i);
                }
                else
                {
                    var alpha = 1.0f - (puff.Age / puffDuration);
                    puff.Material.color = new Color(puffColor.r, puffColor.g, puffColor.b, alpha);
                }
            }
        }

        /// <summary>
        /// Create the material used for all smoke puffs. Uses the Periapsis/DebugMarker shader
        /// for visibility through geometry (ZWrite Off, ZTest Always).
        /// </summary>
        private void CreatePuffMaterial()
        {
            var shader = Shader.Find("Periapsis/DebugMarker");
            if (shader == null)
            {
                Debug.LogWarning("[RcsThrusterVisualizer] Periapsis/DebugMarker shader not found, falling back to Standard");
                shader = Shader.Find("Standard");
            }

            _puffMaterialTemplate = new Material(shader);
            _puffMaterialTemplate.color = puffColor;

            if (drawThroughGeometry)
            {
                _puffMaterialTemplate.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
                _puffMaterialTemplate.SetInt("_ZWrite", 0);
            }
        }

        private void OnDestroy()
        {
            foreach (var puff in _activePuffs)
            {
                if (puff.Material != null) Destroy(puff.Material);
                if (puff.GameObject != null) Destroy(puff.GameObject);
            }
            _activePuffs.Clear();

            foreach (var puff in _puffPool)
            {
                if (puff.Material != null) Destroy(puff.Material);
                if (puff.GameObject != null) Destroy(puff.GameObject);
            }
            _puffPool.Clear();

            if (_puffMaterialTemplate != null)
            {
                Destroy(_puffMaterialTemplate);
            }
        }

        /// <summary>
        /// Internal representation of a single smoke puff effect.
        /// </summary>
        private class SmokePuff
        {
            public GameObject GameObject;
            public LineRenderer LineRenderer;
            public Material Material;
            public int ThrusterIndex;
            public float Age;
            public float Duty;
        }
    }
}
