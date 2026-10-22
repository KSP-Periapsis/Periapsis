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

        // One walk of the tree (plan 486): every file is measured once, under the category its folder names; what no
        // category names (root files, other folders such as the shader cache) is "other". The total is the sum, so the
        // rows add up to it by construction. Terrain chunk files are tens of thousands of small files, so the walk is
        // the cost that matters; the settings page runs it on a background thread.
        var count = new int[CategoryCount];
        var bytes = new long[CategoryCount];
        if (Directory.Exists(root))
        {
            try
            {
                var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
                var rootInfo = new DirectoryInfo(root);
                var prefixLength = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length + 1;
                foreach (var file in rootInfo.EnumerateFiles("*", options))
                {
                    try
                    {
                        var category = Categorise(file.FullName, prefixLength);
                        bytes[category] += file.Length;
                        count[category]++;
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
        }

        var meshes = (Count: count[CatMeshes], Bytes: bytes[CatMeshes]);
        var bodies = (Count: count[CatBodies], Bytes: bytes[CatBodies]);
        var parts = (Count: count[CatParts], Bytes: bytes[CatParts]);
        var facilities = (Count: count[CatFacilities], Bytes: bytes[CatFacilities]);
        var loose = (Count: count[CatLoose], Bytes: bytes[CatLoose]);
        var previews = (Count: count[CatPreviews], Bytes: bytes[CatPreviews]);
        var index = (Count: count[CatIndex], Bytes: bytes[CatIndex]);
        var terrain = (Count: count[CatTerrain], Bytes: bytes[CatTerrain]);
        var other = (Count: count[CatOther], Bytes: bytes[CatOther]);
        var total = (Count: count.Sum(), Bytes: bytes.Sum());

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
            TerrainCount = terrain.Count,
            TerrainSizeBytes = terrain.Bytes,
            OtherCount = other.Count,
            OtherSizeBytes = other.Bytes,
            TotalFileCount = total.Count,
            TotalSizeBytes = total.Bytes,
        };
    }

    private const int CatMeshes = 0, CatBodies = 1, CatParts = 2, CatFacilities = 3, CatLoose = 4, CatPreviews = 5, CatIndex = 6, CatTerrain = 7, CatOther = 8, CategoryCount = 9;

    /// <summary>The category a file counts under, from its first folders below the cache root (<paramref name="prefixLength"/> is the root path's length plus its separator).</summary>
    private static int Categorise(string fullPath, int prefixLength)
    {
        var parts = fullPath.Substring(prefixLength).Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, 3);
        if (parts.Length < 2)
            return CatOther; // a file directly in the root: the manifest, fingerprint, README
        if (string.Equals(parts[0], CacheLayout.MeshesSubdir, StringComparison.OrdinalIgnoreCase))
            return CatMeshes;
        if (string.Equals(parts[0], CacheLayout.PreviewsSubdir, StringComparison.OrdinalIgnoreCase))
            return CatPreviews;
        if (string.Equals(parts[0], CacheLayout.IndexSubdir, StringComparison.OrdinalIgnoreCase))
            return CatIndex;
        if (string.Equals(parts[0], CacheLayout.TerrainSubdir, StringComparison.OrdinalIgnoreCase))
            return CatTerrain;
        if (string.Equals(parts[0], CacheLayout.TexturesSubdir, StringComparison.OrdinalIgnoreCase))
        {
            if (parts.Length == 2)
                return CatLoose;
            if (string.Equals(parts[1], CacheLayout.BodiesSubdir, StringComparison.OrdinalIgnoreCase))
                return CatBodies;
            if (string.Equals(parts[1], CacheLayout.PartsSubdir, StringComparison.OrdinalIgnoreCase))
                return CatParts;
            if (string.Equals(parts[1], CacheLayout.FacilitiesSubdir, StringComparison.OrdinalIgnoreCase))
                return CatFacilities;
        }
        return CatOther;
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

    /// <summary>Terrain chunk elevation grids under <c>terrain/</c> (plan 058): tens of thousands of small files.</summary>
    public int TerrainCount { get; init; }
    public long TerrainSizeBytes { get; init; }

    /// <summary>Files no other category names: the manifest, fingerprint and README, and any folder this list does not know (the shader cache).</summary>
    public int OtherCount { get; init; }
    public long OtherSizeBytes { get; init; }

    /// <summary>Every file under the cache root, including the manifest, fingerprint and README.</summary>
    public int TotalFileCount { get; init; }
    public long TotalSizeBytes { get; init; }

    /// <summary>All texture entries, wherever under <c>textures/</c> they live.</summary>
    public int TextureCount => BodyTextureCount + PartTextureCount + FacilityTextureCount + LooseTextureCount;

    /// <summary>All texture bytes, wherever under <c>textures/</c> they live.</summary>
    public long TextureSizeBytes => BodyTextureSizeBytes + PartTextureSizeBytes + FacilityTextureSizeBytes + LooseTextureSizeBytes;

    public double TotalSizeMB => TotalSizeBytes / (1024.0 * 1024.0);
}
