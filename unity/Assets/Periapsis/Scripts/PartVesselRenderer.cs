using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Reads the latest <see cref="RenderFrameSnapshot"/> from <see cref="DemoFreePlayHost"/>
    /// and renders multi-part vessels.  Each vessel gets one root (posed at the vessel
    /// camera-local position) with one child per <see cref="RenderPartSnapshot"/> from
    /// the sim.  Falls back to per-part placeholder cubes for unloadable types, and to
    /// the legacy single-placeholder root when neither parts nor names are available.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [DefaultExecutionOrder(10)]
    public class PartVesselRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;

        /// <summary>
        /// Vessel index → root GameObject.
        /// Non-placeholder: empty GO with MapIcon + FocusTarget.
        /// Placeholder: cylinder + nose from <see cref="VesselDisplay.CreatePlaceholder"/>.
        /// </summary>
        private readonly Dictionary<int, GameObject> _vesselRoots = new Dictionary<int, GameObject>();

        /// <summary>
        /// Vessel index → child GameObjects (clones from registry or per-part placeholders).
        /// Only populated for non-placeholder roots.
        /// </summary>
        private readonly Dictionary<int, List<GameObject>> _vesselChildren = new Dictionary<int, List<GameObject>>();

        /// <summary>
        /// Vessel index → part-layout signature (joined part names).
        /// When the signature changes, children are rebuilt.
        /// </summary>
        private readonly Dictionary<int, string> _vesselSignatures = new Dictionary<int, string>();

        /// <summary>
        /// Vessel indices that currently use a placeholder root (no parts, no names).
        /// </summary>
        private readonly HashSet<int> _placeholderVessels = new HashSet<int>();

        /// <summary>
        /// Part names that failed to load (don't retry every frame).
        /// </summary>
        private readonly HashSet<string> _failedParts = new HashSet<string>();

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();

            // Disable PlaceholderRenderer if present — we handle vessel rendering
            var placeholder = GetComponent<PlaceholderRenderer>();
            if (placeholder != null)
            {
                placeholder.enabled = false;
            }
        }

        void LateUpdate()
        {
            if (_host == null) return;
            var frame = _host.LastFrame;
            if (frame == null) return;

            UpdateVessels(frame);
        }

        private void UpdateVessels(RenderFrameSnapshot frame)
        {
            if (frame?.Vessels == null) return;

            var registry = PartRegistry.Instance;
            var seen = new HashSet<int>();

            for (var i = 0; i < frame.Vessels.Count; i++)
            {
                var vessel = frame.Vessels[i];
                seen.Add(i);

                var hasParts = vessel.Parts != null && vessel.Parts.Count > 0;
                var hasNames = !hasParts && vessel.PartNames != null && vessel.PartNames.Count > 0;
                var isPlaceholder = !hasParts && !hasNames;

                if (isPlaceholder)
                {
                    // Probe fallback: no parts, no names → single placeholder root
                    EnsurePlaceholderRoot(i, vessel);
                    continue;
                }

                // Non-placeholder: ensure we have an empty root (not a placeholder)
                EnsurePartRoot(i, vessel);

                // Compute signature and rebuild children if layout changed
                var signature = hasParts
                    ? ComputePartsSignature(vessel.Parts)
                    : ComputeNamesSignature(vessel.PartNames);

                if (!_vesselSignatures.TryGetValue(i, out var prevSig) || prevSig != signature)
                {
                    RebuildChildren(i, vessel, registry, hasParts);
                    _vesselSignatures[i] = signature;
                }

                // Repose children every frame (positions/rotations from sim)
                if (hasParts)
                {
                    ReposeChildren(i, vessel);
                }

                // Pose root and apply visuals
                var assemblyExtent = hasParts
                    ? VesselDisplay.ComputeAssemblyExtent(vessel.Parts)
                    : 1f;
                PoseRoot(i, vessel, assemblyExtent, isNonPlaceholder: true);
            }

            // Remove stale vessels
            RemoveStaleVessels(seen);
        }

        // ------------------------------------------------------------------
        // Root management
        // ------------------------------------------------------------------

        /// <summary>
        /// Ensures a non-placeholder root exists for vessel <paramref name="i"/>.
        /// If the current root is a placeholder, it is destroyed and replaced.
        /// </summary>
        private void EnsurePartRoot(int i, RenderVesselSnapshot vessel)
        {
            if (_vesselRoots.TryGetValue(i, out var existing) && existing != null
                && !_placeholderVessels.Contains(i))
            {
                return; // Already a non-placeholder root
            }

            // Destroy old root if it exists (might be a placeholder or stale)
            DestroyVesselRoot(i);

            var root = new GameObject("Vessel_" + i);
            root.transform.SetParent(transform, true);
            VesselDisplay.EnsureMapIcon(root.transform);
            FocusTarget.EnsureOn(root, bodyId: -1, vesselIndex: i);

            _vesselRoots[i] = root;
            _placeholderVessels.Remove(i);
        }

        /// <summary>
        /// Ensures a placeholder root exists for vessel <paramref name="i"/>.
        /// If the current root is a non-placeholder, it is destroyed and replaced.
        /// </summary>
        private void EnsurePlaceholderRoot(int i, RenderVesselSnapshot vessel)
        {
            if (_vesselRoots.TryGetValue(i, out var existing) && existing != null
                && _placeholderVessels.Contains(i))
            {
                // Already a placeholder root — just repose it
                PoseRoot(i, vessel, VesselDisplay.PlaceholderMetres, isNonPlaceholder: false);
                return;
            }

            // Destroy old root if it exists
            DestroyVesselRoot(i);

            var t = VesselDisplay.CreatePlaceholder(
                transform, i, "Vessel_" + i + "_fallback");
            _vesselRoots[i] = t.gameObject;
            _placeholderVessels.Add(i);

            PoseRoot(i, vessel, VesselDisplay.PlaceholderMetres, isNonPlaceholder: false);
        }

        /// <summary>
        /// Destroys the root and all children for vessel <paramref name="i"/>.
        /// </summary>
        private void DestroyVesselRoot(int i)
        {
            // Destroy children first (clones from registry)
            if (_vesselChildren.TryGetValue(i, out var children))
            {
                for (var c = 0; c < children.Count; c++)
                {
                    if (children[c] != null)
                        Destroy(children[c]);
                }
                _vesselChildren.Remove(i);
            }

            // Destroy root (Unity destroys children too, but we already cleaned up
            // our tracking list)
            if (_vesselRoots.TryGetValue(i, out var root) && root != null)
            {
                Destroy(root);
            }
            _vesselRoots.Remove(i);
            _vesselSignatures.Remove(i);
            _placeholderVessels.Remove(i);
        }

        // ------------------------------------------------------------------
        // Children management
        // ------------------------------------------------------------------

        /// <summary>
        /// Destroy old children and create new ones from the vessel's parts or names.
        /// </summary>
        private void RebuildChildren(int i, RenderVesselSnapshot vessel, PartRegistry registry, bool hasParts)
        {
            // Destroy old children
            if (_vesselChildren.TryGetValue(i, out var oldChildren))
            {
                for (var c = 0; c < oldChildren.Count; c++)
                {
                    if (oldChildren[c] != null)
                        Destroy(oldChildren[c]);
                }
                oldChildren.Clear();
            }
            else
            {
                oldChildren = new List<GameObject>();
                _vesselChildren[i] = oldChildren;
            }

            var root = _vesselRoots.TryGetValue(i, out var r) ? r.transform : null;

            if (hasParts && vessel.Parts != null)
            {
                for (var p = 0; p < vessel.Parts.Count; p++)
                {
                    var partName = vessel.Parts[p].PartName;
                    var clone = TryLoadPartClone(partName, registry);
                    if (clone == null)
                        clone = CreatePartPlaceholder(p);
                    clone.transform.SetParent(root, worldPositionStays: false);
                    oldChildren.Add(clone);
                }
            }
            else if (vessel.PartNames != null)
            {
                // Degrade path: names but no positions — children at origin
                for (var p = 0; p < vessel.PartNames.Count; p++)
                {
                    var partName = vessel.PartNames[p];
                    var clone = TryLoadPartClone(partName, registry);
                    if (clone == null)
                        clone = CreatePartPlaceholder(p);
                    clone.transform.SetParent(root, worldPositionStays: false);
                    clone.transform.localPosition = Vector3.zero;
                    clone.transform.localRotation = Quaternion.identity;
                    oldChildren.Add(clone);
                }
            }
        }

        /// <summary>
        /// Update children localPosition and localRotation from the sim part snapshots.
        /// Vessel-body-local positions are +Z forward, +Y up (same as Unity), so we
        /// just cast double → float.  Rotations go through
        /// <c>ToUnityHandedness()</c> to convert from the sim frame.
        /// </summary>
        private void ReposeChildren(int i, RenderVesselSnapshot vessel)
        {
            if (!_vesselChildren.TryGetValue(i, out var children))
                return;
            if (vessel.Parts == null)
                return;

            var count = children.Count < vessel.Parts.Count
                ? children.Count
                : vessel.Parts.Count;

            for (var p = 0; p < count; p++)
            {
                var child = children[p];
                if (child == null) continue;

                var part = vessel.Parts[p];
                var pos = part.VesselBodyLocalPosition;
                child.transform.localPosition = new Vector3(
                    (float)pos.X,
                    (float)pos.Y,
                    (float)pos.Z);

                var uh = part.VesselBodyLocalRotation.ToUnityHandedness();
                child.transform.localRotation = new Quaternion(
                    (float)uh.X,
                    (float)uh.Y,
                    (float)uh.Z,
                    (float)uh.W);
            }
        }

        /// <summary>
        /// Try to load a clone from the registry.  Returns null if the part name is
        /// empty, unknown, or previously failed.
        /// </summary>
        private GameObject TryLoadPartClone(string partName, PartRegistry registry)
        {
            if (string.IsNullOrEmpty(partName))
                return null;
            if (_failedParts.Contains(partName))
                return null;
            if (registry == null)
                return null;

            var clone = registry.LoadForSlot(partName);
            if (clone == null)
            {
                Debug.LogWarning($"[PartVesselRenderer] Failed to load part: '{partName}'");
                _failedParts.Add(partName);
                return null;
            }
            Debug.Log($"[PartVesselRenderer] Loaded part: '{partName}'");
            return clone;
        }

        /// <summary>
        /// Create a small magenta cube placeholder for a part that could not be loaded.
        /// </summary>
        private static GameObject CreatePartPlaceholder(int index)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "PartPlaceholder_" + index;
            go.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);
            var r = go.GetComponent<Renderer>();
            if (r != null)
                r.material.color = new Color(0.95f, 0.2f, 0.95f);
            var c = go.GetComponent<Collider>();
            if (c != null)
                Destroy(c);
            return go;
        }

        // ------------------------------------------------------------------
        // Signature computation
        // ------------------------------------------------------------------

        private static string ComputePartsSignature(IReadOnlyList<RenderPartSnapshot> parts)
        {
            if (parts == null || parts.Count == 0)
                return string.Empty;

            var names = new string[parts.Count];
            for (var i = 0; i < parts.Count; i++)
                names[i] = parts[i].PartName ?? "";
            return string.Join("|", names);
        }

        private static string ComputeNamesSignature(IReadOnlyList<string> names)
        {
            if (names == null || names.Count == 0)
                return string.Empty;

            var safe = new string[names.Count];
            for (var i = 0; i < names.Count; i++)
                safe[i] = names[i] ?? "";
            return string.Join("|", safe);
        }

        // ------------------------------------------------------------------
        // Stale vessel cleanup
        // ------------------------------------------------------------------

        /// <summary>
        /// Destroy roots and children for vessel indices no longer present in the frame.
        /// </summary>
        private void RemoveStaleVessels(HashSet<int> seen)
        {
            var stale = new List<int>();
            foreach (var kv in _vesselRoots)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var idx in stale)
            {
                DestroyVesselRoot(idx);
            }
        }

        // ------------------------------------------------------------------
        // Pose / scale (same DisplayScale as bodies — Factor + Y↔Z)
        // ------------------------------------------------------------------

        /// <summary>
        /// Apply camera-local pose and mesh scale for a vessel root.
        /// Position: Y↔Z then <see cref="DisplayScale.SimToDisplay"/> (× Factor).
        /// Rotation: Y↔Z directions only (no Factor).
        /// For non-placeholder roots the scale is overridden to <c>Factor</c> after
        /// <see cref="VesselDisplay.ApplyVisual"/> so that children (positioned in
        /// vessel-body-local metres) are correctly converted to display units.
        /// </summary>
        private void PoseRoot(int vesselIndex, RenderVesselSnapshot vessel, float meshMetres, bool isNonPlaceholder)
        {
            if (!_vesselRoots.TryGetValue(vesselIndex, out var root) || root == null)
                return;

            var t = root.transform;
            var world = _host != null ? _host.Session?.World : null;
            var origin = _host != null && _host.LastFrame != null
                ? _host.LastFrame.CameraOriginInertial
                : default;
            var cache = new Dictionary<int, UnityEngine.Vector3>(1);
            var session = _host != null ? _host.Session : null;
            var bodyRenderer = GetComponent<BodyRenderer>();
            var landed = session != null
                && vesselIndex == DemoFreePlaySession.PrimaryVesselIndex
                && (session.IsLanded || session.IsCrashed)
                && TryAttachLanded(session, bodyRenderer, t);
            if (!landed)
            {
                t.localPosition = world != null
                    ? DisplayScale.GetVesselDisplayPosition(vesselIndex, world, origin, cache)
                    : CameraLocalToDisplay(vessel.CameraLocalPosition);
            }
            t.localRotation = Quaternion.LookRotation(
                SimToUnityDir(vessel.CameraLocalForward),
                SimToUnityDir(vessel.CameraLocalUp));

            var cam = GetComponent<SolarSystemCamera>();
            var cameraDistance = cam != null ? cam.distance : float.MaxValue;
            var bodyRadius = cam != null ? cam.FocusedBodyDisplayRadius : 0f;
            var closeMul = bodyRenderer != null ? bodyRenderer.closeLodMultiplier : 15f;
            var soiMul = bodyRenderer != null ? bodyRenderer.soiLodMultiplier : 100f;
            var tier = BodyRenderer.ComputeTier(cameraDistance, bodyRadius, closeMul, soiMul);
            var focused = cam != null && cam.focusVesselIndex == vesselIndex;
            var inSolarOrbit = false;
            if (world != null && vesselIndex >= 0 && vesselIndex < world.Vessels.Count)
                inSolarOrbit = VesselDisplay.IsSolarOrbit(world.Vessels[vesselIndex].Vessel.DominantBodyId);
            var sceneCam = cam != null ? cam.UnityCamera : Camera.main;
            VesselDisplay.ApplyVisual(
                t, meshMetres, cameraDistance, focused, tier, inSolarOrbit, sceneCam);

            // For non-placeholder roots, children are positioned in vessel-body-local
            // metres.  Override the root scale to Factor so that child positions are
            // correctly converted from metres to display units.  ApplyVisual uses
            // meshMetres * Factor which would over-scale when meshMetres > 1.
            if (isNonPlaceholder && t.gameObject.activeSelf)
            {
                var mapIcon = t.Find("MapIcon");
                var iconVisible = mapIcon != null && mapIcon.gameObject.activeSelf;
                if (!iconVisible)
                {
                    t.localScale = Vector3.one * WorldScale.Factor;
                }
            }
        }

        static bool TryAttachLanded(DemoFreePlaySession session, BodyRenderer bodyRenderer, Transform target)
        {
            if (bodyRenderer == null)
                return false;
            if (session.IsRestingOnPad)
                return bodyRenderer.TryPlaceOnSessionPad(session, target, false);
            if (!session.TryGetPrimaryRelativeState(out var rel, out var body))
                return false;
            if (body.EquatorialRadius is not double R || R <= 0)
                return false;
            var bodyFixed = BodyFixedFrame.FromInertial(
                rel.Position, body.RotationAngleAt(session.UniversalTime));
            return bodyRenderer.TryPlaceOnBody(body.Id, bodyFixed, R, target, false);
        }

        /// <summary>
        /// Camera-local metres → display position: Y↔Z (sim Z-up → Unity Y-up) then Factor.
        /// Same convention as <see cref="DisplayScale.GetBodyDisplayPosition"/> / orbit samples.
        /// </summary>
        private static Vector3 CameraLocalToDisplay(Periapsis.Sim.Math.Float3 f) =>
            DisplayScale.SimToDisplay(new Vector3(f.X, f.Z, f.Y));

        /// <summary>
        /// Direction only: Y↔Z swap and normalize. Do not scale by Factor.
        /// </summary>
        private static Vector3 SimToUnityDir(Periapsis.Sim.Math.Float3 f)
        {
            var v = new Vector3(f.X, f.Z, f.Y);
            return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.forward;
        }
    }
}
