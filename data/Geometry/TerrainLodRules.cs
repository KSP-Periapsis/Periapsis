// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Geometry;

/// <summary>Plan 1499: what the graphics presets mean for the terrain's level of detail.</summary>
public static class TerrainLodRules
{
    /// <summary>
    /// The vertex spacing in pixels (see <see cref="TerrainQuadtree.TargetSpacingPixels"/>) of a graphics preset code (0 Low, 1 Medium, 2 High; out of range is clamped): Low 40, Medium 32, High 24.
    /// A leaf is between half of it and all of it, so High keeps vertices 12 to 24 pixels apart (the legacy rule left 15 to 29 at a 75 degree field of view in 1080 lines), Medium 16 to 32, Low 20 to 40.
    /// </summary>
    public static double TargetSpacingPixels(int presetLevel) => System.Math.Clamp(presetLevel, 0, 2) switch
    {
        2 => 24.0,
        1 => 32.0,
        _ => 40.0,
    };

    /// <summary>
    /// The index step (1, 2 or 4: every vertex, every second, every fourth) a chunk is drawn with. <paramref name="spacingPixels"/> is the spacing of its full 32 x 32 grid on screen; a step multiplies it, and
    /// the chunk is drawn at the coarsest step that keeps it at or under <paramref name="targetPixels"/>, so the mesh is never coarser than the preset's target whatever level the balance forced.
    /// A chunk keeps its <paramref name="current"/> step while that is still within the target and a coarser step would be over 90 % of it (a band against flipping). A chunk that reaches the
    /// near disc (<paramref name="nearGuard"/>) is always drawn whole.
    /// </summary>
    public static int DecimationStep(int current, double spacingPixels, double targetPixels, bool nearGuard)
    {
        if (nearGuard || targetPixels <= 0)
            return 1;
        var step = current < 1 ? 1 : current > 4 ? 4 : current;
        while (step > 1 && step * spacingPixels > targetPixels)
            step /= 2;
        while (step < 4 && step * 2 * spacingPixels <= 0.9 * targetPixels)
            step *= 2;
        return step;
    }

    /// <summary>Pixels per metre at one metre's distance for a vertical field of view and a viewport height in pixels (the factor <see cref="TerrainQuadtree.ProjectionScalePixels"/> takes).</summary>
    public static double ProjectionScalePixels(double verticalFovDegrees, double viewportHeightPixels)
    {
        var fov = System.Math.Clamp(verticalFovDegrees, 1.0, 170.0) * System.Math.PI / 180.0;
        return System.Math.Max(viewportHeightPixels, 1.0) / (2.0 * System.Math.Tan(fov * 0.5));
    }
}
