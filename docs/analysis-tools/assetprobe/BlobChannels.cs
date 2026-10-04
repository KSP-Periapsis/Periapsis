// Instrument for doc 14 SS7.13. Decides between the two readings of an interleaved N-bytes-per-texel blob:
// a colour image, or a per-texel INDEX map into a small closed set of classes. The discriminator is not the
// hex dump (both look like bytes) but the value distribution: an index map uses a handful of distinct values
// per channel and a handful of distinct tuples across the whole surface, a colour image uses hundreds of
// values per channel and millions of distinct tuples. Reports both, over the entire array, with denominators.
static class BlobChannels
{
    public static void Run(string[] files, string fileFilter, long pathId, int dataStart, int stride)
    {
        foreach (var f in files)
        {
            if (!Path.GetFileName(f).Equals(fileFilter, StringComparison.OrdinalIgnoreCase)) continue;
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) { Console.WriteLine($"parse error: {pf.Error}"); return; }
            var obj = pf.Objects.FirstOrDefault(o => o.PathId == pathId);
            if (obj == null) { Console.WriteLine("pathId not found"); return; }
            long objStart = pf.H.DataOffset + obj.ByteOffset;
            long objEnd = objStart + obj.ByteSize;
            var mb = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
            if (mb.Error != null) { Console.WriteLine($"base parse error: {mb.Error}"); return; }
            long customStart = mb.ParseEnd;
            int customLen = (int)(objEnd - customStart);
            int arrStart = (int)customStart + dataStart;
            int arrLen = BitConverter.ToInt32(b, arrStart - 4);
            Console.WriteLine($"pathId={pathId} m_Name=\"{mb.Name}\" customLen={customLen}");
            Console.WriteLine($"  array length prefix at +{dataStart - 4} = {arrLen}; stride={stride}; texels={arrLen / stride}");
            Console.WriteLine($"  bytes after array: {customLen - dataStart - arrLen}");

            var hist = new long[stride][];
            for (int c = 0; c < stride; c++) hist[c] = new long[256];
            var seenTriple = stride == 3 ? new bool[1 << 24] : null;
            long distinctTriples = 0;
            int texels = arrLen / stride;
            for (int t = 0; t < texels; t++)
            {
                int p = arrStart + t * stride;
                for (int c = 0; c < stride; c++) hist[c][b[p + c]]++;
                if (seenTriple != null)
                {
                    int key = b[p] << 16 | b[p + 1] << 8 | b[p + 2];
                    if (!seenTriple[key]) { seenTriple[key] = true; distinctTriples++; }
                }
            }
            for (int c = 0; c < stride; c++)
            {
                int distinct = hist[c].Count(x => x > 0);
                Console.WriteLine($"\n  channel {c}: {distinct} distinct values of 256 possible");
                foreach (var (v, n) in hist[c].Select((n, v) => (v, n)).Where(x => x.n > 0).OrderByDescending(x => x.n).Take(20))
                    Console.WriteLine($"      {v,3} (0x{v:X2}) x{n,-12} {100.0 * n / texels:F3}%");
                if (distinct > 20) Console.WriteLine($"      ... {distinct - 20} more");
                Console.WriteLine($"      min={Array.FindIndex(hist[c], x => x > 0)} max={Array.FindLastIndex(hist[c], x => x > 0)}");
            }
            if (seenTriple != null)
                Console.WriteLine($"\n  distinct (c0,c1,c2) tuples across all {texels} texels: {distinctTriples}");
        }
    }
}
