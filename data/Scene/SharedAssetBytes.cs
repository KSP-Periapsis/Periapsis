// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 461: one read of a big install file for the readers that each wanted the whole of it. The install's <c>sharedassets9.assets</c> is 526 MB and five readers of the body data (the
/// catalogue, the elevation bindings, the science values, the atmospheres and the stored rotations) each read it into an array of their own within about two seconds of one another: five
/// allocations of 526 MB on the large object heap, a managed heap that peaked at 2.4 GB, and the same bytes off the disk five times. The array is kept for a few seconds after its last use and
/// then let go, so the readers that run together share it and none keeps it. Readers only read it.
/// </summary>
internal static class SharedAssetBytes
{
    /// <summary>How long the array outlives its last use, ms.</summary>
    private const int KeepMilliseconds = 6000;

    /// <summary>Files smaller than this are read plainly: only a file this size is worth sharing.</summary>
    private const long MinimumLength = 64L * 1024 * 1024;

    private static readonly object Gate = new();
    private static string? _path;
    private static long _length;
    private static DateTime _written;
    private static byte[]? _bytes;
    private static System.Threading.Timer? _release;

    /// <summary>The bytes of the file. The array is shared: do not write to it.</summary>
    public static byte[] Read(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length < MinimumLength)
            return File.ReadAllBytes(path);
        lock (Gate)
        {
            if (_bytes is null || !string.Equals(_path, path, StringComparison.OrdinalIgnoreCase) || _length != info.Length || _written != info.LastWriteTimeUtc)
            {
                _bytes = null;
                _bytes = File.ReadAllBytes(path);
                _path = path;
                _length = info.Length;
                _written = info.LastWriteTimeUtc;
            }
            _release?.Dispose();
            _release = new System.Threading.Timer(_ =>
            {
                lock (Gate)
                {
                    _bytes = null;
                    _path = null;
                }
            }, null, KeepMilliseconds, System.Threading.Timeout.Infinite);
            return _bytes;
        }
    }
}
