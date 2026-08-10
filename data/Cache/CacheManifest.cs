namespace Periapsis.Data.Cache;

/// <summary>
/// Cache manifest tracking all cached entries.
/// </summary>
public class CacheManifest
{
    public int Version { get; set; } = 1;
    public string? InstallPath { get; set; }
    public List<CacheEntry> Entries { get; set; } = new();

    /// <summary>
    /// Gets an entry by cache key.
    /// </summary>
    public CacheEntry? GetEntry(string key)
    {
        return Entries.FirstOrDefault(e => e.Key == key);
    }

    /// <summary>
    /// Adds or updates an entry.
    /// </summary>
    public void AddOrUpdate(CacheEntry entry)
    {
        var existing = GetEntry(entry.Key);
        if (existing != null)
        {
            Entries.Remove(existing);
        }
        Entries.Add(entry);
    }

    /// <summary>
    /// Removes an entry by cache key.
    /// </summary>
    public void Remove(string key)
    {
        Entries.RemoveAll(e => e.Key == key);
    }

    /// <summary>
    /// Clears all entries.
    /// </summary>
    public void Clear()
    {
        Entries.Clear();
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
