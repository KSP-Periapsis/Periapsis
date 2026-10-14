// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Reads raw pixel bytes for a Texture2D from its inline data or an external .resS/.resource stream
/// (docs/14 §7.3–§7.4). Engine-agnostic — returns raw bytes, not Unity textures.
/// </summary>
public static class SceneTextureStream
{
    /// <summary>
    /// Read raw pixel/block bytes for a parsed Texture2D.
    /// For streamed textures, reads from the .resS/.resource file relative to the .assets directory.
    /// For inline textures, extracts bytes from within the .assets file itself.
    /// </summary>
    /// <param name="assetsDirectory">Directory containing the .assets file (stream paths resolve relative to this).</param>
    /// <param name="assetsData">Full bytes of the .assets file (needed for inline pixel data).</param>
    /// <param name="absoluteObjStart">Absolute byte offset of the Texture2D object in the .assets file.</param>
    /// <param name="absoluteObjEnd">Absolute byte offset of the object's end.</param>
    /// <param name="tex">Parsed Texture2D metadata.</param>
    /// <returns>Raw pixel/block bytes, or null if the data cannot be read.</returns>
    public static byte[]? ReadPixelBytes(
        string assetsDirectory,
        byte[] assetsData,
        long absoluteObjStart,
        long absoluteObjEnd,
        SceneTexture2D tex)
    {
        Guard.ThrowIfNullOrEmpty(assetsDirectory);
        Guard.ThrowIfNull(assetsData);
        Guard.ThrowIfNull(tex);

        if (tex.IsStreamed)
            return ReadStreamedBytes(assetsDirectory, tex);

        if (tex.HasInlineData && tex.ImageDataSize > 0)
            return ReadInlineBytes(assetsData, absoluteObjStart, absoluteObjEnd, tex);

        return null;
    }

    private static byte[]? ReadStreamedBytes(string assetsDirectory, SceneTexture2D tex)
    {
        if (string.IsNullOrEmpty(tex.StreamPath))
            return null;

        var streamFile = Path.Combine(assetsDirectory, tex.StreamPath);
        if (!File.Exists(streamFile))
            return null;

        long fileLength = new FileInfo(streamFile).Length;
        if (tex.StreamOffset + (long)tex.StreamSize > fileLength)
            return null;

        var bytes = new byte[tex.StreamSize];
        using var fs = File.OpenRead(streamFile);
        fs.Position = tex.StreamOffset;
        int read = 0;
        while (read < bytes.Length)
        {
            int n = fs.Read(bytes, read, bytes.Length - read);
            if (n == 0) break;
            read += n;
        }
        return read == bytes.Length ? bytes : null;
    }

    private static byte[]? ReadInlineBytes(
        byte[] assetsData, long objStart, long objEnd, SceneTexture2D tex)
    {
        int inlineStart = FindInlineDataOffset(assetsData, objStart, objEnd);
        if (inlineStart < 0 || inlineStart + tex.ImageDataSize > assetsData.Length)
            return null;
        var bytes = new byte[tex.ImageDataSize];
        Array.Copy(assetsData, inlineStart, bytes, 0, tex.ImageDataSize);
        return bytes;
    }

    /// <summary>
    /// Walk the Texture2D field layout to find the byte offset where inline pixel data begins
    /// (immediately after the image_data_size field value).
    /// </summary>
    private static int FindInlineDataOffset(byte[] data, long objStart, long objEnd)
    {
        var r = new LittleEndianReader(data, (int)objStart);
        int limit = (int)objEnd;

        // m_Name (aligned string)
        r.ReadAlignedString(limit);

        // m_ForcedFallbackFormat (int32) + m_DownscaleFallback (uint8) + align
        r.Position += 5;
        r.Align4();

        // width, height, completeImageSize, textureFormat, mipCount (5 × int32 = 20)
        r.Position += 20;
        // isReadable, ignoreMasterTextureLimit, streamingMipmaps (3 × uint8)
        r.Position += 3;
        r.Align4();
        // streamingMipmapsPriority, imageCount, textureDimension (3 × int32 = 12)
        r.Position += 12;

        // GLTextureSettings: filterMode, aniso (2 × int32), mipBias (float), wrapU, wrapV, wrapW (3 × int32) = 24
        r.Position += 24;
        // lightmapFormat, colorSpace (2 × int32 = 8)
        r.Position += 8;

        // Now positioned at image_data_size field. Inline pixel data starts right after it (+4).
        return r.Position + 4;
    }
}
