// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 302: which direction a head's sun light takes. Both heads aim it from the snapshot's sun direction (<see cref="RenderVesselSnapshot.CameraLocalSunDirection"/>,
/// vessel to star), the one the parts, the shared <see cref="AtmosphereRules.SunVisibility(Vec3, Vec3, double, double)"/> and the sky all read. Unity used to rebuild it
/// from the camera origin and a display angle, and read 88 degrees up for a site where the sun was 70.
/// </summary>
public static class SunLightRules
{
    /// <summary>
    /// Unit direction towards the sun, in sim axes, in the frame the head draws in: the snapshot's direction when it has one, else <paramref name="fallbackToSun"/>
    /// (inertial, the sun's position minus the focus). A head that draws in the body-fixed frame (Unity's surface and rover views) passes the display angle, and
    /// both sources are turned by it the same way the head turns positions; NaN leaves them inertial. Null when neither source has a direction.
    /// </summary>
    public static Vec3? DirectionToSun(Float3? snapshotToSun, Vec3 fallbackToSun, double displayThetaRadians)
    {
        var v = snapshotToSun is { } s ? new Vec3(s.X, s.Y, s.Z) : fallbackToSun;
        if (v.SqrMagnitude < 1e-12)
            return null;
        if (!double.IsNaN(displayThetaRadians))
            v = BodyFixedFrame.FromInertial(v, displayThetaRadians);
        return v.Normalized;
    }

    /// <summary>The sun's elevation above the local horizontal, radians, for a unit up and a unit direction towards the sun.</summary>
    public static double Elevation(Vec3 upUnit, Vec3 towardsSunUnit) =>
        System.Math.Asin(System.Math.Clamp(Vec3.Dot(upUnit, towardsSunUnit), -1.0, 1.0));

    /// <summary>
    /// Plan 305: where a head draws the star's disc, so it sits in the middle of the sun's glow: on the light's own direction from the camera, at the distance the head
    /// keeps the star (a display distance, not a real one). A head's body positions are display-scaled and anchored on its scene origin, so the star's own position
    /// can lie a few degrees off the direction the light, the sky glow and the parts' sun share (owner: the disc was a few degrees off its glow).
    /// </summary>
    /// <param name="cameraPosition">The camera's position in the head's scene.</param>
    /// <param name="towardsSunUnit">Unit direction towards the sun, as <see cref="DirectionToSun"/> returns it, turned into the head's own axes.</param>
    /// <param name="distance">How far from the camera the disc is drawn.</param>
    public static Vec3 SunDiscPosition(Vec3 cameraPosition, Vec3 towardsSunUnit, double distance) =>
        cameraPosition + towardsSunUnit.Normalized * distance;
}
