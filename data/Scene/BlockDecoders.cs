namespace Periapsis.Data.Scene;

/// <summary>
/// Software decoders for block-compressed texture formats not natively supported by Unity at runtime.
/// All decoders produce RGBA32 output (4 bytes per pixel).
/// </summary>
public static class BlockDecoders
{
    /// <summary>
    /// Decode BC4 (single-channel, 8 bytes per 4×4 block) to RGBA32.
    /// The red channel value is replicated to R, G, B with A=255.
    /// Handles both the 8-value interpolation (red0 > red1) and 6-value mode.
    /// </summary>
    /// <param name="src">Raw BC4 block data.</param>
    /// <param name="width">Texture width in pixels.</param>
    /// <param name="height">Texture height in pixels.</param>
    /// <returns>RGBA32 pixel data (width × height × 4 bytes).</returns>
    public static byte[] DecodeBC4(byte[] src, int width, int height)
    {
        Guard.ThrowIfNull(src);
        if (width <= 0 || height <= 0)
            throw new ArgumentException("width and height must be positive");

        int blocksX = (width + 3) / 4;
        int blocksY = (height + 3) / 4;
        int expectedBytes = blocksX * blocksY * 8;
        if (src.Length < expectedBytes)
            throw new ArgumentException(
                $"BC4 data too short: expected {expectedBytes} bytes for {blocksX}×{blocksY} blocks, got {src.Length}");

        var dst = new byte[width * height * 4];

        for (int by = 0; by < blocksY; by++)
        {
            for (int bx = 0; bx < blocksX; bx++)
            {
                int blockOffset = (by * blocksX + bx) * 8;
                DecodeBC4Block(src, blockOffset, dst, bx * 4, by * 4, width, height);
            }
        }

        return dst;
    }

    private static void DecodeBC4Block(
        byte[] src, int srcOffset,
        byte[] dst, int pixelX, int pixelY,
        int width, int height)
    {
        byte red0 = src[srcOffset];
        byte red1 = src[srcOffset + 1];

        // Build the 8-value lookup table
        Span<byte> values = stackalloc byte[8];
        values[0] = red0;
        values[1] = red1;

        if (red0 > red1)
        {
            // 8-value interpolation
            values[2] = (byte)((6 * red0 + 1 * red1 + 3) / 7);
            values[3] = (byte)((5 * red0 + 2 * red1 + 3) / 7);
            values[4] = (byte)((4 * red0 + 3 * red1 + 3) / 7);
            values[5] = (byte)((3 * red0 + 4 * red1 + 3) / 7);
            values[6] = (byte)((2 * red0 + 5 * red1 + 3) / 7);
            values[7] = (byte)((1 * red0 + 6 * red1 + 3) / 7);
        }
        else
        {
            // 6-value interpolation
            values[2] = (byte)((4 * red0 + 1 * red1 + 2) / 5);
            values[3] = (byte)((3 * red0 + 2 * red1 + 2) / 5);
            values[4] = (byte)((2 * red0 + 3 * red1 + 2) / 5);
            values[5] = (byte)((1 * red0 + 4 * red1 + 2) / 5);
            values[6] = 0;
            values[7] = 255;
        }

        // Read 48 bits of indices (3 bits per pixel, 16 pixels)
        // Packed as 6 bytes, LSB first
        ulong indexBits = 0;
        for (int i = 0; i < 6; i++)
            indexBits |= (ulong)src[srcOffset + 2 + i] << (i * 8);

        // Decode each pixel in the 4×4 block
        for (int py = 0; py < 4; py++)
        {
            for (int px = 0; px < 4; px++)
            {
                int pixelIndex = py * 4 + px;
                int code = (int)(indexBits >> (pixelIndex * 3)) & 0x7;
                byte red = values[code];

                int dstX = pixelX + px;
                int dstY = pixelY + py;
                if (dstX < width && dstY < height)
                {
                    int dstOffset = (dstY * width + dstX) * 4;
                    dst[dstOffset] = red;
                    dst[dstOffset + 1] = red;
                    dst[dstOffset + 2] = red;
                    dst[dstOffset + 3] = 255;
                }
            }
        }
    }
}
