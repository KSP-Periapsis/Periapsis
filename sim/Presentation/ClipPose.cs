// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Model;
using Periapsis.Sim.Curves;
using Periapsis.Sim.Math;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The local pose a transform clip gives one target at a clip time (plan 074 Block C).
/// Components the clip does not drive keep the rest value. Rotation is a normalised quaternion.
/// </summary>
public readonly record struct ClipTransformPose(
    Vec3 Position,
    Quat Rotation,
    Vec3 Scale)
{
    public static ClipTransformPose Identity => new(Vec3.Zero, Quat.Identity, new Vec3(1, 1, 1));
}

/// <summary>
/// Pure-function sampler for transform animation clips (plan 074 Block C). Generalises
/// <see cref="ChuteCanopyPose.SampleScale"/>: given a clip and a clip time, returns the local
/// position, rotation and scale for every target path the clip drives. Components the clip does
/// not drive keep the rest value. Only kind-0 (transform) curves are considered; kind-1/2 curves
/// (material, component) are skipped and counted.
/// <para>
/// Keyframes are Hermite with stored in/out slopes; <c>tangentMode</c> is ignored (docs/21 §1.3).
/// Non-finite slopes keep plan 054's stepped rule. Rotation channels are assembled into a
/// quaternion and normalised.
/// </para>
/// </summary>
public static class ClipPose
{
    /// <summary>Byte-matched property literals from docs/21 §1.1.</summary>
    public const string LocalPositionX = "m_LocalPosition.x";
    public const string LocalPositionY = "m_LocalPosition.y";
    public const string LocalPositionZ = "m_LocalPosition.z";
    public const string LocalRotationX = "m_LocalRotation.x";
    public const string LocalRotationY = "m_LocalRotation.y";
    public const string LocalRotationZ = "m_LocalRotation.z";
    public const string LocalRotationW = "m_LocalRotation.w";
    /// <summary>
    /// A rotation authored as Euler angles in degrees (plan 1542), as a mod's clip stores it instead of the quaternion channels (the
    /// HG-20 relay's arms turn on these). Unity's order: about Z, then X, then Y.
    /// </summary>
    public const string LocalEulerX = "localEulerAnglesRaw.x";
    public const string LocalEulerY = "localEulerAnglesRaw.y";
    public const string LocalEulerZ = "localEulerAnglesRaw.z";
    public const string LocalScaleX = "m_LocalScale.x";
    public const string LocalScaleY = "m_LocalScale.y";
    public const string LocalScaleZ = "m_LocalScale.z";

    /// <summary>
    /// Sample all transform targets a clip drives at <paramref name="clipTime"/>.
    /// Returns a dictionary keyed by target path. Paths the clip does not drive are absent.
    /// </summary>
    /// <param name="clip">The clip to sample.</param>
    /// <param name="clipTime">Time within the clip (seconds). Clamped to [0, duration].</param>
    /// <param name="restPoses">
    /// Rest poses keyed by target path. Used for components a clip does not drive. When a target
    /// path has no rest entry, the identity pose is used.
    /// </param>
    /// <param name="skippedNonTransform">Number of kind-1/2 curves skipped.</param>
    public static Dictionary<string, ClipTransformPose> SampleAll(
        AnimationClip clip,
        double clipTime,
        IReadOnlyDictionary<string, ClipTransformPose>? restPoses,
        out int skippedNonTransform)
    {
        Guard.ThrowIfNull(clip);

        skippedNonTransform = 0;
        var result = new Dictionary<string, ClipTransformPose>(StringComparer.Ordinal);

        // Accumulate per-target components.
        var px = new Dictionary<string, double>(StringComparer.Ordinal);
        var py = new Dictionary<string, double>(StringComparer.Ordinal);
        var pz = new Dictionary<string, double>(StringComparer.Ordinal);
        var rx = new Dictionary<string, double>(StringComparer.Ordinal);
        var ry = new Dictionary<string, double>(StringComparer.Ordinal);
        var rz = new Dictionary<string, double>(StringComparer.Ordinal);
        var rw = new Dictionary<string, double>(StringComparer.Ordinal);
        var sx = new Dictionary<string, double>(StringComparer.Ordinal);
        var sy = new Dictionary<string, double>(StringComparer.Ordinal);
        var sz = new Dictionary<string, double>(StringComparer.Ordinal);
        var ex = new Dictionary<string, double>(StringComparer.Ordinal);
        var ey = new Dictionary<string, double>(StringComparer.Ordinal);
        var ez = new Dictionary<string, double>(StringComparer.Ordinal);

        var t =SysMath.Max(0.0, clipTime);
        var duration = clip.Duration;
        if (duration > 0 && t > duration)
            t = duration;

        foreach (var curve in clip.Curves)
        {
            if (curve.Kind != AnimationCurveKind.Transform)
            {
                skippedNonTransform++;
                continue;
            }
            if (curve.Keys.Count == 0)
                continue;

            var path = curve.TargetPath;
            var value = Evaluate(curve, t);

            switch (curve.Property)
            {
                case LocalPositionX: px[path] = value; break;
                case LocalPositionY: py[path] = value; break;
                case LocalPositionZ: pz[path] = value; break;
                case LocalRotationX: rx[path] = value; break;
                case LocalRotationY: ry[path] = value; break;
                case LocalRotationZ: rz[path] = value; break;
                case LocalRotationW: rw[path] = value; break;
                case LocalEulerX: ex[path] = value; break;
                case LocalEulerY: ey[path] = value; break;
                case LocalEulerZ: ez[path] = value; break;
                case LocalScaleX: sx[path] = value; break;
                case LocalScaleY: sy[path] = value; break;
                case LocalScaleZ: sz[path] = value; break;
            }
        }

        // Collect all target paths.
        var allPaths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var d in new[] { px, py, pz, rx, ry, rz, rw, sx, sy, sz, ex, ey, ez })
            foreach (var k in d.Keys)
                allPaths.Add(k);

        foreach (var path in allPaths)
        {
            var rest = restPoses != null && restPoses.TryGetValue(path, out var r) ? r : ClipTransformPose.Identity;

            var position = new Vec3(
                px.TryGetValue(path, out var pvx) ? pvx : rest.Position.X,
                py.TryGetValue(path, out var pvy) ? pvy : rest.Position.Y,
                pz.TryGetValue(path, out var pvz) ? pvz : rest.Position.Z);

            var qx = rx.TryGetValue(path, out var rvx) ? rvx : rest.Rotation.X;
            var qy = ry.TryGetValue(path, out var rvy) ? rvy : rest.Rotation.Y;
            var qz = rz.TryGetValue(path, out var rvz) ? rvz : rest.Rotation.Z;
            var qw = rw.TryGetValue(path, out var rvw) ? rvw : rest.Rotation.W;
            var rotation = NormaliseQuat(qx, qy, qz, qw);
            if (!rx.ContainsKey(path) && !ry.ContainsKey(path) && !rz.ContainsKey(path) && !rw.ContainsKey(path)
                && (ex.ContainsKey(path) || ey.ContainsKey(path) || ez.ContainsKey(path)))
            {
                // An axis the clip does not drive keeps the rest pose's own angle about it.
                var (restX, restY, restZ) = ToEulerDegrees(rest.Rotation);
                rotation = FromEulerDegrees(
                    ex.TryGetValue(path, out var evx) ? evx : restX,
                    ey.TryGetValue(path, out var evy) ? evy : restY,
                    ez.TryGetValue(path, out var evz) ? evz : restZ);
            }

            var scale = new Vec3(
                sx.TryGetValue(path, out var svx) ? svx : rest.Scale.X,
                sy.TryGetValue(path, out var svy) ? svy : rest.Scale.Y,
                sz.TryGetValue(path, out var svz) ? svz : rest.Scale.Z);

            result[path] = new ClipTransformPose(position, rotation, scale);
        }

        return result;
    }

    /// <summary>
    /// Sample the local scale a clip gives one target at <paramref name="fraction"/> of the clip's
    /// length. Components the clip does not animate keep <paramref name="restScale"/>. Provided for
    /// backward compatibility with <see cref="ChuteCanopyPose.SampleScale"/>.
    /// </summary>
    public static (double X, double Y, double Z) SampleScale(
        AnimationClip clip, string targetPath, double fraction, (double X, double Y, double Z) restScale)
    {
        var x = restScale.X;
        var y = restScale.Y;
        var z = restScale.Z;
        var time = clip.Duration * SysMath.Max(0.0, SysMath.Min(1.0, fraction));
        foreach (var curve in clip.Curves)
        {
            if (curve.Kind != AnimationCurveKind.Transform || curve.Keys.Count == 0)
                continue;
            if (!TargetMatches(curve.TargetPath, targetPath))
                continue;
            var value = Evaluate(curve, time);
            switch (curve.Property)
            {
                case LocalScaleX: x = value; break;
                case LocalScaleY: y = value; break;
                case LocalScaleZ: z = value; break;
            }
        }
        return (x, y, z);
    }

    /// <summary>
    /// A target path matches when it equals the name or ends in <c>/name</c> (plan 054 convention).
    /// </summary>
    public static bool TargetMatches(string path, string name) =>
        string.Equals(path, name, StringComparison.Ordinal)
        || path.EndsWith("/" + name, StringComparison.Ordinal);

    private static double Evaluate(AnimationCurve curve, double time) => BuildCurve(curve).Evaluate(time);

    /// <summary>The evaluator of a clip curve (Hermite with the stored slopes, non-finite slopes taken as zero), built once for repeated sampling (plan 295).</summary>
    public static HermiteCurve BuildCurve(AnimationCurve curve)
    {
        var keys = new Keyframe[curve.Keys.Count];
        for (var i = 0; i < keys.Length; i++)
        {
            var k = curve.Keys[i];
            var inSlope = float.IsFinite(k.InSlope) ? k.InSlope : 0.0;
            var outSlope = float.IsFinite(k.OutSlope) ? k.OutSlope : 0.0;
            keys[i] = Keyframe.Explicit(k.Time, k.Value, inSlope, outSlope);
        }
        return new HermiteCurve(keys);
    }

    /// <summary>The rotation of Euler angles in degrees in Unity's order (about Z, then X, then Y): <c>qy * qx * qz</c>.</summary>
    public static Quat FromEulerDegrees(double xDegrees, double yDegrees, double zDegrees)
    {
        const double halfRad = SysMath.PI / 360.0;
        double sx = SysMath.Sin(xDegrees * halfRad), cx = SysMath.Cos(xDegrees * halfRad);
        double sy = SysMath.Sin(yDegrees * halfRad), cy = SysMath.Cos(yDegrees * halfRad);
        double sz = SysMath.Sin(zDegrees * halfRad), cz = SysMath.Cos(zDegrees * halfRad);
        return NormaliseQuat(
            cy * sx * cz + sy * cx * sz,
            sy * cx * cz - cy * sx * sz,
            cy * cx * sz - sy * sx * cz,
            cy * cx * cz + sy * sx * sz);
    }

    /// <summary>The Euler angles in degrees (Unity's order) of a rotation; the inverse of <see cref="FromEulerDegrees"/> up to gimbal lock.</summary>
    public static (double X, double Y, double Z) ToEulerDegrees(Quat q)
    {
        const double deg = 180.0 / SysMath.PI;
        var sinX = SysMath.Clamp(2.0 * (q.W * q.X - q.Y * q.Z), -1.0, 1.0);
        var x = SysMath.Asin(sinX);
        double y, z;
        if (SysMath.Abs(sinX) < 0.99999)
        {
            y = SysMath.Atan2(2.0 * (q.X * q.Z + q.W * q.Y), 1.0 - 2.0 * (q.X * q.X + q.Y * q.Y));
            z = SysMath.Atan2(2.0 * (q.X * q.Y + q.W * q.Z), 1.0 - 2.0 * (q.X * q.X + q.Z * q.Z));
        }
        else
        {
            y = SysMath.Atan2(-2.0 * (q.X * q.Z - q.W * q.Y), 1.0 - 2.0 * (q.Y * q.Y + q.Z * q.Z));
            z = 0.0;
        }
        return (x * deg, y * deg, z * deg);
    }

    private static Quat NormaliseQuat(double x, double y, double z, double w)
    {
        var mag = SysMath.Sqrt(x * x + y * y + z * z + w * w);
        if (mag < 1e-12)
            return Quat.Identity;
        return new Quat(x / mag, y / mag, z / mag, w / mag);
    }
}
