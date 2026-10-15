// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Engine plume (plan 241): a flared tube drawn with the project-authored <c>Periapsis/EnginePlume</c> shader,
    /// replacing the Block 8 placeholder quad. The style (colours, diamonds) comes from the engine's propellants, the
    /// nozzle size from its maximum thrust, the length and brightness from throttle, and the spread from the ambient
    /// pressure: tight and diamond-banded in dense air, wide and faint in vacuum.
    /// </summary>
    /// <remarks>
    /// The plume points along the part frame's −Y, the engines' thrust axis in every engine (docs/18 §10.9), not along
    /// the thrust transform's own rotation, whose composition docs/18 §10.6 leaves open. It is parented to the thrust
    /// transform for position, so it follows gimbal and floating-origin shifts with the part.
    /// </remarks>
    public class EngineExhaustEffect : MonoBehaviour
    {
        /// <summary>Plume look per propellant family. Project choices (plan 241).</summary>
        public enum PlumeStyle
        {
            /// <summary>Liquid fuel and oxidizer: orange edge, pale core, shock diamonds at sea level.</summary>
            LiquidFuelOxidizer,
            /// <summary>Solid fuel: dense yellow-white, no diamonds.</summary>
            Solid,
            /// <summary>Liquid fuel alone (a nuclear-thermal engine): pale blue-white.</summary>
            LiquidFuelOnly,
            /// <summary>Xenon (an ion engine): thin, faint blue.</summary>
            Ion,
            /// <summary>Monopropellant: faint white.</summary>
            Monopropellant,
            /// <summary>Air-breathing (intake air): a faint heat shimmer.</summary>
            AirBreathing,
        }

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

        /// <summary>Ambient pressure, atm, at which the plume is a straight column (no diamonds, no bloom). Project choice.</summary>
        private const float StraightPressureAtm = 0.3f;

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
            // Nozzle radius from thrust, metres: about 0.3 m at 200 kN, growing with the square root (thrust goes with
            // nozzle area). Project choice.
            var kN = Mathf.Max(0.1f, (float)(maxThrustNewtons / 1000.0));
            effect._nozzleRadius = Mathf.Clamp(0.3f * Mathf.Sqrt(kN / 200f), 0.05f, 1.5f);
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
            var on = isFiring && throttle > 0.001f;
            if (_visual.gameObject.activeSelf != on)
                _visual.gameObject.SetActive(on);
            if (!on)
                return;

            // Thrust axis: the part frame's −Y, in the thrust transform's local frame. The tube is authored along −Y.
            var worldDown = _partRoot.TransformDirection(Vector3.down);
            _visual.rotation = Quaternion.FromToRotation(Vector3.down, worldDown);
            _visual.position = _thrust.position + worldDown * (_exitOffset * _partRoot.lossyScale.y);

            // Dense air squeezes the plume; vacuum lets it fan out. 0 = vacuum, 1 = sea level and above.
            var p = Mathf.Clamp01((float)ambientPressureAtm);
            // Three regimes (owner review, plan 251): at sea level the exhaust is under-expanded, so it forms shock
            // diamonds with rounded cells between them; around StraightPressureAtm it leaves the bell as a straight
            // column with no diamonds; below that it blooms outward, widest in vacuum.
            var spread = Mathf.Lerp(3.5f, 1.08f, Mathf.SmoothStep(0f, 1f, p / StraightPressureAtm)); // tail / nozzle radius
            var diamondPressure = Mathf.SmoothStep(0f, 1f, (p - StraightPressureAtm) / (1f - StraightPressureAtm));
            var length = Mathf.Lerp(18f, 24f, p) * _nozzleRadius * (0.4f + 0.6f * throttle);
            // Plan 255: stop at the ground. The first hit along the exhaust that is not part of any vessel (terrain, the pad,
            // buildings) shortens the plume; the launch cloud spreads the smoke there.
            length = Mathf.Min(length, GroundDistanceMetres(length));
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

            var flicker = 1f + 0.04f * Mathf.Sin(Time.time * 37f) + 0.03f * Mathf.Sin(Time.time * 23f);
            var vacuumFade = Mathf.Lerp(2.2f, 1f, Mathf.Sqrt(p)); // the wide vacuum bloom spreads the same light: brighten it to read against space
            _material.SetFloat(IntensityId, BaseIntensity(_style) * throttle * flicker * vacuumFade);
            _material.SetFloat(DiamondsId, DiamondStrength(_style) * diamondPressure);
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
            var reach = Mathf.Max(0.6f, 2f * thrustRadius);
            var points = new System.Collections.Generic.List<Vector3>();
            foreach (var filter in partRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null || filter.GetComponent<EngineExhaustEffect>() != null) continue;
                if (!filter.sharedMesh.isReadable) continue;
                var toPart = partRoot.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                foreach (var v in filter.sharedMesh.vertices)
                {
                    var q = toPart.MultiplyPoint3x4(v) - axisOrigin;
                    if (q.y >= 0f) continue;
                    if (new Vector2(q.x, q.z).magnitude > reach) continue;
                    points.Add(q);
                }
            }
            if (points.Count == 0) return false;
            var minY = 0f;
            foreach (var q in points) minY = Mathf.Min(minY, q.y);
            if (minY > -0.01f) return false;
            var band = minY * 0.75f;
            foreach (var q in points)
                if (q.y <= band) exitRadius = Mathf.Max(exitRadius, new Vector2(q.x, q.z).magnitude);
            if (exitRadius < 0.02f) return false;
            exitOffset = -minY;
            exitRadius *= 0.9f; // just inside the lip
            return true;
        }

        /// <summary>Metres from the bell exit to the first non-vessel collider along the exhaust, or <paramref name="max"/>.</summary>
        private float GroundDistanceMetres(float max)
        {
            var metre = Mathf.Max(_partRoot.lossyScale.y, 1e-9f);
            var origin = _thrust.position + _partRoot.TransformDirection(Vector3.down) * (_exitOffset * metre);
            var dir = _partRoot.TransformDirection(Vector3.down).normalized;
            var hits = Physics.RaycastAll(origin, dir, max * metre);
            var best = max;
            foreach (var hit in hits)
            {
                if (IsUnderVessel(hit.collider.transform)) continue;
                best = Mathf.Min(best, hit.distance / metre);
            }
            // Keep a short stub so the plume never vanishes into the pad.
            return Mathf.Max(best, 2f * _nozzleRadius);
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
            Color core, edge;
            switch (style)
            {
                case PlumeStyle.Solid: core = new Color(1f, 0.95f, 0.8f); edge = new Color(1f, 0.6f, 0.2f); break;
                case PlumeStyle.LiquidFuelOnly: core = new Color(0.85f, 0.92f, 1f); edge = new Color(0.4f, 0.6f, 1f); break;
                case PlumeStyle.Ion: core = new Color(0.6f, 0.8f, 1f); edge = new Color(0.15f, 0.35f, 1f); break;
                case PlumeStyle.Monopropellant: core = new Color(0.95f, 0.95f, 1f); edge = new Color(0.6f, 0.65f, 0.7f); break;
                case PlumeStyle.AirBreathing: core = new Color(1f, 0.8f, 0.6f); edge = new Color(0.5f, 0.3f, 0.2f); break;
                default: core = new Color(1f, 0.85f, 0.6f); edge = new Color(1f, 0.45f, 0.12f); break;
            }
            m.SetColor("_CoreColor", core);
            m.SetColor("_EdgeColor", edge);
        }

        private static float BaseIntensity(PlumeStyle style)
        {
            switch (style)
            {
                case PlumeStyle.Solid: return 0.5f;
                case PlumeStyle.Ion: return 0.5f;
                case PlumeStyle.Monopropellant: return 0.35f;
                case PlumeStyle.AirBreathing: return 0.25f;
                default: return 0.22f;
            }
        }

        private static float DiamondStrength(PlumeStyle style)
            => style == PlumeStyle.LiquidFuelOxidizer || style == PlumeStyle.LiquidFuelOnly ? 1.5f : 0f;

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

        /// <summary>
        /// Plume style from the engine module's propellants (plan 241). Reads the first <c>ModuleEngines</c> or
        /// <c>ModuleEnginesFX</c> module's <c>PROPELLANT</c> names; names are data literals the config defines.
        /// </summary>
        public static PlumeStyle GetPlumeStyle(Periapsis.Data.Parts.PartDefinition partDef)
        {
            if (partDef == null)
                return PlumeStyle.LiquidFuelOxidizer;
            foreach (var child in partDef.SourceNode.Nodes)
            {
                if (child.Name != "MODULE")
                    continue;
                var names = child.GetValues("name");
                if (names.Count == 0)
                    continue;
                var moduleName = names[0].Trim();
                if (moduleName != "ModuleEngines" && moduleName != "ModuleEnginesFX")
                    continue;
                bool lf = false, ox = false, solid = false, xenon = false, mono = false, air = false;
                foreach (var prop in child.Nodes)
                {
                    if (prop.Name != "PROPELLANT")
                        continue;
                    var pn = prop.GetValues("name");
                    if (pn.Count == 0)
                        continue;
                    switch (pn[0].Trim())
                    {
                        case "LiquidFuel": lf = true; break;
                        case "Oxidizer": ox = true; break;
                        case "SolidFuel": solid = true; break;
                        case "XenonGas": xenon = true; break;
                        case "MonoPropellant": mono = true; break;
                        case "IntakeAir": air = true; break;
                    }
                }
                if (solid) return PlumeStyle.Solid;
                if (xenon) return PlumeStyle.Ion;
                if (air) return PlumeStyle.AirBreathing;
                if (mono) return PlumeStyle.Monopropellant;
                if (lf && !ox) return PlumeStyle.LiquidFuelOnly;
                return PlumeStyle.LiquidFuelOxidizer;
            }
            return PlumeStyle.LiquidFuelOxidizer;
        }
    }
}
