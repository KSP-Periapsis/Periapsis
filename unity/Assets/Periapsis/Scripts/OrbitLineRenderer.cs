using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;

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

        private readonly Dictionary<int, LineRenderer> _bodyLines = new();
        private readonly Dictionary<int, LineRenderer> _vesselLines = new();

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void LateUpdate()
        {
            if (_host?.Session?.World == null) return;
            var frame = _host.LastFrame;
            if (frame == null) return;

            var world = _host.Session.World;
            var origin = frame.CameraOriginInertial;

            UpdateBodyOrbits(world, origin);
            UpdateVesselOrbits(world, origin);
        }

        private void UpdateBodyOrbits(Sim.World.World world, Vec3 origin)
        {
            var seen = new HashSet<int>();
            foreach (var body in world.Bodies)
            {
                if (body.Ephemeris is not BodyEphemeris eph || body.ParentId is not int parentId)
                    continue;

                seen.Add(body.Id);
                var parentBody = FindBody(world.Bodies, parentId);
                if (!world.BodyPositions.TryGetValue(parentId, out var parentPos))
                    continue;

                var line = GetOrCreateLine(_bodyLines, body.Id, bodyOrbitWidth, bodyOrbitColor);
                SampleOrbit(line, parentBody.Mu, eph.Elements, parentPos, origin,
                    world.UniversalTime, samplesPerOrbit);
            }

            RemoveStale(_bodyLines, seen);
        }

        private void UpdateVesselOrbits(Sim.World.World world, Vec3 origin)
        {
            var seen = new HashSet<int>();
            for (var i = 0; i < world.Vessels.Count; i++)
            {
                var entry = world.Vessels[i];
                var vessel = entry.Vessel;
                var body = FindBody(world.Bodies, vessel.DominantBodyId);
                if (!world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var bodyPos))
                    continue;

                seen.Add(i);
                var line = GetOrCreateLine(_vesselLines, i, vesselOrbitWidth, vesselOrbitColor);
                SampleOrbit(line, body.Mu, vessel.Elements, bodyPos, origin,
                    world.UniversalTime, samplesPerOrbit);
            }

            RemoveStale(_vesselLines, seen);
        }

        private void SampleOrbit(LineRenderer line, double mu, OrbitalElements elements,
            Vec3 centreInertial, Vec3 origin, double ut, int samples)
        {
            var positions = new Vector3[samples + 1];
            var period = TwoBody.Period(mu, elements.SemiMajorAxis);

            for (var i = 0; i <= samples; i++)
            {
                var t = ut + period * i / samples;
                var state = TwoBody.StateFromElements(mu, elements, t);
                var worldPos = centreInertial + state.Position;
                var local = CameraProjection.ProjectToCameraLocal(worldPos, origin);
                positions[i] = new Vector3(local.X, local.Y, local.Z);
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
