// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Cache;

/// <summary>
/// Interface for providing the cache root path.
/// Implemented by the host (Unity, Headless, etc.) to inject platform-specific paths.
/// </summary>
public interface ICachePathProvider
{
    /// <summary>
    /// Returns the root directory for the derived cache.
    /// Example: Application.persistentDataPath + "/PeriapsisCache"
    /// </summary>
    string GetCacheRootPath();
}
