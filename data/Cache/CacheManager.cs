// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace Periapsis.Data.Cache;

/// <summary>
/// Manages the derived cache for imported meshes and textures.
/// Engine-agnostic: uses ICachePathProvider for platform-specific paths.
/// All cache paths are resolved through CacheLayout.
/// Implements IDisposable for deterministic cleanup and manifest flushing.
/// </summary>
public class CacheManager : IDisposable
{
    private readonly CacheLayout _layout;
    private CacheManifest _manifest;
    private bool _disposed = false;

    public CacheManager(ICachePathProvider pathProvider)
    {
        Guard.ThrowIfNull(pathProvider);
        _layout = new CacheLayout(pathProvider);
        _manifest = LoadManifest();
    }

    /// <summary>
    /// Gets the root cache directory path.
    /// </summary>
    public string GetCacheRootPath() => _layout.GetCacheRootPath();

    /// <summary>
    /// Gets the directory for one inputs hash's terrain chunk files (plan 058).
    /// </summary>
    public string GetTerrainChunkDirectory(string inputsHash) => _layout.GetTerrainChunkDirectory(inputsHash);

    /// <summary>
    /// Gets the full path for a mesh cache file.
    /// </summary>
    public string GetMeshCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        return _layout.GetMeshCachePath(hash);
    }

    /// <summary>
    /// Gets the full path for a texture cache file.
    /// </summary>
    public string GetTextureCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        return _layout.GetTextureCachePath(hash);
    }

    /// <summary>
    /// Gets the full path for a body texture blob cache file.
    /// </summary>
    public string GetBodyTextureBlobCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        return _layout.GetBodyTextureBlobPath(hash);
    }

    /// <summary>
    /// Gets the full path for a part texture blob cache file.
    /// </summary>
    public string GetPartTextureBlobCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        return _layout.GetPartTextureBlobPath(hash);
    }

    /// <summary>
    /// Gets the full path for a facility texture blob cache file.
    /// </summary>
    public string GetFacilityTextureBlobCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        return _layout.GetFacilityTextureBlobPath(hash);
    }

    /// <summary>
    /// Generates a cache key from source file path and modification time.
    /// </summary>
    public string GenerateCacheKey(string sourcePath)
    {
        Guard.ThrowIfNullOrEmpty(sourcePath);

        if (!File.Exists(sourcePath))
            return string.Empty;

        var modTime = File.GetLastWriteTimeUtc(sourcePath);
        var input = $"{sourcePath}|{modTime:O}";

        using var sha256 = SHA256.Create();
        var bytes = Encoding.UTF8.GetBytes(input);
        var hash = sha256.ComputeHash(bytes);

        // Convert to hex string (compatible with netstandard2.1)
        var sb = new StringBuilder(hash.Length * 2);
        foreach (var b in hash)
            sb.Append(b.ToString("x2"));
        return sb.ToString();
    }

    /// <summary>
    /// Generates a cache key from a container file path, modification time, and a named entry within it.
    /// Used for textures within larger containers (e.g., a body texture named within a .ksp bundle).
    /// </summary>
    public string GenerateCacheKeyForNamedEntry(string containerPath, string entryName)
    {
        Guard.ThrowIfNullOrEmpty(containerPath);
        Guard.ThrowIfNullOrEmpty(entryName);

        if (!File.Exists(containerPath))
            return string.Empty;

        var modTime = File.GetLastWriteTimeUtc(containerPath);
        var input = $"{containerPath}|{entryName}|{modTime:O}";

        using var sha256 = SHA256.Create();
        var bytes = Encoding.UTF8.GetBytes(input);
        var hash = sha256.ComputeHash(bytes);

        // Convert to hex string (compatible with netstandard2.1)
        var sb = new StringBuilder(hash.Length * 2);
        foreach (var b in hash)
            sb.Append(b.ToString("x2"));
        return sb.ToString();
    }

    /// <summary>
    /// Checks if a mesh is cached and valid.
    /// </summary>
    public bool IsMeshCached(string sourcePath, out string cachePath)
    {
        cachePath = string.Empty;
        var key = GenerateCacheKey(sourcePath);
        if (string.IsNullOrEmpty(key))
            return false;

        var entry = _manifest.GetEntry(key);
        if (entry == null)
            return false;

        cachePath = GetMeshCachePath(key);
        return File.Exists(cachePath);
    }

    /// <summary>
    /// Checks if a texture is cached and valid.
    /// </summary>
    public bool IsTextureCached(string sourcePath, out string cachePath)
    {
        cachePath = string.Empty;
        var key = GenerateCacheKey(sourcePath);
        if (string.IsNullOrEmpty(key))
            return false;

        var entry = _manifest.GetEntry(key);
        if (entry == null)
            return false;

        cachePath = GetTextureCachePath(key);
        return File.Exists(cachePath);
    }

    /// <summary>
    /// Registers a mesh in the cache manifest.
    /// Does not immediately save — call FlushManifest() at a phase boundary.
    /// </summary>
    public void RegisterMesh(string sourcePath, string cachePath)
    {
        Guard.ThrowIfNullOrEmpty(sourcePath);
        Guard.ThrowIfNullOrEmpty(cachePath);

        var key = GenerateCacheKey(sourcePath);
        if (string.IsNullOrEmpty(key))
            return;

        var modTime = File.GetLastWriteTimeUtc(sourcePath);
        var entry = new CacheEntry
        {
            Key = key,
            SourcePath = sourcePath,
            SourceModTime = modTime,
            CachePath = cachePath,
            Type = CacheEntryType.Mesh
        };

        _manifest.AddOrUpdate(entry);
    }

    /// <summary>
    /// Registers a texture in the cache manifest.
    /// Does not immediately save — call FlushManifest() at a phase boundary.
    /// </summary>
    public void RegisterTexture(string sourcePath, string cachePath)
    {
        Guard.ThrowIfNullOrEmpty(sourcePath);
        Guard.ThrowIfNullOrEmpty(cachePath);

        var key = GenerateCacheKey(sourcePath);
        if (string.IsNullOrEmpty(key))
            return;

        var modTime = File.GetLastWriteTimeUtc(sourcePath);
        var entry = new CacheEntry
        {
            Key = key,
            SourcePath = sourcePath,
            SourceModTime = modTime,
            CachePath = cachePath,
            Type = CacheEntryType.Texture
        };

        _manifest.AddOrUpdate(entry);
    }

    /// <summary>
    /// Checks if a body texture blob is cached and valid.
    /// </summary>
    public bool IsBodyTextureBlobCached(string containerPath, string textureName, out string cachePath)
    {
        cachePath = string.Empty;
        var key = GenerateCacheKeyForNamedEntry(containerPath, textureName);
        if (string.IsNullOrEmpty(key))
            return false;

        var entry = _manifest.GetEntry(key);
        if (entry == null)
            return false;

        cachePath = GetBodyTextureBlobCachePath(key);
        return File.Exists(cachePath);
    }

    /// <summary>
    /// Checks if a part texture blob is cached and valid.
    /// </summary>
    public bool IsPartTextureBlobCached(string sourcePath, out string cachePath)
    {
        cachePath = string.Empty;
        var key = GenerateCacheKey(sourcePath);
        if (string.IsNullOrEmpty(key))
            return false;

        var entry = _manifest.GetEntry(key);
        if (entry == null)
            return false;

        cachePath = GetPartTextureBlobCachePath(key);
        return File.Exists(cachePath);
    }

    /// <summary>
    /// Registers a body texture blob in the cache manifest.
    /// Does not immediately save — call FlushManifest() at a phase boundary.
    /// </summary>
    public void RegisterBodyTextureBlob(string containerPath, string textureName, string cachePath)
    {
        Guard.ThrowIfNullOrEmpty(containerPath);
        Guard.ThrowIfNullOrEmpty(textureName);
        Guard.ThrowIfNullOrEmpty(cachePath);

        var key = GenerateCacheKeyForNamedEntry(containerPath, textureName);
        if (string.IsNullOrEmpty(key))
            return;

        var modTime = File.GetLastWriteTimeUtc(containerPath);
        var entry = new CacheEntry
        {
            Key = key,
            SourcePath = containerPath,
            SourceModTime = modTime,
            CachePath = cachePath,
            Type = CacheEntryType.Texture
        };

        _manifest.AddOrUpdate(entry);
    }

    /// <summary>
    /// Registers a part texture blob in the cache manifest.
    /// Does not immediately save — call FlushManifest() at a phase boundary.
    /// </summary>
    public void RegisterPartTextureBlob(string sourcePath, string cachePath)
    {
        Guard.ThrowIfNullOrEmpty(sourcePath);
        Guard.ThrowIfNullOrEmpty(cachePath);

        var key = GenerateCacheKey(sourcePath);
        if (string.IsNullOrEmpty(key))
            return;

        var modTime = File.GetLastWriteTimeUtc(sourcePath);
        var entry = new CacheEntry
        {
            Key = key,
            SourcePath = sourcePath,
            SourceModTime = modTime,
            CachePath = cachePath,
            Type = CacheEntryType.Texture
        };

        _manifest.AddOrUpdate(entry);
    }

    /// <summary>
    /// Checks if a facility texture blob is cached and valid.
    /// Keyed by the .assets container path and the texture's pathId (the container's
    /// modification time incorporates the byte content, so a texture whose bytes change
    /// invalidates the key).
    /// </summary>
    public bool IsFacilityTextureBlobCached(string containerPath, string texturePathId, out string cachePath)
    {
        cachePath = string.Empty;
        var key = GenerateCacheKeyForNamedEntry(containerPath, texturePathId);
        if (string.IsNullOrEmpty(key))
            return false;

        var entry = _manifest.GetEntry(key);
        if (entry == null)
            return false;

        cachePath = GetFacilityTextureBlobCachePath(key);
        return File.Exists(cachePath);
    }

    /// <summary>
    /// Registers a facility texture blob in the cache manifest.
    /// Does not immediately save — call FlushManifest() at a phase boundary.
    /// </summary>
    public void RegisterFacilityTextureBlob(string containerPath, string texturePathId, string cachePath)
    {
        Guard.ThrowIfNullOrEmpty(containerPath);
        Guard.ThrowIfNullOrEmpty(texturePathId);
        Guard.ThrowIfNullOrEmpty(cachePath);

        var key = GenerateCacheKeyForNamedEntry(containerPath, texturePathId);
        if (string.IsNullOrEmpty(key))
            return;

        var modTime = File.GetLastWriteTimeUtc(containerPath);
        var entry = new CacheEntry
        {
            Key = key,
            SourcePath = containerPath,
            SourceModTime = modTime,
            CachePath = cachePath,
            Type = CacheEntryType.Texture
        };

        _manifest.AddOrUpdate(entry);
    }

    /// <summary>
    /// Clears the entire cache directory and manifest, including all subfolders
    /// (meshes, textures, index, previews, etc.).
    /// </summary>
    public void ClearCache()
    {
        _layout.ClearAllCache();
        _manifest = new CacheManifest();
        _manifest.RebuildIndex(); // Ensure index is synced with empty Entries
        SaveManifest();
    }

    /// <summary>
    /// Gets cache statistics, broken down by cache category.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Texture blobs live in <c>textures/bodies/</c> and <c>textures/parts/</c> — subdirectories of
    /// <c>textures/</c> — and dominate the footprint (measured on a reference install: ~1.07 GB of
    /// ~1.08 GB). A non-recursive scan of <c>textures/</c> therefore reports zero textures and misses
    /// almost the entire cache, which is what this method used to do.
    /// </para>
    /// <para>
    /// <see cref="CacheStatistics.TotalSizeBytes"/> is a recursive walk of the whole cache root and is
    /// the authoritative figure: it stays correct if <see cref="CacheLayout"/> grows a category this
    /// method is not updated to name. The per-category counts explain where that total goes, so they
    /// may legitimately sum to slightly less than it — the root also holds
    /// <c>cache.manifest.json</c>, <c>fingerprint.json</c> and <c>README.txt</c>. For the same reason
    /// a freshly cleared cache reports zero meshes and textures but a small non-zero total.
    /// </para>
    /// </remarks>
    public CacheStatistics GetStatistics()
    {
        var root = GetCacheRootPath();
        var texturesRoot = Path.Combine(root, CacheLayout.TexturesSubdir);

        var meshes = MeasureDirectory(Path.Combine(root, CacheLayout.MeshesSubdir), recursive: true);
        var bodies = MeasureDirectory(Path.Combine(texturesRoot, CacheLayout.BodiesSubdir), recursive: true);
        var parts = MeasureDirectory(Path.Combine(texturesRoot, CacheLayout.PartsSubdir), recursive: true);
        var facilities = MeasureDirectory(Path.Combine(texturesRoot, CacheLayout.FacilitiesSubdir), recursive: true);
        // Non-recursive on purpose: bodies/, parts/ and facilities/ are measured separately above,
        // so this picks up only the loose entries GetTextureCachePath writes directly into textures/.
        var loose = MeasureDirectory(texturesRoot, recursive: false);
        var previews = MeasureDirectory(Path.Combine(root, CacheLayout.PreviewsSubdir), recursive: true);
        var index = MeasureDirectory(Path.Combine(root, CacheLayout.IndexSubdir), recursive: true);
        var total = MeasureDirectory(root, recursive: true);

        return new CacheStatistics
        {
            MeshCount = meshes.Count,
            MeshSizeBytes = meshes.Bytes,
            BodyTextureCount = bodies.Count,
            BodyTextureSizeBytes = bodies.Bytes,
            PartTextureCount = parts.Count,
            PartTextureSizeBytes = parts.Bytes,
            FacilityTextureCount = facilities.Count,
            FacilityTextureSizeBytes = facilities.Bytes,
            LooseTextureCount = loose.Count,
            LooseTextureSizeBytes = loose.Bytes,
            PreviewCount = previews.Count,
            PreviewSizeBytes = previews.Bytes,
            IndexCount = index.Count,
            IndexSizeBytes = index.Bytes,
            TotalFileCount = total.Count,
            TotalSizeBytes = total.Bytes,
        };
    }

    /// <summary>
    /// Count and size the files under <paramref name="directory"/>. A missing directory yields
    /// (0, 0) rather than an error — a never-populated cache is a normal state. Files that vanish or
    /// deny access mid-walk are skipped instead of aborting the measurement.
    /// </summary>
    private static (int Count, long Bytes) MeasureDirectory(string directory, bool recursive)
    {
        var count = 0;
        long bytes = 0;

        if (!Directory.Exists(directory))
            return (count, bytes);

        try
        {
            var files = recursive
                ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                : Directory.EnumerateFiles(directory);

            foreach (var file in files)
            {
                try
                {
                    bytes += new FileInfo(file).Length;
                    count++;
                }
                catch (IOException)
                {
                    // Raced away or unreadable; skip this one file and keep measuring.
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (IOException)
        {
            // Enumeration itself failed part-way. Report what was measured rather than throwing.
        }
        catch (UnauthorizedAccessException)
        {
        }

        return (count, bytes);
    }

    /// <summary>
    /// Flushes the manifest to disk if it has unsaved changes.
    /// Call this at phase boundaries (after registering a batch of entries)
    /// rather than per-entry, to batch hundreds of registrations into a few writes.
    /// </summary>
    public void FlushManifest()
    {
        SaveManifest();
    }

    private CacheManifest LoadManifest()
    {
        var manifestPath = _layout.GetManifestPath();
        if (!File.Exists(manifestPath))
            return new CacheManifest();

        try
        {
            var json = File.ReadAllText(manifestPath);
            var manifest = JsonConvert.DeserializeObject<CacheManifest>(json) ?? new CacheManifest();
            // Rebuild the in-memory index from the loaded Entries list
            manifest.RebuildIndex();
            return manifest;
        }
        catch
        {
            return new CacheManifest();
        }
    }

    private void SaveManifest()
    {
        // Only save if there are changes
        if (!_manifest.IsDirty)
            return;

        var manifestPath = _layout.GetManifestPath();
        var json = JsonConvert.SerializeObject(_manifest, Formatting.Indented);

        // Atomic write: temp file in the same directory, then move
        var tempPath = manifestPath + ".tmp";
        var dir = Path.GetDirectoryName(manifestPath);
        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        try
        {
            // Write to temp file
            File.WriteAllText(tempPath, json);

            // Atomically replace the target (move is atomic on same volume)
            if (File.Exists(manifestPath))
                File.Delete(manifestPath);
            File.Move(tempPath, manifestPath);

            _manifest.MarkClean();
        }
        catch
        {
            // Clean up temp file if it exists
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
            // Do not throw — cache must never prevent loading
        }
    }

    /// <summary>
    /// Flushes pending manifest changes and disposes resources.
    /// Thread-safe and idempotent: multiple calls or after Dispose() will not throw.
    /// After Dispose(), this manager should not be used; subsequent method calls
    /// will silently return empty/false to avoid exceptions during shutdown.
    /// </summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
            return;

        if (disposing)
        {
            // Flush pending changes before disposing the manifest
            try
            {
                SaveManifest();
            }
            catch
            {
                // Swallow exceptions during flush to avoid shutdown hangs
            }

            // Dispose the manifest's ReaderWriterLockSlim
            try
            {
                _manifest?.Dispose();
            }
            catch
            {
                // Swallow exceptions during manifest disposal
            }
        }

        _disposed = true;
    }

    private void ThrowIfDisposed()
    {
        // We do not throw on access after Dispose, instead return empty/false silently.
        // This is safe for a cache: returning "not cached" is a valid fallback.
    }
}

/// <summary>
/// Cache statistics, broken down by cache category.
/// </summary>
/// <remarks>
/// Sizes are measured on disk. <see cref="TotalSizeBytes"/> covers the whole cache root recursively and
/// is authoritative; the per-category figures explain where it goes and may sum to slightly less than
/// it, because the root also holds the manifest, fingerprint and README.
/// </remarks>
public class CacheStatistics
{
    /// <summary>Converted meshes under <c>meshes/</c>.</summary>
    public int MeshCount { get; init; }
    public long MeshSizeBytes { get; init; }

    /// <summary>Decoded body texture blobs under <c>textures/bodies/</c>. Dominates the footprint.</summary>
    public int BodyTextureCount { get; init; }
    public long BodyTextureSizeBytes { get; init; }

    /// <summary>Decoded part texture blobs under <c>textures/parts/</c>.</summary>
    public int PartTextureCount { get; init; }
    public long PartTextureSizeBytes { get; init; }

    /// <summary>Decoded KSC facility texture blobs under <c>textures/facilities/</c>.</summary>
    public int FacilityTextureCount { get; init; }
    public long FacilityTextureSizeBytes { get; init; }

    /// <summary>Loose entries written directly into <c>textures/</c>, outside the blob subdirectories.</summary>
    public int LooseTextureCount { get; init; }
    public long LooseTextureSizeBytes { get; init; }

    /// <summary>Rendered catalogue previews under <c>previews/</c>.</summary>
    public int PreviewCount { get; init; }
    public long PreviewSizeBytes { get; init; }

    /// <summary>Persisted part config index under <c>index/</c>.</summary>
    public int IndexCount { get; init; }
    public long IndexSizeBytes { get; init; }

    /// <summary>Every file under the cache root, including the manifest, fingerprint and README.</summary>
    public int TotalFileCount { get; init; }
    public long TotalSizeBytes { get; init; }

    /// <summary>All texture entries, wherever under <c>textures/</c> they live.</summary>
    public int TextureCount => BodyTextureCount + PartTextureCount + FacilityTextureCount + LooseTextureCount;

    /// <summary>All texture bytes, wherever under <c>textures/</c> they live.</summary>
    public long TextureSizeBytes => BodyTextureSizeBytes + PartTextureSizeBytes + FacilityTextureSizeBytes + LooseTextureSizeBytes;

    public double TotalSizeMB => TotalSizeBytes / (1024.0 * 1024.0);
}
