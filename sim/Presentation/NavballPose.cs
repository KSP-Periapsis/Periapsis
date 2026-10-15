// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// How the navball ball is turned and where its markers sit, as pure maths (plan 266). Both heads read it: the Unity
/// <c>Navball</c> and the Godot <c>NavballView</c> convert the result to their own axes once.
/// <para>
/// <b>Display frame</b> (documented in <c>docs/23-axes-and-handedness.md</c>): the screen of the instrument, right-handed,
/// +X to the viewer's right, +Y up the screen, +Z toward the viewer. The craft's nose is always at <c>(0, 0, 1)</c>, the
/// centre of the visible face. A direction given in navball-frame coordinates (<c>NavReference.ToFrameLocal</c>: x along the
/// frame's right, y along up, z along forward) is carried into the display frame by <see cref="NavballOrientation"/>.
/// </para>
/// <para>
/// The orientation is the inverse of the craft's attitude in the frame, plus a half turn so the nose faces the viewer
/// instead of facing away. It is built from the snapshot's frame-local <c>VesselForwardInFrame</c> and
/// <c>VesselUpInFrame</c>, not from a quaternion, for the reason given on <c>FlightHudSnapshot.VesselForwardInFrame</c>.
/// </para>
/// </summary>
public static class NavballPose
{
    /// <summary>Below this |forward × up| the attitude pair is degenerate and the previous orientation must be held.</summary>
    public const double DegenerateEpsilon = 1e-6;

    /// <summary>
    /// The three rows of the frame-local → display matrix. <c>display.X = RowX · local</c>, and likewise Y and Z.
    /// <see cref="RowZ"/> is the craft's nose, <see cref="RowY"/> its up orthogonalised against the nose, <see cref="RowX"/> its right.
    /// A proper rotation (determinant +1).
    /// </summary>
    public readonly record struct NavballOrientation(Vec3 RowX, Vec3 RowY, Vec3 RowZ);

    /// <summary>
    /// Builds the orientation from the craft's nose and up in navball-frame coordinates. False (and <paramref name="orientation"/>
    /// untouched in meaning) for zero or parallel vectors: the caller keeps the previous orientation, so ball and markers hold together.
    /// </summary>
    public static bool TryOrientation(Vec3 vesselForwardInFrame, Vec3 vesselUpInFrame, out NavballOrientation orientation)
    {
        orientation = default;
        if (vesselForwardInFrame.SqrMagnitude < 1e-12 || vesselUpInFrame.SqrMagnitude < 1e-12)
            return false;
        var f = vesselForwardInFrame.Normalized;
        var u = vesselUpInFrame.Normalized;
        var right = Vec3.Cross(u, f);
        if (right.Magnitude < DegenerateEpsilon)
            return false;
        right = right.Normalized;
        var up = Vec3.Cross(f, right);
        orientation = new NavballOrientation(right, up, f);
        return true;
    }

    /// <summary>A navball-frame direction in display-frame coordinates.</summary>
    public static Vec3 ToDisplay(in NavballOrientation orientation, Vec3 frameLocalDirection) =>
        new(
            Vec3.Dot(orientation.RowX, frameLocalDirection),
            Vec3.Dot(orientation.RowY, frameLocalDirection),
            Vec3.Dot(orientation.RowZ, frameLocalDirection));

    /// <summary>
    /// A marker's unit direction in the display frame: the world direction goes to frame-local with the frame's own axes
    /// (<see cref="NavReference.ToFrameLocal"/>), then through <paramref name="orientation"/>.
    /// </summary>
    public static Vec3 MarkerDirection(in NavballOrientation orientation, NavReferenceFrame frame, Vec3 worldDirection) =>
        ToDisplay(orientation, NavReference.ToFrameLocal(worldDirection, frame.Right, frame.Up, frame.Forward));

    /// <summary>True when a display-frame direction is on the visible hemisphere (toward the viewer). Far-side markers are hidden by the ball.</summary>
    public static bool IsFrontHemisphere(Vec3 displayDirection) => displayDirection.Z > 0.0;

    /// <summary>
    /// Whether a target or manoeuvre marker has a direction at all: the frame carries it as null while there is no target or node.
    /// </summary>
    public static bool IsDefined(Vec3? direction) => direction.HasValue;

    /// <summary>
    /// The navball-frame direction painted at the centre of the visible face: always the craft's nose. Its horizontal part gives the
    /// heading the ball shows under the reticle (0 = frame forward, 90 = frame right), the same number as <c>NavReference.HeadingPitchRoll</c>.
    /// </summary>
    public static Vec3 DirectionUnderReticle(in NavballOrientation orientation) => orientation.RowZ;

    /// <summary>Heading in degrees [0, 360) of a navball-frame direction (0 = frame forward, 90 = frame right); 0 when it is vertical.</summary>
    public static double HeadingOf(Vec3 frameLocalDirection)
    {
        if (System.Math.Abs(frameLocalDirection.X) < 1e-10 && System.Math.Abs(frameLocalDirection.Z) < 1e-10)
            return 0.0;
        var heading = System.Math.Atan2(frameLocalDirection.X, frameLocalDirection.Z) * 180.0 / System.Math.PI;
        return heading < 0 ? heading + 360.0 : heading;
    }
}
