// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Reads streamed vertex data from external .resS files (docs/20 §6, docs/14 §7.4).
/// When m_StreamData.path is non-empty, the vertex block lives in an external file
/// rather than inline in the .assets file.
/// </summary>
public static class SceneMeshStream
{
    /// <summary>
    /// Read streamed vertex data from a .resS file.
    /// </summary>
    /// <param name="assetsFilePath">Path to the .assets file containing the mesh.</param>
    /// <param name="streamData">The streaming info from the mesh.</param>
    /// <returns>The vertex block bytes, or null if the stream cannot be read.</returns>
    public static byte[]? ReadStreamedVertexData(string assetsFilePath, SceneStreamingInfo streamData)
    {
        if (string.IsNullOrEmpty(streamData.Path))
            return null;

        // Resolve the stream file path relative to the .assets file's directory
        string assetsDir = Path.GetDirectoryName(assetsFilePath) ?? "";
        string streamPath = Path.Combine(assetsDir, streamData.Path);

        if (!File.Exists(streamPath))
            return null;

        try
        {
            using var fs = new FileStream(streamPath, FileMode.Open, FileAccess.Read, FileShare.Read);

            // Bounds check
            if (streamData.Offset + streamData.Size > (ulong)fs.Length)
                return null;

            // Seek and read
            fs.Seek((long)streamData.Offset, SeekOrigin.Begin);
            var buffer = new byte[streamData.Size];
            int totalRead = 0;
            while (totalRead < buffer.Length)
            {
                int n = fs.Read(buffer, totalRead, buffer.Length - totalRead);
                if (n == 0) return null; // unexpected end of file
                totalRead += n;
            }

            return buffer;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Validate that a stream reference is resolvable (docs/20 §6).
    /// Checks: file exists, offset+size within file length, size matches predicted vertex block.
    /// </summary>
    public static (bool FileExists, bool BoundsOk, bool SizeMatches) ValidateStream(
        string assetsFilePath, SceneStreamingInfo streamData, long predictedVertexBlockSize)
    {
        if (string.IsNullOrEmpty(streamData.Path))
            return (false, false, false);

        string assetsDir = Path.GetDirectoryName(assetsFilePath) ?? "";
        string streamPath = Path.Combine(assetsDir, streamData.Path);

        bool fileExists = File.Exists(streamPath);
        if (!fileExists)
            return (false, false, false);

        long fileLength = new FileInfo(streamPath).Length;
        bool boundsOk = streamData.Offset + streamData.Size <= (ulong)fileLength;
        bool sizeMatches = streamData.Size == (ulong)predictedVertexBlockSize;

        return (fileExists, boundsOk, sizeMatches);
    }
}
