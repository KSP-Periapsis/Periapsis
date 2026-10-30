// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 461: the texture catalogue opens its .assets files instead of reading each whole and keeping the array in every entry (730 MB of the managed heap for the install's two big files).
/// The pixels it hands out must be the ones the whole-file read gave, for an inline texture (read from its own object in the file) and a streamed one (from its .resS file).
/// Install-backed: returns early without the install.
/// </summary>
[Trait("Tier", "Install")]
public class BodyTextureCatalogFileBacked461Tests
{
    [InstallFact]
    public void Pixel_bytes_of_inline_and_streamed_textures_equal_the_whole_file_read()
    {
        var data = KspCorpus.KspDataDirectory;
        if (data == null)
            return;
        // The smallest files that hold both kinds, so the whole-file read below stays cheap.
        var checkedInline = 0;
        var checkedStreamed = 0;
        foreach (var name in new[] { "sharedassets2.assets", "sharedassets6.assets", "sharedassets4.assets", "sharedassets5.assets" })
        {
            var path = Path.Combine(data, name);
            if (!File.Exists(path))
                continue;
            var catalogue = BodyTextureCatalog.BuildFromFiles(new[] { path });
            var whole = File.ReadAllBytes(path);
            var file = SerializedFile.Parse(whole);
            foreach (var texture in file.EnumerateByClassId(28).Select(t => t.Object))
            {
                var start = file.GetObjectOffset(texture);
                var end = start + texture.ByteSize;
                SceneTexture2D parsed;
                try
                {
                    parsed = SceneTexture2D.Parse(whole, start, end);
                }
                catch
                {
                    continue;
                }
                if (string.IsNullOrEmpty(parsed.Name))
                    continue;
                // Several textures can share a name: one of the entries of that name has these pixels.
                var entries = catalogue.FindByName(parsed.Name).Where(e => e.IsStreamed == parsed.IsStreamed && e.Width == parsed.Width && e.Height == parsed.Height && e.TextureFormat == parsed.TextureFormat).ToList();
                Assert.NotEmpty(entries);
                if (parsed.IsStreamed ? checkedStreamed >= 6 : checkedInline >= 6)
                    continue;
                var expected = SceneTextureStream.ReadPixelBytes(Path.GetDirectoryName(path)!, whole, start, end, parsed);
                if (expected is null)
                    continue;
                Assert.True(entries.Any(e => catalogue.ReadPixelBytes(e) is { } actual && expected.AsSpan().SequenceEqual(actual)), $"{name}: texture '{parsed.Name}' pixels differ");
                if (parsed.IsStreamed)
                    checkedStreamed++;
                else
                    checkedInline++;
            }
        }
        Assert.True(checkedInline + checkedStreamed > 0, "no texture was compared");
    }
}
