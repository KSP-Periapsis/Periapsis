// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Decoded vertex channel data for one slot (docs/20 §5).
/// </summary>
public sealed class SceneMeshChannelData
{
    /// <summary>Channel slot index (0=Position, 1=Normal, etc.).</summary>
    public int Slot { get; init; }

    /// <summary>Decoded float values, interleaved by component count.</summary>
    public float[] Values { get; init; } = Array.Empty<float>();

    /// <summary>Component count per vertex (from dimension low nibble).</summary>
    public int ComponentCount { get; init; }

    /// <summary>Format (0=Float32, 1=Float16, 2=UNorm8, 10=UInt32).</summary>
    public byte Format { get; init; }
}

/// <summary>
/// Decoded index buffer for one submesh (docs/20 §4).
/// </summary>
public sealed class SceneMeshSubmeshIndices
{
    public int SubmeshIndex { get; init; }
    public int[] Indices { get; init; } = Array.Empty<int>();
    public uint FirstVertex { get; init; }
    public uint VertexCount { get; init; }
}

/// <summary>
/// Decoded mesh geometry: per-channel vertex arrays and per-submesh index arrays.
/// This is the decode layer on top of <see cref="SceneMesh"/>'s structural parse.
/// </summary>
public sealed class SceneMeshGeometry
{
    public string Name { get; init; } = "";
    public uint VertexCount { get; init; }

    /// <summary>Decoded vertex channels, keyed by slot index.</summary>
    public IReadOnlyDictionary<int, SceneMeshChannelData> Channels { get; init; } = new Dictionary<int, SceneMeshChannelData>();

    /// <summary>Per-submesh index arrays.</summary>
    public IReadOnlyList<SceneMeshSubmeshIndices> SubmeshIndices { get; init; } = Array.Empty<SceneMeshSubmeshIndices>();

    /// <summary>The mesh's stored local AABB (docs/20 §7).</summary>
    public SceneAABB LocalAABB { get; init; }

    /// <summary>
    /// Decode geometry from a structurally-parsed mesh and its raw object bytes.
    /// For streamed meshes, pass the pre-read vertex block via <paramref name="streamedVertexData"/>.
    /// </summary>
    public static SceneMeshGeometry Decode(SceneMesh mesh, byte[] objectBytes, byte[]? streamedVertexData = null)
    {
        Guard.ThrowIfNull(mesh);
        Guard.ThrowIfNull(objectBytes);

        var channels = new Dictionary<int, SceneMeshChannelData>();

        // Decode vertex channels if we have vertex data
        if (mesh.VertexData.VertexCount > 0 && mesh.VertexData.Channels.Count > 0)
        {
            byte[] vertexBlock;
            int vertexBlockBase;

            if (mesh.StreamData.Path.Length > 0)
            {
                // Streamed: vertex data is in an external .resS file
                vertexBlock = streamedVertexData ?? Array.Empty<byte>();
                vertexBlockBase = 0;
            }
            else
            {
                // Inline: vertex data is in m_VertexData
                vertexBlock = mesh.VertexData.Data;
                vertexBlockBase = 0;
            }

            if (vertexBlock.Length > 0)
            {
                // Compute stream strides and offsets (docs/20 §5)
                int maxStream = 0;
                foreach (var ch in mesh.VertexData.Channels)
                    if (ch.Dimension > 0 && ch.Stream > maxStream)
                        maxStream = ch.Stream;

                var streamStrides = new int[maxStream + 1];
                var streamOffsets = new long[maxStream + 1];

                for (int s = 0; s <= maxStream; s++)
                {
                    int stride = 0;
                    foreach (var ch in mesh.VertexData.Channels)
                    {
                        if (ch.Stream != s || ch.Dimension == 0) continue;
                        stride += ch.Dimension * FormatSize(ch.Format);
                    }
                    streamStrides[s] = stride;
                }

                // Compute stream offsets with 16-byte alignment between streams
                long offset = 0;
                for (int s = 0; s <= maxStream; s++)
                {
                    streamOffsets[s] = offset;
                    offset += (long)mesh.VertexData.VertexCount * streamStrides[s];
                    // Align to 16 bytes for the next stream (but not after the last)
                    if (s < maxStream)
                        offset = (offset + 15) & ~15L;
                }

                // Decode each channel
                for (int slot = 0; slot < mesh.VertexData.Channels.Count; slot++)
                {
                    var ch = mesh.VertexData.Channels[slot];
                    if (ch.Dimension == 0) continue;

                    int stride = streamStrides[ch.Stream];
                    if (stride == 0) continue;

                    long baseOffset = streamOffsets[ch.Stream] + ch.Offset;
                    int componentCount = ch.Dimension;
                    int formatSize = FormatSize(ch.Format);
                    int vertexStride = stride;

                    var values = new float[mesh.VertexData.VertexCount * componentCount];

                    for (uint v = 0; v < mesh.VertexData.VertexCount; v++)
                    {
                        int vertexStart = (int)(vertexBlockBase + baseOffset + (long)v * vertexStride);

                        for (int c = 0; c < componentCount; c++)
                        {
                            int byteOffset = vertexStart + c * formatSize;
                            if (byteOffset + formatSize > vertexBlock.Length) break;

                            values[v * componentCount + c] = ReadFormat(vertexBlock, byteOffset, ch.Format);
                        }
                    }

                    channels[slot] = new SceneMeshChannelData
                    {
                        Slot = slot,
                        Values = values,
                        ComponentCount = componentCount,
                        Format = ch.Format,
                    };
                }
            }
        }

        // Decode index buffer
        var submeshIndices = new List<SceneMeshSubmeshIndices>();
        int indexWidth = mesh.IndexFormat == 0 ? 2 : 4;

        foreach (var sub in mesh.SubMeshes)
        {
            var indices = new int[sub.IndexCount];
            for (uint i = 0; i < sub.IndexCount; i++)
            {
                int byteOffset = (int)(sub.FirstByte + (long)i * indexWidth);
                if (byteOffset + indexWidth > mesh.IndexBuffer.Length) break;

                if (mesh.IndexFormat == 0)
                    indices[i] = BitConverter.ToUInt16(mesh.IndexBuffer, byteOffset);
                else
                    indices[i] = (int)BitConverter.ToUInt32(mesh.IndexBuffer, byteOffset);
            }

            submeshIndices.Add(new SceneMeshSubmeshIndices
            {
                SubmeshIndex = submeshIndices.Count,
                Indices = indices,
                FirstVertex = sub.FirstVertex,
                VertexCount = sub.VertexCount,
            });
        }

        return new SceneMeshGeometry
        {
            Name = mesh.Name,
            VertexCount = mesh.VertexData.VertexCount,
            Channels = channels,
            SubmeshIndices = submeshIndices,
            LocalAABB = mesh.LocalAABB,
        };
    }

    /// <summary>
    /// Compute the decoded AABB from position data and compare against the stored m_LocalAABB.
    /// Returns the relative error (max component deviation / bbox diagonal), or -1 if positions
    /// cannot be decoded.
    /// </summary>
    public double ComputeAABBError(out float[] decodedCenter, out float[] decodedExtent)
    {
        decodedCenter = new float[3];
        decodedExtent = new float[3];

        if (!Channels.TryGetValue(0, out var posChannel) || posChannel.ComponentCount < 3)
            return -1;

        if (posChannel.Format != 0) // Only Float32 positions decoded here
            return -1;

        uint vertCount = VertexCount;
        if (vertCount == 0 || posChannel.Values.Length < vertCount * 3)
            return -1;

        var min = new float[] { float.MaxValue, float.MaxValue, float.MaxValue };
        var max = new float[] { float.MinValue, float.MinValue, float.MinValue };

        for (uint i = 0; i < vertCount; i++)
        {
            for (int k = 0; k < 3; k++)
            {
                float v = posChannel.Values[i * 3 + k];
                if (float.IsNaN(v) || float.IsInfinity(v))
                    return -1;
                if (v < min[k]) min[k] = v;
                if (v > max[k]) max[k] = v;
            }
        }

        double diag = 0, worst = 0;
        for (int k = 0; k < 3; k++)
        {
            decodedCenter[k] = (min[k] + max[k]) * 0.5f;
            decodedExtent[k] = (max[k] - min[k]) * 0.5f;
            diag += (double)(max[k] - min[k]) * (max[k] - min[k]);
            worst = System.Math.Max(worst, System.Math.Abs((double)decodedCenter[k] - LocalAABB.CenterX * (k == 0 ? 1 : 0)
                - LocalAABB.CenterY * (k == 1 ? 1 : 0) - LocalAABB.CenterZ * (k == 2 ? 1 : 0)));
            worst = System.Math.Max(worst, System.Math.Abs((double)decodedExtent[k] - LocalAABB.ExtentX * (k == 0 ? 1 : 0)
                - LocalAABB.ExtentY * (k == 1 ? 1 : 0) - LocalAABB.ExtentZ * (k == 2 ? 1 : 0)));
        }

        // Recompute worst properly
        worst = 0;
        float[] storedCenter = { LocalAABB.CenterX, LocalAABB.CenterY, LocalAABB.CenterZ };
        float[] storedExtent = { LocalAABB.ExtentX, LocalAABB.ExtentY, LocalAABB.ExtentZ };
        for (int k = 0; k < 3; k++)
        {
            worst = System.Math.Max(worst, System.Math.Abs((double)decodedCenter[k] - storedCenter[k]));
            worst = System.Math.Max(worst, System.Math.Abs((double)decodedExtent[k] - storedExtent[k]));
        }

        diag = System.Math.Sqrt(diag);
        return worst / System.Math.Max(diag, 1e-6);
    }

    /// <summary>Element size in bytes for a vertex format (docs/20 §5).</summary>
    public static int FormatSize(byte format) => format switch
    {
        0 => 4,  // Float32
        1 => 2,  // Float16
        2 => 1,  // UNorm8
        3 => 1,  // SNorm8
        4 => 2,  // UNorm16
        5 => 2,  // SNorm16
        6 => 1,  // UInt8
        7 => 1,  // SInt8
        8 => 2,  // UInt16
        9 => 2,  // SInt16
        10 => 4, // UInt32
        11 => 4, // SInt32
        _ => -1,
    };

    /// <summary>Read one component value from the vertex block.</summary>
    private static float ReadFormat(byte[] data, int offset, byte format)
    {
        switch (format)
        {
            case 0: // Float32
                return BitConverter.ToSingle(data, offset);
            case 1: // Float16
                return HalfFloat.ToSingle(data, offset);
            case 2: // UNorm8
                return data[offset] / 255f;
            case 10: // UInt32
                return BitConverter.ToUInt32(data, offset);
            default:
                return 0; // Unsupported format
        }
    }

    /// <summary>
    /// Convert to the neutral MeshData DTO (data/Model/ModelExtract.cs).
    /// Reports dropped channels (TexCoord2+ and BlendWeight/BlendIndices) via the return value.
    /// </summary>
    public Periapsis.Data.Model.MeshData ToMeshData(out string[] droppedChannels)
    {
        var dropped = new List<string>();

        // Repack a channel to the component count MeshData's consumers assume.
        //
        // A channel's stored dimension is not always the natural one: level12's combined interior
        // mesh stores NORMALS with dimension 4, so handing the raw buffer back gave 17,022 vertices
        // and 22,696 normals — every normal after the first misaligned, many of them zero-length.
        // That renders as a hard patchwork of lit and unlit faces, which is what it looked like.
        //
        // Extra components are dropped and missing ones left at zero, per vertex, so the returned
        // array is always exactly vertexCount * expected long.
        float[]? GetChannel(int slot, int expected)
        {
            if (!Channels.TryGetValue(slot, out var ch) || ch.Values.Length == 0)
                return null;

            var stored = ch.ComponentCount;
            if (stored <= 0) return null;
            if (stored == expected) return ch.Values;

            var vertexCount = ch.Values.Length / stored;
            var repacked = new float[vertexCount * expected];
            var copy = System.Math.Min(stored, expected);

            for (int v = 0; v < vertexCount; v++)
                for (int c = 0; c < copy; c++)
                    repacked[v * expected + c] = ch.Values[v * stored + c];

            return repacked;
        }

        for (int slot = 6; slot <= 13; slot++)
        {
            if (Channels.TryGetValue(slot, out var ch) && ch.Values.Length > 0)
            {
                string name = slot switch
                {
                    6 => "TexCoord2", 7 => "TexCoord3", 8 => "TexCoord4",
                    9 => "TexCoord5", 10 => "TexCoord6", 11 => "TexCoord7",
                    12 => "BlendWeight", 13 => "BlendIndices",
                    _ => $"slot{slot}",
                };
                dropped.Add(name);
            }
        }

        droppedChannels = dropped.ToArray();

        var submeshes = new List<Periapsis.Data.Model.SubmeshData>();
        foreach (var sub in SubmeshIndices)
            submeshes.Add(new Periapsis.Data.Model.SubmeshData(sub.Indices));

        return new Periapsis.Data.Model.MeshData(
            positions: GetChannel(0, 3) ?? Array.Empty<float>(),
            submeshes: submeshes,
            normals: GetChannel(1, 3),
            tangents: GetChannel(2, 4),
            uv0: GetChannel(4, 2),
            uv1: GetChannel(5, 2),
            name: Name,
            colors: GetChannel(3, 4));
    }
}
