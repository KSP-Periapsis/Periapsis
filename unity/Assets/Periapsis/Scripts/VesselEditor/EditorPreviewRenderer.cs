using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Builds and poses the GameObjects for one vessel's parts directly from a
    /// <see cref="RenderVesselSnapshot"/>, with no live flight session
    /// (docs/plans/017-editor-catalogue-and-attach.md Solution §6 correction). This is
    /// deliberately a much smaller sibling of <c>PartVesselRenderer</c>: it reuses only the one
    /// part of that pipeline that has no session coupling — <see cref="PartRegistry"/>'s
    /// template/clone API — to clone and pose parts. <c>PartVesselRenderer</c> itself is
    /// flight-only (<c>[RequireComponent(typeof(DemoFreePlayHost))]</c>, reads
    /// <c>_host.Session.CurrentControls</c>/<c>_host.Session.World</c> for gimbal/thrust/
    /// body-relative logic) and is neither modified nor instantiated here.
    ///
    /// Parts sit neutral and unpowered on the hangar floor: no gimbal, shroud, or
    /// thrust-exhaust animation. That is correct for a static craft-builder preview, not a
    /// missing feature — nothing here reads engine/control state because none exists in this
    /// scene.
    ///
    /// Diffs by list index against the previously-instantiated clones rather than destroying
    /// and rebuilding the whole hierarchy on every <see cref="UpdateFromSnapshot"/> call: an
    /// index whose part name is unchanged from last time is only re-posed; a changed, newly
    /// added, or previously-failed-to-load index gets a fresh clone; indices beyond the new
    /// snapshot's part count are released back to <see cref="PartRegistry"/>.
    /// </summary>
    public class EditorPreviewRenderer : MonoBehaviour
    {
        /// <summary>Clone currently instantiated at each index (parallel to <see cref="_instancedPartNames"/>).</summary>
        private readonly List<GameObject> _instances = new List<GameObject>();

        /// <summary>Part name the clone at each index was built from, or null if that slot failed to load.</summary>
        private readonly List<string> _instancedPartNames = new List<string>();

        /// <summary>
        /// The GameObjects this renderer currently has instantiated, in the same order as the
        /// most recent snapshot's <c>Parts</c> list (a null entry marks a part whose clone
        /// failed to load). A later block (placement/raycast, per the task doc's Block 6) can
        /// raycast against these directly — <see cref="PartRegistry"/>'s clones already carry
        /// the colliders loaded from each part's model (see <c>PartLoader</c>'s
        /// collider-node handling), or map a raycast hit's <c>GameObject</c> back to a part
        /// index via this list.
        /// </summary>
        public IReadOnlyList<GameObject> Instances => _instances;

        /// <summary>Rebuild/repose this renderer's clones from <paramref name="vessel"/>'s parts. A null
        /// vessel, or one whose <c>Parts</c> is null (per <see cref="RenderVesselSnapshot"/>'s
        /// own contract: null means "no assembly data supplied", never an empty-list stand-in),
        /// clears every clone this renderer owns.</summary>
        /// <param name="vessel">The vessel snapshot to render.</param>
        /// <param name="draftEntries">Optional entries from the editor draft. When provided,
        /// attach-node connections are used for shroud/fairing visibility instead of
        /// position-based heuristics (docs/01 §7.1).</param>
        public void UpdateFromSnapshot(RenderVesselSnapshot? vessel, IReadOnlyList<EditorAssemblyDraftEntry>? draftEntries = null)
        {
            var parts = vessel?.Parts;
            if (parts == null)
            {
                ClearAll();
                return;
            }

            Debug.Log($"[EditorPreviewRenderer] UpdateFromSnapshot: {parts.Count} parts");

            var registry = PartRegistry.Instance;

            // Trim any trailing clones beyond the new part count.
            while (_instances.Count > parts.Count)
            {
                ReleaseLast();
            }

            for (var i = 0; i < parts.Count; i++)
            {
                var part = parts[i];

                if (i >= _instances.Count)
                {
                    _instances.Add(null);
                    _instancedPartNames.Add(null);
                }

                var needsReplace = _instances[i] == null || _instancedPartNames[i] != part.PartName;
                if (needsReplace)
                {
                    ReplaceAt(i, part, registry);
                }

                if (_instances[i] != null)
                {
                    Pose(_instances[i], part);
                }
            }

            // Block 6: Shroud/fairing visibility based on actual node connections.
            // Engines should only show their fairings when there's a part attached below them
            // (to the bottom stack node). Uses draft entries when available; falls back to
            // Z-position heuristic when not (e.g., flight rendering via PartVesselRenderer).
            if (draftEntries != null && draftEntries.Count > 0 && registry != null)
            {
                ApplyShroudVisibilityByNode(parts, draftEntries);
            }
        }

        private void ReplaceAt(int index, RenderPartSnapshot part, PartRegistry registry)
        {
            if (_instances[index] != null && registry != null)
            {
                registry.ReleaseClone(_instances[index]);
            }

            var clone = registry != null ? registry.LoadForSlot(part.PartName) : null;
            if (clone == null)
            {
                Debug.LogWarning($"[EditorPreviewRenderer] Failed to load part: '{part.PartName}'");
            }
            else
            {
                clone.transform.SetParent(transform, worldPositionStays: false);
                EnsureCollider(clone);
                Debug.Log($"[EditorPreviewRenderer] Loaded part '{part.PartName}' at index {index}, pose: pos={part.VesselBodyLocalPosition} rot={part.VesselBodyLocalRotation}");
            }

            _instances[index] = clone;
            _instancedPartNames[index] = part.PartName;
        }

        private void ReleaseLast()
        {
            var last = _instances.Count - 1;
            var registry = PartRegistry.Instance;
            if (_instances[last] != null && registry != null)
            {
                registry.ReleaseClone(_instances[last]);
            }

            _instances.RemoveAt(last);
            _instancedPartNames.RemoveAt(last);
        }

        private void ClearAll()
        {
            while (_instances.Count > 0)
            {
                ReleaseLast();
            }
        }

        /// <summary>
        /// Add a BoxCollider on the instance root sized to the visual mesh bounds.
        /// Model <c>COL*</c> MeshColliders are often open cylinders (no caps), so a
        /// ray along the stack axis — clicking the top or bottom of a tank — misses
        /// every triangle. Skipping "already has a collider" left those faces
        /// unpickable. Node-gizmo renderers are excluded from the bounds.
        /// </summary>
        private static void EnsureCollider(GameObject go)
        {
            if (go.GetComponent<BoxCollider>() != null)
                return;

            var renderers = go.GetComponentsInChildren<MeshRenderer>();
            Bounds bounds = default;
            var hasBounds = false;
            for (var i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (r == null || r.gameObject.name.StartsWith("node_"))
                    continue;
                if (!hasBounds)
                {
                    bounds = r.bounds;
                    hasBounds = true;
                }
                else
                    bounds.Encapsulate(r.bounds);
            }

            if (!hasBounds)
                return;

            var box = go.AddComponent<BoxCollider>();
            if (go.GetComponent<EditorPickBox>() == null)
                go.AddComponent<EditorPickBox>();
            // Transform bounds from world to local space. Use lossyScale to avoid rotation
            // artefacts on the size (InverseTransformVector would rotate the extent vector).
            var scale = go.transform.lossyScale;
            box.center = go.transform.InverseTransformPoint(bounds.center);
            box.size = new Vector3(
                Mathf.Abs(bounds.size.x / Mathf.Max(scale.x, 1e-6f)),
                Mathf.Abs(bounds.size.y / Mathf.Max(scale.y, 1e-6f)),
                Mathf.Abs(bounds.size.z / Mathf.Max(scale.z, 1e-6f)));
        }

        /// <summary>
        /// Pose a clone from its vessel-body-local snapshot pose. Position is a straight
        /// double→float per-axis cast (vessel-body-local axes already match Unity's).
        /// <para>
        /// Rotation is ALSO a straight cast, deliberately WITHOUT <c>Quat.ToUnityHandedness()</c>
        /// — unlike <c>PartVesselRenderer.ReposeChildren</c>, which needs that conversion because
        /// its rotations come from parsed <c>.craft</c>/physics state in the sim's own
        /// right-handed convention. Every <see cref="EditorAssemblyDraft"/> entry this renderer
        /// displays is authored entirely through this editor's own Unity gizmo/ghost transforms
        /// (<c>EditorOffsetGizmo</c>/<c>PlacementController</c>'s <c>UnityWorldToAssemblyPose</c>
        /// family, which for the same reason do not apply the handedness flip going in) — there
        /// is no file-parsed data in this pipeline to convert. Applying ToUnityHandedness here
        /// double-converted every rotated part's display, most visibly on a Mirror/Radial
        /// symmetry copy (genuinely rotated relative to its sibling) — see
        /// docs/plans/017c-editor-offset-and-rotate.md.
        /// </para>
        /// </summary>
        private static void Pose(GameObject go, RenderPartSnapshot part)
        {
            // The snapshot carries VESSEL-BODY poses (+Z nose), because
            // SimPresentationAdapter.BuildVesselSnapshot runs every part through
            // CraftAssembly.AssemblyToBodyPose for the flight renderer. The hangar is not the
            // flight frame: its Unity world is the ASSEMBLY (VAB) frame (+Y stack), which is what
            // PlacementController/EditorOffsetGizmo now store and what the .craft writer emits.
            // So undo the change of basis here rather than leaving it undone at the write
            // boundary — see PlacementController.UnityTransformToAssemblyPose's correction note.
            var assembly = CraftAssembly.BodyToAssemblyPose(
                new Periapsis.Sim.Math.Pose(part.VesselBodyLocalPosition, part.VesselBodyLocalRotation));

            var pos = assembly.Position;
            go.transform.localPosition = new Vector3((float)pos.X, (float)pos.Y, (float)pos.Z);

            var rot = assembly.Rotation;
            go.transform.localRotation = new Quaternion((float)rot.X, (float)rot.Y, (float)rot.Z, (float)rot.W);
        }

        // ------------------------------------------------------------------
        // Block 6: Shroud/fairing visibility based on actual node connections
        // ------------------------------------------------------------------

        /// <summary>
        /// Show/hide shroud meshes on engine parts based on whether a child part is actually
        /// attached to their bottom stack node (via draft entries), instead of using the
        /// Z-position heuristic from PartVesselRenderer.ApplyShroudVisibility.
        /// </summary>
        private void ApplyShroudVisibilityByNode(
            IReadOnlyList<RenderPartSnapshot> parts,
            IReadOnlyList<EditorAssemblyDraftEntry> entries)
        {
            // Build a set: parentEntryId → childNodeKeys that are attached below it.
            // We only care when a child uses a BOTTOM node (node_stack_bottom or Base),
            // meaning it sits underneath the parent and the parent should show its fairing.
            var childrenOnBottom = new HashSet<string>();
            foreach (var entry in entries)
            {
                // ParentNodeKey is the node ON THE PARENT that this child attaches to.
                // If it's a bottom node, the child sits below the parent → parent shows fairing.
                if (!string.IsNullOrEmpty(entry.ParentEntryId) && !string.IsNullOrEmpty(entry.ParentNodeKey))
                {
                    if (entry.ParentNodeKey.IndexOf("bottom", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        entry.ParentNodeKey.IndexOf("Base", System.StringComparison.Ordinal) == 0)
                    {
                        childrenOnBottom.Add(entry.ParentEntryId);
                    }
                }
            }

            // For each engine part, toggle shroud visibility based on whether something
            // is attached to its bottom node.
            for (var i = 0; i < parts.Count && i < _instances.Count; i++)
            {
                var clone = _instances[i];
                if (clone == null) continue;

                // Get PartDefinition by name lookup through the registry template cache
                var partName = parts[i].PartName;
                var registry = PartRegistry.Instance;
                var partDef = registry != null && registry.TryGetTemplate(partName, out var tmpl)
                    ? tmpl?.GetPartDefinition()
                    : null;
                if (partDef == null) continue;

                // Skip non-engine parts
                if (!EnginePartData.TryParseJettison(partDef, out var jettisons))
                    continue;

                // Check if any child is attached below this engine
                var parentId = entries.Count > i ? entries[i].EntryId : null;
                bool hasChildOnBottom = !string.IsNullOrEmpty(parentId) && childrenOnBottom.Contains(parentId);

                // Toggle shroud meshes: show ONLY when something is attached below
                if (jettisons.Count > 0 && jettisons[0].JettisonNames.Length > 0)
                {
                    var jettisonName = jettisons[0].JettisonNames[0];
                    var shroudTransform = FindChildInHierarchy(clone.transform, jettisonName);
                    if (shroudTransform != null)
                    {
                        shroudTransform.gameObject.SetActive(hasChildOnBottom);
                    }
                }
            }
        }

        /// <summary>Find a child transform by name (recursive search). Same utility as PartVesselRenderer.</summary>
        private static Transform FindChildInHierarchy(Transform parent, string name)
        {
            if (parent == null || string.IsNullOrEmpty(name))
                return null;

            var direct = parent.Find(name);
            if (direct != null)
                return direct;

            for (var i = 0; i < parent.childCount; i++)
            {
                var found = FindChildInHierarchy(parent.GetChild(i), name);
                if (found != null)
                    return found;
            }

            return null;
        }
    }

    /// <summary>
    /// Marker on the bounds box <see cref="EditorPreviewRenderer"/> adds for pick-up.
    /// Surface-attach raycasts skip this collider and use the part's mesh collider so a
    /// tank hull stays round instead of following the box.
    /// </summary>
    public sealed class EditorPickBox : MonoBehaviour
    {
    }
}
