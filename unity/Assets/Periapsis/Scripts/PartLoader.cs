using UnityEngine;
using System.Collections.Generic;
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
            var partConfig = FindPartConfig(partName, gameDataPath);
            if (partConfig == null)
            {
                Debug.LogWarning($"[Periapsis] Part config not found: {partName}");
                return null;
            }

            // Extract model path from config
            var modelPath = ExtractModelPath(partConfig, partName, gameDataPath);
            if (modelPath == null || !System.IO.File.Exists(modelPath))
            {
                Debug.LogWarning($"[Periapsis] Model file not found for part: {partName}, path: {modelPath ?? "(null)"}");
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
        /// </summary>
        private static ConfigFile FindPartConfig(string partName, string gameDataPath)
        {
            if (!System.IO.Directory.Exists(gameDataPath))
                return null;

            foreach (var cfgPath in System.IO.Directory.EnumerateFiles(gameDataPath, "*.cfg", System.IO.SearchOption.AllDirectories))
            {
                try
                {
                    var result = ConfigParser.ParseFile(cfgPath);
                    if (!result.Success || result.File == null)
                        continue;

                    var catalogue = PartCatalogue.FromConfigFile(result.File);
                    if (catalogue.TryGet(partName, out var def))
                        return result.File;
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
        /// can be nested inside other nodes), then reads its "model" key.
        /// Converts to absolute path with .mu extension.
        /// </summary>
        private static string ExtractModelPath(ConfigFile configFile, string partName, string gameDataPath)
        {
            var partNode = FindPartNode(configFile.Nodes, partName);
            if (partNode == null)
            {
                Debug.LogWarning($"[Periapsis] PART node not found for '{partName}' (searched recursively)");
                return null;
            }

            // Get model key
            var modelVals = partNode.GetValues("model");
            if (modelVals.Count == 0)
            {
                Debug.LogWarning($"[Periapsis] PART '{partName}' has no 'model' key");
                return null;
            }

            var modelRef = modelVals[0]; // e.g., "Squad/Parts/Utility/probe-stack-point/model"
            if (string.IsNullOrEmpty(modelRef))
                return null;

            // Convert to absolute path
            var relativePath = modelRef.Replace('/', System.IO.Path.DirectorySeparatorChar);
            var fullPath = System.IO.Path.Combine(gameDataPath, relativePath + ".mu");
            return fullPath;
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
