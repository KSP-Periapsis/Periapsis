// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Periapsis.Data.Shaders;

/// <summary>Outcome of <see cref="ShaderBundleCache.GetOrBuild"/>.</summary>
public sealed class ShaderBundleCacheResult
{
    public string BundlePath { get; internal set; } = "";
    public string Key { get; internal set; } = "";
    /// <summary>True when the bundle was built this call (cold); false on a cache hit (warm).</summary>
    public bool Built { get; internal set; }
    /// <summary>Wall time of the whole call, key computation included.</summary>
    public long ElapsedMilliseconds { get; internal set; }
    /// <summary>The build report; null on a cache hit.</summary>
    public ShaderBundleBuildResult? Build { get; internal set; }
    /// <summary>Container key, name and source of every packed shader, from the index written beside the bundle.</summary>
    public IReadOnlyList<ShaderIndexEntry> Index { get; internal set; } = Array.Empty<ShaderIndexEntry>();
}

/// <summary>
/// The synthetic shader bundle as a per-user cache (docs/27 §5, §7): built on the user's machine from the user's
/// install, kept under the Periapsis cache root, never in the repo or a build. Keyed by the install's build identity
/// and the player Shader layout hash; rebuilt when either changes. Plan 216.
/// </summary>
public static class ShaderBundleCache
{
    /// <summary>Bump when the builder's output for the same install changes.</summary>
    public const int FormatVersion = 2;

    public const string Subdirectory = "shaders";
    private const string FilePrefix = "part-shaders-";
    private const string FileExtension = ".bundle";

    /// <summary>
    /// Cache key: SHA-256 over the format version, the build-id file, the player Shader layout hash, and the name, size
    /// and modification time of each player file that carries shaders. Reads metadata only.
    /// </summary>
    public static string ComputeKey(string installRoot)
    {
        var (hash, files, _) = ShaderBundleBuilder.ReadPlayerShaderIdentity(installRoot);
        var sb = new StringBuilder();
        sb.Append("format=").Append(FormatVersion).Append('\n');
        sb.Append("build=").Append(ShaderBundleBuilder.Hex(InstallLayout.BuildIdBytes(installRoot))).Append('\n');
        sb.Append("shader-layout=").Append(hash).Append('\n');
        foreach (var f in files)
        {
            var fi = new FileInfo(f);
            sb.Append(fi.Name).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append('\n');
        }
        using var sha = SHA256.Create();
        return ShaderBundleBuilder.Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>The name index beside a bundle: one <c>key TAB name TAB sourceFile TAB sourcePathId</c> line per shader, so a reader can load one by name.</summary>
    public static string IndexPathFor(string bundlePath) => bundlePath + ".index.tsv";

    private static IReadOnlyList<ShaderIndexEntry>? ReadIndex(string bundlePath)
    {
        var p = IndexPathFor(bundlePath);
        if (!File.Exists(p)) return null;
        var list = new List<ShaderIndexEntry>();
        foreach (var line in File.ReadAllLines(p, Encoding.UTF8))
        {
            var cols = line.Split('	');
            if (cols.Length != 4 || cols[0].Length == 0 || cols[2].Length == 0) return null; // old 2-column form: a miss
            if (!long.TryParse(cols[3], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var pid)) return null;
            list.Add(new ShaderIndexEntry(cols[0], cols[1], cols[2], pid));
        }
        return list.Count > 0 ? list : null;
    }

    public static string BundlePathFor(string cacheRoot, string key) =>
        Path.Combine(cacheRoot, Subdirectory, FilePrefix + key.Substring(0, 16).ToLowerInvariant() + FileExtension);

    /// <summary>
    /// Return the cached bundle for this install, building it first when it is missing or stale. Older bundles in the
    /// cache folder are deleted after a build. Throws when the install cannot be read (layout unknown, inexact object).
    /// </summary>
    public static ShaderBundleCacheResult GetOrBuild(string installRoot, string cacheRoot)
    {
        if (string.IsNullOrEmpty(installRoot)) throw new ArgumentException("install root required", nameof(installRoot));
        if (string.IsNullOrEmpty(cacheRoot)) throw new ArgumentException("cache root required", nameof(cacheRoot));
        var sw = Stopwatch.StartNew();
        var key = ComputeKey(installRoot);
        var path = BundlePathFor(cacheRoot, key);
        if (File.Exists(path) && new FileInfo(path).Length > 0 && ReadIndex(path) is { } cachedIndex)
            return new ShaderBundleCacheResult { BundlePath = path, Key = key, Built = false, ElapsedMilliseconds = sw.ElapsedMilliseconds, Index = cachedIndex };

        var build = ShaderBundleBuilder.Build(installRoot);
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, build.Bundle);
        if (File.Exists(path)) File.Delete(path);
        File.Move(tmp, path);
        File.WriteAllLines(IndexPathFor(path), build.Index.Select(e => e.Key + "\t" + e.Name + "\t" + e.SourceFile + "\t" + e.SourcePathId.ToString(System.Globalization.CultureInfo.InvariantCulture)), Encoding.UTF8);
        foreach (var old in Directory.GetFiles(dir, FilePrefix + "*"))
        {
            if (old.StartsWith(path, StringComparison.OrdinalIgnoreCase)) continue; // the bundle and its index
            try { File.Delete(old); }
            catch (IOException) { } // in use by a running instance; the next build retries
            catch (UnauthorizedAccessException) { }
        }
        return new ShaderBundleCacheResult { BundlePath = path, Key = key, Built = true, ElapsedMilliseconds = sw.ElapsedMilliseconds, Build = build, Index = build.Index };
    }
}
