using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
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
        /// Vessel index → resolved part name (cached so we don't pick a different random part each frame).
        /// </summary>
        private readonly Dictionary<int, string> _resolvedPartNames = new Dictionary<int, string>();

        /// <summary>
        /// Part names that failed to load (don't retry every frame).
        /// </summary>
        private readonly HashSet<string> _failedParts = new HashSet<string>();

        /// <summary>
        /// Fallback placeholder cubes used when PartRegistry is unavailable or a part
        /// cannot be loaded.  We own these and destroy them when vessels disappear.
        /// </summary>
        private readonly List<Transform> _fallbackVessels = new List<Transform>();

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

            // Hotkey: press N to cycle to a new random part
            if (Keyboard.current != null && Keyboard.current.nKey.wasPressedThisFrame)
            {
                CycleToNextPart();
            }

            UpdateVessels(frame);
        }

        /// <summary>
        /// Clear cached part selections so the next frame picks new random parts.
        /// Hides the old parts before clearing.
        /// </summary>
        private void CycleToNextPart()
        {
            // Hide old parts
            foreach (var kvp in _vesselParts)
            {
                if (kvp.Value != null)
                    kvp.Value.SetActive(false);
            }

            _resolvedPartNames.Clear();
            _vesselParts.Clear();
            Debug.Log("[Periapsis] Cycling to next random part...");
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

                // Check if we already have a part loaded for this vessel
                if (_vesselParts.TryGetValue(i, out var existingPart) && existingPart != null)
                {
                    // Just reposition the existing part
                    existingPart.transform.localPosition = SimToUnity(vessel.CameraLocalPosition);
                    existingPart.transform.localRotation = Quaternion.LookRotation(
                        SimToUnityDir(vessel.CameraLocalForward),
                        SimToUnityDir(vessel.CameraLocalUp));
                    continue;
                }

                // Need to load a part for this vessel
                if (registry == null)
                {
                    EnsureFallback(i, vessel);
                    continue;
                }

                // Check if we have a cached resolved part name for this vessel
                if (!_resolvedPartNames.TryGetValue(i, out var partName))
                {
                    // First time resolving — try root part name, then random
                    var rootPartName = GetRootPartName(vessel);

                    if (!string.IsNullOrEmpty(rootPartName) &&
                        !rootPartName.StartsWith("demo.", System.StringComparison.OrdinalIgnoreCase))
                    {
                        // Try the requested part first
                        var testInstance = registry.LoadPart(rootPartName);
                        if (testInstance?.GameObject != null)
                        {
                            partName = rootPartName;
                        }
                    }

                    // If root part didn't work, pick a random part and cache it
                    if (partName == null)
                    {
                        partName = registry.GetRandomPartName();
                    }

                    if (partName != null)
                    {
                        _resolvedPartNames[i] = partName;
                    }
                }

                // Try to load the resolved part name
                if (partName != null && !_failedParts.Contains(partName))
                {
                    var partInstance = registry.LoadPart(partName);
                    if (partInstance?.GameObject != null)
                    {
                        var go = partInstance.GameObject;
                        go.SetActive(true);
                        _vesselParts[i] = go;
                        RemoveFallback(i);

                        // Marks the loaded part double-click-focusable (SolarSystemCamera
                        // finds it by screen-space position, not a collider — see FocusTarget).
                        FocusTarget.EnsureOn(go, bodyId: -1);

                        go.transform.localPosition = SimToUnity(vessel.CameraLocalPosition);
                        go.transform.localRotation = Quaternion.LookRotation(
                            SimToUnityDir(vessel.CameraLocalForward),
                            SimToUnityDir(vessel.CameraLocalUp));
                        continue;
                    }
                    else
                    {
                        // Part failed to load, mark it as failed so we don't retry
                        _failedParts.Add(partName);
                        _resolvedPartNames.Remove(i);
                    }
                }

                // Couldn't load any part — use fallback cube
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

                // Marks this fallback cube double-click-focusable (SolarSystemCamera finds it
                // by screen-space position, not a collider — see FocusTarget).
                FocusTarget.EnsureOn(go, bodyId: -1);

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
                _resolvedPartNames.Remove(idx);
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
        /// Sim camera-local vectors are inertial-frame (translated, not rotated): the orbital
        /// reference plane is X-Y and Z is the orbit normal (standard astrodynamics convention,
        /// see TwoBody.RotatePerifocalToInertial). Unity is Y-up, so Y and Z swap here — without
        /// this, a near-zero-inclination orbit that the sim keeps flat in its own X-Y plane
        /// stands up on edge in Unity instead of lying in the horizontal plane.
        /// </summary>
        private static Vector3 SimToUnity(Periapsis.Sim.Math.Float3 f) =>
            new Vector3(f.X, f.Z, f.Y);

        private static Vector3 SimToUnityDir(Periapsis.Sim.Math.Float3 f)
        {
            var v = new Vector3(f.X, f.Z, f.Y);
            return v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.forward;
        }
    }
}
