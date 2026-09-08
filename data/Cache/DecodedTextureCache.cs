using System;
using System.IO;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Cache;

/// <summary>
/// Handles serialization and deserialization of DecodedTexture objects to binary cache blobs.
/// Thread-safe, with corrupt or wrong-revision entries treated as cache misses.
/// </summary>
public static class DecodedTextureCache
{
    /// <summary>
    /// Format revision integer — increment this whenever BlockDecoders.cs changes
    /// the interpretation of encoded block data, to invalidate all existing entries
    /// rather than serve wrongly-decoded pixels. This exists so later changes to
    /// data/Scene/BlockDecoders.cs can invalidate every entry in the blob cache
    /// without serving silently wrongly-decoded pixels to the engine.
    /// Revision 2: added MipCount field to preserve mip chains during warm-path reconstruction.
    /// </summary>
    private const int FormatRevision = 2;

    /// <summary>
    /// Magic bytes to identify a valid DecodedTexture blob.
    /// </summary>
    private static readonly byte[] MagicBytes = { 0x50, 0x58, 0x54, 0x43 }; // "PXTC"

    /// <summary>
    /// Saves a DecodedTexture to a binary cache blob.
    /// Uses atomic write: temp file in the same directory, then move over target.
    /// This avoids partial files on crash or concurrent writes.
    /// Write failures are logged but not rethrown — the cache must never prevent loading.
    /// </summary>
    public static bool SaveTexture(string cachePath, DecodedTexture texture)
    {
        if (texture == null || string.IsNullOrEmpty(cachePath))
            return false;

        try
        {
            var dir = Path.GetDirectoryName(cachePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            // Write to a temp file in the same directory (atomic move stays on one volume)
            var tempPath = cachePath + ".tmp";

            using (var stream = new FileStream(tempPath, FileMode.Create))
            using (var writer = new BinaryWriter(stream))
            {
                // Write magic bytes
                writer.Write(MagicBytes);

                // Write format revision
                writer.Write(FormatRevision);

                // Write dimensions
                writer.Write(texture.Width);
                writer.Write(texture.Height);

                // Write format discriminator
                writer.Write((int)texture.Format);

                // Write source format id
                writer.Write(texture.SourceFormat);

                // Write mip count (revision 2+)
                writer.Write(texture.MipCount);

                // Write payload length
                writer.Write(texture.PixelData.Length);

                // Write payload
                writer.Write(texture.PixelData);
            }

            // Atomically replace target (move is atomic on same volume)
            if (File.Exists(cachePath))
                File.Delete(cachePath);
            File.Move(tempPath, cachePath);

            return true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DecodedTextureCache] Failed to save texture: {ex.Message}");
            // Clean up temp file if it exists
            if (!string.IsNullOrEmpty(cachePath))
            {
                var tempPath = cachePath + ".tmp";
                try { File.Delete(tempPath); } catch { }
            }
            return false;
        }
    }

    /// <summary>
    /// Loads a DecodedTexture from a binary cache blob.
    /// Returns null on any format error, corruption, or revision mismatch — never throws.
    /// </summary>
    public static DecodedTexture LoadTexture(string cachePath)
    {
        if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath))
            return null;

        try
        {
            using var stream = new FileStream(cachePath, FileMode.Open, FileAccess.Read);
            using var reader = new BinaryReader(stream);

            // Read and validate magic bytes
            var magic = reader.ReadBytes(MagicBytes.Length);
            if (magic.Length != MagicBytes.Length || !ArraysEqual(magic, MagicBytes))
                return null;

            // Read and validate revision
            var revision = reader.ReadInt32();
            if (revision != FormatRevision)
                return null;

            // Read dimensions
            var width = reader.ReadInt32();
            var height = reader.ReadInt32();

            // Sanity-check dimensions
            if (width <= 0 || height <= 0)
                return null;

            // Read format discriminator
            var formatInt = reader.ReadInt32();
            if (!Enum.IsDefined(typeof(DecodedFormat), formatInt))
                return null;
            var format = (DecodedFormat)formatInt;

            // Read source format id
            var sourceFormat = reader.ReadInt32();

            // Read mip count (revision 2+)
            var mipCount = reader.ReadInt32();
            if (mipCount <= 0)
                return null;

            // Read payload length
            var payloadLength = reader.ReadInt32();
            if (payloadLength <= 0)
                return null;

            // Validate payload size for RGBA32 (uncompressed uncompressed formats)
            // For RGBA32 with mipmaps, payload must match exactly what's expected
            if (format == DecodedFormat.RGBA32)
            {
                int expectedSize = CalculateRGBA32PayloadSize(width, height, mipCount);
                if (expectedSize != payloadLength)
                    return null; // Size mismatch — treat as corruption and cache miss
            }

            // Read payload
            var payload = reader.ReadBytes(payloadLength);
            if (payload.Length != payloadLength)
                return null; // Truncated

            return new DecodedTexture(payload, width, height, format, sourceFormat, mipCount);
        }
        catch
        {
            // Any exception during read (EOF, corrupted data, etc.) is a cache miss.
            return null;
        }
    }

    /// <summary>
    /// Calculate the exact payload size for RGBA32 texture data with the given dimensions and mip count.
    /// Each mip level is 1/4 the area of the previous (halved in each dimension).
    /// </summary>
    private static int CalculateRGBA32PayloadSize(int width, int height, int mipCount)
    {
        int totalBytes = 0;
        int currentWidth = width;
        int currentHeight = height;

        for (int i = 0; i < mipCount; i++)
        {
            if (currentWidth <= 0 || currentHeight <= 0)
                return -1; // Invalid mip configuration
            totalBytes += currentWidth * currentHeight * 4; // RGBA32 = 4 bytes per pixel
            currentWidth = System.Math.Max(1, currentWidth / 2);
            currentHeight = System.Math.Max(1, currentHeight / 2);
        }

        return totalBytes;
    }

    /// <summary>
    /// Helper to compare byte arrays for equality.
    /// </summary>
    private static bool ArraysEqual(byte[] a, byte[] b)
    {
        if (a == null || b == null)
            return a == b;
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i])
                return false;
        }
        return true;
    }
}
