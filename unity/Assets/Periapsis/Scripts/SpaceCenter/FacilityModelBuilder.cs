// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Builds a GameObject hierarchy from an ObjectNode tree (facility model).
    /// Mirrors PartLoader.BuildObjectHierarchy but without collider-name routing
    /// and with support for the IsActive flag.
    /// </summary>
    public static class FacilityModelBuilder
    {
        /// <summary>
        /// Build a GameObject hierarchy from an ObjectNode tree.
        /// The root node's transform comes from the caller; children are created fresh.
        /// Each node's meshes are merged and attached — using real materials when available
        /// (plan 036e), or a neutral tint as fallback.
        /// </summary>
        /// <param name="parent">The parent Transform to attach the hierarchy under</param>
        /// <param name="node">The root ObjectNode to build</param>
        /// <param name="facilityTint">Color to tint all materials (fallback when no scene materials)</param>
        /// <param name="materialsByGoName">Optional material map from FacilityModelResult.MaterialsByGoName.</param>
        public static void BuildHierarchy(Transform parent, ObjectNode node, Color facilityTint,
            IReadOnlyDictionary<string, SceneMaterialEntry[]>? materialsByGoName = null)
        {
            if (parent == null)
                throw new System.ArgumentNullException(nameof(parent));
            if (node == null)
                throw new System.ArgumentNullException(nameof(node));

            // Root node: use the parent directly
            BuildNode(parent.gameObject, node, facilityTint, materialsByGoName, isRoot: true);
        }

        private static void BuildNode(GameObject parent, ObjectNode node, Color facilityTint,
            IReadOnlyDictionary<string, SceneMaterialEntry[]>? materialsByGoName, bool isRoot = false)
        {
            GameObject nodeGo;

            if (isRoot)
            {
                // Root reuses the parent GameObject
                nodeGo = parent;
            }
            else
            {
                // Non-root: create a fresh child
                nodeGo = new GameObject(string.IsNullOrEmpty(node.Name) ? "object" : node.Name);
                nodeGo.transform.SetParent(parent.transform, false);
            }

            // Apply local transform. The root's own position/rotation/scale is NOT applied here —
            // it is the tier prefab's own standalone-scene-root transform, which docs/17 §5.1
            // establishes is identity/scene-junk (the facility's real placement is the roster's own
            // Transform, already set on `parent` by the caller before this method runs; docs/17 §5.1:
            // "every Facility child is at the origin with identity rotation, so the frame composes
            // trivially"). Overwriting it here would clobber the caller's placement. Every non-root
            // node's transform is real authored data and is applied in full.
            if (!isRoot)
            {
                if (node.Position.Length >= 3)
                {
                    nodeGo.transform.localPosition = new Vector3(
                        node.Position[0],
                        node.Position[1],
                        node.Position[2]);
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
            }

            // Build meshes (no collider routing — this milestone builds visual meshes only)
            // Skip nodes that only have collision meshes (IsCollision = true) — these are
            // collision-only geometry from the base game and should not be rendered visually.
            bool hasVisualMesh = false;
            for (int i = 0; i < node.Meshes.Count; i++)
            {
                if (!node.Meshes[i].IsCollision)
                {
                    hasVisualMesh = true;
                    break;
                }
            }

            if (node.Meshes.Count > 0 && hasVisualMesh)
            {
                // Only include visual meshes (not collision-only meshes)
                var visualMeshes = new List<MeshData>();
                for (int i = 0; i < node.Meshes.Count; i++)
                {
                    if (!node.Meshes[i].IsCollision)
                        visualMeshes.Add(node.Meshes[i]);
                }

                var mesh = ConvertMeshDataListToUnityMesh(visualMeshes, node.Name);
                if (mesh != null)
                {
var meshFilter = nodeGo.GetComponent<MeshFilter>();
                if (meshFilter == null)
                    meshFilter = nodeGo.AddComponent<MeshFilter>();
                if (meshFilter != null)
                    meshFilter.mesh = mesh;

                // Plan 037 (driving groundwork): one static non-convex MeshCollider per visual
                // mesh. Buildings are static scene objects (no Rigidbody), which is the required
                // and conventional setup for non-convex mesh colliders — the future rover's
                // dynamic Rigidbody collides against these. A real collider hierarchy tracks the
                // geometry tightly (unlike a single root AABB box), so it doubles as the honest
                // physics surface for driving, not just a clickable stand-in. The progressive
                // build coroutine in SpaceCenterController already spreads the cook cost across
                // frames alongside mesh creation.
                var meshCollider = nodeGo.GetComponent<MeshCollider>();
                if (meshCollider == null)
                    meshCollider = nodeGo.AddComponent<MeshCollider>();
                if (meshCollider != null)
                    meshCollider.sharedMesh = mesh;

                    var meshRenderer = nodeGo.GetComponent<MeshRenderer>();
                    if (meshRenderer == null)
                        meshRenderer = nodeGo.AddComponent<MeshRenderer>();
                    if (meshRenderer != null)
                    {
                        // Plan 036e: use real scene materials when available, fall back to
                        // the neutral per-facility tint otherwise.
                        Material[] assignedMaterials;

                        if (materialsByGoName != null
                            && materialsByGoName.TryGetValue(node.Name, out var rawMaterials)
                            && rawMaterials.Length > 0)
                        {
                            // Textures are preheated (worker threads) and applied (main thread) by
                            // FacilityTextureLoader before this runs; binding here is keyed via
                            // TextureRefKey so the decoder and the binder can never disagree.
                            assignedMaterials = FacilityMaterialBuilder.BuildMaterials(rawMaterials, facilityTint);
                        }
                        else
                        {
                            // Fallback: neutral tint (same as pre-036d).
                            assignedMaterials = new[] { new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse")) };
                            assignedMaterials[0].color = facilityTint;
                        }

                        meshRenderer.sharedMaterials = assignedMaterials;
                        ApplyShadowCasting(nodeGo, meshRenderer, meshFilter.sharedMesh, assignedMaterials);
                    }
                }
            }

            // Recursively build children
            foreach (var child in node.Children)
            {
                BuildNode(nodeGo, child, facilityTint, materialsByGoName, isRoot: false);
            }

            // Set active state last so children inherit if needed. NOT applied to the root: the
            // tier prefab's own root GameObject sits inertly (often inactive) in the corpus scene
            // until the original game's runtime clones and activates it — the same "scene-junk"
            // category as the root's position/rotation/scale above. The caller (which passed in
            // an already-active `parent`) owns whether the facility itself is shown; blindly
            // copying the corpus root's own flag here previously deactivated `parent` immediately
            // before the caller added further components to it, and Unity defers Awake() for a
            // component added to an inactive GameObject — surfacing as a NullReferenceException
            // wherever the caller then touched a field that Awake would have initialised.
            if (!isRoot)
                nodeGo.SetActive(node.IsActive);
        }

        /// <summary>
        /// Plan 229: original scenery shaders have no ShadowCaster pass, so a renderer using one casts nothing. Such a
        /// renderer receives only (<c>ShadowCastingMode.Off</c>) and a child proxy with the same mesh casts for it
        /// (<c>On</c> with receiveShadows off, <c>Periapsis/ShadowCasterOnly</c>, alpha-clipped where the source is cutout). A renderer
        /// whose materials are all decals casts nothing.
        /// </summary>
        private static void ApplyShadowCasting(GameObject nodeGo, MeshRenderer renderer, Mesh mesh, Material[] materials)
        {
            var anyProxy = false;
            var allDecal = materials.Length > 0;
            foreach (var m in materials)
            {
                if (FacilityMaterialBuilder.NeedsShadowProxy(m)) anyProxy = true;
                if (!FacilityMaterialBuilder.IsDecalMaterial(m)) allDecal = false;
            }
            if (allDecal) { renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return; }
            if (!anyProxy) return;

            var proxyMaterials = new Material[materials.Length];
            for (var i = 0; i < materials.Length; i++)
            {
                proxyMaterials[i] = FacilityMaterialBuilder.BuildShadowProxyMaterial(materials[i]);
                if (proxyMaterials[i] == null) return; // shader missing: keep the original casting mode
            }

            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var proxy = new GameObject("shadow proxy") { layer = nodeGo.layer };
            proxy.transform.SetParent(nodeGo.transform, false);
            proxy.AddComponent<MeshFilter>().sharedMesh = mesh;
            var pr = proxy.AddComponent<MeshRenderer>();
            pr.sharedMaterials = proxyMaterials;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; // not ShadowsOnly: must also enter the camera depth texture
            pr.receiveShadows = false;
            pr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            pr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            pr.renderingLayerMask = renderer.renderingLayerMask;
        }

        /// <summary>
        /// Convert a list of MeshData objects into a single Unity Mesh with multiple submeshes.
        /// Mirrors the pattern from PartLoader.ConvertMeshDataListToUnityMesh.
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
            var allUv1s = new List<Vector2>();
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

                // UV1 (second set) — the whole-site texture coordinates carried by the
                // ground meshes (docs/14 §7.18): spans ~[0,1] and is the sampling basis for
                // the site-mask splat texture. Optional; meshes without it keep a zero UV1.
                if (meshData.Uv1 != null && meshData.Uv1.Length > 0)
                {
                    for (var i = 0; i < count; i++)
                    {
                        allUv1s.Add(new Vector2(
                            meshData.Uv1[i * 2],
                            meshData.Uv1[i * 2 + 1]));
                    }
                }
                else
                {
                    for (var i = 0; i < count; i++)
                        allUv1s.Add(Vector2.zero);
                }

                // Colors (optional)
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
                else
                {
                    for (var i = 0; i < count; i++)
                        allColors.Add(Color.white);
                }

                // Submeshes — offset vertex indices
                foreach (var submesh in meshData.Submeshes)
                {
                    var offsetIndices = submesh.Indices.Select(idx => idx + vertexOffset).ToArray();
                    allSubmeshes.Add(offsetIndices);
                }

                vertexOffset += count;
            }

            unityMesh.SetVertices(allPositions);
            if (allNormals.Count == allPositions.Count)
                unityMesh.SetNormals(allNormals);
            if (allUvs.Count == allPositions.Count)
                unityMesh.SetUVs(0, allUvs);
            if (allUv1s.Count == allPositions.Count)
                unityMesh.SetUVs(1, allUv1s);
            if (allColors.Count == allPositions.Count)
                unityMesh.SetColors(allColors);

            // Set submesh triangles. subMeshCount must be assigned before SetTriangles(index>0) —
            // Mesh defaults to a single submesh, so an unset count silently drops every submesh
            // past the first (docs/17's largest facility mesh has 27).
            unityMesh.subMeshCount = allSubmeshes.Count;
            for (var i = 0; i < allSubmeshes.Count; i++)
            {
                unityMesh.SetTriangles(allSubmeshes[i], i);
            }

            unityMesh.RecalculateBounds();
            return unityMesh;
        }
    }
}
