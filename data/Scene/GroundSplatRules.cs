// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>
/// The space-centre ground splat family (plan 036f, plan 280): which material properties form the tarmac and grass blend, their defaults, and the
/// blend arithmetic, so the presentation heads draw the same ground. A material is of the family when it names a <c>_BlendMaskTexture</c>. Its
/// three detail textures (tarmac, near grass, far grass) tile per metre in the site's horizontal plane at the material's own tilings; the mask is read
/// from the mesh's second texture coordinate (one whole-site plan across the surface) and a smooth step about <see cref="GroundSplatParameters.Cutoff"/>
/// picks tarmac over grass. The grass is the near texture fading into the far one with the view distance, tinted by <c>_Color</c> and <c>_GrassColor</c>;
/// the tarmac is tinted by <c>_TarmacColor</c> only (a terrain tint over the tarmac turned the asphalt olive, plan 182). Confidence [P]: the arithmetic is
/// this project's own over the decoded properties, not a reading of the original shader (plan 036f, plan 224).
/// </summary>
public static class GroundSplatRules
{
    /// <summary>The property whose presence marks a material as of the family.</summary>
    public const string BlendMaskProperty = "_BlendMaskTexture";

    /// <summary>The near-grass detail texture property.</summary>
    public const string NearGrassProperty = "_NearGrassTexture";

    /// <summary>The far-grass detail texture property.</summary>
    public const string FarGrassProperty = "_FarGrassTexture";

    /// <summary>The tarmac detail texture property.</summary>
    public const string TarmacProperty = "_TarmacTexture";

    /// <summary>Half-width of the smooth step between tarmac and grass, in mask units.</summary>
    public const float SoftEdge = 0.05f;

    /// <summary>The mask channel that drives the split: red.</summary>
    public const int MaskChannel = 0;

    /// <summary>True when a material's properties name a <c>_BlendMaskTexture</c>.</summary>
    public static bool IsSplat(IReadOnlyList<MaterialProperty> properties)
    {
        foreach (var p in properties)
        {
            if (p.Kind == MaterialPropertyKind.Texture && string.Equals(p.Name, BlendMaskProperty, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>The splat parameters of a material's properties; a property the material lacks keeps its default.</summary>
    public static GroundSplatParameters Read(IReadOnlyList<MaterialProperty> properties)
    {
        var result = new GroundSplatParameters();
        foreach (var p in properties)
        {
            var f = p.Floats;
            switch (p.Kind)
            {
                case MaterialPropertyKind.Scalar when f is { Length: >= 1 }:
                    switch (p.Name)
                    {
                        case "_Tiling": result = result with { Tiling = f[0] }; break;
                        case "_NearGrassTiling": result = result with { NearGrassTiling = f[0] }; break;
                        case "_FarGrassTiling": result = result with { FarGrassTiling = f[0] }; break;
                        case "_Cutoff": result = result with { Cutoff = f[0] }; break;
                        case "_FarGrassBlendDistance": result = result with { FarGrassBlendDistance = f[0] }; break;
                    }
                    break;
                case MaterialPropertyKind.Color when f is { Length: >= 4 }:
                    switch (p.Name)
                    {
                        case "_Color": result = result with { Color = new float[] { f[0], f[1], f[2], f[3] } }; break;
                        case "_GrassColor": result = result with { GrassColor = new float[] { f[0], f[1], f[2], f[3] } }; break;
                        case "_TarmacColor": result = result with { TarmacColor = new float[] { f[0], f[1], f[2], f[3] } }; break;
                    }
                    break;
            }
        }
        return result;
    }

    /// <summary>Tarmac weight (1 tarmac, 0 grass) for a mask value: a smooth step from <c>cutoff - SoftEdge</c> to <c>cutoff + SoftEdge</c>.</summary>
    public static float Split(float maskValue, float cutoff)
    {
        var t = Math.Clamp((maskValue - (cutoff - SoftEdge)) / (2f * SoftEdge), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>How far the near grass has faded into the far grass at a view distance: linear to 1 at <paramref name="blendDistance"/> (never divided by less than 1e-3).</summary>
    public static float FarGrassWeight(float distance, float blendDistance) =>
        Math.Clamp(distance / Math.Max(blendDistance, 1e-3f), 0f, 1f);

    /// <summary>One colour channel of the ground: the grass (near fading to far, times <paramref name="grassTint"/> and <paramref name="color"/>) against the tarmac (times <paramref name="tarmacTint"/>) by <paramref name="split"/>.</summary>
    public static float BlendChannel(float nearGrass, float farGrass, float farWeight, float tarmac, float split, float grassTint, float color, float tarmacTint)
    {
        var grass = nearGrass + (farGrass - nearGrass) * farWeight;
        var g = grass * grassTint * color;
        var t = tarmac * tarmacTint;
        return g + (t - g) * split;
    }
}

/// <summary>The scalars and tints of one ground splat material (<see cref="GroundSplatRules.Read"/>).</summary>
public sealed record GroundSplatParameters
{
    private static readonly float[] White = { 1f, 1f, 1f, 1f };

    /// <summary>Tarmac repeats per metre in the site plane (default 1).</summary>
    public float Tiling { get; init; } = 1f;

    /// <summary>Near-grass repeats per metre (default 1).</summary>
    public float NearGrassTiling { get; init; } = 1f;

    /// <summary>Far-grass repeats per metre (default 1).</summary>
    public float FarGrassTiling { get; init; } = 1f;

    /// <summary>Mask value at which the ground turns from grass to tarmac (default 0.5).</summary>
    public float Cutoff { get; init; } = 0.5f;

    /// <summary>View distance, metres, at which the near grass has fully faded into the far grass (default 125).</summary>
    public float FarGrassBlendDistance { get; init; } = 125f;

    /// <summary>The terrain tint, RGBA; tints the grass only (default white).</summary>
    public float[] Color { get; init; } = White;

    /// <summary>The grass tint, RGBA (default white).</summary>
    public float[] GrassColor { get; init; } = White;

    /// <summary>The tarmac tint, RGBA (default white).</summary>
    public float[] TarmacColor { get; init; } = White;
}
