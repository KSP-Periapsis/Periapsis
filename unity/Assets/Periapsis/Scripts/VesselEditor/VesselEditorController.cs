// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Scene lifecycle host for the vessel editor (docs/plans/017-editor-catalogue-and-attach.md
    /// Solution §1/§7). On <see cref="Start"/>, pins <see cref="WorldScale.Factor"/> to 1 —
    /// this scene is a plain 1:1-scale craft builder with no nearby body to blend towards, so
    /// it needs plan 013's close-up *ceiling*, not its blend policy. <see cref="WorldScale.Factor"/>
    /// is a shared <c>public static</c>, not scene-local, so it must be pinned explicitly every
    /// time this scene is entered rather than relied on as a default: whatever WorldScene's
    /// <c>SolarSystemCamera</c> last wrote (anywhere in <c>[1/6000, 1]</c>) is still sitting there
    /// until this runs. No restore step is needed on the way back to WorldScene, because
    /// <c>SolarSystemCamera</c> is the blend's sole writer and rewrites <c>Factor</c> from its own
    /// <c>orbitMetres</c> unconditionally on every frame it is active (013 Locked decision 9).
    ///
    /// Owns the one <see cref="EditorAssemblyDraft"/> for this editing session and rebuilds a
    /// single-vessel <see cref="RenderFrameSnapshot"/> from it (via
    /// <see cref="SimPresentationAdapter.BuildVesselSnapshot"/>) whenever <see cref="RebuildPreview"/>
    /// is called. Block 5 (catalogue UI) is not wired yet, so nothing calls <see cref="Draft"/>'s
    /// mutators today — the draft stays empty and <see cref="CurrentFrame"/> holds an
    /// empty-vessel frame; Block 6 (placement) calls <see cref="RebuildPreview"/> after every
    /// attach/detach.
    ///
    /// <b>Known gap, now resolved (Block 4).</b> The plan's Solution §6 originally said
    /// <c>PartVesselRenderer</c> "has no other dependency" beyond a <c>RenderFrameSnapshot</c>.
    /// That was wrong: it carries <c>[RequireComponent(typeof(DemoFreePlayHost))]</c> and reads
    /// <c>_host.Session.CurrentControls</c>/<c>_host.Session.World</c> directly for gimbal/
    /// thrust/body-relative logic — a flight-vessel renderer, not a generic "vessel from
    /// snapshot" component, and not something this planet-less, physics-less editor scene
    /// should fake a session to satisfy. This controller still never instantiates
    /// <c>PartVesselRenderer</c>/<c>DemoFreePlayHost</c>; instead <see cref="RebuildPreview"/>
    /// drives a small, session-free <see cref="EditorPreviewRenderer"/> (lazily attached to this
    /// same GameObject via <see cref="PreviewRenderer"/>) with <see cref="CurrentFrame"/>'s
    /// single vessel.
    /// </summary>
    public class VesselEditorController : MonoBehaviour
    {
        /// <summary>
        /// The facility where this draft is being created (VAB or SPH). Serialized by
        /// SceneBuilder when scenes are generated (038c Solution §1).
        /// </summary>
        [SerializeField]
        private EditorFacility _facility = EditorFacility.VAB;

        public EditorFacility Facility
        {
            get => _facility;
            set => _facility = value;
        }

        /// <summary>
        /// The one draft assembly this editing session builds up. Privately settable so
        /// <see cref="ReplaceDraft"/> (018d) can swap in a freshly-loaded draft wholesale —
        /// <see cref="EditorAssemblyDraft"/> has no bulk "replace all entries" API, and a
        /// loaded file's entries/symmetry-groups/stages are built directly on a new instance
        /// by <c>EditorAssemblyDraftCraftLoader</c> rather than merged into the existing one.
        /// </summary>
        public EditorAssemblyDraft Draft { get; private set; }

        /// <summary>
        /// The most recent single-vessel frame built from <see cref="Draft"/>. Empty vessel list
        /// until a root part exists. Rebuilt by <see cref="RebuildPreview"/>, never mutated
        /// directly.
        /// </summary>
        public RenderFrameSnapshot CurrentFrame { get; private set; }

        /// <summary>
        /// Presentation root transform that all parts, gizmos and markers inherit from.
        /// For the spaceplane hangar (SPH), this root is rotated 90° so the craft lies
        /// along the floor instead of standing upright (038c Block 4). The assembly frame
        /// itself (CraftAssembly.AssemblyToBodyBasis) remains untouched — only the
        /// presentation/visual orientation changes.
        /// </summary>
        public Transform PresentationRoot { get; private set; }

        private EditorPreviewRenderer _previewRenderer;

        /// <summary>
        /// The <see cref="EditorPreviewRenderer"/> driven by <see cref="RebuildPreview"/>.
        /// Lazily fetched/added rather than wired only from <see cref="Start"/>, so a call
        /// arriving from another script's own <c>Start</c> (execution order across scene
        /// objects is not guaranteed) still finds it rather than racing this component's own
        /// <c>Start</c>.
        /// </summary>
        private EditorPreviewRenderer PreviewRenderer
        {
            get
            {
                if (_previewRenderer == null)
                {
                    _previewRenderer = GetComponent<EditorPreviewRenderer>();
                    if (_previewRenderer == null)
                        _previewRenderer = gameObject.AddComponent<EditorPreviewRenderer>();
                }

                return _previewRenderer;
            }
        }

        void Awake()
        {
            // One EditorFacility exists, in Periapsis.Data.Scene, and every layer uses it
            // directly. Unity serializes an enum from a plugin assembly fine, sim already
            // references data, and SymmetryToolbar consumes EditorSymmetryMethod from a plugin the
            // same way. Duplicating the enum per layer plus hand-written conversions was three
            // things that could drift apart for no benefit.
            var simFacility = _facility;
            Draft = new EditorAssemblyDraft(simFacility);

            // Create presentation root: all parts, gizmos and markers inherit from this.
            // For SPH, rotate 90° around X so the craft lies along the floor (038c Block 4).
            var presentationRootGo = new GameObject("PresentationRoot");
            presentationRootGo.transform.SetParent(transform, false);
            if (_facility == EditorFacility.SPH)
            {
                // Rotate 90° around X axis to lay the craft along the floor for the hangar
                presentationRootGo.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }
            PresentationRoot = presentationRootGo.transform;

            if (GetComponent<EditorOffsetGizmo>() == null)
                gameObject.AddComponent<EditorOffsetGizmo>();
            if (GetComponent<EditorToolStrip>() == null)
                gameObject.AddComponent<EditorToolStrip>();
        }

        void Start()
        {
            // Shared global static, not scene-local (see class doc) — pin explicitly every time
            // this scene is entered rather than trusting whatever the previous scene left behind.
            WorldScale.Factor = 1f;

            // Tell PartRegistry where to find part configs/meshes so LoadForSlot works when
            // PlacementController or EditorPreviewRenderer request clones.
            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService != null)
            {
                if (contentService.Roots == null)
                    contentService.Reload();
                var installRoot = contentService.Roots?.InstallRoot;
                if (!string.IsNullOrEmpty(installRoot))
                {
                    var registry = PartRegistry.Instance;
                    if (registry != null)
                    {
                        var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");
                        registry.SetGameDataPath(gameDataPath);
                    }
                    else
                    {
                        Debug.LogWarning("[VesselEditor] PartRegistry.Instance is null — part loading will fail");
                    }
                }
            }

            // Defensive light check, matching EnginePartsViewer's own pattern: DefaultGameObjects
            // scene setup normally already includes one, but do not depend on that silently.
            var light = FindFirstObjectByType<Light>();
            if (light == null)
            {
                var lightGo = new GameObject("Directional Light");
                light = lightGo.AddComponent<Light>();
                light.type = LightType.Directional;
                light.color = Color.white;
                light.intensity = 1f;
                lightGo.transform.rotation = Quaternion.Euler(50, -30, 0);
            }

            RebuildPreview();

            if (GetComponent<SymmetryToolbar>() == null)
                gameObject.AddComponent<SymmetryToolbar>();
            if (GetComponent<EditorStagingUI>() == null)
                gameObject.AddComponent<EditorStagingUI>();
            if (GetComponent<EditorSaveLoadUI>() == null)
                gameObject.AddComponent<EditorSaveLoadUI>();
            if (GetComponent<EditorLaunchUI>() == null)
                gameObject.AddComponent<EditorLaunchUI>();
            // Plan 071c: who sits where at launch.
            if (GetComponent<EditorCrewUI>() == null)
                gameObject.AddComponent<EditorCrewUI>();
        }

        /// <summary>
        /// Rebuild <see cref="CurrentFrame"/> from <see cref="Draft"/>'s current snapshot, then
        /// drive <see cref="PreviewRenderer"/> from it (Block 4). Call this after every
        /// attach/detach — Block 6 owns that call site; this block only defines the method and
        /// calls it once at <see cref="Start"/> so an empty draft still produces a valid
        /// (empty-vessel) frame rather than leaving <see cref="CurrentFrame"/> null.
        /// </summary>
        public void RebuildPreview()
        {
            var snapshot = Draft.Snapshot();

            // Log all part poses for debugging
            for (int i = 0; i < snapshot.Parts.Count; i++)
            {
                var part = snapshot.Parts[i];
                Debug.Log($"[VesselEditorController] Part {i} '{part.PartName}': assembly pos={part.LocalPose.Position} rot={part.LocalPose.Rotation}");
            }

            var vessels = snapshot.Parts.Count == 0
                ? Array.Empty<RenderVesselSnapshot>()
                : new[]
                {
                    SimPresentationAdapter.BuildVesselSnapshot(
                        index: 0,
                        name: "Draft",
                        assemblyParts: snapshot.Parts,
                        rebaseToCentreOfMass: false),
                };

            CurrentFrame = new RenderFrameSnapshot(
                universalTime: 0.0,
                cameraOriginInertial: Vec3.Zero,
                bodies: Array.Empty<RenderBodySnapshot>(),
                vessels: vessels);

            PreviewRenderer.UpdateFromSnapshot(
                CurrentFrame.Vessels.Count > 0 ? CurrentFrame.Vessels[0] : (RenderVesselSnapshot?)null,
                Draft.Entries);

            // Parts not connected to the root tree are "parked" on the canvas —
            // render them with a cool tint and reduced brightness so the user can see they
            // are inactive. Connected parts are left fully opaque and colour-accurate.
            var instances = PreviewRenderer.Instances;
            for (var i = 0; i < instances.Count && i < Draft.Entries.Count; i++)
            {
                if (instances[i] == null) continue;
                var connected = Draft.IsConnectedToRoot(Draft.Entries[i].EntryId);
                SetRendererColour(
                    instances[i].transform,
                    colour: connected ? Color.white : tintColor);
            }
        }

        private static readonly Color HighlightColor = new Color(1f, 0.75f, 0.15f, 1f);

        /// <summary>
        /// Tint (or un-tint) the rendered instances for a set of draft entries — used by
        /// <c>EditorStagingUI</c>'s hover (docs/plans/018-editor-staging.md: distinguishing
        /// stages that share the same kind of engines/decouplers needs a way to see which
        /// physical parts a stage or a single part chip actually refers to). Looks up each
        /// entry's rendered instance the same index-parallel way <see cref="RebuildPreview"/>
        /// itself does (<c>PreviewRenderer.Instances[i]</c> ↔ <c>Draft.Entries[i]</c>) — there is
        /// no separate id→instance map to keep in sync. Turning a highlight off restores the
        /// part's normal colour (white if connected to root, <see cref="tintColor"/> if parked),
        /// not a hardcoded white, so un-hovering a parked part doesn't wrongly brighten it.
        /// </summary>
        public void SetHighlight(IReadOnlyCollection<string> entryIds, bool highlighted)
        {
            if (entryIds == null || entryIds.Count == 0)
                return;

            var instances = PreviewRenderer.Instances;
            for (var i = 0; i < instances.Count && i < Draft.Entries.Count; i++)
            {
                if (instances[i] == null)
                    continue;
                var entry = Draft.Entries[i];
                if (!entryIds.Contains(entry.EntryId))
                    continue;

                if (highlighted)
                {
                    SetRendererColour(instances[i].transform, HighlightColor);
                }
                else
                {
                    var connected = Draft.IsConnectedToRoot(entry.EntryId);
                    SetRendererColour(instances[i].transform, connected ? Color.white : tintColor);
                }
            }
        }

        /// <summary>
        /// Removes all parts from the draft and rebuilds the preview to an empty state.
        /// Also clears any active gizmo selection.
        /// </summary>
        public void ClearDraft()
        {
            // Discard any active in-hand ghost before clearing the draft so the
            // PlacementController does not restore a pick-up against a now-empty draft.
            var placement = FindFirstObjectByType<PlacementController>();
            if (placement != null)
                placement.DiscardInHand();

            Draft.Clear();

            var gizmo = GetComponent<EditorOffsetGizmo>();
            if (gizmo != null)
                gizmo.ClearSelection();

            RebuildPreview();
            Debug.Log("[Periapsis] Draft cleared.");
        }

        /// <summary>
        /// Replace the current draft wholesale with <paramref name="newDraft"/> — used by
        /// <c>EditorSaveLoadUI</c> (018d) after <c>EditorAssemblyDraftCraftLoader</c> has built a
        /// fresh draft from a loaded <c>.craft</c> file. Follows the same discard-then-rebuild
        /// shape as <see cref="ClearDraft"/> (drop any in-hand ghost, clear gizmo selection,
        /// rebuild the preview) but swaps in <paramref name="newDraft"/> instead of clearing
        /// the existing instance in place, since the loader populates a new
        /// <see cref="EditorAssemblyDraft"/> directly rather than mutating this one.
        /// </summary>
        public void ReplaceDraft(EditorAssemblyDraft newDraft)
        {
            if (newDraft == null)
                throw new ArgumentNullException(nameof(newDraft));

            // Discard any active in-hand ghost before swapping the draft, same as ClearDraft.
            var placement = FindFirstObjectByType<PlacementController>();
            if (placement != null)
                placement.DiscardInHand();

            Draft = newDraft;

            var gizmo = GetComponent<EditorOffsetGizmo>();
            if (gizmo != null)
                gizmo.ClearSelection();

            RebuildPreview();
            Debug.Log("[Periapsis] Draft loaded.");
        }

        private static readonly Color tintColor = new Color(0.4f, 0.55f, 0.75f, 0.95f);

        /// <summary>
        /// Colour every material of every renderer under <paramref name="root"/>.
        /// Uses <c>renderer.materials</c> (per-instance) so changes only affect this clone.
        /// Attach-node discs (<c>node_*</c>) keep their own blue and are left alone.
        /// </summary>
        private static void SetRendererColour(Transform root, Color colour)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (renderer.gameObject.name.StartsWith("node_"))
                    continue;

                var mats = renderer.materials;
                for (var i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null) continue;

                    if (IsOriginalTranslucentCapable(mat))
                    {
                        SetOriginalColour(mat, colour);
                        continue;
                    }

                    mat.color = colour;
                    var shouldBeTransparent = mat.HasProperty("_Mode") && colour.a < 0.999f;
                    SetStandardFade(mat, shouldBeTransparent);
                }
            }
        }

        // Plan 216: the authored _Color of each original-shader material instance, so white restores it.
        private static readonly Dictionary<int, Color> AuthoredColours = new Dictionary<int, Color>();

        /// <summary>
        /// Plan 216: a material on one of the install's own shaders (docs/27) exposes <c>_Opacity</c> and has no
        /// Standard <c>_Mode</c>; translucency goes through <c>_Opacity</c> instead of a blend-mode switch.
        /// </summary>
        private static bool IsOriginalTranslucentCapable(Material mat) =>
            mat.HasProperty("_Opacity") && !mat.HasProperty("_Mode");

        /// <summary>
        /// Tint as the authored colour times <paramref name="colour"/>'s RGB, and translucency as <c>_Opacity</c> =
        /// its alpha (docs/02 §9: the gameplay-state property for editor translucency).
        /// </summary>
        private static void SetOriginalColour(Material mat, Color colour)
        {
            var id = mat.GetInstanceID();
            if (!AuthoredColours.TryGetValue(id, out var authored))
            {
                authored = mat.HasProperty("_Color") ? mat.GetColor("_Color") : Color.white;
                AuthoredColours[id] = authored;
            }
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", new Color(authored.r * colour.r, authored.g * colour.g, authored.b * colour.b, authored.a));
            SetOriginalOpacity(mat, colour.a);
        }

        /// <summary>
        /// The original part shaders blend by <c>_Opacity</c> but sit in the opaque queue, where they draw before what is
        /// behind them and so have nothing to blend with (measured, plan 216). Below 1 they move to the transparent queue;
        /// at 1 they return to the shader's own.
        /// </summary>
        private static void SetOriginalOpacity(Material mat, float opacity)
        {
            mat.SetFloat("_Opacity", opacity);
            mat.renderQueue = opacity < 0.999f ? (int)RenderQueue.Transparent : -1;
        }

        /// <summary>
        /// Set the alpha on every material of every renderer under <paramref name="root"/>.
        /// Kept for backwards compatibility; use <see cref="SetRendererColour"/> instead.
        /// </summary>
        private static void SetRendererAlpha(Transform root, float alpha)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                var mats = renderer.materials;
                for (var i = 0; i < mats.Length; i++)
                {
                    var mat = mats[i];
                    if (mat == null)
                        continue;
                    SetMaterialAlpha(mat, alpha);
                }
            }
        }

        private static void SetMaterialAlpha(Material mat, float alpha)
        {
            if (IsOriginalTranslucentCapable(mat))
            {
                SetOriginalOpacity(mat, alpha);
                return;
            }

            if (mat.HasProperty("_Color"))
            {
                var c = mat.color;
                c.a = alpha;
                mat.color = c;
            }

            if (mat.HasProperty("_Mode"))
                SetStandardFade(mat, alpha < 0.999f);
        }

        /// <summary>
        /// Built-in Standard: Opaque (<c>_Mode</c> 0) vs Fade (<c>_Mode</c> 2). Fade keeps
        /// the albedo tinted by <c>_Color.a</c>; Opaque discards alpha.
        /// </summary>
        private static void SetStandardFade(Material mat, bool fade)
        {
            if (fade)
            {
                mat.SetFloat("_Mode", 2f);
                mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 3000;
            }
            else
            {
                mat.SetFloat("_Mode", 0f);
                mat.SetInt("_SrcBlend", (int)BlendMode.One);
                mat.SetInt("_DstBlend", (int)BlendMode.Zero);
                mat.SetInt("_ZWrite", 1);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.DisableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = -1;
            }
        }
    }
}
