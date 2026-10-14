// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Cache;

/// <summary>
/// Marker type for Lazy initialization result.
/// </summary>
internal readonly struct Unit
{
}



/// <summary>
/// Defines the structure and paths of the derived cache.
/// This is the single place all cache subfolder names live.
/// Composes all cache paths through the ICachePathProvider root.
/// </summary>
public class CacheLayout
{
    #region Subfolder names

    /// <summary>
    /// Subdirectory for converted .mu meshes.
    /// </summary>
    public const string MeshesSubdir = "meshes";

    /// <summary>
    /// Subdirectory for texture blobs (body and part).
    /// </summary>
    public const string TexturesSubdir = "textures";

    /// <summary>
    /// Subdirectory within textures/ for decoded body texture blobs.
    /// </summary>
    public const string BodiesSubdir = "bodies";

    /// <summary>
    /// Subdirectory within textures/ for decoded part texture blobs.
    /// </summary>
    public const string PartsSubdir = "parts";

    /// <summary>
    /// Subdirectory within textures/ for decoded facility (KSC building) texture blobs.
    /// </summary>
    public const string FacilitiesSubdir = "facilities";

    /// <summary>
    /// Subdirectory for persisted part config index.
    /// </summary>
    public const string IndexSubdir = "index";

    /// <summary>
    /// Subdirectory for rendered catalogue preview thumbnails.
    /// </summary>
    public const string PreviewsSubdir = "previews";

    /// <summary>
    /// Subdirectory for terrain chunk elevation grids (plan 058), one folder per inputs hash.
    /// </summary>
    public const string TerrainSubdir = "terrain";

    #endregion

    #region File names

    /// <summary>
    /// Manifest file at the cache root.
    /// </summary>
    public const string ManifestFileName = "cache.manifest.json";

    /// <summary>
    /// Fingerprint file at the cache root.
    /// </summary>
    public const string FingerprintFileName = "fingerprint.json";

    /// <summary>
    /// README file at the cache root.
    /// </summary>
    private const string ReadmeFileName = "README.txt";

    #endregion

    private readonly ICachePathProvider _pathProvider;
    private readonly string _cacheRoot;
    private Lazy<Unit> _initialized;

    /// <summary>
    /// Initializes the cache layout with the given path provider.
    /// </summary>
    public CacheLayout(ICachePathProvider pathProvider)
    {
        Guard.ThrowIfNull(pathProvider);
        _pathProvider = pathProvider;
        _cacheRoot = pathProvider.GetCacheRootPath();
        _initialized = new Lazy<Unit>(InitializeDirectoryStructure);
    }

    /// <summary>
    /// Gets the cache root directory path.
    /// </summary>
    public string GetCacheRootPath()
    {
        _ = _initialized.Value; // Ensure initialization has occurred
        return _cacheRoot;
    }

    /// <summary>
    /// Gets the path to a mesh cache file by hash.
    /// </summary>
    public string GetMeshCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        ValidatePathSegment(hash);
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), MeshesSubdir);
        return Path.Combine(dir, $"{hash}.mesh.bin");
    }

    /// <summary>
    /// Gets the path to a texture cache file by hash.
    /// </summary>
    public string GetTextureCachePath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        ValidatePathSegment(hash);
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), TexturesSubdir);
        return Path.Combine(dir, $"{hash}.png");
    }

    /// <summary>
    /// Gets the path to a body texture blob cache file by hash.
    /// </summary>
    public string GetBodyTextureBlobPath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        ValidatePathSegment(hash);
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), TexturesSubdir, BodiesSubdir);
        return Path.Combine(dir, $"{hash}.blob");
    }

    /// <summary>
    /// Gets the path to a part texture blob cache file by hash.
    /// </summary>
    public string GetPartTextureBlobPath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        ValidatePathSegment(hash);
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), TexturesSubdir, PartsSubdir);
        return Path.Combine(dir, $"{hash}.blob");
    }

    /// <summary>
    /// Gets the path to a facility texture blob cache file by hash.
    /// </summary>
    public string GetFacilityTextureBlobPath(string hash)
    {
        Guard.ThrowIfNullOrEmpty(hash);
        ValidatePathSegment(hash);
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), TexturesSubdir, FacilitiesSubdir);
        return Path.Combine(dir, $"{hash}.blob");
    }

    /// <summary>
    /// Gets the path to the manifest file.
    /// </summary>
    public string GetManifestPath()
    {
        return Path.Combine(GetCacheRootPath(), ManifestFileName);
    }

    /// <summary>
    /// Gets the path to the fingerprint file.
    /// </summary>
    public string GetFingerprintPath()
    {
        return Path.Combine(GetCacheRootPath(), FingerprintFileName);
    }

    /// <summary>
    /// Gets the path to a part config index file by fingerprint hash.
    /// </summary>
    public string GetPartConfigIndexPath(string fingerprintHash)
    {
        Guard.ThrowIfNullOrEmpty(fingerprintHash);
        ValidatePathSegment(fingerprintHash);
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), IndexSubdir);
        return Path.Combine(dir, $"{fingerprintHash}.index.json");
    }

    /// <summary>
    /// Gets the path to a preview cache file by part name.
    /// </summary>
    public string GetPreviewCachePath(string partName)
    {
        Guard.ThrowIfNullOrEmpty(partName);
        ValidatePathSegment(partName);
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), PreviewsSubdir);
        return Path.Combine(dir, $"{partName}.png");
    }

    /// <summary>
    /// Gets the directory for one inputs hash's terrain chunk files (plan 058). The size cap in
    /// <c>TerrainChunkCache</c> spans every hash folder under <see cref="TerrainSubdir"/>.
    /// </summary>
    public string GetTerrainChunkDirectory(string inputsHash)
    {
        Guard.ThrowIfNullOrEmpty(inputsHash);
        ValidatePathSegment(inputsHash);
        _ = _initialized.Value; // Ensure initialization has occurred
        return Path.Combine(GetCacheRootPath(), TerrainSubdir, inputsHash);
    }

    /// <summary>
    /// Gets the directory path for all previews.
    /// </summary>
    public string GetPreviewsDirectoryPath()
    {
        _ = _initialized.Value; // Ensure initialization has occurred
        var dir = Path.Combine(GetCacheRootPath(), PreviewsSubdir);
        return dir;
    }

    /// <summary>
    /// Clears all cached files in every subfolder under the cache root.
    /// </summary>
    public void ClearAllCache()
    {
        var root = GetCacheRootPath();
        if (!Directory.Exists(root))
            return;

        // Delete all subdirectories
        foreach (var subdir in Directory.GetDirectories(root))
        {
            try
            {
                Directory.Delete(subdir, recursive: true);
            }
            catch
            {
                // Swallow errors; cache corruption is recoverable by just re-computing
            }
        }

        // Delete manifest and fingerprint files
        try
        {
            var manifestPath = GetManifestPath();
            if (File.Exists(manifestPath))
                File.Delete(manifestPath);
        }
        catch { }

        try
        {
            var fingerprintPath = GetFingerprintPath();
            if (File.Exists(fingerprintPath))
                File.Delete(fingerprintPath);
        }
        catch { }

        // Reset initialization guard so re-initialization can happen on next access
        _initialized = new Lazy<Unit>(InitializeDirectoryStructure);
    }

    /// <summary>
    /// Initializes the cache directory structure and writes README.txt.
    /// This is called exactly once per CacheLayout instance via Lazy initialization.
    /// </summary>
    private Unit InitializeDirectoryStructure()
    {
        // Create all known subdirectories at once
        Directory.CreateDirectory(_cacheRoot);
        Directory.CreateDirectory(Path.Combine(_cacheRoot, MeshesSubdir));
        Directory.CreateDirectory(Path.Combine(_cacheRoot, TexturesSubdir));
        Directory.CreateDirectory(Path.Combine(_cacheRoot, TexturesSubdir, BodiesSubdir));
        Directory.CreateDirectory(Path.Combine(_cacheRoot, TexturesSubdir, PartsSubdir));
        Directory.CreateDirectory(Path.Combine(_cacheRoot, TexturesSubdir, FacilitiesSubdir));
        Directory.CreateDirectory(Path.Combine(_cacheRoot, IndexSubdir));
        Directory.CreateDirectory(Path.Combine(_cacheRoot, PreviewsSubdir));
        Directory.CreateDirectory(Path.Combine(_cacheRoot, TerrainSubdir));

        // Write README.txt if it doesn't already exist
        var readmePath = Path.Combine(_cacheRoot, ReadmeFileName);
        if (!File.Exists(readmePath))
        {
            try
            {
                var readmeContent = new StringBuilder();
                readmeContent.AppendLine("Periapsis Cache Directory");
                readmeContent.AppendLine("========================");
                readmeContent.AppendLine();
                readmeContent.AppendLine("This folder contains cached assets for the Periapsis engine:");
                readmeContent.AppendLine();
                readmeContent.AppendLine("  meshes/          - Converted .mu model meshes");
                readmeContent.AppendLine("  textures/bodies/ - Decoded celestial body texture blobs");
                readmeContent.AppendLine("  textures/parts/  - Decoded part texture blobs");
                readmeContent.AppendLine("  textures/facilities/ - Decoded KSC building texture blobs");
                readmeContent.AppendLine("  index/           - Persisted part configuration index");
                readmeContent.AppendLine("  previews/        - Rendered part catalogue thumbnails");
                readmeContent.AppendLine("  terrain/         - Terrain chunk elevation grids (per input hash)");
                readmeContent.AppendLine();
                readmeContent.AppendLine("It is safe to delete this entire folder. Doing so will cause a slow");
                readmeContent.AppendLine("initial load on the next run as assets are re-converted from source.");
                readmeContent.AppendLine("Subsequent runs will be fast again.");

                File.WriteAllText(readmePath, readmeContent.ToString());
            }
            catch
            {
                // If README fails to write, it's not fatal; continue anyway
            }
        }

        return default;
    }

    /// <summary>
    /// Validates that a path segment does not contain directory traversal or escape sequences.
    /// Throws ArgumentException if the segment contains invalid patterns.
    /// </summary>
    private static void ValidatePathSegment(string segment)
    {
        // Check for directory separator characters
        if (segment.Contains(Path.DirectorySeparatorChar) || segment.Contains(Path.AltDirectorySeparatorChar))
        {
            throw new ArgumentException(
                $"Path segment contains directory separator: '{segment}'",
                nameof(segment));
        }

        // Check for directory traversal patterns
        if (segment.Contains(".."))
        {
            throw new ArgumentException(
                $"Path segment contains directory traversal pattern: '{segment}'",
                nameof(segment));
        }

        // Check for absolute path indicators
        if (Path.IsPathRooted(segment))
        {
            throw new ArgumentException(
                $"Path segment is an absolute path: '{segment}'",
                nameof(segment));
        }

        // Check for invalid filename characters
        var invalidChars = Path.GetInvalidFileNameChars();
        if (segment.Any(c => invalidChars.Contains(c)))
        {
            throw new ArgumentException(
                $"Path segment contains invalid filename characters: '{segment}'",
                nameof(segment));
        }
    }
}
