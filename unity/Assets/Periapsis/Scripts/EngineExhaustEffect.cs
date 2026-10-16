// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Engine plume (plan 241): a flared tube drawn with the project-authored <c>Periapsis/EnginePlume</c> shader,
    /// replacing the Block 8 placeholder quad. The style (colours, diamonds) comes from the engine's propellants, the
    /// nozzle size from its maximum thrust, the length and brightness from throttle, and the spread from the ambient
    /// pressure: tight and diamond-banded in dense air, wide and faint in vacuum. Plan 277: the style, nozzle size, regimes, length, intensity,
    /// ground clip and bell exit are the shared <see cref="ExhaustRules"/>, which the Godot head's plumes call as well; this class only draws.
    /// </summary>
    /// <remarks>
    /// The plume points along the part frame's −Y, the engines' thrust axis in every engine (docs/18 §10.9), not along
    /// the thrust transform's own rotation, whose composition docs/18 §10.6 leaves open. It is parented to the thrust
    /// transform for position, so it follows gimbal and floating-origin shifts with the part.
    /// </remarks>
    public class EngineExhaustEffect : MonoBehaviour
    {
        /// <summary>Plumes currently drawn (enabled), for the smoke emitters (plan 242).</summary>
        public static readonly System.Collections.Generic.List<EngineExhaustEffect> Active =
            new System.Collections.Generic.List<EngineExhaustEffect>();

        /// <summary>
        /// Plan 254: the other nozzles of the same engine. The renderer updates only the part's first plume; it passes
        /// every update on to these.
        /// </summary>
        public readonly System.Collections.Generic.List<EngineExhaustEffect> Siblings =
            new System.Collections.Generic.List<EngineExhaustEffect>();

        /// <summary>Plume style (plan 242 reads it for the smoke amount).</summary>
        public PlumeStyle Style => _style;

        /// <summary>Throttle of the last <see cref="UpdateEffect"/>, 0..1.</summary>
        public float LastThrottle { get; private set; }

        /// <summary>Ambient pressure of the last <see cref="UpdateEffect"/>, atm.</summary>
        public float LastPressureAtm { get; private set; }

        /// <summary>World position of the bell exit (where the plume starts).</summary>
        public Vector3 ExitWorldPosition => _visual != null ? _visual.position : transform.position;

        /// <summary>World direction the exhaust leaves in.</summary>
        public Vector3 ExhaustWorldDirection => _visual != null ? -_visual.up : Vector3.down;

        /// <summary>Plume length in metres from the last update.</summary>
        public float LastLengthMetres { get; private set; }

        /// <summary>Nozzle (bell exit) radius in metres.</summary>
        public float NozzleRadiusMetres => _nozzleRadius;

        private void OnEnable() { if (!Active.Contains(this)) Active.Add(this); }

        private void OnDisable() { Active.Remove(this); }

        private const int Segments = 24;
        private const int Rings = 60; // enough for the rounded sea-level cells between diamonds (plan 251)
        private static Mesh _sharedTube;

        private Transform _visual;
        private Transform _partRoot;
        private Material _material;
        private PlumeStyle _style;
        private float _nozzleRadius;
        private Transform _thrust;
        private float _exitOffset; // metres from the thrust transform to the bell exit, along the thrust axis

        /// <summary>
        /// Creates a plume under <paramref name="thrustTransform"/>. <paramref name="partRoot"/> supplies the thrust axis
        /// (its −Y). <paramref name="maxThrustNewtons"/> sizes the nozzle.
        /// </summary>
        public static EngineExhaustEffect Create(Transform thrustTransform, Transform partRoot, PlumeStyle style,
            double maxThrustNewtons)
        {
            if (thrustTransform == null)
                return null;
            var shader = Shader.Find("Periapsis/EnginePlume");
            if (shader == null)
                return null;

            var go = new GameObject("EnginePlume");
            go.transform.SetParent(thrustTransform, false);
            go.transform.localPosition = Vector3.zero;
            go.AddComponent<MeshFilter>().sharedMesh = SharedTube;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var material = new Material(shader);
            renderer.sharedMaterial = material;

            var effect = go.AddComponent<EngineExhaustEffect>();
            effect._visual = go.transform;
            effect._partRoot = partRoot != null ? partRoot : thrustTransform;
            effect._material = material;
            effect._style = style;
            // Nozzle radius from the thrust one nozzle makes (shared rule): 0.3 m at 200 kN, growing with the square root.
            effect._nozzleRadius = (float)ExhaustRules.NozzleRadiusMetres(maxThrustNewtons);
            effect._thrust = thrustTransform;
            // Start the plume at the bell exit, as wide as the bell, when the model shows one (owner review: plumes
            // starting at the thrust transform, deep inside a bell, cut through its sides).
            if (TryMeasureBellExit(effect._partRoot, thrustTransform, effect._nozzleRadius, out var exitOffset, out var exitRadius))
            {
                effect._exitOffset = exitOffset;
                effect._nozzleRadius = exitRadius;
            }
            ApplyStyle(material, style);
            go.SetActive(false);
            return effect;
        }

        /// <summary>
        /// Updates the plume for this frame. <paramref name="ambientPressureAtm"/> is the static pressure at the vessel,
        /// in standard atmospheres (0 in vacuum).
        /// </summary>
        public void UpdateEffect(float throttle, bool isFiring, double ambientPressureAtm)
        {
            foreach (var sibling in Siblings)
                if (sibling != null) sibling.UpdateEffect(throttle, isFiring, ambientPressureAtm);
            if (_visual == null)
                return;
            // Plan 277: the regime, length, brightness and diamonds come from the shared rule; the ground clip shortens the length.
            var par = ExhaustRules.Evaluate(_style, _nozzleRadius, throttle, isFiring, ambientPressureAtm);
            var on = par.Visible;
            if (_visual.gameObject.activeSelf != on)
                _visual.gameObject.SetActive(on);
            if (!on)
                return;

            // Thrust axis: the part frame's -Y, in the thrust transform's local frame. The tube is authored along -Y.
            var worldDown = _partRoot.TransformDirection(Vector3.down);
            _visual.rotation = Quaternion.FromToRotation(Vector3.down, worldDown);
            _visual.position = _thrust.position + worldDown * (_exitOffset * _partRoot.lossyScale.y);

            var p = (float)par.PressureAtm;
            var spread = (float)par.Spread;
            // Plan 255: stop at the ground. The first hit along the exhaust that is not part of any vessel (terrain, the pad,
            // buildings) shortens the plume; the launch cloud spreads the smoke there.
            var length = (float)ExhaustRules.ClipToGround(par.LengthMetres, _nozzleRadius, GroundDistanceMetres((float)par.LengthMetres));
            var r = _nozzleRadius;
            LastThrottle = throttle;
            LastPressureAtm = p;
            LastLengthMetres = length;
            // Sizes are metres in the part frame (the part model is authored in metres); convert through the parent's
            // world scale so display scaling and any model scale on the thrust transform cancel out.
            var metre = _partRoot.lossyScale;
            var lossy = _visual.parent != null ? _visual.parent.lossyScale : Vector3.one;
            var toLocal = new Vector3(metre.x * SafeInverse(lossy.x), metre.y * SafeInverse(lossy.y), metre.z * SafeInverse(lossy.z));
            _visual.localScale = Vector3.Scale(new Vector3(r, length, r), toLocal);
            _material.SetFloat(SpreadId, spread);

            _material.SetFloat(IntensityId, (float)(par.Intensity * ExhaustRules.Flicker(Time.time)));
            _material.SetFloat(DiamondsId, (float)par.DiamondStrength);
        }

        private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
        private static readonly int DiamondsId = Shader.PropertyToID("_Diamonds");
        private static readonly int SpreadId = Shader.PropertyToID("_Spread");

        /// <summary>
        /// Measures the engine bell's exit below <paramref name="thrust"/>, in part-frame metres: how far down the axis the
        /// model's lowest vertex near the axis sits, and the widest of the vertices in the bottom quarter of that span.
        /// Vertices further from the axis than twice the thrust-based radius (at least 0.6 m: tanks, fairings, a twin's other nozzle) are ignored. False when no
        /// model vertex lies below the thrust transform.
        /// </summary>
        private static bool TryMeasureBellExit(Transform partRoot, Transform thrust, float thrustRadius, out float exitOffset, out float exitRadius)
        {
            exitOffset = 0f;
            exitRadius = 0f;
            var axisOrigin = partRoot.InverseTransformPoint(thrust.position);
            // Every model vertex as (distance below the thrust transform along the exhaust axis, distance from the axis), in part-frame units;
            // the shared rule picks the bell exit from them.
            var vertices = new System.Collections.Generic.List<(double Below, double Lateral)>();
            foreach (var filter in partRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<EngineExhaustEffect>() != null) continue;
                if (!filter.sharedMesh.isReadable) continue;
                var toPart = partRoot.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var v in filter.sharedMesh.vertices)
                {
                    var q = toPart.MultiplyPoint3x4(v) - axisOrigin;
                    vertices.Add((-q.y, new Vector2(q.x, q.z).magnitude));
                }
            }
            if (!ExhaustRules.TryMeasureBellExit(vertices, thrustRadius, out var offset, out var radius))
                return false;
            exitOffset = (float)offset;
            exitRadius = (float)radius;
            return true;
        }

        /// <summary>
        /// Metres from the bell exit to the first non-vessel, non-trigger collider along the exhaust, or infinity when none lies within <paramref name="max"/>.
        /// A trigger volume (the pad's <c>PadFXReceiver</c> box, 2.4 cm under the deck marker) is not ground: the ray used to stop at it (plan 301), 1.3 m under
        /// the six small engines, while the Godot head, whose collision world holds no trigger, ran 6.3 m to the deck.
        /// </summary>
        private float GroundDistanceMetres(float max)
        {
            var metre = Mathf.Max(_partRoot.lossyScale.y, 1e-9f);
            var origin = _thrust.position + _partRoot.TransformDirection(Vector3.down) * (_exitOffset * metre);
            var dir = _partRoot.TransformDirection(Vector3.down).normalized;
            var hits = Physics.RaycastAll(origin, dir, max * metre, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            var best = float.PositiveInfinity;
            foreach (var hit in hits)
            {
                if (IsUnderVessel(hit.collider.transform)) continue;
                best = Mathf.Min(best, hit.distance / metre);
            }
            return best;
        }

        private static bool IsUnderVessel(Transform t)
        {
            for (; t != null; t = t.parent)
                if (t.name.StartsWith("Vessel_", System.StringComparison.Ordinal)) return true;
            return false;
        }

        private static float SafeInverse(float v) => Mathf.Abs(v) > 1e-9f ? 1f / v : 1f;

        private static void ApplyStyle(Material m, PlumeStyle style)
        {
            var (core, edge) = ExhaustRules.Colours(style);
            m.SetColor("_CoreColor", new Color((float)core.R, (float)core.G, (float)core.B));
            m.SetColor("_EdgeColor", new Color((float)edge.R, (float)edge.G, (float)edge.B));
        }

        /// <summary>
        /// A unit tube along −Y: radius 1 at y = 0 (the nozzle), y = −1 at the tail. The shader widens it towards the
        /// tail by <c>_Spread</c>. UV: x around, y along (0 nozzle, 1 tail).
        /// </summary>
        private static Mesh SharedTube
        {
            get
            {
                if (_sharedTube != null)
                    return _sharedTube;
                var verts = new Vector3[(Segments + 1) * (Rings + 1)];
                var normals = new Vector3[verts.Length];
                var uvs = new Vector2[verts.Length];
                for (var ring = 0; ring <= Rings; ring++)
                {
                    var t = (float)ring / Rings;
                    for (var s = 0; s <= Segments; s++)
                    {
                        var a = s * Mathf.PI * 2f / Segments;
                        var i = ring * (Segments + 1) + s;
                        verts[i] = new Vector3(Mathf.Cos(a), -t, Mathf.Sin(a));
                        normals[i] = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        uvs[i] = new Vector2((float)s / Segments, t);
                    }
                }
                var tris = new int[Segments * Rings * 6];
                var k = 0;
                for (var ring = 0; ring < Rings; ring++)
                for (var s = 0; s < Segments; s++)
                {
                    var a0 = ring * (Segments + 1) + s;
                    var b0 = a0 + Segments + 1;
                    tris[k++] = a0; tris[k++] = b0; tris[k++] = a0 + 1;
                    tris[k++] = a0 + 1; tris[k++] = b0; tris[k++] = b0 + 1;
                }
                _sharedTube = new Mesh { name = "EnginePlumeTube", vertices = verts, normals = normals, uv = uvs, triangles = tris };
                _sharedTube.bounds = new Bounds(new Vector3(0f, -0.5f, 0f), new Vector3(10f, 1.2f, 10f));
                return _sharedTube;
            }
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }

        /// <summary>Plume style from the engine module's propellants (plan 241; the rule is shared, plan 277).</summary>
        public static PlumeStyle GetPlumeStyle(Periapsis.Data.Parts.PartDefinition partDef) => ExhaustRules.StyleOf(partDef);
    }
}
