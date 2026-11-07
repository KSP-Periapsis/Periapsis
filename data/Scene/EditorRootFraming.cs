// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 1517: how the editor camera frames the first (root) part when it is placed (the original zooms to it): the orbit target is the middle of the part's box and the
/// distance is the one at which the box's bounding sphere fills <see cref="Fill"/> of the view's height. Pure, so a test can pin it.
/// </summary>
public static class EditorRootFraming
{
    /// <summary>The share of the view's height the part's bounding sphere takes [H]: a part that fills a sensible part of the view, with room around it to attach the next.</summary>
    public const double Fill = 0.45;

    /// <summary>The camera distance in metres for a part whose box has the given half-diagonal (<paramref name="boundsRadius"/>), seen with a vertical field of view of <paramref name="fovDegrees"/>.</summary>
    public static double Distance(double boundsRadius, double fovDegrees)
    {
        var half = Math.Tan(Math.Clamp(fovDegrees, 5.0, 120.0) * Math.PI / 360.0);
        return Math.Max(boundsRadius, 0.05) / (Fill * half);
    }
}
