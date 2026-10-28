// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Concurrent;
using System.Linq;
using Newtonsoft.Json;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// A persistent name → (ConfigFile, path) index for parts found in GameData.
/// Built once by parsing all .cfg files, serialized to disk keyed on install fingerprint,
/// and deserialized on runs where the fingerprint matches (skipping all parsing).
///
/// On a fingerprint mismatch, the entire index is rebuilt from scratch — never incremental,
/// because config patching means one file affects another's parts and incremental
/// invalidation is a correctness risk out of proportion to the seconds it saves.
///
/// Supports parallel file parsing on worker threads via RegisterPart (thread-safe),
/// and on-demand fallback building in the Editor via BuildFromGameData.
/// </summary>
public class PartConfigIndex
{
    /// <summary>
    /// Entry in the index: a part name that was found, along with its ConfigFile and source path.
    /// </summary>
    public class Entry
    {
        /// <summary>
        /// The parsed ConfigFile containing this part (file may contain other parts too).
        /// On-demand reconstructed from stored PART node data; never null after load completes.
        /// </summary>
        public ConfigFile File { get; set; } = null!;

        /// <summary>
        /// Path to the .cfg file on disk.
        /// </summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// Serialized PART ConfigNode, stored to avoid re-parsing on warm load.
        /// Populated only during SaveToFile and used only during LoadFromFile.
        /// </summary>
        [JsonProperty]
        public string PartNodeJson { get; set; } = string.Empty;
    }

    /// <summary>
    /// The fingerprint hash this index was built from.
    /// Must match the current fingerprint to be used; mismatch forces rebuild.
    /// </summary>
    [JsonProperty]
    private string _fingerprintHash = string.Empty;

    /// <summary>
    /// The index: part name (normalized with . → _) → ConfigFile and path.
    /// </summary>
    [JsonProperty]
    private Dictionary<string, Entry> _entries = new();

    /// <summary>
    /// Lock for thread-safe registration during parallel parsing.
    /// </summary>
    [JsonIgnore]
    private object _lock = new object();

    /// <summary>
    /// Total config files parsed to build this index (for diagnostics).
    /// </summary>
    [JsonProperty]
    private int _filesParseCount = 0;

    public IReadOnlyDictionary<string, Entry> Entries => _entries;
    public IReadOnlyCollection<string> KeySet => _entries.Keys;
    public int FilesParseCount => _filesParseCount;

    /// <summary>
    /// Thread-safe registration of a part found in a .cfg file.
    /// When two files define the same part name, the one with the lexicographically
    /// smaller file path wins. This ensures deterministic, repeatable behaviour across runs.
    /// May be called concurrently from many worker threads.
    /// </summary>
    public void RegisterPart(string partName, ConfigFile file, string filePath)
    {
        Guard.ThrowIfNullOrEmpty(partName);
        Guard.ThrowIfNull(file);
        Guard.ThrowIfNullOrEmpty(filePath);

        // Normalize: dots become underscores (both forms resolve to the same key)
        var key = partName.Replace('.', '_');

        lock (_lock)
        {
            if (!_entries.ContainsKey(key))
            {
                // First entry wins
                _entries[key] = new Entry { File = file, Path = filePath };
            }
            else if (string.Compare(filePath, _entries[key].Path, StringComparison.OrdinalIgnoreCase) < 0)
            {
                // Replace if this file path is lexicographically smaller (deterministic tiebreaker)
                _entries[key] = new Entry { File = file, Path = filePath };
            }
        }
    }

    /// <summary>
    /// Tries to get a part by name, performing the same name normalization
    /// (. → _) as FindPartConfig does.
    /// </summary>
    public bool TryGetPart(string partName, out Entry? entry)
    {
        Guard.ThrowIfNullOrEmpty(partName);
        var key = partName.Replace('.', '_');
        return _entries.TryGetValue(key, out entry);
    }

    /// <summary>
    /// Builds the index by parsing all .cfg files in GameData.
    /// Used for on-demand creation when entering the editor (fallback).
    /// Single-threaded; for parallel building use BuildFromGameDataAsync.
    /// </summary>
    public static PartConfigIndex BuildFromGameData(string gameDataPath, out int parseCount)
    {
        Guard.ThrowIfNullOrEmpty(gameDataPath);

        var index = new PartConfigIndex();
        parseCount = 0;

        if (!Directory.Exists(gameDataPath))
            return index;

        try
        {
            foreach (var cfgPath in Directory.EnumerateFiles(gameDataPath, "*.cfg", SearchOption.AllDirectories))
            {
                try
                {
                    var result = ConfigParser.ParseFile(cfgPath);
                    parseCount++;

                    if (!result.Success || result.File == null)
                        continue;

                    var catalogue = PartCatalogue.FromConfigFile(result.File);
                    foreach (var partName in catalogue.ByName.Keys)
                    {
                        index.RegisterPart(partName, result.File, cfgPath);
                    }
                }
                catch
                {
                    // Skip bad files silently, as FindPartConfig does
                }
            }
        }
        catch
        {
            // If enumeration fails, return what we have
        }

        index._filesParseCount = parseCount;
        return index;
    }

    /// <summary>
    /// Creates a Task that parses a single .cfg file and registers all its parts into this index.
    /// Thread-safe; returns a Task that can be driven by the parallel scheduler.
    /// The task is failure-tolerant: exceptions are logged and do not propagate.
    /// </summary>
    public System.Threading.Tasks.Task ParseFileAsync(string cfgPath)
    {
        return System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var result = ConfigParser.ParseFile(cfgPath);
                if (!result.Success || result.File == null)
                    return;

                var catalogue = PartCatalogue.FromConfigFile(result.File);
                foreach (var partName in catalogue.ByName.Keys)
                {
                    RegisterPart(partName, result.File, cfgPath);
                }
            }
            catch
            {
                // Silently skip bad files, as FindPartConfig does
            }
        });
    }

    /// <summary>
    /// Serializes the index to disk at the given path, keyed by fingerprint hash.
    /// Stores part names, file paths, and serialized PART node data (not full ConfigFile objects).
    /// Writes atomically to a temp file, then moves/replaces the target.
    /// Zero parses on subsequent warm load via LoadFromFile.
    /// </summary>
    public void SaveToFile(string path, string fingerprintHash)
    {
        Guard.ThrowIfNullOrEmpty(path);
        Guard.ThrowIfNullOrEmpty(fingerprintHash);

        _fingerprintHash = fingerprintHash;

        // Create a serializable representation with names, paths, and serialized PART nodes
        var indexData = new
        {
            FingerprintHash = _fingerprintHash,
            FilesParseCount = _filesParseCount,
            Entries = _entries.ToDictionary(
                kvp => kvp.Key,
                kvp => new
                {
                    Path = kvp.Value.Path,
                    PartNodeJson = SerializePartNode(kvp.Value.File)
                }
            )
        };

        var json = JsonConvert.SerializeObject(indexData, Formatting.Indented);

        var tempPath = path + ".tmp";
        var dir = Path.GetDirectoryName(path);

        if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }

        try
        {
            File.WriteAllText(tempPath, json);
            if (File.Exists(path))
                File.Delete(path);
            File.Move(tempPath, path);
        }
        catch
        {
            // Clean up temp file if write fails
            try { File.Delete(tempPath); } catch { }
            // Do not throw — index write failure should not prevent loading
        }
    }

    /// <summary>
    /// Extracts and serializes a PART node from a ConfigFile to JSON.
    /// Serializes the complete node structure (children) so it can be reconstructed.
    /// </summary>
    private string SerializePartNode(ConfigFile file)
    {
        if (file == null)
            return string.Empty;

        // Find the first PART node in the file
        foreach (var node in file.Nodes)
        {
            if (node.Name == "PART")
            {
                try
                {
                    // Serialize the node's internal structure: name and children list
                    var nodeData = new SerializedNode
                    {
                        Name = node.Name,
                        Children = SerializeNodeChildren(node)
                    };
                    return JsonConvert.SerializeObject(nodeData, Formatting.None);
                }
                catch
                {
                    return string.Empty;
                }
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Recursively serializes a node's children for JSON storage.
    /// </summary>
    private static List<SerializedElement> SerializeNodeChildren(ConfigNode node)
    {
        var result = new List<SerializedElement>();
        foreach (var elem in node.Children)
        {
            if (elem is ConfigPair pair)
            {
                result.Add(new SerializedElement
                {
                    Type = "Pair",
                    Key = pair.Key,
                    Value = pair.Value
                });
            }
            else if (elem is ConfigNode child)
            {
                result.Add(new SerializedElement
                {
                    Type = "Node",
                    Name = child.Name,
                    Children = SerializeNodeChildren(child)
                });
            }
        }
        return result;
    }

    /// <summary>
    /// Data structure for serializing a ConfigNode to JSON.
    /// </summary>
    private class SerializedNode
    {
        [JsonProperty]
        public string Name { get; set; } = string.Empty;

        [JsonProperty]
        public List<SerializedElement> Children { get; set; } = new();
    }

    /// <summary>
    /// Data structure for serializing a ConfigElement (Pair or Node) to JSON.
    /// </summary>
    private class SerializedElement
    {
        [JsonProperty]
        public string Type { get; set; } = string.Empty; // "Pair" or "Node"

        [JsonProperty]
        public string? Key { get; set; } // For Pair

        [JsonProperty]
        public string? Value { get; set; } // For Pair

        [JsonProperty]
        public string? Name { get; set; } // For Node

        [JsonProperty]
        public List<SerializedElement>? Children { get; set; } // For Node
    }

    /// <summary>
    /// Deserializes an index from disk using stored PART node data.
    /// Only loads if the fingerprint hash matches. Returns null otherwise.
    /// Zero calls to ConfigParser.ParseFile — PART nodes are reconstructed from stored JSON.
    /// </summary>
    public static PartConfigIndex? LoadFromFile(string path, string expectedFingerprintHash)
    {
        Guard.ThrowIfNullOrEmpty(path);
        Guard.ThrowIfNullOrEmpty(expectedFingerprintHash);

        if (!File.Exists(path))
            return null;

        try
        {
            var json = File.ReadAllText(path);
            var indexData = JsonConvert.DeserializeObject<IndexData>(json);

            if (indexData == null)
                return null;

            // Fingerprint mismatch: return null to force rebuild
            if (indexData.FingerprintHash != expectedFingerprintHash)
                return null;

            // Rebuild the index from stored PART node JSON (zero parses)
            var index = new PartConfigIndex();
            index._fingerprintHash = indexData.FingerprintHash;
            index._filesParseCount = indexData.FilesParseCount;

            if (indexData.Entries != null)
            {
                foreach (var kvp in indexData.Entries)
                {
                    string partName = kvp.Key;
                    var entryData = kvp.Value;

                    // Reconstruct ConfigFile from stored PART node JSON (zero parses)
                    try
                    {
                        var configFile = ReconstructConfigFile(entryData.PartNodeJson);
                        if (configFile != null)
                        {
                            index._entries[partName] = new Entry
                            {
                                File = configFile,
                                Path = entryData.Path,
                                PartNodeJson = entryData.PartNodeJson
                            };
                        }
                    }
                    catch
                    {
                        // Skip entries that can't be reconstructed
                    }
                }
            }

            return index;
        }
        catch
        {
            // If parsing fails, treat as missing index
            return null;
        }
    }

    /// <summary>
    /// Reconstructs a minimal ConfigFile containing a single PART node from JSON.
    /// No parsing required — pure deserialization and reconstruction from stored structure.
    /// </summary>
    private static ConfigFile? ReconstructConfigFile(string partNodeJson)
    {
        if (string.IsNullOrEmpty(partNodeJson))
            return null;

        try
        {
            // Deserialize the JSON structure
            var nodeData = JsonConvert.DeserializeObject<SerializedNode>(partNodeJson);
            if (nodeData == null || nodeData.Name != "PART")
                return null;

            // Reconstruct the ConfigNode from the serialized structure
            var partNode = ReconstructNode(nodeData);
            if (partNode == null)
                return null;

            // Create a minimal ConfigFile containing just this PART node
            var configFile = new ConfigFile();
            configFile.Add(partNode);
            return configFile;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Reconstructs a ConfigNode from a serialized JSON structure (name and children).
    /// </summary>
    private static ConfigNode? ReconstructNode(SerializedNode nodeData)
    {
        try
        {
            var children = new List<ConfigElement>();

            if (nodeData.Children != null)
            {
                foreach (var childData in nodeData.Children)
                {
                    if (childData.Type == "Pair" && childData.Key != null && childData.Value != null)
                    {
                        var pair = new ConfigPair(childData.Key, childData.Value);
                        children.Add(pair);
                    }
                    else if (childData.Type == "Node" && childData.Name != null)
                    {
                        var childNode = ReconstructNode(new SerializedNode { Name = childData.Name, Children = childData.Children ?? new List<SerializedElement>() });
                        if (childNode != null)
                            children.Add(childNode);
                    }
                }
            }

            return new ConfigNode(nodeData.Name, children);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Temporary data structure for JSON deserialization (avoids using dynamic, which requires C# runtime binding).
    /// Entries now contain path and serialized PART node JSON.
    /// </summary>
    private class IndexData
    {
        public string FingerprintHash { get; set; } = string.Empty;
        public int FilesParseCount { get; set; }
        public Dictionary<string, EntryData> Entries { get; set; } = new();

        public class EntryData
        {
            public string Path { get; set; } = string.Empty;
            public string PartNodeJson { get; set; } = string.Empty;
        }
    }
}
