// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
    /// Per-frame: <see cref="SolarSystemCamera"/> is the only writer (plan 013).
    /// Floor 1/6000 (distant / map), ceiling 1 (craft close-up).
    /// </summary>
    public static class WorldScale
    {
        /// <summary>Global linear scale factor. Written once per frame by the solar-system camera.</summary>
        [Tooltip("Global scale — bodies, orbits, and positions all multiply their sim values by this value.")]
        public static float Factor = 1e-6f;
    }

    /// <summary>
    /// Shared rendering policy for solar-system display. Pure linear scaling — no clamping,
    /// no compression, no tier overrides. Every length gets multiplied by WorldScale.Factor
    /// (per-frame; still the only multiplier).
    /// </summary>
    public static class DisplayScale
    {
        /// <summary>Body display radius: pure linear scale, no clamping.</summary>
        public static float ComputeDisplayRadius(float radiusMetres) =>
            radiusMetres * WorldScale.Factor;

        /// <summary>
        /// Factor the display constants were authored against (plan 001 / 003).
        /// </summary>
        public const float LegacyFactor = 1e-6f;

        /// <summary>
        /// Rescale a display-unit constant written for <see cref="LegacyFactor"/>
        /// so it covers the same sim metres at the current Factor. Moon-hide 120,
        /// exaggeration cap 3000, orbit-width cap, etc. At Factor 1e-6 this is identity.
        /// </summary>
        public static float ScaleLegacyDisplay(float unitsAtLegacyFactor)
        {
            var f = WorldScale.Factor;
            if (f <= 0f || unitsAtLegacyFactor <= 0f)
                return unitsAtLegacyFactor;
            return unitsAtLegacyFactor * (f / LegacyFactor);
        }

        /// <summary>
        /// Unified coordinate transform: sim-space offset → display-space Vector3.
        /// Same operation for body radii, inter-body displacements, orbit offsets, root positions.
        /// Zero-magnitude input returns zero vector (defensive guard).
        /// </summary>
        public static Vector3 SimToDisplay(Vector3 simOffset)
        {
            if (simOffset.sqrMagnitude < 1e-20f)
                return Vector3.zero;
            return RotateBodyFixedFromVector(simOffset, double.NaN) * WorldScale.Factor;
        }

        /// <summary>
        /// Unified coordinate transform: sim-space Vector3 → display-space Vector3,
        /// with optional pre-rotation through a body-fixed frame.
        ///
        /// When <paramref name="thetaRadians"/> is NaN the inertial path (no rotation)
        /// is used. Otherwise the offset is rotated by R_z(−θ) (FromInertial) before
        /// float-scale cast, so display space co-rotates with the planet. Z-up → Y-up
        /// axis swap applied. (plan 041).
        /// </summary>
        public static Vector3 SimToDisplay(Vector3 simOffset, double thetaRadians)
        {
            if (simOffset.sqrMagnitude < 1e-20f)
                return Vector3.zero;
            return RotateBodyFixedFromVector(simOffset, thetaRadians) * WorldScale.Factor;
        }

        /// <summary>
        /// Internal helper: rotate a Vector3 by R_z(−θ) and return Vector3.
        /// Used by both SimToDisplay(Vector3) overloads. Matches <see cref="RotateBodyFixed"/>
        /// and <see cref="BodyFixedFrame.FromInertial"/>.
        /// </summary>
        private static Vector3 RotateBodyFixedFromVector(Vector3 v, double thetaRadians)
        {
            if (double.IsNaN(thetaRadians))
                return v;
            var c = System.Math.Cos(thetaRadians);
            var s = System.Math.Sin(thetaRadians);
            // R_z(−θ): X' = X·cos(θ) + Y·sin(θ), Y' = −X·sin(θ) + Y·cos(θ)
            return new Vector3(
                (float)(v.x * c + v.y * s),
                (float)(-v.x * s + v.y * c),
                v.z);
        }

        /// <summary>
        /// Same as the Vector3 overload but keeps the subtraction in float64
        /// (orbit lines: parent + relative − origin). Applies optional body-fixed
        /// pre-rotation via <see cref="RotateBodyFixed"/> before float-scale cast,
        /// then swaps axes (Z-up sim → Y-up Unity) and scales. When θ is NaN the
        /// inertial path is used unchanged.
        /// </summary>
        public static Vector3 SimToDisplay(Vec3 simOffset)
        {
            return SimToDisplay(simOffset, double.NaN);
        }

        /// <summary>
        /// Unified coordinate transform: sim-space Vec3 → display-space Vector3,
        /// with optional pre-rotation through a body-fixed frame.
        ///
        /// When <paramref name="thetaRadians"/> is NaN the inertial path (no rotation)
        /// is used. Otherwise the offset is rotated by R_z(−θ) (FromInertial) — the
        /// inverse body rotation — *before* the float-scale cast, so display space
        /// co-rotates with the planet. This makes a surface-pinned position constant
        /// in float32 and eliminates quantization shimmer at Factor == 1 (plan 041).
        /// Y↔Z swap (Z-up sim → Y-up Unity).
        /// </summary>
        public static Vector3 SimToDisplay(Vec3 simOffset, double thetaRadians)
        {
            var rotated = RotateBodyFixed(simOffset, thetaRadians);
            // Z-up sim → Y-up Unity axis swap, scale
            return new Vector3(
                (float)(rotated.X * WorldScale.Factor),
                (float)(rotated.Z * WorldScale.Factor),
                (float)(rotated.Y * WorldScale.Factor));
        }

        /// <summary>
        /// Rotate a sim-space vector by the body's inverse rotation (R_z(−θ)), returning
        /// the body-fixed equivalent in double precision. Called with θ from
        /// <see cref="Sim.Bodies.BodyRecord.RotationAngleAt"/> so the caller supplies one
        /// authoritative double value per frame. Must happen *before* the float-scale cast
        /// so display space co-rotates with the planet (plan 041).
        /// <para>
        /// This is <see cref="BodyFixedFrame.FromInertial"/> — verified identical by unit test.
        /// After plan 059, <c>ToInertial</c> is R_z(+θ) (prograde), so the inverse is R_z(−θ).
        /// </para>
        /// </summary>
        /// <summary>
        /// A sim direction (inertial axes, sim Z-up) as a Unity display direction, through the same
        /// body-fixed rotation positions use in surface/rover mode. NaN θ → inertial.
        /// <para>
        /// Orientations must take the same path as positions: rotating a landed craft's position into
        /// the ground-locked frame but not its forward/up kept it at a fixed inertial attitude while
        /// the ground turned under it (playtest 2026-09-29, visible under rails warp on the pad).
        /// </para>
        /// </summary>
        public static Vector3 SimDirToDisplay(Periapsis.Sim.Math.Float3 dir, double thetaRadians)
        {
            var r = RotateBodyFixed(new Vec3(dir.X, dir.Y, dir.Z), thetaRadians);
            var u = new Vector3((float)r.X, (float)r.Z, (float)r.Y);
            return u.sqrMagnitude > 1e-12f ? u.normalized : Vector3.forward;
        }

        internal static Vec3 RotateBodyFixed(Vec3 v, double thetaRadians)
        {
            if (double.IsNaN(thetaRadians))
                return v;

            var c = System.Math.Cos(thetaRadians);
            var s = System.Math.Sin(thetaRadians);
            // R_z(−θ): X' = X·cos(θ) + Y·sin(θ), Y' = −X·sin(θ) + Y·cos(θ)
            // This is the INVERSE of ToInertial (which applies R_z(+θ)).
            // Verified identical to BodyFixedFrame.FromInertial(v, thetaRadians).
            return new Vec3(
                v.X * c + v.Y * s,
                -v.X * s + v.Y * c,
                v.Z);
        }

        /// <summary>Interpolated body inertial, or live world position.</summary>
        public static Vec3 ResolveBodyInertial(int bodyId, Sim.World.World world)
        {
            var src = InterpolatedPositions ?? world.BodyPositions;
            return src.TryGetValue(bodyId, out var p) ? p : Vec3.Zero;
        }

        /// <summary>Interpolated camera origin when one is active.</summary>
        public static Vec3 ResolveOrigin(Vec3 fallback) => InterpolatedOrigin ?? fallback;

        /// <summary>
        /// Active camera origin override. When set, overrides the caller-supplied origin
        /// so that all display positions resolve relative to this point. Used to keep the
        /// origin locked to whichever position source (raw or interpolated) is active.
        /// </summary>
        internal static Vec3? InterpolatedOrigin { get; set; }

        /// <summary>
        /// Drop mixed snapshots so a mode that pins origin itself (hub) cannot inherit
        /// a leftover vessel/body centre from the previous flight frame (docs/19 §I2).
        /// </summary>
        public static void ClearInterpolation()
        {
            InterpolatedPositions = null;
            InterpolatedVesselPositions = null;
            InterpolatedOrigin = null;
        }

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
                (float)(relative.Z * WorldScale.Factor),
                (float)(relative.Y * WorldScale.Factor));

            cache[bodyId] = result;
            return result;
        }

        /// <summary>
        /// Body-fixed overload: applies pre-rotation by R_z(−θ) before float-scale cast
        /// so display space co-rotates with the planet (plan 041). When θ is NaN falls
        /// back to the standard inertial <see cref="GetBodyDisplayPosition"/> path.
        /// </summary>
        public static Vector3 GetBodyDisplayPosition(int bodyId, Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> cache, double thetaRadians)
        {
            if (double.IsNaN(thetaRadians))
                return GetBodyDisplayPosition(bodyId, world, origin, cache);

            if (cache.TryGetValue(bodyId, out var cached))
                return cached;

            var posSource = InterpolatedPositions ?? world.BodyPositions;

            if (!posSource.TryGetValue(bodyId, out var bodyPos))
            {
                cache[bodyId] = Vector3.zero;
                return Vector3.zero;
            }

            var effectiveOrigin = (posSource == InterpolatedPositions && InterpolatedOrigin.HasValue)
                ? InterpolatedOrigin.Value : origin;
            var relative = RotateBodyFixed(bodyPos - effectiveOrigin, thetaRadians);
            var result = new Vector3(
                (float)(relative.X * WorldScale.Factor),
                (float)(relative.Z * WorldScale.Factor),
                (float)(relative.Y * WorldScale.Factor));

            cache[bodyId] = result;
            return result;
        }

        #region Interpolation

        /// <summary>
        /// Position snapshots for smooth interpolation between simulation steps.
        /// Populated each frame by <see cref="InitInterpolation"/>.
        /// When active, <see cref="GetBodyDisplayPosition"/> reads from this instead of raw world data.
        /// </summary>
        private static Dictionary<int, Vec3>? InterpolatedPositions { get; set; }

        /// <summary>
        /// Vessel inertial snapshots mixed in the same step as <see cref="InterpolatedPositions"/>.
        /// Keyed by vessel index. When active, <see cref="GetVesselDisplayPosition"/> reads from this.
        /// </summary>
        private static Dictionary<int, Vec3>? InterpolatedVesselPositions { get; set; }

        /// <summary>Initialize interpolation from previous-frame positions to current-frame positions.</summary>
        /// <param name="prevUt">Universal time before the sim step.</param>
        /// <param name="currUt">Universal time after the sim step.</param>
        /// <param name="stepDt">Total sim-time advanced this frame (deltaTime × timeScale).</param>
        /// <param name="prevPositions">World body positions BEFORE stepping.</param>
        /// <param name="currPositions">World body positions AFTER stepping.</param>
        public static void InitInterpolation(double prevUt, double currUt, double stepDt,
            IReadOnlyDictionary<int, Vec3> prevPositions, IReadOnlyDictionary<int, Vec3> currPositions)
        {
            InitializeInterpolation(prevUt, currUt, stepDt, prevPositions, currPositions,
                focusBodyId: -1, prevVessels: null, currVessels: null, focusVesselIndex: -1);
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
            InitializeInterpolation(prevUt, currUt, stepDt, prevPositions, currPositions,
                focusBodyId, prevVessels: null, currVessels: null, focusVesselIndex: -1);
        }

        /// <summary>
        /// Same as the body-only overload, plus vessel inertial snapshots so a focused
        /// craft can pin <see cref="InterpolatedOrigin"/> the way a focused body does.
        /// Craft and planets must share one snapshot or the craft jitters around the origin.
        /// </summary>
        public static void InitInterpolation(double prevUt, double currUt, double stepDt,
            IReadOnlyDictionary<int, Vec3> prevPositions, IReadOnlyDictionary<int, Vec3> currPositions,
            int focusBodyId,
            IReadOnlyDictionary<int, Vec3> prevVessels, IReadOnlyDictionary<int, Vec3> currVessels,
            int focusVesselIndex)
        {
            InitializeInterpolation(prevUt, currUt, stepDt, prevPositions, currPositions,
                focusBodyId, prevVessels, currVessels, focusVesselIndex);
        }

        /// <summary>
        /// Display position of a vessel relative to camera origin. Same double-precision
        /// (sim − origin) × Factor path as <see cref="GetBodyDisplayPosition"/>, using the
        /// interpolated vessel/origin snapshot when one is active.
        /// </summary>
        public static Vector3 GetVesselDisplayPosition(int vesselIndex, Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> cache)
        {
            if (cache.TryGetValue(vesselIndex, out var cached))
                return cached;

            Vec3 vesselPos;
            if (InterpolatedVesselPositions != null &&
                InterpolatedVesselPositions.TryGetValue(vesselIndex, out var interpPos))
            {
                vesselPos = interpPos;
            }
            else if (world != null && vesselIndex >= 0 && vesselIndex < world.Vessels.Count)
            {
                vesselPos = Sim.Presentation.SimPresentationAdapter.VesselInertialPosition(
                    world, world.Vessels[vesselIndex].Vessel);
            }
            else
            {
                cache[vesselIndex] = Vector3.zero;
                return Vector3.zero;
            }

            var effectiveOrigin = InterpolatedOrigin ?? origin;
            var relative = vesselPos - effectiveOrigin;
            var result = new Vector3(
                (float)(relative.X * WorldScale.Factor),
                (float)(relative.Z * WorldScale.Factor),
                (float)(relative.Y * WorldScale.Factor));

            cache[vesselIndex] = result;
            return result;
        }

        /// <summary>
        /// Body-fixed overload: applies pre-rotation by R_z(−θ) before float-scale cast
        /// so display space co-rotates with the planet (plan 041). When θ is NaN falls
        /// back to the standard inertial path.
        /// </summary>
        public static Vector3 GetVesselDisplayPosition(int vesselIndex, Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> cache, double thetaRadians)
        {
            if (double.IsNaN(thetaRadians))
                return GetVesselDisplayPosition(vesselIndex, world, origin, cache);

            if (cache.TryGetValue(vesselIndex, out var cached))
                return cached;

            Vec3 vesselPos;
            if (InterpolatedVesselPositions != null &&
                InterpolatedVesselPositions.TryGetValue(vesselIndex, out var interpPos))
            {
                vesselPos = interpPos;
            }
            else if (world != null && vesselIndex >= 0 && vesselIndex < world.Vessels.Count)
            {
                vesselPos = Sim.Presentation.SimPresentationAdapter.VesselInertialPosition(
                    world, world.Vessels[vesselIndex].Vessel);
            }
            else
            {
                cache[vesselIndex] = Vector3.zero;
                return Vector3.zero;
            }

            var effectiveOrigin = InterpolatedOrigin ?? origin;
            var relative = RotateBodyFixed(vesselPos - effectiveOrigin, thetaRadians);
            var result = new Vector3(
                (float)(relative.X * WorldScale.Factor),
                (float)(relative.Z * WorldScale.Factor),
                (float)(relative.Y * WorldScale.Factor));

            cache[vesselIndex] = result;
            return result;
        }

        private static void InitializeInterpolation(double prevUt, double currUt, double stepDt,
            IReadOnlyDictionary<int, Vec3> prevPositions, IReadOnlyDictionary<int, Vec3> currPositions,
            int focusBodyId,
            IReadOnlyDictionary<int, Vec3> prevVessels, IReadOnlyDictionary<int, Vec3> currVessels,
            int focusVesselIndex)
        {
            var fraction = stepDt <= 0.0 || (currUt - prevUt) <= 0.0 ? 0.0 :
                (currUt - prevUt) / stepDt;

            // Clamp to [0, 1]. Even at fraction ≈ 0/1 the cache is useful (no snapping).
            if (fraction < 0.0) fraction = 0.0;
            if (fraction > 1.0) fraction = 1.0;

            var result = MixSnapshots(prevPositions, currPositions, fraction);
            InterpolatedPositions = result;

            Dictionary<int, Vec3> vessels = null;
            if (currVessels != null)
            {
                vessels = MixSnapshots(prevVessels, currVessels, fraction);
                InterpolatedVesselPositions = vessels;
            }
            else
            {
                InterpolatedVesselPositions = null;
            }

            // Resolve camera origin from the SAME interpolated snapshot to prevent
            // drift between origin and the positions used by GetBody/GetVesselDisplayPosition.
            // Craft focus wins: pinning to the attractor stacked the craft on the planet.
            if (focusVesselIndex >= 0 && vessels != null &&
                vessels.TryGetValue(focusVesselIndex, out var focusVesselPos))
            {
                InterpolatedOrigin = focusVesselPos;
            }
            else if (focusBodyId >= 0 && result.TryGetValue(focusBodyId, out var focusInterpPos))
            {
                InterpolatedOrigin = focusInterpPos;
            }
            else
            {
                InterpolatedOrigin = null;
            }
        }

        private static Dictionary<int, Vec3> MixSnapshots(
            IReadOnlyDictionary<int, Vec3> prev, IReadOnlyDictionary<int, Vec3> curr, double fraction)
        {
            var result = new Dictionary<int, Vec3>(curr.Count);
            foreach (var kv in curr)
            {
                if (prev != null && prev.TryGetValue(kv.Key, out var prevPos))
                {
                    var d = kv.Value - prevPos;
                    result[kv.Key] = new Vec3(
                        prevPos.X + d.X * fraction,
                        prevPos.Y + d.Y * fraction,
                        prevPos.Z + d.Z * fraction);
                }
                else
                {
                    result[kv.Key] = kv.Value;
                }
            }
            return result;
        }

        #endregion
    }
}
