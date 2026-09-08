using System;
using System.IO;
using System.Threading;
using Xunit;
using Newtonsoft.Json;
using Periapsis.Data.Cache;

namespace Periapsis.Data.Tests;

public class CacheManagerTests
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
    private string _testSourceDir;

    public CacheManagerTests()
    {
        _testCacheRoot = Path.Combine(
            Path.GetTempPath(),
            "PeriapsisTests",
            $"CacheManager_{Guid.NewGuid()}");
        _testSourceDir = Path.Combine(
            Path.GetTempPath(),
            "PeriapsisTests",
            $"SourceDir_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testCacheRoot);
        Directory.CreateDirectory(_testSourceDir);
    }

    ~CacheManagerTests()
    {
        foreach (var dir in new[] { _testCacheRoot, _testSourceDir })
        {
            if (Directory.Exists(dir))
            {
                try
                {
                    Directory.Delete(dir, recursive: true);
                }
                catch
                {
                    // Swallow errors during cleanup
                }
            }
        }
    }

    private string CreateTestSourceFile(string name)
    {
        var path = Path.Combine(_testSourceDir, name);
        File.WriteAllText(path, $"Test content for {name}");
        return path;
    }

    private string CreateTestContainerFile(string name)
    {
        var path = Path.Combine(_testSourceDir, name);
        File.WriteAllBytes(path, new byte[] { 0x50, 0x4B, 0x03, 0x04 }); // ZIP signature
        return path;
    }

    #region Container+name keying tests

    [Fact]
    public void GenerateCacheKeyForNamedEntry_TwoNamesInSameContainer_YieldDifferentKeys()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var containerPath = CreateTestContainerFile("textures.ksp");

        // Act
        var key1 = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_a");
        var key2 = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_b");

        // Assert
        Assert.NotEmpty(key1);
        Assert.NotEmpty(key2);
        Assert.NotEqual(key1, key2);
    }

    [Fact]
    public void GenerateCacheKeyForNamedEntry_SameNameInSameContainer_YieldsSameKey()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var containerPath = CreateTestContainerFile("textures.ksp");

        // Act
        var key1 = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_a");
        var key2 = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_a");

        // Assert
        Assert.Equal(key1, key2);
    }

    [Fact]
    public void GenerateCacheKeyForNamedEntry_ContainerMtimeChange_InvalidatesBothNames()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var containerPath = CreateTestContainerFile("textures.ksp");

        var key1Before = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_a");
        var key2Before = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_b");

        // Change the file's modification time
        Thread.Sleep(10); // Ensure time difference
        File.WriteAllBytes(containerPath, new byte[] { 0x50, 0x4B, 0x03, 0x04, 0xFF });

        // Act
        var key1After = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_a");
        var key2After = manager.GenerateCacheKeyForNamedEntry(containerPath, "texture_b");

        // Assert: both keys should change when container's mtime changes
        Assert.NotEqual(key1Before, key1After);
        Assert.NotEqual(key2Before, key2After);
    }

    [Fact]
    public void GenerateCacheKeyForNamedEntry_NonexistentContainer_ReturnsEmpty()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var nonexistentPath = Path.Combine(_testSourceDir, "nonexistent.ksp");

        // Act
        var key = manager.GenerateCacheKeyForNamedEntry(nonexistentPath, "texture_a");

        // Assert
        Assert.Empty(key);
    }

    #endregion

    #region Body texture blob cache tests

    [Fact]
    public void IsBodyTextureBlobCached_MissingEntry_ReturnsFalse()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var containerPath = CreateTestContainerFile("bodies.ksp");

        // Act
        var isCached = manager.IsBodyTextureBlobCached(containerPath, "body_texture", out var cachePath);

        // Assert
        Assert.False(isCached);
        Assert.Empty(cachePath);
    }

    [Fact]
    public void RegisterBodyTextureBlob_RegistersAndCanBeQueried()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var containerPath = CreateTestContainerFile("bodies.ksp");
        var key = manager.GenerateCacheKeyForNamedEntry(containerPath, "body_texture");
        var blobPath = manager.GetBodyTextureBlobCachePath(key);

        // Ensure the directory exists
        var dir = Path.GetDirectoryName(blobPath);
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(blobPath, "test blob content");

        // Act
        manager.RegisterBodyTextureBlob(containerPath, "body_texture", blobPath);
        var isCached = manager.IsBodyTextureBlobCached(containerPath, "body_texture", out var returnedPath);

        // Assert
        Assert.True(isCached);
        Assert.NotEmpty(returnedPath);
        Assert.Equal(blobPath, returnedPath);
        Assert.True(File.Exists(returnedPath));
    }

    [Fact]
    public void IsBodyTextureBlobCached_MissingBlobFile_ReturnsFalse()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var containerPath = CreateTestContainerFile("bodies.ksp");
        var blobPath = Path.Combine(_testCacheRoot, "nonexistent.blob");

        // Act
        manager.RegisterBodyTextureBlob(containerPath, "body_texture", blobPath);
        var isCached = manager.IsBodyTextureBlobCached(containerPath, "body_texture", out _);

        // Assert
        Assert.False(isCached); // File doesn't exist, so it's not cached
    }

    #endregion

    #region Part texture blob cache tests

    [Fact]
    public void IsPartTextureBlobCached_MissingEntry_ReturnsFalse()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var texturePath = CreateTestSourceFile("texture.png");

        // Act
        var isCached = manager.IsPartTextureBlobCached(texturePath, out var cachePath);

        // Assert
        Assert.False(isCached);
        Assert.Empty(cachePath);
    }

    [Fact]
    public void RegisterPartTextureBlob_RegistersAndCanBeQueried()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var texturePath = CreateTestSourceFile("texture.png");
        var key = manager.GenerateCacheKey(texturePath);
        var blobPath = manager.GetPartTextureBlobCachePath(key);

        // Ensure the directory exists
        var dir = Path.GetDirectoryName(blobPath);
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        File.WriteAllText(blobPath, "test part blob content");

        // Act
        manager.RegisterPartTextureBlob(texturePath, blobPath);
        var isCached = manager.IsPartTextureBlobCached(texturePath, out var returnedPath);

        // Assert
        Assert.True(isCached);
        Assert.NotEmpty(returnedPath);
        Assert.Equal(blobPath, returnedPath);
        Assert.True(File.Exists(returnedPath));
    }

    #endregion

    #region Blob cache path generation tests

    [Fact]
    public void GetBodyTextureBlobCachePath_ReturnsValidPath()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var hash = "abc123def456";

        // Act
        var path = manager.GetBodyTextureBlobCachePath(hash);

        // Assert
        Assert.NotEmpty(path);
        Assert.Contains("bodies", path);
        Assert.EndsWith(".blob", path);
    }

    [Fact]
    public void GetPartTextureBlobCachePath_ReturnsValidPath()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var hash = "xyz789abc123";

        // Act
        var path = manager.GetPartTextureBlobCachePath(hash);

        // Assert
        Assert.NotEmpty(path);
        Assert.Contains("parts", path);
        Assert.EndsWith(".blob", path);
    }

    #endregion

    #region IDisposable tests

    [Fact]
    public void Dispose_FlushesPendingRegistrations_ToFile()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var sourcePath = CreateTestSourceFile("mesh.mu");
        var cacheKey = manager.GenerateCacheKey(sourcePath);
        var cachePath = manager.GetMeshCachePath(cacheKey);
        var dir = Path.GetDirectoryName(cachePath);
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        // Register a mesh (does not flush to disk)
        manager.RegisterMesh(sourcePath, cachePath);

        // Act
        manager.Dispose();

        // Assert: manifest file should exist and contain our registration
        var manifestPath = Path.Combine(_testCacheRoot, "cache.manifest.json");
        Assert.True(File.Exists(manifestPath), "Manifest file should exist after Dispose");

        var manifestJson = File.ReadAllText(manifestPath);
        var manifest = JsonConvert.DeserializeObject<CacheManifest>(manifestJson);
        Assert.NotNull(manifest);
        Assert.NotEmpty(manifest.Entries);

        // Verify our specific registration is in the manifest
        var entry = manifest.Entries.Find(e => e.Key == cacheKey);
        Assert.NotNull(entry);
        Assert.Equal(CacheEntryType.Mesh, entry.Type);
        Assert.Equal(sourcePath, entry.SourcePath);
    }

    [Fact]
    public void Dispose_MultipleTimesIsNoOp()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);
        var sourcePath = CreateTestSourceFile("mesh2.mu");
        var cacheKey = manager.GenerateCacheKey(sourcePath);
        var cachePath = manager.GetMeshCachePath(cacheKey);
        var dir = Path.GetDirectoryName(cachePath);
        if (!Directory.Exists(dir))
            Directory.CreateDirectory(dir);

        manager.RegisterMesh(sourcePath, cachePath);

        // Act & Assert
        // First dispose
        manager.Dispose();

        var manifestPath = Path.Combine(_testCacheRoot, "cache.manifest.json");
        Assert.True(File.Exists(manifestPath), "Manifest should exist after first Dispose");
        var firstManifestModTime = File.GetLastWriteTimeUtc(manifestPath);

        // Small delay to ensure different mtime if file were rewritten
        Thread.Sleep(50);

        // Second dispose should not throw and should not rewrite the file
        manager.Dispose();

        var secondManifestModTime = File.GetLastWriteTimeUtc(manifestPath);
        Assert.Equal(firstManifestModTime, secondManifestModTime);
    }

    [Fact]
    public void Dispose_WithNoRegistrations_IsHarmless()
    {
        // Arrange
        var provider = new MockCachePathProvider(_testCacheRoot);
        var manager = new CacheManager(provider);

        // Act & Assert
        manager.Dispose(); // Should not throw even with no registrations
        manager.Dispose(); // Multiple calls should be safe
    }

    #endregion
}
