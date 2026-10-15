// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Data.Cache;

namespace Periapsis.GodotHead;

/// <summary>
/// Where the per-user derived cache lives (plan 273): the folder the Unity head's <c>UnityCachePathProvider</c> names, so the two heads share one cache and the
/// settings screen of either shows and clears the same files. Windows <c>%LOCALAPPDATA%/Periapsis/Cache</c>, macOS <c>~/Library/Caches/Periapsis</c>, elsewhere
/// <c>$XDG_CACHE_HOME/Periapsis</c> or <c>~/.cache/Periapsis</c>. An explicit folder (<c>-cache</c>) replaces it; harness runs always pass one.
/// </summary>
public sealed class GodotCachePath : ICachePathProvider
{
    private const string ProductName = "Periapsis";
    private readonly string? _explicit;

    /// <param name="explicitRoot">The cache folder to use instead of the per-user one, or null.</param>
    public GodotCachePath(string? explicitRoot) => _explicit = string.IsNullOrWhiteSpace(explicitRoot) ? null : Path.GetFullPath(explicitRoot);

    public string GetCacheRootPath()
    {
        if (_explicit is not null)
            return _explicit;
        if (OperatingSystem.IsWindows())
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ProductName, "Cache");
        var home = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
        if (OperatingSystem.IsMacOS())
            return Path.Combine(home, "Library", "Caches", ProductName);
        var xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        return Path.Combine(string.IsNullOrEmpty(xdg) ? Path.Combine(home, ".cache") : xdg, ProductName);
    }
}
