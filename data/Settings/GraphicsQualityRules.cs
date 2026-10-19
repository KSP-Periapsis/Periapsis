// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>What one graphics quality preset means (plan 345): the options it sets and the shader levels it implies.</summary>
/// <param name="Level">One of <see cref="GraphicsQualityRules.Low"/>, <see cref="GraphicsQualityRules.Medium"/>, <see cref="GraphicsQualityRules.High"/>.</param>
/// <param name="ShadowQuality">The sun shadow level it sets (a <c>GraphicsSettings.ShadowQuality…</c> code).</param>
/// <param name="Msaa">The antialiasing sample count it sets.</param>
/// <param name="RenderScale">The 3D render scale it sets (1 = the window's pixels; less is upscaled).</param>
/// <param name="LodBias">The terrain and water shaders' footprint multiplier that retires a noise octave (1.5 = an octave goes when its cell is under one and a half pixels).</param>
/// <param name="DetailQuality">The terrain detail lookups: 2 both everywhere, 1 the turned second one only within 1500 m, 0 one.</param>
/// <param name="MaxLights">The most part lights that are real lights at once (plan 373); the rest only show their glow.</param>
public readonly record struct GraphicsQualityProfile(int Level, int ShadowQuality, int Msaa, double RenderScale, double LodBias, int DetailQuality, int MaxLights);

/// <summary>
/// The graphics quality presets (plan 345), shared by every head. High is the look the head had before the presets (full terrain detail, a full-resolution picture) with softer
/// shadows; Medium keeps the look and spends less (the sun's shadows as before, the picture at 77 % and upscaled (FSR's ultra-quality ratio), the fine terrain and wave octaves retired at four times the pixel size,
/// one detail lookup beyond 1.5 km); Low drops the shadows, renders at 59 % (FSR's balanced ratio) and keeps only the coarse octaves. Plan 373 adds the number of real part
/// lights: Low 8, Medium 16, High 32.
/// </summary>
public static class GraphicsQualityRules
{
    /// <summary>The preset code of Low.</summary>
    public const int Low = 0;

    /// <summary>The preset code of Medium.</summary>
    public const int Medium = 1;

    /// <summary>The preset code of High.</summary>
    public const int High = 2;

    /// <summary>The preset names, indexed by code.</summary>
    public static IReadOnlyList<string> Names { get; } = new[] { "Low", "Medium", "High" };

    /// <summary>The profile of <paramref name="level"/>; a code out of range is clamped into Low..High.</summary>
    public static GraphicsQualityProfile Profile(int level)
    {
        var clamped = Math.Min(High, Math.Max(Low, level));
        return clamped switch
        {
            High => new GraphicsQualityProfile(High, GraphicsSettings.ShadowQualityMedium, 0, 1.0, 1.5, 2, 32),
            Medium => new GraphicsQualityProfile(Medium, GraphicsSettings.ShadowQualityLow, 0, 0.77, 6.0, 1, 16),
            _ => new GraphicsQualityProfile(Low, GraphicsSettings.ShadowQualityOff, 0, 0.59, 14.0, 0, 8),
        };
    }

    /// <summary>
    /// The preset a machine starts on when none was ever chosen: Medium on an integrated GPU, High on a discrete one, Medium when the kind is unknown.
    /// </summary>
    public static int DefaultFor(bool? integratedGpu) => integratedGpu switch
    {
        true => Medium,
        false => High,
        _ => Medium,
    };

    /// <summary>
    /// Plan 385: the milliseconds a frame the map may spend rebuilding the planned orbit while a manoeuvre node is dragged (the preview is rebuilt as often as this allows):
    /// Low 2, Medium 3, High 5. A stored preset below Low (never chosen) is High.
    /// </summary>
    public static double NodeDragBudgetMs(int storedLevel) => (storedLevel < Low ? High : Math.Min(High, storedLevel)) switch
    {
        High => 5.0,
        Medium => 3.0,
        _ => 2.0,
    };

    /// <summary>The shader levels in force for a stored preset: a game that never chose one (a negative code) keeps the full detail it always had.</summary>
    public static GraphicsQualityProfile ShaderLevels(int storedLevel) => Profile(storedLevel < Low ? High : storedLevel);
}
