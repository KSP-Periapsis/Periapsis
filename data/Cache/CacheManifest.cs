// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Concurrent;

namespace Periapsis.Data.Cache;

/// <summary>
/// Cache manifest tracking all cached entries.
/// Thread-safe with O(1) lookup via in-memory dictionary index.
/// Dirty-flag batching to avoid rewriting the full manifest per entry.
/// Implements IDisposable for cleanup of the ReaderWriterLockSlim.
/// </summary>
public class CacheManifest : IDisposable
{
    /// <summary>
    /// In-memory dictionary for O(1) lookups. Built from Entries on load,
    /// kept in sync on mutations. Not serialized — the on-disk JSON shape is unchanged.
    /// </summary>
    private readonly Dictionary<string, CacheEntry> _index = new();

    /// <summary>
    /// Synchronization for thread-safe concurrent access.
    /// ReaderWriterLockSlim allows many concurrent readers (fast lookups)
    /// and exclusive writers (mutations). Chosen for concurrency on worker threads
    /// during blocks 4, 7, 8 where hundreds of registrations race.
    /// </summary>
    private readonly ReaderWriterLockSlim _lock = new();

    private bool _disposed = false;

    /// <summary>
    /// Dirty flag: true if changes have been made but not yet persisted to disk.
    /// Callers invoke Flush() or SaveAndFlush() at phase boundaries instead of
    /// per-entry. This batches hundreds of registrations into a few writes.
    /// </summary>
    private bool _isDirty = false;

    public int Version { get; set; } = 1;
    public string? InstallPath { get; set; }
    public List<CacheEntry> Entries { get; set; } = new();

    /// <summary>
    /// Gets an entry by cache key. O(1) via dictionary lookup.
    /// Thread-safe for concurrent readers.
    /// </summary>
    public CacheEntry? GetEntry(string key)
    {
        _lock.EnterReadLock();
        try
        {
            _index.TryGetValue(key, out var entry);
            return entry;
        }
        finally
        {
            _lock.ExitReadLock();
        }
    }

    /// <summary>
    /// Adds or updates an entry. Marks the manifest as dirty.
    /// Thread-safe for concurrent writers and readers.
    /// </summary>
    public void AddOrUpdate(CacheEntry entry)
    {
        Guard.ThrowIfNull(entry);

        _lock.EnterWriteLock();
        try
        {
            // Remove old entry if exists
            if (_index.TryGetValue(entry.Key, out var existing))
            {
                Entries.Remove(existing);
            }

            // Add new entry
            Entries.Add(entry);
            _index[entry.Key] = entry;
            _isDirty = true;
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Removes an entry by cache key.
    /// Thread-safe for concurrent writers and readers.
    /// </summary>
    public void Remove(string key)
    {
        _lock.EnterWriteLock();
        try
        {
            if (_index.TryGetValue(key, out var entry))
            {
                Entries.Remove(entry);
                _index.Remove(key);
                _isDirty = true;
            }
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Clears all entries.
    /// Thread-safe for concurrent writers and readers.
    /// </summary>
    public void Clear()
    {
        _lock.EnterWriteLock();
        try
        {
            Entries.Clear();
            _index.Clear();
            _isDirty = true;
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Checks if the manifest has unsaved changes.
    /// </summary>
    public bool IsDirty
    {
        get
        {
            _lock.EnterReadLock();
            try
            {
                return _isDirty;
            }
            finally
            {
                _lock.ExitReadLock();
            }
        }
    }

    /// <summary>
    /// Marks the manifest as clean (synced to disk).
    /// Callers should invoke this only after a successful save.
    /// </summary>
    public void MarkClean()
    {
        _lock.EnterWriteLock();
        try
        {
            _isDirty = false;
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Rebuilds the index from the Entries list.
    /// Used after deserialization to sync the in-memory dictionary with the loaded list.
    /// </summary>
    public void RebuildIndex()
    {
        _lock.EnterWriteLock();
        try
        {
            _index.Clear();
            foreach (var entry in Entries)
            {
                _index[entry.Key] = entry;
            }
            _isDirty = false;
        }
        finally
        {
            _lock.ExitWriteLock();
        }
    }

    /// <summary>
    /// Disposes the ReaderWriterLockSlim.
    /// Idempotent: safe to call multiple times without throwing.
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
            try
            {
                _lock?.Dispose();
            }
            catch
            {
                // Swallow disposal exceptions
            }
        }

        _disposed = true;
    }
}

/// <summary>
/// A single cache entry.
/// </summary>
public class CacheEntry
{
    public string Key { get; set; } = string.Empty;
    public string SourcePath { get; set; } = string.Empty;
    public DateTime SourceModTime { get; set; }
    public string CachePath { get; set; } = string.Empty;
    public CacheEntryType Type { get; set; }
}

/// <summary>
/// Type of cached asset.
/// </summary>
public enum CacheEntryType
{
    Mesh,
    Texture
}
