using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Periapsis.Data.Cache;

/// <summary>
/// Manages the derived cache for imported meshes and textures.
/// Engine-agnostic: uses ICachePathProvider for platform-specific paths.
/// </summary>
public class CacheManager
{
    private const string MeshesSubdir = "meshes";
    private const string TexturesSubdir = "textures";
    private const string ManifestFileName = "cache.manifest.json";

    private readonly ICachePathProvider _pathProvider;
    private CacheManifest _manifest;

    public CacheManager(ICachePathProvider pathProvider)
    {
        Guard.ThrowIfNull(pathProvider);
        _pathProvider = pathProvider;
        _manifest = LoadManifest();
    }

    /// <summary>
    /// Gets the root cache directory path.
    /// </summary>
    public string GetCacheRootPath() => _pathProvider.GetCacheRootPath();

    /// <summary>
    /// Gets the full path for a mesh cache file.
    /// </summary>
    public string GetMeshCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        var dir = Path.Combine(GetCacheRootPath(), MeshesSubdir);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"{hash}.mesh.bin");
    }

    /// <summary>
    /// Gets the full path for a texture cache file.
    /// </summary>
    public string GetTextureCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        var dir = Path.Combine(GetCacheRootPath(), TexturesSubdir);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, $"{hash}.png");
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
        SaveManifest();
    }

    /// <summary>
    /// Registers a texture in the cache manifest.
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
        SaveManifest();
    }

    /// <summary>
    /// Clears the entire cache directory and manifest.
    /// </summary>
    public void ClearCache()
    {
        var root = GetCacheRootPath();
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }

        _manifest = new CacheManifest();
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
            var meshDir = Path.Combine(root, MeshesSubdir);
            if (Directory.Exists(meshDir))
            {
                foreach (var file in Directory.GetFiles(meshDir))
                {
                    meshCount++;
                    totalSize += new FileInfo(file).Length;
                }
            }

            var texDir = Path.Combine(root, TexturesSubdir);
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

    private CacheManifest LoadManifest()
    {
        var manifestPath = Path.Combine(GetCacheRootPath(), ManifestFileName);
        if (!File.Exists(manifestPath))
            return new CacheManifest();

        try
        {
            var json = File.ReadAllText(manifestPath);
            return JsonSerializer.Deserialize<CacheManifest>(json) ?? new CacheManifest();
        }
        catch
        {
            return new CacheManifest();
        }
    }

    private void SaveManifest()
    {
        var root = GetCacheRootPath();
        Directory.CreateDirectory(root);

        var manifestPath = Path.Combine(root, ManifestFileName);
        var json = JsonSerializer.Serialize(_manifest, new JsonSerializerOptions
        {
            WriteIndented = true
        });

        File.WriteAllText(manifestPath, json);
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
