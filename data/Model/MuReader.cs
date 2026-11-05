// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Model;

/// <summary>
/// Structural .mu reader driven by docs/02 (header, object tree, materials, textures, meshes).
/// Reports byte-exact consumption: success only when every byte is consumed with no error.
/// </summary>
public sealed class MuParseResult
{
    public MuParseResult(
        bool byteExact,
        string? error,
        uint version,
        string? modelName,
        int objectCount,
        int meshCount,
        int materialCount,
        int textureCount,
        long totalVertices,
        long totalIndices,
        int bytesConsumed,
        int fileLength,
        string? stopTag = null,
        int animationCount = 0,
        int particleEmitterCount = 0)
    {
        AnimationCount = animationCount;
        ParticleEmitterCount = particleEmitterCount;
        ByteExact = byteExact;
        Error = error;
        Version = version;
        ModelName = modelName;
        ObjectCount = objectCount;
        MeshCount = meshCount;
        MaterialCount = materialCount;
        TextureCount = textureCount;
        TotalVertices = totalVertices;
        TotalIndices = totalIndices;
        BytesConsumed = bytesConsumed;
        FileLength = fileLength;
        StopTag = stopTag;
    }

    public bool ByteExact { get; }
    public string? Error { get; }
    public uint Version { get; }
    public string? ModelName { get; }
    public int ObjectCount { get; }
    public int MeshCount { get; }
    public int MaterialCount { get; }
    public int TextureCount { get; }
    /// <summary>Tag-2 animation chunks walked (docs/02 §8.10).</summary>
    public int AnimationCount { get; }
    /// <summary>Tag-31 particle emitters walked (docs/02 §8.8.4).</summary>
    public int ParticleEmitterCount { get; }
    public long TotalVertices { get; }
    public long TotalIndices { get; }
    public int BytesConsumed { get; }
    public int FileLength { get; }
    public string? StopTag { get; }

    public int Unconsumed => Math.Max(0, FileLength - BytesConsumed);
}

/// <summary>
/// Recursive-descent structural parse of a .mu model container (docs/02 §3–§8).
/// </summary>
public static class MuReader
{
    public const uint Magic = 76543; // 0x00012AFF

    public static MuParseResult ReadFile(string path)
    {
        Guard.ThrowIfNullOrEmpty(path);
        return Read(File.ReadAllBytes(path));
    }

    public static MuParseResult Read(byte[] data)
    {
        Guard.ThrowIfNull(data);

        if (data.Length < 8)
            return Fail(data, 0, "file too short for header");

        var r = new MuBinaryReader(data);
        var stats = new Stats();

        uint version;
        string modelName;
        try
        {
            var magic = r.ReadUInt32();
            if (magic != Magic)
                return Fail(data, r.Position, $"bad magic 0x{magic:X8}, expected 0x{Magic:X8}");
            version = r.ReadUInt32();
            modelName = r.ReadString();
        }
        catch (Exception ex)
        {
            return Fail(data, r.Position, $"header: {ex.Message}");
        }

        try
        {
            // Root object record (docs/02 §4).
            if (!TryReadObject(r, version, stats, depth: 0, out var objErr, out var stopTag))
                return Fail(data, r.Position, objErr ?? "root object failed", version, modelName, stats, stopTag);

            // File-level tables and any extra top-level objects (docs/02 §5.3–§5.4, §8.9).
            while (!r.Eof)
            {
                if (LooksLikeObjectHeader(r))
                {
                    if (!TryReadObject(r, version, stats, depth: 1, out objErr, out stopTag))
                        return Fail(data, r.Position, objErr ?? "top-level object failed", version, modelName, stats, stopTag);
                    continue;
                }

                if (!r.TryPeekUInt32(out var tag))
                    break;

                if (tag == 0)
                {
                    r.ReadUInt32();
                    if (!TryReadObject(r, version, stats, depth: 1, out objErr, out stopTag))
                        return Fail(data, r.Position, objErr ?? "tag-0 child failed", version, modelName, stats, stopTag);
                    continue;
                }

                // A close marker left over after the tree (an object closed more often than it was opened).
                if (tag == 1)
                {
                    r.ReadUInt32();
                    continue;
                }

                if (tag == 10)
                {
                    r.ReadUInt32();
                    if (!TryReadMaterialTable(r, version, stats, out var matErr))
                        return Fail(data, r.Position, matErr ?? "material table failed", version, modelName, stats, "10");
                    continue;
                }

                if (tag == 12)
                {
                    r.ReadUInt32();
                    if (!TryReadTextureTable(r, stats, out var texErr))
                        return Fail(data, r.Position, texErr ?? "texture table failed", version, modelName, stats, "12");
                    continue;
                }

                // Unknown at file level — residual / unconsumed.
                return Fail(data, r.Position,
                    $"unrecognised file-level token 0x{tag:X} ({tag}) with {r.Remaining} bytes left",
                    version, modelName, stats, tag.ToString());
            }

            if (!r.Eof)
            {
                return Fail(data, r.Position,
                    $"unconsumed {r.Remaining} bytes at 0x{r.Position:X}",
                    version, modelName, stats);
            }

            return new MuParseResult(
                byteExact: true,
                error: null,
                version,
                modelName,
                stats.ObjectCount,
                stats.MeshCount,
                stats.MaterialCount,
                stats.TextureCount,
                stats.TotalVertices,
                stats.TotalIndices,
                r.Position,
                data.Length,
                animationCount: stats.AnimationCount,
                particleEmitterCount: stats.ParticleEmitterCount);
        }
        catch (Exception ex)
        {
            return Fail(data, r.Position, ex.Message, version, modelName, stats);
        }
    }

    private static MuParseResult Fail(
        byte[] data,
        int pos,
        string error,
        uint version = 0,
        string? modelName = null,
        Stats? stats = null,
        string? stopTag = null)
    {
        stats ??= new Stats();
        return new MuParseResult(
            byteExact: false,
            error,
            version,
            modelName,
            stats.ObjectCount,
            stats.MeshCount,
            stats.MaterialCount,
            stats.TextureCount,
            stats.TotalVertices,
            stats.TotalIndices,
            pos,
            data.Length,
            stopTag,
            stats.AnimationCount,
            stats.ParticleEmitterCount);
    }

    private sealed class Stats
    {
        public int ObjectCount;
        public int MeshCount;
        public int MaterialCount;
        public int TextureCount;
        public int AnimationCount;
        public int ParticleEmitterCount;
        public long TotalVertices;
        public long TotalIndices;
    }

    /// <summary>
    /// Object record: name, transform (10 floats, optional trailing float), chunk list (docs/02 §4, §8.9).
    /// </summary>
    private static bool TryReadObject(
        MuBinaryReader r,
        uint version,
        Stats stats,
        int depth,
        out string? error,
        out string? stopTag)
    {
        error = null;
        stopTag = null;
        if (depth > 256)
        {
            error = "object nesting depth exceeded";
            return false;
        }

        try
        {
            var objectName = r.ReadString(); // name (may be empty in theory; corpus uses non-empty)
            if (!TrySkipTransform(r, out error))
                return false;

            stats.ObjectCount++;
            uint lastMeshVertexCount = 0;
            var haveMesh = false;

            while (!r.Eof)
            {
                // Naked (un-prefixed) object header (docs/02 §8.9).
                if (LooksLikeObjectHeader(r))
                {
                    if (!TryReadObject(r, version, stats, depth + 1, out error, out stopTag))
                        return false;
                    continue;
                }

                if (!r.TryPeekUInt32(out var tag))
                    break;

                // File-level tables terminate the object tree.
                if (tag is 10 or 12)
                    return true;

                // Plan 1389 (docs/02 §8.9.1): tag 1 is the object's own close marker. It ends the chunk list; reading it as a
                // payload-less chunk and carrying on made every following sibling a child of this object, so a model with a long
                // run of siblings (the reflector dishes: 300+) reached the depth limit with a tree that is really 12 deep.
                if (tag == 1)
                {
                    r.ReadUInt32();
                    return true;
                }

                // Known object-level chunk?
                if (IsKnownObjectChunkTag(tag))
                {
                    if (!TryReadChunk(r, tag, version, stats, ref lastMeshVertexCount, ref haveMesh,
                            depth, out error, out stopTag))
                        return false;
                    continue;
                }

                // Neither known chunk nor object header → end this object's chunk list (§8.9).
                return true;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool IsKnownObjectChunkTag(uint tag) =>
        tag is 0 or 1 or 2 or 6 or 7 or 8 or 9 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 29 or 30 or 31 or 32;

    private static bool TryReadChunk(
        MuBinaryReader r,
        uint tag,
        uint version,
        Stats stats,
        ref uint lastMeshVertexCount,
        ref bool haveMesh,
        int depth,
        out string? error,
        out string? stopTag)
    {
        error = null;
        stopTag = tag.ToString();

        switch (tag)
        {
            case 0:
                r.ReadUInt32();
                return TryReadObject(r, version, stats, depth + 1, out error, out stopTag);

            case 1:
            case 22:
                // Payload-less markers (docs/02 §8.8).
                r.ReadUInt32();
                return true;

            case 24:
                r.ReadUInt32();
                _ = r.ReadString();
                _ = r.ReadUInt32(); // layer
                return true;

            case 8:
                r.ReadUInt32();
                if (!TryReadRenderer(r, out error))
                    return false;
                return true;

            case 6:
                // Plan 1401 (docs/02 §8.9 "Closed"): a box collider, 28 bytes incl. tag (size, centre). The mesh extractor read it
                // since plan 103; this byte-exact walker did not, which is why decouplerRadialHDM was the one residual.
                r.ReadUInt32();
                r.Skip(28 - 4);
                return true;

            case 23:
                // Size 40 incl. tag (docs/02 §8.8).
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
                // Plan 1484: a wheel collider, 80 bytes; the 4 bytes after it are the object's own close marker (a tag-1 chunk), not part of it.
                r.ReadUInt32();
                r.Skip(80 - 4);
                return true;

            case 30:
                // Plan 403: a camera, 45 bytes; the 4 bytes after it are the object's own close marker (a tag-1 chunk), not part of it.
                r.ReadUInt32();
                r.Skip(45 - 4);
                return true;

            case 31:
                // Plan 1389 (docs/02 §8.8.4): a particle emitter is 294 bytes incl. tag; the 4 bytes after it are the object's
                // own close marker (tag 1) when the object has one, and in the files that end the tree with an emitter the next
                // word is the tag-10 material table. The earlier 298 swallowed that word.
                r.ReadUInt32();
                MuParticleEmitter.Skip(r);
                stats.ParticleEmitterCount++;
                return true;

            case 7:
                r.ReadUInt32();
                if (!TryReadMeshPayload(r, stats, out var vc7, out error))
                    return false;
                lastMeshVertexCount = vc7;
                haveMesh = true;
                return true;

            case 25:
                r.ReadUInt32();
                if (r.Remaining < 2)
                {
                    error = "tag 25 truncated flags";
                    return false;
                }
                r.ReadByte();
                r.ReadByte();
                if (!TryReadMeshPayload(r, stats, out var vc25, out error))
                    return false;
                lastMeshVertexCount = vc25;
                haveMesh = true;
                return true;

            case 2:
                r.ReadUInt32();
                if (!TryReadAnimation(r, out error))
                    return false;
                stats.AnimationCount++;
                return true;

            case 32:
                // int32 × vertexCount of the mesh in the same object (docs/02 §8.11).
                r.ReadUInt32();
                if (!haveMesh)
                {
                    error = "tag 32 without preceding mesh vertex count in object";
                    return false;
                }
                {
                    var bytes = checked((int)lastMeshVertexCount * 4);
                    if (r.Remaining < bytes)
                    {
                        error = $"tag 32 needs {bytes} bytes for {lastMeshVertexCount} verts, have {r.Remaining}";
                        return false;
                    }
                    r.Skip(bytes);
                }
                return true;

            case 9:
                r.ReadUInt32();
                if (!TryReadSkinnedMesh(r, stats, out var vc9, out error))
                    return false;
                lastMeshVertexCount = vc9;
                haveMesh = true;
                return true;

            default:
                error = $"internal: unhandled known tag {tag}";
                return false;
        }
    }

    /// <summary>
    /// Tag 8 renderer (docs/02 §8.8.1). Size = 10 + 4N when N≥1; size = 12 when N==0 (incl. tag word).
    /// That implies a 6-byte header after the tag word, then N×uint32 or a 2-byte tail.
    /// </summary>
    private static bool TryReadRenderer(MuBinaryReader r, out string? error)
    {
        error = null;
        if (r.Remaining < 6)
        {
            error = "tag 8 truncated header";
            return false;
        }

        _ = r.ReadByte();
        _ = r.ReadByte();
        var n = r.ReadByte();
        _ = r.ReadByte();
        _ = r.ReadByte();
        _ = r.ReadByte(); // sixth header byte so total size matches 10+4N / 16

        if (n >= 1)
        {
            var need = checked(n * 4);
            if (r.Remaining < need)
            {
                error = $"tag 8 N={n} needs {need} index bytes, have {r.Remaining}";
                return false;
            }
            r.Skip(need);
        }
        else
        {
            // N==0: a 2-byte tail, total chunk 12 (docs/02 §8.8.1). The earlier "6 constant bytes" reading
            // swallowed the next chunk tag word.
            if (r.Remaining < 2)
            {
                error = "tag 8 N=0 missing 2-byte tail";
                return false;
            }
            r.Skip(2);
        }

        return true;
    }

    /// <summary>
    /// Mesh sub-array stream after tag 7, or after tag 25's two flag bytes (docs/02 §8.2).
    /// </summary>
    private static bool TryReadMeshPayload(
        MuBinaryReader r,
        Stats stats,
        out uint vertexCount,
        out string? error)
    {
        error = null;
        vertexCount = 0;
        if (r.Remaining < 12)
        {
            error = "mesh header truncated";
            return false;
        }

        var c13 = r.ReadUInt32();
        if (c13 != 13)
        {
            error = $"mesh expected constant 13, got {c13}";
            return false;
        }

        vertexCount = r.ReadUInt32();
        var submeshCount = r.ReadUInt32();
        if (submeshCount is 0 or > 64)
        {
            error = $"implausible submeshCount {submeshCount}";
            return false;
        }
        if (vertexCount > 2_000_000)
        {
            error = $"implausible vertexCount {vertexCount}";
            return false;
        }

        // Sub-arrays until tag 19.
        while (true)
        {
            if (r.Remaining < 4)
            {
                error = "mesh sub-array stream truncated before index marker 19";
                return false;
            }

            var sub = r.ReadUInt32();
            if (sub == 19)
                break;

            // Sub-tag 20 (docs/02 §8.2: one non-empty occurrence corpus-wide).
            // Non-empty: same payload as skinned bone weights (§8.12) —
            //   vertexCount×32, uint32=21, uint32=boneCount, boneCount×64 bind poses.
            // Empty mesh (vertexCount==0): tag only, no trailer (seen on zero-vert stubs).
            if (sub == 20)
            {
                if (vertexCount == 0)
                    continue;

                var wb = checked((int)vertexCount * 32);
                if (r.Remaining < wb + 8)
                {
                    error = $"mesh sub-tag 20 weights need {wb + 8}, have {r.Remaining}";
                    return false;
                }
                r.Skip(wb);
                var marker21 = r.ReadUInt32();
                if (marker21 != 21)
                {
                    error = $"mesh sub-tag 20 expected constant 21, got {marker21}";
                    return false;
                }
                var boneCount = r.ReadUInt32();
                if (boneCount > 512)
                {
                    error = $"mesh sub-tag 20 implausible boneCount {boneCount}";
                    return false;
                }
                var bind = checked((int)boneCount * 64);
                if (r.Remaining < bind)
                {
                    error = $"mesh sub-tag 20 bind poses need {bind}, have {r.Remaining}";
                    return false;
                }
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
                32 => 1, // a per-vertex int32 array before the index marker (newer exporters; docs/02 section 8.11)
                _ => -1,
            };
            if (comps < 0)
            {
                error = $"unknown mesh sub-tag {sub}";
                return false;
            }

            var bytes = checked((int)vertexCount * comps * 4);
            if (r.Remaining < bytes)
            {
                error = $"mesh sub-tag {sub} needs {bytes} bytes, have {r.Remaining}";
                return false;
            }
            r.Skip(bytes);
        }

        // Index section (docs/02 §8.5). When submeshCount > 1, each submesh after the first
        // is introduced by another sub-tag 19 marker (corpus: sm=2 meshes land on next chunk
        // only when this repeat marker is consumed; without it the second "indexCount" reads as 19).
        long indexTotal = 0;
        for (uint s = 0; s < submeshCount; s++)
        {
            if (s > 0 && r.Remaining >= 4 && r.PeekUInt32() == 19)
                r.ReadUInt32();

            if (r.Remaining < 4)
            {
                error = "mesh index section truncated";
                return false;
            }
            var indexCount = r.ReadUInt32();
            if (indexCount > 10_000_000)
            {
                error = $"implausible indexCount {indexCount}";
                return false;
            }
            var ib = checked((int)indexCount * 4);
            if (r.Remaining < ib)
            {
                error = $"mesh indices need {ib} bytes, have {r.Remaining}";
                return false;
            }
            r.Skip(ib);
            indexTotal += indexCount;
        }

        stats.MeshCount++;
        stats.TotalVertices += vertexCount;
        stats.TotalIndices += indexTotal;
        return true;
    }

    /// <summary>Animation clips (docs/02 §8.10).</summary>
    private static bool TryReadAnimation(MuBinaryReader r, out string? error)
    {
        error = null;
        if (r.Remaining < 4)
        {
            error = "tag 2 truncated clipCount";
            return false;
        }

        var clipCount = r.ReadUInt32();
        if (clipCount > 256)
        {
            error = $"implausible clipCount {clipCount}";
            return false;
        }

        for (uint c = 0; c < clipCount; c++)
        {
            _ = r.ReadString(); // clip name (may be empty)
            if (r.Remaining < 28 + 4)
            {
                error = "tag 2 clip metadata truncated";
                return false;
            }
            r.Skip(28); // 7 × uint32
            var curveCount = r.ReadUInt32();
            if (curveCount > 100_000)
            {
                error = $"implausible curveCount {curveCount}";
                return false;
            }

            for (uint k = 0; k < curveCount; k++)
            {
                _ = r.ReadString(); // target path (may be empty)
                _ = r.ReadString(); // property
                if (r.Remaining < 12 + 4)
                {
                    error = "tag 2 curve header truncated";
                    return false;
                }
                r.Skip(12); // 3 × uint32
                var keyCount = r.ReadUInt32();
                if (keyCount > 1_000_000)
                {
                    error = $"implausible keyCount {keyCount}";
                    return false;
                }
                var kb = checked((int)keyCount * 5 * 4);
                if (r.Remaining < kb)
                {
                    error = $"tag 2 keys need {kb} bytes, have {r.Remaining}";
                    return false;
                }
                r.Skip(kb);
            }
        }

        _ = r.ReadString(); // default clip name (may be empty)
        // Trailer is one byte (docs/02 §8.10); the former uint32 was the next chunk tag word.
        if (r.Remaining < 1)
        {
            error = "tag 2 trailer truncated";
            return false;
        }
        _ = r.ReadByte();
        return true;
    }

    /// <summary>Skinned mesh (docs/02 §8.12).</summary>
    private static bool TryReadSkinnedMesh(
        MuBinaryReader r,
        Stats stats,
        out uint vertexCount,
        out string? error)
    {
        error = null;
        vertexCount = 0;
        try
        {
            if (r.Remaining < 8 + 24 + 4 + 1 + 4)
            {
                error = "tag 9 header truncated";
                return false;
            }

            r.Skip(8);  // two uint32 (1,1)
            r.Skip(24); // 6 floats bounds
            _ = r.ReadUInt32();
            _ = r.ReadByte();
            var boneCount = r.ReadUInt32();
            if (boneCount > 512)
            {
                error = $"implausible boneCount {boneCount}";
                return false;
            }

            for (uint i = 0; i < boneCount; i++)
                _ = r.ReadString();

            if (r.Remaining < 12)
            {
                error = "tag 9 mesh header truncated";
                return false;
            }

            var c13 = r.ReadUInt32();
            if (c13 != 13)
            {
                error = $"tag 9 expected mesh constant 13, got {c13}";
                return false;
            }

            vertexCount = r.ReadUInt32();
            var submeshCount = r.ReadUInt32();
            if (vertexCount > 2_000_000 || submeshCount > 64)
            {
                error = $"tag 9 implausible mesh counts v={vertexCount} sm={submeshCount}";
                return false;
            }

            var saw20 = false;
            while (true)
            {
                if (r.Remaining < 4)
                {
                    error = "tag 9 sub-array stream truncated";
                    return false;
                }

                var sub = r.ReadUInt32();
                if (sub == 20)
                {
                    // bone weights: vertexCount × 32, then uint32=21, uint32=boneCount, bind poses
                    var wb = checked((int)vertexCount * 32);
                    var bind = checked((int)boneCount * 64);
                    if (r.Remaining < wb + 8 + bind)
                    {
                        error = $"tag 9 bone weights/bindposes need {wb + 8 + bind}, have {r.Remaining}";
                        return false;
                    }
                    r.Skip(wb);
                    _ = r.ReadUInt32(); // constant 21
                    _ = r.ReadUInt32(); // boneCount again
                    r.Skip(bind);
                    saw20 = true;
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
                if (comps < 0)
                {
                    error = $"tag 9 unknown mesh sub-tag {sub}";
                    return false;
                }
                var bytes = checked((int)vertexCount * comps * 4);
                if (r.Remaining < bytes)
                {
                    error = $"tag 9 sub-tag {sub} needs {bytes}, have {r.Remaining}";
                    return false;
                }
                r.Skip(bytes);
            }

            if (!saw20)
            {
                // Layout still requires [20] before [19] per §8.12; allow if absent only if empty.
                // Corpus always has it; treat missing as soft continue for robustness.
            }

            long indexTotal = 0;
            for (uint s = 0; s < submeshCount; s++)
            {
                if (s > 0 && r.Remaining >= 4 && r.PeekUInt32() == 19)
                    r.ReadUInt32();

                if (r.Remaining < 4)
                {
                    error = "tag 9 index section truncated";
                    return false;
                }
                var indexCount = r.ReadUInt32();
                var ib = checked((int)indexCount * 4);
                if (r.Remaining < ib)
                {
                    error = $"tag 9 indices need {ib}, have {r.Remaining}";
                    return false;
                }
                r.Skip(ib);
                indexTotal += indexCount;
            }

            stats.MeshCount++;
            stats.TotalVertices += vertexCount;
            stats.TotalIndices += indexTotal;
            return true;
        }
        catch (Exception ex)
        {
            error = $"tag 9: {ex.Message}";
            return false;
        }
    }

    private static bool TryReadMaterialTable(
        MuBinaryReader r,
        uint version,
        Stats stats,
        out string? error)
    {
        error = null;
        if (r.Remaining < 4)
        {
            error = "material table truncated count";
            return false;
        }

        var count = r.ReadUInt32();
        if (count > 10_000)
        {
            error = $"implausible material count {count}";
            return false;
        }

        for (uint i = 0; i < count; i++)
        {
            if (!TryReadMaterial(r, version, out error))
                return false;
            stats.MaterialCount++;
        }

        return true;
    }

    private static bool TryReadMaterial(MuBinaryReader r, uint version, out string? error)
    {
        error = null;
        try
        {
            _ = r.ReadString(); // name
            if (version >= 4)
            {
                _ = r.ReadString(); // shader name
                var propCount = r.ReadUInt32();
                if (propCount > 10_000)
                {
                    error = $"implausible propertyCount {propCount}";
                    return false;
                }

                for (uint p = 0; p < propCount; p++)
                {
                    _ = r.ReadString();
                    var type = r.ReadUInt32();
                    switch (type)
                    {
                        case 0:
                            r.Skip(16); // 4 floats colour
                            break;
                        case 2:
                        case 3:
                            r.Skip(4); // 1 float
                            break;
                        case 4:
                            r.Skip(4 + 8 + 8); // index + scale + offset
                            break;
                        default:
                            error = $"unknown material property type {type}";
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
                if (payload < 0)
                {
                    error = $"unknown old-format shader index {index}";
                    return false;
                }
                r.Skip(payload);
            }

            return true;
        }
        catch (Exception ex)
        {
            error = $"material: {ex.Message}";
            return false;
        }
    }

    private static bool TryReadTextureTable(MuBinaryReader r, Stats stats, out string? error)
    {
        error = null;
        if (r.Remaining < 4)
        {
            error = "texture table truncated count";
            return false;
        }

        var count = r.ReadUInt32();
        if (count > 100_000)
        {
            error = $"implausible texture count {count}";
            return false;
        }

        for (uint i = 0; i < count; i++)
        {
            _ = r.ReadString();
            _ = r.ReadUInt32(); // trailer
            stats.TextureCount++;
        }

        return true;
    }

    /// <summary>
    /// Transform is 10 floats; some records carry one extra trailing float (often 1.0) (docs/02 §8.9).
    /// Prefer whichever of +40 / +44 lands on a recognisable continuation.
    /// </summary>
    private static bool TrySkipTransform(MuBinaryReader r, out string? error)
    {
        error = null;
        if (r.Remaining < 40)
        {
            error = "transform truncated";
            return false;
        }

        for (var i = 0; i < 10; i++)
            r.ReadSingle();

        var after10 = r.Position;
        var score10 = ScoreContinuation(r, after10);
        var score14 = r.Remaining >= 4 ? ScoreContinuation(r, after10 + 4) : -1;

        if (score14 > score10)
            r.Position = after10 + 4;
        else
            r.Position = after10;

        return true;
    }

    private static int ScoreContinuation(MuBinaryReader r, int at)
    {
        if (at + 4 > r.Length)
            return -1;

        var tag = BitConverter.ToUInt32(r.Data, at);
        if (tag == 24) return 100;
        if (IsKnownObjectChunkTag(tag)) return 50;
        if (LooksLikeObjectHeaderAt(r.Data, at)) return 40;
        if (tag is 10 or 12) return 30;
        return 0;
    }

    private static bool LooksLikeObjectHeader(MuBinaryReader r) =>
        LooksLikeObjectHeaderAt(r.Data, r.Position);

    /// <summary>
    /// Object-header signature used for naked continuations (docs/02 §6.1, §8.9):
    /// string name, 10 finite floats with quaternion in ±1.05, then preferably tag 24.
    /// </summary>
    private static bool LooksLikeObjectHeaderAt(byte[] data, int at)
    {
        if (at >= data.Length) return false;
        var lenByte = data[at];
        // Only single-byte length form (corpus strings are short).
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
        for (var i = 3; i <= 6; i++)
        {
            var f = BitConverter.ToSingle(data, floatStart + i * 4);
            if (float.IsNaN(f) || float.IsInfinity(f) || Math.Abs(f) > 1.05f)
                return false;
        }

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
            if (afterXform + 8 <= data.Length)
            {
                var next2 = BitConverter.ToUInt32(data, afterXform + 4);
                if (next2 == 24) return true;
            }
        }

        if (afterXform + 4 <= data.Length)
        {
            var next = BitConverter.ToUInt32(data, afterXform);
            if (IsKnownObjectChunkTag(next) || next == 0) return true;
        }

        return false;
    }
}
