// csc warnings: CS8632 (nullable ref types) only applies inside #nullable — we explicitly
// suppress it here because Unity's compile pipeline does not enable nullable by default.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Single global scale factor — applied uniformly to ALL celestial entities.
    /// Bodies use radius × Factor. Orbits use displacement × Factor. One multiplier, zero exceptions.
    /// </summary>
    public static class WorldScale
    {
        /// <summary>Global linear scale factor. Adjust in Inspector.</summary>
        [Tooltip("Global scale — bodies, orbits, and positions all multiply their sim values by this value.")]
        public static float Factor = 1e-6f;
    }

    /// <summary>
    /// Shared rendering policy for solar-system display. Pure linear scaling — no clamping,
    /// no compression, no tier overrides. Every length gets multiplied by WorldScale.Factor.
    /// </summary>
    public static class DisplayScale
    {
        /// <summary>Body display radius: pure linear scale, no clamping.</summary>
        public static float ComputeDisplayRadius(float radiusMetres) =>
            radiusMetres * WorldScale.Factor;

        /// <summary>
        /// Unified coordinate transform: sim-space offset → display-space Vector3.
        /// Same operation for body radii, inter-body displacements, orbit offsets, root positions.
        /// Zero-magnitude input returns zero vector (defensive guard).
        /// </summary>
        public static Vector3 SimToDisplay(Vector3 simOffset)
        {
            if (simOffset.sqrMagnitude < 1e-20f)
                return Vector3.zero;
            return simOffset * WorldScale.Factor;
        }

        /// <summary>
        /// Active camera origin override. When set, overrides the caller-supplied origin
        /// so that all display positions resolve relative to this point. Used to keep the
        /// origin locked to whichever position source (raw or interpolated) is active.
        /// </summary>
        internal static Vec3? InterpolatedOrigin { get; set; }

        /// <summary>
        /// Get display position of a body relative to camera origin.
        ///
        /// Every body computes its display position as a single (simPos − origin) × Factor
        /// transform in double precision. No recursive accumulation, no float-cancellation
        /// between a large root projection and child hops — each body gets one clean transform.
        /// The focused body always yields exactly (0, 0, 0).
        ///
        /// When InterpolatedPositions is active, the origin must come from the same snapshot
        /// via <see cref="InterpolatedOrigin"/> to prevent drift. Otherwise falls back to
        /// the caller-supplied origin (= focus body's sim position).
        /// </summary>
        public static Vector3 GetBodyDisplayPosition(int bodyId, Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> cache)
        {
            if (cache.TryGetValue(bodyId, out var cached))
                return cached;

            // Use interpolated positions if available for smooth motion.
            var posSource = InterpolatedPositions ?? world.BodyPositions;

            if (!posSource.TryGetValue(bodyId, out var bodyPos))
            {
                cache[bodyId] = Vector3.zero;
                return Vector3.zero;
            }

            // Resolve effective origin from the SAME source as positions.
            // If InterpolatedPositions is active AND InterpolatedOrigin was set,
            // use that. Otherwise trust the caller-supplied origin.
            var effectiveOrigin = (posSource == InterpolatedPositions && InterpolatedOrigin.HasValue)
                ? InterpolatedOrigin.Value : origin;

            // Compute the relative vector entirely in double precision, then apply
            // SimToDisplay (scale + rotate) exactly once. No recursion, no accumulation.
            var relative = bodyPos - effectiveOrigin;
            var result = new Vector3(
                (float)(relative.X * WorldScale.Factor),
                (float)(relative.Z * WorldScale.Factor),  // Y↔Z swap (Z-up sim → Y-up Unity)
                (float)(relative.Y * WorldScale.Factor));

            cache[bodyId] = result;
            return result;
        }

        #region Interpolation

        /// <summary>
        /// Position snapshots for smooth interpolation between simulation steps.
        /// Populated each frame by <see cref="WorldScale.InitInterpolation"/>.
        /// When active, <see cref="GetBodyDisplayPosition"/> reads from this instead of raw world data.
        /// </summary>
        private static Dictionary<int, Vec3>? InterpolatedPositions { get; set; }

        /// <summary>Initialize interpolation from previous-frame positions to current-frame positions.</summary>
        /// <param name="prevUt">Universal time before the sim step.</param>
        /// <param name="currUt">Universal time after the sim step.</param>
        /// <param name="stepDt">Total sim-time advanced this frame (deltaTime × timeScale).</param>
        /// <param name="prevPositions">World body positions BEFORE stepping.</param>
        /// <param name="currPositions">World body positions AFTER stepping.</param>
        public static void InitInterpolation(double prevUt, double currUt, double stepDt,
            IReadOnlyDictionary<int, Vec3> prevPositions, IReadOnlyDictionary<int, Vec3> currPositions)
        {
            InitializeInterpolation(prevUt, currUt, stepDt, prevPositions, currPositions, focusBodyId: -1);
        }

        /// <summary>
        /// Initialize interpolation from previous-frame positions to current-frame positions.
        /// Also resolves the camera origin from the same interpolated snapshot when a
        /// <paramref name="focusBodyId"/> is provided.
        /// </summary>
        /// <param name="prevUt">Universal time before the sim step.</param>
        /// <param name="currUt">Universal time after the sim step.</param>
        /// <param name="stepDt">Total sim-time advanced this frame (deltaTime × timeScale).</param>
        /// <param name="prevPositions">World body positions BEFORE stepping.</param>
        /// <param name="currPositions">World body positions AFTER stepping.</param>
        /// <param name="focusBodyId">ID of the focused body; its interpolated position becomes InterpolatedOrigin.</param>
        public static void InitInterpolation(double prevUt, double currUt, double stepDt,
            IReadOnlyDictionary<int, Vec3> prevPositions, IReadOnlyDictionary<int, Vec3> currPositions,
            int focusBodyId)
        {
            InitializeInterpolation(prevUt, currUt, stepDt, prevPositions, currPositions, focusBodyId);
        }

        private static void InitializeInterpolation(double prevUt, double currUt, double stepDt,
            IReadOnlyDictionary<int, Vec3> prevPositions, IReadOnlyDictionary<int, Vec3> currPositions,
            int focusBodyId)
        {
            var fraction = stepDt <= 0.0 || (currUt - prevUt) <= 0.0 ? 0f :
                (float)((currUt - prevUt) / stepDt);

            // Clamp to [0, 1]. Even at fraction ≈ 0/1 the cache is useful (no snapping).
            if (fraction < 0f) fraction = 0f;
            if (fraction > 1f) fraction = 1f;

            // Compute interpolated positions: mix prev → curr at given fraction.
            // If no prior data exists, just copy current positions (fallback).
            var result = new Dictionary<int, Vec3>(currPositions.Count);
            foreach (var kv in currPositions)
            {
                if (prevPositions.TryGetValue(kv.Key, out var prevPos))
                {
                    var dX = kv.Value.X - prevPos.X;
                    var dY = kv.Value.Y - prevPos.Y;
                    var dZ = kv.Value.Z - prevPos.Z;
                    result[kv.Key] = new Vec3(
                        prevPos.X + dX * fraction,
                        prevPos.Y + dY * fraction,
                        prevPos.Z + dZ * fraction);
                }
                else
                {
                    result[kv.Key] = kv.Value;
                }
            }
            InterpolatedPositions = result;

            // Resolve camera origin from the SAME interpolated snapshot to prevent
            // drift between origin and body positions used by GetBodyDisplayPosition.
            if (focusBodyId >= 0 && result.TryGetValue(focusBodyId, out var focusInterpPos))
            {
                InterpolatedOrigin = focusInterpPos;
            }
            else
            {
                // Focus is vessel-based or unknown — clear override so callers fall back
                // to their supplied origin.
                InterpolatedOrigin = null;
            }
        }

        #endregion
    }
}
