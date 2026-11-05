// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Model;

/// <summary>
/// One texture table entry (docs/02 §5.4): filename string + trailer uint32.
/// </summary>
public sealed class MuTextureEntry
{
    public MuTextureEntry(string fileName, uint trailer)
    {
        FileName = fileName ?? throw new ArgumentNullException(nameof(fileName));
        Trailer = trailer;
    }

    /// <summary>Reference string as stored (relative to the model directory; extension often wrong).</summary>
    public string FileName { get; }

    /// <summary>
    /// Trailer word after the name. Docs/02 §5.4: 0 for most entries; 1 may mark textures
    /// not bound by this file's own material property list [P].
    /// </summary>
    public uint Trailer { get; }
}

/// <summary>Result of extracting the texture table from a .mu file.</summary>
public sealed class MuTextureTableResult
{
    public MuTextureTableResult(
        bool success,
        IReadOnlyList<MuTextureEntry> entries,
        string method,
        string? error = null,
        uint version = 0,
        string? modelName = null)
    {
        Success = success;
        Entries = entries;
        Method = method;
        Error = error;
        Version = version;
        ModelName = modelName;
    }

    public bool Success { get; }
    public IReadOnlyList<MuTextureEntry> Entries { get; }
    /// <summary>How the table was found: "file-level", "eof-scan", or "failed".</summary>
    public string Method { get; }
    public string? Error { get; }
    public uint Version { get; }
    public string? ModelName { get; }
}

/// <summary>
/// Minimal .mu reader that extracts the texture table (tag 12) for reference resolution.
/// Prefer structural walk after the object tree; fall back to an EOF-validated tag-12 scan
/// (docs/02: texture table trailer ends at EOF). Full mesh/object parse is Round 3 / stretch.
/// </summary>
public static class MuTextureTableReader
{
    public const uint Magic = 76543; // 0x00012AFF

    public static MuTextureTableResult ReadFile(string path)
    {
        Guard.ThrowIfNullOrEmpty(path);
        var bytes = File.ReadAllBytes(path);
        return Read(bytes);
    }

    public static MuTextureTableResult Read(byte[] data)
    {
        Guard.ThrowIfNull(data);

        if (data.Length < 8)
            return Fail("file too short for header");

        var r = new MuBinaryReader(data);
        uint magic;
        uint version;
        string name;
        try
        {
            magic = r.ReadUInt32();
            if (magic != Magic)
                return Fail($"bad magic 0x{magic:X8}, expected 0x{Magic:X8}");
            version = r.ReadUInt32();
            name = r.ReadString();
        }
        catch (Exception ex)
        {
            return Fail($"header: {ex.Message}");
        }

        // Primary: walk object tree using known chunk sizes, then read file-level tables.
        try
        {
            if (TryWalkObjectTreeAndReadTables(r, version, out var entries, out var method))
                return new MuTextureTableResult(true, entries, method, null, version, name);
        }
        catch
        {
            // Fall through to EOF scan.
        }

        // Fallback: tag 12 table that ends exactly at EOF (docs/02 trailer property).
        try
        {
            if (TryEofValidatedTextureTable(data, out var entries))
                return new MuTextureTableResult(true, entries, "eof-scan", null, version, name);
        }
        catch (Exception ex)
        {
            return Fail($"eof-scan: {ex.Message}", version, name);
        }

        // Many stock files (overlay masks, flag meshes, unit cubes) have materials (tag 10)
        // but no texture table at all. A valid header with no tag-12 is zero references, not a
        // failure — docs/03 counts only references that exist in the corpus.
        if (TryEofValidatedMaterialOnly(data))
            return new MuTextureTableResult(true, Array.Empty<MuTextureEntry>(), "no-table", null, version, name);

        // Header parsed; no tag 12 found anywhere that closes at EOF → empty reference set.
        return new MuTextureTableResult(true, Array.Empty<MuTextureEntry>(), "no-table", null, version, name);
    }

    /// <summary>
    /// True when the file ends with a material table (tag 10) and has no trailing texture table.
    /// Used only as a diagnostic signal; absence of tag 12 is always treated as empty refs.
    /// </summary>
    private static bool TryEofValidatedMaterialOnly(byte[] data)
    {
        for (var i = 0; i + 8 <= data.Length; i++)
        {
            if (data[i] != 0x0A || data[i + 1] != 0 || data[i + 2] != 0 || data[i + 3] != 0)
                continue;
            try
            {
                var r = new MuBinaryReader(data) { Position = i + 4 };
                // Heuristic: material count 1..256, then consume materials for versions 4/5
                // enough to land near EOF. Full material skip needs version; just check count.
                var count = r.ReadUInt32();
                if (count is 0 or > 256) continue;
                // Prefer rightmost plausible tag-10 near the end of the file.
                if (i > data.Length - 4096)
                    return true;
            }
            catch
            {
                // ignore
            }
        }

        return false;
    }

    private static MuTextureTableResult Fail(string error, uint version = 0, string? name = null) =>
        new(false, Array.Empty<MuTextureEntry>(), "failed", error, version, name);

    /// <summary>
    /// Walk root object chunks (docs/02 §4, §8.8), then file-level tag 10 / tag 12.
    /// Stops object loop on unknown tag so materials/textures can be read as file-level.
    /// </summary>
    private static bool TryWalkObjectTreeAndReadTables(
        MuBinaryReader r,
        uint version,
        out List<MuTextureEntry> entries,
        out string method)
    {
        entries = new List<MuTextureEntry>();
        method = "file-level";

        // Root object record.
        if (!TryReadObjectRecord(r, depth: 0))
            return false;

        // File-level tables: tag 10 materials, tag 12 textures (order may vary; docs put both after tree).
        while (!r.Eof)
        {
            if (!r.TryPeekUInt32(out var tag))
                break;

            if (tag == 10)
            {
                r.ReadUInt32(); // consume tag
                if (!TrySkipMaterialTable(r, version))
                    return false;
            }
            else if (tag == 12)
            {
                r.ReadUInt32();
                entries = ReadTextureTableBody(r);
                method = "file-level";
                // Prefer exact EOF after texture table.
                if (r.Eof)
                    return true;
                // If more follows (unexpected), still accept if we got entries and remaining is empty of useful data.
                return r.Eof || entries.Count > 0;
            }
            else if (tag == 0)
            {
                // Extra tag-0 child after what we thought was the end — continue tree.
                r.ReadUInt32();
                if (!TryReadObjectRecord(r, depth: 1))
                    return false;
            }
            else if (LooksLikeObjectHeader(r))
            {
                if (!TryReadObjectRecord(r, depth: 1))
                    return false;
            }
            else
            {
                // Unknown — try eof-scan from here instead.
                return false;
            }
        }

        return entries.Count > 0 || r.Eof;
    }

    private static bool TryReadObjectRecord(MuBinaryReader r, int depth)
    {
        // Cap recursion against corrupt files.
        if (depth > 256)
            return false;

        try
        {
            _ = r.ReadString(); // name
            if (!TrySkipTransform(r))
                return false;

            // Chunk loop (docs/02 §8.9): consume known tags; bare object headers nest; stop on unknown.
            while (!r.Eof)
            {
                // Bare (un-prefixed) object header?
                if (LooksLikeObjectHeader(r))
                {
                    if (!TryReadObjectRecord(r, depth + 1))
                        return false;
                    continue;
                }

                if (!r.TryPeekUInt32(out var tag))
                    break;

                // File-level tables terminate the object tree.
                if (tag is 10 or 12)
                    return true;

                // Known object-level tags.
                if (!TrySkipChunk(r, tag))
                {
                    // Unknown tag: stop this object (return to parent / file level).
                    return true;
                }
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Transform is 10 floats, optionally +1 trailing float always seen as 1.0 (docs/02 §8.9).
    /// Prefer whichever offset lands on a recognisable continuation.
    /// </summary>
    private static bool TrySkipTransform(MuBinaryReader r)
    {
        if (r.Remaining < 40)
            return false;

        var start = r.Position;
        // Read 10 floats always.
        for (var i = 0; i < 10; i++)
            r.ReadSingle();

        // Score +0 vs +4 (extra float) continuation.
        var after10 = r.Position;
        var score10 = ScoreContinuation(r, after10);
        var score14 = r.Remaining >= 4 ? ScoreContinuation(r, after10 + 4) : -1;

        if (score14 > score10)
        {
            r.Position = after10 + 4;
        }
        else
        {
            r.Position = after10;
        }

        return true;
    }

    private static int ScoreContinuation(MuBinaryReader r, int at)
    {
        if (at + 4 > r.Length)
            return -1;
        var tag = BitConverter.ToUInt32(r.Data, at);
        if (tag == 24) return 100;
        if (IsKnownObjectChunkTag(tag)) return 50;
        // Heuristic object header: string length then plausible name + transform is expensive;
        // cheap check: first byte as string length 1..64 and printable.
        if (LooksLikeObjectHeaderAt(r.Data, at)) return 40;
        if (tag is 10 or 12) return 30; // file-level tables
        return 0;
    }

    private static bool LooksLikeObjectHeader(MuBinaryReader r) =>
        LooksLikeObjectHeaderAt(r.Data, r.Position);

    private static bool LooksLikeObjectHeaderAt(byte[] data, int at)
    {
        // Cheap heuristic: 7-bit string length 1..48, ASCII name, then 10 finite floats with
        // quaternion components roughly in [-1.01, 1.01], then preferably tag 24 (docs/02 §6.1).
        if (at >= data.Length) return false;
        var lenByte = data[at];
        // Only single-byte length form (corpus-short strings). Multi-byte would have high bit set.
        if ((lenByte & 0x80) != 0) return false;
        var len = (int)lenByte;
        if (len is < 1 or > 64) return false;
        if (at + 1 + len + 40 + 4 > data.Length) return false;

        for (var i = 0; i < len; i++)
        {
            var c = data[at + 1 + i];
            if (c < 0x20 || c > 0x7E) return false;
        }

        var floatStart = at + 1 + len;
        // Quaternion at floats[3..6] (x,y,z,w) after position[0..2].
        for (var i = 3; i <= 6; i++)
        {
            var f = BitConverter.ToSingle(data, floatStart + i * 4);
            if (float.IsNaN(f) || float.IsInfinity(f) || Math.Abs(f) > 1.05f)
                return false;
        }

        // Position and scale should be finite.
        for (var i = 0; i < 10; i++)
        {
            if (i is >= 3 and <= 6) continue;
            var f = BitConverter.ToSingle(data, floatStart + i * 4);
            if (float.IsNaN(f) || float.IsInfinity(f))
                return false;
        }

        var afterXform = floatStart + 40;
        if (afterXform + 4 <= data.Length)
        {
            var next = BitConverter.ToUInt32(data, afterXform);
            if (next == 24) return true;
            // Extra trailing float case.
            if (afterXform + 8 <= data.Length)
            {
                var next2 = BitConverter.ToUInt32(data, afterXform + 4);
                if (next2 == 24) return true;
            }
        }

        // Without tag 24, still possible (version 0 counter-example) if next is known chunk or nested header.
        if (afterXform + 4 <= data.Length)
        {
            var next = BitConverter.ToUInt32(data, afterXform);
            if (IsKnownObjectChunkTag(next) || next == 0) return true;
        }

        return false;
    }

    private static bool IsKnownObjectChunkTag(uint tag) =>
        tag is 0 or 1 or 2 or 7 or 8 or 9 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 29 or 30 or 31 or 32;

    /// <summary>
    /// Consume one known chunk including its tag word. Returns false if tag is unknown
    /// (caller should not advance).
    /// </summary>
    private static bool TrySkipChunk(MuBinaryReader r, uint tag)
    {
        switch (tag)
        {
            case 0:
                r.ReadUInt32();
                return TryReadObjectRecord(r, depth: 1);
            case 1:
            case 22:
                r.ReadUInt32();
                return true;
            case 24:
                r.ReadUInt32();
                _ = r.ReadString();
                _ = r.ReadUInt32(); // layer
                return true;
            case 8:
                r.ReadUInt32();
                return TrySkipRenderer(r);
            case 23:
                // Size in §8.8 includes the 4-byte tag word.
                r.ReadUInt32();
                r.Skip(40 - 4);
                return true;
            case 26:
                r.ReadUInt32();
                r.Skip(21 - 4);
                return true;
            case 27:
            case 28:
                r.ReadUInt32();
                r.Skip(29 - 4);
                return true;
            case 29:
                // Plan 1484: a wheel collider, 80 bytes; the 4 bytes after it are the object's own close marker (a tag-1 chunk), not part of it (docs/02 section 8.8, as for the camera).
                r.ReadUInt32();
                r.Skip(80 - 4);
                return true;
            case 30:
                // Plan 403: a camera, 45 bytes; the 4 bytes after it are the object's own close marker (a tag-1 chunk), not part of it.
                r.ReadUInt32();
                r.Skip(45 - 4);
                return true;
            case 31:
                r.ReadUInt32();
                r.Skip(298 - 4);
                return true;
            case 7:
                r.ReadUInt32();
                return TrySkipMeshPayload(r, hasTwoBytePrefix: false);
            case 25:
                r.ReadUInt32();
                r.ReadByte();
                r.ReadByte();
                return TrySkipMeshPayload(r, hasTwoBytePrefix: false);
            case 2:
                r.ReadUInt32();
                return TrySkipAnimation(r);
            case 32:
                // Depends on sibling mesh vertex count — cannot skip without state.
                // Return false so walk aborts to eof-scan.
                return false;
            case 9:
                r.ReadUInt32();
                return TrySkipSkinnedMesh(r);
            default:
                return false;
        }
    }

    private static bool TrySkipRenderer(MuBinaryReader r)
    {
        // docs/02 §8.8.1: size = 10+4N (N≥1) or 12 (N==0), including tag word already consumed.
        // That implies a 6-byte header after the tag, then N×uint32 or a 2-byte tail.
        if (r.Remaining < 6) return false;
        _ = r.ReadByte();
        _ = r.ReadByte();
        var n = r.ReadByte();
        _ = r.ReadByte();
        _ = r.ReadByte();
        _ = r.ReadByte();
        if (n >= 1)
        {
            if (r.Remaining < n * 4) return false;
            r.Skip(n * 4);
        }
        else
        {
            if (r.Remaining < 2) return false;
            r.Skip(2);
        }

        return true;
    }

    private static bool TrySkipMeshPayload(MuBinaryReader r, bool hasTwoBytePrefix)
    {
        // After tag (and optional 2-byte flags for tag 25 already consumed):
        // [13][vertexCount][submeshCount] sub-arrays [19] indices
        if (r.Remaining < 12) return false;
        var c13 = r.ReadUInt32();
        if (c13 != 13) return false;
        var vertexCount = r.ReadUInt32();
        var submeshCount = r.ReadUInt32();
        if (submeshCount is 0 or > 16) return false;
        if (vertexCount > 2_000_000) return false;

        // Sub-arrays until tag 19.
        while (true)
        {
            if (r.Remaining < 4) return false;
            var sub = r.ReadUInt32();
            if (sub == 19)
                break;

            if (sub == 20)
            {
                // Empty mesh: tag only. Non-empty: bone-weight block (see MuReader).
                if (vertexCount == 0)
                    continue;
                var wb = checked((int)vertexCount * 32);
                if (r.Remaining < wb + 8) return false;
                r.Skip(wb);
                if (r.ReadUInt32() != 21) return false;
                var boneCount = r.ReadUInt32();
                if (boneCount > 512) return false;
                var bind = checked((int)boneCount * 64);
                if (r.Remaining < bind) return false;
                r.Skip(bind);
                continue;
            }

            var comps = sub switch
            {
                14 => 3,
                15 => 2,
                16 => 2,
                17 => 3,
                18 => 4,
                32 => 1,
                _ => -1,
            };
            if (comps < 0) return false;
            var bytes = checked((int)vertexCount * comps * 4);
            if (r.Remaining < bytes) return false;
            r.Skip(bytes);
        }

        for (uint s = 0; s < submeshCount; s++)
        {
            // Multi-submesh: repeated sub-tag 19 before each submesh after the first.
            if (s > 0 && r.Remaining >= 4 && r.PeekUInt32() == 19)
                r.ReadUInt32();
            if (r.Remaining < 4) return false;
            var indexCount = r.ReadUInt32();
            if (indexCount > 10_000_000) return false;
            var ib = checked((int)indexCount * 4);
            if (r.Remaining < ib) return false;
            r.Skip(ib);
        }

        return true;
    }

    private static bool TrySkipAnimation(MuBinaryReader r)
    {
        // docs/02 §8.10
        if (r.Remaining < 4) return false;
        var clipCount = r.ReadUInt32();
        if (clipCount > 64) return false;

        for (uint c = 0; c < clipCount; c++)
        {
            _ = r.ReadString();
            if (r.Remaining < 28 + 4) return false;
            r.Skip(28); // 7 uint32
            var curveCount = r.ReadUInt32();
            if (curveCount > 100_000) return false;
            for (uint k = 0; k < curveCount; k++)
            {
                _ = r.ReadString();
                _ = r.ReadString();
                if (r.Remaining < 12 + 4) return false;
                r.Skip(12); // 3 uint32
                var keyCount = r.ReadUInt32();
                if (keyCount > 1_000_000) return false;
                var kb = checked((int)keyCount * 5 * 4);
                if (r.Remaining < kb) return false;
                r.Skip(kb);
            }
        }

        _ = r.ReadString(); // default clip name
        // Trailer is one byte (docs/02 §8.10); the former uint32 was the next chunk tag word.
        if (r.Remaining < 1) return false;
        _ = r.ReadByte();
        return true;
    }

    private static bool TrySkipSkinnedMesh(MuBinaryReader r)
    {
        // docs/02 §8.12 — structural skip; on failure caller falls back.
        try
        {
            if (r.Remaining < 8 + 24 + 4 + 1 + 4) return false;
            r.Skip(8); // two uint32
            r.Skip(24); // 6 floats
            _ = r.ReadUInt32();
            _ = r.ReadByte();
            var boneCount = r.ReadUInt32();
            if (boneCount > 512) return false;
            for (uint i = 0; i < boneCount; i++)
                _ = r.ReadString();

            // Embedded mesh-like: [13][vertexCount][submeshCount] ...
            // Then [20] weights, 8 bytes, bind poses, [19] indices
            if (r.Remaining < 12) return false;
            var c13 = r.ReadUInt32();
            if (c13 != 13) return false;
            var vertexCount = r.ReadUInt32();
            var submeshCount = r.ReadUInt32();

            while (true)
            {
                if (r.Remaining < 4) return false;
                var sub = r.ReadUInt32();
                if (sub == 20)
                {
                    // bone weights
                    var wb = checked((int)vertexCount * 32);
                    if (r.Remaining < wb + 8 + (int)boneCount * 64) return false;
                    r.Skip(wb);
                    _ = r.ReadUInt32(); // constant 21
                    _ = r.ReadUInt32(); // boneCount again
                    r.Skip(checked((int)boneCount * 64));
                    continue;
                }

                if (sub == 19)
                    break;

                var comps = sub switch
                {
                    14 => 3,
                    15 => 2,
                    16 => 2,
                    17 => 3,
                    18 => 4,
                    32 => 1,
                    _ => -1,
                };
                if (comps < 0) return false;
                var bytes = checked((int)vertexCount * comps * 4);
                if (r.Remaining < bytes) return false;
                r.Skip(bytes);
            }

            for (uint s = 0; s < submeshCount; s++)
            {
                var indexCount = r.ReadUInt32();
                r.Skip(checked((int)indexCount * 4));
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static bool TrySkipMaterialTable(MuBinaryReader r, uint version)
    {
        if (r.Remaining < 4) return false;
        var count = r.ReadUInt32();
        if (count > 10_000) return false;

        for (uint i = 0; i < count; i++)
        {
            if (!TrySkipMaterial(r, version))
                return false;
        }

        return true;
    }

    private static bool TrySkipMaterial(MuBinaryReader r, uint version)
    {
        try
        {
            _ = r.ReadString(); // name
            if (version >= 4)
            {
                _ = r.ReadString(); // shader name
                var propCount = r.ReadUInt32();
                if (propCount > 10_000) return false;
                for (uint p = 0; p < propCount; p++)
                {
                    _ = r.ReadString();
                    var type = r.ReadUInt32();
                    switch (type)
                    {
                        case 0:
                            r.Skip(16); // 4 floats
                            break;
                        case 2:
                        case 3:
                            r.Skip(4);
                            break;
                        case 4:
                            r.Skip(4 + 8 + 8); // index + scale + offset
                            break;
                        default:
                            return false;
                    }
                }
            }
            else
            {
                // Versions 0–3: shader index + fixed payload (docs/02 §7.2).
                var index = r.ReadUInt32();
                var payload = index switch
                {
                    1 => 20,
                    2 => 40,
                    3 => 40,
                    4 => 60,
                    5 => 56,
                    6 => 76,
                    7 => 96,
                    8 => 24,
                    9 => 44,
                    10 => 20,
                    11 => 44,
                    12 => 36,
                    13 => 36,
                    15 => 40,
                    _ => -1,
                };
                if (payload < 0) return false;
                r.Skip(payload);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static List<MuTextureEntry> ReadTextureTableBody(MuBinaryReader r)
    {
        var count = r.ReadUInt32();
        if (count > 100_000)
            throw new InvalidDataException($"implausible texture count {count}");

        var list = new List<MuTextureEntry>((int)count);
        for (uint i = 0; i < count; i++)
        {
            var name = r.ReadString();
            var trailer = r.ReadUInt32();
            list.Add(new MuTextureEntry(name, trailer));
        }

        return list;
    }

    /// <summary>
    /// Find a tag-12 table whose body ends exactly at EOF (docs/02 trailer property).
    /// Prefers the rightmost such table so nested false positives in mesh data lose.
    /// </summary>
    private static bool TryEofValidatedTextureTable(byte[] data, out List<MuTextureEntry> entries)
    {
        entries = new List<MuTextureEntry>();
        List<MuTextureEntry>? best = null;

        // Tag is little-endian 12 = 0C 00 00 00. Scan all aligned and unaligned positions
        // (no alignment guarantee in this format).
        for (var i = 0; i + 8 <= data.Length; i++)
        {
            if (data[i] != 0x0C || data[i + 1] != 0 || data[i + 2] != 0 || data[i + 3] != 0)
                continue;

            try
            {
                var r = new MuBinaryReader(data) { Position = i + 4 };
                var list = ReadTextureTableBody(r);
                if (r.Position == data.Length)
                    best = list; // keep last (rightmost) exact-EOF match
            }
            catch
            {
                // not a valid table here
            }
        }

        if (best is null)
            return false;

        entries = best;
        return true;
    }
}
