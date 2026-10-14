// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Periapsis.Data.Model;
using Periapsis.Data.Cache;
using Periapsis.UnityIntegration.Cache;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Process-lifetime holder for the navball mesh/textures, loaded from the player's own
    /// install (`GameData/Squad/Props/NavBall/`, docs/plans/023a §"Load in the loading scene,
    /// cache like a part"). Not a MonoBehaviour, not a scene object — the same static-holder
    /// shape as <see cref="BodyTextureLoader"/> so it survives the LoadingScene → WorldScene
    /// transition.
    ///
    /// This is a PROP, not a PART: it is not in the part catalogue, so it is loaded directly
    /// with <see cref="MuMeshExtractor"/> / <see cref="MeshConverter"/> rather than
    /// <see cref="PartLoader.LoadPart"/>.
    ///
    /// <see cref="EnsureLoaded"/> is the single entry point and is idempotent: it is safe to
    /// call from `LoadingSceneManager` (front-load) and again from `Navball` on first use
    /// (Editor play of WorldScene, which skips LoadingScene) — the second call is a holder hit
    /// or a derived-cache hit, never a re-parse of the `.mu` file.
    /// </summary>
    public static class NavballAssets
    {
        /// <summary>Name of the ball object inside the prop's model.mu (docs/plans/023a §Block 6).</summary>
        private const string BallObjectName = "NavSphere";

        /// <summary>
        /// Prop directories to try, in order. `Props/NavBall/` is the primary location; the two
        /// IVA fallbacks exist in every normal install.
        /// </summary>
        private static readonly string[] CandidateDirs =
        {
            "Squad/Props/NavBall",
            "Squad/Props/IVANavBall",
            "Squad/Props/IVANavBallNoBase",
        };

        private static readonly string[] GaugeFileNames = { "GaugeGee.dds", "GaugeThrottle.dds" };

        private static bool _attempted;
        private static bool _warnedMissing;

        /// <summary>True once a ball mesh has been resolved (from cache, holder, or fresh parse).</summary>
        public static bool IsLoaded { get; private set; }

        /// <summary>The navball mesh (the `NavSphere` object's own geometry, or the whole model
        /// as a fallback if that object could not be found).</summary>
        public static Mesh BallMesh { get; private set; }

        /// <summary>Texture-table index → resolved Texture2D for the ball's own materials
        /// (`model000`–`model003`), via the existing texture pipeline.</summary>
        public static IReadOnlyDictionary<int, Texture2D> BallTextures { get; private set; }

        /// <summary>
        /// Unity materials built from the model's own material table via
        /// <see cref="MaterialBuilder.BuildMaterials"/> — the same path <c>PartLoader</c> uses.
        /// <para>
        /// The first version of this holder exposed only <see cref="BallTextures"/> and left the
        /// renderer to guess an index, which produced an untextured (silver) ball: the model states
        /// which texture each material uses through <c>MaterialData.MainTexIndex</c>, and
        /// <see cref="MaterialBuilder"/> already honours that (and falls back to the first available
        /// texture when the index is null). Guessing bypassed all of it.
        /// </para>
        /// </summary>
        public static Material[] BallMaterials { get; private set; }

        /// <summary>
        /// Material-table index used by the <c>NavSphere</c> submeshes, read from
        /// <c>MeshData.MaterialIndices</c> at load time, or 0 when the model does not say.
        /// <para>
        /// In practice this model does not say: every mesh in it reports no material indices, and
        /// every material is the <b>old .mu material format</b> — identified by shader <i>index</i>
        /// (2 and 12 here) with an empty shader name and no named texture properties at all. So
        /// <c>MaterialData.MainTexIndex</c>, which looks for a property literally named
        /// <c>_MainTex</c>, is null for all of them, and nothing in the model states which texture
        /// the ball uses. <see cref="BallAlbedoTextureIndex"/> is how that gap is closed.
        /// </para>
        /// </summary>
        public static int BallMaterialIndex { get; private set; }

        /// <summary>
        /// Texture-table index of the ball's colour map, chosen by <b>aspect ratio</b>: a sphere
        /// albedo unwrapped equirectangularly spans 360° of longitude against 180° of latitude, so it
        /// is the 2:1 texture. -1 when no 2:1 texture was found.
        /// <para>
        /// This is a derivation, not a guess, and it is needed because the model carries no
        /// material→texture binding (see <see cref="BallMaterialIndex"/>). Relying on
        /// <see cref="MaterialBuilder"/>'s "no MainTexIndex, use the first available texture"
        /// fallback bound <c>model000</c> — a 256x256 housing map averaging a dark green — to the
        /// ball, which is what an untextured-looking navball actually was. Measured on the reference
        /// install: <c>model000/001/003</c> are 256x256, <c>model002</c> is 512x256.
        /// </para>
        /// <para>
        /// Deriving it per-install rather than hardcoding 2 means a differently-packed install still
        /// resolves correctly, and a wrong answer degrades to a visibly wrong map rather than a crash.
        /// </para>
        /// </summary>
        public static int BallAlbedoTextureIndex { get; private set; } = -1;

        /// <summary>Optional gee-force gauge map. Block 7 decides whether/how to display it.</summary>
        public static Texture2D GaugeGee { get; private set; }

        /// <summary>Optional throttle gauge map. Block 7 decides whether/how to display it.</summary>
        public static Texture2D GaugeThrottle { get; private set; }

        /// <summary>
        /// Load the navball assets if they are not already loaded. Safe to call repeatedly and
        /// from either the loading scene or a first-use path in the world scene — exactly one of
        /// those calls does the actual work.
        /// </summary>
        /// <param name="installRoot">Reference install root (contains `GameData/`).</param>
        public static void EnsureLoaded(string installRoot)
        {
            if (IsLoaded || _attempted)
                return;
            _attempted = true;

            if (string.IsNullOrEmpty(installRoot))
            {
                WarnMissingOnce("(no install root configured)");
                return;
            }

            var gameDataDir = Path.Combine(installRoot, "GameData");
            string modelDir = null;
            foreach (var candidate in CandidateDirs)
            {
                var dir = Path.Combine(gameDataDir, candidate.Replace('/', Path.DirectorySeparatorChar));
                if (Directory.Exists(dir) && File.Exists(Path.Combine(dir, "model.mu")))
                {
                    modelDir = dir;
                    break;
                }
            }

            if (modelDir == null)
            {
                WarnMissingOnce(string.Join(", ", CandidateDirs));
                return;
            }

            var modelPath = Path.Combine(modelDir, "model.mu");
            var cacheManager = ContentRootService.Instance != null ? ContentRootService.Instance.CacheManager : null;

            Mesh mesh = null;
            ModelExtract model = null;
            var cacheHit = false;

            if (cacheManager != null && cacheManager.IsMeshCached(modelPath, out var cachePath))
            {
                mesh = MeshCache.LoadMesh(cachePath);
                if (mesh != null)
                {
                    cacheHit = true;
                    Debug.Log($"[Periapsis] Navball mesh cache hit: {modelPath}");
                }
            }

            if (!cacheHit || mesh == null)
            {
                try
                {
                    model = MuMeshExtractor.ExtractFile(modelPath);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Periapsis] Failed to parse navball model {modelPath}: {ex.Message}");
                    return;
                }

                mesh = ExtractNavSphereMesh(model);
                if (mesh == null)
                {
                    Debug.LogWarning(
                        $"[Periapsis] Navball object '{BallObjectName}' not found in {modelPath}; " +
                        "falling back to the whole model mesh.");
                    mesh = MeshConverter.ConvertToUnityMesh(model);
                }

                if (mesh == null)
                {
                    Debug.LogWarning($"[Periapsis] Navball mesh conversion failed for {modelPath}.");
                    return;
                }

                if (cacheManager != null)
                {
                    var newCachePath = cacheManager.GetMeshCachePath(cacheManager.GenerateCacheKey(modelPath));
                    if (MeshCache.SaveMesh(newCachePath, mesh))
                    {
                        cacheManager.RegisterMesh(modelPath, newCachePath);
                        Debug.Log($"[Periapsis] Navball mesh cached: {modelPath}");
                    }
                }
            }

            // Texture resolution needs the ModelExtract's texture table, which a mesh-cache hit
            // does not provide. Parse metadata only (cheap relative to the mesh conversion we
            // just skipped) — mirrors PartLoader's cache-hit path.
            if (model == null)
            {
                try
                {
                    model = MuMeshExtractor.ExtractFile(modelPath);
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning($"[Periapsis] Failed to load navball model metadata: {ex.Message}");
                }
            }

            BallMesh = mesh;
            if (model != null)
            {
                var textures = TextureLoader.LoadTextures(model, modelDir, cacheManager);
                BallTextures = textures;

                // Reuse the shared material builder rather than hand-rolling a Standard material:
                // it resolves MainTexIndex per material and logs what it bound, which is also the
                // diagnostic trail when a ball comes out untextured.
                BallMaterials = MaterialBuilder.BuildMaterials(model, textures, useOriginalShaders: false); // plan 216: the ball stays deliberately unlit
                BallMaterialIndex = FindBallMaterialIndex(model);
                BallAlbedoTextureIndex = FindEquirectangularTextureIndex(textures);
                Debug.Log($"[Periapsis] Navball: {textures.Count} texture(s), " +
                          $"{(BallMaterials != null ? BallMaterials.Length : 0)} material(s), " +
                          $"ball material index {BallMaterialIndex}, " +
                          $"albedo texture index {BallAlbedoTextureIndex} (2:1 aspect).");
            }

            GaugeGee = TryLoadOptionalTexture(Path.Combine(modelDir, GaugeFileNames[0]));
            GaugeThrottle = TryLoadOptionalTexture(Path.Combine(modelDir, GaugeFileNames[1]));

            IsLoaded = BallMesh != null;
        }

        /// <summary>Reset the holder (e.g. install path changed). Mirrors <see cref="BodyTextureLoader.Reset"/>.</summary>
        public static void Reset()
        {
            if (BallMesh != null)
                Object.Destroy(BallMesh);
            BallMesh = null;
            BallTextures = null;
            BallMaterials = null;
            BallMaterialIndex = 0;
            BallAlbedoTextureIndex = -1;
            GaugeGee = null;
            GaugeThrottle = null;
            IsLoaded = false;
            _attempted = false;
            _warnedMissing = false;
        }

        /// <summary>
        /// Find the `NavSphere` object node in the hierarchy and build a Unity mesh from its
        /// own meshes plus any descendants' meshes, using the same submesh-combining approach
        /// as `PartLoader.ConvertMeshDataListToUnityMesh` / `BuildMeshHierarchy`. Returns null
        /// if the object is not found or has no geometry, so the caller can fall back to the
        /// whole model.
        /// </summary>
        private static Mesh ExtractNavSphereMesh(ModelExtract model)
        {
            if (model?.RootObject == null)
                return null;

            var node = FindNode(model.RootObject, BallObjectName);
            if (node == null)
                return null;

            var meshes = new List<MeshData>();
            CollectMeshes(node, meshes);
            if (meshes.Count == 0)
                return null;

            return BuildMeshFromMeshData(meshes, BallObjectName);
        }

        /// <summary>
        /// The texture whose width is twice its height — the equirectangular sphere map. Returns the
        /// lowest matching index, or -1 when none matches. See <see cref="BallAlbedoTextureIndex"/>
        /// for why this is derived rather than read from the model.
        /// </summary>
        private static int FindEquirectangularTextureIndex(Dictionary<int, Texture2D> textures)
        {
            if (textures == null || textures.Count == 0)
                return -1;

            var best = -1;
            foreach (var kv in textures)
            {
                var t = kv.Value;
                if (t == null || t.height <= 0)
                    continue;
                if (t.width != t.height * 2)
                    continue;
                if (best < 0 || kv.Key < best)
                    best = kv.Key;
            }
            return best;
        }

        /// <summary>
        /// Material-table index the <c>NavSphere</c> geometry uses, taken from the first submesh that
        /// declares one. Returns 0 when the model carries no material indices, which is the same
        /// assumption the renderer would have made anyway — but now it is a documented fallback
        /// rather than a guess.
        /// </summary>
        private static int FindBallMaterialIndex(ModelExtract model)
        {
            if (model == null || model.RootObject == null)
                return 0;

            var node = FindNode(model.RootObject, BallObjectName);
            if (node == null)
                return 0;

            var meshes = new List<MeshData>();
            CollectMeshes(node, meshes);
            for (var i = 0; i < meshes.Count; i++)
            {
                var indices = meshes[i].MaterialIndices;
                if (indices != null && indices.Length > 0 && indices[0] >= 0)
                    return indices[0];
            }
            return 0;
        }

        private static ObjectNode FindNode(ObjectNode node, string name)
        {
            if (node == null)
                return null;
            if (string.Equals(node.Name, name, System.StringComparison.Ordinal))
                return node;

            foreach (var child in node.Children)
            {
                var found = FindNode(child, name);
                if (found != null)
                    return found;
            }
            return null;
        }

        private static void CollectMeshes(ObjectNode node, List<MeshData> into)
        {
            if (node.Meshes.Count > 0)
                into.AddRange(node.Meshes);
            foreach (var child in node.Children)
                CollectMeshes(child, into);
        }

        /// <summary>
        /// Combine a list of MeshData objects into a single Unity Mesh with multiple submeshes.
        /// Same shape as `PartLoader.ConvertMeshDataListToUnityMesh` (private there), duplicated
        /// here rather than exposed across files since this block owns only two files.
        /// </summary>
        private static Mesh BuildMeshFromMeshData(List<MeshData> meshes, string meshName)
        {
            if (meshes == null || meshes.Count == 0)
                return null;

            var unityMesh = new Mesh();
            unityMesh.name = meshName ?? "NavSphere";

            var allPositions = new List<Vector3>();
            var allNormals = new List<Vector3>();
            var allUvs = new List<Vector2>();
            var allSubmeshes = new List<int[]>();

            var vertexOffset = 0;

            foreach (var meshData in meshes)
            {
                var count = meshData.Positions.Length / 3;
                for (var i = 0; i < count; i++)
                {
                    allPositions.Add(new Vector3(
                        meshData.Positions[i * 3],
                        meshData.Positions[i * 3 + 1],
                        meshData.Positions[i * 3 + 2]));
                }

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

            unityMesh.subMeshCount = allSubmeshes.Count;
            for (var i = 0; i < allSubmeshes.Count; i++)
                unityMesh.SetTriangles(allSubmeshes[i], i);

            unityMesh.RecalculateBounds();
            return unityMesh;
        }

        /// <summary>
        /// Load one of the two gauge maps directly (not through the model's texture table —
        /// they are not referenced by any material). Missing files are silent; these are
        /// explicitly optional per the task.
        /// </summary>
        private static Texture2D TryLoadOptionalTexture(string path)
        {
            if (!File.Exists(path))
                return null;

            try
            {
                return TextureLoader.LoadTexture(path);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Failed to load optional navball texture {path}: {ex.Message}");
                return null;
            }
        }

        private static void WarnMissingOnce(string searched)
        {
            if (_warnedMissing)
                return;
            _warnedMissing = true;
            Debug.LogWarning($"[Periapsis] Navball assets not found (looked for: {searched}); using untextured fallback.");
        }
    }
}
