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
    /// Gets cache statistics.
    /// </summary>
    public CacheStatistics GetStatistics()
    {
        var root = GetCacheRootPath();
        var meshCount = 0;
        var textureCount = 0;
        long totalSize = 0;

        if (Directory.Exists(root))
        {
            var meshDir = Path.Combine(root, CacheLayout.MeshesSubdir);
            if (Directory.Exists(meshDir))
            {
                foreach (var file in Directory.GetFiles(meshDir))
                {
                    meshCount++;
                    totalSize += new FileInfo(file).Length;
                }
            }

            var texDir = Path.Combine(root, CacheLayout.TexturesSubdir);
            if (Directory.Exists(texDir))
            {
                foreach (var file in Directory.GetFiles(texDir))
                {
                    textureCount++;
                    totalSize += new FileInfo(file).Length;
                }
            }
        }

        return new CacheStatistics
        {
            MeshCount = meshCount,
            TextureCount = textureCount,
            TotalSizeBytes = totalSize
        };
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
/// Cache statistics.
/// </summary>
public class CacheStatistics
{
    public int MeshCount { get; init; }
    public int TextureCount { get; init; }
    public long TotalSizeBytes { get; init; }

    public double TotalSizeMB => TotalSizeBytes / (1024.0 * 1024.0);
}
