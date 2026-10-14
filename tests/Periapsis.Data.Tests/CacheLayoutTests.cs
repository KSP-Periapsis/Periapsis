// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Data.Cache;

namespace Periapsis.Data.Tests;

public class CacheLayoutTests
{
    private class MockCachePathProvider : ICachePathProvider
    {
        private readonly string _rootPath;

        public MockCachePathProvider(string rootPath)
        {
            _rootPath = rootPath;
        }

        public string GetCacheRootPath() => _rootPath;
    }

    private string _testCacheRoot;

    public CacheLayoutTests()
    {
        _testCacheRoot = Path.Combine(
            Path.GetTempPath(),
            "PeriapsisTests",
            Guid.NewGuid().ToString());
        Directory.CreateDirectory(_testCacheRoot);
    }

    ~CacheLayoutTests()
    {
        if (Directory.Exists(_testCacheRoot))
        {
            try
            {
                Directory.Delete(_testCacheRoot, recursive: true);
            }
            catch
            {
                // Swallow errors during cleanup
            }
        }
    }

    [Fact]
    public void Cache_root_is_created_on_first_access()
    {
        var testPath = Path.Combine(_testCacheRoot, Guid.NewGuid().ToString());
        var provider = new MockCachePathProvider(testPath);
        var layout = new CacheLayout(provider);

        Assert.False(Directory.Exists(testPath));

        var root = layout.GetCacheRootPath();

        Assert.True(Directory.Exists(root));
        Assert.Equal(testPath, root);
    }

    [Fact]
    public void README_txt_is_written_on_first_access()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var readmePath = Path.Combine(_testCacheRoot, "README.txt");
        Assert.False(File.Exists(readmePath));

        layout.GetCacheRootPath();

        Assert.True(File.Exists(readmePath));
        var content = File.ReadAllText(readmePath);
        Assert.Contains("Periapsis Cache", content);
        Assert.Contains("meshes/", content);
        Assert.Contains("bodies/", content);
        Assert.Contains("parts/", content);
        Assert.Contains("safe to delete", content);
    }

    [Fact]
    public void README_txt_is_not_overwritten_on_subsequent_access()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        layout.GetCacheRootPath();
        var readmePath = Path.Combine(_testCacheRoot, "README.txt");
        var originalContent = File.ReadAllText(readmePath);
        var originalTime = File.GetLastWriteTimeUtc(readmePath);

        // Small delay to ensure timestamp would differ
        System.Threading.Thread.Sleep(10);

        layout.GetCacheRootPath();
        var newContent = File.ReadAllText(readmePath);
        var newTime = File.GetLastWriteTimeUtc(readmePath);

        Assert.Equal(originalContent, newContent);
        Assert.Equal(originalTime, newTime);
    }

    [Fact]
    public void Mesh_cache_path_is_under_meshes_subfolder()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var meshPath = layout.GetMeshCachePath("testhash");

        Assert.True(meshPath.Contains("meshes"));
        Assert.True(meshPath.StartsWith(_testCacheRoot));
        Assert.True(meshPath.EndsWith(".mesh.bin"));
        Assert.True(Directory.Exists(Path.GetDirectoryName(meshPath)));
    }

    [Fact]
    public void Texture_cache_path_is_under_textures_subfolder()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var texPath = layout.GetTextureCachePath("testhash");

        Assert.True(texPath.Contains("textures"));
        Assert.True(texPath.StartsWith(_testCacheRoot));
        Assert.True(texPath.EndsWith(".png"));
        Assert.True(Directory.Exists(Path.GetDirectoryName(texPath)));
    }

    [Fact]
    public void Body_texture_blob_path_is_under_textures_bodies_subfolder()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var bodyTexPath = layout.GetBodyTextureBlobPath("testhash");

        Assert.True(bodyTexPath.Contains("textures"));
        Assert.True(bodyTexPath.Contains("bodies"));
        Assert.True(bodyTexPath.StartsWith(_testCacheRoot));
        Assert.True(bodyTexPath.EndsWith(".blob"));
        Assert.True(Directory.Exists(Path.GetDirectoryName(bodyTexPath)));
    }

    [Fact]
    public void Part_texture_blob_path_is_under_textures_parts_subfolder()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var partTexPath = layout.GetPartTextureBlobPath("testhash");

        Assert.True(partTexPath.Contains("textures"));
        Assert.True(partTexPath.Contains("parts"));
        Assert.True(partTexPath.StartsWith(_testCacheRoot));
        Assert.True(partTexPath.EndsWith(".blob"));
        Assert.True(Directory.Exists(Path.GetDirectoryName(partTexPath)));
    }

    [Fact]
    public void Manifest_path_is_at_cache_root()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var manifestPath = layout.GetManifestPath();

        Assert.Equal(_testCacheRoot, Path.GetDirectoryName(manifestPath));
        Assert.Equal("cache.manifest.json", Path.GetFileName(manifestPath));
    }

    [Fact]
    public void Fingerprint_path_is_at_cache_root()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var fingerprintPath = layout.GetFingerprintPath();

        Assert.Equal(_testCacheRoot, Path.GetDirectoryName(fingerprintPath));
        Assert.Equal("fingerprint.json", Path.GetFileName(fingerprintPath));
    }

    [Fact]
    public void Part_config_index_path_is_under_index_subfolder()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var indexPath = layout.GetPartConfigIndexPath("fingerprintHash");

        Assert.True(indexPath.Contains("index"));
        Assert.True(indexPath.StartsWith(_testCacheRoot));
        Assert.True(indexPath.EndsWith(".index.json"));
        Assert.True(Directory.Exists(Path.GetDirectoryName(indexPath)));
    }

    [Fact]
    public void Preview_cache_path_is_under_previews_subfolder()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var previewPath = layout.GetPreviewCachePath("partName");

        Assert.True(previewPath.Contains("previews"));
        Assert.True(previewPath.StartsWith(_testCacheRoot));
        Assert.True(previewPath.EndsWith(".png"));
        Assert.True(Directory.Exists(Path.GetDirectoryName(previewPath)));
    }

    [Fact]
    public void Path_getters_are_io_free_after_initialization()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        // Resolve a path once to trigger initialization
        var initialPath = layout.GetMeshCachePath("hash1");
        Assert.True(Directory.Exists(Path.GetDirectoryName(initialPath)));

        // Delete the meshes subfolder
        var meshDir = Path.Combine(_testCacheRoot, "meshes");
        Directory.Delete(meshDir, recursive: true);
        Assert.False(Directory.Exists(meshDir));

        // Resolve another path; it should NOT recreate the deleted directory
        // because the getter does pure path composition with no I/O
        var secondPath = layout.GetMeshCachePath("hash2");
        Assert.False(
            Directory.Exists(meshDir),
            "Path getter performed I/O (Directory.CreateDirectory) when it should be pure path composition");

        // The path returned should still be correct
        Assert.True(secondPath.Contains("meshes"));
        Assert.True(secondPath.StartsWith(_testCacheRoot));
    }

    [Fact]
    public void Hostile_path_segments_are_rejected_or_safe()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var hostileInputs = new[]
        {
            "../../evil",
            "..\\..\\evil",
            "/etc/passwd",
            "a/b",
            "c\\d",
            "name:with:colons",  // Invalid on Windows
            "name|with|pipes",   // Invalid on Windows
            "name<with>angles"   // Invalid on Windows
        };

        foreach (var hostile in hostileInputs)
        {
            // Each should either throw or resolve strictly within its expected subfolder
            try
            {
                var path = layout.GetPreviewCachePath(hostile);

                // If it didn't throw, verify the path is genuinely safe
                var fullPath = Path.GetFullPath(path);
                var cacheRootFull = Path.GetFullPath(_testCacheRoot);

                Assert.True(
                    fullPath.StartsWith(cacheRootFull, StringComparison.OrdinalIgnoreCase),
                    $"Unsafe path resolution for input '{hostile}': '{fullPath}' escapes '{cacheRootFull}'");
            }
            catch (ArgumentException)
            {
                // Expected for invalid paths; this is the chosen behavior: reject with exception
            }
        }
    }

    [Fact]
    public void No_benign_path_escapes_the_cache_root()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var paths = new[]
        {
            layout.GetCacheRootPath(),
            layout.GetMeshCachePath("hash1"),
            layout.GetTextureCachePath("hash2"),
            layout.GetBodyTextureBlobPath("hash3"),
            layout.GetPartTextureBlobPath("hash4"),
            layout.GetManifestPath(),
            layout.GetFingerprintPath(),
            layout.GetPartConfigIndexPath("hash5"),
            layout.GetPreviewCachePath("partName")
        };

        foreach (var path in paths)
        {
            Assert.True(
                path.StartsWith(_testCacheRoot, StringComparison.OrdinalIgnoreCase),
                $"Path '{path}' does not start with cache root '{_testCacheRoot}'");

            // Ensure the path doesn't escape via ".." traversal
            var fullPath = Path.GetFullPath(path);
            Assert.True(
                fullPath.StartsWith(
                    Path.GetFullPath(_testCacheRoot),
                    StringComparison.OrdinalIgnoreCase),
                $"Full path '{fullPath}' escapes cache root");
        }
    }

    [Fact]
    public void Clear_all_cache_removes_all_subfolders_and_files()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        // Create various cache files
        var meshPath = layout.GetMeshCachePath("hash1");
        var texPath = layout.GetTextureCachePath("hash2");
        var bodyTexPath = layout.GetBodyTextureBlobPath("hash3");
        var partTexPath = layout.GetPartTextureBlobPath("hash4");
        var indexPath = layout.GetPartConfigIndexPath("hash5");
        var previewPath = layout.GetPreviewCachePath("partName");

        // Write test files
        File.WriteAllText(meshPath, "mesh data");
        File.WriteAllText(texPath, "texture data");
        File.WriteAllText(bodyTexPath, "body texture data");
        File.WriteAllText(partTexPath, "part texture data");
        File.WriteAllText(indexPath, "index data");
        File.WriteAllText(previewPath, "preview data");
        File.WriteAllText(layout.GetManifestPath(), "manifest");
        File.WriteAllText(layout.GetFingerprintPath(), "fingerprint");

        Assert.True(File.Exists(meshPath));
        Assert.True(File.Exists(texPath));
        Assert.True(File.Exists(bodyTexPath));
        Assert.True(File.Exists(partTexPath));
        Assert.True(File.Exists(indexPath));
        Assert.True(File.Exists(previewPath));

        layout.ClearAllCache();

        Assert.False(File.Exists(meshPath), "Mesh cache file not deleted");
        Assert.False(File.Exists(texPath), "Texture cache file not deleted");
        Assert.False(File.Exists(bodyTexPath), "Body texture blob not deleted");
        Assert.False(File.Exists(partTexPath), "Part texture blob not deleted");
        Assert.False(File.Exists(indexPath), "Index file not deleted");
        Assert.False(File.Exists(previewPath), "Preview file not deleted");
        Assert.False(File.Exists(layout.GetManifestPath()), "Manifest not deleted");
        Assert.False(File.Exists(layout.GetFingerprintPath()), "Fingerprint not deleted");
    }

    [Fact]
    public void Re_initialization_after_clear_recreates_directory_structure()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        // First initialization
        var meshPath1 = layout.GetMeshCachePath("hash1");
        Assert.True(Directory.Exists(Path.GetDirectoryName(meshPath1)));

        // Clear everything
        layout.ClearAllCache();
        var meshDir = Path.GetDirectoryName(meshPath1);
        Assert.False(Directory.Exists(meshDir));

        // Resolve a path again; should re-initialize and recreate directories
        var meshPath2 = layout.GetMeshCachePath("hash2");
        Assert.True(
            Directory.Exists(Path.GetDirectoryName(meshPath2)),
            "Directory structure not recreated after ClearAllCache");
    }

    [Fact]
    public void Different_hashes_produce_different_mesh_paths()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var path1 = layout.GetMeshCachePath("hash1");
        var path2 = layout.GetMeshCachePath("hash2");

        Assert.NotEqual(path1, path2);
        Assert.All(new[] { path1, path2 }, p => Assert.True(p.Contains("meshes")));
    }

    [Fact]
    public void Different_part_names_produce_different_preview_paths()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var path1 = layout.GetPreviewCachePath("part1");
        var path2 = layout.GetPreviewCachePath("part2");

        Assert.NotEqual(path1, path2);
        Assert.All(new[] { path1, path2 }, p => Assert.True(p.Contains("previews")));
    }

    [Fact]
    public void Previews_directory_path_returns_the_previews_folder()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var previewsDir = layout.GetPreviewsDirectoryPath();

        Assert.True(previewsDir.Contains("previews"));
        Assert.True(previewsDir.StartsWith(_testCacheRoot));
        Assert.True(Directory.Exists(previewsDir));
    }

    [Fact]
    public void GetTerrainChunkDirectory_is_under_terrain_and_rejects_path_segments()
    {
        var provider = new MockCachePathProvider(_testCacheRoot);
        var layout = new CacheLayout(provider);

        var dir = layout.GetTerrainChunkDirectory("10b12f0e61acf5ecdc63ccf1993c49a3");

        Assert.Equal(Path.Combine(_testCacheRoot, "terrain", "10b12f0e61acf5ecdc63ccf1993c49a3"), dir);
        Assert.True(Directory.Exists(Path.Combine(_testCacheRoot, "terrain")));
        Assert.ThrowsAny<ArgumentException>(() => layout.GetTerrainChunkDirectory("../escape"));
    }

    [Fact]
    public void Constants_are_accessible_for_validation()
    {
        // Ensure the constants used by CacheLayout are as expected
        Assert.Equal("meshes", CacheLayout.MeshesSubdir);
        Assert.Equal("textures", CacheLayout.TexturesSubdir);
        Assert.Equal("bodies", CacheLayout.BodiesSubdir);
        Assert.Equal("parts", CacheLayout.PartsSubdir);
        Assert.Equal("index", CacheLayout.IndexSubdir);
        Assert.Equal("previews", CacheLayout.PreviewsSubdir);
        Assert.Equal("cache.manifest.json", CacheLayout.ManifestFileName);
        Assert.Equal("fingerprint.json", CacheLayout.FingerprintFileName);
    }
}
