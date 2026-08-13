using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Shared distance-compression policy for solar-system rendering (SOLAR-SYSTEM.md §5).
    /// Bodies and vessels are simulated in real metres; even at 1:10 display scale,
    /// interplanetary distances (Earth's orbit ≈ 1.5e10 m) are far beyond what float32
    /// world-space transforms can render — vertices at that magnitude collapse to a
    /// single point (the mesh's own size is smaller than the float32 ULP at that
    /// position), so the object renders as nothing, not even wireframe.
    ///
    /// <see cref="BodyRenderer"/> and <see cref="OrbitLineRenderer"/> both call
    /// <see cref="GetBodyDisplayPosition"/> for a body's position and
    /// <see cref="CompressHopOffset"/> for a vessel's orbit-line offset, so a body sphere
    /// and its orbit line — or a vessel's orbit line — are always compressed identically
    /// and can't visually drift apart, under any camera focus.
    /// </summary>
    public static class DisplayScale
    {
        /// <summary>Distances at or below this (metres) render 1:1, uncompressed.</summary>
        public const float LinearRangeMetres = 100f;

        /// <summary>Unity units added per square-root decade of distance beyond <see cref="LinearRangeMetres"/>.</summary>
        public const float LogScale = 0.3f;

        /// <summary>Power-law exponent for body radius compression.
        /// Lower = more compression, higher = more faithful proportions.
        /// 1.0 = true proportions (no compression). 0.6 = good balance.</summary>
        public const float BodyRadiusExponent = 0.6f;

        /// <summary>Scale factor applied after power-law compression.</summary>
        public const float BodyRadiusDisplayScale = 0.05f;

        /// <summary>Bodies larger than this (metres) use log compression instead of power law.
        /// Prevents the Sun from dominating the entire screen.</summary>
        public const float BodyRadiusLogThreshold = 100_000_000f;

        /// <summary>Close-range threshold (display units). Below this, sizes are 1:1 with no compression.</summary>
        public const float CloseRangeThreshold = 100f;

        /// <summary>Minimum displayed body radius (prevents invisible spheres).</summary>
        public const float MinBodyDisplayRadius = 0.5f;

        /// <summary>
        /// Computes the display radius for a body given its real radius in metres and camera distance.
        /// At close range (cameraDistance < CloseRangeThreshold), returns 1:1 scale.
        /// At medium/far range, applies power-law or log compression depending on body size.
        /// </summary>
        public static float ComputeDisplayRadius(float radiusMetres, float cameraDistance)
        {
            // At close range, show bodies at true scale (no compression).
            if (cameraDistance < CloseRangeThreshold)
            {
                return radiusMetres * 1e-6f; // Linear scale factor for 1:1 feel
            }

            // At medium/far range, apply compression.
            float scaled;
            if (radiusMetres > BodyRadiusLogThreshold)
            {
                scaled = Mathf.Log10(radiusMetres) * 12f;
            }
            else
            {
                scaled = Mathf.Pow(radiusMetres, BodyRadiusExponent) * BodyRadiusDisplayScale;
            }
            return Mathf.Max(MinBodyDisplayRadius, scaled);
        }

        /// <summary>
        /// Fixed target display radius (Unity units) for a "nested" orbit — any hop whose
        /// parent is itself not the root. This controls how far moons appear from their parent.
        /// Default 200 gives more breathing room between planets and moons.
        /// </summary>
        public const float NestedOrbitDisplayRadius = 200f;

        /// <summary>
        /// Compresses a real-metre distance into a renderable Unity-unit distance:
        /// identity below <see cref="LinearRangeMetres"/>, power law beyond it.
        /// Power law (d^0.5) spreads planets out more than logarithmic compression.
        /// </summary>
        public static float CompressDistance(float distanceMetres)
        {
            if (distanceMetres <= LinearRangeMetres)
                return distanceMetres;

            // Power law: display = LinearRange + Scale * (distance/LinearRange)^0.5
            // This gives better separation than log compression
            var ratio = distanceMetres / LinearRangeMetres;
            return LinearRangeMetres + LogScale * Mathf.Sqrt(ratio);
        }

        /// <summary>
        /// Compresses a camera-local offset's magnitude while preserving its direction.
        /// </summary>
        public static Vector3 CompressPosition(Vector3 cameraLocalOffset)
        {
            var distance = cameraLocalOffset.magnitude;
            if (distance <= 1e-6f)
                return Vector3.zero;

            var compressed = CompressDistance(distance);
            return cameraLocalOffset * (compressed / distance);
        }

        /// <summary>
        /// Scales a nested-hop offset (see <see cref="NestedOrbitDisplayRadius"/>) to a fixed
        /// target radius by its own semi-major axis, preserving eccentricity-driven shape.
        /// When <paramref name="nestedOrbitRadiusOverride"/> is set, it replaces
        /// <see cref="NestedOrbitDisplayRadius"/> (used for LOD exaggeration).
        /// </summary>
        public static Vector3 CompressNestedOrbitOffset(Vector3 realOffsetFromParent, double semiMajorAxisMetres,
            float? nestedOrbitRadiusOverride = null)
        {
            if (semiMajorAxisMetres <= 0)
                return Vector3.zero;

            var targetRadius = nestedOrbitRadiusOverride ?? NestedOrbitDisplayRadius;
            var scale = targetRadius / (float)semiMajorAxisMetres;
            return realOffsetFromParent * scale;
        }

        /// <summary>
        /// Compresses one hop's real offset-from-parent: log-compressed when the parent is
        /// the root (the one hop whose real distance is huge enough to need it), or scaled to
        /// <see cref="NestedOrbitDisplayRadius"/> otherwise.
        /// When <paramref name="nestedOrbitRadiusOverride"/> is set, it replaces the default
        /// nested orbit radius for non-root hops.
        /// </summary>
        public static Vector3 CompressHopOffset(Vector3 realOffsetFromParent, bool parentIsRoot,
            double semiMajorAxisMetres, float? nestedOrbitRadiusOverride = null)
        {
            return parentIsRoot
                ? CompressPosition(realOffsetFromParent)
                : CompressNestedOrbitOffset(realOffsetFromParent, semiMajorAxisMetres, nestedOrbitRadiusOverride);
        }

        /// <summary>
        /// A body's Unity display position, walking the parent chain to the root. Shared by
        /// BodyRenderer (for the sphere) and OrbitLineRenderer (for an orbit line's centre)
        /// so they can never mismatch under any camera focus. <paramref name="cache"/> is the
        /// caller's own per-frame memo — pass a fresh dictionary each frame.
        /// When <paramref name="nestedOrbitRadiusOverride"/> is set, it replaces the default
        /// nested orbit radius for this body's hop from its parent (used for LOD exaggeration
        /// of moons). Parent positions are always computed with the default radius.
        /// </summary>
        public static Vector3 GetBodyDisplayPosition(int bodyId, Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> cache, float? nestedOrbitRadiusOverride = null)
        {
            if (cache.TryGetValue(bodyId, out var cached))
                return cached;

            Vector3 result;
            if (!world.BodyPositions.TryGetValue(bodyId, out var bodyPos))
            {
                result = Vector3.zero;
            }
            else if (FindParentId(world, bodyId) is int parentId &&
                     world.BodyPositions.TryGetValue(parentId, out var parentPos))
            {
                // Parent position is always computed without override — the override only
                // affects this body's hop from its parent, not the parent's own position.
                var parentDisplay = GetBodyDisplayPosition(parentId, world, origin, cache);
                var diff = bodyPos - parentPos;
                var offset = new Vector3((float)diff.X, (float)diff.Z, (float)diff.Y);

                var parentIsRoot = FindParentId(world, parentId) is null;
                var sma = GetOwnSemiMajorAxis(bodyId, world);
                result = parentDisplay + CompressHopOffset(offset, parentIsRoot, sma, nestedOrbitRadiusOverride);
            }
            else
            {
                // Root body (no parent to be relative to): compress relative to the camera origin.
                var local = CameraProjection.ProjectToCameraLocal(bodyPos, origin);
                result = CompressPosition(new Vector3(local.X, local.Z, local.Y));
            }

            cache[bodyId] = result;
            return result;
        }

        public static int? FindParentId(Sim.World.World world, int bodyId)
        {
            foreach (var b in world.Bodies)
                if (b.Id == bodyId) return b.ParentId;
            return null;
        }

        private static double GetOwnSemiMajorAxis(int bodyId, Sim.World.World world)
        {
            foreach (var b in world.Bodies)
                if (b.Id == bodyId && b.Ephemeris is Periapsis.Sim.Bodies.BodyEphemeris eph)
                    return eph.Elements.SemiMajorAxis;
            return 0;
        }
    }
}
