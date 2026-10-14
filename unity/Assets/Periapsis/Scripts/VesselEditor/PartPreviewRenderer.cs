// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;
using Periapsis.Data.Cache;
using Debug = UnityEngine.Debug;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Renders a catalogue-sized 3D preview of a part model to a reusable texture
    /// (docs/plans/017d-enhanced-part-catalogue.md §3). Unity-only — this is why it
    /// lives under <c>unity/</c> and not in <c>sim/</c> (ADR-002: <c>sim/</c> has no
    /// <c>UnityEngine</c>).
    ///
    /// For a given part name it:
    /// <list type="number">
    ///   <item>instantiates a clone via <see cref="PartRegistry.LoadForSlot"/> (the same
    ///     template/clone API the rest of the editor uses);</item>
    ///   <item>recentres the clone's combined bounds to the origin;</item>
    ///   <item>poses a temporary orthographic <see cref="Camera"/> (a "catalogue" ~45°
    ///     three-quarter view) and a <see cref="Light"/> to frame it;</item>
    ///   <item>renders into a square <see cref="RenderTexture"/> and hands that back as the
    ///     cell's <c>RawImage</c> texture; the temporary clone/camera/light are destroyed,
    ///     the texture is kept.</item>
    /// </list>
    ///
    /// Results are cached in a static <see cref="ConcurrentDictionary{TKey,TValue}"/> keyed
    /// by part name (in-memory, so re-opening the catalogue within the same Editor session is
    /// free), and also on disk as a PNG under the derived-cache root's <c>previews/</c> folder,
    /// resolved through <c>CacheLayout</c> (it used to sit in <c>PreviewCache/</c> beside the Unity
    /// project; plan 030 moved it, to keep rendered game content out of the repository tree)
    /// — that PNG write already existed (originally added "for debugging"), but nothing
    /// read it back; a session restart re-rendered every part from its mesh from scratch every
    /// time. <see cref="RenderPreview"/> now checks that file before doing any of the expensive
    /// clone/camera/render work, so only a part's *first* render (ever, across sessions) pays the
    /// full cost. A part whose model fails to load returns <c>null</c>; the caller should show a
    /// neutral placeholder (017d §Scope-decisions #5).
    ///
    /// C# 9 only (017d §Scope-decisions #2): block namespace, no <c>with</c> on structs, no
    /// raw string literals.
    /// </summary>
    public static class PartPreviewRenderer
    {
        // Per-session cache: part name → rendered preview texture. Static so it survives the
        // PartCatalogueUI being rebuilt/re-parented within the same Editor session.
        private static readonly ConcurrentDictionary<string, Texture> _cache =
            new ConcurrentDictionary<string, Texture>();

        // The last Unity layer (31), reserved for isolating catalogue preview clones so the
        // offscreen render cannot pick up the rest of the scene.
        private const int PreviewLayer = 31;

        /// <summary>
        /// Shared preview size constant used by the loader and the catalogue.
        /// The loader pre-renders all previews at this size, and the catalogue requests them at this size.
        /// This must be consistent to avoid the catalogue rejecting cached entries on size mismatch.
        /// </summary>
        public const int PreviewSize = 130;

        /// <summary>
        /// Get (or render) the catalogue preview for <paramref name="partName"/>.
        /// Returns <c>null</c> when <see cref="PartRegistry"/> is missing, the part model
        /// cannot be loaded, or it has no renderable geometry — the caller shows a placeholder.
        /// </summary>
        public static Texture? RenderPreview(string partName, int size = -1)
        {
            // Default to the shared preview size if not specified
            if (size <= 0)
                size = PreviewSize;

            if (string.IsNullOrEmpty(partName))
                return null;

            if (_cache.TryGetValue(partName, out var cached) && cached != null)
                return cached;

            var savePath = GetPreviewCachePath(partName);

            // File.Exists check up front, not just letting LoadTexture report the miss — a cold
            // cache is the normal first-ever-render case for every part, not a warning-worthy one.
            var fromDisk = System.IO.File.Exists(savePath) ? TextureLoader.LoadTexture(savePath) : null;
            if (fromDisk != null)
            {
                if (fromDisk.width == size && fromDisk.height == size)
                {
                    _cache[partName] = fromDisk;
                    return fromDisk;
                }

                // Stale size (e.g. the catalogue's requested preview size changed) — the disk
                // cache entry doesn't match what the caller asked for; fall through and re-render,
                // discarding this texture rather than caching or returning a mismatched size.
                UnityEngine.Object.DestroyImmediate(fromDisk);
            }

            var registry = PartRegistry.Instance;
            if (registry == null)
            {
                Debug.LogWarning("[PartPreviewRenderer] PartRegistry.Instance is null; cannot render '" + partName + "'");
                return null;
            }

            var clone = registry.LoadForSlot(partName);
            if (clone == null)
            {
                return null;
            }

            clone.transform.SetParent(null, false);
            clone.transform.localRotation = Quaternion.identity;

            // Catalogue previews show the bare part model, not its attach-node discs — hide
            // them before gathering bounds so they neither inflate the framing nor render.
            var nodeVis = clone.GetComponentInChildren<AttachNodeVisualizer>();
            if (nodeVis != null)
                nodeVis.SetNodesVisible(false);

            // Gather renderable bounds (requires active renderers — the clone is active).
            var renderers = clone.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                registry.ReleaseCloneImmediate(clone);
                return null;
            }

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }

            // Recentre the part's combined bounds to the origin so the camera framing is stable.
            clone.transform.position = -bounds.center;

            // Isolate the clone on a dedicated layer and cull the preview camera to only that
            // layer, so the offscreen render cannot pick up anything else active in the scene
            // (e.g. the vessel being built) without deactivating other objects.
            SetLayerRecursive(clone.transform, PreviewLayer);

            var lightGo = new GameObject("PreviewLight");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = new Color(1f, 0.97f, 0.92f);
            light.intensity = 0.15f; // was 1.0 — parts were washing out white
            light.transform.rotation = Quaternion.Euler(50f, -35f, 0f);

            var camGo = new GameObject("PreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.16f, 0.18f);
            cam.cullingMask = 1 << PreviewLayer;
            // Frame the part: ortho size = the largest extent with some padding.
            // The clone was recentred to the origin above, so the camera must target the
            // origin too — not the pre-recentre bounds.center, which is no longer where the
            // geometry sits (that mismatch was cropping the part out of the lower half of
            // the frame).
            float maxExtent = Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z);
            cam.orthographicSize = maxExtent * 1.3f; // Moderate framing

            // Three-quarter view: offset up and to the side, then look back at the origin.
            // X/Z negated (a 180° turn around Y from the initial framing) — parts were
            // showing their back face from the original +X+Z offset.
            float distance = maxExtent * 3.5f;
            cam.transform.position = new Vector3(-distance * 0.6f, distance * 0.5f, -distance);
            cam.transform.LookAt(Vector3.zero);

            // The directional light alone wasn't the whole story — RenderSettings.ambientLight
            // (scene-wide ambient/skybox lighting) was flattening the shading on top of it.
            // Dim it for this render only, then restore, since RenderSettings is global state
            // shared with the rest of the editor scene.
            var prevAmbientMode = RenderSettings.ambientMode;
            var prevAmbientLight = RenderSettings.ambientLight;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.05f, 0.05f, 0.06f);

            var rt = new RenderTexture(size, size, 16, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            cam.targetTexture = rt;
            cam.Render();

            RenderSettings.ambientMode = prevAmbientMode;
            RenderSettings.ambientLight = prevAmbientLight;

            Debug.Log($"[PartPreviewRenderer] Rendered preview for '{partName}': {rt.width}x{rt.height}, format={rt.format}, IsCreated={rt.IsCreated()}");

            // Convert RenderTexture to Texture2D for better UI compatibility
            var activeRT = RenderTexture.active;
            RenderTexture.active = rt;
            var tex2d = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex2d.ReadPixels(new Rect(0, 0, size, size), 0, 0);
            tex2d.Apply();
            RenderTexture.active = activeRT;
            
            // Clear camera target before releasing render texture
            cam.targetTexture = null;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);

            // Persist to the disk cache so the next session's first request for this part
            // skips the render entirely.
            try
            {
                var saveDir = System.IO.Path.GetDirectoryName(savePath);
                if (!System.IO.Directory.Exists(saveDir))
                    System.IO.Directory.CreateDirectory(saveDir);

                var pngData = tex2d.EncodeToPNG();
                System.IO.File.WriteAllBytes(savePath, pngData);
                Debug.Log($"[PartPreviewRenderer] Saved preview to: {savePath}");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[PartPreviewRenderer] Failed to save preview to disk: {ex.Message}");
            }

            UnityEngine.Object.DestroyImmediate(camGo);
            UnityEngine.Object.DestroyImmediate(lightGo);
            if (registry != null)
            {
                registry.ReleaseCloneImmediate(clone);
            }

            _cache[partName] = tex2d;
            return tex2d;
        }

        /// <summary>
        /// Gets the path where a preview should be cached, using CacheLayout if available,
        /// otherwise falling back to the legacy location.
        /// </summary>
        private static CacheLayout _layout;

        private static string GetPreviewCachePath(string partName)
        {
            try
            {
                // One shared instance. A new CacheLayout per call would re-run its lazy
                // directory/README initialisation for every resolution — 516 times in the
                // pre-render phase, plus once per catalogue cell — reintroducing exactly the
                // per-call filesystem I/O that block 1 removed from the path getters.
                if (_layout == null)
                    _layout = new CacheLayout(new UnityCachePathProvider());
                return _layout.GetPreviewCachePath(partName);
            }
            catch
            {
                // Fall back to legacy location if CacheLayout fails
                return System.IO.Path.Combine(Application.dataPath, "..", "PreviewCache", $"{partName}.png");
            }
        }

        private static void SetLayerRecursive(Transform root, int layer)
        {
            root.gameObject.layer = layer;
            for (int i = 0; i < root.childCount; i++)
            {
                SetLayerRecursive(root.GetChild(i), layer);
            }
        }

        /// <summary>
        /// Release every cached preview texture. Call when tearing down the catalogue so the
        /// GPU memory does not outlive the session. Also flushes the shared texture pool so
        /// textures shared across templates are released back to the driver.
        /// </summary>
        public static void ClearCache()
        {
            foreach (var tex in _cache.Values)
            {
                if (tex is RenderTexture rtx)
                {
                    rtx.Release();
                    UnityEngine.Object.DestroyImmediate(rtx);
                }
            }
            _cache.Clear();
            TextureLoader.ClearPool();
        }
    }
}