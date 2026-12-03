// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Model;

/// <summary>
/// Neutral mesh/material extract from .mu (docs/02 §7–§8). Reuses the same structural rules as
/// <see cref="MuReader"/> but retains geometry and material property data. No Unity types.
/// </summary>
public static class MuMeshExtractor
{
    public const uint Magic = MuReader.Magic;

    public static ModelExtract ExtractFile(string path)
    {
        Guard.ThrowIfNullOrEmpty(path);
        return Extract(File.ReadAllBytes(path));
    }

    public static ModelExtract Extract(byte[] data)
    {
        Guard.ThrowIfNull(data);
        if (data.Length < 8)
            throw new InvalidDataException("file too short for .mu header");

        var r = new MuBinaryReader(data);
        var magic = r.ReadUInt32();
        if (magic != Magic)
            throw new InvalidDataException($"bad magic 0x{magic:X8}");
        var version = r.ReadUInt32();
        var modelName = r.ReadString();

        var meshes = new List<MeshData>();
        var materials = new List<MaterialData>();
        var textures = new List<string>();
        var animations = new List<ModelAnimation>();
        float[]? rootScale = null;
        float[]? rootRotation = null;
        ObjectNode? rootObject = null;
        var diag = new ExtractDiagnostics();

        // Root object
        if (!TryReadObjectNode(r, version, meshes, animations, diag, depth: 0, out rootObject, out var err))
            throw new InvalidDataException(err ?? "root object failed");

        // Extract root scale and rotation from the root object for backward compatibility
        // Plan 527: the three Mk3 cargo bays carry +90 degrees about X on the root object and -90 on their main child, which cancel and leave the bay lying along Z
        // (the Mk2 bays carry the -90 once, on the child, and are right). A root that tilts the part axis and is undone by a child is authoring-scene residue and is not applied.
        if (rootObject != null && TiltsPartAxis(rootObject.Rotation) && rootObject.Meshes.Count == 0
            && rootObject.Children.Any(c => SameTurn(c.Rotation, rootObject.Rotation)))
            rootObject = rootObject.WithRotation(new float[] { 0, 0, 0, 1 });
        if (rootObject != null)
        {
            rootScale = rootObject.Scale;
            rootRotation = rootObject.Rotation;
        }

        while (!r.Eof)
        {
            // §8.9: recognise naked (un-prefixed) valid object headers at the file level too.
            if (LooksLikeObjectHeader(r))
            {
                diag.RecoveredObjectHeaders++;
                if (!TryReadObjectNode(r, version, meshes, animations, diag, depth: 1, out var siblingObject, out err))
                    throw new InvalidDataException(err ?? "object failed");
                // Note: sibling objects at file level are not added to rootObject.Children
                // They are separate top-level objects (rare in practice)
                continue;
            }

            if (!r.TryPeekUInt32(out var tag))
                break;

            if (tag == 0)
            {
                r.ReadUInt32();
                if (!TryReadObjectNode(r, version, meshes, animations, diag, depth: 1, out var tag0Object, out err))
                    throw new InvalidDataException(err ?? "tag-0 object failed");
                // Note: tag-0 objects at file level are not added to rootObject.Children
                continue;
            }

            // A close marker left over after the tree (docs/02 §8.9.1, plan 1389).
            if (tag == 1)
            {
                r.ReadUInt32();
                continue;
            }

            if (tag == 10)
            {
                r.ReadUInt32();
                if (!TryReadMaterialTable(r, version, materials, out err))
                    throw new InvalidDataException(err ?? "materials failed");
                continue;
            }

            if (tag == 12)
            {
                r.ReadUInt32();
                if (!TryReadTextureTable(r, textures, out err))
                    throw new InvalidDataException(err ?? "textures failed");
                continue;
            }

            // Stop at unrecognised file-level token (same as structural reader residual policy).
            break;
        }

        return new ModelExtract(modelName, version, meshes, materials, textures, rootScale, rootRotation, rootObject, animations,
            recoveredObjectHeaders: diag.RecoveredObjectHeaders, lightChunks: diag.LightChunks);
    }

    /// <summary>True when the quaternion (xyzw) turns the +Y axis off +Y (a pitch or roll, not a yaw).</summary>
    private static bool TiltsPartAxis(float[] q)
    {
        if (q.Length < 4) return false;
        // the Y component of the rotated +Y axis is 1 - 2(x^2 + z^2)
        var ny = 1.0 - 2.0 * ((double)q[0] * q[0] + (double)q[2] * q[2]);
        return ny < 0.99;
    }

    private static bool SameTurn(float[] a, float[] b)
    {
        if (a.Length < 4 || b.Length < 4) return false;
        // a is the inverse of b when a = conjugate(b): the dot of a with conjugate(b) is 1 (or -1, the same turn)
        var dot = -(double)a[0] * b[0] - (double)a[1] * b[1] - (double)a[2] * b[2] + (double)a[3] * b[3];
        return System.Math.Abs(System.Math.Abs(dot) - 1.0) < 1e-3;
    }

    /// <summary>
    /// Per-extract mutable diagnostics. One instance is created per <see cref="Extract"/> call and passed down
    /// the recursion, so concurrent extracts share nothing.
    /// </summary>
    private sealed class ExtractDiagnostics
    {
        public int RecoveredObjectHeaders;
        public readonly List<RawLightChunk> LightChunks = new();
    }

    /// <summary>
    /// Parse mesh payload starting at constant <c>13</c> (after tag 7 or tag 25 flags).
    /// Exposed for hand-built fixture tests.
    /// </summary>
    public static MeshData ParseMeshPayload(MuBinaryReader r, bool isCollision = false)
    {
        if (!TryReadMeshPayload(r, null, isCollision, isSkinned: false, out var mesh, out var error) || mesh is null)
            throw new InvalidDataException(error ?? "mesh payload failed");
        return mesh;
    }

    /// <summary>Build a minimal mesh payload buffer (starts at constant 13) for unit tests.</summary>
    public static byte[] BuildTestMeshPayload(
        float[] positionsXyz,
        int[] triangleIndices,
        float[]? normals = null,
        float[]? uv0 = null)
    {
        var vc = positionsXyz.Length / 3;
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(13u);
        w.Write((uint)vc);
        w.Write(1u); // submeshCount
        w.Write(14u);
        foreach (var f in positionsXyz)
            w.Write(f);
        if (uv0 is not null)
        {
            w.Write(15u);
            foreach (var f in uv0)
                w.Write(f);
        }

        if (normals is not null)
        {
            w.Write(17u);
            foreach (var f in normals)
                w.Write(f);
        }

        w.Write(19u);
        w.Write((uint)triangleIndices.Length);
        foreach (var i in triangleIndices)
            w.Write((uint)i);
        return ms.ToArray();
    }

    private static bool TryReadObjectNode(
        MuBinaryReader r,
        uint version,
        List<MeshData> allMeshes,
        List<ModelAnimation> allAnimations,
        ExtractDiagnostics diag,
        int depth,
        out ObjectNode? node,
        out string? error,
        string parentPath = "")
    {
        error = null;
        node = null;
        if (depth > 256)
        {
            error = "object nesting depth exceeded";
            return false;
        }

        try
        {
            var objectName = r.ReadString();
            var currentPath = string.IsNullOrEmpty(parentPath)
                ? objectName
                : parentPath + "/" + objectName;
            if (!TryReadTransform(r, out var position, out var rotation, out var scale, out error))
                return false;

            var objectMeshes = new List<MeshData>();
            var children = new List<ObjectNode>();

            uint lastVc = 0;
            var haveMesh = false;
            int[]? rendererMaterials = null;
            Periapsis.Data.Scene.SceneBoxCollider? boxCollider = null;
            Periapsis.Data.Scene.SceneWheelCollider? wheelCollider = null;
            LightData? light = null;
            MuParticleEmitter? emitter = null;
            var goTag = "Untagged";
            uint goLayer = 0;
            List<RawObjectChunk>? rawColliders = null;

            while (!r.Eof)
            {
                // §8.9: recognise naked (un-prefixed) valid object headers as well as tag-0 children.
                if (LooksLikeObjectHeader(r))
                {
                    diag.RecoveredObjectHeaders++;
                    if (!TryReadObjectNode(r, version, allMeshes, allAnimations, diag, depth + 1, out var childNode, out error, currentPath))
                        return false;
                    if (childNode != null)
                        children.Add(childNode);
                    continue;
                }

                if (!r.TryPeekUInt32(out var tag))
                    break;

                // §8.9.1: tag 1 is the object close marker
                if (tag == 1)
                {
                    r.ReadUInt32();
                    break;
                }

                if (tag is 10 or 12)
                    break;

                if (!IsKnownObjectChunkTag(tag))
                    break;

                // Plan 103 (docs/02 §8.9): tag 6 is a box collider, size then centre (6 floats).
                if (tag == 6)
                {
                    r.ReadUInt32();
                    if (r.Remaining < 24)
                    {
                        error = "tag 6 truncated";
                        return false;
                    }
                    var bs = ReadFloats(r, 3);
                    var bc = ReadFloats(r, 3);
                    boxCollider = new Periapsis.Data.Scene.SceneBoxCollider(
                        new Periapsis.Data.Scene.PrimitiveColliderCommon(0, 0, 0, 0, false, true),
                        bs[0], bs[1], bs[2], bc[0], bc[1], bc[2]);
                    continue;
                }

                // Plan 214 (docs/28): keep the tag-24 string and layer, and the payloads of the small collider chunks
                // (26-30) that were skipped until now, so a consumer can tell a ladder and read its collider.
                // Plan 1444: keep the tag-31 particle emitter (docs/02 §8.8.4) on its object.
                if (tag == 31)
                {
                    if (r.Remaining < 4 + MuParticleEmitter.PayloadBytes)
                    {
                        error = "tag 31 truncated";
                        return false;
                    }
                    r.ReadUInt32();
                    emitter = MuParticleEmitter.Read(r);
                    continue;
                }

                if (tag == 24)
                {
                    r.ReadUInt32();
                    goTag = r.ReadString();
                    goLayer = r.ReadUInt32();
                    continue;
                }

                if (tag is 26 or 27 or 28 or 29 or 30)
                {
                    // Plan 1484: a wheel collider is 80 bytes incl. tag (it was 84: the object's own close marker was read as its last word, so the objects after it became its children).
                    var size = tag switch { 26 => 21, 29 => 80, 30 => 45, _ => 29 };
                    if (r.Remaining < size)
                    {
                        error = $"tag {tag} truncated";
                        return false;
                    }
                    var payload = new byte[size - 4];
                    Array.Copy(r.Data, r.Position + 4, payload, 0, payload.Length);
                    r.Skip(size);
                    (rawColliders ??= new List<RawObjectChunk>()).Add(new RawObjectChunk(tag, payload));
                    // Plan 1799: a wheel collider's 19 floats are kept on the object (SceneWheelCollider); the raw bytes stay for the other readers.
                    if (tag == 29)
                        wheelCollider = WheelColliderPayload(payload);
                    continue;
                }

                if (!TryReadChunkForNode(r, tag, version, allMeshes, objectMeshes, allAnimations, diag, ref lastVc, ref haveMesh, depth, objectName, children, ref rendererMaterials, ref light, out error, currentPath))
                    return false;
            }

            node = new ObjectNode(
                objectName,
                position ?? new float[3],
                rotation ?? new float[4],
                scale ?? new float[] { 1, 1, 1 },
                objectMeshes,
                children,
                light: light,
                boxCollider: boxCollider,
                materialIndices: rendererMaterials,
                gameObjectTag: goTag,
                gameObjectLayer: goLayer,
                rawChunks: rawColliders)
            {
                ParticleEmitter = emitter,
                WheelCollider = wheelCollider,
            };

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Tag 23 (docs/02 §8.8.3): type, intensity, range, colour RGBA, culling mask, spot angle. Labels per the spec:
    /// layout [P]; the file stores no enabled flag, so <see cref="LightData.Enabled"/> is left at its default.
    /// A non-finite or out-of-range angle word (format version 1 stores the integer 1 there) decodes as 0 = unused.
    /// </summary>
    internal static LightData DecodeLight(uint[] words)
    {
        static float F(uint w) => BitConverter.Int32BitsToSingle(unchecked((int)w));
        var angle = F(words[8]);
        return new LightData
        {
            Type = unchecked((int)words[0]),
            Enabled = true,
            Intensity = F(words[1]),
            Range = F(words[2]),
            ColorR = F(words[3]),
            ColorG = F(words[4]),
            ColorB = F(words[5]),
            ColorA = F(words[6]),
            CullingMask = words[7],
            SpotAngle = float.IsFinite(angle) && angle >= 1f && angle <= 180f ? angle : 0f,
        };
    }

    private static bool IsKnownObjectChunkTag(uint tag) =>
        tag is 0 or 1 or 2 or 6 or 7 or 8 or 9 or 22 or 23 or 24 or 25 or 26 or 27 or 28 or 29 or 30 or 31 or 32;

    /// <summary>
    /// Read a chunk and add meshes to the object-specific list, children to the children list.
    /// Also adds meshes to the global list for backward compatibility.
    /// </summary>
    private static bool TryReadChunkForNode(
        MuBinaryReader r,
        uint tag,
        uint version,
        List<MeshData> allMeshes,
        List<MeshData> objectMeshes,
        List<ModelAnimation> allAnimations,
        ExtractDiagnostics diag,
        ref uint lastVc,
        ref bool haveMesh,
        int depth,
        string objectName,
        List<ObjectNode> children,
        ref int[]? rendererMaterials,
        ref LightData? light,
        out string? error,
        string ownerPath = "")
    {
        error = null;
        switch (tag)
        {
            case 0:
                r.ReadUInt32();
                if (!TryReadObjectNode(r, version, allMeshes, allAnimations, diag, depth + 1, out var childNode, out error, ownerPath))
                    return false;
                if (childNode != null)
                    children.Add(childNode);
                return true;
            case 1:
            case 22:
                r.ReadUInt32();
                return true;
            case 24:
                r.ReadUInt32();
                _ = r.ReadString();
                _ = r.ReadUInt32();
                return true;
            case 8:
                r.ReadUInt32();
                return TryReadRenderer(r, version, out rendererMaterials, out error);
            case 23:
            {
                r.ReadUInt32();
                if (r.Remaining < 36)
                {
                    error = "tag 23 truncated";
                    return false;
                }
                var words = new uint[9];
                for (var i = 0; i < 9; i++)
                    words[i] = r.ReadUInt32();
                diag.LightChunks.Add(new RawLightChunk(objectName, words));
                light = DecodeLight(words);
                return true;
            }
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
                // (Plan 1799: tags 26 to 30 are kept raw by the object loop, which reads the wheel collider's floats; this case is not reached.)
                r.ReadUInt32();
                r.Skip(80 - 4);
                return true;
            case 30:
                r.ReadUInt32();
                r.Skip(49 - 4);
                return true;
            case 31:
                // docs/02 §8.8.4 (plan 1389): 294 bytes incl. tag; the 4 after it are the close marker or the tag-10 table.
                r.ReadUInt32();
                MuParticleEmitter.Skip(r);
                return true;
            case 7:
                r.ReadUInt32();
                if (!TryReadMeshPayload(r, objectName, isCollision: false, isSkinned: false, out var m7, out error) || m7 is null)
                    return false;
                allMeshes.Add(m7);
                objectMeshes.Add(m7);
                lastVc = (uint)m7.VertexCount;
                haveMesh = true;
                return true;
            case 25:
                r.ReadUInt32();
                if (r.Remaining < 2)
                {
                    error = "tag 25 truncated";
                    return false;
                }
                r.ReadByte();
                r.ReadByte();
                if (!TryReadMeshPayload(r, objectName, isCollision: true, isSkinned: false, out var m25, out error) || m25 is null)
                    return false;
                allMeshes.Add(m25);
                objectMeshes.Add(m25);
                lastVc = (uint)m25.VertexCount;
                haveMesh = true;
                return true;
            case 2:
                r.ReadUInt32();
                if (!TryReadAnimationData(r, out var anim, out error, ownerPath))
                    return false;
                if (anim is not null)
                    allAnimations.Add(anim);
                return true;
            case 32:
                r.ReadUInt32();
                if (!haveMesh)
                {
                    error = "tag 32 without mesh";
                    return false;
                }
                r.Skip(checked((int)lastVc * 4));
                return true;
            case 9:
                r.ReadUInt32();
                if (!TryReadSkinnedMesh(r, allMeshes, objectName, out var vc9, out error))
                    return false;
                // Also add to objectMeshes (TryReadSkinnedMesh adds to allMeshes)
                if (allMeshes.Count > 0)
                    objectMeshes.Add(allMeshes[allMeshes.Count - 1]);
                lastVc = vc9;
                haveMesh = true;
                return true;
            default:
                error = $"unhandled tag {tag}";
                return false;
        }
    }

    private static bool TryReadMeshPayload(MuBinaryReader r, string? objectName, bool isCollision, bool isSkinned, out MeshData? mesh, out string? error, int[]? materialIndices = null, string[]? boneNames = null)
    {
        error = null;
        mesh = null;
        SkinData? skin = null;
        if (r.Remaining < 12)
        {
            error = "mesh header truncated";
            return false;
        }

        var c13 = r.ReadUInt32();
        if (c13 != 13)
        {
            error = $"expected 13, got {c13}";
            return false;
        }

        var vertexCount = r.ReadUInt32();
        var submeshCount = r.ReadUInt32();
        if (submeshCount is 0 or > 64 || vertexCount > 2_000_000)
        {
            error = $"bad counts v={vertexCount} sm={submeshCount}";
            return false;
        }

        float[]? positions = null;
        float[]? normals = null;
        float[]? tangents = null;
        float[]? uv0 = null;
        float[]? uv1 = null;

        while (true)
        {
            if (r.Remaining < 4)
            {
                error = "sub-array truncated";
                return false;
            }

            var sub = r.ReadUInt32();
            if (sub == 19)
                break;

            if (sub == 20)
            {
                if (vertexCount == 0)
                    continue;
                var wb = checked((int)vertexCount * 32);
                if (r.Remaining < wb + 8)
                {
                    error = "sub-tag 20 truncated";
                    return false;
                }
                var weights = new float[checked((int)vertexCount * 4)];
                var indices = new int[checked((int)vertexCount * 4)];
                for (var v = 0; v < vertexCount; v++)
                {
                    // Four (bone index, weight) pairs, 8 bytes each (measured: the pairs' weights sum to 1 in every vertex of the corpus; docs/02 §8.12).
                    for (var k = 0; k < 4; k++)
                    {
                        indices[v * 4 + k] = unchecked((int)r.ReadUInt32());
                        weights[v * 4 + k] = r.ReadSingle();
                    }
                }
                _ = r.ReadUInt32();
                var boneCount = r.ReadUInt32();
                var bind = ReadFloats(r, checked((int)boneCount * 16));
                if (boneNames is { Length: > 0 } && boneNames.Length == boneCount)
                    skin = new SkinData(boneNames, weights, indices, bind);
                continue;
            }

            var comps = sub switch
            {
                14 => 3,
                15 => 2,
                16 => 2,
                17 => 3,
                18 => 4,
                // A per-vertex int32 array (all -1) written before the index marker by the newer exporter the ReStock models came from (docs/02 section 8.11); skipped
                32 => 1,
                _ => -1,
            };
            if (comps < 0)
            {
                error = $"unknown sub-tag {sub}";
                return false;
            }

            var n = checked((int)vertexCount * comps);
            var arr = ReadFloats(r, n);
            switch (sub)
            {
                case 14: positions = arr; break;
                case 15: uv0 = arr; break;
                case 16: uv1 = arr; break;
                case 17: normals = arr; break;
                case 18: tangents = arr; break;
            }
        }

        if (positions is null && vertexCount > 0)
        {
            error = "mesh missing positions (sub-tag 14)";
            return false;
        }

        positions ??= Array.Empty<float>();

        var submeshes = new List<SubmeshData>((int)submeshCount);
        for (uint s = 0; s < submeshCount; s++)
        {
            if (s > 0 && r.Remaining >= 4 && r.PeekUInt32() == 19)
                r.ReadUInt32();
            if (r.Remaining < 4)
            {
                error = "index section truncated";
                return false;
            }
            var indexCount = r.ReadUInt32();
            var indices = new int[indexCount];
            for (uint i = 0; i < indexCount; i++)
                indices[i] = unchecked((int)r.ReadUInt32());
            submeshes.Add(new SubmeshData(indices));
        }

        mesh = new MeshData(positions, submeshes, normals, tangents, uv0, uv1, objectName, materialIndices: materialIndices, isCollision: isCollision, isSkinned: isSkinned) { Skin = skin };
        return true;
    }

    /// <summary>Plan 1799: a wheel collider's 19 floats from its raw payload (the 76 bytes after the tag, little-endian).</summary>
    private static Periapsis.Data.Scene.SceneWheelCollider? WheelColliderPayload(byte[] payload)
    {
        if (payload.Length < 19 * 4)
            return null;
        var f = new float[19];
        for (var i = 0; i < f.Length; i++)
            f[i] = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(payload.AsSpan(i * 4, 4));
        return new Periapsis.Data.Scene.SceneWheelCollider(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8],
            new[] { f[9], f[10], f[11], f[12], f[13] }, new[] { f[14], f[15], f[16], f[17], f[18] });
    }

    private static float[] ReadFloats(MuBinaryReader r, int count)
    {
        var a = new float[count];
        for (var i = 0; i < count; i++)
            a[i] = r.ReadSingle();
        return a;
    }

    private static bool TryReadSkinnedMesh(
        MuBinaryReader r,
        List<MeshData> meshes,
        string? objectName,
        out uint vertexCount,
        out string? error)
    {
        error = null;
        vertexCount = 0;
        try
        {
            // Plan 102 (docs/02 §8.12): a material count, then that many material-table indices (as tag 8's
            // list), then the 24-byte bounds. It was skipped as "1, 1 throughout" until plan 102.
            var materialCount = r.ReadUInt32();
            if (materialCount > 64 || r.Remaining < (long)materialCount * 4)
            {
                error = $"tag 9 material count {materialCount} implausible or truncated";
                return false;
            }
            var materialIndices = new int[materialCount];
            for (var i = 0; i < materialCount; i++)
                materialIndices[i] = unchecked((int)r.ReadUInt32());
            r.Skip(24);
            _ = r.ReadUInt32();
            _ = r.ReadByte();
            var boneCount = r.ReadUInt32();
            var boneNames = new string[boneCount];
            for (uint i = 0; i < boneCount; i++)
                boneNames[i] = r.ReadString();

            // After bone names: same mesh stream as tag 7 (starts with 13)
            if (!TryReadMeshPayload(r, objectName, isCollision: false, isSkinned: true, out var mesh, out error, materialIndices, boneNames) || mesh is null)
                return false;
            // Skinned mesh may have already consumed bone weight sub-tag 20 inside payload
            meshes.Add(mesh);
            vertexCount = (uint)mesh.VertexCount;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool TryReadMaterialTable(
        MuBinaryReader r,
        uint version,
        List<MaterialData> materials,
        out string? error)
    {
        error = null;
        if (r.Remaining < 4)
        {
            error = "material count truncated";
            return false;
        }

        var count = r.ReadUInt32();
        for (uint i = 0; i < count; i++)
        {
            if (!TryReadMaterial(r, version, out var mat, out error) || mat is null)
                return false;
            materials.Add(mat);
        }

        return true;
    }

    private static bool TryReadMaterial(
        MuBinaryReader r,
        uint version,
        out MaterialData? material,
        out string? error)
    {
        error = null;
        material = null;
        try
        {
            var name = r.ReadString();
            if (version >= 4)
            {
                var shader = r.ReadString();
                var propCount = r.ReadUInt32();
                var props = new List<MaterialProperty>((int)propCount);
                for (uint p = 0; p < propCount; p++)
                {
                    var pname = r.ReadString();
                    var type = r.ReadUInt32();
                    switch (type)
                    {
                        case 0:
                            props.Add(new MaterialProperty(pname, MaterialPropertyKind.Color, ReadFloats(r, 4)));
                            break;
                        case 2:
                            props.Add(new MaterialProperty(pname, MaterialPropertyKind.ScalarEnum, ReadFloats(r, 1)));
                            break;
                        case 3:
                            props.Add(new MaterialProperty(pname, MaterialPropertyKind.Scalar, ReadFloats(r, 1)));
                            break;
                        case 4:
                        {
                            var idx = unchecked((int)r.ReadUInt32());
                            var scaleOff = ReadFloats(r, 4);
                            props.Add(new MaterialProperty(pname, MaterialPropertyKind.Texture, scaleOff, idx));
                            break;
                        }
                        default:
                            error = $"unknown property type {type}";
                            return false;
                    }
                }

                var newFamily = FamilyFromShaderName(shader);
                material = new MaterialData(name, shader, props, family: newFamily);
            }
            else
            {
                var index = r.ReadUInt32();
                if (!OldFormatLayouts.TryGetValue((int)index, out var layout))
                {
                    error = $"unknown shader index {index}";
                    return false;
                }

                var props = new List<MaterialProperty>(layout.Length);
                var wordsConsumed = 0;
                foreach (var entry in layout.Entries)
                {
                    switch (entry.Block)
                    {
                        case OldBlock.TextureSlot:
                        {
                            var texIdx = unchecked((int)r.ReadUInt32());
                            var scaleOff = ReadFloats(r, 4);
                            var resolved = texIdx == -1 ? (int?)null : texIdx;
                            props.Add(new MaterialProperty(entry.Property, MaterialPropertyKind.Texture, scaleOff, resolved));
                            wordsConsumed += 5;
                            break;
                        }
                        case OldBlock.Color:
                        {
                            var rgba = ReadFloats(r, 4);
                            props.Add(new MaterialProperty(entry.Property, MaterialPropertyKind.Color, rgba));
                            wordsConsumed += 4;
                            break;
                        }
                        case OldBlock.Scalar:
                        {
                            var val = ReadFloats(r, 1);
                            props.Add(new MaterialProperty(entry.Property, MaterialPropertyKind.Scalar, val));
                            wordsConsumed += 1;
                            break;
                        }
                    }
                }

                if (wordsConsumed * 4 != layout.PayloadBytes)
                {
                    error = $"index {index}: layout {layout.PayloadBytes}B but consumed {wordsConsumed * 4}B";
                    return false;
                }

                var family = OldIndexToFamily((int)index);
                material = new MaterialData(name, shaderName: null, props.ToArray(), (int)index, family);
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static bool TryReadTextureTable(MuBinaryReader r, List<string> textures, out string? error)
    {
        error = null;
        if (r.Remaining < 4)
        {
            error = "texture count truncated";
            return false;
        }

        var count = r.ReadUInt32();
        for (uint i = 0; i < count; i++)
        {
            textures.Add(r.ReadString());
            _ = r.ReadUInt32();
        }

        return true;
    }

    /// <summary>
    /// Tag 8 renderer (docs/02 §8.8.1): the object's material-table indices, one per submesh.
    /// Plan 055: read rather than skipped, so each renderer binds its own materials.
    /// Versions 1–5: six header bytes (flags, N, padding), then N material indices; 10 + 4N bytes.
    /// Version 0: a uint32 count, then that many uint32 indices; 12 bytes for the count of 1 every v0 renderer
    /// carries. Read with the newer layout, a v0 renderer looks like N == 0 with a 2-byte tail, and its index is
    /// skipped as padding, so every object fell back to material 0 (plan 079 review: the clamp truss drew with the
    /// opaque clamp material instead of its cutout one).
    /// </summary>
    private static bool TryReadRenderer(MuBinaryReader r, uint version, out int[]? materialIndices, out string? error)
    {
        error = null;
        materialIndices = null;
        if (version == 0)
        {
            if (r.Remaining < 4)
            {
                error = "v0 renderer truncated";
                return false;
            }
            var count = r.ReadUInt32();
            if (count > 64 || r.Remaining < (long)count * 4)
            {
                error = $"v0 renderer count {count} implausible or truncated";
                return false;
            }
            materialIndices = new int[count];
            for (var i = 0; i < count; i++)
                materialIndices[i] = unchecked((int)r.ReadUInt32());
            return true;
        }
        if (r.Remaining < 6)
        {
            error = "renderer truncated";
            return false;
        }

        r.Skip(2);
        var n = r.ReadByte();
        r.Skip(3);
        if (n >= 1)
        {
            materialIndices = new int[n];
            for (var i = 0; i < n; i++)
                materialIndices[i] = unchecked((int)r.ReadUInt32());
        }
        else
        {
            // N == 0: a 2-byte tail, chunk size 12 (docs/02 §8.8.1). The word after it is the next chunk tag.
            if (r.Remaining < 2)
            {
                error = "renderer N=0 tail truncated";
                return false;
            }
            r.Skip(2);
        }
        return true;
    }

    private static bool TryReadAnimationData(MuBinaryReader r, out ModelAnimation? animation, out string? error, string ownerPath = "")
    {
        error = null;
        animation = null;
        var clipCount = r.ReadUInt32();
        if (clipCount > 256)
        {
            error = $"implausible clipCount {clipCount}";
            return false;
        }
        var clips = new List<AnimationClip>((int)clipCount);
        for (uint c = 0; c < clipCount; c++)
        {
            var clipName = r.ReadString();
            r.Skip(28); // 7 × uint32 clip metadata
            var curveCount = r.ReadUInt32();
            if (curveCount > 100_000)
            {
                error = $"implausible curveCount {curveCount}";
                return false;
            }
            var curves = new List<AnimationCurve>((int)curveCount);
            for (uint k = 0; k < curveCount; k++)
            {
                var targetPath = r.ReadString();
                var property = r.ReadString();
                var kindWord = r.ReadUInt32(); // word 0: target kind (0=transform, 1=material, 2=component)
                r.Skip(8); // words 1,2: pre/post extrapolation (8,8 throughout corpus)
                var kind = kindWord <= 2 ? (AnimationCurveKind)kindWord : AnimationCurveKind.Transform;
                var keyCount = r.ReadUInt32();
                if (keyCount > 1_000_000 || r.Remaining < (long)keyCount * 5 * 4)
                {
                    error = $"tag 2 keys truncated or implausible (keyCount {keyCount})";
                    return false;
                }
                var keys = new List<AnimationKeyframe>((int)keyCount);
                for (var ki = 0; ki < keyCount; ki++)
                {
                    var time = r.ReadSingle();
                    var value = r.ReadSingle();
                    var inSlope = r.ReadSingle();
                    var outSlope = r.ReadSingle();
                    var tangentMode = r.ReadUInt32();
                    keys.Add(new AnimationKeyframe(time, value, inSlope, outSlope, tangentMode));
                }
                curves.Add(new AnimationCurve(targetPath ?? "", property ?? "", keys, kind));
            }
            clips.Add(new AnimationClip(clipName ?? "", curves));
        }

        var defaultClipName = r.ReadString();
        // Trailer is a single byte (docs/02 §8.10). It was read as a uint32 plus a byte until plan 079, which
        // swallowed the next chunk tag (a tag-0 child marker or a tag-1 close marker, §8.9.1).
        r.Skip(1);
        animation = new ModelAnimation(clips, defaultClipName ?? "", ownerPath);
        return true;
    }

    private static bool TryReadTransform(MuBinaryReader r, out float[]? position, out float[]? rotation, out float[]? scale, out string? error)
    {
        error = null;
        position = null;
        rotation = null;
        scale = null;
        if (r.Remaining < 40)
        {
            error = "transform truncated";
            return false;
        }

        // Transform is 10 floats: position (3) + rotation (4) + scale (3)
        var floats = new float[10];
        for (var i = 0; i < 10; i++)
            floats[i] = r.ReadSingle();

        // Capture position (floats 0-2), rotation (floats 3-6, quaternion xyzw), and scale (floats 7-9)
        position = new[] { floats[0], floats[1], floats[2] };
        rotation = new[] { floats[3], floats[4], floats[5], floats[6] };
        scale = new[] { floats[7], floats[8], floats[9] };

        var after10 = r.Position;
        var score10 = ScoreContinuation(r, after10);
        var score14 = r.Remaining >= 4 ? ScoreContinuation(r, after10 + 4) : -1;
        r.Position = score14 > score10 ? after10 + 4 : after10;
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

    private static bool LooksLikeObjectHeaderAt(byte[] data, int at)
    {
        if (at >= data.Length) return false;
        var lenByte = data[at];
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
            if (afterXform + 8 <= data.Length && BitConverter.ToUInt32(data, afterXform + 4) == 24)
                return true;
            if (IsKnownObjectChunkTag(next) || next == 0) return true;
        }

        return false;
    }

    // ── Plan 055: table-driven old-format material decode ──────────────────

    private enum OldBlock { TextureSlot, Color, Scalar }

    private readonly record struct OldLayoutEntry(OldBlock Block, string Property);

    private readonly record struct OldFormatLayout(int PayloadBytes, OldLayoutEntry[] Entries)
    {
        public int Length => Entries.Length;
        public OldLayoutEntry this[int i] => Entries[i];
    }

    /// <summary>
    /// Old-format (v0–3) shader index → payload layout. Each index has a fixed list of
    /// (block kind, Unity property literal) entries. The words are read in order and the
    /// total must equal the known payload size. Layouts from plan 055 investigation
    /// (docs/02 §7.2). All property-name assignments are [P] — the byte layouts are
    /// constrained by size, but which Unity property each slot maps to is from signature
    /// matching and not yet independently verified. Index 15 is [P, strong] per docs/02.
    /// </summary>
    private static readonly Dictionary<int, OldFormatLayout> OldFormatLayouts = new()
    {
        // Index 1: slot → KSP/Diffuse (texture only)
        [1] = new OldFormatLayout(20, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
        }),
        // Index 2: slot C s → KSP/Specular
        [2] = new OldFormatLayout(40, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Color, "_SpecColor"),
            new OldLayoutEntry(OldBlock.Scalar, "_Shininess"),
        }),
        // Index 3: slot slot → KSP/Bumped (diffuse + normal map)
        [3] = new OldFormatLayout(40, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.TextureSlot, "_BumpMap"),
        }),
        // Index 4: slot slot C s → KSP/Bumped Specular
        [4] = new OldFormatLayout(60, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.TextureSlot, "_BumpMap"),
            new OldLayoutEntry(OldBlock.Color, "_SpecColor"),
            new OldLayoutEntry(OldBlock.Scalar, "_Shininess"),
        }),
        // Index 5: slot slot C → KSP/Emissive/Diffuse
        [5] = new OldFormatLayout(56, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.TextureSlot, "_Emissive"),
            new OldLayoutEntry(OldBlock.Color, "_EmissiveColor"),
        }),
        // Index 6: slot C s slot C → KSP/Emissive/Specular
        [6] = new OldFormatLayout(76, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Color, "_SpecColor"),
            new OldLayoutEntry(OldBlock.Scalar, "_Shininess"),
            new OldLayoutEntry(OldBlock.TextureSlot, "_Emissive"),
            new OldLayoutEntry(OldBlock.Color, "_EmissiveColor"),
        }),
        // Index 7: slot slot C s slot C → KSP/Emissive/Bumped Specular
        [7] = new OldFormatLayout(96, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.TextureSlot, "_BumpMap"),
            new OldLayoutEntry(OldBlock.Color, "_SpecColor"),
            new OldLayoutEntry(OldBlock.Scalar, "_Shininess"),
            new OldLayoutEntry(OldBlock.TextureSlot, "_Emissive"),
            new OldLayoutEntry(OldBlock.Color, "_EmissiveColor"),
        }),
        // Index 8: slot s → KSP/Alpha/Cutoff
        [8] = new OldFormatLayout(24, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Scalar, "_Cutoff"),
        }),
        // Index 9: slot slot s → alpha-tested bumped (plan 054, folded into table)
        [9] = new OldFormatLayout(44, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.TextureSlot, "_BumpMap"),
            new OldLayoutEntry(OldBlock.Scalar, "_Cutoff"),
        }),
        // Index 10: slot → transparent texture-only
        [10] = new OldFormatLayout(20, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
        }),
        // Index 11: slot s C s → KSP/Alpha/Translucent Specular (plan 400: the scalar comes first; before, the colour was read one word early and
        // the specular colour's alpha was taken for the shininess)
        [11] = new OldFormatLayout(44, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Scalar, "_Opacity"),
            new OldLayoutEntry(OldBlock.Color, "_SpecColor"),
            new OldLayoutEntry(OldBlock.Scalar, "_Shininess"),
        }),
        // Index 12: slot C → KSP/Alpha/Unlit Transparent (plan 400: the colour is its _Color, the same values in the same surfaces' named records)
        [12] = new OldFormatLayout(36, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Color, "_Color"),
        }),
        // Index 13: slot C → KSP/Unlit [H] (plan 400: the install declares no _EmissiveColor on a shader without an _Emissive texture; the unlit shaders with one colour name it _Color)
        [13] = new OldFormatLayout(36, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Color, "_Color"),
        }),
        // Index 14 (plan 629): absent from the stock install, used by the lift-fan and propeller models of one part pack (a translucent rotor disc with a PNG texture).
        // Measured on those files: 40 bytes (slot C s) is the only payload length at which all three models parse with zero unconsumed bytes and the material
        // table, object and mesh counts agree (lengths 5 to 40 words tried; 26 words parsed one of three by coincidence). The slot is the disc texture; the name
        // (the alpha-blended particle shader, between index 13 and the additive one, same payload as 15) is a guess [H]; only its family (transparent) is used.
        [14] = new OldFormatLayout(40, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Color, "_TintColor"),
            new OldLayoutEntry(OldBlock.Scalar, "_InvFade"),
        }),
        // Index 15: slot C s → KSP/Particles/Additive [P, strong]
        [15] = new OldFormatLayout(40, new[]
        {
            new OldLayoutEntry(OldBlock.TextureSlot, "_MainTex"),
            new OldLayoutEntry(OldBlock.Color, "_TintColor"),
            new OldLayoutEntry(OldBlock.Scalar, "_InvFade"), // plan 400: the shader declares no _Opacity; its one scalar is the soft-particle fade distance
        }),
    };

    /// <summary>
    /// Map old-format shader index to a <see cref="MaterialFamily"/>.
    /// </summary>
    private static MaterialFamily OldIndexToFamily(int index) => FamilyFromShaderName(OldFormatShaders.NameOf(index));

    /// <summary>
    /// Derive <see cref="MaterialFamily"/> from a shader name string (a new-format model's, or a scene material's resolved shader, plan 320).
    /// </summary>
    public static MaterialFamily FamilyFromShaderName(string? shader)
    {
        if (shader == null) return MaterialFamily.Opaque;
        // Shader names are data literals the loader must match (plan 104).
        if (shader == "DepthMask") return MaterialFamily.DepthMask;
        if (shader.Contains("Translucent Additive", StringComparison.Ordinal)) return MaterialFamily.Additive;
        if (shader.Contains("Particles/Alpha Blended", StringComparison.Ordinal)) return MaterialFamily.Transparent;
        if (shader.Contains("Cutoff", StringComparison.Ordinal) || shader.Contains("Cutout", StringComparison.Ordinal)) return MaterialFamily.Cutout; // Cutout: the engine's own Transparent/Cutout family (plan 320)
        if (shader.Contains("Particles/Additive", StringComparison.Ordinal)) return MaterialFamily.Additive;
        if (shader.Contains("Transparent", StringComparison.Ordinal)
            || shader.Contains("Translucent", StringComparison.Ordinal))
            return MaterialFamily.Transparent;
        if (shader.Contains("Unlit", StringComparison.Ordinal)) return MaterialFamily.Unlit;
        return MaterialFamily.Opaque;
    }
}
