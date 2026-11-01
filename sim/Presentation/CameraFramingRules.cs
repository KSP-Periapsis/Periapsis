// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// Where the orbit camera starts, and what a drag does to it, engine-free (plan 279). A camera <em>bearing</em> is the compass direction from the
/// thing it looks at to the camera, degrees clockwise from north seen from above (0 north, 90 east, 180 south, 270 west). The Godot head turns a
/// bearing into its own yaw; the Unity head keeps its own orbit camera and does not call these rules (its pose is relative to the vessel).
/// </summary>
public static class CameraFramingRules
{
    /// <summary>Radians of orbit per pixel of a drag (both axes).</summary>
    public const double RadiansPerPixel = 0.005;

    /// <summary>Largest pitch above or below the horizontal, radians.</summary>
    public const double MaxPitchRadians = 1.5;

    /// <summary>A nose steeper than this many degrees above or below the horizon has no heading worth framing behind.</summary>
    public const double SteepNoseDegrees = 60.0;

    /// <summary>
    /// The camera's bearing from a craft whose nose points up (the pad): from the south, looking north, so a launch to the east runs left to right on the screen
    /// (plan 330; it was 270, from the west, looking east, before).
    /// </summary>
    public const double PadBearingDegrees = 180.0;

    /// <summary>The camera's bearing from the flag pole in the space-centre hub: south-west, the pole between the camera and the buildings.</summary>
    public const double HubFlagBearingDegrees = 225.0;

    /// <summary>The hub's first view: distance from the flag, metres.</summary>
    public const double HubDistanceMetres = 676.0;

    /// <summary>The hub's first view: pitch above the horizontal, degrees.</summary>
    public const double HubPitchDegrees = 30.0;

    /// <summary>
    /// Plan 830: the horizontal axes of the orbit camera's frame at a place whose vertical is <paramref name="up"/>, tied to the surface: the camera's offset at yaw 0 points along
    /// <c>back</c>, which is north (the pole projected on the horizontal), and <c>right = up x back</c> (west). The old frame was the shortest turn from the world's pole axis to
    /// <c>up</c>, which does not turn with the ground: the body spins under the inertial scene and the view rotated with it on the pad (the vertical moves east at 465 m/s there),
    /// and drifted a few degrees over a climb. Near a pole (no horizontal part to the pole axis) the frame keeps a fixed horizontal reference.
    /// </summary>
    /// <param name="up">The local vertical, unit length, in the scene's frame.</param>
    /// <param name="pole">The body's spin axis (north pole direction), unit length, in the same frame.</param>
    public static (Math.Vec3 Right, Math.Vec3 Back) SurfaceFrame(Math.Vec3 up, Math.Vec3 pole)
    {
        var north = pole - up * Math.Vec3.Dot(pole, up);
        if (north.SqrMagnitude < 1e-12)
        {
            // On the pole axis itself: any horizontal direction will do; take one that is stable.
            var other = System.Math.Abs(up.X) < 0.9 ? new Math.Vec3(1, 0, 0) : new Math.Vec3(0, 0, 1);
            north = other - up * Math.Vec3.Dot(other, up);
        }
        var back = north.Normalized;
        var right = Math.Vec3.Cross(up, back).Normalized;
        return (right, back);
    }

    /// <summary>Wraps degrees into [0, 360).</summary>
    public static double Wrap(double degrees)
    {
        var wrapped = degrees % 360.0;
        return wrapped < 0.0 ? wrapped + 360.0 : wrapped;
    }

    /// <summary>
    /// The bearing a flight camera starts at: behind the craft, that is opposite its nose's compass heading, so it looks along the nose. A craft standing on its tail
    /// (|pitch| above <see cref="SteepNoseDegrees"/>) has no horizontal nose, and the camera takes <see cref="PadBearingDegrees"/>.
    /// </summary>
    /// <param name="noseHeadingDegrees">The nose's compass heading (the HUD's heading).</param>
    /// <param name="nosePitchDegrees">The nose's angle above the horizon (the HUD's pitch).</param>
    public static double InitialFlightBearingDegrees(double noseHeadingDegrees, double nosePitchDegrees)
    {
        if (double.IsNaN(noseHeadingDegrees) || double.IsNaN(nosePitchDegrees) || System.Math.Abs(nosePitchDegrees) > SteepNoseDegrees)
            return PadBearingDegrees;
        return Wrap(noseHeadingDegrees + 180.0);
    }

    /// <summary>The smallest angle between two bearings, degrees in [0, 180].</summary>
    public static double BearingDifferenceDegrees(double a, double b)
    {
        var d = Wrap(a - b);
        return d > 180.0 ? 360.0 - d : d;
    }

    /// <summary>
    /// Metres of the camera's offset from its target in (east, up, north) for a bearing, pitch and distance: the horizontal part points along the bearing.
    /// </summary>
    public static (double East, double Up, double North) CameraOffset(double bearingDegrees, double pitchDegrees, double distanceMetres)
    {
        var bearing = bearingDegrees * System.Math.PI / 180.0;
        var pitch = pitchDegrees * System.Math.PI / 180.0;
        var horizontal = System.Math.Cos(pitch) * distanceMetres;
        return (horizontal * System.Math.Sin(bearing), System.Math.Sin(pitch) * distanceMetres, horizontal * System.Math.Cos(bearing));
    }

    /// <summary>The yaw after a horizontal drag of <paramref name="pixels"/> (drag right turns the camera to the left around the craft).</summary>
    public static double YawAfterDrag(double yawRadians, double pixels) => yawRadians - pixels * RadiansPerPixel;

    /// <summary>The pitch after a vertical drag of <paramref name="pixels"/> (drag down raises the camera), held inside the limits.</summary>
    public static double PitchAfterDrag(double pitchRadians, double pixels) =>
        System.Math.Clamp(pitchRadians + pixels * RadiansPerPixel, -MaxPitchRadians, MaxPitchRadians);
}
