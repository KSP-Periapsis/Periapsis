// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Clickable hub structure (plan 022c, reworked 037). Owns the world-space label,
    /// the hover outline, and synthesized hover/click sounds. Knows nothing about what
    /// a click means — the controller wires <see cref="onClick"/>.
    ///
    /// Hover never changes geometry (plan 037): it shows per-renderer "ghost" copies of the
    /// facilities' visual meshes, drawn with only the <see cref="BuildingOutline"/> material —
    /// one outline material maps to every submesh, so the whole silhouette inflates, and no
    /// scale/emission change is involved.
    ///
    /// Pointer detection uses Physics.RaycastAll against the per-mesh MeshColliders that
    /// FacilityModelBuilder creates for each visual mesh leaf. A single
    /// Physics.RaycastAll per frame is shared across all markers via a per-frame cache,
    /// and each hit is mapped back to its owning marker via GetComponentInParent. This
    /// gives pixel-accurate picks against the actual geometry — no fat AABB unions that
    /// steal clicks from a neighbouring building, and no inflated root colliders that
    /// absorb hits meant for a taller structure behind.
    ///
    /// The label is anchored above the composed bounds' top and lives under SimHost
    /// (scale 1), not under the body mesh, so its metre size is the size you see at
    /// the 100 m hub camera.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public class InteractiveMarker : MonoBehaviour
    {
        [Header("Look")]
        public Color colour = new Color(0.6f, 0.65f, 0.7f);
        public string labelText = "Marker";
        /// <summary>Fallback cube size — used only when the marker has no child renderer.</summary>
        public Vector3 size = new Vector3(2f, 2f, 2f);
        [Tooltip("Hover outline colour (BuildingOutline silhouette).")]
        public Color outlineColour = new Color(0f, 1f, 1f, 1f);
        [Tooltip("Hover outline width in world metres — uniform despite per-node site scales. Floor for outlineWidthRatio.")]
        public float outlineWidthMeters = 0.25f;
        [Tooltip("When the facility's world-space diagonal x this beats outlineWidthMeters, use it — large flat buildings (the 2.7 km runway, wide low halls) need a size-proportional rim to stay visible at the hub camera.")]
        public float outlineWidthRatio = 0.0025f;
        [Tooltip("World-space TMP size — 6× the previous 5 so it reads at the 100 m hub camera.")]
        public float labelFontSize = 30f;

        [Header("Sound")]
        [Range(0f, 1f)]
        public float soundVolume = 0.12f;

        public UnityEvent onClick;

        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly Dictionary<Renderer, MeshRenderer> _outlineGhosts = new Dictionary<Renderer, MeshRenderer>();
        private Material _outlineMaterial;
        private float _labelOffset;

        // Per-frame pointer cache — one Physics.RaycastAll shared across all markers.
        private static InteractiveMarker _pointerCache;
        private static int _pointerCacheFrame = -1;

        /// <summary>Small gap between the facility's top and its label, in the same local units.</summary>
        private const float LabelOffsetMargin = 3f;

        private TextMeshPro _label;
        private Transform _labelRoot;
        private AudioSource _audio;
        private AudioClip _hoverClip;
        private AudioClip _clickClip;
        private bool _hovered;
        private bool _interactive = true;
        private readonly List<RaycastResult> _uiHits = new List<RaycastResult>();

        void Awake()
        {
            if (onClick == null)
                onClick = new UnityEvent();
        }

        void OnDisable()
        {
            if (_hovered)
                ClearHover();
        }

        void OnDestroy()
        {
            if (_label != null)
                Destroy(_label.gameObject);
            if (_outlineGhosts.Count > 0)
            {
                foreach (var kv in _outlineGhosts)
                    if (kv.Value != null)
                        Destroy(kv.Value.gameObject);
                _outlineGhosts.Clear();
            }
        }

        void Start()
        {
            EnsureOutlineMaterial();
            CollectRenderers();
            EnsureAudio();
        }

        /// <summary>
        /// Parent the name under a scale-1 root (SimHost), not the body mesh.
        /// </summary>
        public void BindLabelRoot(Transform root)
        {
            if (root == null)
                return;
            _labelRoot = root;
            EnsureLabel();
        }

        /// <summary>
        /// Enable or disable pointer hits and label visibility.
        /// </summary>
        public void SetInteractive(bool enabled)
        {
            _interactive = enabled;
            // Building name labels are hidden — the user requested their removal.
            if (_label != null)
                _label.gameObject.SetActive(false);
            if (!enabled && _hovered)
                ClearHover();
        }

        void Update()
        {
            if (WorldState.CurrentMode != WorldMode.SpaceCenter)
            {
                if (_hovered)
                    ClearHover();
                return;
            }

            if (!_interactive)
                return;

            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null)
            {
                if (_hovered)
                    ClearHover();
                return;
            }

            if (IsPointerOverUi(mouse))
            {
                if (_hovered)
                    ClearHover();
                return;
            }

            var over = IsThisMarkerUnderPointer(cam, mouse.position.ReadValue());

            if (over && !_hovered)
                BeginHover();
            else if (!over && _hovered)
                ClearHover();

            if (over && mouse.leftButton.wasPressedThisFrame)
                HandleClick();
        }

        void LateUpdate()
        {
            if (_label == null || !_label.gameObject.activeSelf)
                return;
            var cam = Camera.main;
            if (cam == null)
                return;

            _label.transform.position = transform.position + transform.up * _labelOffset;
            _label.transform.localScale = Vector3.one;
            var toCam = cam.transform.position - _label.transform.position;
            if (toCam.sqrMagnitude > 1e-8f)
                _label.transform.rotation = Quaternion.LookRotation(-toCam.normalized, cam.transform.up);
        }

        // -------------------------------------------------------------------
        // Renderer collection and world bounds
        // -------------------------------------------------------------------

        /// <summary>
        /// Collect every active child renderer. Called once at Start — the same set drives
        /// the outline ghosts and the label bounds.
        /// </summary>
        private void CollectRenderers()
        {
            _renderers.Clear();
            var found = GetComponentsInChildren<Renderer>(false);
            for (var i = 0; i < found.Length; i++)
            {
                if (found[i] == null)
                    continue;
                if (IsGroundSlab(found[i]))
                    continue;
                _renderers.Add(found[i]);
            }

            if (_renderers.Count == 0)
            {
                // No-renderer fallback: a plain cube keeps the marker visible, clickable and
                // labelled. `size` only has meaning on this path.
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "MarkerVisual";
                cube.transform.SetParent(transform, false);
                cube.transform.localPosition = Vector3.zero;
                cube.transform.localRotation = Quaternion.identity;
                cube.transform.localScale = size;
                var cubeRenderer = cube.GetComponent<Renderer>();
                if (cubeRenderer != null)
                {
                    cubeRenderer.material.color = colour;
                    _renderers.Add(cubeRenderer);
                }
                // Cube's default BoxCollider is kept — physics-based pointer detection
                // picks markers through their colliders, and this fallback has no mesh.
            }

            // Label offset: the local-space top of the composed bounds. Computed once — the
            // marker node's own local space does not change when the site root scales, so the
            // offset stays valid across FitWorldScale. The cube fallback lands at the same
            // formula: its bounds are centred on the origin with size `size`, so the top is
            // size.y/2, plus the margin.
            if (_renderers.Count > 0)
                RebuildLabelOffsetFromLocalBounds();
        }

        /// <summary>
        /// The flat ground pad a facility sits on is not part of the silhouette worth
        /// highlighting — rendered as an inflated shell it reads as a solid cyan slab under
        /// the building. Excluded from outline collection, matched by the imported model's
        /// `ground` node name (plan 037).
        /// </summary>
        private static bool IsGroundSlab(Renderer r)
        {
            return r.name.IndexOf("ground", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Anchor the label just above the facility's own AABB top, in local units.</summary>
        private void RebuildLabelOffsetFromLocalBounds()
        {
            var union = _renderers[0].bounds;
            for (var i = 1; i < _renderers.Count; i++)
                union.Encapsulate(_renderers[i].bounds);

            var ext = 0.5f * union.size;
            var c = union.center;
            var corners = new Vector3[8];
            corners[0] = c + new Vector3(-ext.x, -ext.y, -ext.z);
            corners[1] = c + new Vector3(ext.x, -ext.y, -ext.z);
            corners[2] = c + new Vector3(-ext.x, ext.y, -ext.z);
            corners[3] = c + new Vector3(ext.x, ext.y, -ext.z);
            corners[4] = c + new Vector3(-ext.x, -ext.y, ext.z);
            corners[5] = c + new Vector3(ext.x, -ext.y, ext.z);
            corners[6] = c + new Vector3(-ext.x, ext.y, ext.z);
            corners[7] = c + new Vector3(ext.x, ext.y, ext.z);

            var localMax = corners[0];
            var localMin = corners[0];
            for (var i = 1; i < 8; i++)
            {
                var local = transform.InverseTransformPoint(corners[i]);
                localMin = Vector3.Min(localMin, local);
                localMax = Vector3.Max(localMax, local);
            }
            _labelOffset = localMax.y + LabelOffsetMargin;
        }

        // -------------------------------------------------------------------
        // Outline
        // -------------------------------------------------------------------

        private void EnsureOutlineMaterial()
        {
            if (_outlineMaterial != null)
                return;
            var shader = Shader.Find("Periapsis/BuildingOutline");
            if (shader == null)
            {
                Debug.LogWarning("[Periapsis] Marker '" + labelText +
                    "' could not find Periapsis/BuildingOutline — hover has no highlight.");
                return;
            }
            _outlineMaterial = new Material(shader);
            _outlineMaterial.name = name + "_BuildingOutline";
            _outlineMaterial.SetColor("_OutlineColor", outlineColour);
            _outlineMaterial.SetFloat("_OutlineWidth", outlineWidthMeters);
        }

        private void BeginHover()
        {
            _hovered = true;
            ShowOutline(true);
            Play(_hoverClip);
        }

        private void ClearHover()
        {
            _hovered = false;
            ShowOutline(false);
        }

        /// <summary>
        /// Toggle per-renderer "ghost" copies of the visual meshes, each drawn with only the
        /// BuildingOutline material. One outline material on a fresh MeshRenderer maps to
        /// EVERY submesh — Unity's rule when a mesh has more submeshes than materials (the
        /// remainder share the last material) — so the whole silhouette inflates.
        ///
        /// The previous approach appended the outline material as the last slot of each
        /// renderer's materials array. Extra materials re-render only the LAST submesh, so the
        /// outline lit up just patches of the multi-submesh facility meshes (the largest has
        /// 27 submeshes). Ghosts are created lazily on the first hover and reused afterwards,
        /// so hover transitions stay cheap and the load path carries no instrumentation.
        /// </summary>
        private void ShowOutline(bool show)
        {
            if (_outlineMaterial == null)
                return;
            if (show)
                ApplyHoverOutlineWidth();
            for (var i = 0; i < _renderers.Count; i++)
            {
                var ghost = GetOrCreateOutlineGhost(_renderers[i]);
                if (ghost != null)
                    ghost.enabled = show;
            }
        }

        /// <summary>
        /// Size the rim before showing it. A fixed width in world metres reads fine on compact
        /// buildings but disappears on the site's big flat ones — the runway is 190 × 2,745 m
        /// with essentially zero vertical thickness (docs/20 §10), so a 1 m rim is sub-pixel at
        /// hub distance. Scale the push by the facility's current world-space diagonal instead,
        /// keeping the serialized metre width as a floor so small buildings do not change.
        /// Re-computed on each hover transition against the live bounds, which track the site
        /// root's per-frame scale fit.
        /// </summary>
        private void ApplyHoverOutlineWidth()
        {
            if (_renderers.Count == 0)
                return;
            var union = _renderers[0].bounds;
            for (var i = 1; i < _renderers.Count; i++)
                union.Encapsulate(_renderers[i].bounds);
            var width = Mathf.Max(outlineWidthMeters, union.extents.magnitude * 2f * outlineWidthRatio);
            _outlineMaterial.SetFloat("_OutlineWidth", width);
        }

        /// <summary>
        /// Return the cached outline ghost for a visual mesh renderer, or create it once and
        /// cache it. Null for non-mesh visuals — facilities are all static meshes, so a
        /// MeshFilter-backed child is all that needs outlining.
        /// </summary>
        private MeshRenderer GetOrCreateOutlineGhost(Renderer source)
        {
            if (source == null)
                return null;
            if (_outlineGhosts.TryGetValue(source, out var cached) && cached != null)
                return cached;

            var meshFilter = source.GetComponent<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null)
                return null;

            var ghostGo = new GameObject(source.name + "_Outline");
            ghostGo.transform.SetParent(source.transform, false);
            ghostGo.transform.localPosition = Vector3.zero;
            ghostGo.transform.localRotation = Quaternion.identity;
            ghostGo.transform.localScale = Vector3.one;

            var ghostFilter = ghostGo.AddComponent<MeshFilter>();
            ghostFilter.sharedMesh = meshFilter.sharedMesh;

            var ghost = ghostGo.AddComponent<MeshRenderer>();
            ghost.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ghost.receiveShadows = false;
            ghost.sharedMaterial = _outlineMaterial;

            _outlineGhosts[source] = ghost;
            return ghost;
        }

        // -------------------------------------------------------------------
        // Label
        // -------------------------------------------------------------------

        private void EnsureLabel()
        {
            if (_label != null || _labelRoot == null)
                return;

            var go = new GameObject("MarkerLabel_" + labelText);
            go.transform.SetParent(_labelRoot, false);

            _label = go.AddComponent<TextMeshPro>();
            _label.text = labelText;
            _label.fontSize = labelFontSize;
            _label.alignment = TextAlignmentOptions.Center;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.overflowMode = TextOverflowModes.Overflow;
            _label.rectTransform.sizeDelta = new Vector2(40f, 8f);
            _label.color = Color.white;
            _label.outlineWidth = 0.25f;
            _label.outlineColor = new Color(0f, 0f, 0f, 0.9f);
            if (TMP_Settings.defaultFontAsset != null)
                _label.font = TMP_Settings.defaultFontAsset;
            var tmpRenderer = go.GetComponent<Renderer>();
            if (tmpRenderer != null)
                tmpRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // -------------------------------------------------------------------
        // Sound
        // -------------------------------------------------------------------

        private void EnsureAudio()
        {
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0f;
            _audio.loop = false;
            _hoverClip = SynthesizeTone("ksc-hover", frequencyHz: 880f, duration: 0.08f);
            _clickClip = SynthesizeTone("ksc-click", frequencyHz: 220f, duration: 0.12f);
        }

        private void HandleClick()
        {
            Play(_clickClip);
            Debug.Log("[Periapsis] SC: clicked '" + labelText + "'");
            onClick.Invoke();
        }

        private void Play(AudioClip clip)
        {
            if (_audio == null || clip == null || soundVolume <= 0f)
                return;
            _audio.PlayOneShot(clip, soundVolume);
        }

        /// <summary>Short decaying sine — no audio files, none may come from the reference install.</summary>
        private static AudioClip SynthesizeTone(string name, float frequencyHz, float duration)
        {
            const int sampleRate = 22050;
            var samples = Mathf.Max(1, Mathf.RoundToInt(sampleRate * duration));
            var data = new float[samples];
            for (var i = 0; i < samples; i++)
            {
                var t = i / (float)sampleRate;
                var env = 1f - (t / duration);
                env *= env;
                data[i] = Mathf.Sin(2f * Mathf.PI * frequencyHz * t) * env;
            }

            var clip = AudioClip.Create(name, samples, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // -------------------------------------------------------------------
        // Pointer detection — Physics.RaycastAll against per-mesh colliders
        // -------------------------------------------------------------------

        /// <summary>
        /// Returns true when <paramref name="this"/> marker is the closest one along the
        /// pointer ray. One Physics.RaycastAll is shared across every active marker via a
        /// per-frame cache — each hit maps back to its owning marker through
        /// GetComponentInParent, so the closest actual geometry (mesh collider) wins.
        /// The cache means the raycast runs once per frame regardless of marker count.
        /// </summary>
        private bool IsThisMarkerUnderPointer(Camera cam, Vector2 screenPos)
        {
            if (Time.frameCount != _pointerCacheFrame)
            {
                _pointerCacheFrame = Time.frameCount;
                _pointerCache = ComputeMarkerUnderPointer(cam, screenPos);
            }
            return _pointerCache == this;
        }

        /// <summary>
        /// Cast one ray and return the marker whose collider is closest to the camera.
        /// Non-marker hits (terrain, planets, vessels) map to no owner and are skipped.
        /// The raycast excludes the FacilityCollision layer (plan 042 Block 5) so that
        /// collision-only geometry does not steal nearest-hit picks from the visual colliders.
        /// </summary>
        private static InteractiveMarker ComputeMarkerUnderPointer(Camera cam, Vector2 screenPos)
        {
            var ray = cam.ScreenPointToRay(screenPos);
            // Exclude the FacilityCollision layer: its colliders share geometry with the visual
            // ones and would otherwise win the nearest-hit race on overlapping surfaces.
            var mask = FacilityCollisionBuilder.CollisionLayerMask;
            var hits = Physics.RaycastAll(ray, cam.farClipPlane, ~mask);
            var bestDist = float.MaxValue;
            InteractiveMarker best = null;
            for (var i = 0; i < hits.Length; i++)
            {
                var collider = hits[i].collider;
                if (collider == null)
                    continue;
                var marker = collider.GetComponentInParent<InteractiveMarker>();
                if (marker == null || !marker._interactive || !marker.gameObject.activeInHierarchy)
                    continue;
                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    best = marker;
                }
            }
            return best;
        }

        private bool IsPointerOverUi(Mouse mouse)
        {
            // Do not use IsPointerOverGameObject() — with the Input System it
            // often stays true after a UI click (PlacementController, 017).
            if (EventSystem.current == null)
                return false;
            var eventData = new PointerEventData(EventSystem.current)
            {
                position = mouse.position.ReadValue()
            };
            _uiHits.Clear();
            EventSystem.current.RaycastAll(eventData, _uiHits);
            for (var i = 0; i < _uiHits.Count; i++)
            {
                var go = _uiHits[i].gameObject;
                if (go == null)
                    continue;
                if (go.GetComponentInParent<Selectable>() != null)
                    return true;
            }
            return false;
        }
    }
}