// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using UnityEngine;
using Xunit.Abstractions;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2035: the picture files of the mods' rail buttons. A PNG (ToolbarControl's and the alarm clock's buttons) and a DXT DDS (Wildblue's
/// Kerbal Actuators button) must each read with visible pixels, or the rail draws an empty button.
/// </summary>
public sealed class RailPictureFileTests
{
    private readonly ITestOutputHelper _output;

    public RailPictureFileTests(ITestOutputHelper output) => _output = output;

    private static string? InstallFile(params string[] parts)
    {
        var install = System.Environment.GetEnvironmentVariable("PERIAPSIS_KSP_INSTALL");
        if (string.IsNullOrEmpty(install))
            return null; // install tier: no reference install in this run
        var path = Path.Combine(new[] { install, "GameData" }.Concat(parts).ToArray());
        return File.Exists(path) ? path : null;
    }

    [Fact]
    public void A_png_button_picture_decodes_with_visible_pixels()
    {
        var path = InstallFile("001_ToolbarControl", "PluginData", "Textures", "toolbar_38.png");
        if (path is null)
            return;
        var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false);
        Assert.True(tex.LoadImage(File.ReadAllBytes(path)));
        Assert.Equal(38, tex.width);
        Assert.True(tex.PeriapsisHasPixels);
        var opaque = 0;
        foreach (var px in tex.GetPixels32())
            if (px.a > 127)
                opaque++;
        _output.WriteLine($"opaque pixels: {opaque} of {tex.width * tex.height}");
        Assert.True(opaque > 100);
    }

    [Fact]
    public void A_dxt_dds_button_picture_decodes_with_visible_pixels()
    {
        var path = InstallFile("WildBlueIndustries", "001KerbalActuators", "Icons", "VTOLAppButton.dds");
        if (path is null)
            return;
        var decoded = DdsTextureFile.Decode(File.ReadAllBytes(path));
        Assert.NotNull(decoded);
        var (w, h, rgba) = decoded!.Value;
        _output.WriteLine($"DDS {w}x{h}, {rgba.Length} bytes");
        Assert.True(w > 0 && h > 0);
        Assert.Equal(w * h * 4, rgba.Length);
        var opaque = 0;
        for (var i = 3; i < rgba.Length; i += 4)
            if (rgba[i] > 127)
                opaque++;
        _output.WriteLine($"opaque pixels: {opaque} of {w * h}");
        Assert.True(opaque > 0);
    }

    [Fact]
    public void A_dds_that_is_not_dxt_is_refused()
    {
        var bytes = new byte[128];
        System.Text.Encoding.ASCII.GetBytes("DDS ").CopyTo(bytes, 0);
        bytes[4] = 124;
        System.Text.Encoding.ASCII.GetBytes("ARGB").CopyTo(bytes, 84);
        Assert.Null(DdsTextureFile.Decode(bytes));
    }
}
