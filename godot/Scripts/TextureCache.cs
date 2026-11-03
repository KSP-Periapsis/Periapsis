// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Data.Texture;

namespace Periapsis.GodotHead;

/// <summary>
/// Model textures through Godot's runtime image loaders: DDS, PNG, TGA (engine loaders) and MBM (a 20-byte header over raw
/// RGBA32 rows, as the Unity head reads it). One <see cref="ImageTexture"/> per resolved file. A reference that does not
/// resolve, or a file that does not decode, is logged once and gives an untextured fallback.
/// </summary>
/// <remarks>
/// <para><b>Row order (plan 278): every image enters Godot in the memory order of the Unity head, and no texture coordinate is ever flipped.</b> Sampling is by index:
/// v = 0 is the first row in memory in both engines, and the model files' coordinates were authored for Unity, whose textures hold the bottom row first. So each source
/// must arrive in that order. How the Unity head loads each one (<c>TextureLoader</c>) decides it: a DDS file is read raw (<c>LoadRawTextureData</c>), so file order is
/// Unity order; an MBM file is read raw, so file order again; a PNG or TGA goes through <c>ImageConversion.LoadImage</c>, which flips it to bottom-first, while Godot's
/// decoders give the top scanline first, so those two are flipped here. Textures from the install's asset files (<see cref="FacilityTextures"/>) are Unity's own memory
/// and arrive as stored. Plan 262 had flipped the facility meshes' v instead, on the reasoning that Godot is top-first; that reversed every facility texture (the
/// flag in the assembly building's room hung upside down), and plan 258 left the PNG parts (24 of 933 textured materials) reversed.</para>
/// </remarks>
public sealed class TextureCache
{
    private readonly Dictionary<string, ImageTexture?> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unresolved = new(StringComparer.Ordinal);
    private readonly Action<string> _log;

    public TextureCache(Action<string> log) => _log = log;

    /// <summary>Resolves <paramref name="reference"/> beside <paramref name="directory"/> (TextureResolver rules), then loads it.</summary>
    public ImageTexture? Get(string directory, string reference)
    {
        return Get(directory, reference, null);
    }

    /// <summary>The number of texture references no rule resolved (plan 629: the mods scenario reports it; a stock run has none that matter).</summary>
    public int UnresolvedCount { get; private set; }

    /// <summary>
    /// Resolves <paramref name="reference"/> as <see cref="PartAssetResolver.ResolveTexture"/> does (beside the model through the part's <c>MODEL</c> texture replacements, plan 353; then, for a model outside
    /// the stock folders, as a <c>GameData</c> URL and by file name, plan 629), then loads it.
    /// </summary>
    public ImageTexture? Get(string directory, string reference, IReadOnlyDictionary<string, string>? textureMap)
    {
        var resolved = PartAssetResolver.ResolveTexture(directory, reference, textureMap);
        if (!resolved.Success || resolved.ResolvedPath is null)
        {
            if (_unresolved.Add(directory + "|" + reference))
                UnresolvedCount++;
            WarnOnce("unresolved|" + directory + "|" + reference, $"texture '{reference}' not found beside '{directory}'; untextured");
            return null;
        }
        return Load(resolved.ResolvedPath);
    }

    /// <summary>Loads one texture file. Cached per path; a failure is cached as null and logged once.</summary>
    public ImageTexture? Load(string path)
    {
        if (_byPath.TryGetValue(path, out var cached))
            return cached;

        ImageTexture? texture = null;
        try
        {
            var txLap = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
            Image? image;
            using (LoadTimeline.Time("part textures decode"))
                image = Decode(path);
            Periapsis.Sim.Diagnostics.FrameProfiler.Lap("tx.decode", ref txLap);
            if (image is null)
                WarnOnce("undecoded|" + path, $"texture '{Path.GetFileName(path)}' has no runtime loader here; untextured");
            else
            {
                using (LoadTimeline.Time("part textures upload"))
                    texture = ImageTexture.CreateFromImage(image);
                Periapsis.Sim.Diagnostics.FrameProfiler.Lap("tx.upload", ref txLap);
            }
        }
        catch (Exception ex)
        {
            WarnOnce("error|" + path, $"texture '{Path.GetFileName(path)}' failed to load ({ex.GetType().Name}: {ex.Message}); untextured");
        }

        _byPath[path] = texture;
        return texture;
    }

    private readonly Dictionary<string, ImageTexture?> _normalByPath = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Plan 1454: loads a normal map. A DDS is Unity's DXT5nm packing (x in alpha, y in green) and is unpacked to the plain vector Godot reads; a PNG, TGA or MBM holds the vector as RGB
    /// already. Cached apart from the colour copy of the same file.
    /// </summary>
    public ImageTexture? LoadNormal(string path)
    {
        if (_normalByPath.TryGetValue(path, out var cached))
            return cached;
        ImageTexture? texture = null;
        try
        {
            var image = Decode(path);
            if (image is not null)
            {
                if (string.Equals(Path.GetExtension(path), ".dds", StringComparison.OrdinalIgnoreCase))
                {
                    if (image.IsCompressed())
                        image.Decompress();
                    AsteroidNodes.UnpackNormalMap(image);
                }
                else if (image.IsCompressed())
                    image.Decompress();
                image.GenerateMipmaps();
                texture = ImageTexture.CreateFromImage(image);
            }
        }
        catch (Exception ex)
        {
            WarnOnce("normal|" + path, $"normal map '{Path.GetFileName(path)}' failed to load ({ex.GetType().Name}: {ex.Message})");
        }
        _normalByPath[path] = texture;
        return texture;
    }

    private static Image? Decode(string path) => DecodeBytes(Path.GetExtension(path), File.ReadAllBytes(path));

    /// <summary>
    /// Decodes one texture file's bytes into an image whose first row is the Unity head's first row (see the type remarks): a PNG or TGA is flipped, a DDS or MBM is
    /// not. Null for an extension this head has no loader for or bytes that do not decode.
    /// </summary>
    internal static Image? DecodeBytes(string extension, byte[] bytes)
    {
        switch (extension.ToLowerInvariant())
        {
            case ".png":
                return LoadWith(bytes, (image, b) => image.LoadPngFromBuffer(b), flipToUnityOrder: true);
            case ".dds":
                return LoadWith(bytes, (image, b) => image.LoadDdsFromBuffer(b), flipToUnityOrder: false);
            case ".tga":
                return LoadWith(bytes, (image, b) => image.LoadTgaFromBuffer(b), flipToUnityOrder: true);
            case ".jpg":
            case ".jpeg":
                // Plan 629: a pack may ship a JPEG; the Unity image loader flips it to bottom-first like a PNG.
                return LoadWith(bytes, (image, b) => image.LoadJpgFromBuffer(b), flipToUnityOrder: true);
            case ".mbm":
                return DecodeMbm(bytes);
            default:
                return null;
        }
    }

    /// <summary>Runs one of Godot's instance-style buffer loaders on a fresh <see cref="Image"/>; null unless it returns OK. A decoder that gives the top scanline first is flipped to Unity order.</summary>
    private static Image? LoadWith(byte[] bytes, Func<Image, byte[], Error> load, bool flipToUnityOrder)
    {
        var image = new Image();
        var error = load(image, bytes);
        if (error != Error.Ok)
            return null;
        if (flipToUnityOrder)
            image.FlipY();
        return image;
    }

    /// <summary>
    /// MBM: length-prefixed "KSP" magic (03 'K' 'S' 'P'), then int32 width, height, format and bpp (20 bytes), then width·height·4
    /// bytes of RGBA32, rows top to bottom. Same checks as the Unity <c>TextureLoader.LoadMBM</c>.
    /// </summary>
    private static Image? DecodeMbm(byte[] bytes)
    {
        if (bytes.Length < 20 || bytes[0] != 0x03 || bytes[1] != (byte)'K' || bytes[2] != (byte)'S' || bytes[3] != (byte)'P')
            return null;
        var width = BitConverter.ToInt32(bytes, 4);
        var height = BitConverter.ToInt32(bytes, 8);
        var bpp = BitConverter.ToInt32(bytes, 16);
        if (width <= 0 || height <= 0 || bpp != 32)
            return null;
        var size = checked(width * height * 4);
        if (bytes.Length < 20 + size)
            return null;
        var pixels = new byte[size];
        Array.Copy(bytes, 20, pixels, 0, size);
        return Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
    }

    /// <summary>
    /// Boot-time self-checks (<c>-harness selftest</c>): one picture per source, with a red top scanline and a blue bottom scanline as the file stores them. In Unity memory
    /// order the PNG's bottom (blue) comes first, and the DDS and MBM, read raw by the Unity head, keep their file order (red first). Throws on the first failure.
    /// </summary>
    /// <returns>The number of checks that passed.</returns>
    public static int SelfTest()
    {
        var passed = 0;

        // PNG: a 1 x 2 picture, red above blue. The Unity image loader stores the bottom row first, so row 0 must be blue.
        var picture = Image.CreateEmpty(1, 2, false, Image.Format.Rgba8);
        picture.SetPixel(0, 0, new Color(1, 0, 0, 1));
        picture.SetPixel(0, 1, new Color(0, 0, 1, 1));
        var png = DecodeBytes(".png", picture.SavePngToBuffer()) ?? throw new InvalidOperationException("selftest failed: PNG did not decode");
        Require(png.GetPixel(0, 0).IsEqualApprox(new Color(0, 0, 1, 1)) && png.GetPixel(0, 1).IsEqualApprox(new Color(1, 0, 0, 1)), "a PNG must arrive bottom row first (blue row 0)");
        passed++;

        // MBM: 20-byte header then rows as stored; read raw by the Unity head, so row 0 is the first stored row (red).
        var mbm = new byte[20 + 2 * 4];
        mbm[0] = 3; mbm[1] = (byte)'K'; mbm[2] = (byte)'S'; mbm[3] = (byte)'P';
        BitConverter.GetBytes(1).CopyTo(mbm, 4);
        BitConverter.GetBytes(2).CopyTo(mbm, 8);
        BitConverter.GetBytes(32).CopyTo(mbm, 16);
        mbm[20] = 255; mbm[23] = 255;
        mbm[26] = 255; mbm[27] = 255;
        var mbmImage = DecodeBytes(".mbm", mbm) ?? throw new InvalidOperationException("selftest failed: MBM did not decode");
        Require(mbmImage.GetPixel(0, 0).IsEqualApprox(new Color(1, 0, 0, 1)) && mbmImage.GetPixel(0, 1).IsEqualApprox(new Color(0, 0, 1, 1)), "an MBM keeps its stored row order (red row 0)");
        passed++;

        // DDS: a 4 x 8 DXT1 picture of two blocks, the first stored block red and the second blue. Read raw by the Unity head, so the first stored block is row 0.
        var dds = new byte[128 + 16];
        dds[0] = (byte)'D'; dds[1] = (byte)'D'; dds[2] = (byte)'S'; dds[3] = (byte)' ';
        BitConverter.GetBytes(124).CopyTo(dds, 4);
        BitConverter.GetBytes(0x1007 | 0x80000).CopyTo(dds, 8);
        BitConverter.GetBytes(8).CopyTo(dds, 12);
        BitConverter.GetBytes(4).CopyTo(dds, 16);
        BitConverter.GetBytes(16).CopyTo(dds, 20);
        BitConverter.GetBytes(1).CopyTo(dds, 28);
        BitConverter.GetBytes(32).CopyTo(dds, 76);
        BitConverter.GetBytes(4).CopyTo(dds, 80);
        dds[84] = (byte)'D'; dds[85] = (byte)'X'; dds[86] = (byte)'T'; dds[87] = (byte)'1';
        BitConverter.GetBytes(0x1000).CopyTo(dds, 108);
        BitConverter.GetBytes((ushort)0xF800).CopyTo(dds, 128);
        BitConverter.GetBytes((ushort)0xF800).CopyTo(dds, 130);
        BitConverter.GetBytes((ushort)0x001F).CopyTo(dds, 136);
        BitConverter.GetBytes((ushort)0x001F).CopyTo(dds, 138);
        var ddsImage = DecodeBytes(".dds", dds) ?? throw new InvalidOperationException("selftest failed: DDS did not decode");
        ddsImage.Decompress();
        Require(ddsImage.GetPixel(0, 0).R > 0.9f && ddsImage.GetPixel(0, 0).B < 0.1f && ddsImage.GetPixel(0, 7).B > 0.9f && ddsImage.GetPixel(0, 7).R < 0.1f,
            "a DDS keeps its stored block order (red row 0)");
        passed++;
        return passed;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException("selftest failed: " + message);
    }

    private void WarnOnce(string key, string message)
    {
        if (_warned.Add(key))
            _log("[Periapsis.Godot] " + message);
    }
}
