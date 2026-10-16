// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>The shadow-map size tiers of a shadow quality level. Each head maps a tier onto its own engine's setting.</summary>
public enum ShadowResolutionTier
{
    /// <summary>No shadow map (the Off level).</summary>
    None = 0,

    /// <summary>A medium map: <see cref="ShadowQualityProfile.MapSizeTexels"/> 1024.</summary>
    Medium = 1,

    /// <summary>A high map: 2048 texels.</summary>
    High = 2,

    /// <summary>A very high map: 4096 texels.</summary>
    VeryHigh = 3,
}

/// <summary>What one shadow quality level means (plan 313): whether the sun casts, hard or soft edges, cascade count and shadow-map size.</summary>
/// <param name="Level">One of the <c>GraphicsSettings.ShadowQuality…</c> codes.</param>
/// <param name="Enabled">Whether the sun casts realtime shadows.</param>
/// <param name="Soft">Soft (filtered) edges rather than hard.</param>
/// <param name="Cascades">Cascade count (0 when disabled).</param>
/// <param name="Tier">The shadow-map size tier.</param>
/// <param name="MapSizeTexels">The shadow-map edge in texels (0 when disabled).</param>
public readonly record struct ShadowQualityProfile(int Level, bool Enabled, bool Soft, int Cascades, ShadowResolutionTier Tier, int MapSizeTexels);

/// <summary>
/// The shadow quality level table, shared by every head (plan 313; it lived in the Unity applier). Off: none. Low: hard, 2 cascades, medium map.
/// Medium: soft, 2 cascades, high map. High: soft, 4 cascades, very high map. The draw distance is a separate setting
/// (<see cref="GraphicsSettings.ShadowDistanceMetres"/>).
/// </summary>
public static class ShadowQualityRules
{
    /// <summary>The level names, indexed by level code.</summary>
    public static IReadOnlyList<string> Names { get; } = new[] { "Off", "Low", "Medium", "High" };

    /// <summary>The profile of <paramref name="level"/>; an out-of-range level is clamped into Off..High.</summary>
    public static ShadowQualityProfile Profile(int level)
    {
        var clamped = Math.Min(GraphicsSettings.ShadowQualityHigh, Math.Max(GraphicsSettings.ShadowQualityOff, level));
        return clamped switch
        {
            GraphicsSettings.ShadowQualityHigh => new ShadowQualityProfile(clamped, true, true, 4, ShadowResolutionTier.VeryHigh, 4096),
            GraphicsSettings.ShadowQualityMedium => new ShadowQualityProfile(clamped, true, true, 2, ShadowResolutionTier.High, 2048),
            GraphicsSettings.ShadowQualityLow => new ShadowQualityProfile(clamped, true, false, 2, ShadowResolutionTier.Medium, 1024),
            _ => new ShadowQualityProfile(clamped, false, false, 0, ShadowResolutionTier.None, 0),
        };
    }
}
