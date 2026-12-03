// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Bundles;
using Periapsis.ModHost.Native.Bundles;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2037: SCANsat's icon bundle. Its toolbar sprites are packed in a sprite atlas (no texture of their own) and are not in the container, so
/// <c>AssetBundle.LoadAllAssets&lt;Sprite&gt;</c> must answer for them with the atlas picture at their rectangle; its UI prefabs take sprites from
/// the icon bundle beside them (a file id), which must resolve through the folder. Install tier: skipped without <c>PERIAPSIS_KSP_INSTALL</c>.
/// </summary>
public sealed class ScanIconsBundleTests
{
    private static string? Resources()
    {
        var install = Environment.GetEnvironmentVariable("PERIAPSIS_KSP_INSTALL");
        var folder = install is null ? null : Path.Combine(install, "GameData", "SCANsat", "Resources");
        return folder is not null && File.Exists(Path.Combine(folder, "scan_icons.scan")) ? folder : null;
    }

    private static int VisiblePixels(Texture2D texture) => texture.GetPixels().Count(c => c.a > 0);

    [Fact]
    public void A_packed_toolbar_sprite_is_an_asset_with_the_atlas_picture_at_its_rectangle()
    {
        if (Resources() is not { } folder)
            return;
        var assets = new BundlePrefabs(BundleFile.Read(Path.Combine(folder, "scan_icons.scan"))).Assets();
        var sprite = Assert.IsType<Sprite>(assets.Single(a => a.Key == "SCAN_Settings_Icon").Value);
        Assert.NotNull(sprite.texture);
        Assert.Equal(256, sprite.texture.width);
        Assert.Equal(32f, sprite.rect.width);
        Assert.Equal(32f, sprite.rect.height);
        Assert.True(VisiblePixels(sprite.texture) > 0, "the atlas picture has visible pixels");
    }

    [Fact]
    public void Sprites_outside_the_container_are_assets_too()
    {
        if (Resources() is not { } folder)
            return;
        var names = new BundlePrefabs(BundleFile.Read(Path.Combine(folder, "scan_icons.scan"))).Assets().Select(a => a.Value.name).ToList();
        // The container holds the picture sprites (assets/images/...); SCAN_Zoom_Min is a packed toolbar icon outside it.
        Assert.Contains("SCAN_Zoom_Min", names);
        Assert.Contains("PodIcon", names);
    }

    [Fact]
    public void A_file_id_names_the_bundle_beside_it_by_its_serialized_name()
    {
        if (Resources() is not { } folder)
            return;
        var prefabs = Path.Combine(folder, "scan_prefabs.scan");
        var find = BundleSiblings.In(prefabs);
        var icons = find("CAB-7bd27ea6b2866287ea2b85148151c562");
        Assert.NotNull(icons);
        Assert.Equal(Path.GetFullPath(Path.Combine(folder, "scan_icons.scan")), Path.GetFullPath(icons!.Path));
        Assert.Null(find("CAB-not-in-this-folder"));
    }

    /// <summary>
    /// Plan 2039: the large icons of the big map's buttons are packed in the icon bundle's atlas, which the prefab bundle names by a file id (2). The atlas
    /// entry must be read in the icon bundle's own context, or the sprite has no texture (a 0 by 0 square).
    /// </summary>
    [Fact]
    public void A_large_icon_packed_in_the_sibling_atlas_has_its_picture()
    {
        if (Resources() is not { } folder)
            return;
        var prefabs = Path.Combine(folder, "scan_prefabs.scan");
        var assets = new BundlePrefabs(BundleFile.Read(prefabs), BundleSiblings.In(prefabs)).Assets();
        var sprite = Assert.IsType<Sprite>(assets.Single(a => a.Key == "SCAN_Settings_Icon_Large").Value);
        Assert.NotNull(sprite.texture);
        Assert.True(sprite.texture.width > 0 && sprite.texture.height > 0, "the atlas texture is read");
        Assert.True(VisiblePixels(sprite.texture) > 0, "the atlas picture has visible pixels");
    }

    [Fact]
    public void The_prefab_bundle_names_its_icon_bundle_as_a_file()
    {
        if (Resources() is not { } folder)
            return;
        var file = BundleFile.Read(Path.Combine(folder, "scan_prefabs.scan"));
        Assert.Contains(file.Externals, e => e.PathName.EndsWith("CAB-7bd27ea6b2866287ea2b85148151c562", StringComparison.Ordinal));
        Assert.Equal("CAB-ec522612b16e95b58edfbb7b765c16dd", file.SerializedName);
    }
}
