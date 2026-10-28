// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Scene;

/// <summary>
/// Result of resolving a cross-file PPtr through the workspace.
/// </summary>
public sealed class ResolvedReference
{
    /// <summary>The target SerializedFile (may be the source file for m_FileID == 0).</summary>
    public SerializedFile TargetFile { get; init; } = null!;

    /// <summary>The object entry in the target file.</summary>
    public ObjectEntry TargetObject { get; init; } = null!;

    /// <summary>The classId of the target object, from the target file's own type table.</summary>
    public int ClassId { get; init; }
}

/// <summary>
/// Disposition when a cross-file PPtr cannot be resolved.
/// </summary>
public enum ResolveDisposition
{
    Ok,
    FileNotFound,
    ObjectNotFound,
}

/// <summary>
/// Result of a resolve attempt, carrying either a successful reference or a disposition.
/// </summary>
public readonly struct ResolveResult
{
    public ResolveDisposition Disposition { get; }
    public ResolvedReference? Reference { get; }

    private ResolveResult(ResolveDisposition disposition, ResolvedReference? reference)
    {
        Disposition = disposition;
        Reference = reference;
    }

    public static ResolveResult Success(ResolvedReference reference) => new(ResolveDisposition.Ok, reference);
    public static ResolveResult Failure(ResolveDisposition disposition) => new(disposition, null);

    public bool IsSuccess => Disposition == ResolveDisposition.Ok;
}

/// <summary>
/// Cross-file PPtr resolver (docs/14 §7.17.2, §7.17.3). Opened over a KSP_x64_Data directory;
/// caches open SerializedFiles by resolved path so a corpus walk opens each file once.
///
/// Resolution rules:
/// <list type="bullet">
/// <item><c>m_FileID == 0</c> → the source file itself.</item>
/// <item><c>m_FileID == N ≥ 1</c> → <c>source.Externals[N − 1]</c> (1-based, docs/14 §7.17.2).</item>
/// <item><c>pathName</c> → shipped file by basename: data directory first, then Resources/ subdirectory.</item>
/// <item>Resolution never uses <c>guid</c> — 18 of 20 distinct pathNames have all-zero GUIDs.</item>
/// </list>
/// </summary>
public sealed class AssetWorkspace : IDisposable
{
    private readonly string _dataDirectory;
    private readonly Dictionary<string, SerializedFile> _cache = new();
    private readonly Dictionary<string, string> _pathNameToFile = new();

    /// <summary>
    /// Open a workspace over a KSP_x64_Data directory. Scans for .assets files and builds the
    /// pathName → file mapping on first access.
    /// </summary>
    public AssetWorkspace(string dataDirectory)
    {
        Guard.ThrowIfNullOrEmpty(dataDirectory);
        if (!Directory.Exists(dataDirectory))
            throw new DirectoryNotFoundException($"KSP data directory not found: {dataDirectory}");
        _dataDirectory = dataDirectory;
    }

    /// <summary>
    /// Resolve a PPtr (m_FileID, m_PathID) from a source file.
    /// Returns a <see cref="ResolveResult"/> — a missing target is a reported disposition, not an exception.
    /// </summary>
    public ResolveResult Resolve(SerializedFile sourceFile, int fileId, long pathId)
    {
        Guard.ThrowIfNull(sourceFile);

        SerializedFile? targetFile;
        if (fileId == 0)
        {
            targetFile = sourceFile;
        }
        else if (fileId >= 1 && fileId - 1 < sourceFile.Externals.Count)
        {
            var external = sourceFile.Externals[fileId - 1];
            targetFile = OpenByPathName(external.PathName);
            if (targetFile == null)
                return ResolveResult.Failure(ResolveDisposition.FileNotFound);
        }
        else
        {
            return ResolveResult.Failure(ResolveDisposition.FileNotFound);
        }

        // Find the object by pathId in the target file
        foreach (var obj in targetFile.Objects)
        {
            if (obj.PathId == pathId)
            {
                int classId = obj.TypeId >= 0 && obj.TypeId < targetFile.Types.Count
                    ? targetFile.Types[obj.TypeId].ClassId
                    : -1;

                return ResolveResult.Success(new ResolvedReference
                {
                    TargetFile = targetFile,
                    TargetObject = obj,
                    ClassId = classId,
                });
            }
        }

        return ResolveResult.Failure(ResolveDisposition.ObjectNotFound);
    }

    /// <summary>
    /// Open a SerializedFile by its path within the data directory, using file-backed mode.
    /// Returns null if the file does not exist.
    /// </summary>
    private SerializedFile? OpenByPathName(string pathName)
    {
        if (string.IsNullOrEmpty(pathName))
            return null;

        if (_cache.TryGetValue(pathName, out var cached))
            return cached;

        // Resolve by basename: data directory first, then Resources/ subdirectory (docs/14 §7.17.3).
        string? resolvedPath = ResolveFilePath(pathName);
        if (resolvedPath == null)
            return null;

        var sf = SerializedFile.Open(resolvedPath);
        _cache[pathName] = sf;
        return sf;
    }

    /// <summary>
    /// Resolve a pathName to a file path. Searches the data directory and its Resources/ subdirectory
    /// by basename (docs/14 §7.17.3).
    /// </summary>
    private string? ResolveFilePath(string pathName)
    {
        // Extract basename from the pathName (e.g. "Library/unity default resources" → "unity default resources")
        string basename = Path.GetFileName(pathName).Replace('\\', '/');

        // Try data directory directly
        string direct = Path.Combine(_dataDirectory, basename);
        if (File.Exists(direct))
            return direct;

        // Try Resources/ subdirectory
        string inResources = Path.Combine(_dataDirectory, "Resources", basename);
        if (File.Exists(inResources))
            return inResources;

        // Try the full pathName relative to the data directory (for paths like "Resources/unity_builtin_extra")
        string fullPath = Path.Combine(_dataDirectory, pathName.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(fullPath))
            return fullPath;

        return null;
    }

    /// <summary>
    /// Open a file by its full path and cache it under the given key.
    /// Used by tests that want to pre-populate the cache.
    /// </summary>
    public SerializedFile OpenAndCache(string key, string fullPath)
    {
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        var sf = SerializedFile.Open(fullPath);
        _cache[key] = sf;
        return sf;
    }

    /// <summary>
    /// Get a cached file by key, or null if not cached.
    /// </summary>
    public SerializedFile? GetCached(string key)
    {
        return _cache.TryGetValue(key, out var sf) ? sf : null;
    }

    public void Dispose()
    {
        foreach (var sf in _cache.Values)
            sf.Dispose();
        _cache.Clear();
    }
}
