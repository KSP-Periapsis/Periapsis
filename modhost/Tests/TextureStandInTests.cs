// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Periapsis.ModHost.Native.Game;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1771: a texture file under GameData is a stand-in named by its url, sized from the file's header (no install: the files are written here). The
/// database hands out the same object that a search of every object finds (a mod looks a texture up by its name, as Procedural Parts does).
/// </summary>
[Collection("NativeWorld")]
public sealed class TextureStandInTests : IDisposable
{
    private readonly string _root;
    private readonly string? _savedRoot;
    private readonly Func<IEnumerable<Texture>>? _savedAll;
    private readonly IDisposable _roots; // plan 1912: GameHooks.InstallRoot and the mods' root, put back by Dispose

    public TextureStandInTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "periapsis-1771-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "GameData", "Pack", "Parts"));
        _roots = Periapsis.ModHost.Native.Game.ModWriteOverlay.Restoring();
        _savedRoot = GameHooks.InstallRoot;
        _savedAll = GameDataTextures.All;
        GameHooks.InstallRoot = _root + Path.DirectorySeparatorChar;
        GameDataTextures.All = () => GameDatabase.Instance.GameDataTextureStandIns();
        GameDatabase.PeriapsisResetRoot();
    }

    public void Dispose()
    {
        _roots.Dispose();
        GameHooks.InstallRoot = _savedRoot;
        GameDataTextures.All = _savedAll;
        GameDatabase.PeriapsisResetRoot();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // a temporary folder; the next run makes its own
        }
    }

    [Fact]
    public void A_dds_texture_is_a_stand_in_named_by_its_url_with_the_size_of_its_header()
    {
        WriteFile("Pack/Parts/tank-dds.dds", Dds(width: 512, height: 256));
        var tex = GameDatabase.Instance.GetTexture("Pack/Parts/tank-dds", false);
        Assert.Equal("Pack/Parts/tank-dds", tex.name);
        Assert.Equal(512, tex.width);
        Assert.Equal(256, tex.height);
        Assert.False(tex.PeriapsisHasPixels);
    }

    [Fact]
    public void A_png_texture_gets_its_size_and_its_pixels_from_the_file()
    {
        WriteFile("Pack/Parts/label-png.png", Png(width: 3, height: 2));
        var tex = GameDatabase.Instance.GetTexture("Pack/Parts/label-png", false);
        Assert.Equal(3, tex.width);
        Assert.Equal(2, tex.height);
    }

    [Fact]
    public void A_jpeg_texture_reads_the_size_of_its_frame_header()
    {
        WriteFile("Pack/Parts/photo-jpg.jpg", Jpeg(width: 128, height: 64));
        var tex = GameDatabase.Instance.GetTexture("Pack/Parts/photo-jpg", false);
        Assert.Equal(128, tex.width);
        Assert.Equal(64, tex.height);
    }

    [Fact]
    public void The_database_and_a_search_of_every_object_hand_out_the_same_texture()
    {
        WriteFile("Pack/Parts/shared-dds.dds", Dds(width: 64, height: 32));
        var fromDatabase = GameDatabase.Instance.GetTexture("Pack/Parts/shared-dds", false);
        var found = Resources.FindObjectsOfTypeAll<Texture2D>().Single(t => t.name == "Pack/Parts/shared-dds");
        Assert.Same(fromDatabase, found);
        Assert.Equal(32, found.height);
    }

    [Fact]
    public void A_search_of_every_object_lists_each_texture_file_of_the_folder_once_by_its_url()
    {
        WriteFile("Pack/Parts/listed-dds.dds", Dds(width: 16, height: 16));
        WriteFile("Pack/Parts/listed-dds.png", Png(width: 8, height: 8));
        var names = Resources.FindObjectsOfTypeAll<Texture2D>().Select(t => t.name).Where(n => n.StartsWith("Pack/Parts/listed", StringComparison.Ordinal)).ToList();
        Assert.Single(names);
        Assert.Equal("Pack/Parts/listed-dds", names[0]);
    }

    [Fact]
    public void A_url_with_no_file_is_an_empty_texture_of_that_name_and_is_not_listed()
    {
        var tex = GameDatabase.Instance.GetTexture("Pack/Parts/absent", false);
        Assert.Equal("Pack/Parts/absent", tex.name);
        Assert.Equal(0, tex.width);
        Assert.DoesNotContain(Resources.FindObjectsOfTypeAll<Texture2D>(), t => t.name == "Pack/Parts/absent");
    }

    [Fact]
    public void A_format_without_a_header_reader_is_a_stand_in_of_size_zero()
    {
        WriteFile("Pack/Parts/odd-mbm.mbm", new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        var tex = GameDatabase.Instance.GetTexture("Pack/Parts/odd-mbm", false);
        Assert.Equal("Pack/Parts/odd-mbm", tex.name);
        Assert.Equal(0, tex.width);
    }

    private void WriteFile(string relative, byte[] bytes) =>
        File.WriteAllBytes(Path.Combine(_root, "GameData", relative.Replace('/', Path.DirectorySeparatorChar)), bytes);

    private static byte[] Dds(int width, int height)
    {
        var b = new byte[128];
        Encoding.ASCII.GetBytes("DDS ").CopyTo(b, 0);
        BitConverter.GetBytes(124).CopyTo(b, 4);
        BitConverter.GetBytes(height).CopyTo(b, 12);
        BitConverter.GetBytes(width).CopyTo(b, 16);
        return b;
    }

    private static byte[] Png(int width, int height)
    {
        var b = new byte[33];
        new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(b, 0);
        BigEndian(width).CopyTo(b, 16);
        BigEndian(height).CopyTo(b, 20);
        return b;
    }

    private static byte[] Jpeg(int width, int height)
    {
        var bytes = new List<byte> { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        bytes.AddRange(new byte[14]); // the APP0 segment's body
        bytes.AddRange(new byte[] { 0xFF, 0xC0, 0x00, 0x11, 8 });
        bytes.AddRange(BigEndian16(height));
        bytes.AddRange(BigEndian16(width));
        bytes.AddRange(new byte[9]); // the components
        return bytes.ToArray();
    }

    private static byte[] BigEndian(int value) => new[] { (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value };

    private static byte[] BigEndian16(int value) => new[] { (byte)(value >> 8), (byte)value };
}
