// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>
/// Plan 1499: horizon culling of terrain and water chunks. A chunk is hidden when every point of it is behind the body as the camera sees it. The occluder is the ball of
/// radius <c>R_o</c>, the lowest ground radius anywhere on the body, which lies inside the solid body, so anything it hides the body hides. For a camera at distance <c>d</c> from the
/// centre, a point at radius <c>r</c> and angle <c>theta</c> from the camera's direction is visible only if <c>theta &lt;= acos(R_o / d) + acos(R_o / r)</c> (the tangent from the camera
/// to the ball, and the point where that tangent line reaches radius r). A chunk is hidden when its nearest direction (the angle to its centre less its angular radius) is past that for
/// the highest radius it reaches. The margin therefore comes from the chunk's own bounds and the body's own lowest ground, not from a constant, and errs on the side of drawing.
/// </summary>
public static class TerrainHorizon
{
    /// <summary>The angle from the camera's direction past which a point at <paramref name="pointRadius"/> is behind the ball of <paramref name="occluderRadius"/>, as seen from <paramref name="cameraDistance"/>.</summary>
    public static double HorizonAngle(double occluderRadius, double cameraDistance, double pointRadius) =>
        System.Math.Acos(System.Math.Min(1.0, occluderRadius / cameraDistance)) + System.Math.Acos(System.Math.Min(1.0, occluderRadius / pointRadius));

    /// <summary>
    /// True when a chunk that lies within <paramref name="angularRadius"/> (radians) of the unit direction <paramref name="centreDirection"/> and reaches no higher than <paramref name="maxRadius"/> from the
    /// body's centre is wholly behind the horizon seen from <paramref name="camera"/>. The chunk's own cap is tighter than a bounding sphere, which matters for the big coarse chunks.
    /// </summary>
    public static bool IsHiddenCap(Vec3d camera, Vec3d centreDirection, double angularRadius, double maxRadius, double occluderRadius)
    {
        var d = camera.Length;
        if (!(occluderRadius > 0) || d <= occluderRadius * 1.0000001)
            return false;
        var cos = System.Math.Clamp(camera.Dot(centreDirection) / d, -1.0, 1.0);
        var nearest = System.Math.Acos(cos) - angularRadius;
        if (nearest <= 0)
            return false;
        return nearest > HorizonAngle(occluderRadius, d, System.Math.Max(maxRadius, occluderRadius));
    }

    /// <summary>
    /// True when a chunk whose bounding sphere has its centre at <paramref name="chunkCentre"/> (body-centred metres) and radius <paramref name="chunkRadius"/> is wholly behind the horizon
    /// seen from <paramref name="camera"/>. False when the camera is inside the occluder ball (a camera below the lowest ground sees everything it is given).
    /// </summary>
    public static bool IsHidden(Vec3d camera, Vec3d chunkCentre, double chunkRadius, double occluderRadius)
    {
        var d = camera.Length;
        var c = chunkCentre.Length;
        if (!(occluderRadius > 0) || d <= occluderRadius * 1.0000001 || c < 1e-9)
            return false;
        var cos = System.Math.Clamp(camera.Dot(chunkCentre) / (d * c), -1.0, 1.0);
        var angle = System.Math.Acos(cos);
        var angular = chunkRadius >= c ? System.Math.PI : System.Math.Asin(chunkRadius / c);
        var nearest = angle - angular;
        if (nearest <= 0)
            return false;
        return nearest > HorizonAngle(occluderRadius, d, c + chunkRadius);
    }
}
