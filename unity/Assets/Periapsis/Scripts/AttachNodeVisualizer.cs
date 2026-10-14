// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Parts;
using Periapsis.Data.Config;

namespace Periapsis.UnityIntegration
{
    /// <summary>Marker component identifying a node-indicator GameObject, independent of
    /// <see cref="AttachNodeVisualizer"/>'s own (non-cloneable) cache — see
    /// <see cref="AttachNodeVisualizer.SetNodesVisible"/>.</summary>
    public class AttachNodeIndicatorTag : MonoBehaviour
    {
    }

    /// <summary>
    /// Creates small disc visual indicators at each attach node position
    /// on a loaded part's GameObject. Nodes come from the part config (.cfg).
    /// Each indicator is a double-sided square visible from any viewing angle.
    /// </summary>
    public class AttachNodeVisualizer : MonoBehaviour
    {
        [Tooltip("Radius of the node-disc indicator in Unity units.")]
        public float nodeRadius = 0.06f;

        // Cyan-blue attach-node discs, matching the original game's editor.
        private static readonly Color NodeColor = new Color(0.15f, 0.65f, 1f, 0.95f);

        private Dictionary<string, GameObject> _nodeGoCache =
            new Dictionary<string, GameObject>();

        /// <summary>Populate child gizmos from <paramref name="config"/>.</summary>
        public void Populate(ConfigFile config)
        {
            if (config == null)
                return;

            var catalogue = PartCatalogue.FromConfigFile(config);
            var activeKeys = new HashSet<string>();
            foreach (var def in catalogue.Parts)
            {
                var nodes = def.GetAttachmentNodes();
                foreach (var nd in nodes)
                {
                    // node_attach is a surface-mount flag, not a discrete snap disc.
                    if (AttachmentNode.IsSurfaceKey(nd.Key))
                        continue;
                    EnsureOrCreateNodeIndicator(nd);
                    activeKeys.Add(nd.Key);
                }
            }

            // Only destroy children that are in our cache (created by this visualizer)
            // and are no longer active.
            var keysToRemove = new List<string>();
            foreach (var kvp in _nodeGoCache)
            {
                if (!activeKeys.Contains(kvp.Key))
                {
                    if (kvp.Value != null)
                        Destroy(kvp.Value);
                    keysToRemove.Add(kvp.Key);
                }
            }
            foreach (var key in keysToRemove)
                _nodeGoCache.Remove(key);
        }

        /// Convenience overload for post-instantiation call. */
        public static void PopulateFromPart(GameObject go, ConfigFile config)
        {
            var vis = go.GetComponent<AttachNodeVisualizer>();
            if (vis == null)
                vis = go.AddComponent<AttachNodeVisualizer>();
            vis.Populate(config);
        }

        /// <summary>
        /// Show/hide every node indicator this visualizer owns, without destroying them —
        /// used by the catalogue preview renderer, which wants the bare part model only
        /// (no attach-node discs) and also excludes inactive children from its bounds/render
        /// pass for free.
        /// Walks the actual child hierarchy via <see cref="AttachNodeIndicatorTag"/> rather
        /// than <see cref="_nodeGoCache"/>: <c>GameObject.Instantiate</c> clones the node
        /// indicator child objects (they're part of the hierarchy) but re-runs this
        /// component's field initializers on the clone, so a cloned visualizer's own
        /// <see cref="_nodeGoCache"/> is a fresh, empty dictionary that doesn't know about
        /// the children it was actually cloned with.
        /// </summary>
        public void SetNodesVisible(bool visible)
        {
            foreach (var tag in GetComponentsInChildren<AttachNodeIndicatorTag>(true))
                tag.gameObject.SetActive(visible);
        }

        private void EnsureOrCreateNodeIndicator(AttachmentNode node)
        {
            GameObject childGo;

            if (_nodeGoCache.TryGetValue(node.Key, out var cached) && cached != null)
            {
                childGo = cached;
                childGo.SetActive(true);
            }
            else
            {
                childGo = CreateNodeIndicator(node.Key);
                childGo.transform.SetParent(transform, false);
                _nodeGoCache[node.Key] = childGo;
            }

            // Offset the indicator slightly outward so it sits outside the part mesh
            // and isn't eaten by depth testing.
            var fwd = new Vector3(
                (float)node.Direction.X,
                (float)node.Direction.Y,
                (float)node.Direction.Z).normalized;
            float offset = nodeRadius * Mathf.Max(System.Math.Abs(node.SizeClass.GetValueOrDefault(1)), 1f);
            var pos = new Vector3(
                (float)node.Position.X + fwd.x * offset,
                (float)node.Position.Y + fwd.y * offset,
                (float)node.Position.Z + fwd.z * offset);
            // Node positions are metres (plan 093) but this indicator is a child of the part root, which is
            // drawn at ModelScale: divide by the root's local scale so the disc lands on the node in
            // metres and keeps its size, instead of being scaled a second time.
            var rootScale = transform.localScale;
            var inv = new Vector3(
                Mathf.Abs(rootScale.x) > 1e-6f ? 1f / rootScale.x : 1f,
                Mathf.Abs(rootScale.y) > 1e-6f ? 1f / rootScale.y : 1f,
                Mathf.Abs(rootScale.z) > 1e-6f ? 1f / rootScale.z : 1f);
            pos = Vector3.Scale(pos, inv);
            childGo.transform.localPosition = pos;

            // Orient so disc normal aligns with node direction.
            childGo.transform.localRotation = Quaternion.FromToRotation(Vector3.up, fwd);

            // Scale to desired radius — use uniform scale so spheres stay round.
            var sc = node.SizeClass.HasValue ? Mathf.Max(System.Math.Abs(node.SizeClass.Value), 1f) : 1f;
            var r = nodeRadius * sc * 2f;
            childGo.transform.localScale = Vector3.Scale(Vector3.one * r, inv);
        }

        private static GameObject CreateNodeIndicator(string nodeName)
        {
            var go = new GameObject(nodeName);
            // Manual sphere for maximum Unity-version compatibility.
            var sphereMesh = BuildSphere(8, 6);

            go.AddComponent<AttachNodeIndicatorTag>();

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = sphereMesh;

            var renderer = go.AddComponent<MeshRenderer>();
            var shader = Shader.Find("Periapsis/NodeGizmo");
            var mat = new Material(shader != null ? shader : Shader.Find("Standard"));
            if (shader != null)
                mat.SetColor("_Color", NodeColor);
            else
                mat.color = NodeColor;
            renderer.material = mat;

            return go;
        }

        private static Mesh BuildSphere(int slices, int rings)
        {
            var positions = new List<Vector3>(slices * rings * 2);
            var normals = new List<Vector3>(slices * rings * 2);
            var indices = new List<int>();
            var uv = new List<Vector2>(slices * rings);

            for (var y = 0; y <= rings; y++)
            {
                var v = (float)y / rings;
                var sinTheta = Mathf.Sin(v * Mathf.PI);
                var cosTheta = Mathf.Cos(v * Mathf.PI);

                for (var x = 0; x <= slices; x++)
                {
                    var u = (float)x / slices;
                    var theta = u * Mathf.PI * 2f;
                    var sinPhi = Mathf.Sin(theta);
                    var cosPhi = Mathf.Cos(theta);

                    var px = cosPhi * sinTheta;
                    var py = cosTheta;
                    var pz = sinPhi * sinTheta;

                    positions.Add(new Vector3(px, py, pz));
                    normals.Add(new Vector3(px, py, pz));
                    uv.Add(new Vector2(u, v));
                }
            }

            var vertCount = (slices + 1) * (rings + 1);
            for (var y = 0; y < rings; y++)
                for (var x = 0; x < slices; x++)
                {
                    var first = y * (slices + 1) + x;
                    var next = first + slices + 1;
                    indices.Add(first);     indices.Add(next);     indices.Add(first + 1);
                    indices.Add(first + 1); indices.Add(next);    indices.Add(next + 1);
                }

            var mesh = new Mesh();
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
