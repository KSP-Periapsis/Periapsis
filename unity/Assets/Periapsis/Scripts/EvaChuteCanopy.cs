// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Plan 247: draws the canopy of a person's chute (plan 196 opened it in the sim but drew nothing). A project-authored
    /// striped dome with suspension lines above the controlled person, away from the body centre; its size follows the
    /// chute's deploy fraction (small while semi-deployed, full when deployed). Nothing from the install.
    /// </summary>
    /// <remarks>
    /// Sizes are metres, converted through the person's vessel root (the vessel root's world scale is one metre). The
    /// full canopy radius (2 m) and the riser length (3 m) are project choices.
    /// </remarks>
    public class EvaChuteCanopy : MonoBehaviour
    {
        private const float FullRadiusMetres = (float)Periapsis.Sim.Presentation.EvaChuteCanopyRules.FullRadiusMetres;
        private const float RiserMetres = (float)Periapsis.Sim.Presentation.EvaChuteCanopyRules.RiserMetres;
        private const int Gores = Periapsis.Sim.Presentation.EvaChuteCanopyRules.Gores;
        private const int Rings = Periapsis.Sim.Presentation.EvaChuteCanopyRules.Rings;

        private DemoFreePlayHost _host;
        private BodyRenderer _bodies;
        private GameObject _canopy;
        private Material _material;

        private void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _bodies = GetComponent<BodyRenderer>();
        }

        private void OnDestroy()
        {
            if (_canopy != null) Destroy(_canopy);
            if (_material != null) Destroy(_material);
            if (_white != null) Destroy(_white);
            if (_lines != null) Destroy(_lines);
        }

        private void LateUpdate()
        {
            var session = _host != null ? _host.Session : null;
            var state = session?.EvaChuteState;
            var person = GameObject.Find("Vessel_" + Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
            var open = state.HasValue && state.Value.IsOpen && person != null;
            if (!open)
            {
                if (_canopy != null) _canopy.SetActive(false);
                return;
            }

            EnsureCanopy();
            _canopy.SetActive(true);

            // Up: away from the centre of the body the person is over.
            var up = person.transform.up;
            var bodyId = session.World.Vessels[Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex].Vessel.DominantBodyId;
            if (_bodies != null && _bodies.TryGetBodyTransform(bodyId, out var bodyRoot))
            {
                var away = person.transform.position - bodyRoot.position;
                if (away.sqrMagnitude > 1e-12f) up = away.normalized;
            }

            var metre = person.transform.lossyScale.x;
            // Semi-deployed: a narrow streamer; deployed: the full dome. DeployFraction runs 0..1 across both phases.
            var (radiusMetres, heightScale) = Periapsis.Sim.Presentation.EvaChuteCanopyRules.Size(state.Value.DeployFraction);
            var radius = (float)radiusMetres;
            var t = _canopy.transform;
            t.position = person.transform.position + up * (RiserMetres * metre);
            t.rotation = Quaternion.FromToRotation(Vector3.up, up);
            t.localScale = new Vector3(radius, radius * (float)heightScale, radius) * metre;
        }

        private void EnsureCanopy()
        {
            if (_canopy != null) return;
            _canopy = new GameObject("EvaChuteCanopy");
            _canopy.AddComponent<MeshFilter>().sharedMesh = BuildDome();
            var renderer = _canopy.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var shader = Shader.Find("Standard");
            _material = new Material(shader) { color = new Color(1f, 0.45f, 0.1f) };
            _material.SetFloat("_Glossiness", 0.2f);
            _white = new Material(shader) { color = new Color(0.95f, 0.95f, 0.92f) };
            _white.SetFloat("_Glossiness", 0.2f);
            _lines = new Material(shader) { color = new Color(0.2f, 0.2f, 0.2f) };
            renderer.sharedMaterials = new[] { _material, _white, _lines };
        }

        private Material _white;
        private Material _lines;

        /// <summary>
        /// A unit dome (radius 1, height 1 above the rim at y = 0) in alternating gores (submesh 0 orange, 1 white), and
        /// four thin riser quads down to the harness (submesh 2). Every face is emitted in both windings: the canopy is
        /// seen from below as often as from above, and the shader culls back faces.
        /// </summary>
        private static Mesh BuildDome()
        {
            var verts = new System.Collections.Generic.List<Vector3>();
            var sub = new[] { new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>() };
            void Quad(int s, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var i = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                sub[s].AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
                var j = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
                sub[s].AddRange(new[] { j, j + 1, j + 2, j, j + 2, j + 3 });
            }
            for (var g = 0; g < Gores; g++)
            {
                var a0 = g * Mathf.PI * 2f / Gores;
                var a1 = (g + 1) * Mathf.PI * 2f / Gores;
                for (var r = 0; r < Rings; r++)
                {
                    var p0 = r * Mathf.PI * 0.5f / Rings;
                    var p1 = (r + 1) * Mathf.PI * 0.5f / Rings;
                    Quad(g % 2, Dome(a0, p0), Dome(a1, p0), Dome(a1, p1), Dome(a0, p1));
                }
            }
            var harness = new Vector3(0f, -RiserMetres / FullRadiusMetres, 0f);
            for (var i = 0; i < 4; i++)
            {
                var a = i * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                var rim = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var side = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.012f;
                Quad(2, rim - side, rim + side, harness + side, harness - side);
            }
            var mesh = new Mesh { name = "EvaChuteDome", subMeshCount = 3 };
            mesh.SetVertices(verts);
            for (var s = 0; s < 3; s++) mesh.SetTriangles(sub[s], s);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A point on the unit dome: <paramref name="azimuth"/> around, <paramref name="polar"/> 0 at the rim to π/2 at the top.</summary>
        private static Vector3 Dome(float azimuth, float polar)
            => new Vector3(Mathf.Cos(azimuth) * Mathf.Cos(polar), Mathf.Sin(polar), Mathf.Sin(azimuth) * Mathf.Cos(polar));
    }
}
