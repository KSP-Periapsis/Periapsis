// Minimal DXT1/DXT5 block decoder, public standard block-compression format already specified in doc03 SS4
// -- used here only as a diagnostic to sample average per-channel colour from a handful of blocks, to tell
// a grayscale-ish (height/mask) texture apart from a tangent-space normal map (blue-channel-biased) by eye,
// not as a full decode pipeline.
static class DxtPeek
{
    static (int r, int g, int b, int a) DecodeDxt5BlockAverage(byte[] data, int off)
    {
        // Alpha block: 2 reference values (bytes 0-1), ignore the 3-bit indices for this rough average.
        int a0 = data[off], a1 = data[off + 1];
        int aAvg = (a0 + a1) / 2;

        // Color block: two RGB565 endpoints at bytes 8-9 and 10-11 (little-endian each).
        int c0 = data[off + 8] | (data[off + 9] << 8);
        int c1 = data[off + 10] | (data[off + 11] << 8);
        static (int r, int g, int b) Unpack565(int c)
        {
            int r = (c >> 11) & 0x1F, g = (c >> 5) & 0x3F, b = c & 0x1F;
            return (r * 255 / 31, g * 255 / 63, b * 255 / 31);
        }
        var (r0, g0, b0) = Unpack565(c0);
        var (r1, g1, b1) = Unpack565(c1);
        return ((r0 + r1) / 2, (g0 + g1) / 2, (b0 + b1) / 2, aAvg);
    }

    public static void PeekTexture(string kspDataPath, string assetsFileName, string textureName, int sampleBlocks)
    {
        var assetsPath = System.IO.Path.Combine(kspDataPath, assetsFileName);
        var b = System.IO.File.ReadAllBytes(assetsPath);
        var pf = SerializedFileParser.Parse(b);
        if (pf.Error != null) { Console.WriteLine($"parse error: {pf.Error}"); return; }
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 28) continue;
            long objStart = pf.H.DataOffset + o.ByteOffset;
            var t = Tex2DParser.Parse(b, objStart, objStart + o.ByteSize);
            if (t.Error != null || t.Name != textureName) continue;

            if (!t.Streamed) { Console.WriteLine($"\"{t.Name}\": inline, not streamed -- not handled by this diagnostic"); return; }
            var streamPath = System.IO.Path.Combine(kspDataPath, t.StreamPath);
            var streamBytes = System.IO.File.ReadAllBytes(streamPath);
            Console.WriteLine($"\"{t.Name}\" {t.Width}x{t.Height} fmt={t.TextureFormat} streamOffset={t.StreamOffset} streamSize={t.StreamSize}");

            int blocksWide = (t.Width + 3) / 4;
            int blocksTall = (t.Height + 3) / 4;
            int totalBlocks = blocksWide * blocksTall;
            var rng = new Random(12345);
            for (int i = 0; i < sampleBlocks; i++)
            {
                int blockIndex = totalBlocks <= sampleBlocks ? i : rng.Next(totalBlocks);
                long blockOffset = (long)t.StreamOffset + blockIndex * 16L;
                if (blockOffset + 16 > streamBytes.Length) continue;
                var (r, g, bch, a) = DecodeDxt5BlockAverage(streamBytes, (int)blockOffset);
                Console.WriteLine($"   block {blockIndex,6}: avgRGBA = ({r,3},{g,3},{bch,3},{a,3})");
            }
            return;
        }
        Console.WriteLine($"texture \"{textureName}\" not found in {assetsFileName}");
    }
}
