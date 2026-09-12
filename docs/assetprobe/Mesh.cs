// Mesh (classId 43) field layout for Unity 2019.4.18f1, SerializedFile version 21 (this corpus, doc 14 §3).
//
// Provenance, stated the same way Texture2D.cs states it: the field ORDER below is public Unity engine
// documentation (AssetStudio / AssetRipper TypeTreeDumps -- independent, public reverse-engineering of
// Unity's OWN class layouts, exact version match for 2019.4.18f1), which per doc 14 §7.3/§7.5/§7.9 and
// doc 16 §3.1 is a legitimate STARTING HYPOTHESIS and nothing more. Every number this file prints is
// measured against this corpus's actual bytes: exact object-span consumption, submesh tiling of the index
// buffer, index bounds, vertexCount x stride arithmetic, and the stored-vs-decoded m_LocalAABB oracle.
// Nothing here reads the game's own loader, and nothing here writes geometry to disk -- statistics only
// (CLAUDE.md rule 6: a dumped mesh is game content).
//
// Two modes:
//   mesh      -- corpus-wide validation over every classId 43 object in every SerializedFile given.
//   meshone   -- one file, meshes whose m_Name matches a filter: per-mesh field dump plus bbox oracle.
using System.Text;

class SubMeshInfo
{
    public uint FirstByte, IndexCount;
    public int Topology;
    public uint BaseVertex, FirstVertex, VertexCount;
    public float[] Center = new float[3];
    public float[] Extent = new float[3];
}

// PackedFloatVector / PackedIntVector: a bit-packed quantised array. Both forms are derived from the
// corpus in MeshParser (see the m_CompressedMesh comment there), not taken from documentation.
class PackedVec
{
    public uint NumItems;
    public float Range, Start;      // PackedFloatVector only
    public int DataBytes;
    public long DataAt = -1;
    public int BitSize;
    public bool IsFloat;
}

class ChannelInfoRec
{
    public byte Stream, Offset, Format, DimensionRaw;
    public int Dimension => DimensionRaw & 0xF;
    public int FlagsNibble => DimensionRaw >> 4;
}

class MeshInfo
{
    public string Name = "";
    public List<SubMeshInfo> SubMeshes = new();
    public int BlendShapeVertexCount, BlendShapeShapeCount, BlendShapeChannelCount, BlendShapeWeightCount;
    public int BindPoseCount, BoneNameHashCount, BonesAabbCount, VariableBoneWeightCount;
    public byte MeshCompression, IsReadable, KeepVertices, KeepIndices;
    public int IndexFormat;                 // 0 = UInt16, 1 = UInt32
    public int IndexBufferBytes;
    public long IndexBufferAt = -1;         // absolute file offset of the index byte array
    public uint VertexCount;
    public List<ChannelInfoRec> Channels = new();
    public int VertexDataBytes;             // inline m_DataSize length (0 when streamed)
    public long VertexDataAt = -1;          // absolute file offset of the inline vertex byte array
    public bool CompressedMeshEmpty = true;   // every packed vector has m_NumItems == 0
    public List<PackedVec> Packed = new();    // the ten packed vectors, in serialized order
    public uint UVInfo;
    public long AfterVertexData = -1;       // absolute offset where m_VertexData finishes (post-align)
    public long CompressedMeshBytes = -1;   // measured, not assumed -- see MeshMode.Gap
    public float[] LocalCenter = new float[3];
    public float[] LocalExtent = new float[3];
    public int MeshUsageFlags;
    public int BakedConvexBytes, BakedTriangleBytes;
    public float MeshMetric0, MeshMetric1;
    public long StreamOffset; public uint StreamSize; public string StreamPath = "";
    public bool Streamed => StreamPath.Length > 0;
    public long ParseEnd = -1;
    public string? Error;
}

static class MeshParser
{
    // The size the EMPTY m_CompressedMesh block must have, measured by MeshMode.Gap against an oracle that
    // does not read the block at all (uniform across the corpus, no spread). The structural walk below is
    // independent of it; MeshMode.Run cross-checks the two, and their agreement is doc 19 §8's main result.
    public const int EmptyCompressedMeshBytes = 164;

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

    static float F32(LE r) { var v = BitConverter.ToSingle(r.B, r.P); r.P += 4; return v; }

    // int32 count, then count * elemBytes, NO trailing align (Unity aligns byte arrays only)
    static int SkipFixedArray(LE r, int elemBytes, int limit, string what, MeshInfo m)
    {
        if (!r.Can(4)) { m.Error = what + "-count"; return -1; }
        int n = r.I32();
        if (n < 0 || (long)n * elemBytes > limit - r.P) { m.Error = what + "-len"; return -1; }
        r.P += n * elemBytes;
        return n;
    }

    // int32 count, then count bytes, then align to 4
    static int SkipByteArray(LE r, int limit, string what, MeshInfo m, out long at)
    {
        at = -1;
        if (!r.Can(4)) { m.Error = what + "-count"; return -1; }
        int n = r.I32();
        if (n < 0 || (long)n > limit - r.P) { m.Error = what + "-len"; return -1; }
        at = r.P;
        r.P += n;
        Align(r);
        return n;
    }

    public static MeshInfo Parse(byte[] b, long objStart, long objEnd, bool verbose = false)
    {
        var m = new MeshInfo();
        int limit = (int)objEnd;
        void V(string label, object val, int pos) { if (verbose) Console.WriteLine($"   @{pos,-10} {label,-30} = {val}"); }
        try
        {
            var r = new LE(b, (int)objStart);
            var name = ReadAlignedString(r, limit);
            if (name == null) { m.Error = "m_Name"; return m; }
            m.Name = name;
            V("m_Name", "\"" + name + "\"", (int)objStart);

            // --- m_SubMeshes: int32 count, then 48 bytes each (2017.3+ shape, incl. baseVertex)
            if (!r.Can(4)) { m.Error = "submesh-count"; return m; }
            int p0 = r.P;
            int subCount = r.I32();
            if (subCount < 0 || (long)subCount * 48 > limit - r.P) { m.Error = "submesh-len"; return m; }
            V("m_SubMeshes.size", subCount, p0);
            for (int i = 0; i < subCount; i++)
            {
                var s = new SubMeshInfo
                {
                    FirstByte = r.U32(),
                    IndexCount = r.U32(),
                    Topology = r.I32(),
                    BaseVertex = r.U32(),
                    FirstVertex = r.U32(),
                    VertexCount = r.U32(),
                };
                for (int k = 0; k < 3; k++) s.Center[k] = F32(r);
                for (int k = 0; k < 3; k++) s.Extent[k] = F32(r);
                m.SubMeshes.Add(s);
                if (verbose)
                    Console.WriteLine($"     submesh[{i}] firstByte={s.FirstByte} indexCount={s.IndexCount} topology={s.Topology} " +
                                      $"baseVertex={s.BaseVertex} firstVertex={s.FirstVertex} vertexCount={s.VertexCount} " +
                                      $"aabb c=({s.Center[0]},{s.Center[1]},{s.Center[2]}) e=({s.Extent[0]},{s.Extent[1]},{s.Extent[2]})");
            }

            // --- m_Shapes (BlendShapeData, 4.3+)
            p0 = r.P;
            m.BlendShapeVertexCount = SkipFixedArray(r, 40, limit, "blendshape-verts", m); if (m.Error != null) return m;
            m.BlendShapeShapeCount = SkipFixedArray(r, 12, limit, "blendshape-shapes", m); if (m.Error != null) return m;
            if (!r.Can(4)) { m.Error = "blendshape-channel-count"; return m; }
            m.BlendShapeChannelCount = r.I32();
            if (m.BlendShapeChannelCount < 0 || m.BlendShapeChannelCount > 65536) { m.Error = "blendshape-channel-len"; return m; }
            for (int i = 0; i < m.BlendShapeChannelCount; i++)
            {
                if (ReadAlignedString(r, limit) == null) { m.Error = "blendshape-channel-name"; return m; }
                if (!r.Can(12)) { m.Error = "blendshape-channel-fields"; return m; }
                r.P += 12;   // nameHash, frameIndex, frameCount
            }
            m.BlendShapeWeightCount = SkipFixedArray(r, 4, limit, "blendshape-weights", m); if (m.Error != null) return m;
            V("m_Shapes (verts/shapes/channels/weights)",
              $"{m.BlendShapeVertexCount}/{m.BlendShapeShapeCount}/{m.BlendShapeChannelCount}/{m.BlendShapeWeightCount}", p0);

            // --- skinning: m_BindPose (4x4 float), m_BoneNameHashes, m_RootBoneNameHash
            p0 = r.P;
            m.BindPoseCount = SkipFixedArray(r, 64, limit, "bindpose", m); if (m.Error != null) return m;
            m.BoneNameHashCount = SkipFixedArray(r, 4, limit, "bonenamehash", m); if (m.Error != null) return m;
            if (!r.Can(4)) { m.Error = "rootbonenamehash"; return m; }
            r.P += 4;
            // 2019+: m_BonesAABB (MinMaxAABB, 24 bytes), m_VariableBoneCountWeights (uint32[])
            m.BonesAabbCount = SkipFixedArray(r, 24, limit, "bonesaabb", m); if (m.Error != null) return m;
            m.VariableBoneWeightCount = SkipFixedArray(r, 4, limit, "varbonecountweights", m); if (m.Error != null) return m;
            V("skin (bindpose/boneHash/bonesAABB/varBoneW)",
              $"{m.BindPoseCount}/{m.BoneNameHashCount}/{m.BonesAabbCount}/{m.VariableBoneWeightCount}", p0);

            // --- four flag bytes, then align
            if (!r.Can(4)) { m.Error = "flag-bytes"; return m; }
            p0 = r.P;
            m.MeshCompression = r.U8();
            m.IsReadable = r.U8();
            m.KeepVertices = r.U8();
            m.KeepIndices = r.U8();
            Align(r);
            V("m_MeshCompression/IsReadable/KeepV/KeepI",
              $"{m.MeshCompression}/{m.IsReadable}/{m.KeepVertices}/{m.KeepIndices}", p0);

            // --- m_IndexFormat, then m_IndexBuffer
            if (!r.Can(4)) { m.Error = "indexformat"; return m; }
            p0 = r.P; m.IndexFormat = r.I32(); V("m_IndexFormat", m.IndexFormat, p0);
            p0 = r.P;
            m.IndexBufferBytes = SkipByteArray(r, limit, "indexbuffer", m, out m.IndexBufferAt); if (m.Error != null) return m;
            V("m_IndexBuffer (bytes)", m.IndexBufferBytes, p0);

            // --- m_VertexData: uint32 m_VertexCount, ChannelInfo[], byte[] m_DataSize
            if (!r.Can(8)) { m.Error = "vertexdata-hdr"; return m; }
            p0 = r.P;
            m.VertexCount = r.U32();
            int chCount = r.I32();
            if (chCount < 0 || (long)chCount * 4 > limit - r.P) { m.Error = "channel-len"; return m; }
            for (int i = 0; i < chCount; i++)
                m.Channels.Add(new ChannelInfoRec { Stream = r.U8(), Offset = r.U8(), Format = r.U8(), DimensionRaw = r.U8() });
            V("m_VertexData.m_VertexCount", m.VertexCount, p0);
            if (verbose)
                for (int i = 0; i < m.Channels.Count; i++)
                {
                    var c = m.Channels[i];
                    if (c.Dimension == 0) continue;
                    Console.WriteLine($"     channel[{i,2}] {MeshMode.ChannelName(i),-13} stream={c.Stream} offset={c.Offset,-3} " +
                                      $"format={c.Format} ({MeshMode.FormatName(c.Format)}) dim={c.Dimension} flags={c.FlagsNibble}");
                }
            p0 = r.P;
            m.VertexDataBytes = SkipByteArray(r, limit, "vertexdata", m, out m.VertexDataAt); if (m.Error != null) return m;
            V("m_VertexData.m_DataSize (bytes)", m.VertexDataBytes, p0);

            m.AfterVertexData = r.P;

            // --- m_CompressedMesh: ten packed vectors then a uint32.
            //
            // BOTH PACKED-VECTOR SHAPES ARE DERIVED HERE, NOT TAKEN FROM DOCUMENTATION, and the obvious
            // reading of the public description is WRONG for this corpus. Reading PackedFloatVector as
            // {numItems, range, start, byte[] data} (16 bytes when empty) makes the whole struct 144 bytes
            // empty, and 144 lands 20 bytes short of the real m_LocalAABB on every mesh.
            //
            // Two independent corpus measurements fixed it:
            //   1. `meshgap` locates m_LocalAABB without using this struct at all -- for a single-submesh
            //      mesh the whole-mesh AABB must equal that submesh's own AABB, so its 24 bytes can be
            //      found by bit-exact forward scan. The answer is a flat +164 with no spread.
            //   2. The corpus's one mesh with m_MeshCompression != 0 has REAL data in every vector, and
            //      walking it shows a trailing m_BitSize byte (+align) on PackedFloatVector as well as on
            //      PackedIntVector -- the byte the 16-byte reading omits. 20*5 + 12*5 + 4 = 164, which is
            //      measurement 1 arrived at independently.
            // The same walk consumes that mesh's 52,136-byte block exactly and every count it yields ties
            // to a number known from elsewhere in the object (see doc 19 §8).
            p0 = r.P;
            m.CompressedMeshEmpty = true;
            for (int i = 0; i < 10; i++)
            {
                bool isFloat = i is 0 or 1 or 2 or 3 or 7;   // Vertices, UV, Normals, Tangents, FloatColors
                var pv = new PackedVec { IsFloat = isFloat };
                if (!r.Can(isFloat ? 16 : 8)) { m.Error = $"cm{i}-hdr"; return m; }
                pv.NumItems = r.U32();
                if (isFloat) { pv.Range = F32(r); pv.Start = F32(r); }
                pv.DataBytes = SkipByteArray(r, limit, $"cm{i}-data", m, out pv.DataAt); if (m.Error != null) return m;
                if (!r.Can(1)) { m.Error = $"cm{i}-bitsize"; return m; }
                pv.BitSize = r.U8();
                Align(r);
                if (pv.NumItems != 0) m.CompressedMeshEmpty = false;
                m.Packed.Add(pv);
            }
            if (!r.Can(4)) { m.Error = "cm-uvinfo"; return m; }
            m.UVInfo = r.U32();
            m.CompressedMeshBytes = r.P - p0;
            V("m_CompressedMesh (bytes / all-empty)", $"{m.CompressedMeshBytes}/{m.CompressedMeshEmpty}", p0);
            if (verbose && !m.CompressedMeshEmpty)
                for (int i = 0; i < m.Packed.Count; i++)
                {
                    var pv = m.Packed[i];
                    if (pv.NumItems == 0) continue;
                    Console.WriteLine($"     packed[{i,2}] {MeshMode.PackedName(i),-12} numItems={pv.NumItems,-7} bitSize={pv.BitSize,-3} " +
                                      $"dataBytes={pv.DataBytes,-7}" + (pv.IsFloat ? $" range={pv.Range} start={pv.Start}" : ""));
                }

            // --- m_LocalAABB
            if (!r.Can(24)) { m.Error = "localaabb"; return m; }
            p0 = r.P;
            for (int k = 0; k < 3; k++) m.LocalCenter[k] = F32(r);
            for (int k = 0; k < 3; k++) m.LocalExtent[k] = F32(r);
            V("m_LocalAABB.m_Center", $"({m.LocalCenter[0]}, {m.LocalCenter[1]}, {m.LocalCenter[2]})", p0);
            V("m_LocalAABB.m_Extent", $"({m.LocalExtent[0]}, {m.LocalExtent[1]}, {m.LocalExtent[2]})", p0 + 12);

            if (!r.Can(4)) { m.Error = "meshusageflags"; return m; }
            m.MeshUsageFlags = r.I32();

            m.BakedConvexBytes = SkipByteArray(r, limit, "bakedconvex", m, out _); if (m.Error != null) return m;
            m.BakedTriangleBytes = SkipByteArray(r, limit, "bakedtri", m, out _); if (m.Error != null) return m;
            V("baked collision (convex/triangle bytes)", $"{m.BakedConvexBytes}/{m.BakedTriangleBytes}", r.P);

            if (!r.Can(8)) { m.Error = "meshmetrics"; return m; }
            m.MeshMetric0 = F32(r); m.MeshMetric1 = F32(r);

            // --- m_StreamData (2018.3+), same StreamingInfo shape as Texture2D (doc 14 §7.3)
            if (!r.Can(8)) { m.Error = "streaminfo-fixed"; return m; }
            p0 = r.P;
            m.StreamOffset = r.U32();
            m.StreamSize = r.U32();
            var path = ReadAlignedString(r, limit);
            if (path == null) { m.Error = "streaminfo-path"; m.ParseEnd = p0; return m; }
            m.StreamPath = path;
            V("m_StreamData", $"offset={m.StreamOffset} size={m.StreamSize} path=\"{m.StreamPath}\"", p0);

            m.ParseEnd = r.P;
        }
        catch (Exception ex) { m.Error = ex.GetType().Name; }
        return m;
    }
}

static class MeshMode
{
    // Unity's public VertexAttribute order (2018+), used only to LABEL channel slots in output.
    static readonly string[] ChannelNames = {
        "Position","Normal","Tangent","Color","TexCoord0","TexCoord1","TexCoord2","TexCoord3",
        "TexCoord4","TexCoord5","TexCoord6","TexCoord7","BlendWeight","BlendIndices" };
    public static string ChannelName(int i) => i >= 0 && i < ChannelNames.Length ? ChannelNames[i] : $"chan{i}";

    // Unity's public VertexAttributeFormat enum (2019+). Sizes are the falsifiable part: they feed the
    // stride arithmetic checked against m_DataSize / m_StreamData.size below.
    static readonly string[] FormatNames = {
        "Float32","Float16","UNorm8","SNorm8","UNorm16","SNorm16","UInt8","SInt8","UInt16","SInt16","UInt32","SInt32" };
    static readonly int[] FormatSizes = { 4, 2, 1, 1, 2, 2, 1, 1, 2, 2, 4, 4 };
    public static string FormatName(int f) => f >= 0 && f < FormatNames.Length ? FormatNames[f] : $"fmt{f}";
    static int FormatSize(int f) => f >= 0 && f < FormatSizes.Length ? FormatSizes[f] : -1;

    // Slot labels for m_CompressedMesh's ten packed vectors. Each label is corroborated by this corpus's
    // one compressed mesh, whose per-slot m_NumItems tie to counts known independently from the submesh
    // record -- see doc 19 §8; nothing here is taken on the documentation's word.
    static readonly string[] PackedNames = {
        "Vertices","UV","Normals","Tangents","Weights","NormalSigns","TangentSigns","FloatColors","BoneIndices","Triangles" };
    public static string PackedName(int i) => i >= 0 && i < PackedNames.Length ? PackedNames[i] : $"packed{i}";

    // LSB-first bit-packed unsigned integers, `bitSize` bits each. Derived from the corpus: the only
    // reading under which every vector's dataBytes equals ceil(numItems * bitSize / 8) simultaneously.
    static uint PackedAt(byte[] b, long dataAt, int bitSize, long index)
    {
        long bitPos = (long)bitSize * index;
        long bytePos = dataAt + bitPos / 8;
        int inByte = (int)(bitPos % 8);
        uint x = 0; int bits = 0;
        while (bits < bitSize)
        {
            x |= (uint)((b[bytePos] >> inByte) << bits);
            int n = Math.Min(bitSize - bits, 8 - inByte);
            inByte += n; bits += n;
            if (inByte == 8) { bytePos++; inByte = 0; }
        }
        return bitSize >= 32 ? x : x & ((1u << bitSize) - 1u);
    }

    static float PackedFloatAt(byte[] b, PackedVec pv, long index) =>
        pv.Start + pv.Range * PackedAt(b, pv.DataAt, pv.BitSize, index) / ((1u << pv.BitSize) - 1u);

    // Unity packs channels into up to 4 interleaved streams; each stream's block is vertexCount*stride,
    // and the next stream starts at the next 16-byte boundary. Both halves are checked against the corpus.
    public static (int[] strides, long[] offsets, long end, bool ok) Streams(MeshInfo m)
    {
        int nStreams = 0;
        foreach (var c in m.Channels) if (c.Dimension > 0) nStreams = Math.Max(nStreams, c.Stream + 1);
        var strides = new int[Math.Max(1, nStreams)];
        var offsets = new long[Math.Max(1, nStreams)];
        bool ok = true;
        long off = 0;
        for (int s = 0; s < nStreams; s++)
        {
            int stride = 0;
            foreach (var c in m.Channels)
            {
                if (c.Stream != s || c.Dimension == 0) continue;
                int fs = FormatSize(c.Format);
                if (fs < 0) { ok = false; continue; }
                stride += c.Dimension * fs;
            }
            strides[s] = stride;
            offsets[s] = off;
            off += (long)m.VertexCount * stride;
            off = (off + 15) & ~15L;
        }
        // the last stream is not padded in the stored block; recompute its unpadded end
        long end = nStreams == 0 ? 0 : offsets[nStreams - 1] + (long)m.VertexCount * strides[nStreams - 1];
        return (strides, offsets, end, ok);
    }

    public class VertexBytes
    {
        public byte[] Buf = Array.Empty<byte>();
        public int Base;
        public int Len;
    }

    static VertexBytes? GetVertexBytes(MeshInfo m, byte[] b, string dir, Dictionary<string, long> lenCache)
    {
        // a compressed mesh keeps its positions in m_CompressedMesh, always inline, at absolute offsets
        if (m.VertexCount == 0 && !m.CompressedMeshEmpty) return new VertexBytes { Buf = b, Base = 0, Len = b.Length };
        if (!m.Streamed)
        {
            if (m.VertexDataBytes <= 0 || m.VertexDataAt < 0) return null;
            return new VertexBytes { Buf = b, Base = (int)m.VertexDataAt, Len = m.VertexDataBytes };
        }
        var sf = Path.Combine(dir, m.StreamPath);
        if (!lenCache.TryGetValue(sf, out var len))
        {
            len = File.Exists(sf) ? new FileInfo(sf).Length : -1;
            lenCache[sf] = len;
        }
        if (len < 0 || m.StreamOffset + m.StreamSize > len || m.StreamSize == 0) return null;
        var buf = new byte[m.StreamSize];
        using (var fs = new FileStream(sf, FileMode.Open, FileAccess.Read))
        {
            fs.Seek(m.StreamOffset, SeekOrigin.Begin);
            int got = 0;
            while (got < buf.Length) { int n = fs.Read(buf, got, buf.Length - got); if (n <= 0) break; got += n; }
            if (got != buf.Length) return null;
        }
        return new VertexBytes { Buf = buf, Base = 0, Len = buf.Length };
    }

    // The independent geometric oracle: min/max of the decoded positions must reproduce the stored
    // m_LocalAABB, which was written by the authoring tool and not by this parse. Returns the relative
    // error (max component deviation / bbox diagonal), or -1 when positions cannot be decoded.
    public static double BboxFit(MeshInfo m, VertexBytes vb, out float[] dc, out float[] de)
    {
        dc = new float[3]; de = new float[3];
        // compressed mesh: positions come from m_CompressedMesh.Vertices instead of m_VertexData
        if (m.VertexCount == 0 && !m.CompressedMeshEmpty)
        {
            var pvv = m.Packed[0];
            if (pvv.NumItems == 0 || pvv.NumItems % 3 != 0 || pvv.BitSize == 0) return -1;
            long n = pvv.NumItems / 3;
            var mn = new float[3] { float.MaxValue, float.MaxValue, float.MaxValue };
            var mx = new float[3] { float.MinValue, float.MinValue, float.MinValue };
            for (long i = 0; i < n; i++)
                for (int k = 0; k < 3; k++)
                {
                    float v = PackedFloatAt(vb.Buf, pvv, i * 3 + k);
                    if (v < mn[k]) mn[k] = v;
                    if (v > mx[k]) mx[k] = v;
                }
            return Finish(mn, mx, m, dc, de);
        }
        if (m.VertexCount == 0 || m.Channels.Count == 0) return -1;
        var pos = m.Channels[0];
        if (pos.Dimension < 3 || pos.Format != 0) return -1;   // only plain Float32 positions decoded here
        var (strides, offsets, _, ok) = Streams(m);
        if (!ok || pos.Stream >= strides.Length || strides[pos.Stream] == 0) return -1;
        int stride = strides[pos.Stream];
        long bas = offsets[pos.Stream] + pos.Offset;
        if (bas + (long)(m.VertexCount - 1) * stride + 12 > vb.Len) return -1;

        var min = new float[3] { float.MaxValue, float.MaxValue, float.MaxValue };
        var max = new float[3] { float.MinValue, float.MinValue, float.MinValue };
        for (uint i = 0; i < m.VertexCount; i++)
        {
            int at = vb.Base + (int)(bas + (long)i * stride);
            for (int k = 0; k < 3; k++)
            {
                float v = BitConverter.ToSingle(vb.Buf, at + k * 4);
                if (float.IsNaN(v) || float.IsInfinity(v)) return -1;
                if (v < min[k]) min[k] = v;
                if (v > max[k]) max[k] = v;
            }
        }
        return Finish(min, max, m, dc, de);
    }

    static double Finish(float[] min, float[] max, MeshInfo m, float[] dc, float[] de)
    {
        double diag = 0, worst = 0;
        for (int k = 0; k < 3; k++)
        {
            dc[k] = (min[k] + max[k]) * 0.5f;
            de[k] = (max[k] - min[k]) * 0.5f;
            diag += (double)(max[k] - min[k]) * (max[k] - min[k]);
            worst = Math.Max(worst, Math.Abs((double)dc[k] - m.LocalCenter[k]));
            worst = Math.Max(worst, Math.Abs((double)de[k] - m.LocalExtent[k]));
        }
        diag = Math.Sqrt(diag);
        return worst / Math.Max(diag, 1e-6);
    }

    static long ReadIndex(byte[] b, long at, int fmt) =>
        fmt == 0 ? BitConverter.ToUInt16(b, (int)at) : BitConverter.ToUInt32(b, (int)at);

    // ---------------------------------------------------------------- meshextern
    //
    // Every MeshFilter (classId 33) in the corpus whose m_Mesh is a CROSS-FILE reference, grouped by
    // (m_FileID, m_PathID). Doc 17 §6 recorded 37 such references inside the ground-facility prefabs and
    // labelled their identity `[P]`, pending the SerializedFile externals table (doc 14 §8 item 8). This
    // mode reports the reference set corpus-wide so the pathIds can be compared against the pathIds of a
    // candidate target file read independently -- which is evidence the externals table would otherwise
    // be needed for. MeshFilter's layout (PPtr m_GameObject then PPtr m_Mesh) is doc 17 §6's, unchanged.
    public static void Extern(string[] files, string? builtinFile)
    {
        // Optional: read a candidate target file's own Mesh pathIds with this same parser, so the
        // comparison below is between two independent reads of shipped bytes, not against a convention.
        var builtin = new Dictionary<long, string>();
        if (builtinFile != null && File.Exists(builtinFile))
        {
            var bb = File.ReadAllBytes(builtinFile);
            var bpf = SerializedFileParser.Parse(bb);
            if (bpf.Error == null)
                foreach (var o in bpf.Objects)
                {
                    if (o.TypeId < 0 || o.TypeId >= bpf.Types.Count || bpf.Types[o.TypeId].ClassId != 43) continue;
                    long s2 = bpf.H.DataOffset + o.ByteOffset;
                    var mm = MeshParser.Parse(bb, s2, s2 + o.ByteSize);
                    builtin[o.PathId] = mm.Name;
                }
            Console.WriteLine($"candidate target \"{Path.GetFileName(builtinFile)}\" holds {builtin.Count} Mesh objects, " +
                              $"pathIds {(builtin.Count > 0 ? builtin.Keys.Min() + ".." + builtin.Keys.Max() : "-")}");
        }
        var byRef = new Dictionary<string, int>();
        int filters = 0, inFile = 0, external = 0, nullRef = 0;
        int externHitsBuiltin = 0;
        var builtinPairs = new Dictionary<string, int>();
        foreach (var f in files)
        {
            byte[] b;
            try { b = File.ReadAllBytes(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 33) continue;
                if (o.ByteSize < 24) continue;
                filters++;
                long s = pf.H.DataOffset + o.ByteOffset;
                int fileId = BitConverter.ToInt32(b, (int)s + 12);
                long pid = BitConverter.ToInt64(b, (int)s + 16);
                if (fileId != 0)
                {
                    external++;
                    var k = $"fileId={fileId} pathId={pid}";
                    byRef[k] = byRef.TryGetValue(k, out var c) ? c + 1 : 1;
                    if (builtin.TryGetValue(pid, out var bn))
                    {
                        externHitsBuiltin++;
                        var k2 = $"fileId={fileId} pathId={pid} -> \"{bn}\"";
                        builtinPairs[k2] = builtinPairs.TryGetValue(k2, out var c2) ? c2 + 1 : 1;
                    }
                }
                else if (pid == 0) nullRef++;
                else inFile++;
            }
        }
        Console.WriteLine($"MeshFilter components corpus-wide : {filters}");
        Console.WriteLine($"  m_Mesh in-file                  : {inFile}");
        Console.WriteLine($"  m_Mesh null                     : {nullRef}");
        Console.WriteLine($"  m_Mesh cross-file               : {external}, over {byRef.Count} distinct (fileId, pathId) pairs");
        if (builtin.Count > 0)
        {
            Console.WriteLine($"  cross-file refs whose pathId also names a Mesh in the candidate target : {externHitsBuiltin} of {external}");
            foreach (var kv in builtinPairs.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key,-48} x{kv.Value}");
        }
        Console.WriteLine("  all distinct cross-file (fileId, pathId) pairs:");
        foreach (var kv in byRef.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key,-34} x{kv.Value}");
    }

    // ---------------------------------------------------------------- meshdigest
    //
    // One TSV line per Mesh: counts plus FNV-1a-64 hashes over the RAW float32 bits of the decoded
    // positions (vertex order) and over the decoded indices (buffer order). Deliberately a hash and not
    // the values: a digest is enough to prove two decoders agree, and no geometry leaves memory
    // (CLAUDE.md rule 6). Consumed by meshcrosscheck.py, which produces the same digest through an
    // unrelated third-party Unity reader used strictly as a black box.
    const ulong FnvOffset = 14695981039346656037UL, FnvPrime = 1099511628211UL;
    static ulong FnvByte(ulong h, byte v) => (h ^ v) * FnvPrime;
    static ulong FnvU32(ulong h, uint v)
    {
        for (int i = 0; i < 4; i++) h = FnvByte(h, (byte)(v >> (8 * i)));
        return h;
    }

    public static void Digest(string[] files)
    {
        Console.WriteLine("file\tpathId\tname\tvertexCount\tindexCount\tsubMeshes\tposHash\tidxHash\tminX\tminY\tminZ\tmaxX\tmaxY\tmaxZ");
        var lenCache = new Dictionary<string, long>();
        foreach (var f in files)
        {
            var dir = Path.GetDirectoryName(f)!;
            byte[] b;
            try { b = File.ReadAllBytes(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 43) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var m = MeshParser.Parse(b, objStart, objStart + o.ByteSize);
                if (m.Error != null) continue;
                var vb = GetVertexBytes(m, b, dir, lenCache);
                ulong ph = FnvOffset, ih = FnvOffset;
                long nIdx = m.SubMeshes.Sum(s => (long)s.IndexCount);
                var min = new float[3] { float.MaxValue, float.MaxValue, float.MaxValue };
                var max = new float[3] { float.MinValue, float.MinValue, float.MinValue };
                long nVerts = 0;

                if (m.VertexCount == 0 && !m.CompressedMeshEmpty)
                {
                    var pv = m.Packed[0];
                    nVerts = pv.NumItems / 3;
                    for (long i = 0; i < nVerts * 3; i++)
                    {
                        float v = PackedFloatAt(b, pv, i);
                        ph = FnvU32(ph, (uint)BitConverter.SingleToInt32Bits(v));
                        int k = (int)(i % 3);
                        if (v < min[k]) min[k] = v;
                        if (v > max[k]) max[k] = v;
                    }
                    var tv = m.Packed[9];
                    for (long i = 0; i < tv.NumItems; i++) ih = FnvU32(ih, PackedAt(b, tv.DataAt, tv.BitSize, i));
                }
                else if (vb != null && m.Channels.Count > 0 && m.Channels[0].Dimension >= 3 && m.Channels[0].Format == 0)
                {
                    var (strides, offsets, _, okS) = Streams(m);
                    var pos = m.Channels[0];
                    if (!okS) continue;
                    int stride = strides[pos.Stream];
                    long bas = offsets[pos.Stream] + pos.Offset;
                    nVerts = m.VertexCount;
                    for (uint i = 0; i < m.VertexCount; i++)
                        for (int k = 0; k < 3; k++)
                        {
                            float v = BitConverter.ToSingle(vb.Buf, vb.Base + (int)(bas + (long)i * stride) + k * 4);
                            ph = FnvU32(ph, (uint)BitConverter.SingleToInt32Bits(v));
                            if (v < min[k]) min[k] = v;
                            if (v > max[k]) max[k] = v;
                        }
                    int isz = m.IndexFormat == 0 ? 2 : 4;
                    foreach (var s in m.SubMeshes)
                        for (uint i = 0; i < s.IndexCount; i++)
                            ih = FnvU32(ih, (uint)ReadIndex(b, m.IndexBufferAt + s.FirstByte + (long)i * isz, m.IndexFormat));
                }
                else continue;

                Console.WriteLine($"{Path.GetFileName(f)}\t{o.PathId}\t{m.Name}\t{nVerts}\t{nIdx}\t{m.SubMeshes.Count}\t" +
                                  $"{ph:X16}\t{ih:X16}\t{min[0]:R}\t{min[1]:R}\t{min[2]:R}\t{max[0]:R}\t{max[1]:R}\t{max[2]:R}");
            }
        }
    }

    // ---------------------------------------------------------------- meshgap
    //
    // Derives the size of the block between the end of m_VertexData and m_LocalAABB WITHOUT assuming
    // anything about that block's internal structure. The oracle: for a mesh with exactly one submesh,
    // the whole-mesh m_LocalAABB must equal that submesh's own AABB (Unity's mesh bounds are the union
    // of the submesh bounds, and the union of one box is that box). So scan forward from the end of
    // m_VertexData for a 24-byte window BIT-IDENTICAL to submesh[0]'s 24 AABB bytes, and histogram the
    // offset at which it lands. A false positive would need 24 specific bytes to recur by chance.
    // This is 05 §1's technique: find something locatable independently of the parse, then measure.
    public static void Gap(string[] files, int maxScan)
    {
        var hist = new Dictionary<int, int>();
        int candidates = 0, found = 0, ambiguous = 0;
        foreach (var f in files)
        {
            byte[] b;
            try { b = File.ReadAllBytes(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 43) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset, objEnd = objStart + o.ByteSize;
                var m = MeshParser.Parse(b, objStart, objEnd);
                if (m.SubMeshes.Count != 1 || m.AfterVertexData < 0) continue;
                // a degenerate all-zero AABB would match anywhere; exclude it rather than count it
                var s = m.SubMeshes[0];
                if (s.Extent[0] == 0 && s.Extent[1] == 0 && s.Extent[2] == 0) continue;
                candidates++;
                var want = new byte[24];
                Buffer.BlockCopy(s.Center, 0, want, 0, 12);
                Buffer.BlockCopy(s.Extent, 0, want, 12, 12);
                int hitAt = -1, hits = 0;
                for (int d = 0; d <= maxScan; d += 4)
                {
                    long at = m.AfterVertexData + d;
                    if (at + 24 > objEnd) break;
                    bool eq = true;
                    for (int k = 0; k < 24 && eq; k++) if (b[at + k] != want[k]) eq = false;
                    if (eq) { hits++; if (hitAt < 0) hitAt = d; }
                }
                if (hitAt < 0) continue;
                if (hits > 1) ambiguous++;
                found++;
                hist[hitAt] = hist.TryGetValue(hitAt, out var c) ? c + 1 : 1;
            }
        }
        Console.WriteLine($"single-submesh meshes with a non-degenerate submesh AABB : {candidates}");
        Console.WriteLine($"  that AABB located by forward scan                      : {found} of {candidates}");
        Console.WriteLine($"  scans that matched at more than one offset             : {ambiguous}");
        Console.WriteLine("offset of m_LocalAABB after the end of m_VertexData:");
        foreach (var kv in hist.OrderByDescending(x => x.Value)) Console.WriteLine($"     +{kv.Key,-6} x{kv.Value}");
    }

    // ---------------------------------------------------------------- mesh (corpus-wide)

    public static void Run(string[] files, bool bboxOracle)
    {
        int total = 0, parsed = 0, exactEnd = 0;
        var failReasons = new Dictionary<string, int>();
        var endSlop = new Dictionary<long, int>();
        var compression = new Dictionary<byte, int>();
        var idxFormat = new Dictionary<int, int>();
        var topology = new Dictionary<int, int>();
        var chanFormats = new Dictionary<int, int>();
        var chanDims = new Dictionary<string, int>();
        var streamCounts = new Dictionary<int, int>();
        var flagNibbles = new Dictionary<int, int>();

        int withGeom = 0, streamed = 0, inline = 0, emptyVerts = 0;
        int tileOk = 0, tileChecked = 0;
        int unionOk = 0, unionChecked = 0, vertexTileOk = 0, vertexTileChecked = 0;
        int idxDiv3Ok = 0, idxDiv3Checked = 0;
        int idxBoundsOk = 0, idxBoundsChecked = 0;
        int idxInSubRangeOk = 0;
        int strideOk = 0, strideChecked = 0;
        var strideSlop = new Dictionary<long, int>();
        int streamResolved = 0, streamBoundsOk = 0, streamSizeOk = 0, streamMissing = 0;
        int bboxChecked = 0, bbox1e6 = 0, bbox1e5 = 0, bbox1e4 = 0, bbox1e3 = 0, bboxWorseThan1e3 = 0;
        int bboxUndecodable = 0;
        double worstBbox = 0; string worstBboxWho = "";
        int posChanIsFloat3 = 0, posChanPresent = 0;
        int blendShaped = 0, skinned = 0, bakedConvex = 0, bakedTri = 0, nonZeroBaseVertex = 0;
        int compressedSeen = 0, compressedTriOk = 0, compressedVtxOk = 0, compressedSizesOk = 0;
        var cmBlockBytes = new Dictionary<long, int>();
        int emptyBlockSeen = 0, emptyBlockAgrees = 0;
        long totalMeshBytes = 0, totalVertices = 0, totalTriangles = 0;
        int bboxExact = 0;
        var exercised = new Dictionary<string, int>();
        var nibbleBySlot = new Dictionary<string, int>();
        var perFile = new List<(string f, int n, long bytes)>();
        var perFileBytes = new Dictionary<string, long>();
        var anomalies = new List<string>();
        var lenCache = new Dictionary<string, long>();

        foreach (var f in files)
        {
            var dir = Path.GetDirectoryName(f)!;
            byte[] b;
            try { b = File.ReadAllBytes(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            int inThisFile = 0; long bytesThisFile = 0;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 43) continue;
                total++; inThisFile++;
                totalMeshBytes += o.ByteSize; bytesThisFile += o.ByteSize;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var m = MeshParser.Parse(b, objStart, objEnd);
                if (m.Error != null)
                {
                    failReasons[m.Error] = failReasons.TryGetValue(m.Error, out var c) ? c + 1 : 1;
                    if (anomalies.Count < 25) anomalies.Add($"{Path.GetFileName(f)} pathId={o.PathId} \"{m.Name}\": parse error {m.Error}");
                    continue;
                }
                parsed++;
                long slop = objEnd - m.ParseEnd;
                endSlop[slop] = endSlop.TryGetValue(slop, out var c2) ? c2 + 1 : 1;
                if (slop == 0) exactEnd++;
                else if (anomalies.Count < 25) anomalies.Add($"{Path.GetFileName(f)} pathId={o.PathId} \"{m.Name}\": {slop} bytes unconsumed");

                compression[m.MeshCompression] = compression.TryGetValue(m.MeshCompression, out var c3) ? c3 + 1 : 1;
                cmBlockBytes[m.CompressedMeshBytes] = cmBlockBytes.TryGetValue(m.CompressedMeshBytes, out var cb) ? cb + 1 : 1;
                if (m.CompressedMeshEmpty)
                {
                    emptyBlockSeen++;
                    if (m.CompressedMeshBytes == MeshParser.EmptyCompressedMeshBytes) emptyBlockAgrees++;
                }
                idxFormat[m.IndexFormat] = idxFormat.TryGetValue(m.IndexFormat, out var c4) ? c4 + 1 : 1;
                foreach (var s in m.SubMeshes)
                {
                    topology[s.Topology] = topology.TryGetValue(s.Topology, out var c5) ? c5 + 1 : 1;
                    if (s.BaseVertex != 0) nonZeroBaseVertex++;
                }
                if (m.BlendShapeVertexCount > 0) blendShaped++;
                if (m.BindPoseCount > 0) skinned++;
                if (m.BakedConvexBytes > 0) bakedConvex++;
                if (m.BakedTriangleBytes > 0) bakedTri++;
                void Ex(string k, bool cond) { if (cond) exercised[k] = exercised.TryGetValue(k, out var ec) ? ec + 1 : 1; }
                Ex("m_Shapes.vertices non-empty", m.BlendShapeVertexCount > 0);
                Ex("m_Shapes.shapes non-empty", m.BlendShapeShapeCount > 0);
                Ex("m_Shapes.channels non-empty", m.BlendShapeChannelCount > 0);
                Ex("m_Shapes.fullWeights non-empty", m.BlendShapeWeightCount > 0);
                Ex("m_BindPose non-empty (64-byte stride exercised)", m.BindPoseCount > 0);
                Ex("m_BoneNameHashes non-empty", m.BoneNameHashCount > 0);
                Ex("m_BonesAABB non-empty (24-byte stride exercised)", m.BonesAabbCount > 0);
                Ex("m_VariableBoneCountWeights non-empty", m.VariableBoneWeightCount > 0);
                Ex("m_IndexFormat == 1 (32-bit indices)", m.IndexFormat == 1);
                Ex("a submesh with baseVertex != 0", m.SubMeshes.Any(s => s.BaseVertex != 0));
                Ex("a submesh with topology != 0", m.SubMeshes.Any(s => s.Topology != 0));
                Ex("m_BakedConvexCollisionMesh non-empty", m.BakedConvexBytes > 0);
                Ex("m_BakedTriangleCollisionMesh non-empty", m.BakedTriangleBytes > 0);
                Ex("m_CompressedMesh non-empty", !m.CompressedMeshEmpty);
                Ex("m_StreamData.path non-empty", m.Streamed);
                Ex("more than one vertex stream", m.Channels.Count(c => c.Dimension > 0) > 0 && m.Channels.Where(c => c.Dimension > 0).Select(c => c.Stream).Distinct().Count() > 1);
                int nStreams = 0;
                foreach (var ch in m.Channels)
                {
                    if (ch.Dimension == 0) continue;
                    chanFormats[ch.Format] = chanFormats.TryGetValue(ch.Format, out var c6) ? c6 + 1 : 1;
                    flagNibbles[ch.FlagsNibble] = flagNibbles.TryGetValue(ch.FlagsNibble, out var c7) ? c7 + 1 : 1;
                    if (ch.FlagsNibble != 0)
                    {
                        string nk = $"{ChannelName(m.Channels.IndexOf(ch))} nibble={ch.FlagsNibble} stream={ch.Stream} streamed={m.Streamed}";
                        nibbleBySlot[nk] = nibbleBySlot.TryGetValue(nk, out var c11) ? c11 + 1 : 1;
                    }
                    nStreams = Math.Max(nStreams, ch.Stream + 1);
                }
                for (int ci = 0; ci < m.Channels.Count; ci++)
                {
                    var ch = m.Channels[ci];
                    if (ch.Dimension == 0) continue;
                    string key = $"{ChannelName(ci)}:{FormatName(ch.Format)}x{ch.Dimension}";
                    chanDims[key] = chanDims.TryGetValue(key, out var c8) ? c8 + 1 : 1;
                }
                streamCounts[nStreams] = streamCounts.TryGetValue(nStreams, out var c9) ? c9 + 1 : 1;
                if (m.Channels.Count > 0 && m.Channels[0].Dimension > 0)
                {
                    posChanPresent++;
                    if (m.Channels[0].Format == 0 && m.Channels[0].Dimension == 3) posChanIsFloat3++;
                }

                if (m.VertexCount == 0) { emptyVerts++; }
                else
                {
                    withGeom++;
                    totalVertices += m.VertexCount;
                    if (m.Streamed) streamed++; else inline++;
                }

                // --- compressed meshes take a different route entirely: no m_VertexData, no index buffer
                if (m.MeshCompression != 0 || !m.CompressedMeshEmpty)
                {
                    compressedSeen++;
                    long idxSum = m.SubMeshes.Sum(s => (long)s.IndexCount);
                    long vtxSum = m.SubMeshes.Sum(s => (long)s.VertexCount);
                    bool tri = m.Packed[9].NumItems == idxSum;
                    bool vtx = m.Packed[0].NumItems == 3 * vtxSum;
                    bool sizes = true;
                    foreach (var pv in m.Packed)
                        if (pv.DataBytes != (int)(((long)pv.NumItems * pv.BitSize + 7) / 8)) sizes = false;
                    if (tri) compressedTriOk++;
                    if (vtx) compressedVtxOk++;
                    if (sizes) compressedSizesOk++;
                    Console.Error.WriteLine($"[compressed] {Path.GetFileName(f)} pathId={o.PathId} \"{m.Name}\" " +
                                            $"compression={m.MeshCompression} block={m.CompressedMeshBytes} uvInfo={m.UVInfo} " +
                                            $"triMatch={tri} vtxMatch={vtx} sizesMatch={sizes}");
                }

                // --- submesh tiling of the index buffer
                int isz = m.IndexFormat == 0 ? 2 : 4;
                if (m.SubMeshes.Count > 0 && m.IndexBufferBytes > 0)
                {
                    tileChecked++;
                    var sorted = m.SubMeshes.OrderBy(s => s.FirstByte).ToList();
                    long cursor = 0; bool ok = true;
                    foreach (var s in sorted)
                    {
                        if (s.FirstByte != cursor) { ok = false; break; }
                        cursor += (long)s.IndexCount * isz;
                    }
                    if (ok && cursor != m.IndexBufferBytes) ok = false;
                    if (ok) tileOk++;
                    else if (anomalies.Count < 25)
                        anomalies.Add($"{Path.GetFileName(f)} pathId={o.PathId} \"{m.Name}\": submeshes do not tile index buffer " +
                                      $"(buffer={m.IndexBufferBytes} bytes, idxSize={isz}, submeshes={m.SubMeshes.Count})");
                }

                // --- the submesh RECORD is validated by its own contents, not just by byte count: the
                //     union of the per-submesh AABBs must reproduce m_LocalAABB, and the submesh vertex
                //     ranges must cover [0, m_VertexCount) without gaps. Both would break immediately if
                //     the 48-byte record's field order were wrong.
                if (m.SubMeshes.Count > 0)
                {
                    unionChecked++;
                    var umn = new float[3] { float.MaxValue, float.MaxValue, float.MaxValue };
                    var umx = new float[3] { float.MinValue, float.MinValue, float.MinValue };
                    foreach (var s in m.SubMeshes)
                        for (int k = 0; k < 3; k++)
                        {
                            umn[k] = Math.Min(umn[k], s.Center[k] - s.Extent[k]);
                            umx[k] = Math.Max(umx[k], s.Center[k] + s.Extent[k]);
                        }
                    double diag = 0, worst = 0;
                    for (int k = 0; k < 3; k++)
                    {
                        diag += (double)(umx[k] - umn[k]) * (umx[k] - umn[k]);
                        worst = Math.Max(worst, Math.Abs((umn[k] + umx[k]) * 0.5 - m.LocalCenter[k]));
                        worst = Math.Max(worst, Math.Abs((umx[k] - umn[k]) * 0.5 - m.LocalExtent[k]));
                    }
                    double urel = worst / Math.Max(Math.Sqrt(diag), 1e-6);
                    if (urel <= 1e-5) unionOk++;
                    else if (anomalies.Count < 25) anomalies.Add($"{Path.GetFileName(f)} \"{m.Name}\": submesh AABB union misses m_LocalAABB by rel {urel:E2}");

                    if (m.VertexCount > 0)
                    {
                        vertexTileChecked++;
                        var bySub = m.SubMeshes.OrderBy(s => s.FirstVertex).ToList();
                        long hi = 0; bool covered = true;
                        foreach (var s in bySub)
                        {
                            if (s.FirstVertex > hi) { covered = false; break; }   // gap
                            hi = Math.Max(hi, (long)s.FirstVertex + s.VertexCount);
                        }
                        if (covered && hi == m.VertexCount) vertexTileOk++;
                        else if (anomalies.Count < 25) anomalies.Add($"{Path.GetFileName(f)} \"{m.Name}\": submesh vertex ranges cover {hi} of {m.VertexCount}");
                    }
                }

                // --- triangle-count divisibility, index bounds
                bool allDiv3 = true;
                foreach (var s in m.SubMeshes) if (s.Topology == 0 && s.IndexCount % 3 != 0) allDiv3 = false;
                if (m.SubMeshes.Count > 0) { idxDiv3Checked++; if (allDiv3) idxDiv3Ok++; else if (anomalies.Count < 25) anomalies.Add($"{Path.GetFileName(f)} \"{m.Name}\": triangle submesh indexCount not divisible by 3"); }
                foreach (var s in m.SubMeshes) if (s.Topology == 0) totalTriangles += s.IndexCount / 3;

                if (m.IndexBufferBytes > 0 && m.IndexBufferAt >= 0 && m.VertexCount > 0)
                {
                    idxBoundsChecked++;
                    bool inBounds = true, inSubRange = true;
                    foreach (var s in m.SubMeshes)
                    {
                        long at = m.IndexBufferAt + s.FirstByte;
                        for (uint i = 0; i < s.IndexCount; i++)
                        {
                            long at2 = at + (long)i * isz;
                            if (at2 + isz > m.IndexBufferAt + m.IndexBufferBytes) { inBounds = false; break; }
                            long v = ReadIndex(b, at2, m.IndexFormat);
                            if (v >= m.VertexCount) { inBounds = false; break; }
                            if (v < s.FirstVertex || v >= (long)s.FirstVertex + s.VertexCount) inSubRange = false;
                        }
                        if (!inBounds) break;
                    }
                    if (inBounds) idxBoundsOk++;
                    else if (anomalies.Count < 25)
                        anomalies.Add($"{Path.GetFileName(f)} pathId={o.PathId} \"{m.Name}\": index out of [0,{m.VertexCount})");
                    if (inBounds && inSubRange) idxInSubRangeOk++;
                }

                // --- vertexCount x stride arithmetic against the stored vertex block
                if (m.VertexCount > 0)
                {
                    var (_, _, end, okS) = Streams(m);
                    long have = m.Streamed ? m.StreamSize : m.VertexDataBytes;
                    if (okS)
                    {
                        strideChecked++;
                        long d = have - end;
                        strideSlop[d] = strideSlop.TryGetValue(d, out var c10) ? c10 + 1 : 1;
                        if (d == 0) strideOk++;
                        else if (anomalies.Count < 25)
                            anomalies.Add($"{Path.GetFileName(f)} pathId={o.PathId} \"{m.Name}\": vertex block {have} bytes, " +
                                          $"stride arithmetic predicts {end} (diff {d})");
                    }
                }

                // --- .resS resolution for streamed meshes (doc 14 §7.4's mechanism)
                if (m.Streamed)
                {
                    var sf = Path.Combine(dir, m.StreamPath);
                    if (!lenCache.TryGetValue(sf, out var len)) { len = File.Exists(sf) ? new FileInfo(sf).Length : -1; lenCache[sf] = len; }
                    if (len < 0) { streamMissing++; if (anomalies.Count < 25) anomalies.Add($"{Path.GetFileName(f)} \"{m.Name}\": missing stream {m.StreamPath}"); }
                    else
                    {
                        streamResolved++;
                        if (m.StreamOffset + m.StreamSize <= len) streamBoundsOk++;
                        var (_, _, end, okS) = Streams(m);
                        if (okS && m.StreamSize == end) streamSizeOk++;
                    }
                }

                // --- the bbox oracle
                if (bboxOracle && (m.VertexCount > 0 || !m.CompressedMeshEmpty))
                {
                    var vb = GetVertexBytes(m, b, dir, lenCache);
                    if (vb == null) { bboxUndecodable++; }
                    else
                    {
                        double rel = BboxFit(m, vb, out _, out _);
                        if (rel < 0) bboxUndecodable++;
                        else
                        {
                            bboxChecked++;
                            if (rel == 0) bboxExact++;
                            if (rel <= 1e-6) bbox1e6++;
                            if (rel <= 1e-5) bbox1e5++;
                            if (rel <= 1e-4) bbox1e4++;
                            if (rel <= 1e-3) bbox1e3++; else bboxWorseThan1e3++;
                            if (rel > worstBbox) { worstBbox = rel; worstBboxWho = $"{Path.GetFileName(f)} \"{m.Name}\""; }
                        }
                    }
                }
            }
            if (inThisFile > 0) perFile.Add((Path.GetFileName(f), inThisFile, bytesThisFile));
        }

        Console.WriteLine($"Mesh objects (classId 43) found      : {total}  ({totalMeshBytes:N0} bytes)");
        Console.WriteLine($"  parsed without a structural error  : {parsed} of {total}");
        Console.WriteLine($"  parse ends EXACTLY on objEnd       : {exactEnd} of {total}");
        if (failReasons.Count > 0)
        {
            Console.WriteLine("  parse failure reasons:");
            foreach (var kv in failReasons.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key} x{kv.Value}");
        }
        Console.WriteLine("  objEnd - parseEnd histogram (0 = exact):");
        foreach (var kv in endSlop.OrderByDescending(x => x.Value).Take(8)) Console.WriteLine($"     slop={kv.Key,-6} x{kv.Value}");

        Console.WriteLine($"\nm_MeshCompression histogram (0 = plain vertex arrays):");
        foreach (var kv in compression.OrderBy(x => x.Key)) Console.WriteLine($"     {kv.Key} x{kv.Value}");
        Console.WriteLine($"m_CompressedMesh serialized block size histogram:");
        foreach (var kv in cmBlockBytes.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key} bytes x{kv.Value}");
        Console.WriteLine($"  empty-block size from the STRUCTURAL walk == {MeshParser.EmptyCompressedMeshBytes}, " +
                          $"the size measured independently by `meshgap` : " +
                          $"{emptyBlockAgrees} of {emptyBlockSeen}");
        Console.WriteLine($"compressed meshes (m_MeshCompression != 0 or a non-empty packed vector) : {compressedSeen} of {parsed}");
        if (compressedSeen > 0)
        {
            Console.WriteLine($"     packed Triangles.numItems == sum of submesh indexCount : {compressedTriOk} of {compressedSeen}");
            Console.WriteLine($"     packed Vertices.numItems  == 3 x sum of submesh vertexCount : {compressedVtxOk} of {compressedSeen}");
            Console.WriteLine($"     every vector: dataBytes == ceil(numItems * bitSize / 8) : {compressedSizesOk} of {compressedSeen}");
        }
        Console.WriteLine($"m_IndexFormat histogram (0 = UInt16, 1 = UInt32):");
        foreach (var kv in idxFormat.OrderBy(x => x.Key)) Console.WriteLine($"     {kv.Key} x{kv.Value}");
        Console.WriteLine($"submesh topology histogram (0 = Triangles):");
        foreach (var kv in topology.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key} x{kv.Value}");
        Console.WriteLine($"vertex streams per mesh histogram:");
        foreach (var kv in streamCounts.OrderBy(x => x.Key)) Console.WriteLine($"     {kv.Key} x{kv.Value}");
        Console.WriteLine($"channel format histogram (VertexAttributeFormat):");
        foreach (var kv in chanFormats.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key} ({FormatName(kv.Key)}) x{kv.Value}");
        Console.WriteLine($"channel dimension-byte high nibble histogram (0 = no flags):");
        foreach (var kv in flagNibbles.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key} x{kv.Value}");
        if (nibbleBySlot.Count > 0)
        {
            Console.WriteLine($"  where the non-zero high nibbles occur:");
            foreach (var kv in nibbleBySlot.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key,-56} x{kv.Value}");
        }
        Console.WriteLine($"channel slot -> format x dimension (all occurrences):");
        foreach (var kv in chanDims.OrderByDescending(x => x.Value)) Console.WriteLine($"     {kv.Key,-28} x{kv.Value}");

        Console.WriteLine($"\nmeshes with m_VertexCount > 0        : {withGeom} of {parsed}  (empty: {emptyVerts})");
        Console.WriteLine($"  vertex block streamed to .resS     : {streamed} of {withGeom}");
        Console.WriteLine($"  vertex block inline in the .assets : {inline} of {withGeom}");
        Console.WriteLine($"  channel[0] (Position) present      : {posChanPresent} of {parsed}, of which Float32x3: {posChanIsFloat3}");
        Console.WriteLine($"  total vertices / triangles         : {totalVertices:N0} / {totalTriangles:N0}");
        Console.WriteLine($"  blend-shaped / skinned             : {blendShaped} / {skinned}");
        Console.WriteLine($"  baked convex / triangle collision  : {bakedConvex} / {bakedTri}");
        Console.WriteLine($"  submeshes with baseVertex != 0     : {nonZeroBaseVertex}");

        Console.WriteLine($"\nunion of submesh AABBs reproduces m_LocalAABB : {unionOk} of {unionChecked}");
        Console.WriteLine($"submesh vertex ranges cover [0, m_VertexCount) : {vertexTileOk} of {vertexTileChecked}");
        Console.WriteLine($"submeshes tile the index buffer exactly : {tileOk} of {tileChecked}");
        Console.WriteLine($"triangle-topology indexCount % 3 == 0   : {idxDiv3Ok} of {idxDiv3Checked}");
        Console.WriteLine($"every index < m_VertexCount             : {idxBoundsOk} of {idxBoundsChecked}");
        Console.WriteLine($"  ... and inside its own submesh's [firstVertex, +vertexCount) : {idxInSubRangeOk} of {idxBoundsChecked}");
        Console.WriteLine($"vertexCount x stride == vertex block     : {strideOk} of {strideChecked}");
        Console.WriteLine("  (blockBytes - predicted) histogram:");
        foreach (var kv in strideSlop.OrderByDescending(x => x.Value).Take(8)) Console.WriteLine($"     diff={kv.Key,-8} x{kv.Value}");

        Console.WriteLine($"\nstreamed meshes, stream file exists     : {streamResolved} of {streamResolved + streamMissing}");
        Console.WriteLine($"  offset + size within the stream file  : {streamBoundsOk} of {streamResolved}");
        Console.WriteLine($"  size == vertexCount x stride          : {streamSizeOk} of {streamResolved}");

        if (bboxOracle)
        {
            Console.WriteLine($"\nm_LocalAABB oracle (decoded positions vs. stored box), relative to bbox diagonal:");
            Console.WriteLine($"  meshes with decodable positions      : {bboxChecked} (undecodable: {bboxUndecodable})");
            Console.WriteLine($"  rel. error EXACTLY 0 (bit-identical) : {bboxExact} of {bboxChecked}");
            Console.WriteLine($"  rel. error <= 1e-6                   : {bbox1e6} of {bboxChecked}");
            Console.WriteLine($"  rel. error <= 1e-5                   : {bbox1e5} of {bboxChecked}");
            Console.WriteLine($"  rel. error <= 1e-4                   : {bbox1e4} of {bboxChecked}");
            Console.WriteLine($"  rel. error <= 1e-3                   : {bbox1e3} of {bboxChecked}");
            Console.WriteLine($"  rel. error >  1e-3                   : {bboxWorseThan1e3}");
            Console.WriteLine($"  worst observed                       : {worstBbox:E3}  {worstBboxWho}");
        }

        Console.WriteLine($"\nlayout sections EXERCISED with non-empty content (out of {parsed} meshes) --");
        Console.WriteLine("anything absent below is confirmed in position by exact consumption but never carried data here:");
        foreach (var k in new[] {
            "m_Shapes.vertices non-empty","m_Shapes.shapes non-empty","m_Shapes.channels non-empty","m_Shapes.fullWeights non-empty",
            "m_BindPose non-empty (64-byte stride exercised)","m_BoneNameHashes non-empty","m_BonesAABB non-empty (24-byte stride exercised)",
            "m_VariableBoneCountWeights non-empty","m_IndexFormat == 1 (32-bit indices)","a submesh with baseVertex != 0",
            "a submesh with topology != 0","m_BakedConvexCollisionMesh non-empty","m_BakedTriangleCollisionMesh non-empty",
            "m_CompressedMesh non-empty","m_StreamData.path non-empty","more than one vertex stream" })
            Console.WriteLine($"     {k,-50} {(exercised.TryGetValue(k, out var ev) ? ev : 0)}");

        if (anomalies.Count > 0)
        {
            Console.WriteLine($"\nfirst {anomalies.Count} anomalies:");
            foreach (var a in anomalies) Console.WriteLine("   " + a);
        }
        Console.WriteLine("\nMesh objects per file:");
        foreach (var (fn, n, by) in perFile.OrderByDescending(x => x.n)) Console.WriteLine($"   {fn,-30} {n,-6} {by,12:N0} bytes");
    }

    // ---------------------------------------------------------------- meshone (named meshes)

    public static void RunOne(string[] files, string which, string nameFilter)
    {
        var f = files.FirstOrDefault(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        if (f == null) { Console.Error.WriteLine($"no such file in corpus: {which}"); return; }
        var dir = Path.GetDirectoryName(f)!;
        var b = File.ReadAllBytes(f);
        var pf = SerializedFileParser.Parse(b);
        if (pf.Error != null) { Console.Error.WriteLine("parse error: " + pf.Error); return; }
        var lenCache = new Dictionary<string, long>();
        int hits = 0;
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 43) continue;
            long objStart = pf.H.DataOffset + o.ByteOffset, objEnd = objStart + o.ByteSize;
            var probe = MeshParser.Parse(b, objStart, objEnd);
            if (nameFilter.Length > 0 && !probe.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase)) continue;
            hits++;
            Console.WriteLine($"=== pathId={o.PathId} byteSize={o.ByteSize} objStart={objStart} \"{probe.Name}\" ===");
            var m = MeshParser.Parse(b, objStart, objEnd, verbose: true);
            if (m.Error != null) { Console.WriteLine($"   ERROR {m.Error}"); continue; }
            long tris = m.SubMeshes.Where(s => s.Topology == 0).Sum(s => (long)s.IndexCount / 3);
            var (strides, offsets, end, okS) = Streams(m);
            long have = m.Streamed ? m.StreamSize : m.VertexDataBytes;
            Console.WriteLine($"   consumed {m.ParseEnd - objStart} of {o.ByteSize} bytes (slop {objEnd - m.ParseEnd})");
            Console.WriteLine($"   vertices={m.VertexCount} triangles={tris} submeshes={m.SubMeshes.Count} " +
                              $"strides=[{string.Join(",", strides)}] predictedBlock={end} storedBlock={have} match={(okS && end == have)}");
            var vb = GetVertexBytes(m, b, dir, lenCache);
            if (vb == null) { Console.WriteLine("   vertex bytes unavailable"); continue; }
            double rel = BboxFit(m, vb, out var dc, out var de);
            Console.WriteLine($"   stored  AABB center=({m.LocalCenter[0]}, {m.LocalCenter[1]}, {m.LocalCenter[2]}) " +
                              $"extent=({m.LocalExtent[0]}, {m.LocalExtent[1]}, {m.LocalExtent[2]})");
            Console.WriteLine($"   decoded AABB center=({dc[0]}, {dc[1]}, {dc[2]}) extent=({de[0]}, {de[1]}, {de[2]})");
            Console.WriteLine($"   bbox relative error = {rel:E3}");
        }
        Console.WriteLine($"\nMesh objects in {which} matching \"{nameFilter}\": {hits}");
    }
}
