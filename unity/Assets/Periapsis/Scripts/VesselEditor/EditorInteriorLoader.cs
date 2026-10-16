// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using Periapsis.Data.Scene;
using Periapsis.Data.Model;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Loads the editor interior geometry (building, catwalks, support structures) into the
    /// vessel editor scene. The interior is built progressively with a per-frame budget
    /// to avoid freezing on scene entry. Interiors are extracted via EditorInteriorCatalogue,
    /// which handles crew exclusion and mesh resolution (docs/plans/038d blocks 1-3).
    ///
    /// The interior is NOT parented under PresentationRoot (which carries the hangar's 90°
    /// presentation rotation). Instead it is parented to the scene root or a dedicated sibling,
    /// so the building stays upright while the craft's presentation root rotates.
    ///
    /// The tier is selectable via a serialized field, so all three interiors can be examined
    /// without a rebuild (docs/plans/038d block 5).
    /// </summary>
    public class EditorInteriorLoader : MonoBehaviour
    {
        private VesselEditorController _controller;

        /// <summary>
        /// Which upgrade tier to build (1-3). Selectable so all six interiors can be
        /// examined. See EditorInteriorCatalogue's comment about tier mapping being
        /// a placeholder — we examine each one visually rather than inferring from names.
        /// </summary>
        [SerializeField]
        [Range(1, 3)]
        private int interiorTier = 1;

        /// <summary>Per-frame time budget for progressive interior building (milliseconds).</summary>
        private const float InteriorBuildMillisecondsPerFrame = 8f;

        /// <summary>
        /// Floor height derived from the built interior's geometry bounds.
        /// Zero if not yet built.
        /// </summary>
        private float _floorHeightMetres = 0f;

        /// <summary>The root transform under which the interior was built.</summary>
        private Transform _interiorRoot;

        /// <summary>Whether the interior has finished building.</summary>
        private bool _interiorBuilt = false;

        void Start()
        {
            _controller = GetComponent<VesselEditorController>();
            if (_controller == null)
            {
                Debug.LogError("[Periapsis] EditorInteriorLoader: VesselEditorController not found on same GameObject");
                return;
            }

            StartCoroutine(BuildInteriorCoroutine());
        }

        /// <summary>
        /// Build the interior progressively, yielding frames when the budget is exhausted.
        /// Extracts via EditorInteriorCatalogue, filters excluded nodes (husks), builds
        /// realtime lights, and derives the floor height from geometry bounds.
        /// </summary>
        private IEnumerator BuildInteriorCoroutine()
        {
            Debug.Log($"[Periapsis] EditorInteriorLoader: starting interior build for {_controller.Facility} tier {interiorTier}");

            // No try/catch wraps this coroutine body: a yield return may not appear inside a
            // try block that has a catch clause (CS1626), and this method yields throughout.
            // The specific failure points (texture preheat, texture apply) carry their own
            // guards and record the failure rather than throwing past this point.
            var dataDirectory = FindDataDirectory();
            if (string.IsNullOrEmpty(dataDirectory))
            {
                Debug.LogWarning("[Periapsis] EditorInteriorLoader: install root not found, interior not built");
                yield break;
            }

            // Extract the interior via EditorInteriorCatalogue. This applies crew exclusion
            // and returns a pruned ObjectNode tree.
            FacilityModelResult result;
            try
            {
                result = EditorInteriorCatalogue.ExtractInterior(dataDirectory, _controller.Facility, interiorTier);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Periapsis] EditorInteriorLoader: extraction failed: {ex.Message}\n{ex.StackTrace}");
                yield break;
            }

            if (result.RootNode == null)
            {
                Debug.LogWarning($"[Periapsis] EditorInteriorLoader: no interior found for {_controller.Facility} tier {interiorTier}");
                yield break;
            }

            // Create the interior root as a sibling of PresentationRoot, not a child.
            // PresentationRoot carries the hangar's 90° rotation; the building must stay upright.
            _interiorRoot = new GameObject($"Interior_{_controller.Facility}_Tier{interiorTier}").transform;
            _interiorRoot.SetParent(transform.parent, false);
            _interiorRoot.localPosition = Vector3.zero;
            _interiorRoot.localRotation = Quaternion.identity;
            _interiorRoot.localScale = Vector3.one;

            // Preload textures in a coroutine step (no blocking I/O here).
            IReadOnlyList<Task> textureTasks = new List<Task>();
            bool preheatFailed = false;
            try
            {
                var textureReferences = result.TextureReferences ?? new Dictionary<int, FacilityModelExtractor.TextureReference>();
                if (textureReferences.Count > 0)
                {
                    textureTasks = FacilityTextureLoader.Preheat(
                        new List<FacilityModelExtractor.TextureReference>(textureReferences.Values),
                        dataDirectory,
                        FindFirstObjectByType<ContentRootService>()?.CacheManager);
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[Periapsis] EditorInteriorLoader: texture preheat failed: {ex.Message}\n{ex.StackTrace}");
                // A yield may not sit inside a try that has a catch (CS1626), so the failure
                // is recorded and acted on after the block instead of bailing from inside it.
                preheatFailed = true;
            }

            if (preheatFailed)
                yield break;

            // Wait for texture tasks to complete.
            bool done = false;
            while (!done)
            {
                done = true;
                foreach (var task in textureTasks)
                {
                    if (!task.IsCompleted)
                    {
                        done = false;
                        break;
                    }
                }
                if (!done)
                    yield return null;
            }

            if (textureTasks.Count > 0)
            {
                try
                {
                    FacilityTextureLoader.ApplyPreheated();
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[Periapsis] EditorInteriorLoader: applying textures failed: {ex.Message}\n{ex.StackTrace}");
                }
            }

            // Build the node tree progressively.
            var frameStopwatch = System.Diagnostics.Stopwatch.StartNew();
            // Counters are fields, not ref parameters: BuildNodeRecursive is an iterator and
            // C# forbids ref/out parameters on iterators (CS1623). The build is likewise not
            // wrapped in try/catch, because a yield return may not appear inside a try block
            // that has a catch clause (CS1626).
            _nodeCount = 0;
            _lightCount = 0;

            yield return BuildNodeRecursive(result.RootNode, _interiorRoot, result.MaterialsByGoName,
                frameStopwatch);

            int nodeCount = _nodeCount;
            int lightCount = _lightCount;

            // Align the room to the craft, rather than moving the craft to the room: the layout (room bounds, floor surface, assembly
            // height, key lights, camera frame) is the shared EditorInteriorLayout's (plan 276), computed from the extracted tree. The
            // presentation root is left alone but for its height (it carries the hangar's 90 degree rotation).
            // The scene's own directional light is SceneBuilder's stand-in for having no environment. Indoors it is wrong twice over: a
            // directional light has no position, so it shines straight through the walls from behind the camera, and the room now carries
            // the lights the building was actually authored with. Switch it off once they exist.
            DisableSceneDirectionalLight();

            var plan = EditorInteriorLayout.Plan(result, _controller.Facility);
            if (plan.HasRoom)
            {
                _interiorRoot.localPosition = new Vector3((float)plan.OffsetX, (float)plan.OffsetY, (float)plan.OffsetZ);
                Physics.SyncTransforms();
                _floorHeightMetres = (float)plan.FloorHeight;
                if (!plan.FloorFromSurface)
                    Debug.LogWarning("[Periapsis] EditorInteriorLoader: no floor surface under the assembly origin; fell back to room bounds");

                var anchorY = AnchorCraftToBuildVolume(plan);
                FrameCameraOnRoom(plan, anchorY);
                lightCount = KeepKeyLights(plan);
            }

            _interiorBuilt = true;
            Debug.Log($"[Periapsis] EditorInteriorLoader: interior built — {nodeCount} nodes, {lightCount} realtime lights, floor at {_floorHeightMetres:F2}m");
        }

        /// <summary>
        /// Build a single node and its children, yielding frames when the budget is exhausted.
        /// Skips husk nodes (empty nodes from excluded subtrees like SPHCrew).
        /// </summary>
        private int _nodeCount;
        private int _lightCount;
        private readonly Dictionary<ObjectNode, Light> _lightByNode = new Dictionary<ObjectNode, Light>();

        private IEnumerator BuildNodeRecursive(ObjectNode node, Transform parent,
            IReadOnlyDictionary<string, SceneMaterialEntry[]> materialsByGoName,
            System.Diagnostics.Stopwatch frameStopwatch)
        {
            if (frameStopwatch.ElapsedMilliseconds > InteriorBuildMillisecondsPerFrame)
            {
                frameStopwatch.Restart();
                yield return null;
            }

            // Skip only a TRUE husk: no mesh, no light, no children. Those are the childless
            // remainders 038a's exclusions leave behind (SPHCrew and friends).
            //
            // A structural group node with children must NOT be skipped, even with no mesh of its
            // own. Skipping one and reparenting its children onto the grandparent throws away its
            // transform: "INTERIOR_VAB_lev2 1" carries pos (-3.07, 33.70, -0.08) and no mesh, so
            // dropping it sank the VAB's main structure exactly 33.70 m into the ground while the
            // floor and props around it stayed put.
            if (node.Meshes.Count == 0 && node.Children.Count == 0 && node.Light == null)
            {
                yield break;
            }

            // Create the GameObject for this node.
            var go = new GameObject(string.IsNullOrEmpty(node.Name) ? "object" : node.Name);

            // A statically batched node's vertices are baked into the SCENE ROOT's space, so it must
            // hang off the interior root with an identity transform — inheriting its ancestors'
            // transforms would move geometry that is already placed. Everything else is expressed in
            // its parent's space and keeps the hierarchy.
            go.transform.SetParent(node.StaticBatchWindow != null ? _interiorRoot : parent, false);

            // Apply the local transform — EXCEPT for statically batched nodes.
            //
            // Unity static batching pre-transforms a batched renderer's vertices into one shared
            // space, and the renderer's own transform is then not what positions the geometry.
            // Measured on level12: all 24 batched nodes index one mesh whose vertices span
            // X[-27.1, 27.2] — the whole hangar — while their node transforms carry non-identity
            // positions and, on SPH_1_concrete_platform, a scale of 5796. Applying those on top
            // double-transforms geometry that is already placed, which is what pushed the interior's
            // world bounds to 314 km across.
            //
            // So: batched node -> identity, because its slice is already in the batch's frame.
            // Unbatched node -> its own TRS, which is what actually places it (the flag and the
            // ground plane both rely on this).
            if (node.StaticBatchWindow != null)
            {
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
            }
            else
            {
                if (node.Position.Length >= 3)
                    go.transform.localPosition = new Vector3(node.Position[0], node.Position[1], node.Position[2]);
                if (node.Rotation.Length >= 4)
                    go.transform.localRotation = new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]);
                if (node.Scale.Length >= 3)
                    go.transform.localScale = new Vector3(node.Scale[0], node.Scale[1], node.Scale[2]);
            }

            _nodeCount++;

            // Build meshes if any.
            if (node.Meshes.Count > 0)
            {
                var meshes = new List<MeshData>(node.Meshes);
                var mesh = ConvertMeshDataListToUnityMesh(meshes, node.Name);
                if (mesh != null)
                {
                    var meshFilter = go.AddComponent<MeshFilter>();
                    meshFilter.mesh = mesh;

                    var meshCollider = go.AddComponent<MeshCollider>();
                    meshCollider.sharedMesh = mesh;

                    var meshRenderer = go.AddComponent<MeshRenderer>();

                    // Use real materials if available, fall back to a default tint.
                    Material[] materials;
                    if (materialsByGoName != null && materialsByGoName.TryGetValue(node.Name, out var rawMaterials) && rawMaterials.Length > 0)
                    {
                        materials = FacilityMaterialBuilder.BuildMaterials(rawMaterials, Color.white);
                    }
                    else
                    {
                        materials = new[] { new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse")) };
                        materials[0].color = Color.gray;
                    }
                    meshRenderer.sharedMaterials = materials;
                }
            }

            // Build lights if this is a light node. Interior scenes contain realtime lights
            // only — baked lights are excluded at extraction. Docs/038 §6 notes 5–7 realtime
            // lights per scene. Light data is not extracted into ObjectNode, so add lights
            // with reasonable defaults based on type inference from node names.
            // Build the light this node declares, with the file's own parameters.
            //
            // These were invented placeholders (fixed intensity 1, range 20, white, type guessed
            // from the node's name) until Light (classId 108) was decoded. Every value below now
            // comes from the shipped bytes; see SceneLight for how the layout was derived and
            // validated (681 of 681 objects, 0 violations on type, colour, intensity and spot
            // angle, and inner <= outer on 92 of 92 spots).
            if (node.Light != null && node.Light.Enabled)
            {
                var ld = node.Light;
                var light = go.AddComponent<Light>();

                switch (ld.Type)
                {
                    case 1: light.type = LightType.Directional; break;
                    case 2: light.type = LightType.Point; break;
                    // Area lights cannot be realtime in Unity; the four in this corpus are all
                    // authored disabled, so this branch is unreachable for the shipped data and is
                    // mapped to Point rather than dropped silently if that ever changes.
                    case 3: light.type = LightType.Point; break;
                    default: light.type = LightType.Spot; break;
                }

                _lightByNode[node] = light;
                light.color = new Color(ld.ColorR, ld.ColorG, ld.ColorB);
                light.intensity = ld.Intensity;
                if (ld.Range > 0f) light.range = ld.Range;
                if (light.type == LightType.Spot)
                {
                    light.spotAngle = ld.SpotAngle;
                    light.innerSpotAngle = ld.InnerSpotAngle;
                }

                // Shadows off unless the file asks for them: with hundreds of point lights in a
                // room, shadow-casting on every one is not affordable and is not what was authored
                // (m_Shadows.m_Type is 0 on most of them).
                light.shadows = ld.ShadowType == 2 ? LightShadows.Soft
                    : ld.ShadowType == 1 ? LightShadows.Hard
                    : LightShadows.None;
                if (light.shadows != LightShadows.None)
                {
                    light.shadowStrength = ld.ShadowStrength;
                    light.shadowBias = ld.ShadowBias;
                    light.shadowNormalBias = ld.ShadowNormalBias;
                    light.shadowNearPlane = ld.ShadowNearPlane;
                }

                _lightCount++;
            }

            // Set active state.
            go.SetActive(node.IsActive);

            // Recursively build children.
            foreach (var child in node.Children)
            {
                yield return BuildNodeRecursive(child, go.transform, materialsByGoName, frameStopwatch);
            }
        }


        /// <summary>
        /// Convert a list of MeshData objects into a single Unity Mesh with multiple submeshes.
        /// Mirrors FacilityModelBuilder.ConvertMeshDataListToUnityMesh.
        /// </summary>
        private Mesh ConvertMeshDataListToUnityMesh(List<MeshData> meshes, string meshName)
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
                var count = meshData.Positions.Length / 3;

                // Positions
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
                        allUvs.Add(new Vector2(meshData.Uv0[i * 2], meshData.Uv0[i * 2 + 1]));
                    }
                }
                else
                {
                    for (var i = 0; i < count; i++)
                        allUvs.Add(Vector2.zero);
                }

                // Colors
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

                // Submeshes
                foreach (var submesh in meshData.Submeshes)
                {
                    var offsetIndices = new int[submesh.Indices.Length];
                    for (var i = 0; i < submesh.Indices.Length; i++)
                        offsetIndices[i] = submesh.Indices[i] + vertexOffset;
                    allSubmeshes.Add(offsetIndices);
                }

                vertexOffset += count;
            }

            unityMesh.SetVertices(allPositions);
            if (allNormals.Count == allPositions.Count)
                unityMesh.SetNormals(allNormals);
            if (allUvs.Count == allPositions.Count)
                unityMesh.SetUVs(0, allUvs);
            if (allColors.Count == allPositions.Count)
                unityMesh.SetColors(allColors);

            unityMesh.subMeshCount = allSubmeshes.Count;
            for (var i = 0; i < allSubmeshes.Count; i++)
                unityMesh.SetTriangles(allSubmeshes[i], i);

            unityMesh.RecalculateBounds();
            return unityMesh;
        }

        /// <summary>
        /// Put the assembly origin at the centre height of the build volume the scene declares.
        ///
        /// <para>This replaced a rule that re-seated the craft on the floor every frame. That was
        /// wrong for how these editors are used: a rocket is assembled downward from its pod, so
        /// keeping the lowest part on the floor made the whole craft jump upward each time a part
        /// was added beneath it. The origin has to be a fixed point with room below it.</para>
        ///
        /// <para>The height is not invented. <c>EditorBounds</c> declares a centre and half-extents
        /// with <c>centre.y == extent.y</c> in 6 of 6 scenes — the volume stands on the floor — so
        /// its centre leaves exactly half the authored build height below the origin to build into:
        /// 8 m in the tier-1 hangar, 32 m in the tier-1 assembly building.</para>
        /// </summary>
        private float AnchorCraftToBuildVolume(EditorInteriorPlan plan)
        {
            if (_controller == null || _controller.PresentationRoot == null) return 0f;

            var volume = plan.Volume;
            if (volume == null)
            {
                Debug.LogWarning("[Periapsis] EditorInteriorLoader: scene declares no EditorBounds; craft left at the floor plane");
                return 0f;
            }

            // The interior has already been shifted so its floor sits at y = 0, and the volume is
            // expressed in that same frame, so the centre height is usable directly.
            var root = _controller.PresentationRoot;
            var p = root.localPosition;
            p.y = (float)plan.AnchorY;
            root.localPosition = p;

            Debug.Log($"[Periapsis] EditorInteriorLoader: build volume {volume.ExtentX * 2f:F0} x {volume.ExtentY * 2f:F0} x {volume.ExtentZ * 2f:F0} m; assembly origin at {plan.AnchorY:F1} m");
            return (float)plan.AnchorY;
        }

        /// <summary>
        /// Extra brightness on the kept lights, on top of the shared layout's compensation for the lights switched off
        /// (<see cref="EditorInteriorPlan.IntensityScale"/>). 1 = compensation only.
        /// </summary>
        [SerializeField]
        [Range(0.5f, 4f)]
        private float keyLightIntensityScale = 1f;

        /// <summary>
        /// Keep the lights the shared layout chose (<see cref="EditorInteriorPlan.KeptLights"/>: a few from different directions, the strongest
        /// per-pixel, the rest vertex lights, shadows off) and switch the rest off. The files author 50-odd realtime lights per building; with
        /// Standard materials in forward rendering every per-pixel light is another full pass per object, which doubled GPU time in the VAB
        /// (12.5 to 26.1 ms median, measured 2026-09-28), and only the first being per-pixel brought it to 9.9 ms. Returns the number kept.
        /// </summary>
        private int KeepKeyLights(EditorInteriorPlan plan)
        {
            // Only the lights that are on in the hierarchy count (a light under an inactive object was never one of the room's).
            var active = new List<Light>();
            foreach (var l in _lightByNode.Values)
                if (l != null && l.gameObject.activeInHierarchy)
                    active.Add(l);
            if (plan.KeptLights.Count == 0)
            {
                // Nothing reaches the build area: leave the authored lights alone rather than go dark.
                Debug.LogWarning($"[Periapsis] EditorInteriorLoader: no light reaches the build area; keeping all {active.Count}");
                return active.Count;
            }

            var intensityScale = (float)plan.IntensityScale * keyLightIntensityScale;
            var keep = new HashSet<Light>();
            var names = new List<string>();
            foreach (var kept in plan.KeptLights)
            {
                if (!_lightByNode.TryGetValue(kept.Node, out var light))
                    continue;
                keep.Add(light);
                light.shadows = LightShadows.None;
                light.renderMode = kept.PerPixel ? LightRenderMode.ForcePixel : LightRenderMode.ForceVertex;
                light.intensity *= intensityScale;
                names.Add($"{light.name} {light.type} {light.renderMode}");
            }
            int off = 0;
            foreach (var l in active)
            {
                if (keep.Contains(l) || !l.enabled)
                    continue;
                l.enabled = false;
                off++;
            }

            Debug.Log($"[Periapsis] EditorInteriorLoader: kept {keep.Count} key lights of {active.Count} " +
                      $"({off} switched off), intensity x{intensityScale:F2} (compensation {plan.IntensityScale:F2}): " + string.Join(", ", names));
            return keep.Count;
        }

        /// <summary>
        /// Turn off the editor scene's stand-in directional light once the interior's own lights are
        /// built. Only the scene-level one is touched — lights under the interior root are the
        /// building's and are left alone.
        /// </summary>
        private void DisableSceneDirectionalLight()
        {
            var lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            int disabled = 0;
            for (int i = 0; i < lights.Length; i++)
            {
                var l = lights[i];
                if (l == null || l.type != LightType.Directional) continue;
                if (_interiorRoot != null && l.transform.IsChildOf(_interiorRoot)) continue;
                l.enabled = false;
                disabled++;
            }

            if (disabled > 0)
                Debug.Log($"[Periapsis] EditorInteriorLoader: disabled {disabled} scene directional light(s); the interior lights the room");
        }

        /// <summary>
        /// Point the editor camera at the room it is standing in, with the shared layout's framing (sized from the room's own extent
        /// rather than a constant, so the two facilities frame correctly without per-facility numbers that go stale when the tier changes).
        /// </summary>
        private void FrameCameraOnRoom(EditorInteriorPlan plan, float anchorY)
        {
            var cam = Camera.main != null ? Camera.main.GetComponent<EditorOrbitCamera>() : null;
            if (cam == null) cam = FindFirstObjectByType<EditorOrbitCamera>();
            if (cam == null || plan.Camera == null) return;

            var size = plan.RoomSize;
            cam.FrameRoom(plan.Camera, new Vector3((float)size.X, (float)size.Y, (float)size.Z), _controller.Facility);
        }

        /// <summary>
        /// Find the install's KSP_x64_Data directory from ContentRootService.
        /// </summary>
        private string FindDataDirectory()
        {
            var service = FindFirstObjectByType<ContentRootService>();
            if (service == null || service.Roots == null)
                return null;

            var installRoot = service.Roots.InstallRoot;
            if (string.IsNullOrEmpty(installRoot))
                return null;

            // EditorInteriorCatalogue resolves levelNN files inside the data directory, not the
            // install root — the same convention FacilityDataLoader follows when it reaches for
            // sharedassets9.assets. Returning the install root here made every levelNN path miss,
            // so extraction returned an empty result and the interior silently never built.
            var dataDirectory = System.IO.Path.Combine(installRoot, "KSP_x64_Data");
            if (!System.IO.Directory.Exists(dataDirectory))
            {
                Debug.LogWarning($"[Periapsis] EditorInteriorLoader: data directory not found at {dataDirectory}");
                return null;
            }

            return dataDirectory;
        }
    }
}
