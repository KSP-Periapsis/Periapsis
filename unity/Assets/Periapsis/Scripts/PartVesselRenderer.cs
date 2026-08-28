using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Parts;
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

        /// <summary>
        /// Vessel index → part index → PartDefinition for engine/shroud/gimbal lookups.
        /// Populated during RebuildChildren, used during ReposeChildren.
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, PartDefinition>> _vesselPartDefs =
            new Dictionary<int, Dictionary<int, PartDefinition>>();

        /// <summary>
        /// Vessel index → part index → smoothed gimbal angles (pitch, yaw) in degrees.
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, Vector2>> _gimbalState =
            new Dictionary<int, Dictionary<int, Vector2>>();

        /// <summary>
        /// Vessel index → part index → exhaust effect component.
        /// </summary>
        private readonly Dictionary<int, Dictionary<int, EngineExhaustEffect>> _exhaustEffects =
            new Dictionary<int, Dictionary<int, EngineExhaustEffect>>();

        /// <summary>
        /// Vessel index → ground offset (metres along the vessel-body stack axis, +Z) that
        /// lifts the assembly so its lowest rendered geometry sits at the vessel root — the
        /// point the sim places on the pad deck / contact radius.  Computed once per part
        /// layout in <see cref="RebuildChildren"/>, applied every frame in
        /// <see cref="ReposeChildren"/> and to the focus target.
        /// </summary>
        private readonly Dictionary<int, float> _verticalOffsets =
            new Dictionary<int, float>();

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

            // Clean up Block 6/7/8 tracking state
            _vesselPartDefs.Remove(i);
            _gimbalState.Remove(i);
            _exhaustEffects.Remove(i);
            _verticalOffsets.Remove(i);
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

            // Clear per-vessel tracking state (Block 6/7/8)
            _vesselPartDefs.Remove(i);
            _gimbalState.Remove(i);
            _exhaustEffects.Remove(i);
            _verticalOffsets.Remove(i);

            var root = _vesselRoots.TryGetValue(i, out var r) ? r.transform : null;

            // Tracking dictionaries for this vessel's parts
            var partDefs = new Dictionary<int, PartDefinition>();
            var gimbalAngles = new Dictionary<int, Vector2>();
            var exhaustMap = new Dictionary<int, EngineExhaustEffect>();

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

                    // Resolve PartDefinition for engine feature setup
                    var partDef = GetPartDefinitionForName(partName, registry);
                    if (partDef != null)
                        partDefs[p] = partDef;

                    // Block 6: shroud visibility
                    if (partDef != null)
                        ApplyShroudVisibility(clone, partDef, p, vessel.Parts);

                    // Block 7: initialise gimbal state
                    gimbalAngles[p] = Vector2.zero;

                    // Block 8: exhaust effect
                    if (partDef != null && HasEngineModule(partDef))
                    {
                        var thrustT = FindThrustTransform(clone, partDef);
                        if (thrustT != null)
                        {
                            var color = EngineExhaustEffect.GetExhaustColor(partDef);
                            var effect = EngineExhaustEffect.Create(thrustT, color);
                            if (effect != null)
                                exhaustMap[p] = effect;
                        }
                    }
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

                    var partDef = GetPartDefinitionForName(partName, registry);
                    if (partDef != null)
                        partDefs[p] = partDef;
                    gimbalAngles[p] = Vector2.zero;
                }
            }

            // Compute the ground offset ONCE (not every frame).  This lifts the craft so
            // its lowest rendered point sits at the root, which BodyRenderer.TryPlaceOnBody
            // puts on the pad deck / contact radius.  Runs after the loop above so the
            // shroud meshes ApplyShroudVisibility hid are already excluded.
            var groundOffset = hasParts
                ? ComputeGroundOffset(oldChildren, vessel.Parts)
                : 0f;
            _verticalOffsets[i] = groundOffset;

            // Create FocusTarget child at approximate centre of mass (average of part positions)
            // so the camera focuses on the craft centre rather than the root (pad surface).
            // Carries the same ground offset ReposeChildren applies to the parts, so the
            // camera does not aim below the craft.
            if (hasParts && vessel.Parts != null && vessel.Parts.Count > 0 && root != null)
            {
                var comLocal = Vector3.zero;
                for (var p = 0; p < vessel.Parts.Count; p++)
                {
                    comLocal += new Vector3(
                        (float)vessel.Parts[p].VesselBodyLocalPosition.X,
                        (float)vessel.Parts[p].VesselBodyLocalPosition.Y,
                        (float)vessel.Parts[p].VesselBodyLocalPosition.Z);
                }
                comLocal /= vessel.Parts.Count;
                comLocal.z += groundOffset;

                // Remove FocusTarget from root (EnsurePartRoot placed one there) so
                // GetComponentInChildren finds the child CoM target instead.
                var rootFT = root.GetComponent<FocusTarget>();
                if (rootFT != null)
                    Destroy(rootFT);

                // Create or update FocusTarget child at CoM
                var focusTarget = root.GetComponentInChildren<FocusTarget>();
                if (focusTarget == null)
                {
                    var focusGo = new GameObject("FocusTarget");
                    focusGo.transform.SetParent(root, false);
                    focusTarget = focusGo.AddComponent<FocusTarget>();
                }
                focusTarget.vesselIndex = i;
                focusTarget.bodyId = -1;
                focusTarget.transform.localPosition = comLocal;
            }

            // Store tracking state
            if (partDefs.Count > 0) _vesselPartDefs[i] = partDefs;
            if (gimbalAngles.Count > 0) _gimbalState[i] = gimbalAngles;
            if (exhaustMap.Count > 0) _exhaustEffects[i] = exhaustMap;
        }

        /// <summary>
        /// Update children localPosition and localRotation from the sim part snapshots.
        /// Vessel-body-local positions are +Z forward, +Y up (same as Unity), so we
        /// just cast double → float.  Rotations go through
        /// <see cref="ToUnityPartRotation"/>, which restores the model-frame composition
        /// the body-frame conjugation drops (see that method's note).
        /// </summary>
        private void ReposeChildren(int i, RenderVesselSnapshot vessel)
        {
            if (!_vesselChildren.TryGetValue(i, out var children))
                return;
            if (vessel.Parts == null)
                return;
            if (!_vesselRoots.TryGetValue(i, out var root) || root == null)
                return;

            var count = children.Count < vessel.Parts.Count
                ? children.Count
                : vessel.Parts.Count;

            // Read throttle and steering from the session (Blocks 7/8)
            var throttle = 0f;
            var pitchRate = 0.0;
            var yawRate = 0.0;
            if (_host != null && _host.Session != null)
            {
                var controls = _host.Session.CurrentControls;
                throttle = (float)controls.Throttle;
                pitchRate = controls.PitchRate;
                yawRate = controls.YawRate;
            }

            _vesselPartDefs.TryGetValue(i, out var partDefs);
            _gimbalState.TryGetValue(i, out var gimbalAngles);
            _exhaustEffects.TryGetValue(i, out var exhaustMap);

            // Pre-computed ground offset (once per part layout, in RebuildChildren).
            // Applied along +Z — the vessel-body stack axis (assembly +Y → body +Z, see
            // CraftAssembly.AssemblyToBodyPosition), which PoseRoot aims radially outward.
            // The earlier version of this offset was measured (and applied) along +Y and
            // was therefore disabled as "the craft floats too high": +Y is a lateral axis
            // here, so it never described the craft's height at all.
            float groundOffset;
            _verticalOffsets.TryGetValue(i, out groundOffset);

            for (var p = 0; p < count; p++)
            {
                var child = children[p];
                if (child == null) continue;

                var part = vessel.Parts[p];
                var pos = part.VesselBodyLocalPosition;
                child.transform.localPosition = new Vector3(
                    (float)pos.X,
                    (float)pos.Y,
                    (float)pos.Z + groundOffset);

                child.transform.localRotation = ToUnityPartRotation(part.VesselBodyLocalRotation);

                // Block 7: gimbal animation (always called so gimbals return to neutral when throttle = 0)
                if (partDefs != null && gimbalAngles != null
                    && partDefs.TryGetValue(p, out var gimbalDef))
                {
                    ApplyGimbalAnimation(child, gimbalDef, p, throttle, pitchRate, yawRate, gimbalAngles);
                }

                // Block 8: exhaust effect update
                if (exhaustMap != null && exhaustMap.TryGetValue(p, out var exhaust))
                {
                    exhaust.UpdateEffect(throttle, throttle > 0.001f);
                }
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
        // Block 6: Shroud visibility
        // ------------------------------------------------------------------

        /// <summary>
        /// Check whether the part has a jettison/shroud module and hide the shroud
        /// meshes when the bottom node is occupied by another part.
        /// The vessel body frame has +Z as the stack/nose direction (assembly +Y → body +Z).
        /// "Below" means lower Z.
        /// </summary>
        private static void ApplyShroudVisibility(GameObject clone, PartDefinition partDef,
            int partIndex, IReadOnlyList<RenderPartSnapshot> allParts)
        {
            if (!EnginePartData.TryParseJettison(partDef, out var jettisons))
                return;

            // Determine if the bottom node is occupied: any other part below this one (lower Z)
            var thisZ = (float)allParts[partIndex].VesselBodyLocalPosition.Z;
            bool bottomOccupied = false;
            for (var j = 0; j < allParts.Count; j++)
            {
                if (j == partIndex) continue;
                var otherZ = (float)allParts[j].VesselBodyLocalPosition.Z;
                if (otherZ < thisZ)
                {
                    bottomOccupied = true;
                    break;
                }
            }

            // Toggle shroud meshes based on bottom node occupancy
            // For now, just use the first jettison's first name (some parts have multiple fairings)
            if (jettisons.Count > 0 && jettisons[0].JettisonNames.Length > 0)
            {
                var jettisonName = jettisons[0].JettisonNames[0];
                var shroudTransform = FindChildInHierarchy(clone.transform, jettisonName);
                if (shroudTransform != null)
                {
                    shroudTransform.gameObject.SetActive(!bottomOccupied);
                }
            }
        }

        // ------------------------------------------------------------------
        // Block 7: Gimbal animation
        // ------------------------------------------------------------------

        /// <summary>
        /// Apply gimbal rotation to the engine's gimbal transform.
        /// Tilts toward the steering direction, clamped to the gimbal range cone.
        /// Uses exponential smoothing for natural-looking motion.
        /// </summary>
        private static void ApplyGimbalAnimation(GameObject clone, PartDefinition partDef,
            int partIndex, float throttle, double pitchRate, double yawRate,
            Dictionary<int, Vector2> gimbalAngles)
        {
            if (!EnginePartData.TryParseGimbal(partDef, out var gimbals))
                return;

            // Reference max rate for normalising steering input to [-1, 1]
            const double ReferenceMaxRate = 0.15;

            foreach (var gimbal in gimbals)
            {
                if (string.IsNullOrEmpty(gimbal.GimbalTransformName))
                    continue;

                var gimbalTransform = FindChildInHierarchy(clone.transform, gimbal.GimbalTransformName);
                if (gimbalTransform == null)
                    continue;

                var range = (float)gimbal.GimbalRangeDegrees;

                float targetPitch, targetYaw;
                if (throttle > 0.001f)
                {
                    // Normalise steering input to [-1, 1] and clamp
                    var normPitch = (float)System.Math.Max(-1.0, System.Math.Min(1.0, pitchRate / ReferenceMaxRate));
                    var normYaw = (float)System.Math.Max(-1.0, System.Math.Min(1.0, yawRate / ReferenceMaxRate));
                    targetPitch = normPitch * range;
                    targetYaw = normYaw * range;
                }
                else
                {
                    // No throttle: return to neutral
                    targetPitch = 0f;
                    targetYaw = 0f;
                }

                // Smooth toward target
                var current = gimbalAngles.ContainsKey(partIndex) ? gimbalAngles[partIndex] : Vector2.zero;
                var smoothing = 8f; // Higher = snappier response
                var smoothedPitch = Mathf.Lerp(current.x, targetPitch, smoothing * Time.deltaTime);
                var smoothedYaw = Mathf.Lerp(current.y, targetYaw, smoothing * Time.deltaTime);
                gimbalAngles[partIndex] = new Vector2(smoothedPitch, smoothedYaw);

                // Apply local rotation: pitch about X, yaw about Y
                gimbalTransform.localRotation = Quaternion.Euler(smoothedPitch, smoothedYaw, 0f);
            }
        }

        // ------------------------------------------------------------------
        // Block 8: Exhaust helpers
        // ------------------------------------------------------------------

        /// <summary>
        /// Find the thrust transform for exhaust effect placement.
        /// Cascade: StockEngineSpec.ThrustVectorTransformName → gimbal transform → bottom-most child → part origin.
        /// </summary>
        private static Transform FindThrustTransform(GameObject clone, PartDefinition partDef)
        {
            // 1. Try thrustVectorTransformName from engine module
            var thrustName = GetThrustVectorTransformName(partDef);
            if (!string.IsNullOrEmpty(thrustName))
            {
                var t = FindChildInHierarchy(clone.transform, thrustName);
                if (t != null) return t;
            }

            // 2. Fall back to gimbal transform name
            if (EnginePartData.TryParseGimbal(partDef, out var gimbals) && gimbals.Count > 0)
            {
                var gimbalName = gimbals[0].GimbalTransformName;
                if (!string.IsNullOrEmpty(gimbalName))
                {
                    var t = FindChildInHierarchy(clone.transform, gimbalName);
                    if (t != null) return t;
                }
            }

            // 3. Fall back to bottom-most named child
            Transform lowest = null;
            float lowestY = float.MaxValue;
            for (var i = 0; i < clone.transform.childCount; i++)
            {
                var child = clone.transform.GetChild(i);
                if (child.localPosition.y < lowestY)
                {
                    lowestY = child.localPosition.y;
                    lowest = child;
                }
            }
            if (lowest != null)
                return lowest;

            // 4. Fall back to part origin
            return clone.transform;
        }

        /// <summary>
        /// Check whether a part definition has a ModuleEngines or ModuleEnginesFX block.
        /// </summary>
        private static bool HasEngineModule(PartDefinition partDef)
        {
            if (partDef?.SourceNode == null) return false;
            foreach (var child in partDef.SourceNode.Nodes)
            {
                if (child.Name != "MODULE") continue;
                var names = child.GetValues("name");
                if (names.Count == 0) continue;
                var moduleName = names[0].Trim();
                if (moduleName == "ModuleEngines" || moduleName == "ModuleEnginesFX")
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Parse thrustVectorTransformName from the first engine module in the part definition.
        /// </summary>
        private static string GetThrustVectorTransformName(PartDefinition partDef)
        {
            if (partDef?.SourceNode == null) return null;
            foreach (var child in partDef.SourceNode.Nodes)
            {
                if (child.Name != "MODULE") continue;
                var names = child.GetValues("name");
                if (names.Count == 0) continue;
                var moduleName = names[0].Trim();
                if (moduleName != "ModuleEngines" && moduleName != "ModuleEnginesFX") continue;

                var vals = child.GetValues("thrustVectorTransformName");
                if (vals.Count > 0 && !string.IsNullOrEmpty(vals[0]))
                    return vals[0].Trim();
                return null;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Shared helpers
        // ------------------------------------------------------------------

        /// <summary>
        /// Get the PartDefinition for a part name from the registry's cached template.
        /// </summary>
        private static PartDefinition GetPartDefinitionForName(string partName, PartRegistry registry)
        {
            if (string.IsNullOrEmpty(partName) || registry == null)
                return null;
            var template = registry.LoadPart(partName);
            return template?.GetPartDefinition();
        }

        /// <summary>
        /// Search for a child transform by name in the clone hierarchy.
        /// Direct child lookup first, then recursive.
        /// </summary>
        private static Transform FindChildInHierarchy(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name))
                return null;

            // Direct child (fast path)
            var direct = root.Find(name);
            if (direct != null)
                return direct;

            // Recursive search
            return FindChildRecursiveStatic(root, name);
        }

        private static Transform FindChildRecursiveStatic(Transform parent, string name)
        {
            for (var i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.name == name)
                    return child;
                var found = FindChildRecursiveStatic(child, name);
                if (found != null)
                    return found;
            }
            return null;
        }

        // ------------------------------------------------------------------
        // Ground offset (sit the assembly on the deck, whatever its root is)
        // ------------------------------------------------------------------

        /// <summary>
        /// Distance (metres) the assembly must be lifted along the vessel-body stack axis
        /// (+Z) so that no rendered geometry is below the vessel root.  Derived from the
        /// real meshes and the sim's own part poses, so it holds for any craft height and
        /// for a root part anywhere in the stack (nose-rooted craft from the vessel editor
        /// have the whole assembly at negative Z; a <c>.craft</c> file's absolute editor
        /// coordinates put it well above).  Returns 0 only when no mesh was measurable.
        /// </summary>
        private static float ComputeGroundOffset(
            List<GameObject> children, IReadOnlyList<RenderPartSnapshot> parts)
        {
            if (children == null || parts == null)
                return 0f;

            var count = children.Count < parts.Count ? children.Count : parts.Count;
            var lowest = float.MaxValue;

            for (var p = 0; p < count; p++)
            {
                var child = children[p];
                if (child == null) continue;

                var pos = parts[p].VesselBodyLocalPosition;
                var partPosition = new Vector3((float)pos.X, (float)pos.Y, (float)pos.Z);
                var partRotation = ToUnityPartRotation(parts[p].VesselBodyLocalRotation);

                // The clone root's own position/rotation are rewritten every frame by
                // ReposeChildren, so only its scale belongs in the chain; the part pose
                // from the sim replaces the rest.  Composing local TRS by hand (rather
                // than reading world-space Renderer.bounds) keeps the measurement clear
                // of the 1e-6 display scale on the vessel root.
                var toRoot = Matrix4x4.TRS(partPosition, partRotation, Vector3.one)
                    * Matrix4x4.Scale(child.transform.localScale);

                var partLowest = float.MaxValue;
                AccumulateLowestZ(child.transform, toRoot, ref partLowest);

                // No mesh (placeholder cube aside, an unloadable part): the part origin is
                // the only honest sample.
                if (partLowest == float.MaxValue)
                    partLowest = partPosition.z;

                if (partLowest < lowest)
                    lowest = partLowest;
            }

            // Signed both ways on purpose: a nose-rooted assembly hangs below the root and
            // must come up, while a .craft file's absolute editor coordinates put the whole
            // assembly metres above it and must come down.  Either way the lowest point
            // lands on the deck.
            if (lowest == float.MaxValue)
                return 0f;
            return -lowest;
        }

        /// <summary>
        /// Walk the clone hierarchy accumulating the minimum Z of every enabled renderer's
        /// mesh bounds, expressed in vessel-root space.  Inactive sub-objects are skipped,
        /// which is what keeps a hidden engine shroud / fairing out of the measurement —
        /// <see cref="ApplyShroudVisibility"/> has already run by this point.  Only visual
        /// meshes carry a <see cref="MeshRenderer"/> (colliders get a MeshCollider), so
        /// collision hulls do not contribute either.
        /// </summary>
        private static void AccumulateLowestZ(Transform node, Matrix4x4 nodeToRoot, ref float lowestZ)
        {
            var meshRenderer = node.GetComponent<MeshRenderer>();
            if (meshRenderer != null && meshRenderer.enabled)
            {
                var filter = node.GetComponent<MeshFilter>();
                var mesh = filter != null ? filter.sharedMesh : null;
                if (mesh != null)
                {
                    var bounds = mesh.bounds;
                    var c = bounds.center;
                    var e = bounds.extents;
                    for (var k = 0; k < 8; k++)
                    {
                        var corner = new Vector3(
                            c.x + ((k & 1) == 0 ? -e.x : e.x),
                            c.y + ((k & 2) == 0 ? -e.y : e.y),
                            c.z + ((k & 4) == 0 ? -e.z : e.z));
                        var z = nodeToRoot.MultiplyPoint3x4(corner).z;
                        if (z < lowestZ)
                            lowestZ = z;
                    }
                }
            }

            for (var i = 0; i < node.childCount; i++)
            {
                var child = node.GetChild(i);
                if (!child.gameObject.activeSelf)
                    continue;
                var childToRoot = nodeToRoot * Matrix4x4.TRS(
                    child.localPosition, child.localRotation, child.localScale);
                AccumulateLowestZ(child, childToRoot, ref lowestZ);
            }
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
        /// Vessel-body-frame part orientation → the child clone's Unity <c>localRotation</c>.
        ///
        /// <para>The vessel root's Unity local frame is the assembly (hangar) frame rotated by
        /// <c>CraftAssembly.AssemblyToBodyBasis</c> (call it B, +90° about X): that is exactly
        /// what the position path already does — assembly (x,y,z) → body (x,−z,y) applied
        /// straight to <c>localPosition</c> — and it is why the stack (assembly +Y) comes out
        /// along root-local +Z, which <see cref="PoseRoot"/> aims radially outward.</para>
        ///
        /// <para>A part <i>model</i> is authored in the same convention as the hangar: its own
        /// +Y is the stack axis. So the rotation the clone needs is model→root-local, i.e. the
        /// rigid rotation B composed with the part's assembly-frame rotation q:
        /// <c>B ⊗ q</c>. The sim hands us <c>VesselBodyLocalRotation = B q B⁻¹</c> (a
        /// conjugation — the correct <i>frame</i> change for a physical orientation, and
        /// identity-in/identity-out), so the renderer recovers the composition by
        /// right-multiplying: <c>(B q B⁻¹) ⊗ B = B ⊗ q</c>.</para>
        ///
        /// <para>CORRECTION (was <c>Quat.ToUnityHandedness()</c>): that call is conjugation by a
        /// 180° rotation about (0,1,1)/√2, so the whole chain collapsed to conjugation by 90°
        /// about +Z — a conjugation, hence identity-in/identity-out, hence every unrotated part
        /// rendered with its model +Y along root-local +Y (a lateral axis) and lay on its side
        /// while the stack itself stood correctly vertical. It also disagreed with the position
        /// path, which uses no handedness flip at all. The stored <c>.craft</c> rotation is
        /// Unity-authored data (a stock craft's upright stack parts are all <c>rot = 0,0,0,1</c>),
        /// not a sim-frame value, so no handedness conversion belongs anywhere in this path;
        /// what was missing was the model-frame composition with B.</para>
        /// </summary>
        private static Quaternion ToUnityPartRotation(Periapsis.Sim.Math.Quat bodyRotation)
        {
            var m = bodyRotation * Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyBasis;
            return new Quaternion((float)m.X, (float)m.Y, (float)m.Z, (float)m.W);
        }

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
