// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>
/// What collision a facility node gives and which of it is ground (plans 042, 042b, 069, 263). Moved out of the Unity head's
/// <c>FacilityCollisionBuilder</c> so every head builds the same collider set: the Unity builder and the engine-free collision
/// world (<c>sim/Collision</c>) both call it, so neither can drift from the other.
/// </summary>
/// <remarks>
/// <para>Per node, in this order: the authored collision meshes (<see cref="MeshData.IsCollision"/>, tag 25 in <c>.mu</c>); if
/// there are none and the node carries a mesh-collider component, the node's visual meshes; then the primitive colliders the
/// scene authored on the node (box, sphere, capsule). A visual mesh without authored collision gives nothing: producing
/// colliders from fx flares and occlusion proxies was wrong (plan 042).</para>
/// <para>Ground is decided once, here, from the node (plan 042b): a name family (<c>ground</c>, <c>crawlerway</c>, <c>filler</c>
/// and the runway's slab meshes) or, for a box, a paved-slab shape (plan 069). Ground is the surface hold's job; facility
/// contact is for what a craft can hit sideways.</para>
/// </remarks>
public static class FacilityCollisionClassification
{
    /// <summary>A paved slab box is at most this thick (plan 069).</summary>
    public const float GroundSlabMaxThicknessMetres = 1f;

    /// <summary>A paved slab box has at least this footprint (plan 069).</summary>
    public const float GroundSlabMinFootprintSquareMetres = 1000f;

    /// <summary>A box whose thinnest axis is within this of the facility's up counts as flat (cosine of 1.15 degrees).</summary>
    public const float GroundSlabMinAxisDotUp = 0.9998f;

    /// <summary>
    /// The collision a node gives: authored collision meshes (or the mesh-collider node's visual meshes) and the primitive
    /// colliders. <see cref="GroundByName"/> is the name test for every kind; a box also gets the shape test
    /// (<see cref="IsGroundSlabBox"/>) from the caller, which knows the box's pose.
    /// </summary>
    public sealed record NodeCollision(
        IReadOnlyList<MeshData> Meshes,
        SceneBoxCollider? Box,
        SceneSphereCollider? Sphere,
        SceneCapsuleCollider? Capsule,
        bool GroundByName)
    {
        /// <summary>One collider per mesh group and per primitive: what the Unity builder counted as "authored".</summary>
        public int ColliderCount => (Meshes.Count > 0 ? 1 : 0) + (Box is null ? 0 : 1) + (Sphere is null ? 0 : 1) + (Capsule is null ? 0 : 1);
    }

    /// <summary>Classifies one node (not its children).</summary>
    public static NodeCollision Classify(ObjectNode node, string? facilityName = null)
    {
        var meshes = new List<MeshData>();
        foreach (var mesh in node.Meshes)
        {
            if (mesh.IsCollision)
                meshes.Add(mesh);
        }

        // Plan 584: the level-2 runway's drawn side slope (its 190 m wide <c>groundPlane</c>, from the strip's height down to -25 m, as the level-3 strip's slab meshes carry it) has no
        // mesh collider of its own in the install (the level-2 strip's collision names a mesh the extractor does not read), so a wheel rolling off the paving met a 1 m drop where the
        // drawn surface slopes. The drawn slope is the collider, only on that building.
        if (meshes.Count == 0 && facilityName == "Runway" && node.Name == "groundPlane" && node.Meshes.Count > 0)
            meshes.AddRange(node.Meshes);

        // No authored collision mesh, but the node's own scene object carried a mesh collider (the assembly building's main
        // body): its rendered mesh is the collider.
        if (meshes.Count == 0 && node.HasMeshCollider && node.Meshes.Count > 0)
            meshes.AddRange(node.Meshes);

        return new NodeCollision(meshes, node.BoxCollider, node.SphereCollider, node.CapsuleCollider, IsGroundSurfaceNode(node.Name));
    }

    /// <summary>
    /// Whether an authored collision node is a ground plane. Deliberately narrow: only nodes that <em>are</em> ground, not
    /// everything sitting on it. <c>ramp</c>, <c>shoulder</c>, <c>pad</c> and <c>launch</c> are NOT ground, because excluding
    /// them made the pad's own structures non-collidable (plan 042b). Plan 069 adds the runway's slab meshes
    /// (<c>End09_Mesh</c>, <c>End27_Mesh</c>, <c>Section1_Mesh</c>..<c>Section4_Mesh</c>) and the flat ground fillers
    /// (<c>*filler*</c>, every one 100 % up-facing). The runway's lights and every building stay obstacles.
    /// </summary>
    public static bool IsGroundSurfaceNode(string? nodeName)
    {
        if (string.IsNullOrEmpty(nodeName))
            return false;
        var n = nodeName.ToLowerInvariant();
        return n.Contains("ground") || n.Contains("grounds") || n.Contains("crawlerway")
            || n.Contains("filler") || IsRunwaySlabNode(n);
    }

    /// <summary>
    /// A runway slab node (lower case): level 3 <c>end09_mesh</c>, <c>end27_mesh</c>, <c>section&lt;N&gt;_mesh</c>; level 2 <c>runway&lt;N&gt;</c> with its
    /// <c>grass_dirt_transition</c> and <c>transition</c> skirts; level 1 <c>runway_lev1_v2</c>. Plan 584: levels 1 and 2 were not listed, so their whole strip
    /// was an obstacle (a craft driving off its edge met a roof, not ground, and the wheels lost their support).
    /// </summary>
    public static bool IsRunwaySlabNode(string lower) => Regex.IsMatch(lower, @"^((end\d\d|section\d+)_mesh|runway\d+|runway_lev\d+_v\d+|grass_dirt_transition|transition|runway_collider)$");

    /// <summary>
    /// Plan 069: a box primitive that is a paved slab, by shape: its thinnest side is within a degree of the facility's up, at
    /// most <see cref="GroundSlabMaxThicknessMetres"/> thick, and its footprint at least
    /// <see cref="GroundSlabMinFootprintSquareMetres"/>. The census found exactly one of 147 site boxes that qualifies, the
    /// runway's 0.5 m x 33,542 m^2 slab; the next largest footprint is under 200 m^2.
    /// </summary>
    /// <param name="rotation">The box's world rotation.</param>
    /// <param name="scaledSize">The box size after scale, along the box's own axes.</param>
    /// <param name="up">The facility's up in the same frame as <paramref name="rotation"/>: the site is tilted to the body's
    /// surface, so a world up axis is not it.</param>
    public static bool IsGroundSlabBox(SceneQuaternion rotation, (float X, float Y, float Z) scaledSize, (float X, float Y, float Z) up)
    {
        var axes = new[]
        {
            TransformCompose.Rotate(rotation, (1f, 0f, 0f)),
            TransformCompose.Rotate(rotation, (0f, 1f, 0f)),
            TransformCompose.Rotate(rotation, (0f, 0f, 1f)),
        };
        var size = new[] { scaledSize.X, scaledSize.Y, scaledSize.Z };
        float DotUp((float X, float Y, float Z) a) => a.X * up.X + a.Y * up.Y + a.Z * up.Z;
        var k = 0;
        for (var i = 1; i < 3; i++)
        {
            if (Math.Abs(DotUp(axes[i])) > Math.Abs(DotUp(axes[k])))
                k = i;
        }
        if (Math.Abs(DotUp(axes[k])) < GroundSlabMinAxisDotUp || size[k] > GroundSlabMaxThicknessMetres)
            return false;
        var footprint = 1f;
        for (var i = 0; i < 3; i++)
        {
            if (i != k)
                footprint *= size[i];
        }
        return footprint >= GroundSlabMinFootprintSquareMetres;
    }
}
