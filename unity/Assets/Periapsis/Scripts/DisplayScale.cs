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
        /// Get display position of a body relative to camera origin.
        /// Both root and child bodies use identical SimToDisplay scaling —
        /// positions are accumulated as sums of constant-scale hops.
        ///
        /// If interpolated positions were set via InitInterpolation(), those are used
        /// so bodies appear smooth between simulation steps. Falls back to raw world
        /// positions when no interpolation is active.
        /// </summary>
        public static Vector3 GetBodyDisplayPosition(int bodyId, Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> cache)
        {
            if (cache.TryGetValue(bodyId, out var cached))
                return cached;

            // Use interpolated positions if available for smooth motion.
            var posSource = InterpolatedPositions ?? world.BodyPositions;

            // Pre-build parent-id lookup map once per call chain (O(N) instead of N² LINQ scans).
            BuildParentMap(world, out var parentIdMap);

            Vector3 result;
            if (!posSource.TryGetValue(bodyId, out var bodyPos))
            {
                result = Vector3.zero;
            }
            else if (parentIdMap.TryGetValue(bodyId, out int parentId))
            {
                // Child body: compute hop from parent, scale uniformly.
                if (!posSource.TryGetValue(parentId, out var parentPos))
                {
                    result = Vector3.zero;
                }
                else
                {
                    var diff = bodyPos - parentPos;
                    var offset = new Vector3((float)diff.X, (float)diff.Z, (float)diff.Y);
                    var parentDisplay = GetBodyDisplayPosition(parentId, world, origin, cache);
                    result = parentDisplay + SimToDisplay(offset);
                }
            }
            else
            {
                // Root body (the star): project to camera-local space, apply uniform scale.
                var local = CameraProjection.ProjectToCameraLocal(bodyPos, origin);
                result = SimToDisplay(new Vector3(local.X, local.Z, local.Y));
            }

            cache[bodyId] = result;
            return result;
        }

        /// <summary>Build a body-id → parent-id map for O(1) lookups during position cascade.</summary>
        private static void BuildParentMap(Sim.World.World world,
            out Dictionary<int, int> parentIdMap)
        {
            parentIdMap = new Dictionary<int, int>();
            foreach (var b in world.Bodies)
            {
                if (b.ParentId.HasValue && !parentIdMap.ContainsKey(b.Id))
                    parentIdMap[b.Id] = b.ParentId.Value;
            }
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
        }

        #endregion
    }
}
