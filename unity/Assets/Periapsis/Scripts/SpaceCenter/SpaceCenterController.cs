// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Periapsis.Sim.Math;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Owner of the Space Center hub site (plan 022b): terrain ground mesh, placeholder structures,
    /// screen-size floor and LOD-tier culling via BodyRenderer. Does not re-implement mode entry —
    /// <see cref="DemoFreePlayHost.EnterSpaceCenterMode"/> already pins Factor to ceiling, freezes
    /// the session, and starts <c>HubCameraOrbit</c>. This controller attaches its contents to
    /// <see cref="DemoFreePlayHost.KscTransform"/> once that anchor exists (it is placed a few
    /// frames after entry — see <c>docs/19-camera-and-origin-contracts.md</c> §I5).
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class SpaceCenterController : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private SpaceCenterUI _ui;
        private Transform _siteRoot;
        private readonly List<InteractiveMarker> _markers = new List<InteractiveMarker>();
        private bool _markersInteractive;

        /// <summary>True when the apron and structures exist in the scene.</summary>
        public bool HasVisibleSite => _siteRoot != null && _groundGo != null;

        /// <summary>Disable pad/VAB hover immediately on hub → flight (same frame as the click).</summary>
        public void SetFlightMode()
        {
            SetMarkersInteractive(false);
        }

        // -----------------------------------------------------------------------
        // Block 1 — Skeleton
        // -----------------------------------------------------------------------

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _ui = GetComponent<SpaceCenterUI>();
            if (_ui == null)
                _ui = gameObject.AddComponent<SpaceCenterUI>();
        }

        void Update()
        {
            // Site root is placed a few frames after hub entry (BodyRenderer builds transforms
            // in LateUpdate at -10, we have no ordering guarantee). Poll until the anchor exists.
            TryAttachSiteRoot();
            SetMarkersInteractive(WorldState.CurrentMode == WorldMode.SpaceCenter);
        }

        /// <summary>Entry point — build terrain and structures once the anchor exists.</summary>
        private void OnAnchorReady()
        {
            Debug.Log("[Periapsis] SC: OnAnchorReady called, _siteRoot=" + (_siteRoot != null ? "non-null" : "null"));
            try
            {
                // Resolve pad body by id (not indexing — bodies list is not keyed).
                var world = _host.Session.World;
                var padBodyId = _host.Session.PadBodyId;
                Periapsis.Sim.Bodies.BodyRecord? body = null;
                double radiusMetres = 0;
                foreach (var b in world.Bodies)
                {
                    if (b.Id != padBodyId) continue;
                    body = b;
                    radiusMetres = b.EquatorialRadius ?? 0;
                    break;
                }

                if (body == null || radiusMetres <= 0)
                {
                    Debug.LogWarning($"[Periapsis] SC: padBodyId={padBodyId} not found or has no radius");
                    return;
                }
                var rec = body.Value;
                Debug.Log($"[Periapsis] SC: resolved body={rec.Name ?? $"id{rec.Id}"}, radius={radiusMetres:F0}m");

                BuildTerrain(rec, radiusMetres);
                Debug.Log("[Periapsis] SC: BuildTerrain done.");
                BuildStructures(rec, radiusMetres);
                RelocateSessionPadToSiteMarker(radiusMetres);
                Debug.Log($"[Periapsis] SC: Site ready on {rec.Name ?? $"body {rec.Id}"}. Structures built: {_structureGo.Count}");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] SC: failed during initialization: {ex.Message}\n{ex.StackTrace}");
            }
        }

        private void TryAttachSiteRoot()
        {
            if (_siteRoot != null || _host?.KscTransform == null)
                return;

            // Wait until the anchor has been placed (non-zero position).
            // The anchor is created at (0,0,0) and positioned a few frames later.
            var anchorPos = _host.KscTransform.position;
            if (anchorPos.sqrMagnitude < 1e-6f)
            {
                // Debug: log occasionally to see if we're waiting too long
                if (Time.frameCount % 60 == 0)
                    Debug.Log($"[Periapsis] SC: waiting for anchor placement, anchorPos=({anchorPos.x:F6}, {anchorPos.y:F6}, {anchorPos.z:F6})");
                return;
            }

            Debug.Log("[Periapsis] SC: attaching site root under anchor.");
            _siteRoot = new GameObject("KSC_Site").transform;
            _siteRoot.SetParent(_host.KscTransform, false);
            Debug.Log($"[Periapsis] SC: _siteRoot worldPos=({_siteRoot.position.x:F2}, {_siteRoot.position.y:F2}, {_siteRoot.position.z:F2}), anchor worldPos=({_host.KscTransform.position.x:F2}, {_host.KscTransform.position.y:F2}, {_host.KscTransform.position.z:F2})");
            Debug.Log($"[Periapsis] SC: anchor lossyScale=({_host.KscTransform.lossyScale.x:F2}, {_host.KscTransform.lossyScale.y:F2}, {_host.KscTransform.lossyScale.z:F2})");
            Debug.Log($"[Periapsis] SC: _siteRoot lossyScale=({_siteRoot.lossyScale.x:F2}, {_siteRoot.lossyScale.y:F2}, {_siteRoot.lossyScale.z:F2})");

            // Build terrain and structures now that the anchor exists.
            OnAnchorReady();
        }

        // -----------------------------------------------------------------------
        // Block 3 — Terrain (flat disc at anchor position, NOT a full-body sphere)
        // A full-body sphere would occlude everything inside it — structures are
        // rendered but invisible against the inner wall of the sphere.
        // -----------------------------------------------------------------------

        private GameObject _groundGo;
        private MeshCollider _groundCollider;

        /// <summary>Build a flat ground disc under the KSC site so structures sit on visible ground.</summary>
        private void BuildTerrain(Periapsis.Sim.Bodies.BodyRecord body, double radiusMetres)
        {
            const float discRadius = 90f; // 180m across — placeholder apron, triple the first disc
            const int segments = 48;

            var verts = new List<Vector3>(segments + 1);
            var tris = new List<int>();
            var uvCoords = new List<Vector2>(segments + 1);

            // Center vertex
            verts.Add(Vector3.zero);
            uvCoords.Add(new Vector2(0.5f, 0.5f));

            // Ring vertices
            for (var i = 0; i < segments; i++)
            {
                var angle = (float)i / segments * Mathf.PI * 2f;
                verts.Add(new Vector3((float)Math.Cos(angle) * discRadius, 0f, (float)Math.Sin(angle) * discRadius));
                uvCoords.Add(new Vector2((float)(0.5f + 0.5f * Math.Cos(angle)), (float)(0.5f + 0.5f * Math.Sin(angle))));
            }

            // Triangles from center to ring — winding reversed so normals face +Y (up).
            for (var i = 0; i < segments; i++)
            {
                var next = (i + 1) % segments;
                tris.Add(0);
                tris.Add(next + 1);
                tris.Add(i + 1);
            }

            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.SetUVs(0, uvCoords);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            _groundGo = new GameObject($"KSC_Ground_{body.Id}");
            _groundGo.transform.SetParent(_siteRoot, false);
            _groundGo.transform.localRotation = Quaternion.identity;
            // Sit the disc just below the structure bases so it does not clip through
            // the pad slab or the building. Metres, not parent-local units.
            _groundGo.transform.localPosition = MetresToSiteLocal(new Vector3(0f, -0.8f, 0f));
            FitWorldScale(_groundGo.transform, Vector3.one * Mathf.Max(WorldScale.Factor, 1e-12f));

            var filter = _groundGo.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;

            var renderer = _groundGo.AddComponent<MeshRenderer>();
            var shader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var material = new Material(shader);
            material.mainTexture = GetGroundTexture();
            material.color = Color.white;
            material.mainTextureScale = new Vector2(4096f, 2048f);
            material.SetFloat("_Glossiness", 0.05f);
            material.SetFloat("_Smoothness", 0.05f);
            material.SetFloat("_Metallic", 0f);
            renderer.material = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            _groundCollider = _groundGo.AddComponent<MeshCollider>();
            _groundCollider.sharedMesh = mesh;

            Physics.SyncTransforms();
            var bounds = _groundGo.GetComponent<MeshRenderer>().bounds;
            Debug.Log($"[Periapsis] SC: ground disc world bounds: center=({bounds.center.x:F2}, {bounds.center.y:F2}, {bounds.center.z:F2}), size=({bounds.size.x:F2}, {bounds.size.y:F2}, {bounds.size.z:F2})");
            Debug.Log($"[Periapsis] SC: ground disc lossyScale=({_groundGo.transform.lossyScale.x:F6}, {_groundGo.transform.lossyScale.y:F6}, {_groundGo.transform.lossyScale.z:F6})");
            Debug.Log($"[Periapsis] SC: built KSC ground disc {discRadius}m radius.");
        }

        /// <summary>Terrain texture — same procedural noise pattern as Surface mode.</summary>
        private static Texture2D GetGroundTexture()
        {
            var tex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            var rng = new System.Random(12345);
            var pixels = new UnityEngine.Color[256 * 256];
            var dark = new UnityEngine.Color(0.30f, 0.28f, 0.25f);
            var base_ = new UnityEngine.Color(0.45f, 0.42f, 0.38f);
            var light = new UnityEngine.Color(0.58f, 0.55f, 0.50f);
            for (var i = 0; i < pixels.Length; i++)
            {
                var n = (float)rng.NextDouble();
                pixels[i] = n < 0.5f
                    ? UnityEngine.Color.Lerp(dark, base_, n * 2f)
                    : UnityEngine.Color.Lerp(base_, light, (n - 0.5f) * 2f);
            }
            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Bilinear;
            return tex;
        }

        // -----------------------------------------------------------------------
        // Block 4 — Structures (data-driven list)
        // -----------------------------------------------------------------------

        [System.Serializable]
        public struct StructureEntry
        {
            public string id;
            public string label;
            public Color colour;
            public Vector3 size;
            public Vector3 offsetLocal;
            public bool addCollider;
        }

        [Header("Structures")]
        public List<StructureEntry> structures = new();

        private readonly Dictionary<string, GameObject> _structureGo = new();

        /// <summary>Build structure GameObjects and wire up data-driven list.</summary>
        void BuildStructures(Periapsis.Sim.Bodies.BodyRecord body, double radiusMetres)
        {
            // Pre-wire two placeholder structures for the hub site. These positions are
            // approximate — they mimic real KSC layout relative to the pad but use metres
            // at Factor = 1 scale (so 10 m = 10 Unity units). Final offsets are tuned in 022e.
            if (structures.Count == 0)
            {
                // offsetLocal is the footprint on the ground plane (XZ metres, Y extra lift).
                // Cubes are centred primitives, so placement adds size.y/2 to sit on that plane.
                structures.Add(new StructureEntry
                {
                    id = "assembly_building",
                    label = "Assembly Building",
                    colour = new Color(0.6f, 0.65f, 0.7f),
                    size = new Vector3(8f, 10f, 8f),
                    offsetLocal = new Vector3(-28f, 0f, -16f),
                    addCollider = false,
                });
                structures.Add(new StructureEntry
                {
                    id = "launch_pad_marker",
                    label = "Launch Pad",
                    colour = new Color(0.55f, 0.55f, 0.58f),
                    size = new Vector3(10f, 1f, 10f),
                    offsetLocal = new Vector3(24f, 0f, 18f),
                    addCollider = false,
                });
                Debug.Log("[Periapsis] SC: pre-wired 2 placeholder structures.");
            }
            else
            {
                Debug.Log($"[Periapsis] SC: {structures.Count} existing structures.");
            }

            BuildStructuresInternal();
        }

        private void BuildStructuresInternal()
        {
            if (_siteRoot == null)
            {
                Debug.LogWarning("[Periapsis] SC: _siteRoot is null — skipping structure build.");
                return;
            }

            foreach (var s in structures)
            {
                var go = new GameObject(s.id);
                go.transform.SetParent(_siteRoot, false);
                go.transform.localRotation = Quaternion.identity;
                // Footprint on the ground plane, then raise by half-height so the cube
                // sits on the disc instead of being centred through it.
                var metres = s.offsetLocal + new Vector3(0f, s.size.y * 0.5f, 0f);
                go.transform.localPosition = MetresToSiteLocal(metres);
                Debug.Log($"[Periapsis] SC: '{s.id}' localPos=({go.transform.localPosition.x:F6}, {go.transform.localPosition.y:F6}, {go.transform.localPosition.z:F6}), intended offset=({s.offsetLocal.x:F2}, {s.offsetLocal.y:F2}, {s.offsetLocal.z:F2})");

                // Placeholder cube mesh — real models are a later plan.
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = s.id + "_mesh";
                cube.transform.SetParent(go.transform, false);
                cube.transform.localPosition = Vector3.zero;
                cube.transform.localRotation = Quaternion.identity;
                cube.transform.localScale = s.size;
                FitWorldScale(go.transform, Vector3.one * Mathf.Max(WorldScale.Factor, 1e-12f));
                var renderer = cube.GetComponent<Renderer>();
                if (renderer != null)
                    renderer.material.color = s.colour;
                cube.SetActive(true);
                Debug.Log($"[Periapsis] SC: '{s.id}' cube.lossyScale=({cube.transform.lossyScale.x:F2}, {cube.transform.lossyScale.y:F2}, {cube.transform.lossyScale.z:F2}), intended size=({s.size.x:F2}, {s.size.y:F2}, {s.size.z:F2})");

                Debug.Log($"[Periapsis] SC: Built '{s.id}' at localPos={go.transform.localPosition}, size={s.size}");

                var col = cube.GetComponent<Collider>();
                if (col != null)
                    col.enabled = true;

                var marker = go.AddComponent<InteractiveMarker>();
                marker.colour = s.colour;
                marker.labelText = s.label;
                marker.size = s.size;
                marker.BindLabelRoot(transform);
                if (s.id == "assembly_building")
                    marker.onClick.AddListener(OnAssemblyClicked);
                else if (s.id == "launch_pad_marker")
                    marker.onClick.AddListener(OnPadClicked);
                marker.SetInteractive(WorldState.CurrentMode == WorldMode.SpaceCenter);
                _markers.Add(marker);

                _structureGo[s.id] = go;
            }

            Debug.Log($"[Periapsis] SC: Built {_structureGo.Count} Space Center structure(s) total.");
        }

        // -----------------------------------------------------------------------
        // Block 5 — LOD culling (hide at system tier, same as LaunchPad deck)
        // -----------------------------------------------------------------------

        private void LateUpdate()
        {
            if (_siteRoot == null) return;

            // Body mesh scale tracks Factor and LOD exaggeration every frame. Re-fit
            // so 1 m of site stays 1 display-metre (Factor) instead of the one-shot
            // hub compensation (Factor=1, scale 1.2e6) shrinking to dust in flight.
            var factor = Mathf.Max(WorldScale.Factor, 1e-12f);
            if (_groundGo != null)
                FitWorldScale(_groundGo.transform, Vector3.one * factor);
            foreach (var s in structures)
            {
                GameObject go;
                if (!_structureGo.TryGetValue(s.id, out go) || go == null)
                    continue;
                FitWorldScale(go.transform, Vector3.one * factor);
            }

            // Do not use solar-system LOD (bodyRadius 0 → System → hide). Show the
            // site whenever the camera is within 80 km, and always after a pad launch.
            var visible = _host != null && _host.Session != null && _host.Session.SpawnedOnPad;
            var cam = Camera.main;
            if (!visible && cam != null)
            {
                var metres = Vector3.Distance(cam.transform.position, _siteRoot.position) / factor;
                visible = metres < 80000f;
            }

            if (_siteRoot != null)
                _siteRoot.gameObject.SetActive(true);
            foreach (var kv in _structureGo)
                if (kv.Value != null) kv.Value.SetActive(visible);
            if (_groundGo != null)
                _groundGo.SetActive(visible);
        }

        /// <summary>
        /// Set localScale so world scale equals <paramref name="worldMetres"/> despite the
        /// body-mesh parent (scale ~ 2 × radius × Factor).
        /// </summary>
        private static void FitWorldScale(Transform t, Vector3 worldMetres)
        {
            var parent = t.parent;
            var pl = parent != null ? parent.lossyScale : Vector3.one;
            t.localScale = new Vector3(
                worldMetres.x / Mathf.Max(Mathf.Abs(pl.x), 1e-12f),
                worldMetres.y / Mathf.Max(Mathf.Abs(pl.y), 1e-12f),
                worldMetres.z / Mathf.Max(Mathf.Abs(pl.z), 1e-12f));
        }

        /// <summary>
        /// Point the session pad at the KSC launch-pad marker (top of the slab) so
        /// CraftSpawn / pin-to-pad land on that deck instead of the stock pad point
        /// (KSC site origin). Uses the anchor's surface frame and the serialized
        /// offset — not a world-space sample, which was still the site centre.
        /// </summary>
        private void RelocateSessionPadToSiteMarker(double radiusMetres)
        {
            if (radiusMetres <= 0 || _host?.Session == null)
                return;
            var ksc = _host.KscTransform;
            if (ksc == null)
            {
                // No anchor yet means no site to measure the pad against. Logged rather than
                // returned silently: a skipped relocation leaves the pad at the stock point, and
                // that is very hard to spot afterwards from behaviour alone.
                Debug.LogWarning("[Periapsis] SC: pad relocation skipped — no KSC anchor yet.");
                return;
            }

            var offsetMetres = Vector3.zero;
            var found = false;
            for (var i = 0; i < structures.Count; i++)
            {
                if (structures[i].id != "launch_pad_marker")
                    continue;
                // Footprint on the ground plane, then up by the slab height so the
                // spawn plane is the TOP face (same convention as LaunchPad's deck).
                offsetMetres = structures[i].offsetLocal + Vector3.up * structures[i].size.y;
                found = true;
                break;
            }
            if (!found)
            {
                Debug.LogWarning(
                    "[Periapsis] SC: pad relocation skipped — no 'launch_pad_marker' structure.");
                return;
            }

            // Mesh-local: radius 0.5 ↔ equatorialRadius metres. Offset is metres in
            // the KSC surface frame (Y-up, Z-forward) that PlaceKscAnchor set.
            var metreToMesh = 0.5 / radiusMetres;
            var offsetMesh = ksc.localRotation * (offsetMetres * (float)metreToMesh);
            var padMesh = ksc.localPosition + offsetMesh;
            var bodyFixed = BodyRenderer.MeshLocalToBodyFixed(padMesh, radiusMetres);
            if (bodyFixed.Magnitude <= 0)
            {
                Debug.LogWarning("[Periapsis] SC: pad relocation skipped — marker resolved to the "
                                 + "body centre.");
                return;
            }

            _host.Session.RelocatePad(bodyFixed);
            if (_host.Session.VesselCount > 0)
                _host.Session.RepinPrimaryToPad();
            Debug.Log("[Periapsis] SC: session pad relocated to KSC launch pad marker "
                      + "(radius " + _host.Session.PadBodyFixedPosition.Magnitude.ToString("F2")
                      + "m, " + (_host.Session.PadBodyFixedPosition.Magnitude - radiusMetres)
                          .ToString("F2") + "m above surface).");
        }

        /// <summary>
        /// Convert metres in the site's surface frame into parent-local units. The body mesh
        /// (and therefore <see cref="_siteRoot"/>) carries a huge lossy scale, so a raw
        /// <c>localPosition</c> of 1 is not 1 metre.
        /// </summary>
        private Vector3 MetresToSiteLocal(Vector3 metres)
        {
            if (_siteRoot == null)
                return metres;
            var parentLossy = _siteRoot.lossyScale;
            if (parentLossy.sqrMagnitude <= 1e-10f)
                return metres;
            return new Vector3(
                metres.x / parentLossy.x,
                metres.y / parentLossy.y,
                metres.z / parentLossy.z);
        }

        /// <summary>Return the minimum safe orbit distance for the current camera pose.</summary>
        public float ClampCameraDistance(Transform cameraTransform, float currentDistance, Transform lookAtTarget)
        {
            if (_siteRoot == null)
                return currentDistance; // No terrain yet — passthrough.

            // TODO (Block 3+4): Raycast against ground collider, clamp if below ground.
            // Placeholder: allow camera to descend to zero.
            return currentDistance;
        }

        // -----------------------------------------------------------------------
        // Tear-down (called from DemoFreePlayHost on exit)
        // -----------------------------------------------------------------------

        private void SetMarkersInteractive(bool enabled)
        {
            _markersInteractive = enabled;
            for (var i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] != null)
                    _markers[i].SetInteractive(enabled);
            }
        }

        private void OnAssemblyClicked()
        {
            _ui?.HideNoCraftMessage();
            SceneManager.LoadScene("VesselEditor");
        }

        private void OnPadClicked()
        {
            _ui?.HideNoCraftMessage();
            // A live flight was parked at the hub (ESC → Return to Space Center). Clicking
            // the pad resumes it rather than opening the picker, which would replace it.
            if (_host != null && _host.Session != null && _host.Session.VesselCount > 0)
            {
                _host.ResumeFlightFromHub();
                return;
            }

            var picker = GetComponent<CraftPickerUI>();
            if (picker != null)
                picker.Show();
        }

        /// <summary>Destroy all site children and release references.</summary>
        public void DestroySite()
        {
            // Terrain ground mesh — separate from site root, needs explicit cleanup.
            if (_groundGo != null)
            {
                UnityEngine.Object.Destroy(_groundGo);
                _groundGo = null;
                _groundCollider = null;
            }

            foreach (var kv in _structureGo)
            {
                if (kv.Value != null)
                    UnityEngine.Object.Destroy(kv.Value);
            }
            _structureGo.Clear();
            _markers.Clear();
            _markersInteractive = false;

            if (_siteRoot != null)
            {
                foreach (Transform child in _siteRoot)
                    UnityEngine.Object.Destroy(child.gameObject);
                UnityEngine.Object.Destroy(_siteRoot.gameObject);
                _siteRoot = null;
            }

            Debug.Log("[Periapsis] SC: Space Center site destroyed.");
        }
    }
}
