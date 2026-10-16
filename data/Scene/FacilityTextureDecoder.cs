// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Decodes a <see cref="FacilityModelExtractor.TextureReference"/> (carrying its own raw object
/// bytes) into a <see cref="DecodedTexture"/>. This is the data-side half of plan 036e's
/// facility-texture pipeline; the Unity side consumes it on a worker thread and uploads the
/// result on the main thread.
///
/// <para>Format policy matches <see cref="BodyTextureCatalog.ReadDecoded"/>: BC4/BC7 are
/// software-decoded to RGBA32 (always base level, mipCount 1); every other format passes raw
/// block/pixel bytes through so the Unity uploader can hand DXT/crunched blocks straight to
/// <c>LoadRawTextureData</c>.</para>
/// </summary>
public static class FacilityTextureDecoder
{
    /// <summary>
    /// Decode a texture reference to GPU-ready data.
    /// </summary>
    /// <param name="texRef">A texture reference from the facility extractor. Its
    /// <see cref="FacilityModelExtractor.TextureReference.RawBytes"/> slice is parsed as a full
    /// Texture2D object (offset 0..length), and streamed payloads are resolved relative to
    /// <paramref name="dataDirectory"/>.</param>
    /// <param name="dataDirectory">KSP_x64_Data directory (stream paths resolve relative to it).</param>
    /// <param name="expandCrunched">
    /// Plan 280: transcode a <c>DXT1Crunched</c> or <c>DXT5Crunched</c> texture to plain <c>DXT1</c> or <c>DXT5</c> blocks with its whole mip chain (<see cref="CrunchDecoder"/>), for an engine
    /// with no loader for the crunched formats. Off by default: the Unity uploader hands the crunched bytes to the engine as they are.
    /// </param>
    /// <returns>Decoded data, or null when the texture cannot be read/decoded.</returns>
    public static DecodedTexture? Decode(
        FacilityModelExtractor.TextureReference texRef, string dataDirectory, bool expandCrunched = false)
    {
        Guard.ThrowIfNull(texRef);
        Guard.ThrowIfNullOrEmpty(dataDirectory);

        if (texRef.RawBytes.Length == 0)
            return null;

        SceneTexture2D sceneTex;
        try
        {
            sceneTex = SceneTexture2D.Parse(texRef.RawBytes, 0, texRef.RawBytes.Length);
        }
        catch
        {
            return null;
        }

        if (sceneTex.Width <= 0 || sceneTex.Height <= 0)
            return null;

        var raw = SceneTextureStream.ReadPixelBytes(
            dataDirectory, texRef.RawBytes, 0, texRef.RawBytes.Length, sceneTex);
        if (raw == null)
            return null;

        if (expandCrunched && UnityTextureFormat.IsCrunched(sceneTex.TextureFormat))
        {
            var crunch = CrunchDecoder.TryDecode(raw);
            if (crunch is null)
                return null;
            return new DecodedTexture(
                crunch.Blocks, crunch.Width, crunch.Height, DecodedFormat.RawBlockData,
                crunch.IsDxt5 ? UnityTextureFormat.DXT5 : UnityTextureFormat.DXT1, mipCount: crunch.Levels);
        }

        if (sceneTex.TextureFormat == UnityTextureFormat.BC4)
        {
            var rgba = BlockDecoders.DecodeBC4(raw, sceneTex.Width, sceneTex.Height);
            return new DecodedTexture(
                rgba, sceneTex.Width, sceneTex.Height, DecodedFormat.RGBA32,
                sceneTex.TextureFormat, mipCount: 1);
        }

        if (sceneTex.TextureFormat == UnityTextureFormat.BC7)
        {
            var rgba = BlockDecoders.DecodeBC7(raw, sceneTex.Width, sceneTex.Height);
            return new DecodedTexture(
                rgba, sceneTex.Width, sceneTex.Height, DecodedFormat.RGBA32,
                sceneTex.TextureFormat, mipCount: 1);
        }

        return new DecodedTexture(
            raw, sceneTex.Width, sceneTex.Height, DecodedFormat.RawBlockData,
            sceneTex.TextureFormat, mipCount: sceneTex.MipCount);
    }

    /// <summary>
    /// Read the Unity texture's <c>m_Name</c> from the reference's raw bytes, for naming the
    /// resulting Texture2D. Metadata-only parse; returns "" when unavailable (not load-bearing).
    /// </summary>
    public static string TextureName(
        FacilityModelExtractor.TextureReference texRef)
    {
        if (texRef is null || texRef.RawBytes.Length == 0)
            return "";

        try
        {
            return SceneTexture2D.Parse(texRef.RawBytes, 0, texRef.RawBytes.Length).Name;
        }
        catch
        {
            return "";
        }
    }
}