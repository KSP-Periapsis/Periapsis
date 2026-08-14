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

        [Tooltip("Screen-space width of body orbit lines in pixels when viewed normally. Scales automatically with distance.")]
        public float bodyOrbitWidth = 2f;

        [Tooltip("Screen-space width of vessel orbit lines in pixels when viewed normally. Scales automatically with distance.")]
        public float vesselOrbitWidth = 1.5f;

        [Tooltip("Color for body orbit lines.")]
        public Color bodyOrbitColor = new Color(0.4f, 0.6f, 1f, 0.6f);

        [Tooltip("Color for vessel orbit lines.")]
        public Color vesselOrbitColor = new Color(1f, 1f, 0.3f, 0.8f);

        [Tooltip("Alpha multiplier for dimmed orbit lines (SOI tier, non-focused bodies).")]
        public float dimmedOrbitAlpha = 0.2f;

        // BodyRenderer reference to read maxExaggerationDistance.
        private BodyRenderer _bodyRenderer;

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

            UpdateBodyOrbits(world, origin, displayCache, tier, focusBodyId, cameraDistance);
            UpdateVesselOrbits(world, origin, displayCache, cameraDistance);
        }

        private void UpdateBodyOrbits(Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> displayCache, BodyLodTier tier, int focusBodyId, float cameraDistance)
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
                
                // Check if this is a moon orbit (parent is NOT the Sun/body 1).
                bool isMoonOrbit = parentId != 1;

                // Visibility rules:
                //   Moon orbits:     hidden beyond 120 units
                //   Planet orbits:   hidden when very close, always visible otherwise
                bool visible;
                float alphaMultiplier = 1f;  // default for Close tier
                
                if (isMoonOrbit && cameraDistance > 120f)
                {
                    visible = false;
                    alphaMultiplier = 1f;
                }
                else
                {
                    switch (tier)
                    {
                        case BodyLodTier.System:
                            visible = true;
                            alphaMultiplier = 1f;
                            break;
                        case BodyLodTier.Soi:
                            visible = !isMoonOfFocused || isFocusedBody;
                            alphaMultiplier = isFocusedBody ? dimmedOrbitAlpha : 1f;
                            break;
                        case BodyLodTier.Close:
                        default:
                            visible = false;
                            alphaMultiplier = 1f;
                            break;
                    }
                }

                var line = GetOrCreateLine(_bodyLines, body.Id, bodyOrbitWidth, bodyOrbitColor);
                line.gameObject.SetActive(visible);
                if (!visible) continue;

                // Scale line width inversely with distance so visual thickness stays
                // ~constant on screen. Capped at maxExaggerationDistance to prevent
                // lines from getting absurdly thick at extreme zoom-out.
                var effectiveDist = Mathf.Min(cameraDistance, _bodyRenderer?.maxExaggerationDistance ?? 3000f);
                var lineWorldWidth = bodyOrbitWidth * 2f * effectiveDist / 100f;
                line.startWidth = lineWorldWidth;
                line.endWidth = lineWorldWidth;

                // Apply alpha tint via OrbitLine shader.
                var colour = bodyOrbitColor;
                colour.a *= alphaMultiplier;
                line.material.SetColor("_Color", colour);

                var centreDisplay = DisplayScale.GetBodyDisplayPosition(
                    parentId, world, origin, displayCache);

                SampleOrbit(line, parentBody.Mu, eph.Elements, centreDisplay,
                    world.UniversalTime, samplesPerOrbit);
            }

            RemoveStale(_bodyLines, seen);
        }

        private void UpdateVesselOrbits(Sim.World.World world, Vec3 origin, Dictionary<int, Vector3> displayCache, float cameraDistance)
        {
            var seen = new HashSet<int>();
            for (var i = 0; i < world.Vessels.Count; i++)
            {
                var entry = world.Vessels[i];
                var vessel = entry.Vessel;
                var body = FindBody(world.Bodies, vessel.DominantBodyId);

                // Visibility per classification:
                //   Sun-orbit vessels: always visible (like planet orbits)
                //   Planet-orbit vessels: hidden beyond 120 units (same as moons)
                var isSunOrbit = vessel.DominantBodyId == 1;
                var visible = isSunOrbit || cameraDistance <= 120f;
                
                seen.Add(i);
                if (!visible)
                {
                    _vesselLines.Remove(i);
                    continue;
                }
                
                var line = GetOrCreateLine(_vesselLines, i, vesselOrbitWidth, vesselOrbitColor);
                
                // Scale vessel orbit width with distance, capped at maxExaggerationDistance.
                // Vessel lines are thinner than body lines (0.75× default).
                var effectiveDist = Mathf.Min(cameraDistance, _bodyRenderer?.maxExaggerationDistance ?? 3000f);
                line.startWidth = vesselOrbitWidth * 1.5f * effectiveDist / 100f;
                line.endWidth = line.startWidth;
                line.material.SetColor("_Color", vesselOrbitColor);

                var centreDisplay = DisplayScale.GetBodyDisplayPosition(vessel.DominantBodyId, world, origin, displayCache);
                SampleOrbit(line, body.Mu, vessel.Elements, centreDisplay,
                    world.UniversalTime, samplesPerOrbit);
            }

            RemoveStale(_vesselLines, seen);
        }

        private void SampleOrbit(LineRenderer line, double mu, OrbitalElements elements,
            Vector3 centreDisplay, double ut, int samples)
        {
            var positions = new Vector3[samples + 1];
            var period = TwoBody.Period(mu, elements.SemiMajorAxis);

            for (var i = 0; i <= samples; i++)
            {
                var t = ut + period * i / samples;
                var state = TwoBody.StateFromElements(mu, elements, t);

                // Y/Z swap: sim inertial frame is X-Y reference plane / Z normal (standard
                // astrodynamics convention); Unity is Y-up (see DisplayScale.GetBodyDisplayPosition,
                // which applies the same swap for body positions).
                var offsetFromParent = new Vector3((float)state.Position.X, (float)state.Position.Z, (float)state.Position.Y);

                // Uniform linear scaling — every sample point scales identically to body positions.
                positions[i] = centreDisplay + DisplayScale.SimToDisplay(offsetFromParent);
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
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.numCapVertices = 2;

            // Use Periapsis/OrbitLine shader — supports tint + alpha blend.
            Shader orbitShader = Shader.Find("Periapsis/OrbitLine");
            var mat = new Material(orbitShader ?? Shader.Find("Sprites/Default"));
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

        /// <summary>Get parent body's equatorial radius for moon orbit scaling.</summary>
        private static double? GetParentDisplay(int bodyId, Sim.World.World world)
        {
            foreach (var b in world.Bodies)
            {
                if (b.Id == bodyId && b.EquatorialRadius.HasValue)
                    return b.EquatorialRadius;
            }
            return null;
        }
    }
}
