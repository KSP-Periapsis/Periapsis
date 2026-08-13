using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Draws orbital path lines for bodies and vessels using Unity LineRenderers.
    /// Samples Keplerian orbits at fixed intervals and projects to camera-local space.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class OrbitLineRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private SolarSystemCamera _camera;
        private BodyRenderer _bodyRenderer;

        [Header("Orbit")]
        [Tooltip("Number of sample points per orbit path.")]
        public int samplesPerOrbit = 128;

        [Tooltip("Line width for body orbits.")]
        public float bodyOrbitWidth = 0.5f;

        [Tooltip("Line width for vessel orbits.")]
        public float vesselOrbitWidth = 0.3f;

        [Tooltip("Color for body orbit lines.")]
        public Color bodyOrbitColor = new Color(0.4f, 0.6f, 1f, 0.6f);

        [Tooltip("Color for vessel orbit lines.")]
        public Color vesselOrbitColor = new Color(1f, 1f, 0.3f, 0.8f);

        [Tooltip("Alpha multiplier for dimmed orbit lines (SOI tier, non-focused bodies).")]
        public float dimmedOrbitAlpha = 0.2f;

        private readonly Dictionary<int, LineRenderer> _bodyLines = new();
        private readonly Dictionary<int, LineRenderer> _vesselLines = new();

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _camera = GetComponent<SolarSystemCamera>();
            _bodyRenderer = GetComponent<BodyRenderer>();
        }

        void LateUpdate()
        {
            if (_host?.Session?.World == null) return;
            var frame = _host.LastFrame;
            if (frame == null) return;

            var world = _host.Session.World;
            var origin = frame.CameraOriginInertial;
            var displayCache = new Dictionary<int, Vector3>();

            // Compute LOD tier independently (same pure function as BodyRenderer).
            var focusBodyId = _camera != null ? _camera.focusBodyId : -1;
            var cameraDistance = _camera != null ? _camera.distance : float.MaxValue;
            var bodyDisplayRadius = _camera != null ? _camera.FocusedBodyDisplayRadius : 0f;
            var closeMultiplier = _bodyRenderer != null ? _bodyRenderer.closeLodMultiplier : 8f;
            var soiMultiplier = _bodyRenderer != null ? _bodyRenderer.soiLodMultiplier : 15f;

            var tier = BodyRenderer.ComputeTier(cameraDistance, bodyDisplayRadius, closeMultiplier, soiMultiplier);

            UpdateBodyOrbits(world, origin, displayCache, tier, focusBodyId);
            UpdateVesselOrbits(world, origin, displayCache);
        }

        private void UpdateBodyOrbits(Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> displayCache, BodyLodTier tier, int focusBodyId)
        {
            var seen = new HashSet<int>();
            foreach (var body in world.Bodies)
            {
                if (body.Ephemeris is not BodyEphemeris eph || body.ParentId is not int parentId)
                    continue;

                seen.Add(body.Id);
                var parentBody = FindBody(world.Bodies, parentId);

                // Classify this orbit.
                var isFocusedBody = body.Id == focusBodyId;
                var isMoonOfFocused = body.ParentId == focusBodyId && focusBodyId >= 0;

                // Visibility per tier:
                //   Moon of focused: visible at Close + SOI, hidden at system
                //   Focused body:    visible at System + SOI, hidden at Close
                //   Other:           visible at System, dimmed at SOI, hidden at Close
                bool visible;
                float alphaMultiplier;
                switch (tier)
                {
                    case BodyLodTier.System:
                        visible = !isMoonOfFocused;
                        alphaMultiplier = 1f;
                        break;
                    case BodyLodTier.Soi:
                        visible = true;
                        alphaMultiplier = isFocusedBody ? dimmedOrbitAlpha : 1f;
                        break;
                    case BodyLodTier.Close:
                    default:
                        visible = true;
                        alphaMultiplier = 1f;
                        break;
                }

                var line = GetOrCreateLine(_bodyLines, body.Id, bodyOrbitWidth, bodyOrbitColor);
                line.gameObject.SetActive(visible);
                if (!visible) continue;

                // Apply alpha.
                var color = bodyOrbitColor;
                color.a *= alphaMultiplier;
                line.startColor = color;
                line.endColor = color;

                var parentIsRoot = parentBody.ParentId is null;
                var centreDisplay = DisplayScale.GetBodyDisplayPosition(parentId, world, origin, displayCache);

                SampleOrbit(line, parentBody.Mu, eph.Elements, centreDisplay, parentIsRoot,
                    world.UniversalTime, samplesPerOrbit);
            }

            RemoveStale(_bodyLines, seen);
        }

        private void UpdateVesselOrbits(Sim.World.World world, Vec3 origin, Dictionary<int, Vector3> displayCache)
        {
            var seen = new HashSet<int>();
            for (var i = 0; i < world.Vessels.Count; i++)
            {
                var entry = world.Vessels[i];
                var vessel = entry.Vessel;
                var body = FindBody(world.Bodies, vessel.DominantBodyId);

                seen.Add(i);
                var line = GetOrCreateLine(_vesselLines, i, vesselOrbitWidth, vesselOrbitColor);
                var parentIsRoot = body.ParentId is null;
                var centreDisplay = DisplayScale.GetBodyDisplayPosition(vessel.DominantBodyId, world, origin, displayCache);
                SampleOrbit(line, body.Mu, vessel.Elements, centreDisplay, parentIsRoot,
                    world.UniversalTime, samplesPerOrbit);
            }

            RemoveStale(_vesselLines, seen);
        }

        private void SampleOrbit(LineRenderer line, double mu, OrbitalElements elements,
            Vector3 centreDisplay, bool parentIsRoot, double ut, int samples,
            float? nestedOrbitRadiusOverride = null)
        {
            var positions = new Vector3[samples + 1];
            var period = TwoBody.Period(mu, elements.SemiMajorAxis);
            var sma = elements.SemiMajorAxis;

            for (var i = 0; i <= samples; i++)
            {
                var t = ut + period * i / samples;
                var state = TwoBody.StateFromElements(mu, elements, t);

                // Y/Z swap: sim inertial frame is X-Y reference plane / Z normal (standard
                // astrodynamics convention); Unity is Y-up (see DisplayScale.GetBodyDisplayPosition,
                // which applies the same swap for body positions).
                var offsetFromParent = new Vector3((float)state.Position.X, (float)state.Position.Z, (float)state.Position.Y);

                // CompressHopOffset matches BodyRenderer's own per-hop compression exactly
                // (log-compressed if the parent is the root, fixed-radius otherwise), so an
                // orbit line is always concentric with, and correctly proportioned against,
                // the body sphere it belongs to.
                positions[i] = centreDisplay + DisplayScale.CompressHopOffset(
                    offsetFromParent, parentIsRoot, sma, nestedOrbitRadiusOverride);
            }

            line.positionCount = positions.Length;
            line.SetPositions(positions);
        }

        private static LineRenderer GetOrCreateLine(Dictionary<int, LineRenderer> dict,
            int key, float width, Color color)
        {
            if (dict.TryGetValue(key, out var existing) && existing != null)
                return existing;

            var go = new GameObject($"OrbitLine_{key}");
            var lr = go.AddComponent<LineRenderer>();
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.numCapVertices = 2;

            var mat = new Material(Shader.Find("Sprites/Default"));
            mat.color = color;
            lr.material = mat;

            dict[key] = lr;
            return lr;
        }

        private static void RemoveStale(Dictionary<int, LineRenderer> dict, HashSet<int> seen)
        {
            var stale = new List<int>();
            foreach (var kv in dict)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var id in stale)
            {
                if (dict.TryGetValue(id, out var lr) && lr != null)
                    Object.Destroy(lr.gameObject);
                dict.Remove(id);
            }
        }

        private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
        {
            for (var i = 0; i < bodies.Count; i++)
                if (bodies[i].Id == id) return bodies[i];
            throw new System.InvalidOperationException($"Body id {id} not found.");
        }
    }
}
