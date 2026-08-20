using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Config;
using Periapsis.Data.Cache;
using Periapsis.UnityIntegration.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads parts from a reference install's GameData folder.
    /// Reads part configs (.cfg) and model files (.mu), creates Unity GameObjects.
    /// Supports mesh caching for faster subsequent loads.
    /// </summary>
    public static class PartLoader
    {
        /// <summary>
        /// Optional cache manager for mesh caching. Set by PartRegistry or host.
        /// </summary>
        public static CacheManager CacheManager { get; set; }

        /// <summary>
        /// Load a part by name from the GameData folder.
        /// </summary>
        /// <param name="partName">Part type name (e.g., "probe-stack-point")</param>
        /// <param name="gameDataPath">Absolute path to GameData folder</param>
        /// <returns>PartInstance with loaded mesh, or null if not found</returns>
        public static PartInstance LoadPart(string partName, string gameDataPath)
        {
            if (string.IsNullOrEmpty(partName) || string.IsNullOrEmpty(gameDataPath))
                return null;

            // Find the part config file
            var partConfigResult = FindPartConfig(partName, gameDataPath);
            if (partConfigResult == null)
            {
                Debug.LogWarning($"[Periapsis] Part config not found: {partName}");
                return null;
            }

            var partConfig = partConfigResult.Value.File;
            var configPath = partConfigResult.Value.Path;
            var matchedName = partConfigResult.Value.MatchedName;

            // Extract model path from config
            var modelPath = ExtractModelPath(partConfig, matchedName, gameDataPath, configPath);
            if (modelPath == null || !System.IO.File.Exists(modelPath))
            {
                Debug.LogWarning($"[Periapsis] Model file not found for part: {partName}, path: {modelPath ?? "(null)"}");
                
                // Diagnostic: list .mu files in the expected directory
                if (modelPath != null)
                {
                    var dir = System.IO.Path.GetDirectoryName(modelPath);
                    if (System.IO.Directory.Exists(dir))
                    {
                        var muFiles = System.IO.Directory.GetFiles(dir, "*.mu");
                        Debug.Log($"[Periapsis] Directory '{dir}' contains {muFiles.Length} .mu file(s): {string.Join(", ", muFiles.Select(f => System.IO.Path.GetFileName(f)))}");
                    }
                    else
                    {
                        Debug.LogWarning($"[Periapsis] Directory does not exist: {dir}");
                    }
                }
                
                return null;
            }

            // Try to load from cache first
            Mesh mesh = null;
            ModelExtract model = null;
            bool cacheHit = false;

            if (CacheManager != null && CacheManager.IsMeshCached(modelPath, out var cachePath))
            {
                mesh = MeshCache.LoadMesh(cachePath);
                if (mesh != null)
                {
                    cacheHit = true;
                    Debug.Log($"[Periapsis] Mesh cache hit: {partName}");
                    // Still need to load ModelExtract for PartInstance metadata
                    try
                    {
                        model = MuMeshExtractor.ExtractFile(modelPath);
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning($"[Periapsis] Failed to load model metadata: {ex.Message}");
                        // Create minimal ModelExtract for PartInstance
                        model = new ModelExtract(partName, 0, new System.Collections.Generic.List<MeshData>(), 
                            new System.Collections.Generic.List<MaterialData>(), new System.Collections.Generic.List<string>());
                    }
                }
            }

            // If cache miss or load failed, parse and convert
            if (!cacheHit || mesh == null)
            {
                try
                {
                    model = MuMeshExtractor.ExtractFile(modelPath);
                }
                catch (System.Exception ex)
                {
                    Debug.LogError($"[Periapsis] Failed to load model {modelPath}: {ex.Message}");
                    return null;
                }

                mesh = MeshConverter.ConvertToUnityMesh(model);
                if (mesh == null)
                {
                    Debug.LogWarning($"[Periapsis] Mesh conversion failed for: {partName}");
                    return null;
                }

                // Save to cache if CacheManager is available
                if (CacheManager != null)
                {
                    var newCachePath = CacheManager.GetMeshCachePath(CacheManager.GenerateCacheKey(modelPath));
                    if (MeshCache.SaveMesh(newCachePath, mesh))
                    {
                        CacheManager.RegisterMesh(modelPath, newCachePath);
                        Debug.Log($"[Periapsis] Mesh cached: {partName}");
                    }
                }
            }

            // Create GameObject
            var go = new GameObject(partName);
            var meshFilter = go.AddComponent<MeshFilter>();
            meshFilter.mesh = mesh;

            var meshRenderer = go.AddComponent<MeshRenderer>();

            // Load textures and build materials
            var modelDirectory = System.IO.Path.GetDirectoryName(modelPath);
            var textures = TextureLoader.LoadTextures(model, modelDirectory, CacheManager);
            Debug.Log($"[Periapsis] Loaded {textures.Count} textures for {partName}");

            var materials = MaterialBuilder.BuildMaterials(model, textures);
            if (materials != null && materials.Length > 0)
            {
                meshRenderer.materials = materials;
            }
            else
            {
                // Fallback: magenta material when no textures/materials available
                meshRenderer.material = new Material(Shader.Find("Standard")) { color = Color.magenta };
            }

            return new PartInstance(partConfig, model, go);
        }

        /// <summary>
        /// Find a part config file by name in GameData.
        /// Searches recursively for *.cfg files containing a PART node with matching name.
        /// Returns both the parsed ConfigFile and the path to the config file.
        /// </summary>
        private static (ConfigFile File, string Path, string MatchedName)? FindPartConfig(string partName, string gameDataPath)
        {
            if (!System.IO.Directory.Exists(gameDataPath))
                return null;

            // Try the name as-is first, then with '.' → '_' substitution
            // (craft files use '.' in the name token where the actual part uses '_')
            var altName = partName.Replace('.', '_');

            foreach (var cfgPath in System.IO.Directory.EnumerateFiles(gameDataPath, "*.cfg", System.IO.SearchOption.AllDirectories))
            {
                try
                {
                    var result = ConfigParser.ParseFile(cfgPath);
                    if (!result.Success || result.File == null)
                        continue;

                    var catalogue = PartCatalogue.FromConfigFile(result.File);
                    if (catalogue.TryGet(partName, out var def))
                        return (result.File, cfgPath, partName);
                    // Try alternate form
                    if (altName != partName && catalogue.TryGet(altName, out def))
                        return (result.File, cfgPath, altName);
                }
                catch
                {
                    // Skip bad files
                }
            }

            return null;
        }

        /// <summary>
        /// Extract the model path from a PART config node.
        /// Recursively searches for the PART node with matching name (PART nodes
        /// can be nested inside other nodes), then reads its "model" or "mesh" key.
        /// 
        /// Model resolution rules (from docs/03-texture-pipeline.md):
        /// - "model" key: GameData-rooted, forward slashes, no extension → append .mu
        /// - "mesh" key: filename relative to config file directory, already has extension
        /// </summary>
        private static string ExtractModelPath(ConfigFile configFile, string partName, string gameDataPath, string configPath)
        {
            var partNode = FindPartNode(configFile.Nodes, partName);
            if (partNode == null)
            {
                Debug.LogWarning($"[Periapsis] PART node not found for '{partName}' (searched recursively)");
                return null;
            }

            string modelRef = null;
            bool isMeshKey = false;

            // 1. Direct "model" key on PART node (GameData-rooted, no extension)
            var directModel = partNode.GetValues("model");
            if (directModel.Count > 0 && !string.IsNullOrEmpty(directModel[0]))
                modelRef = directModel[0];

            // 2. "model" key inside MODEL child node(s) (GameData-rooted, no extension)
            if (modelRef == null)
            {
                foreach (var child in partNode.Nodes)
                {
                    if (child.Name != "MODEL")
                        continue;
                    var innerModel = child.GetValues("model");
                    if (innerModel.Count > 0 && !string.IsNullOrEmpty(innerModel[0]))
                    {
                        modelRef = innerModel[0];
                        break;
                    }
                }
            }

            // 3. Legacy "mesh" key (relative to config directory, has extension)
            if (modelRef == null)
            {
                var meshVals = partNode.GetValues("mesh");
                if (meshVals.Count > 0 && !string.IsNullOrEmpty(meshVals[0]))
                {
                    modelRef = meshVals[0];
                    isMeshKey = true;
                }
            }

            if (string.IsNullOrEmpty(modelRef))
            {
                Debug.LogWarning($"[Periapsis] PART '{partName}' has no model/mesh reference");
                return null;
            }

            Debug.Log($"[Periapsis] Part '{partName}' model reference: '{modelRef}'");

            // Convert to absolute path
            var relativePath = modelRef.Replace('/', System.IO.Path.DirectorySeparatorChar);
            
            if (isMeshKey)
            {
                // mesh key: relative to config file directory
                var configDir = System.IO.Path.GetDirectoryName(configPath);
                var fullPath = System.IO.Path.Combine(configDir, relativePath);
                // If no extension, append .mu
                if (string.IsNullOrEmpty(System.IO.Path.GetExtension(relativePath)))
                    fullPath += ".mu";
                
                // If file doesn't exist, try appending _v2 to both folder and filename
                if (!System.IO.File.Exists(fullPath))
                {
                    var dir = System.IO.Path.GetDirectoryName(fullPath);
                    var parentDir = System.IO.Path.GetDirectoryName(dir);
                    var folderName = System.IO.Path.GetFileName(dir);
                    var fileNameWithoutExt = System.IO.Path.GetFileNameWithoutExtension(fullPath);
                    var ext = System.IO.Path.GetExtension(fullPath);
                    var v2Path = System.IO.Path.Combine(parentDir, folderName + "_v2", fileNameWithoutExt + "_v2" + ext);
                    if (System.IO.File.Exists(v2Path))
                    {
                        Debug.Log($"[Periapsis] Part '{partName}' model not found, using _v2 folder+file: {v2Path}");
                        return v2Path;
                    }
                }

                return fullPath;
            }
            else
            {
                // model key: GameData-rooted, no extension → append .mu
                var fullPath = System.IO.Path.Combine(gameDataPath, relativePath + ".mu");

                // If file doesn't exist, try appending _v2 to both folder and filename
                if (!System.IO.File.Exists(fullPath))
                {
                    var dir = System.IO.Path.GetDirectoryName(fullPath);
                    var parentDir = System.IO.Path.GetDirectoryName(dir);
                    var folderName = System.IO.Path.GetFileName(dir);
                    var fileNameWithoutExt = System.IO.Path.GetFileNameWithoutExtension(fullPath);
                    var v2Path = System.IO.Path.Combine(parentDir, folderName + "_v2", fileNameWithoutExt + "_v2.mu");
                    if (System.IO.File.Exists(v2Path))
                    {
                        Debug.Log($"[Periapsis] Part '{partName}' model not found, using _v2 folder+file: {v2Path}");
                        return v2Path;
                    }
                }
                
                return fullPath;
            }
        }

        /// <summary>
        /// Recursively search for a PART node with the given name.
        /// PART nodes can be nested inside other nodes in KSP config files.
        /// </summary>
        private static ConfigNode FindPartNode(IEnumerable<ConfigNode> nodes, string partName)
        {
            foreach (var node in nodes)
            {
                if (node.Name == "PART")
                {
                    var nameVals = node.GetValues("name");
                    if (nameVals.Count > 0 && nameVals[0] == partName)
                        return node;
                }
                // Recurse into child nodes
                var found = FindPartNode(node.Nodes, partName);
                if (found != null)
                    return found;
            }
            return null;
        }
    }
}
