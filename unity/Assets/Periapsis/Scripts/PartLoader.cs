// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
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
        /// Part-specific rotation overrides (euler angles in degrees).
        /// Used when the .mu file's authored rotation is incorrect for a specific part.
        /// Key: part name, Value: target euler rotation (x, y, z) in degrees.
        /// </summary>
        private static readonly Dictionary<string, Vector3> RotationOverrides = new Dictionary<string, Vector3>
        {
            // Size3AdvancedEngine has incorrect authored rotation in .mu file
            { "Size3AdvancedEngine", new Vector3(90f, 0f, 0f) },
            // LaunchEscapeSystem needs rotation correction
            { "LaunchEscapeSystem", new Vector3(270f, 0f, 0f) },
            // Size3EngineCluster needs rotation correction
            { "Size3EngineCluster", new Vector3(90f, 0f, 0f) }
        };

        /// <summary>
        /// Optional cache manager for mesh caching. Set by PartRegistry or host.
        /// </summary>
        public static CacheManager CacheManager { get; set; }

        /// <summary>
        /// On-demand-built part config index, cached for the lifetime of the app.
        /// Used when entering the Editor without going through the loading scene.
        /// Built once and reused.
        /// </summary>
        private static PartConfigIndex _cachedIndex = null;

        /// <summary>
        /// Total config files parsed, for diagnostics.
        /// Updated whenever the index is built or used from cache.
        /// </summary>
        private static int _totalParseCount = 0;

        /// <summary>
        /// Thread-safe map of pre-parsed models from the warming phase.
        /// Key: part name (normalized); Value: parsed ModelExtract.
        /// The construction phase can retrieve and use these to skip re-parsing.
        /// Cleared after construction is complete.
        /// </summary>
        private static System.Collections.Concurrent.ConcurrentDictionary<string, Periapsis.Data.Model.ModelExtract> _prewarmedModels =
            new System.Collections.Concurrent.ConcurrentDictionary<string, Periapsis.Data.Model.ModelExtract>();

        /// <summary>
        /// How many times the COL/collider name-match fallback fired across all parts loaded
        /// in this session (plan 042 Block 1). A non-zero number means some parts have collision
        /// geometry the name heuristic caught but the tag-25 flag did not — evidence bearing on
        /// 02 §8.7's [P] reading. Reported via <see cref="NameMatchFallbackCount"/>.
        /// </summary>
        private static int _nameMatchFallbackCount;

        /// <summary>
        /// Number of times the collider name-match fallback fired since the loader started.
        /// Resets on domain reload. Use for diagnostics after a full part catalogue load.
        /// </summary>
        public static int NameMatchFallbackCount => _nameMatchFallbackCount;

        /// <summary>
        /// Load a part by name from the GameData folder.
        /// Optionally accepts a pre-parsed model (from warming phase) to skip re-parsing.
        /// </summary>
        /// <param name="partName">Part type name (e.g., "probe-stack-point")</param>
        /// <param name="gameDataPath">Absolute path to GameData folder</param>
        /// <param name="prewarmedModel">Optional pre-parsed ModelExtract to skip parsing</param>
        /// <returns>PartInstance with loaded mesh, or null if not found</returns>
        public static PartInstance LoadPart(string partName, string gameDataPath, Periapsis.Data.Model.ModelExtract prewarmedModel = null)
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

            // Try to use prewarmed model first (from warming phase)
            Mesh mesh = null;
            ModelExtract model = prewarmedModel;
            bool cacheHit = false;

            if (CacheManager != null && CacheManager.IsMeshCached(modelPath, out var cachePath))
            {
                mesh = MeshCache.LoadMesh(cachePath);
                if (mesh != null)
                {
                    cacheHit = true;
                    Debug.Log($"[Periapsis] Mesh cache hit: {partName}");
                    // If no prewarmed model, still need to load ModelExtract for PartInstance metadata
                    if (model == null)
                    {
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
            }

            // If cache miss or load failed, parse and convert
            if (!cacheHit || mesh == null)
            {
                // Use prewarmed model if available; otherwise parse
                if (model == null)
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

            // Load textures and build materials
            var modelDirectory = System.IO.Path.GetDirectoryName(modelPath);
            var textures = TextureLoader.LoadTextures(model, modelDirectory, CacheManager);
            Debug.Log($"[Periapsis] Loaded {textures.Count} textures for {partName}");

            var materials = MaterialBuilder.BuildMaterials(model, textures);

            // Resolve the exact part definition name so we can look up attachment nodes.
            // FindPartConfig already did this; use its matched name if available, else fall back.
            var configCatalogue = PartCatalogue.FromConfigFile(partConfig);
            string lookupName = matchedName ?? partName;
            var partDef = configCatalogue.TryGet(lookupName, out var def) ? def :
                          configCatalogue.TryGet(partName, out def) ? def :
                          configCatalogue.Parts.Count > 0 ? configCatalogue.Parts[0] : null;

            if (partDef != null)
            {
                var nodes = partDef.GetAttachmentNodes();
                if (nodes.Count > 0)
                {
                    var names = string.Join(", ", nodes.Select(n => n.Key));
                    Debug.Log($"[Periapsis] Part '{partName}' has {nodes.Count} attachment node(s): {names}");
                    foreach (var nd in nodes)
                    {
                        Debug.Log(
                            $"[Periapsis]   {nd.Key}: pos=({nd.Position.X:F4}, {nd.Position.Y:F4}, {nd.Position.Z:F4}) " +
                            $"dir=({nd.Direction.X:F4}, {nd.Direction.Y:F4}, {nd.Direction.Z:F4})" +
                            $"{(nd.SizeClass.HasValue ? $" size={nd.SizeClass.Value}" : "")}");
                    }
                }
                else
                {
                    Debug.LogWarning($"[Periapsis] Part '{partName}' has zero attachment nodes.");
                }
            }
            else
            {
                Debug.LogWarning($"[Periapsis] Could not resolve PartDefinition for '{partName}' to get attachment nodes.");
            }

            // Build hierarchy from ObjectNode tree (docs/18 §10.6: apply per-object transforms)
            var go = new GameObject(partName);

            if (model.RootObject != null)
            {
                BuildObjectHierarchy(go, model.RootObject, materials, true, model,
                    partDef != null ? ModuleLightSpec.TryRead(partDef) : null);
                NeutraliseWheelColliderPose(go, partDef);
            }
            else
            {
                // Fallback: no hierarchy available, use combined mesh (legacy behavior)
                Debug.Log($"[Periapsis] No RootObject for '{partName}', using fallback mesh");
                var meshFilter = go.AddComponent<MeshFilter>();
                meshFilter.mesh = mesh;

                var meshRenderer = go.AddComponent<MeshRenderer>();
                if (materials != null && materials.Length > 0)
                {
                    meshRenderer.materials = materials;
                }
                else
                {
                    meshRenderer.material = new Material(Shader.Find("Standard")) { color = Color.magenta };
                }
            }

            // Apply root scale from .mu transform (most parts have 1,1,1)
            if (model.RootScale != null && model.RootScale.Length >= 3)
            {
                var scale = new Vector3(
                    model.RootScale[0],
                    model.RootScale[1],
                    model.RootScale[2]);
                go.transform.localScale = scale;
                Debug.Log($"[Periapsis] Part '{partName}' root scale: {scale}");
            }

            // Plan 093: the drawn model is scaled by the part's rescaleFactor (absent -> 1.25), not by its
            // scale key (docs/01 §7.1 "Units of a node position", model rule [P]). Applied to this one root, so
            // every child of the model (thrust transforms, gimbal pivots, colliders, deploy and FX anchors)
            // scales with it, and flight and editor clones both come from here. A part with no resolvable
            // definition is left at 1.
            if (partDef != null && System.Math.Abs(partDef.ModelScale - 1.0) > 1e-9)
            {
                go.transform.localScale = go.transform.localScale * (float)partDef.ModelScale;
                Debug.Log($"[Periapsis] Part '{partName}' model scale x{partDef.ModelScale:F3}");
            }

            // Apply root rotation from .mu transform (aligns mesh with part coordinate system)
            // Check for part-specific rotation override first
            if (RotationOverrides.TryGetValue(partName, out var overrideRotation))
            {
                go.transform.localRotation = Quaternion.Euler(overrideRotation);
                Debug.Log($"[Periapsis] Part '{partName}' using rotation override: {overrideRotation}");
            }
            else if (model.RootRotation != null && model.RootRotation.Length >= 4)
            {
                var rotation = new Quaternion(
                    model.RootRotation[0],
                    model.RootRotation[1],
                    model.RootRotation[2],
                    model.RootRotation[3]);
                go.transform.localRotation = rotation;
                Debug.Log($"[Periapsis] Part '{partName}' root rotation: {rotation}");
            }

            // NOTE: Orientation correction removed. According to docs/18-engine-part-data.md §10.5,
            // the part-local frame is fixed (+Y up, -Y down/nozzle), but we cannot determine which
            // direction the nozzle points in the mesh from attach nodes (always -Y) or mesh bounds
            // (introduces error). The thrust transform's composed rotation doesn't have a consistent
            // corpus-wide rule (§10.6). Engines will be in their raw mesh orientation.

            // Attach node visualizer so nodes appear on every loaded clone.
            if (partDef != null && go != null)
            {
                // Check if visualizer already exists to avoid duplicates on reload
                var vis = go.GetComponent<AttachNodeVisualizer>();
                if (vis == null)
                {
                    vis = go.AddComponent<AttachNodeVisualizer>();
                    vis.Populate(partConfig);
                    Debug.Log($"[Periapsis] AttachNodeVisualizer created for '{go.name}' ({vis.GetComponentsInChildren<Transform>().Length - 1} indicator(s)).");
                }
                else
                {
                    Debug.Log($"[Periapsis] AttachNodeVisualizer already exists for '{go.name}'");
                }
            }

            return new PartInstance(partConfig, model, go);
        }

        /// <summary>
        /// Build child GameObjects for each named mesh group.
        /// Meshes with null/empty names are attached to the root.
        /// Named meshes are grouped by name; each group becomes a child GameObject
        /// with its own MeshFilter + MeshRenderer (Block 6 hierarchy support).
        /// </summary>
        private static void BuildMeshHierarchy(GameObject root, ModelExtract model,
            Material[] materials)
        {
            // Group meshes by name
            var groups = new Dictionary<string, List<MeshData>>();
            var unnamedMeshes = new List<MeshData>();

            foreach (var md in model.Meshes)
            {
                if (string.IsNullOrEmpty(md.Name))
                {
                    unnamedMeshes.Add(md);
                }
                else
                {
                    if (!groups.TryGetValue(md.Name, out var list))
                    {
                        list = new List<MeshData>();
                        groups[md.Name] = list;
                    }
                    list.Add(md);
                }
            }

            // Attach unnamed meshes to root (same as before)
            if (unnamedMeshes.Count > 0)
            {
                var meshFilter = root.AddComponent<MeshFilter>();
                var rootMesh = ConvertMeshDataListToUnityMesh(unnamedMeshes, root.name);
                if (rootMesh != null)
                    meshFilter.mesh = rootMesh;

                var meshRenderer = root.AddComponent<MeshRenderer>();
                if (materials != null && materials.Length > 0)
                    meshRenderer.materials = materials;
                else
                    meshRenderer.material = new Material(Shader.Find("Standard")) { color = Color.magenta };
            }

            // Create a child GameObject for each named group
            foreach (var kvp in groups)
            {
                var childGo = new GameObject(kvp.Key);
                childGo.transform.SetParent(root.transform, false);

                var childMesh = ConvertMeshDataListToUnityMesh(kvp.Value, kvp.Key);
                if (childMesh != null)
                {
                    var mf = childGo.AddComponent<MeshFilter>();
                    mf.mesh = childMesh;
                }

                var mr = childGo.AddComponent<MeshRenderer>();
                if (materials != null && materials.Length > 0)
                    mr.materials = materials;
                else
                    mr.material = new Material(Shader.Find("Standard")) { color = Color.magenta };
            }
        }

        /// <summary>
        /// Plan 055: the object's own materials, from its renderer's material-table indices
        /// (docs/02 §8.8.1), one per submesh. Assigning the whole model array instead made every
        /// one-submesh renderer draw with material 0 (the chute canopies drew the casing).
        /// Falls back to the whole array only when the object has no renderer indices.
        /// </summary>
        private static Material[] SelectRendererMaterials(ObjectNode node, IReadOnlyList<MeshData> visualMeshes, Material[] materials)
        {
            IReadOnlyList<int> indices = node.MaterialIndices;
            if (indices == null || indices.Count == 0)
            {
                // Plan 102: a tag-9 skinned mesh carries its own material indices (docs/02 section 8.12).
                for (var mi = 0; mi < visualMeshes.Count; mi++)
                {
                    var own = visualMeshes[mi].MaterialIndices;
                    if (visualMeshes[mi].IsSkinned && own != null && own.Length > 0)
                    {
                        indices = own;
                        break;
                    }
                }
            }

            if (indices == null || indices.Count == 0)
            {
                if (_wholeArrayLogged.Add(node.Name))
                    Debug.Log($"[Periapsis] '{node.Name}' has no material indices (tag 8 or tag 9); using the whole material array");
                return materials;
            }

            var picked = new Material[indices.Count];
            for (var i = 0; i < indices.Count; i++)
            {
                var m = indices[i];
                picked[i] = m >= 0 && m < materials.Length
                    ? materials[m]
                    : new Material(Shader.Find("Standard")) { color = Color.magenta };
            }
            return picked;
        }

        /// <summary>Object names already logged for the whole-material-array fallback (plan 102).</summary>
        private static readonly HashSet<string> _wholeArrayLogged = new HashSet<string>();

        /// <summary>
        /// Plan 124: configure a disabled Unity Light from a tag-23 light. Spot (0) and Point (2) only; a directional
        /// light would light the whole scene and none exists in the install. Culling mask is everything, not the
        /// file's mask, whose layer numbers mean nothing here [H]. No shadows (cost) [H]. Range is the stored value
        /// unscaled [H]. Intensity is <see cref="ModelLights.LitIntensity"/>: the part's light-animation end value
        /// when it has one, else the stored field.
        /// </summary>
        private static void AddModelLight(GameObject nodeGo, ObjectNode node, ModelExtract model, ModuleLightSpec? lightSpec)
        {
            var data = node.Light;
            LightType type;
            if (data.Type == 0) type = LightType.Spot;
            else if (data.Type == 2) type = LightType.Point;
            else
            {
                Debug.LogWarning("[Periapsis] Light '" + node.Name + "' has unsupported type " + data.Type + "; not built.");
                return;
            }

            var intensity = data.Intensity;
            if (model != null && lightSpec.HasValue
                && string.Equals(lightSpec.Value.LightName, node.Name, System.StringComparison.Ordinal))
                intensity = ModelLights.LitIntensity(model, node.Name, lightSpec.Value.AnimationName, data.Intensity);

            var light = nodeGo.AddComponent<Light>();
            light.type = type;
            light.color = new Color(data.ColorR, data.ColorG, data.ColorB, 1f);
            light.intensity = intensity;
            light.range = Mathf.Max(0.01f, data.Range);
            if (type == LightType.Spot)
                light.spotAngle = Mathf.Clamp(data.SpotAngle > 0f ? data.SpotAngle : 30f, 1f, 179f);
            light.cullingMask = ~0;
            light.shadows = LightShadows.None;
            light.enabled = false;
        }

        /// <summary>
        /// Plan 236 [H]: in every stock gear model with a separate wheel collider (GearSmall, GearLarge, GearFree and one
        /// rover wheel) the whole visible model is a child of the object named by <c>wheelColliderTransformName</c>, and
        /// that object sits well off the part origin (GearSmall 0.93 m down, GearLarge 1.75 m). The reference draws the
        /// gear flush in its bay, so the collider transform is read as a physics anchor whose pose must not carry the
        /// model: it gets an identity local pose. Wheel physics does not use this transform.
        /// </summary>
        private static void NeutraliseWheelColliderPose(GameObject partRoot, PartDefinition partDef)
        {
            if (partRoot == null || partDef == null) return;
            foreach (var module in partDef.SourceNode.Nodes)
            {
                if (!string.Equals(module.Name, "MODULE", System.StringComparison.Ordinal)) continue;
                var values = module.GetValues("wheelColliderTransformName");
                if (values.Count == 0 || string.IsNullOrWhiteSpace(values[0])) continue;
                var t = FindDeep(partRoot.transform, values[0].Trim());
                if (t == null) continue;
                t.localPosition = Vector3.zero;
                t.localRotation = Quaternion.identity;
            }
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var hit = FindDeep(c, name);
                if (hit != null) return hit;
            }
            return null;
        }

        /// <summary>
        /// Build Unity hierarchy from ObjectNode tree, applying per-object transforms.
        /// Each ObjectNode becomes a GameObject with its local position, rotation, and scale.
        /// Meshes belonging to each node are combined and attached to that node's GameObject.
        ///
        /// Note: The root object's position is scene-junk (docs/18 §10.9 point 2) and should
        /// be zero. Only rotation and scale are applied to the root.
        ///
        /// Special handling:
        /// - Collider objects: names starting with "COL" or containing "Collider" → MeshCollider
        /// - Fairing objects: names starting with "fairing"/"Shroud" or containing "fairing" → skipped
        /// </summary>
        private static void BuildObjectHierarchy(GameObject parent, ObjectNode node, Material[] materials, bool isRoot = true,
            ModelExtract model = null, ModuleLightSpec? lightSpec = null)
        {
            Debug.Log($"[Periapsis] BuildObjectHierarchy: processing node '{node.Name}' with {node.Meshes.Count} meshes, {node.Children.Count} children, isRoot={isRoot}");
            
            // Check if this is a collider object.
            // Primary: the provenance flag from the .mu format (tag 25 vs tag 7).
            // Fallback: name heuristic (COL*, *collider*) — logged so the rate is measurable.
            bool hasCollisionFlag = false;
            for (int mi = 0; mi < node.Meshes.Count; mi++)
            {
                if (node.Meshes[mi].IsCollision)
                {
                    hasCollisionFlag = true;
                    break;
                }
            }

            bool nameMatch = !isRoot && !string.IsNullOrEmpty(node.Name) &&
                             (node.Name.IndexOf("COL", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                              node.Name.IndexOf("collider", System.StringComparison.OrdinalIgnoreCase) >= 0);


            if (nameMatch && !hasCollisionFlag)
            {
                Debug.Log($"[Periapsis] Collider name-match fallback fired for '{node.Name}' " +
                          "(flag did not identify this as collision — 02 §8.7 [P] finding)");
                _nameMatchFallbackCount++;
            }

            // Create the GameObject for this node.
            // The root node's meshes attach directly to the root GameObject (go);
            // every non-root node gets its own fresh child GameObject so that each
            // node owns its own components. (Previously this reused the parent
            // GameObject whenever a node name happened to equal the parent's name,
            // which let two .mu nodes share one GameObject and caused
            // MissingComponentException / NRE when adding MeshFilter/MeshRenderer.)
            GameObject nodeGo;
            if (isRoot)
            {
                nodeGo = parent;
            }
            else
            {
                nodeGo = new GameObject(string.IsNullOrEmpty(node.Name) ? "object" : node.Name);
                nodeGo.transform.SetParent(parent.transform, false);
            }

            // Apply local transform from ObjectNode
            // Root object's position is scene-junk (docs/18 §10.9 point 2) — use zero
            if (!isRoot && node.Position.Length >= 3)
            {
                nodeGo.transform.localPosition = new Vector3(
                    node.Position[0],
                    node.Position[1],
                    node.Position[2]);
            }
            else if (isRoot)
            {
                nodeGo.transform.localPosition = Vector3.zero;
            }

            if (node.Rotation.Length >= 4)
            {
                nodeGo.transform.localRotation = new Quaternion(
                    node.Rotation[0],
                    node.Rotation[1],
                    node.Rotation[2],
                    node.Rotation[3]);
            }

            if (node.Scale.Length >= 3)
            {
                nodeGo.transform.localScale = new Vector3(
                    node.Scale[0],
                    node.Scale[1],
                    node.Scale[2]);
            }

            // Plan 124 (docs/02 §8.8.3): a node with a light chunk gets a Unity Light, built disabled. Only a
            // ModuleLight part's presenter ever enables it (PartLightPresenter); other model lights stay off [H].
            if (node.Light != null)
                AddModelLight(nodeGo, node, model, lightSpec);

            // Handle meshes: colliders get MeshCollider, visual objects get MeshFilter/MeshRenderer
            // Plan 055: an object can hold a visual mesh AND a collision mesh (radiator panels:
            // 185 renderers corpus-wide). Treating the whole object as a collider when any mesh
            // was flagged dropped the visual mesh, so those panels drew nothing. Split by flag;
            // the name-match fallback (no flag at all) still makes every mesh a collider.
            var nameOnly = nameMatch && !hasCollisionFlag;
            var colliderMeshes = new List<MeshData>();
            var visualMeshes = new List<MeshData>();
            foreach (var md in node.Meshes)
            {
                if (nameOnly || md.IsCollision) colliderMeshes.Add(md);
                else visualMeshes.Add(md);
            }

            // Plan 101: an object's renderer is its tag-8 chunk (docs/02 §8.8.2). A tag-7 mesh on an object
            // with no tag 8 is geometry the model does not render (alternate flag meshes, unrendered hulls),
            // so it gets neither MeshRenderer nor MeshFilter (nothing looks such a mesh up). A tag-9 skinned
            // mesh is its own renderer and is kept.
            if (node.MaterialIndices == null)
            {
                visualMeshes.RemoveAll(m => !m.IsSkinned);
            }

            if (node.Meshes.Count > 0)
            {
                if (colliderMeshes.Count > 0)
                {
                    // Create collider mesh and add MeshCollider
                    var colliderMesh = ConvertMeshDataListToUnityMesh(colliderMeshes, node.Name + "_Collider");
                    if (colliderMesh != null)
                    {
                        // Get-or-add with an EXPLICIT null check. The null-coalescing
                        // operator (??) performs a reference null test, which does NOT
                        // detect Unity's "fake-null" objects, so we must use == null
                        // (which uses Unity's overloaded equality operator) instead.
                        MeshCollider meshCollider = nodeGo.GetComponent<MeshCollider>();
                        if (meshCollider == null)
                            meshCollider = nodeGo.AddComponent<MeshCollider>();
                        if (meshCollider != null)
                        {
                            meshCollider.sharedMesh = colliderMesh;
                            meshCollider.convex = false; // Concave colliders for complex shapes
                        }
                    }
                }
                if (visualMeshes.Count > 0)
                {
                    // Visual mesh
                    var mesh = ConvertMeshDataListToUnityMesh(visualMeshes, node.Name);
                    if (mesh != null)
                    {
                        // Get-or-add with an EXPLICIT == null check. The ?? operator
                        // does a reference null test and cannot detect Unity's
                        // "fake-null" objects, so use Unity's overloaded equality.
                        MeshFilter meshFilter = nodeGo.GetComponent<MeshFilter>();
                        if (meshFilter == null)
                            meshFilter = nodeGo.AddComponent<MeshFilter>();
                        if (meshFilter != null)
                            meshFilter.mesh = mesh;

                        MeshRenderer meshRenderer = nodeGo.GetComponent<MeshRenderer>();
                        if (meshRenderer == null)
                            meshRenderer = nodeGo.AddComponent<MeshRenderer>();
                        if (meshRenderer != null)
                        {
                            if (materials != null && materials.Length > 0)
                            {
                                meshRenderer.materials = SelectRendererMaterials(node, visualMeshes, materials);
                            }
                            else
                            {
                                meshRenderer.material = new Material(Shader.Find("Standard")) { color = Color.magenta };
                            }
                        }
                    }
                }
            }

            // Recursively build children
            foreach (var child in node.Children)
            {
                BuildObjectHierarchy(nodeGo, child, materials, isRoot: false, model: model, lightSpec: lightSpec);
            }
        }

        /// <summary>
        /// Convert a list of MeshData objects into a single Unity Mesh with multiple submeshes.
        /// Same logic as MeshConverter.ConvertToUnityMesh but operates on a subset of meshes.
        /// </summary>
        private static Mesh ConvertMeshDataListToUnityMesh(List<MeshData> meshes, string meshName)
        {
            if (meshes == null || meshes.Count == 0)
                return null;

            var unityMesh = new Mesh();
            unityMesh.name = meshName ?? "SubMesh";

            var allPositions = new List<Vector3>();
            var allNormals = new List<Vector3>();
            var allUvs = new List<Vector2>();
            var allColors = new List<Color>();
            var allSubmeshes = new List<int[]>();

            var vertexOffset = 0;

            foreach (var meshData in meshes)
            {
                // Positions
                var count = meshData.Positions.Length / 3;
                for (var i = 0; i < count; i++)
                {
                    allPositions.Add(new Vector3(
                        meshData.Positions[i * 3],
                        meshData.Positions[i * 3 + 1],
                        meshData.Positions[i * 3 + 2]));
                }

                // Normals
                if (meshData.Normals != null && meshData.Normals.Length > 0)
                {
                    for (var i = 0; i < count; i++)
                    {
                        allNormals.Add(new Vector3(
                            meshData.Normals[i * 3],
                            meshData.Normals[i * 3 + 1],
                            meshData.Normals[i * 3 + 2]).normalized);
                    }
                }

                // UVs
                if (meshData.Uv0 != null && meshData.Uv0.Length > 0)
                {
                    for (var i = 0; i < count; i++)
                    {
                        allUvs.Add(new Vector2(
                            meshData.Uv0[i * 2],
                            meshData.Uv0[i * 2 + 1]));
                    }
                }
                else
                {
                    for (var i = 0; i < count; i++)
                        allUvs.Add(Vector2.zero);
                }

                // Colors (optional, docs/20 §5 slot 3)
                if (meshData.Colors != null && meshData.Colors.Length > 0)
                {
                    for (var i = 0; i < count; i++)
                    {
                        allColors.Add(new Color(
                            meshData.Colors[i * 4],
                            meshData.Colors[i * 4 + 1],
                            meshData.Colors[i * 4 + 2],
                            meshData.Colors[i * 4 + 3]));
                    }
                }

                // Submeshes (offset indices)
                foreach (var submesh in meshData.Submeshes)
                {
                    var indices = new int[submesh.Indices.Length];
                    for (var i = 0; i < submesh.Indices.Length; i++)
                        indices[i] = submesh.Indices[i] + vertexOffset;
                    allSubmeshes.Add(indices);
                }

                vertexOffset += count;
            }

            unityMesh.SetVertices(allPositions);
            if (allNormals.Count > 0)
                unityMesh.SetNormals(allNormals);
            else
                unityMesh.RecalculateNormals();
            if (allUvs.Count > 0)
                unityMesh.SetUVs(0, allUvs);
            if (allColors.Count > 0)
                unityMesh.SetColors(allColors);

            unityMesh.subMeshCount = allSubmeshes.Count;
            for (var i = 0; i < allSubmeshes.Count; i++)
                unityMesh.SetTriangles(allSubmeshes[i], i);

            // Plan 055: Standard's normal-map path needs tangents; without them a bound _BumpMap
            // shades wrongly. Derived from normals + UV0 rather than taken from the file, whose
            // tangent handedness convention is not established.
            if (allUvs.Count > 0)
                unityMesh.RecalculateTangents();

            unityMesh.RecalculateBounds();
            return unityMesh;
        }

        /// <summary>
        /// Find a part config file by name in GameData.
        /// Uses a cached index if available; otherwise performs a full scan.
        /// Searches recursively for *.cfg files containing a PART node with matching name.
        /// Returns both the parsed ConfigFile and the path to the config file.
        /// </summary>
        private static (ConfigFile File, string Path, string MatchedName)? FindPartConfig(string partName, string gameDataPath)
        {
            if (!System.IO.Directory.Exists(gameDataPath))
                return null;

            // Ensure the index is built (on-demand fallback for Editor scenarios)
            EnsureIndexBuilt(gameDataPath);

            if (_cachedIndex != null && _cachedIndex.TryGetPart(partName, out var entry))
            {
                // Index has this part; determine the matched name form
                var normalizedName = partName.Replace('.', '_');
                var matchedName = entry.File != null ? partName : null;
                return (entry.File, entry.Path, matchedName ?? normalizedName);
            }

            // Fallback: full scan (should rarely happen if index was built)
            Debug.LogWarning($"[Periapsis] Part '{partName}' not found in index; falling back to full scan");
            return FindPartConfigFullScan(partName, gameDataPath);
        }

        /// <summary>
        /// Performs a full scan of GameData for a part config (fallback when index is unavailable).
        /// </summary>
        private static (ConfigFile File, string Path, string MatchedName)? FindPartConfigFullScan(string partName, string gameDataPath)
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
        /// Ensures the part config index is built and cached.
        /// On-demand building for Editor scenarios (no loading scene).
        /// Called automatically by FindPartConfig if the index is null.
        /// </summary>
        private static void EnsureIndexBuilt(string gameDataPath)
        {
            if (_cachedIndex != null)
                return;

            _cachedIndex = PartConfigIndex.BuildFromGameData(gameDataPath, out int parseCount);
            _totalParseCount += parseCount;
            Debug.Log($"[Periapsis] Built part index on-demand: {parseCount} files parsed, {_cachedIndex.KeySet.Count} parts found");
        }

        /// <summary>
        /// Gets the total number of config files parsed to build the current index.
        /// For diagnostics: on a warm run this should be 0 (loaded from disk),
        /// on a cold run it should be 753.
        /// </summary>
        public static int GetTotalParseCount()
        {
            return _totalParseCount;
        }

        /// <summary>
        /// Resets the cached index. Called when the install path changes.
        /// </summary>
        public static void ResetCachedIndex()
        {
            _cachedIndex = null;
            _totalParseCount = 0;
        }

        /// <summary>
        /// Sets the index directly (used by the loading scene).
        /// </summary>
        public static void SetCachedIndex(PartConfigIndex index)
        {
            _cachedIndex = index;
        }

        /// <summary>
        /// Gets the cached index (used by PartRegistry and other consumers).
        /// </summary>
        public static PartConfigIndex GetCachedIndex()
        {
            return _cachedIndex;
        }

        /// <summary>
        /// Retrieves a prewarmed model for a part, removing it from the map.
        /// Returns null if not found. For consumption by the construction phase.
        /// </summary>
        public static Periapsis.Data.Model.ModelExtract TakePrewarmedModel(string partName)
        {
            var key = partName.Replace('.', '_');
            _prewarmedModels.TryRemove(key, out var model);
            return model;
        }

        /// <summary>
        /// Clears all prewarmed models. Called after construction phase completes
        /// to free memory.
        /// </summary>
        public static void ClearPrewarmedModels()
        {
            _prewarmedModels.Clear();
        }

        /// <summary>
        /// Worker-thread entry point for pre-warming mesh caches.
        /// Parses the .mu file and stores the result in the prewarm dictionary.
        /// The actual mesh blob write happens on the main thread during LoadPart.
        /// This is pure data work with no UnityEngine calls — safe for worker threads.
        /// Failures are logged to System.Diagnostics.Debug, not UnityEngine.Debug.
        /// </summary>
        public static void WarmPartCaches(string partName, string gameDataPath, CacheManager cacheManager)
        {
            if (cacheManager == null)
                return;

            // Get the part config from the index
            var index = GetCachedIndex();
            if (index == null || !index.Entries.TryGetValue(partName.Replace('.', '_'), out var entry))
                return;

            var configFile = entry.File;
            if (configFile == null)
                return;

            // Extract model path
            var modelPath = ExtractModelPath(configFile, partName, gameDataPath, entry.Path);
            if (string.IsNullOrEmpty(modelPath) || !System.IO.File.Exists(modelPath))
                return;

            // Check if mesh is already cached — if so, nothing to warm (already have a blob on disk)
            if (cacheManager.IsMeshCached(modelPath, out var _))
                return;

            // Parse the .mu file (worker-thread safe, pure data work).
            // Store the parsed model in the prewarm dictionary so the construction phase
            // can use it without re-parsing. Never write to disk here — that happens on main thread.
            try
            {
                var model = Periapsis.Data.Model.MuMeshExtractor.ExtractFile(modelPath);
                if (model != null)
                {
                    // Store for construction phase; normalize key to match part name form
                    var key = partName.Replace('.', '_');
                    _prewarmedModels.TryAdd(key, model);
                }
            }
            catch (System.Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Loading] Failed to parse model {modelPath}: {ex.Message}");
            }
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

                    // docs/21 §2.3: when mesh= does not resolve and the part's directory holds
                    // exactly one .mu, load that (14 of 14 stock parts).
                    var configDir2 = System.IO.Path.GetDirectoryName(configPath);
                    var mus = System.IO.Directory.GetFiles(configDir2, "*.mu");
                    if (mus.Length == 1)
                    {
                        Debug.Log($"[Periapsis] Part '{partName}' mesh '{modelRef}' not found, using single .mu in directory: {mus[0]}");
                        return mus[0];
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
