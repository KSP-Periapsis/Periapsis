// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Security.Cryptography;
using System.Text;

namespace Periapsis.Data.Geometry;

/// <summary>
/// Disk cache of terrain chunk elevation grids across sessions (plan 058 Block 3b).
/// <para>
/// A chunk's elevations are a pure function of the body, its key and the sampler's inputs, so
/// they are stored once per <see cref="InputsHash"/> directory and reused. Only the grid
/// (<see cref="TerrainChunk.GridVertexCount"/> float32 metres, ~4.3 KB) is stored: positions,
/// UVs and skirts are rebuilt cheaply by <see cref="TerrainChunk.Build"/>, and because the grid
/// holds raw metres the display exaggeration is not a cache input.
/// </para>
/// <para>
/// Files are never trusted: wrong magic, version, key, length or checksum is a miss (and the
/// file is deleted), never an exception. Writes go to a temporary file first, so a crash leaves
/// either the old file or none. Safe to call from several threads: each call touches one file,
/// and the size counter is updated atomically.
/// </para>
/// </summary>
public sealed class TerrainChunkCache
{
    /// <summary>Bump when anything that changes stored elevations changes (sampling pattern,
    /// grid size, file layout). Part of <see cref="InputsHash"/>, so old directories are simply
    /// never read again.</summary>
    public const int GeneratorVersion = 4; // 2: EquirectMap.UOffset 0.5 → 0; 3: sea-level correction (plan 059); 4: space-centre decal blend (plan 066)

    private const uint Magic = 0x43545150; // "PQTC" little-endian
    private const ushort FormatVersion = 1;
    private const int HeaderBytes = 4 + 2 + 2 + 4 * 4; // magic, version, count, face/level/x/y
    public const int FileBytes = HeaderBytes + TerrainChunk.GridVertexCount * 4 + 8; // + FNV-1a 64

    /// <summary>Allocation unit each chunk file is charged against the cap (4 KiB: the NTFS default
    /// cluster size, common elsewhere). A 4,392-byte file takes two units on disk (plan 178).</summary>
    public const int AllocationUnitBytes = 4096;

    private readonly string _directory;
    private readonly long _capBytes;
    private long _approxBytes;
    private int _storesSinceTrim;

    public string Directory => _directory;
    /// <summary>Estimated disk space the cache occupies: each file counted at its size rounded up
    /// to <see cref="AllocationUnitBytes"/>, not its length (plan 178).</summary>
    public long ApproxBytes => Interlocked.Read(ref _approxBytes);

    /// <param name="directory">Directory for this inputs hash (created if missing).</param>
    /// <param name="capBytes">Size cap for <paramref name="directory"/>'s parent — the whole cache,
    /// all hashes — enforced oldest-first. Counts allocated size (each file rounded up to
    /// <see cref="AllocationUnitBytes"/>), not bytes written (plan 178).</param>
    public TerrainChunkCache(string directory, long capBytes = 500L * 1024 * 1024)
    {
        if (string.IsNullOrEmpty(directory))
            throw new ArgumentException("required", nameof(directory));
        _directory = directory;
        _capBytes = capBytes;
        System.IO.Directory.CreateDirectory(directory);
        Trim();
    }

    /// <summary>
    /// Stable hex hash over everything that determines a chunk's stored elevations.
    /// </summary>
    /// <param name="samplerFingerprint">Bytes identifying the sampler's inputs for this body —
    /// map payloads, scale/offset, decals, site levelling.</param>
    /// <param name="bodyId">Body the chunks belong to.</param>
    public static string InputsHash(byte[] samplerFingerprint, int bodyId)
    {
        Guard.ThrowIfNull(samplerFingerprint);
        using var sha = SHA256.Create();
        var header = Encoding.ASCII.GetBytes($"terrain-chunk v{GeneratorVersion} q{TerrainChunk.QuadsPerSide} body{bodyId};");
        sha.TransformBlock(header, 0, header.Length, null, 0);
        sha.TransformFinalBlock(samplerFingerprint, 0, samplerFingerprint.Length);
        var sb = new StringBuilder(32);
        for (int i = 0; i < 16; i++)
            sb.Append(sha.Hash![i].ToString("x2"));
        return sb.ToString();
    }

    public bool TryLoad(TerrainQuadtreeKey key, out double[] gridElevationsMetres)
    {
        gridElevationsMetres = Array.Empty<double>();
        var path = PathFor(key);
        byte[] bytes;
        try
        {
            if (!File.Exists(path))
                return false;
            bytes = File.ReadAllBytes(path);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }

        if (!TryDecode(bytes, key, out gridElevationsMetres))
        {
            TryDelete(path);
            return false;
        }
        return true;
    }

    public void Store(TerrainQuadtreeKey key, double[] gridElevationsMetres)
    {
        var bytes = Encode(key, gridElevationsMetres);
        var path = PathFor(key);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            bool existed = File.Exists(path);
            File.WriteAllBytes(temp, bytes);
            if (existed)
                File.Delete(path);
            File.Move(temp, path);
            if (!existed)
                Interlocked.Add(ref _approxBytes, Allocated(bytes.Length));
        }
        catch (IOException) { TryDelete(temp); return; }
        catch (UnauthorizedAccessException) { TryDelete(temp); return; }

        if (Interlocked.Increment(ref _storesSinceTrim) >= 256 || ApproxBytes > _capBytes)
        {
            Interlocked.Exchange(ref _storesSinceTrim, 0);
            if (ApproxBytes > _capBytes)
                Trim();
        }
    }

    public bool Contains(TerrainQuadtreeKey key) => File.Exists(PathFor(key));

    /// <summary>
    /// Sample and store every chunk from level 0 to <paramref name="maxLevel"/> not already
    /// cached (plan 058: levels 0–5 on first run, so the view from orbit never waits). Meant for
    /// a low-priority background thread; <paramref name="elevationMetresSampler"/> must be safe
    /// to call off the main thread. Returns the number of chunks generated.
    /// </summary>
    public int Prebake(int maxLevel, Func<double, double, double> elevationMetresSampler, CancellationToken cancel)
    {
        Guard.ThrowIfNull(elevationMetresSampler);
        int generated = 0;
        for (int level = 0; level <= maxLevel; level++)
        {
            int n = 1 << level;
            for (int face = 0; face < 6; face++)
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                if (cancel.IsCancellationRequested)
                    return generated;
                var key = new TerrainQuadtreeKey(face, level, x, y);
                if (Contains(key))
                    continue;
                Store(key, TerrainChunk.SampleGrid(key, elevationMetresSampler));
                generated++;
            }
        }
        return generated;
    }

    public static byte[] Encode(TerrainQuadtreeKey key, double[] gridElevationsMetres)
    {
        if (gridElevationsMetres == null || gridElevationsMetres.Length != TerrainChunk.GridVertexCount)
            throw new ArgumentException($"must hold {TerrainChunk.GridVertexCount} elevations", nameof(gridElevationsMetres));

        var bytes = new byte[FileBytes];
        int o = 0;
        WriteU32(bytes, ref o, Magic);
        WriteU16(bytes, ref o, FormatVersion);
        WriteU16(bytes, ref o, (ushort)TerrainChunk.GridVertexCount);
        WriteI32(bytes, ref o, key.Face);
        WriteI32(bytes, ref o, key.Level);
        WriteI32(bytes, ref o, key.X);
        WriteI32(bytes, ref o, key.Y);
        foreach (var e in gridElevationsMetres)
            WriteU32(bytes, ref o, SingleToBits((float)e));
        WriteU64(bytes, ref o, Fnv1a64(bytes, 0, o));
        return bytes;
    }

    /// <summary>Decode a file for <paramref name="expectedKey"/>. Any mismatch is a failure.</summary>
    public static bool TryDecode(byte[] bytes, TerrainQuadtreeKey expectedKey, out double[] gridElevationsMetres)
    {
        gridElevationsMetres = Array.Empty<double>();
        if (bytes == null || bytes.Length != FileBytes)
            return false;

        int o = 0;
        if (ReadU32(bytes, ref o) != Magic) return false;
        if (ReadU16(bytes, ref o) != FormatVersion) return false;
        if (ReadU16(bytes, ref o) != TerrainChunk.GridVertexCount) return false;
        var key = new TerrainQuadtreeKey(ReadI32(bytes, ref o), ReadI32(bytes, ref o), ReadI32(bytes, ref o), ReadI32(bytes, ref o));
        if (key != expectedKey) return false;

        int payloadEnd = FileBytes - 8;
        int check = payloadEnd;
        if (ReadU64(bytes, ref check) != Fnv1a64(bytes, 0, payloadEnd)) return false;

        var grid = new double[TerrainChunk.GridVertexCount];
        for (int i = 0; i < grid.Length; i++)
        {
            float f = BitsToSingle(ReadU32(bytes, ref o));
            if (float.IsNaN(f) || float.IsInfinity(f)) return false;
            grid[i] = f;
        }
        gridElevationsMetres = grid;
        return true;
    }

    /// <summary>Delete oldest files (by last write, across every hash directory) until the whole
    /// cache is under 90 % of the cap.</summary>
    public void Trim()
    {
        var root = System.IO.Path.GetDirectoryName(_directory.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(root) || !System.IO.Directory.Exists(root))
            return;

        List<FileInfo> files;
        try
        {
            files = new DirectoryInfo(root).EnumerateFiles("*.chunk", SearchOption.AllDirectories).ToList();
        }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }

        long total = files.Sum(f => Allocated(f.Length));
        if (total > _capBytes)
        {
            long target = _capBytes / 10 * 9;
            foreach (var f in files.OrderBy(f => f.LastWriteTimeUtc))
            {
                if (total <= target)
                    break;
                long len = Allocated(f.Length);
                if (TryDelete(f.FullName))
                    total -= len;
            }
        }

        Interlocked.Exchange(ref _approxBytes, total);
    }

    private string PathFor(TerrainQuadtreeKey key) =>
        System.IO.Path.Combine(_directory, $"{key.Face}_{key.Level}_{key.X}_{key.Y}.chunk");

    private static long Allocated(long length) =>
        (length + AllocationUnitBytes - 1) / AllocationUnitBytes * AllocationUnitBytes;

    private static bool TryDelete(string path)
    {
        try { File.Delete(path); return true; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private static ulong Fnv1a64(byte[] data, int start, int end)
    {
        ulong h = 14695981039346656037UL;
        for (int i = start; i < end; i++)
        {
            h ^= data[i];
            h *= 1099511628211UL;
        }
        return h;
    }

    private static uint SingleToBits(float f) => unchecked((uint)BitConverter.SingleToInt32Bits(f));
    private static float BitsToSingle(uint u) => BitConverter.Int32BitsToSingle(unchecked((int)u));

    private static void WriteU16(byte[] b, ref int o, ushort v) { b[o++] = (byte)v; b[o++] = (byte)(v >> 8); }
    private static void WriteU32(byte[] b, ref int o, uint v) { for (int i = 0; i < 4; i++) b[o++] = (byte)(v >> (8 * i)); }
    private static void WriteI32(byte[] b, ref int o, int v) => WriteU32(b, ref o, unchecked((uint)v));
    private static void WriteU64(byte[] b, ref int o, ulong v) { for (int i = 0; i < 8; i++) b[o++] = (byte)(v >> (8 * i)); }
    private static ushort ReadU16(byte[] b, ref int o) { ushort v = (ushort)(b[o] | (b[o + 1] << 8)); o += 2; return v; }
    private static uint ReadU32(byte[] b, ref int o) { uint v = 0; for (int i = 0; i < 4; i++) v |= (uint)b[o + i] << (8 * i); o += 4; return v; }
    private static int ReadI32(byte[] b, ref int o) => unchecked((int)ReadU32(b, ref o));
    private static ulong ReadU64(byte[] b, ref int o) { ulong v = 0; for (int i = 0; i < 8; i++) v |= (ulong)b[o + i] << (8 * i); o += 8; return v; }
}
