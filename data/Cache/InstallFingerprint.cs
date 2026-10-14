// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace Periapsis.Data.Cache;

/// <summary>
/// Fingerprint computation status.
/// </summary>
public enum FingerprintStatus
{
    /// <summary>
    /// Fingerprint was computed successfully.
    /// </summary>
    Normal,

    /// <summary>
    /// Fingerprint could not be computed due to an I/O or enumeration error.
    /// This is distinct from an empty install and must never be persisted.
    /// </summary>
    CouldNotDetermine
}

/// <summary>
/// Computes and classifies an install fingerprint by metadata walk of GameData.
/// Metadata-only: collects relative path, size, and modification time for each .cfg and .mu file.
/// No file content is read, making this fast even on slow disks.
/// Uses relative paths in the hash, so the same install moved or mounted at a different path
/// will compute to the same fingerprint.
/// </summary>
public class InstallFingerprint
{
    /// <summary>
    /// The file extensions to fingerprint.
    /// </summary>
    private static readonly string[] RelevantExtensions = { ".cfg", ".mu" };

    /// <summary>
    /// The computed hash and file count.
    /// </summary>
    public string Hash { get; set; } = string.Empty;

    /// <summary>
    /// The total count of .cfg and .mu files.
    /// </summary>
    public int FileCount { get; set; }

    /// <summary>
    /// The status of the fingerprint computation.
    /// Normal means the fingerprint was successfully computed.
    /// CouldNotDetermine means an error occurred during enumeration; never persist this state.
    /// </summary>
    [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
    public FingerprintStatus Status { get; set; } = FingerprintStatus.Normal;

    /// <summary>
    /// Computes a fingerprint for the GameData directory by walking the directory tree,
    /// collecting relative paths, sizes, and modification times of .cfg and .mu files,
    /// and reducing to a hash.
    /// Metadata-only: does not open files, so remains fast even on slow disks.
    /// Performs a single directory walk, filtering by extension for efficiency.
    /// </summary>
    /// <param name="gameDataPath">Path to the GameData directory to fingerprint.</param>
    /// <returns>A new fingerprint with Status=Normal (empty install), or Status=CouldNotDetermine if enumeration failed.
    /// A fingerprint with Status=CouldNotDetermine must never be persisted.</returns>
    public static InstallFingerprint ComputeFingerprint(string gameDataPath)
    {
        Guard.ThrowIfNullOrEmpty(gameDataPath);

        if (!Directory.Exists(gameDataPath))
        {
            // Directory does not exist: return empty but normal (not an error state)
            return new InstallFingerprint
            {
                Hash = string.Empty,
                FileCount = 0,
                Status = FingerprintStatus.Normal
            };
        }

        // Enumerate all .cfg and .mu files under GameData in a single walk
        var files = new List<FileMetadata>();
        var extensionSet = new HashSet<string>(RelevantExtensions, StringComparer.OrdinalIgnoreCase);

        try
        {
            // Single recursive walk of the entire tree
            var allFiles = Directory.EnumerateFiles(gameDataPath, "*", SearchOption.AllDirectories);

            foreach (var filePath in allFiles)
            {
                try
                {
                    var extension = Path.GetExtension(filePath);
                    // Filter by extension
                    if (!extensionSet.Contains(extension))
                        continue;

                    var info = new FileInfo(filePath);
                    // Store metadata: relative path, size, mtime
                    var relativePath = Path.GetRelativePath(gameDataPath, filePath);
                    // Normalize to forward slashes for consistent hashing across platforms
                    relativePath = relativePath.Replace(Path.DirectorySeparatorChar, '/');

                    files.Add(new FileMetadata
                    {
                        RelativePath = relativePath,
                        Size = info.Length,
                        ModificationTimeUtc = info.LastWriteTimeUtc
                    });
                }
                catch
                {
                    // Silently skip files we cannot stat
                }
            }
        }
        catch
        {
            // If enumeration fails entirely, return CouldNotDetermine state
            // This is distinct from an empty install and must never be persisted
            return new InstallFingerprint
            {
                Hash = string.Empty,
                FileCount = 0,
                Status = FingerprintStatus.CouldNotDetermine
            };
        }

        // Sort by relative path for deterministic ordering
        files.Sort((a, b) => string.Compare(a.RelativePath, b.RelativePath, StringComparison.Ordinal));

        // For empty directory, return empty hash with Normal status
        if (files.Count == 0)
        {
            return new InstallFingerprint
            {
                Hash = string.Empty,
                FileCount = 0,
                Status = FingerprintStatus.Normal
            };
        }

        // Hash the metadata
        var hash = ComputeHash(files);

        return new InstallFingerprint
        {
            Hash = hash,
            FileCount = files.Count,
            Status = FingerprintStatus.Normal
        };
    }

    /// <summary>
    /// Computes a hash from the list of file metadata.
    /// Each file contributes its relative path, size, and mtime to the hash input.
    /// </summary>
    private static string ComputeHash(List<FileMetadata> files)
    {
        var input = new StringBuilder();
        foreach (var file in files)
        {
            input.Append(file.RelativePath);
            input.Append('|');
            input.Append(file.Size);
            input.Append('|');
            input.Append(file.ModificationTimeUtc.Ticks);
            input.Append('\n');
        }

        using var sha256 = SHA256.Create();
        var bytes = Encoding.UTF8.GetBytes(input.ToString());
        var hash = sha256.ComputeHash(bytes);

        // Convert to hex string
        var sb = new StringBuilder(hash.Length * 2);
        foreach (var b in hash)
            sb.Append(b.ToString("x2"));
        return sb.ToString();
    }

    /// <summary>
    /// Compares this fingerprint against a stored fingerprint to classify the run.
    /// If this fingerprint has Status=CouldNotDetermine, returns Indeterminate and does not
    /// classify as Changed (does not invalidate the cache).
    /// </summary>
    /// <param name="storedFingerprint">The fingerprint from the previous run, or null/empty if never stored.</param>
    /// <returns>A classification. For Changed runs, FilesAdded and FilesRemoved indicate direction of change.</returns>
    public RunStatus ClassifyRun(InstallFingerprint? storedFingerprint)
    {
        // If this fingerprint could not be determined, return Indeterminate
        // This prevents a transient I/O failure from invalidating the cache or overwriting a good stored fingerprint
        if (this.Status == FingerprintStatus.CouldNotDetermine)
        {
            return new RunStatus
            {
                Classification = RunClassification.Indeterminate,
                FilesAdded = 0,
                FilesRemoved = 0
            };
        }

        if (storedFingerprint == null || string.IsNullOrEmpty(storedFingerprint.Hash))
        {
            // No stored fingerprint means this is a cold run
            return new RunStatus
            {
                Classification = RunClassification.Cold,
                FilesAdded = 0,
                FilesRemoved = 0
            };
        }

        if (this.Hash == storedFingerprint.Hash)
        {
            // Hashes match means warm run
            return new RunStatus
            {
                Classification = RunClassification.Warm,
                FilesAdded = 0,
                FilesRemoved = 0
            };
        }

        // Hashes differ means changed run
        // Compute added/removed counts from the difference
        var countDifference = this.FileCount - storedFingerprint.FileCount;
        var filesAdded = countDifference > 0 ? countDifference : 0;
        var filesRemoved = countDifference < 0 ? -countDifference : 0;

        return new RunStatus
        {
            Classification = RunClassification.Changed,
            FilesAdded = filesAdded,
            FilesRemoved = filesRemoved,
            FileCountDifference = countDifference
        };
    }

    /// <summary>
    /// Serializes the fingerprint to JSON and writes it to the specified path atomically.
    /// Does not persist fingerprints with Status=CouldNotDetermine (I/O failures).
    /// </summary>
    public void SaveToFile(string filePath)
    {
        Guard.ThrowIfNullOrEmpty(filePath);

        // Never persist a fingerprint that could not be determined
        // A transient I/O failure must not overwrite a good stored fingerprint
        if (this.Status == FingerprintStatus.CouldNotDetermine)
            return;

        var json = JsonConvert.SerializeObject(this, Formatting.Indented);
        var tempPath = filePath + ".tmp";
        var dir = Path.GetDirectoryName(filePath);

        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch
            {
                // If directory creation fails, just try to write anyway
            }
        }

        try
        {
            // Write to temp file
            File.WriteAllText(tempPath, json);

            // Atomically replace the target
            if (File.Exists(filePath))
                File.Delete(filePath);
            File.Move(tempPath, filePath);
        }
        catch
        {
            // Clean up temp file if it exists
            if (File.Exists(tempPath))
            {
                try { File.Delete(tempPath); } catch { }
            }
            // Do not throw — fingerprint write failure should not prevent loading
        }
    }

    /// <summary>
    /// Loads a fingerprint from JSON file, or returns null if the file does not exist or cannot be parsed.
    /// </summary>
    public static InstallFingerprint? LoadFromFile(string filePath)
    {
        Guard.ThrowIfNullOrEmpty(filePath);

        if (!File.Exists(filePath))
            return null;

        try
        {
            var json = File.ReadAllText(filePath);
            return JsonConvert.DeserializeObject<InstallFingerprint>(json);
        }
        catch
        {
            // If parsing fails, treat as no stored fingerprint
            return null;
        }
    }

    /// <summary>
    /// Metadata for a single file: relative path, size, and modification time.
    /// </summary>
    private class FileMetadata
    {
        public string RelativePath { get; set; } = string.Empty;
        public long Size { get; set; }
        public DateTime ModificationTimeUtc { get; set; }
    }
}

/// <summary>
/// Classification of a run based on fingerprint comparison.
/// </summary>
public enum RunClassification
{
    /// <summary>
    /// No stored fingerprint exists; this is the first run or cache has been cleared.
    /// </summary>
    Cold,

    /// <summary>
    /// Stored fingerprint matches current; install has not changed.
    /// </summary>
    Warm,

    /// <summary>
    /// Stored fingerprint differs; install has been modified (files added, removed, or changed).
    /// </summary>
    Changed,

    /// <summary>
    /// Fingerprint could not be determined (I/O or enumeration error).
    /// The cache is not invalidated and the stored fingerprint is not overwritten.
    /// Callers should proceed without making claims about the cache.
    /// </summary>
    Indeterminate
}

/// <summary>
/// Result of comparing a current fingerprint against a stored one.
/// </summary>
public class RunStatus
{
    /// <summary>
    /// How the run is classified.
    /// </summary>
    public RunClassification Classification { get; set; }

    /// <summary>
    /// For the Changed classification: number of files added. Zero for Cold, Warm, and Indeterminate.
    /// NOTE: FilesAdded and FilesRemoved are derived from the file count difference alone, since the
    /// fingerprint persists only a hash and file count, not the full file list. Therefore, when files
    /// are simultaneously added and removed with a net count of zero (a file swap), both FilesAdded
    /// and FilesRemoved are 0. The swap is only detectable as "changed" via hash difference. Player-facing
    /// messages must not assume that FilesAdded/FilesRemoved of 0 means no files changed; use Classification
    /// to distinguish this case.
    /// </summary>
    public int FilesAdded { get; set; }

    /// <summary>
    /// For the Changed classification: number of files removed. Zero for Cold, Warm, and Indeterminate.
    /// NOTE: FilesAdded and FilesRemoved are derived from the file count difference alone, since the
    /// fingerprint persists only a hash and file count, not the full file list. Therefore, when files
    /// are simultaneously added and removed with a net count of zero (a file swap), both FilesAdded
    /// and FilesRemoved are 0. The swap is only detectable as "changed" via hash difference. Player-facing
    /// messages must not assume that FilesAdded/FilesRemoved of 0 means no files changed; use Classification
    /// to distinguish this case.
    /// </summary>
    public int FilesRemoved { get; set; }

    /// <summary>
    /// For the Changed classification: the net difference in file count (FilesAdded - FilesRemoved).
    /// Positive means more files added than removed, negative means more removed than added.
    /// Zero means files were swapped (added and removed in equal numbers).
    /// Zero for Cold and Warm. Zero for Indeterminate.
    /// </summary>
    public int FileCountDifference { get; set; }
}
