using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Reads the latest <see cref="RenderFrameSnapshot"/> from <see cref="DemoFreePlayHost"/>
    /// and displays textured parts loaded via <see cref="PartRegistry"/> instead of placeholder
    /// primitives.  Falls back to cyan cubes (same as <see cref="PlaceholderRenderer"/>) when
    /// the registry is unavailable or a part cannot be loaded.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class PartVesselRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;

        /// <summary>
        /// Vessel index → loaded part GameObject.  The PartRegistry owns the lifecycle;
        /// we only reposition the transform each frame.
        /// </summary>
        private readonly Dictionary<int, GameObject> _vesselParts = new Dictionary<int, GameObject>();

        /// <summary>
        /// Fallback placeholder cubes used when PartRegistry is unavailable or a part
        /// cannot be loaded.  We own these and destroy them when vessels disappear.
        /// </summary>
        private readonly List<Transform> _fallbackVessels = new List<Transform>();

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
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

                var rootPartName = GetRootPartName(vessel);

                if (registry != null && !string.IsNullOrEmpty(rootPartName))
                {
                    // Try to load the part from the registry.
                    var partInstance = registry.LoadPart(rootPartName);

                    // If the requested part doesn't exist, try a random available part
                    if (partInstance == null)
                    {
                        Debug.Log($"[PartVesselRenderer] Part '{rootPartName}' not found, scanning for available parts...");
                        var randomPartName = registry.GetRandomPartName();
                        Debug.Log($"[PartVesselRenderer] GetRandomPartName() returned: '{randomPartName ?? "null"}'");
                        if (!string.IsNullOrEmpty(randomPartName))
                        {
                            Debug.Log($"[PartVesselRenderer] Trying random part: '{randomPartName}'");
                            partInstance = registry.LoadPart(randomPartName);
                            Debug.Log($"[PartVesselRenderer] LoadPart('{randomPartName}') returned: {(partInstance != null ? "success" : "null")}");
                        }
                    }

                    if (partInstance?.GameObject != null)
                    {
                        var go = partInstance.GameObject;

                        // Track in dictionary (idempotent — same reference each frame).
                        _vesselParts[i] = go;

                        // Remove any fallback that was occupying this slot.
                        RemoveFallback(i);

                        // Position and rotate.
                        go.transform.localPosition = SimToUnity(vessel.CameraLocalPosition);
                        go.transform.localRotation = Quaternion.LookRotation(
                            SimToUnityDir(vessel.CameraLocalForward),
                            SimToUnityDir(vessel.CameraLocalUp));

                        continue;
                    }

                    // LoadPart returned null or GameObject is null — fall through.
                    Debug.LogWarning(
                        $"[PartVesselRenderer] PartRegistry.LoadPart(\"{rootPartName}\") " +
                        $"returned null for vessel {i}; using fallback cube.");
                }
                else if (registry != null && string.IsNullOrEmpty(rootPartName))
                {
                    // No part name (e.g., probe fallback) — try a random available part
                    var randomPartName = registry.GetRandomPartName();
                    if (!string.IsNullOrEmpty(randomPartName))
                    {
                        Debug.Log($"[PartVesselRenderer] No part name for vessel {i}, using random: '{randomPartName}'");
                        var partInstance = registry.LoadPart(randomPartName);
                        if (partInstance?.GameObject != null)
                        {
                            var go = partInstance.GameObject;
                            _vesselParts[i] = go;
                            RemoveFallback(i);
                            go.transform.localPosition = SimToUnity(vessel.CameraLocalPosition);
                            go.transform.localRotation = Quaternion.LookRotation(
                                SimToUnityDir(vessel.CameraLocalForward),
                                SimToUnityDir(vessel.CameraLocalUp));
                            continue;
                        }
                    }
                }
                else if (registry == null)
                {
                    // Registry not yet initialised — only warn once per missing registry.
                    // (Don't spam every frame.)
                }

                // Fallback: cyan cube.
                EnsureFallback(i, vessel);
            }

            // Remove stale entries (vessels no longer in the frame).
            RemoveStaleParts(seen);
            RemoveStaleFallbacks(seen);
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------

        /// <summary>
        /// Returns the root part name for a vessel (first element of PartNames),
        /// or null when unavailable.
        /// </summary>
        private static string GetRootPartName(RenderVesselSnapshot vessel)
        {
            var parts = vessel.PartNames;
            if (parts == null || parts.Count == 0) return null;
            return parts[0];
        }

        /// <summary>
        /// Ensures a fallback cyan cube exists at index <paramref name="i"/> and
        /// positions it according to the vessel snapshot.
        /// </summary>
        private void EnsureFallback(int i, RenderVesselSnapshot vessel)
        {
            // Grow the fallback list if needed.
            while (_fallbackVessels.Count <= i)
                _fallbackVessels.Add(null);

            var t = _fallbackVessels[i];
            if (t == null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"Vessel_{i}_fallback";
                go.transform.SetParent(transform, worldPositionStays: true);

                var renderer = go.GetComponent<Renderer>();
                if (renderer != null)
                    renderer.material.color = Color.cyan;

                var col = go.GetComponent<Collider>();
                if (col != null) Destroy(col);

                go.transform.localScale = Vector3.one * 2f;

                t = go.transform;
                _fallbackVessels[i] = t;
            }

            t.localPosition = SimToUnity(vessel.CameraLocalPosition);
            t.localRotation = Quaternion.LookRotation(
                SimToUnityDir(vessel.CameraLocalForward),
                SimToUnityDir(vessel.CameraLocalUp));
        }

        /// <summary>
        /// Removes the fallback cube at index <paramref name="i"/> if one exists.
        /// </summary>
        private void RemoveFallback(int i)
        {
            if (i >= _fallbackVessels.Count) return;
            var t = _fallbackVessels[i];
            if (t == null) return;

            Destroy(t.gameObject);
            _fallbackVessels[i] = null;
        }

        /// <summary>
        /// Destroys part GameObjects and clears dictionary entries for vessel
        /// indices no longer present in the frame.  Note: we do NOT destroy the
        /// part's GameObject because PartRegistry manages its lifecycle — we only
        /// remove our tracking reference.
        /// </summary>
        private void RemoveStaleParts(HashSet<int> seen)
        {
            var stale = new List<int>();
            foreach (var kv in _vesselParts)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var idx in stale)
            {
                // PartRegistry owns the GameObject; just drop our reference.
                _vesselParts.Remove(idx);
            }
        }

        /// <summary>
        /// Destroys fallback cubes for vessel indices no longer present.
        /// </summary>
        private void RemoveStaleFallbacks(HashSet<int> seen)
        {
            for (var i = _fallbackVessels.Count - 1; i >= 0; i--)
            {
                if (seen.Contains(i)) continue;
                var t = _fallbackVessels[i];
                if (t != null)
                    Destroy(t.gameObject);
                _fallbackVessels.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------
        // Coordinate conversion (same as PlaceholderRenderer)
        // ------------------------------------------------------------------

        /// <summary>
        /// Sim camera-local (X=right, Y=up, Z=forward) → Unity left-hand (X=right, Y=up, Z=forward).
        /// Same handedness; direct mapping.
        /// </summary>
        private static Vector3 SimToUnity(Periapsis.Sim.Math.Float3 f) =>
            new Vector3(f.X, f.Y, f.Z);

        private static Vector3 SimToUnityDir(Periapsis.Sim.Math.Float3 f)
        {
            var v = new Vector3(f.X, f.Y, f.Z);
            return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.forward;
        }
    }
}
