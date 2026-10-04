// AudioClip (classId 83) field layout for Unity 2019.4.18f1, SerializedFile version 21 (doc 14 SS3),
// plus the FMOD FSB5 bank container its m_Resource pointer lands in (doc 08 SS2.2).
//
// Provenance, same category as Texture2D.cs: the AudioClip field ORDER began as the public,
// independently-reverse-engineered description of Unity's OWN engine class (AssetStudio, MIT), and the
// FSB5 bank/sample-header bitfield began as the public description of FMOD's OWN container format
// (python-fsb5, and FMOD's published codec enum). Neither is the original game's code. Every numeric
// claim the specification makes is validated here against this corpus's actual bytes.
//
// HARD CONSTRAINT: this tool prints STATISTICS ONLY. It never writes audio bytes to disk and never
// prints a sample value. Clip names are identifiers and are printed; payload is not.
using System.Text;

class AudioClipInfo
{
    public string Name = "";
    public int LoadType, Channels, Frequency, BitsPerSample;
    public float Length;
    public bool IsTrackerFormat;
    public int SubsoundIndex;
    public bool PreloadAudioData, LoadInBackground, Legacy3D;
    public string Source = "";
    public ulong Offset, Size;
    public int CompressionFormat;
    public long ParseEnd = -1;
    public string? Error;
    public int FlagRunStart = -1;   // offset of m_IsTrackerFormat, for the 20 SS8 zero-region census
    public int ResStart = -1;       // offset of m_Resource.m_Source's length prefix
}

static class AudioClipParser
{
    static void Align(LE r) { int rem = r.P % 4; if (rem != 0) r.P += 4 - rem; }

    static string? ReadAlignedString(LE r, int limit)
    {
        if (!r.Can(4)) return null;
        int len = r.I32();
        if (len < 0 || len > 4096 || r.P + len > limit) return null;
        var s = Encoding.ASCII.GetString(r.B, r.P, len);
        r.P += len;
        Align(r);
        return s;
    }

    public static AudioClipInfo Parse(byte[] b, long objStart, long objEnd)
    {
        var a = new AudioClipInfo();
        try
        {
            var r = new LE(b, (int)objStart);
            var name = ReadAlignedString(r, (int)objEnd);
            if (name == null) { a.Error = "name"; return a; }
            a.Name = name;

            if (!r.Can(20)) { a.Error = "core-fixed"; return a; }
            a.LoadType = r.I32();
            a.Channels = r.I32();
            a.Frequency = r.I32();
            a.BitsPerSample = r.I32();
            a.Length = BitConverter.ToSingle(b, r.P); r.P += 4;

            if (!r.Can(1)) { a.Error = "isTrackerFormat"; return a; }
            a.FlagRunStart = r.P;
            a.IsTrackerFormat = r.U8() != 0;
            Align(r);
            if (!r.Can(4)) { a.Error = "subsoundIndex"; return a; }
            a.SubsoundIndex = r.I32();
            if (!r.Can(3)) { a.Error = "flags"; return a; }
            a.PreloadAudioData = r.U8() != 0;
            a.LoadInBackground = r.U8() != 0;
            a.Legacy3D = r.U8() != 0;
            Align(r);

            // StreamedResource m_Resource: aligned string m_Source, uint64 m_Offset, uint64 m_Size.
            // NOTE the 64-bit widths -- Texture2D's StreamingInfo (14 SS7.3) is 32-bit at this Unity
            // version; AudioClip's is not, and assuming otherwise shifts every field after it.
            a.ResStart = r.P;
            var src = ReadAlignedString(r, (int)objEnd);
            if (src == null) { a.Error = "resource-source"; return a; }
            a.Source = src;
            if (!r.Can(16)) { a.Error = "resource-offset-size"; return a; }
            a.Offset = BitConverter.ToUInt64(b, r.P); r.P += 8;
            a.Size = BitConverter.ToUInt64(b, r.P); r.P += 8;
            if (!r.Can(4)) { a.Error = "compressionFormat"; return a; }
            a.CompressionFormat = r.I32();
            a.ParseEnd = r.P;
        }
        catch (Exception ex) { a.Error = ex.GetType().Name; }
        return a;
    }
}

class Fsb5Sample
{
    public int FrequencyIndex, Channels;
    public long DataOffset;      // relative to the bank's data section start
    public long NumSamples;
    public int Frequency;        // from the index table, or overridden by an extra chunk
    public bool FrequencyFromChunk, ChannelsFromChunk;
    public List<int> ExtraChunkTypes = new();
    public string Name = "";
}

class Fsb5Bank
{
    public int Version, NumSamples, SampleHeadersSize, NameTableSize, DataSize, Mode;
    public long HeaderSize;      // bytes before the data section
    public List<Fsb5Sample> Samples = new();
    public long HeadersConsumed;   // bytes actually walked in the sample-header block
    public string? Error;
}

static class Fsb5
{
    // FMOD's published FSB5 codec ("mode") enum. Public third-party container knowledge, not the
    // original game's code -- the same provenance category as Unity's class-ID table in Program.cs.
    public static readonly Dictionary<int, string> Modes = new()
    {
        {0,"NONE"},{1,"PCM8"},{2,"PCM16"},{3,"PCM24"},{4,"PCM32"},{5,"PCMFLOAT"},{6,"GCADPCM"},
        {7,"IMAADPCM"},{8,"VAG"},{9,"HEVAG"},{10,"XMA"},{11,"MPEG"},{12,"CELT"},{13,"AT9"},
        {14,"XWMA"},{15,"VORBIS"},
    };

    public static readonly int[] FreqTable =
        { 0, 8000, 11000, 11025, 16000, 22050, 24000, 32000, 44100, 48000, 96000 };

    public static readonly Dictionary<int, string> ChunkTypes = new()
    {
        {1,"CHANNELS"},{2,"FREQUENCY"},{3,"LOOP"},{4,"XMASEEK"},{5,"DSPCOEFF"},{6,"XMASEED"},
        {7,"ATRAC9CONFIG"},{9,"XWMADATA"},{10,"VORBISDATA"},{11,"VORBISDATA_ALT"},
    };

    public static bool IsMagic(byte[] b, long at) =>
        at >= 0 && at + 4 <= b.LongLength &&
        b[at] == 'F' && b[at + 1] == 'S' && b[at + 2] == 'B' && b[at + 3] == '5';

    public static Fsb5Bank Read(byte[] b, long at, long limit)
    {
        var k = new Fsb5Bank();
        try
        {
            if (!IsMagic(b, at)) { k.Error = "magic"; return k; }
            int p = (int)at + 4;
            k.Version = BitConverter.ToInt32(b, p); p += 4;
            k.NumSamples = BitConverter.ToInt32(b, p); p += 4;
            k.SampleHeadersSize = BitConverter.ToInt32(b, p); p += 4;
            k.NameTableSize = BitConverter.ToInt32(b, p); p += 4;
            k.DataSize = BitConverter.ToInt32(b, p); p += 4;
            k.Mode = BitConverter.ToInt32(b, p); p += 4;
            p += 8;              // zero field
            p += 16;             // hash
            p += 8;              // "dummy"
            if (k.Version == 0) p += 4;
            k.HeaderSize = (p - at) + k.SampleHeadersSize + k.NameTableSize;

            if (k.NumSamples < 0 || k.NumSamples > 100000) { k.Error = "numSamples"; return k; }
            long headersStart = p;
            long nameTableStart = headersStart + k.SampleHeadersSize;
            for (int i = 0; i < k.NumSamples; i++)
            {
                if (p + 8 > limit) { k.Error = "sample-header-truncated"; return k; }
                ulong raw = BitConverter.ToUInt64(b, p); p += 8;
                var s = new Fsb5Sample();
                bool hasNext = (raw & 1) != 0;
                s.FrequencyIndex = (int)((raw >> 1) & 0xF);
                s.Channels = (int)((raw >> 5) & 0x3) + 1;
                s.DataOffset = (long)((raw >> 7) & 0x07FFFFFF) * 32;
                s.NumSamples = (long)((raw >> 34) & 0x3FFFFFFF);
                s.Frequency = s.FrequencyIndex < FreqTable.Length ? FreqTable[s.FrequencyIndex] : -1;
                while (hasNext)
                {
                    if (p + 4 > limit) { k.Error = "extra-chunk-truncated"; return k; }
                    uint c = BitConverter.ToUInt32(b, p); p += 4;
                    hasNext = (c & 1) != 0;
                    int size = (int)((c >> 1) & 0xFFFFFF);
                    int type = (int)((c >> 25) & 0x7F);
                    s.ExtraChunkTypes.Add(type);
                    if (type == 2 && size >= 4) { s.Frequency = BitConverter.ToInt32(b, p); s.FrequencyFromChunk = true; }
                    if (type == 1 && size >= 1) { s.Channels = b[p]; s.ChannelsFromChunk = true; }
                    p += size;
                    if (p > limit) { k.Error = "extra-chunk-overrun"; return k; }
                }
                k.Samples.Add(s);
            }
            k.HeadersConsumed = p - headersStart;
            if (k.HeadersConsumed > k.SampleHeadersSize) k.Error = "sample-headers-overrun";

            // Name table: numSamples uint32 offsets (relative to the table start) to NUL-terminated names.
            if (k.NameTableSize > 0 && k.Error == null)
            {
                for (int i = 0; i < k.NumSamples; i++)
                {
                    long op = nameTableStart + 4L * i;
                    if (op + 4 > limit) break;
                    uint off = BitConverter.ToUInt32(b, (int)op);
                    long np = nameTableStart + off;
                    if (np < 0 || np >= limit) break;
                    int e = (int)np; while (e < limit && b[e] != 0) e++;
                    k.Samples[i].Name = Encoding.ASCII.GetString(b, (int)np, e - (int)np);
                }
            }
        }
        catch (Exception ex) { k.Error = ex.GetType().Name + ": " + ex.Message; }
        return k;
    }
}

static class AudioClipMode
{
    class Rec
    {
        public string File = "";
        public long PathId;
        public AudioClipInfo A = new();
        public long Slop;
        public byte[] FlagRun = Array.Empty<byte>();
    }

    static List<Rec> Collect(string[] files, out int objTotal, out Dictionary<string,int> errs)
    {
        var recs = new List<Rec>();
        errs = new Dictionary<string, int>();
        objTotal = 0;
        foreach (var f in files)
        {
            byte[] b;
            try { b = File.ReadAllBytes(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != 83) continue;
                objTotal++;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var a = AudioClipParser.Parse(b, objStart, objEnd);
                if (a.Error != null)
                {
                    errs[a.Error] = errs.GetValueOrDefault(a.Error) + 1;
                    continue;
                }
                var run = new byte[Math.Max(0, a.ResStart - a.FlagRunStart)];
                if (run.Length > 0) Array.Copy(b, a.FlagRunStart, run, 0, run.Length);
                recs.Add(new Rec { File = Path.GetFileName(f), PathId = o.PathId, A = a, Slop = objEnd - a.ParseEnd, FlagRun = run });
            }
        }
        return recs;
    }

    static void Hist(string label, IEnumerable<long> vals, int total)
    {
        var h = new SortedDictionary<long, int>();
        foreach (var v in vals) h[v] = h.GetValueOrDefault(v) + 1;
        Console.WriteLine($"  {label} ({h.Count} distinct bucket(s)):");
        foreach (var kv in h) Console.WriteLine($"    {kv.Key,8} : {kv.Value} of {total}");
    }

    // Mode `audioclip`: layer 1 -- object layout, exact byte consumption, field distributions.
    public static void Run(string[] files)
    {
        var recs = Collect(files, out int objTotal, out var errs);
        Console.WriteLine($"AudioClip (classId 83) objects found: {objTotal}");
        Console.WriteLine($"  parsed without a structural decode error : {recs.Count} of {objTotal}");
        foreach (var kv in errs) Console.WriteLine($"    error {kv.Key} : {kv.Value}");
        Hist("objEnd - parseEnd slop", recs.Select(r => r.Slop), recs.Count);

        void Tally<T>(string label, Func<Rec, T> sel) where T : notnull
        {
            var d = new Dictionary<T, int>();
            foreach (var r in recs) d[sel(r)] = d.GetValueOrDefault(sel(r)) + 1;
            Console.WriteLine($"  {label}: " + string.Join("  ", d.OrderByDescending(x => x.Value).Select(x => $"{x.Key}={x.Value}")));
        }
        Tally("m_LoadType", r => r.A.LoadType);
        Tally("m_Channels", r => r.A.Channels);
        Tally("m_Frequency", r => r.A.Frequency);
        Tally("m_BitsPerSample", r => r.A.BitsPerSample);
        Tally("m_IsTrackerFormat", r => r.A.IsTrackerFormat);
        Tally("m_SubsoundIndex", r => r.A.SubsoundIndex);
        Tally("m_PreloadAudioData", r => r.A.PreloadAudioData);
        Tally("m_LoadInBackground", r => r.A.LoadInBackground);
        Tally("m_Legacy3D", r => r.A.Legacy3D);
        Tally("m_CompressionFormat", r => r.A.CompressionFormat);
        Tally("m_Resource.m_Source", r => r.A.Source);
        Tally("containing file", r => r.File);
        Console.WriteLine($"  m_Length range: {recs.Min(r => r.A.Length):F4} .. {recs.Max(r => r.A.Length):F4} s; total {recs.Sum(r => (double)r.A.Length):F1} s");
        Console.WriteLine($"  m_Resource.m_Size range: {recs.Min(r => (long)r.A.Size)} .. {recs.Max(r => (long)r.A.Size)} bytes; total {recs.Sum(r => (long)r.A.Size)}");
        Console.WriteLine($"  clips with an empty m_Source (no external stream): {recs.Count(r => r.A.Source.Length == 0)}");
        Console.WriteLine($"  clips with m_Offset == 0: {recs.Count(r => r.A.Offset == 0)}");

        // The 20 SS8 hazard: a run of fields that is invariant (mostly zero) corpus-wide can be mis-sized
        // or permuted with no symptom, because exact byte consumption still succeeds. Measure it rather
        // than assume it away. The run measured is m_IsTrackerFormat .. the align before m_Resource.
        int runLen = recs.Select(r => r.FlagRun.Length).Distinct().Count() == 1 ? recs[0].FlagRun.Length : -1;
        Console.WriteLine($"  20 SS8 zero-region census, m_IsTrackerFormat..pre-m_Resource run length: {runLen} (uniform across {recs.Count})");
        if (runLen > 0)
            for (int i = 0; i < runLen; i++)
            {
                int nz = recs.Count(r => r.FlagRun[i] != 0);
                Console.WriteLine($"    byte +{i,2} non-zero on {nz} of {recs.Count}");
            }
    }

    // Mode `audiores`: layers 1+2 -- resolve every pointer into its blob, parse the bank, run all five oracles.
    public static void Run2(string[] files, bool listClips)
    {
        var recs = Collect(files, out int objTotal, out _);
        var blobCache = new Dictionary<string, byte[]?>();
        byte[]? Blob(string dir, string rel)
        {
            var full = Path.GetFullPath(Path.Combine(dir, rel));
            if (!blobCache.TryGetValue(full, out var v))
            {
                v = File.Exists(full) ? File.ReadAllBytes(full) : null;
                blobCache[full] = v;
            }
            return v;
        }
        // Rebuild dir per record (Collect drops it), by matching the file name back to the input list.
        var dirOf = files.ToDictionary(f => Path.GetFileName(f), f => Path.GetDirectoryName(f)!);

        int streamed = 0, resolved = 0, inBounds = 0, onMagic = 0, bankOk = 0, tiles = 0;
        int freqAgree = 0, chanAgree = 0, lenAgree = 0, oneSample = 0, compAgree = 0;
        var modeTally = new Dictionary<int, int>();
        var declaredCompTally = new Dictionary<int, int>();
        var freqIdxTally = new Dictionary<int, int>();
        var chunkTally = new Dictionary<int, int>();
        var bankErr = new Dictionary<string, int>();
        var disagree = new List<string>();
        var claims = new Dictionary<string, List<(long lo, long hi, string who)>>();
        var lenDeltas = new List<double>();
        int pcm=0, pcmExact=0, nameTableZero=0, verOne=0, headerSizeTally=0;
        var pcmSlop = new List<long>();
        var shSize = new Dictionary<int,int>(); var hdrSize = new Dictionary<long,int>();
        var shResidue = new Dictionary<long,int>(); var pcmRule = 0;
        int hdrAligned = 0, dataAligned = 0, shPadOk = 0;
        var pcmExcept = new List<string>();

        foreach (var r in recs)
        {
            if (r.A.Source.Length == 0) continue;
            streamed++;
            var b = Blob(dirOf[r.File], r.A.Source);
            if (b == null) { continue; }
            resolved++;
            long off = (long)r.A.Offset, size = (long)r.A.Size;
            if (off >= 0 && size >= 0 && off + size <= b.LongLength) inBounds++;
            else { disagree.Add($"OUT-OF-BOUNDS {r.File}:{r.PathId} \"{r.A.Name}\" off={off} size={size} blobLen={b.LongLength}"); continue; }
            if (!Fsb5.IsMagic(b, off)) { disagree.Add($"NO-FSB5 {r.File}:{r.PathId} \"{r.A.Name}\" off={off}"); continue; }
            onMagic++;

            var key = Path.GetFullPath(Path.Combine(dirOf[r.File], r.A.Source));
            if (!claims.TryGetValue(key, out var lst)) claims[key] = lst = new();
            lst.Add((off, off + size, r.A.Name));

            var k = Fsb5.Read(b, off, off + size);
            if (k.Error != null) { bankErr[k.Error] = bankErr.GetValueOrDefault(k.Error) + 1; continue; }
            bankOk++;
            modeTally[k.Mode] = modeTally.GetValueOrDefault(k.Mode) + 1;
            declaredCompTally[r.A.CompressionFormat] = declaredCompTally.GetValueOrDefault(r.A.CompressionFormat) + 1;
            if (k.NumSamples == 1) oneSample++;
            if (k.NameTableSize == 0) nameTableZero++;
            if (k.Version == 1) verOne++;
            if (k.HeaderSize == 60) headerSizeTally++;
            shSize[k.SampleHeadersSize] = shSize.GetValueOrDefault(k.SampleHeadersSize) + 1;
            hdrSize[k.HeaderSize] = hdrSize.GetValueOrDefault(k.HeaderSize) + 1;
            if (k.HeaderSize % 32 == 0) hdrAligned++;
            if (k.DataSize % 32 == 0) dataAligned++;
            long res = k.SampleHeadersSize - k.HeadersConsumed;
            if (res >= 0 && res < 32) shPadOk++;
            shResidue[res] = shResidue.GetValueOrDefault(res) + 1;
            if (k.Mode == 2 && k.Samples.Count > 0)
            {
                // PCM16 payload size is predictable from the sample header alone -- the same exact-size
                // arithmetic oracle 14 SS7.4 uses for textures, applied to the codec that permits it.
                pcm++;
                long pcmExpect = k.Samples[0].NumSamples * k.Samples[0].Channels * 2;
                long pad = (32 - (pcmExpect % 32)) % 32;
                if (k.DataSize == pcmExpect || k.DataSize == pcmExpect + pad) pcmExact++;
                // Single-rule test: dataSize is pcmExpect rounded UP to the next STRICTLY greater
                // multiple of 32 (so an already-aligned payload still gains a full 32-byte pad block).
                if (k.DataSize == pcmExpect + 32 - (pcmExpect % 32)) pcmRule++;
                if (k.DataSize == pcmExpect + pad && pad != 32)
                    pcmExcept.Add($"{r.File} \"{r.A.Name}\" ch={r.A.Channels} hz={r.A.Frequency} samples={k.Samples[0].NumSamples} raw={pcmExpect} dataSize={k.DataSize} chunks=[{string.Join(",", k.Samples[0].ExtraChunkTypes)}]");
                pcmSlop.Add(k.DataSize - pcmExpect - pad);
            }
            if (k.HeaderSize + k.DataSize == size) tiles++;
            else disagree.Add($"BANK-TILE {r.File} \"{r.A.Name}\" headerSize={k.HeaderSize} dataSize={k.DataSize} sum={k.HeaderSize + k.DataSize} declaredSize={size}");

            if (k.Samples.Count > 0)
            {
                var s = k.Samples[0];
                freqIdxTally[s.FrequencyIndex] = freqIdxTally.GetValueOrDefault(s.FrequencyIndex) + 1;
                foreach (var ct in s.ExtraChunkTypes) chunkTally[ct] = chunkTally.GetValueOrDefault(ct) + 1;
                if (s.Frequency == r.A.Frequency) freqAgree++;
                else disagree.Add($"FREQ {r.File} \"{r.A.Name}\" clip={r.A.Frequency} bank={s.Frequency} idx={s.FrequencyIndex}");
                if (s.Channels == r.A.Channels) chanAgree++;
                else disagree.Add($"CHAN {r.File} \"{r.A.Name}\" clip={r.A.Channels} bank={s.Channels}");
                double bankLen = s.Frequency > 0 ? (double)s.NumSamples / s.Frequency : -1;
                lenDeltas.Add(Math.Abs(bankLen - r.A.Length));
                if (Math.Abs(bankLen - r.A.Length) < 0.001) lenAgree++;
                else disagree.Add($"LEN {r.File} \"{r.A.Name}\" clip={r.A.Length:F5} bank={bankLen:F5} ({s.NumSamples} samples @ {s.Frequency})");
            }
            // Mode 15 (VORBIS) <-> m_CompressionFormat 1; mode 2 (PCM16) <-> 0. Tested, not assumed.
            int expect = k.Mode == 15 ? 1 : k.Mode == 2 ? 0 : -1;
            if (expect == r.A.CompressionFormat) compAgree++;

            if (listClips)
                Console.WriteLine($"  {r.File,-24} \"{r.A.Name}\" mode={k.Mode}({Fsb5.Modes.GetValueOrDefault(k.Mode, "?")}) " +
                                  $"ch={r.A.Channels} hz={r.A.Frequency} len={r.A.Length:F3}s size={size} bankName=\"{(k.Samples.Count > 0 ? k.Samples[0].Name : "")}\"");
        }

        Console.WriteLine($"AudioClip objects parsed: {recs.Count} of {objTotal}");
        Console.WriteLine($"Oracle 2 -- the resource pointer:");
        Console.WriteLine($"  clips with a non-empty m_Source            : {streamed} of {recs.Count}");
        Console.WriteLine($"  referenced blob exists at the resolved path: {resolved} of {streamed}");
        Console.WriteLine($"  offset+size within the blob's length       : {inBounds} of {resolved}");
        Console.WriteLine($"  offset lands exactly on an \"FSB5\" magic     : {onMagic} of {inBounds}");
        Console.WriteLine($"Oracle 4 -- bank self-consistency:");
        Console.WriteLine($"  bank header+sample headers parse cleanly   : {bankOk} of {onMagic}");
        foreach (var kv in bankErr) Console.WriteLine($"    bank error {kv.Key} : {kv.Value}");
        Console.WriteLine($"  headerSize + dataSize == declared size     : {tiles} of {bankOk}");
        Console.WriteLine($"  banks with numSamples == 1                 : {oneSample} of {bankOk}");
        Console.WriteLine($"  banks with version == 1                    : {verOne} of {bankOk}");
        Console.WriteLine($"  banks with nameTableSize == 0              : {nameTableZero} of {bankOk}");
        Console.WriteLine("  sampleHeadersSize distribution: " + string.Join("  ", shSize.OrderBy(x=>x.Key).Select(x => $"{x.Key}:{x.Value}")));
        Console.WriteLine($"  headerSize is a multiple of 32             : {hdrAligned} of {bankOk}");
        Console.WriteLine($"  dataSize   is a multiple of 32             : {dataAligned} of {bankOk}");
        Console.WriteLine($"  sample-header walk residue in [0,32)       : {shPadOk} of {bankOk}");
        Console.WriteLine("  sampleHeadersSize - bytes actually walked: " + string.Join("  ", shResidue.OrderBy(x=>x.Key).Select(x => $"{x.Key}:{x.Value}")));
        Console.WriteLine("  headerSize distribution:        " + string.Join("  ", hdrSize.OrderBy(x=>x.Key).Select(x => $"{x.Key}:{x.Value}")));
        Console.WriteLine($"  PCM16 dataSize == numSamples*channels*2 (+pad to 32): {pcmExact} of {pcm}");
        Console.WriteLine($"  PCM16 dataSize == roundUpStrict32(numSamples*channels*2) : {pcmRule} of {pcm}");
        {
            var h = new SortedDictionary<long,int>();
            foreach (var v in pcmSlop) h[v] = h.GetValueOrDefault(v)+1;
            Console.WriteLine("    PCM16 dataSize - roundup32(numSamples*channels*2) histogram: " + string.Join("  ", h.Select(x => $"{x.Key}:{x.Value}")));
        }
        foreach (var e in pcmExcept) Console.WriteLine("    PCM16 no-extra-block exception: " + e);
        Console.WriteLine($"Oracle 1 -- cross-description agreement (SerializedFile vs. FSB5 sample header):");
        Console.WriteLine($"  m_Frequency   == bank sample frequency     : {freqAgree} of {bankOk}");
        Console.WriteLine($"  m_Channels    == bank sample channels      : {chanAgree} of {bankOk}");
        Console.WriteLine($"  m_Length      == numSamples / frequency    : {lenAgree} of {bankOk} (max |delta| = {(lenDeltas.Count > 0 ? lenDeltas.Max() : 0):E3} s)");
        Console.WriteLine($"  m_CompressionFormat consistent with mode   : {compAgree} of {bankOk}");
        Console.WriteLine($"Codec tally, by walking AudioClip pointers (not by scanning for the magic):");
        foreach (var kv in modeTally.OrderByDescending(x => x.Value))
            Console.WriteLine($"  mode {kv.Key,2} {Fsb5.Modes.GetValueOrDefault(kv.Key, "?"),-9} : {kv.Value}");
        Console.WriteLine("  m_CompressionFormat tally: " + string.Join("  ", declaredCompTally.OrderBy(x => x.Key).Select(x => $"{x.Key}={x.Value}")));
        Console.WriteLine("  FSB5 frequency-index tally: " + string.Join("  ", freqIdxTally.OrderBy(x => x.Key).Select(x => $"idx{x.Key}({(x.Key < Fsb5.FreqTable.Length ? Fsb5.FreqTable[x.Key] : -1)}Hz)={x.Value}")));
        Console.WriteLine("  extra-chunk-type tally: " + (chunkTally.Count == 0 ? "(none)" : string.Join("  ", chunkTally.OrderBy(x => x.Key).Select(x => $"{x.Key}:{Fsb5.ChunkTypes.GetValueOrDefault(x.Key, "?")}={x.Value}"))));

        Console.WriteLine($"Oracle 5 -- blob coverage:");
        foreach (var kv in claims.OrderBy(x => x.Key))
        {
            long len = new FileInfo(kv.Key).Length;
            var iv = kv.Value.OrderBy(x => x.lo).ToList();
            long covered = 0, overlap = 0, gaps = 0, gapBytes = 0;
            long cursor = 0;
            foreach (var (lo, hi, who) in iv)
            {
                if (lo > cursor) { gaps++; gapBytes += lo - cursor; cursor = lo; }
                else if (lo < cursor) overlap += Math.Min(hi, cursor) - lo;
                if (hi > cursor) { covered += hi - Math.Max(lo, cursor); cursor = hi; }
            }
            if (cursor < len) { gaps++; gapBytes += len - cursor; }
            Console.WriteLine($"  {Path.GetFileName(kv.Key),-26} len={len} clips={iv.Count} covered={covered} " +
                              $"unclaimed={len - covered} gapRuns={gaps} overlapBytes={overlap}");
        }

        Console.WriteLine($"Anomalies ({disagree.Count}):");
        foreach (var d in disagree.Take(60)) Console.WriteLine("  " + d);
        if (disagree.Count > 60) Console.WriteLine($"  ... {disagree.Count - 60} more");
    }

    // Mode `audiohex`: one clip's parsed fields and its bank header fields, for inspecting a disagreement.
    // Prints header/metadata integers only -- never payload bytes.
    public static void One(string[] files, string nameMatch)
    {
        var recs = Collect(files, out _, out _);
        var dirOf = files.ToDictionary(f => Path.GetFileName(f), f => Path.GetDirectoryName(f)!);
        foreach (var r in recs.Where(x => x.A.Name.Contains(nameMatch, StringComparison.OrdinalIgnoreCase)).Take(10))
        {
            var a = r.A;
            Console.WriteLine($"{r.File}:{r.PathId} \"{a.Name}\"");
            Console.WriteLine($"  loadType={a.LoadType} ch={a.Channels} hz={a.Frequency} bps={a.BitsPerSample} len={a.Length:F6}");
            Console.WriteLine($"  tracker={a.IsTrackerFormat} subsound={a.SubsoundIndex} preload={a.PreloadAudioData} bg={a.LoadInBackground} legacy3d={a.Legacy3D}");
            Console.WriteLine($"  source=\"{a.Source}\" offset={a.Offset} size={a.Size} compressionFormat={a.CompressionFormat} slop={r.Slop}");
            if (a.Source.Length == 0) continue;
            var full = Path.Combine(dirOf[r.File], a.Source);
            if (!File.Exists(full)) { Console.WriteLine("  (blob missing)"); continue; }
            var b = File.ReadAllBytes(full);
            var k = Fsb5.Read(b, (long)a.Offset, (long)(a.Offset + a.Size));
            Console.WriteLine($"  FSB5 version={k.Version} numSamples={k.NumSamples} sampleHeadersSize={k.SampleHeadersSize} " +
                              $"nameTableSize={k.NameTableSize} dataSize={k.DataSize} mode={k.Mode}({Fsb5.Modes.GetValueOrDefault(k.Mode, "?")}) " +
                              $"headerSize={k.HeaderSize} err={k.Error ?? "none"}");
            foreach (var s in k.Samples)
                Console.WriteLine($"    sample name=\"{s.Name}\" freqIdx={s.FrequencyIndex}({s.Frequency}Hz) ch={s.Channels} " +
                                  $"dataOffset={s.DataOffset} numSamples={s.NumSamples} chunks=[{string.Join(",", s.ExtraChunkTypes)}]");
        }
    }

    // Mode `audioscan`: independent census of FSB5 magics in a blob, to compare against the pointer walk
    // (oracle 5's cross-check). Counts occurrences only; reads no payload.
    public static void Scan(string[] files, string blobName)
    {
        var dir = Path.GetDirectoryName(files[0])!;
        var full = Path.Combine(dir, blobName);
        var b = File.ReadAllBytes(full);
        int hits = 0;
        var modeTally = new Dictionary<int, int>();
        for (long i = 0; i + 64 <= b.LongLength; i++)
        {
            if (!Fsb5.IsMagic(b, i)) continue;
            hits++;
            int mode = BitConverter.ToInt32(b, (int)i + 24);
            modeTally[mode] = modeTally.GetValueOrDefault(mode) + 1;
        }
        Console.WriteLine($"{blobName}: len={b.LongLength} raw \"FSB5\" occurrences (unfiltered) = {hits}");
        foreach (var kv in modeTally.OrderByDescending(x => x.Value))
            Console.WriteLine($"  mode {kv.Key} {Fsb5.Modes.GetValueOrDefault(kv.Key, "?")} : {kv.Value}");
    }
}
