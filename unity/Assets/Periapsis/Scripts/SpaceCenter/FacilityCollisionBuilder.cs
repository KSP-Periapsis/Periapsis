// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Model;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Static utility that builds facility collision geometry on a dedicated Unity layer
    /// (plan 042 Block 4). Called from <c>SpaceCenterController.BuildFacilityNode</c> after the
    /// visual hierarchy is built. Collision colliders are children of the visual facility
    /// GameObject (already correctly positioned under <c>_siteRoot</c>), on the
    /// <c>FacilityCollision</c> layer so the pointer raycast can exclude them.
    ///
    /// <para>Per node: if Block 1 flagged an authored collision mesh (<see cref="MeshData.IsCollision"/>)
    /// or the node carries a <see cref="ObjectNode.HasMeshCollider"/> flag, a collider is built from
    /// that mesh. Otherwise, if the node has a visual mesh, a fallback collider is built on a
    /// dedicated child (so picking and collision stay independently maskable). Neither → no collider.</para>
    ///
    /// <para>No <c>MeshFilter</c> is added — collision-only objects need only <c>MeshCollider</c>
    /// for physics queries. A <c>MeshFilter</c> without a <c>MeshRenderer</c> can still make
    /// geometry visible on some rendering paths.</para>
    /// </summary>
    public static class FacilityCollisionBuilder
    {
        /// <summary>Unity layer name for facility collision. Must match TagManager.asset.</summary>
        public const string CollisionLayerName = "FacilityCollision";

        private static int _collisionLayer = -1;

        /// <summary>
        /// Cached layer index. Looked up by name once (Unity may renumber layers between sessions).
        /// Returns -1 if the layer is not configured.
        /// </summary>
        public static int CollisionLayer
        {
            get
            {
                if (_collisionLayer < 0)
                    _collisionLayer = LayerMask.NameToLayer(CollisionLayerName);
                return _collisionLayer;
            }
        }

        /// <summary>Layer mask with only the collision layer set.</summary>
        public static int CollisionLayerMask => CollisionLayer >= 0 ? 1 << CollisionLayer : 0;

        /// <summary>
        /// True when this collider is a facility <em>ground plane</em> rather than a structure
        /// (plan 042b Block 6). Ground is the surface hold's job; facility contact is for things a
        /// craft can hit sideways.
        ///
        /// <para>The classification is made once, at build time, by <see cref="IsGroundSurfaceNode"/>,
        /// and recorded as a marker component. The probe previously substring-matched the collider's
        /// runtime name on every query against six terms including <c>pad</c> and <c>launch</c>, which
        /// silently excluded the launch pad's own structures — a craft could drive through the pad
        /// tower. Deciding it once, from the node, is both narrower and auditable: the build logs what
        /// it classified.</para>
        /// </summary>
        public static bool IsGroundSurface(Collider collider) =>
            collider != null && collider.GetComponent<FacilityGroundSurface>() != null;

        /// <summary>
        /// The facility a collider belongs to (plan 213): its building's <see cref="FacilityIdentity"/>, found up the
        /// hierarchy. Null for a connector piece or anything outside a facility.
        /// </summary>
        public static FacilityIdentity FacilityOf(Collider collider)
        {
            if (collider == null)
                return null;
            var identity = collider.GetComponentInParent<FacilityIdentity>();
            return identity != null && !string.IsNullOrEmpty(identity.FacilityName) ? identity : null;
        }

        /// <summary>
        /// Whether an authored collision node is a ground plane. Deliberately narrow: only nodes that
        /// <em>are</em> ground, not everything sitting on it. <c>ramp</c>, <c>shoulder</c>, <c>pad</c>
        /// and <c>launch</c> are NOT ground — they were in the probe's old filter and excluding them
        /// is what made pad structures non-collidable.
        ///
        /// <para>Plan 069 adds two families, chosen from a census of every site collision node (plan
        /// 069 Outcome): the runway's slabs (<c>End09_Mesh</c>, <c>End27_Mesh</c>,
        /// <c>Section1_Mesh</c>..<c>Section4_Mesh</c>) and the flat ground fillers between facilities
        /// (<c>*filler*</c>, every one 100 % up-facing). Both are drivable ground; their edges were
        /// being hit as walls. The runway's lights and every building stay obstacles.</para>
        /// </summary>
        private static bool IsGroundSurfaceNode(string nodeName)
        {
            if (string.IsNullOrEmpty(nodeName))
                return false;
            var n = nodeName.ToLowerInvariant();
            return n.Contains("ground") || n.Contains("grounds") || n.Contains("crawlerway")
                || n.Contains("filler") || IsRunwaySlabNode(n);
        }

        /// <summary>
        /// Plan 069: a box primitive that is a paved slab, by shape: its thinnest side is within a
        /// degree of the facility's up, at most <see cref="GroundSlabMaxThicknessMetres"/> thick, and
        /// its footprint is at least <see cref="GroundSlabMinFootprintSquareMetres"/>. The census found
        /// exactly one of 147 site boxes that qualifies, the runway's 0.5 m x 33,542 m^2 slab; the next
        /// largest footprint is under 200 m^2. Its edge was struck at 26.7 m/s 1235 m down the strip.
        /// </summary>
        /// <param name="up">The facility's up, in the same (world) frame as <paramref name="rotation"/>:
        /// the site is tilted to the body's surface, so world <c>Vector3.up</c> is not it.</param>
        private static bool IsGroundSlabBox(Quaternion rotation, Vector3 scaledSize, Vector3 up)
        {
            var axes = new[] { rotation * Vector3.right, rotation * Vector3.up, rotation * Vector3.forward };
            var k = 0;
            for (var i = 1; i < 3; i++)
                if (Mathf.Abs(Vector3.Dot(axes[i], up)) > Mathf.Abs(Vector3.Dot(axes[k], up)))
                    k = i;
            if (Mathf.Abs(Vector3.Dot(axes[k], up)) < 0.9998f || scaledSize[k] > GroundSlabMaxThicknessMetres)
                return false;
            var footprint = 1f;
            for (var i = 0; i < 3; i++)
                if (i != k)
                    footprint *= scaledSize[i];
            return footprint >= GroundSlabMinFootprintSquareMetres;
        }

        private const float GroundSlabMaxThicknessMetres = 1f;
        private const float GroundSlabMinFootprintSquareMetres = 1000f;

        /// <summary>A runway slab node: <c>end09_mesh</c>, <c>end27_mesh</c>, <c>section&lt;N&gt;_mesh</c> (lower case).</summary>
        private static bool IsRunwaySlabNode(string lower) =>
            System.Text.RegularExpressions.Regex.IsMatch(lower, @"^(end\d\d|section\d+)_mesh$");

        /// <summary>
        /// Build collision geometry for a facility's ObjectNode tree, as children of
        /// <paramref name="facilityRoot"/> (the visual facility's GameObject).
        /// </summary>
        /// <param name="facilityRoot">The visual facility's transform (already positioned under _siteRoot).</param>
        /// <param name="rootNode">The facility's ObjectNode hierarchy from FacilityModelExtractor.</param>
        /// <returns>Counts of authored vs fallback collision meshes built.</returns>
        public static (int Authored, int Fallback) BuildCollisionHierarchy(
            Transform facilityRoot, ObjectNode rootNode)
        {
            if (rootNode == null)
                return (0, 0);

            int authored = 0, fallback = 0;
            // Create a collision root as a child of the facility root.
            // Collision objects are parented here for cleanup. Their world transforms
            // are computed by accumulating the ObjectNode hierarchy's local transforms.
            var collisionRoot = new GameObject("FacilityCollision");
            collisionRoot.transform.SetParent(facilityRoot, false);
            collisionRoot.transform.localPosition = Vector3.zero;
            collisionRoot.transform.localRotation = Quaternion.identity;
            collisionRoot.transform.localScale = Vector3.one;

            var rootWorldXform = facilityRoot.localToWorldMatrix;
            BuildNode(rootNode, rootWorldXform, collisionRoot.transform, isRoot: true, ref authored, ref fallback);
            return (authored, fallback);
        }

        private static void BuildNode(ObjectNode node, Matrix4x4 parentWorldXform, Transform collisionParent,
            bool isRoot, ref int authored, ref int fallback)
        {
            // For the root node, the facility root's transform already accounts for its
            // position/rotation/scale in the scene. Don't double-count the root ObjectNode's
            // local transform — use identity.
            Matrix4x4 worldXform;
            if (isRoot)
            {
                worldXform = parentWorldXform;
            }
            else
            {
                var localXform = Matrix4x4.TRS(
                    new Vector3(node.Position[0], node.Position[1], node.Position[2]),
                    node.Rotation.Length >= 4
                        ? new Quaternion(node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3])
                        : Quaternion.identity,
                    new Vector3(node.Scale[0], node.Scale[1], node.Scale[2]));
                worldXform = parentWorldXform * localXform;
            }

            // Create colliders from authored collision geometry:
            // 1. Tag 25 meshes (IsCollision flag) — collision-only meshes from .mu files
            // 2. Nodes with HasMeshCollider — base game authored a MeshCollider on this node
            //    (may also have a MeshRenderer, e.g. VAB main building)
            // Do NOT create colliders from visual meshes without authored collision — that
            // produces incorrect collision for things like fx_flare, occlusion proxies, etc.
            var collisionMeshes = new List<MeshData>();
            for (int i = 0; i < node.Meshes.Count; i++)
            {
                if (node.Meshes[i].IsCollision)
                    collisionMeshes.Add(node.Meshes[i]);
            }

            // If no tag 25 meshes but the node has an authored MeshCollider, use the visual
            // meshes for the collision collider. This covers buildings like the VAB main body
            // where the base game put a MeshCollider on the rendered mesh.
            if (collisionMeshes.Count == 0 && node.HasMeshCollider && node.Meshes.Count > 0)
            {
                for (int i = 0; i < node.Meshes.Count; i++)
                    collisionMeshes.Add(node.Meshes[i]);
            }

            if (collisionMeshes.Count > 0)
            {
                var childGo = new GameObject($"col_{node.Name}");
                childGo.transform.SetParent(collisionParent, false);
                // Set world position and rotation, then extract scale from the accumulated
                // transform. The mesh vertices are in prefab-local space (can be huge),
                // so the scale must match the visual node's accumulated scale.
                childGo.transform.position = worldXform.GetColumn(3);
                childGo.transform.rotation = worldXform.rotation;
                childGo.transform.localScale = ExtractScale(worldXform);
                childGo.layer = CollisionLayer >= 0 ? CollisionLayer : 0;
                if (IsGroundSurfaceNode(node.Name))
                    childGo.AddComponent<FacilityGroundSurface>();

                var unityMesh = ConvertToUnityMesh(collisionMeshes, $"col_{node.Name}");
                if (unityMesh != null)
                {
                    var mc = childGo.AddComponent<MeshCollider>();
                    mc.sharedMesh = unityMesh;
                    mc.convex = false;
                }
                authored++;
            }

            // Primitive colliders from the base game (BoxCollider, SphereCollider, CapsuleCollider).
            // Coordinates are in the owning GameObject's local space (§7.21.3) — copy unchanged.
            if (node.BoxCollider is { } box)
            {
                var childGo = new GameObject($"col_box_{node.Name}");
                childGo.transform.SetParent(collisionParent, false);
                childGo.transform.position = worldXform.GetColumn(3);
                childGo.transform.rotation = worldXform.rotation;
                // Scale the box size by the accumulated scale (collider values are unscaled).
                var scale = ExtractScale(worldXform);
                childGo.transform.localScale = scale;
                childGo.layer = CollisionLayer >= 0 ? CollisionLayer : 0;
                var boxSize = new Vector3(Mathf.Abs(box.SizeX), Mathf.Abs(box.SizeY), Mathf.Abs(box.SizeZ));
                if (IsGroundSurfaceNode(node.Name) || IsGroundSlabBox(childGo.transform.rotation, Vector3.Scale(boxSize, scale), collisionParent.up))
                    childGo.AddComponent<FacilityGroundSurface>();
                var bc = childGo.AddComponent<BoxCollider>();
                // §7.21.2: accept negative size, use absolute value.
                bc.size = boxSize;
                bc.center = new Vector3(box.CenterX, box.CenterY, box.CenterZ);
                bc.isTrigger = box.Common.IsTrigger;
                if (!box.Common.Enabled) bc.enabled = false;
                authored++;
            }

            if (node.SphereCollider is { } sphere)
            {
                var childGo = new GameObject($"col_sphere_{node.Name}");
                childGo.transform.SetParent(collisionParent, false);
                childGo.transform.position = worldXform.GetColumn(3);
                childGo.transform.rotation = worldXform.rotation;
                childGo.transform.localScale = ExtractScale(worldXform);
                childGo.layer = CollisionLayer >= 0 ? CollisionLayer : 0;
                if (IsGroundSurfaceNode(node.Name))
                    childGo.AddComponent<FacilityGroundSurface>();
                var sc = childGo.AddComponent<SphereCollider>();
                sc.radius = sphere.Radius;
                sc.center = new Vector3(sphere.CenterX, sphere.CenterY, sphere.CenterZ);
                sc.isTrigger = sphere.Common.IsTrigger;
                if (!sphere.Common.Enabled) sc.enabled = false;
                authored++;
            }

            if (node.CapsuleCollider is { } capsule)
            {
                var childGo = new GameObject($"col_capsule_{node.Name}");
                childGo.transform.SetParent(collisionParent, false);
                childGo.transform.position = worldXform.GetColumn(3);
                childGo.transform.rotation = worldXform.rotation;
                childGo.transform.localScale = ExtractScale(worldXform);
                childGo.layer = CollisionLayer >= 0 ? CollisionLayer : 0;
                if (IsGroundSurfaceNode(node.Name))
                    childGo.AddComponent<FacilityGroundSurface>();
                var cc = childGo.AddComponent<CapsuleCollider>();
                cc.radius = capsule.Radius;
                // §7.21.2: height < 2*radius is valid (sphere-like capsule), don't clamp.
                cc.height = capsule.Height;
                cc.direction = capsule.Direction; // 0=X, 1=Y, 2=Z
                cc.center = new Vector3(capsule.CenterX, capsule.CenterY, capsule.CenterZ);
                cc.isTrigger = capsule.Common.IsTrigger;
                if (!capsule.Common.Enabled) cc.enabled = false;
                authored++;
            }

            // Recurse into children with this node's world transform.
            foreach (var child in node.Children)
                BuildNode(child, worldXform, collisionParent, isRoot: false, ref authored, ref fallback);
        }

        /// <summary>
        /// Extract scale from a TRS matrix by measuring column magnitudes.
        /// </summary>
        private static Vector3 ExtractScale(Matrix4x4 m)
        {
            return new Vector3(
                m.GetColumn(0).magnitude,
                m.GetColumn(1).magnitude,
                m.GetColumn(2).magnitude);
        }

        private static Mesh ConvertToUnityMesh(List<MeshData> meshes, string name)
        {
            if (meshes == null || meshes.Count == 0)
                return null;

            var allVerts = new List<Vector3>();
            var allTris = new List<int>();
            var vertOffset = 0;

            foreach (var md in meshes)
            {
                for (int i = 0; i < md.Positions.Length; i += 3)
                    allVerts.Add(new Vector3(md.Positions[i], md.Positions[i + 1], md.Positions[i + 2]));

                foreach (var sub in md.Submeshes)
                {
                    foreach (var idx in sub.Indices)
                        allTris.Add(idx + vertOffset);
                }
                vertOffset += md.VertexCount;
            }

            if (allVerts.Count == 0)
                return null;

            var mesh = new Mesh { name = name };
            mesh.indexFormat = allVerts.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(allVerts);
            mesh.SetTriangles(allTris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
