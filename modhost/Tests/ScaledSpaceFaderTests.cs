// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1798: a body's scaled-space fader makes its renderer, with the body's colour map as the main texture of its material (SCANsat's
/// visual map reads it: "GetVisualMapTexturesForBody returned a null material"). A body with no map keeps no renderer. The map is asked for once.
/// Plan 1966: the renderer is a field (SCANsat reads it with a field load) and is made when the map is given, not on the first read.
/// </summary>
[Collection("NativeWorld")]
public sealed class ScaledSpaceFaderTests
{
    [Fact]
    public void The_renderer_is_made_when_the_map_is_given_with_the_maps_texture()
    {
        var scaled = new GameObject("ScaledBody");
        var fader = scaled.AddComponent<ScaledSpaceFader>();
        var map = new Texture2D(4, 2, TextureFormat.RGBA32, false) { name = "map" };
        var asked = 0;
        fader.PeriapsisMainTexture = () =>
        {
            asked++;
            return map;
        };

        var renderer = fader.r;

        Assert.NotNull(renderer);
        Assert.Same(renderer, scaled.GetComponent<Renderer>());
        Assert.Same(map, renderer.sharedMaterial.mainTexture);
        Assert.Same(renderer, fader.r);
        Assert.Equal(1, asked);
    }

    [Fact]
    public void A_body_with_no_map_keeps_no_renderer()
    {
        var scaled = new GameObject("ScaledBody");
        var fader = scaled.AddComponent<ScaledSpaceFader>();
        fader.PeriapsisMainTexture = () => null;

        Assert.Null(fader.r);
        Assert.Null(scaled.GetComponent<Renderer>());
    }
}
