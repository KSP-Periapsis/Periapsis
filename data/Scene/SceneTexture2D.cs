// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Texture2D field layout for Unity 2019.4.18f1, SerializedFile version 21 (docs/14 §7.3).
/// Corpus-validated at 2216/2216 zero anomalies. Parses metadata fields and StreamingInfo;
/// does not decode block-compressed pixels (that's the caller's job).
/// </summary>
public sealed class SceneTexture2D
{
    public string Name { get; init; } = "";
    public int Width { get; init; }
    public int Height { get; init; }
    public uint CompleteImageSize { get; init; }
    public int TextureFormat { get; init; }
    public int MipCount { get; init; }
    public bool IsReadable { get; init; }

    // GLTextureSettings
    public int FilterMode { get; init; }
    public int Aniso { get; init; }
    public float MipBias { get; init; }
    public int WrapU { get; init; }
    public int WrapV { get; init; }
    public int WrapW { get; init; }

    public int LightmapFormat { get; init; }
    public int ColorSpace { get; init; }

    // Pixel data location
    public int ImageDataSize { get; init; }
    public bool HasInlineData { get; init; }

    // StreamingInfo (docs/14 §7.3)
    public bool IsStreamed { get; init; }
    public uint StreamOffset { get; init; }
    public uint StreamSize { get; init; }
    public string StreamPath { get; init; } = "";

    /// <summary>
    /// Parse a Texture2D object from a SerializedFile.
    /// </summary>
    /// <param name="data">Full file bytes.</param>
    /// <param name="objStart">Absolute byte offset of the object in the file.</param>
    /// <param name="objEnd">Absolute byte offset of the object's end (objStart + byteSize).</param>
    public static SceneTexture2D Parse(byte[] data, long objStart, long objEnd)
    {
        var r = new LittleEndianReader(data, (int)objStart);
        int limit = (int)objEnd;

        // m_Name (aligned string)
        var name = r.ReadAlignedString(limit);

        // Version >= 2017.3 base fields: m_ForcedFallbackFormat (int32), m_DownscaleFallback (uint8), align
        r.ReadInt32();  // m_ForcedFallbackFormat
        r.ReadByte();   // m_DownscaleFallback
        r.Align4();

        // Core fixed fields
        int width = r.ReadInt32();
        int height = r.ReadInt32();
        uint completeImageSize = r.ReadUInt32();
        int textureFormat = r.ReadInt32();
        int mipCount = r.ReadInt32();
        bool isReadable = r.ReadByte() != 0;
        r.ReadByte();   // m_IgnoreMasterTextureLimit
        r.ReadByte();   // m_StreamingMipmaps
        r.Align4();
        r.ReadInt32();  // m_StreamingMipmapsPriority
        r.ReadInt32();  // m_ImageCount
        r.ReadInt32();  // m_TextureDimension

        // GLTextureSettings (6 × int32 + float + 3 × int32 = 24 bytes)
        int filterMode = r.ReadInt32();
        int aniso = r.ReadInt32();
        float mipBias = r.ReadFloat();
        int wrapU = r.ReadInt32();
        int wrapV = r.ReadInt32();
        int wrapW = r.ReadInt32();

        // LightmapFormat + ColorSpace
        int lightmapFormat = r.ReadInt32();
        int colorSpace = r.ReadInt32();

        // Image data size
        int imageDataSize = r.ReadInt32();

        // Inline pixel data (when non-zero): raw bytes, then StreamingInfo follows.
        // Correction from docs/14 §7.3: inline data comes BEFORE StreamingInfo, not after.
        if (imageDataSize > 0)
        {
            r.Position += imageDataSize;
        }

        // StreamingInfo trailer (docs/14 §7.3)
        // version < 2020: offset is uint32, not int64
        uint streamOffset = r.ReadUInt32();
        uint streamSize = r.ReadUInt32();
        string streamPath = r.ReadAlignedString(limit);

        return new SceneTexture2D
        {
            Name = name,
            Width = width,
            Height = height,
            CompleteImageSize = completeImageSize,
            TextureFormat = textureFormat,
            MipCount = mipCount,
            IsReadable = isReadable,
            FilterMode = filterMode,
            Aniso = aniso,
            MipBias = mipBias,
            WrapU = wrapU,
            WrapV = wrapV,
            WrapW = wrapW,
            LightmapFormat = lightmapFormat,
            ColorSpace = colorSpace,
            ImageDataSize = imageDataSize,
            HasInlineData = imageDataSize > 0,
            IsStreamed = streamPath.Length > 0,
            StreamOffset = streamOffset,
            StreamSize = streamSize,
            StreamPath = streamPath,
        };
    }
}

/// <summary>
/// Unity TextureFormat enum values used in this corpus (docs/14 §7.3, from Unity's GraphicsEnums.cs).
/// </summary>
public static class UnityTextureFormat
{
    public const int Alpha8 = 1;
    public const int ARGB4444 = 2;
    public const int RGB24 = 3;
    public const int RGBA32 = 4;
    public const int ARGB32 = 5;
    public const int RGB565 = 7;
    public const int R16 = 9;
    public const int DXT1 = 10;
    public const int DXT5 = 12;
    public const int RGBA4444 = 13;
    public const int BGRA32 = 14;
    public const int BC7 = 25;
    public const int BC4 = 26;
    public const int BC5 = 27;
    public const int DXT1Crunched = 28;
    public const int DXT5Crunched = 29;

    /// <summary>Bytes per 4×4 block for block-compressed formats.</summary>
    public static int? BytesPerBlock4x4(int format) => format switch
    {
        DXT1 => 8,
        DXT5 => 16,
        BC7 => 16,
        BC4 => 8,
        BC5 => 16,
        _ => null,
    };

    /// <summary>Bytes per pixel for uncompressed formats.</summary>
    public static int? BytesPerPixel(int format) => format switch
    {
        Alpha8 => 1,
        ARGB4444 => 2,
        RGB24 => 3,
        RGBA32 => 4,
        ARGB32 => 4,
        RGB565 => 2,
        R16 => 2,
        RGBA4444 => 2,
        BGRA32 => 4,
        _ => null,
    };

    /// <summary>Whether this is a crunched format (size not predictable from dimensions).</summary>
    public static bool IsCrunched(int format) => format is DXT1Crunched or DXT5Crunched;

    /// <summary>
    /// Compute the full mip-chain byte size for a given format/dimensions/mipCount.
    /// Returns null for crunched or unknown formats.
    /// </summary>
    public static long? ComputeMipChainBytes(int format, int width, int height, int mipCount)
    {
        if (IsCrunched(format)) return null;

        long total = 0;
        for (int i = 0; i < mipCount; i++)
        {
            int w = Math.Max(1, width >> i);
            int h = Math.Max(1, height >> i);

            if (BytesPerPixel(format) is int bpp)
            {
                total += (long)w * h * bpp;
            }
            else if (BytesPerBlock4x4(format) is int bpb)
            {
                total += (long)((w + 3) / 4) * ((h + 3) / 4) * bpb;
            }
            else
            {
                return null;
            }
        }
        return total;
    }

    public static string FormatName(int format) => format switch
    {
        Alpha8 => "Alpha8",
        ARGB4444 => "ARGB4444",
        RGB24 => "RGB24",
        RGBA32 => "RGBA32",
        ARGB32 => "ARGB32",
        RGB565 => "RGB565",
        R16 => "R16",
        DXT1 => "DXT1",
        DXT5 => "DXT5",
        RGBA4444 => "RGBA4444",
        BGRA32 => "BGRA32",
        BC7 => "BC7",
        BC4 => "BC4",
        BC5 => "BC5",
        DXT1Crunched => "DXT1Crunched",
        DXT5Crunched => "DXT5Crunched",
        _ => $"Unknown({format})",
    };
}
