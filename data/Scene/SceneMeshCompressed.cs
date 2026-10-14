// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Packed vector from the compressed mesh block (docs/20 §8.3).
/// </summary>
public sealed class ScenePackedVector
{
    public uint NumItems { get; init; }
    public float Range { get; init; }
    public float Start { get; init; }
    public byte[] Data { get; init; } = Array.Empty<byte>();
    public int BitSize { get; init; }
    public bool IsFloat { get; init; }
}

/// <summary>
/// Decodes compressed mesh data (docs/20 §8.3).
/// Bit-packed LSB-first, dequantised as start + range × raw / (2^bitSize − 1).
/// </summary>
public static class SceneMeshCompressed
{
    /// <summary>
    /// Parse the compressed mesh block into packed vectors (docs/20 §8.3).
    /// Field order: 4 PFVs (Vertices, UV, Normals, Tangents), 3 PIVs (Weights, NormalSigns, TangentSigns),
    /// 1 PFV (FloatColors), 2 PIVs (BoneIndices, Triangles), then m_UVInfo.
    /// </summary>
    public static (List<ScenePackedVector> Vectors, uint UVInfo) ParseCompressedBlock(byte[] objectBytes, int blockStart, int blockSize)
    {
        var vectors = new List<ScenePackedVector>();
        var le = new LittleEndianReader(objectBytes, blockStart);

        // Field order from the probe: PFV×4, PIV×3, PFV×1, PIV×2
        // Indices:                    0     1     2     3     4     5     6     7     8     9
        // Names:                      Verts UV    Norm  Tang  Wt    NSgn  TSgn  FCol  BIdx  Tri
        bool[] isFloat = { true, true, true, true, false, false, false, true, false, false };

        for (int i = 0; i < 10; i++)
        {
            uint numItems = le.ReadUInt32();
            float range = 0, start = 0;
            if (isFloat[i])
            {
                range = le.ReadFloat();
                start = le.ReadFloat();
            }

            int dataSize = le.ReadInt32();
            byte[] data = dataSize > 0 ? le.ReadBytes(dataSize) : Array.Empty<byte>();
            le.Align4();

            int bitSize = le.ReadByte();
            le.Align4();

            vectors.Add(new ScenePackedVector
            {
                NumItems = numItems,
                Range = range,
                Start = start,
                Data = data,
                BitSize = bitSize,
                IsFloat = isFloat[i],
            });
        }

        uint uvInfo = le.ReadUInt32();
        return (vectors, uvInfo);
    }

    /// <summary>
    /// Read one bit-packed unsigned integer at the given index (LSB-first, docs/20 §8.3).
    /// </summary>
    public static uint ReadPackedUint(byte[] data, int bitSize, long index)
    {
        if (bitSize == 0) return 0;

        long bitPos = (long)bitSize * index;
        long bytePos = bitPos / 8;
        int inByte = (int)(bitPos % 8);

        uint x = 0;
        int bits = 0;
        while (bits < bitSize)
        {
            if (bytePos >= data.Length) break;
            x |= (uint)((data[bytePos] >> inByte) << bits);
            int n = System.Math.Min(bitSize - bits, 8 - inByte);
            inByte += n;
            bits += n;
            if (inByte == 8) { bytePos++; inByte = 0; }
        }

        return bitSize >= 32 ? x : x & ((1u << bitSize) - 1u);
    }

    /// <summary>
    /// Dequantise a float from a packed vector: start + range × raw / (2^bitSize − 1).
    /// </summary>
    public static float DequantiseFloat(ScenePackedVector pv, long index)
    {
        if (pv.BitSize == 0 || pv.NumItems == 0) return 0;
        uint raw = ReadPackedUint(pv.Data, pv.BitSize, index);
        uint maxVal = (1u << pv.BitSize) - 1u;
        if (maxVal == 0) return pv.Start;
        return pv.Start + pv.Range * raw / maxVal;
    }

    /// <summary>
    /// Decode positions from a compressed mesh's Vertices packed vector.
    /// Returns interleaved xyz floats (vertexCount × 3).
    /// </summary>
    public static float[]? DecodeCompressedPositions(ScenePackedVector vertices)
    {
        if (vertices.NumItems == 0 || vertices.NumItems % 3 != 0 || vertices.BitSize == 0)
            return null;

        long vertexCount = vertices.NumItems / 3;
        var positions = new float[vertexCount * 3];

        for (long i = 0; i < vertexCount * 3; i++)
            positions[i] = DequantiseFloat(vertices, i);

        return positions;
    }

    /// <summary>
    /// Decode indices from a compressed mesh's Triangles packed vector.
    /// </summary>
    public static int[]? DecodeCompressedIndices(ScenePackedVector triangles)
    {
        if (triangles.NumItems == 0 || triangles.BitSize == 0)
            return null;

        var indices = new int[triangles.NumItems];
        for (long i = 0; i < triangles.NumItems; i++)
            indices[i] = (int)ReadPackedUint(triangles.Data, triangles.BitSize, i);

        return indices;
    }

    /// <summary>
    /// Find the start of the compressed mesh block by re-walking the layout from the object start.
    /// </summary>
    public static int FindCompressedBlockStart(byte[] objBytes)
    {
        var le = new LittleEndianReader(objBytes, 0);
        int limit = objBytes.Length;

        le.ReadAlignedString(limit);
        int subCount = le.ReadInt32(); le.Position += subCount * 48;
        int bsVert = le.ReadInt32(); le.Position += bsVert * 40;
        int bsShape = le.ReadInt32(); le.Position += bsShape * 12;
        int bsChan = le.ReadInt32();
        for (int i = 0; i < bsChan; i++) { le.ReadAlignedString(limit); le.Position += 12; }
        int bsWeight = le.ReadInt32(); le.Position += bsWeight * 4;
        int bpCount = le.ReadInt32(); le.Position += bpCount * 64;
        int bnhCount = le.ReadInt32(); le.Position += bnhCount * 4;
        le.Position += 4;
        int baCount = le.ReadInt32(); le.Position += baCount * 24;
        int vbcwCount = le.ReadInt32(); le.Position += vbcwCount * 4;
        le.Position += 4; le.Align4();
        le.Position += 4;
        int idxSize = le.ReadInt32(); le.Position += idxSize; le.Align4();
        le.Position += 4;
        int chanCount = le.ReadInt32(); le.Position += chanCount * 4;
        int vDataSize = le.ReadInt32(); le.Position += vDataSize; le.Align4();

        return le.Position;
    }
}
