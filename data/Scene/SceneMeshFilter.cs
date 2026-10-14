// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Disposition of a MeshFilter's m_Mesh reference (docs/17 §6).
/// The disposition set exists so the 578 + 37 + 1 = 616 accounting is reproducible rather than quoted.
/// </summary>
public enum MeshReferenceDisposition
{
    /// <summary>m_Mesh resolves to a classId 43 object in the same file.</summary>
    Ok,
    /// <summary>m_PathID is 0 — no mesh assigned.</summary>
    Null,
    /// <summary>m_FileID != 0 — cross-file reference (needs AssetWorkspace to resolve).</summary>
    External,
    /// <summary>m_FileID == 0 but m_PathID does not match any object in the file.</summary>
    Dangling,
    /// <summary>The target object exists but is not classId 43 (Mesh).</summary>
    NotAMesh,
    /// <summary>Could not find the owning GameObject or its MeshFilter component.</summary>
    BadFilter,
}

/// <summary>
/// Parsed MeshFilter (classId 33, docs/17 §6). m_GameObject, then m_Mesh at +12/+16.
/// </summary>
public sealed class SceneMeshFilter
{
    /// <summary>PPtr to the owning GameObject.</summary>
    public (int FileId, long PathId) GameObject { get; init; }

    /// <summary>PPtr to the Mesh (classId 43).</summary>
    public (int FileId, long PathId) Mesh { get; init; }

    /// <summary>
    /// Parse a MeshFilter from raw object bytes (docs/17 §6).
    /// Layout: PPtr<GameObject> (12 bytes), then m_Mesh PPtr (12 bytes).
    /// </summary>
    public static SceneMeshFilter Parse(byte[] data)
    {
        Guard.ThrowIfNull(data);
        var le = new LittleEndianReader(data, 0);

        // PPtr<GameObject> m_GameObject — 12 bytes
        int goFileId = le.ReadInt32();
        long goPathId = le.ReadInt64();

        // PPtr<Mesh> m_Mesh — 12 bytes
        int meshFileId = le.ReadInt32();
        long meshPathId = le.ReadInt64();

        return new SceneMeshFilter
        {
            GameObject = (goFileId, goPathId),
            Mesh = (meshFileId, meshPathId),
        };
    }

    /// <summary>
    /// Classify the mesh reference disposition.
    /// </summary>
    public MeshReferenceDisposition Classify(SerializedFile sourceFile, AssetWorkspace? workspace = null)
    {
        int fileId = Mesh.FileId;
        long pathId = Mesh.PathId;

        if (pathId == 0 && fileId == 0)
            return MeshReferenceDisposition.Null;

        if (fileId != 0)
        {
            if (workspace == null)
                return MeshReferenceDisposition.External;

            var result = workspace.Resolve(sourceFile, fileId, pathId);
            if (!result.IsSuccess)
                return MeshReferenceDisposition.Dangling;
            if (result.Reference!.ClassId != 43)
                return MeshReferenceDisposition.NotAMesh;
            return MeshReferenceDisposition.Ok;
        }

        // fileId == 0, pathId != 0 — in-file reference
        foreach (var obj in sourceFile.Objects)
        {
            if (obj.PathId != pathId) continue;
            if (obj.TypeId < 0 || obj.TypeId >= sourceFile.Types.Count)
                return MeshReferenceDisposition.Dangling;
            if (sourceFile.Types[obj.TypeId].ClassId != 43)
                return MeshReferenceDisposition.NotAMesh;
            return MeshReferenceDisposition.Ok;
        }

        return MeshReferenceDisposition.Dangling;
    }
}
