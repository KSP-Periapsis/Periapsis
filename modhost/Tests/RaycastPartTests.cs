// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2119 (slice 3): a ray meets the shapes a part's colliders hold (box, sphere, capsule, mesh), the layer mask and the nearest hit are honoured, the world
/// bounds of a collider and a renderer are real, and a stand-in camera makes the ray through a screen point. These are what KIS's hover, reach test and
/// placement pointer ask of a part; the host's own part list and the head's camera are checked in the harness.
/// </summary>
[Collection("NativeWorld")]
public sealed class RaycastPartTests
{
    private static GameObject Box(Vector3 at, Vector3 size, int layer = 0, Quaternion? turn = null)
    {
        var go = new GameObject("box") { layer = layer };
        go.transform.position = at;
        go.transform.rotation = turn ?? Quaternion.identity;
        var box = go.AddComponent<BoxCollider>();
        box.size = size;
        return go;
    }

    private static Ray Ahead(Vector3 from) => new Ray(from, Vector3.forward);

    [Fact]
    public void A_ray_meets_the_near_face_of_a_box_at_its_distance_with_that_face_s_normal()
    {
        var go = Box(new Vector3(0f, 0f, 10f), new Vector3(2f, 2f, 4f));
        Assert.True(go.GetComponent<BoxCollider>().Raycast(Ahead(Vector3.zero), out var hit, 100f));
        Assert.Equal(8f, hit.distance, 3);
        Assert.Equal(8f, hit.point.z, 3);
        Assert.Equal(-1f, hit.normal.z, 3);
    }

    [Fact]
    public void A_ray_beside_a_box_or_past_its_reach_or_from_inside_it_or_facing_away_misses()
    {
        var go = Box(new Vector3(0f, 0f, 10f), new Vector3(2f, 2f, 4f));
        var collider = go.GetComponent<BoxCollider>();
        Assert.False(collider.Raycast(new Ray(new Vector3(3f, 0f, 0f), Vector3.forward), out _, 100f));
        Assert.False(collider.Raycast(Ahead(Vector3.zero), out _, 5f));
        Assert.False(collider.Raycast(Ahead(new Vector3(0f, 0f, 10f)), out _, 100f));
        Assert.False(collider.Raycast(new Ray(Vector3.zero, Vector3.back), out _, 100f));
    }

    [Fact]
    public void A_turned_box_is_hit_where_its_turned_face_is()
    {
        // A box 1 wide by 10 long, turned a quarter about the up axis: its long side lies across the view.
        var go = Box(new Vector3(0f, 0f, 10f), new Vector3(1f, 2f, 10f), turn: Quaternion.Euler(0f, 90f, 0f));
        Assert.True(go.GetComponent<BoxCollider>().Raycast(new Ray(new Vector3(4f, 0f, 0f), Vector3.forward), out var across, 100f));
        Assert.Equal(9.5f, across.distance, 3);
        Assert.False(go.GetComponent<BoxCollider>().Raycast(new Ray(new Vector3(6f, 0f, 0f), Vector3.forward), out _, 100f));
    }

    [Fact]
    public void A_sphere_and_a_capsule_are_hit_on_their_curved_faces()
    {
        var sphereObject = new GameObject("sphere");
        sphereObject.transform.position = new Vector3(0f, 0f, 10f);
        sphereObject.AddComponent<SphereCollider>().radius = 2f;
        Assert.True(sphereObject.GetComponent<SphereCollider>().Raycast(Ahead(Vector3.zero), out var s, 100f));
        Assert.Equal(8f, s.distance, 3);
        Assert.False(sphereObject.GetComponent<SphereCollider>().Raycast(new Ray(new Vector3(2.5f, 0f, 0f), Vector3.forward), out _, 100f));

        var capsuleObject = new GameObject("capsule");
        capsuleObject.transform.position = new Vector3(0f, 0f, 10f);
        var capsule = capsuleObject.AddComponent<CapsuleCollider>();
        capsule.radius = 1f;
        capsule.height = 6f;
        capsule.direction = 1;
        // Across the middle: the side. Above the middle by 2.5: still the round end. Beyond the end (3.5): none.
        Assert.True(capsule.Raycast(Ahead(Vector3.zero), out var side, 100f));
        Assert.Equal(9f, side.distance, 3);
        Assert.True(capsule.Raycast(Ahead(new Vector3(0f, 2.5f, 0f)), out var cap, 100f));
        Assert.True(cap.distance > 9f && cap.distance < 10.5f);
        Assert.False(capsule.Raycast(Ahead(new Vector3(0f, 3.5f, 0f)), out _, 100f));
    }

    [Fact]
    public void A_mesh_collider_is_hit_on_its_triangles_and_missed_between_them()
    {
        var go = new GameObject("mesh");
        go.transform.position = new Vector3(0f, 0f, 10f);
        // One triangle facing the origin, in the plane z = 0 of the object.
        var mesh = new Mesh
        {
            vertices = new[] { new Vector3(-1f, -1f, 0f), new Vector3(1f, -1f, 0f), new Vector3(0f, 1f, 0f) },
            triangles = new[] { 0, 1, 2 },
        };
        go.AddComponent<MeshCollider>().sharedMesh = mesh;
        var collider = go.GetComponent<MeshCollider>();
        Assert.True(collider.Raycast(Ahead(new Vector3(0f, 0f, 0f)), out var hit, 100f));
        Assert.Equal(10f, hit.distance, 3);
        Assert.False(collider.Raycast(Ahead(new Vector3(0.9f, 0.9f, 0f)), out _, 100f));
    }

    [Fact]
    public void A_collider_that_is_off_or_a_trigger_or_on_an_inactive_object_is_not_hit()
    {
        var go = Box(new Vector3(0f, 0f, 10f), Vector3.one * 2f);
        var collider = go.GetComponent<BoxCollider>();
        collider.enabled = false;
        Assert.False(collider.Raycast(Ahead(Vector3.zero), out _, 100f));
        collider.enabled = true;
        collider.isTrigger = true;
        Assert.False(collider.Raycast(Ahead(Vector3.zero), out _, 100f));
        collider.isTrigger = false;
        go.SetActive(false);
        Assert.False(collider.Raycast(Ahead(Vector3.zero), out _, 100f));
    }

    [Fact]
    public void The_world_bounds_of_a_turned_box_round_the_whole_box_and_the_closest_point_is_on_them()
    {
        var go = Box(new Vector3(5f, 0f, 0f), new Vector3(2f, 2f, 10f), turn: Quaternion.Euler(0f, 90f, 0f));
        var collider = go.GetComponent<BoxCollider>();
        var bounds = collider.bounds;
        // Turned a quarter, the 10 long side runs along x: x from 0 to 10, z from -1 to 1.
        Assert.Equal(5f, bounds.center.x, 3);
        Assert.Equal(10f, bounds.size.x, 3);
        Assert.Equal(2f, bounds.size.z, 3);
        var closest = collider.ClosestPointOnBounds(new Vector3(5f, 0f, 20f));
        Assert.Equal(1f, closest.z, 3);
        Assert.Equal(5f, closest.x, 3);
    }

    [Fact]
    public void A_renderer_s_bounds_are_its_mesh_carried_by_the_object_and_a_meshless_one_is_a_point()
    {
        var go = new GameObject("icon");
        go.transform.position = new Vector3(0f, 4f, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = new Mesh
        {
            vertices = new[] { new Vector3(-1f, 0f, -2f), new Vector3(1f, 0f, 2f), new Vector3(0f, 1f, 0f) },
            triangles = new[] { 0, 1, 2 },
        };
        var renderer = go.AddComponent<MeshRenderer>();
        Assert.Equal(2f, renderer.bounds.size.x, 3);
        Assert.Equal(4f, renderer.bounds.size.z, 3);
        Assert.Equal(4.5f, renderer.bounds.center.y, 3);
        Assert.True(renderer.bounds.IntersectRay(new Ray(new Vector3(0f, 4.5f, -10f), Vector3.forward), out var distance));
        Assert.Equal(8f, distance, 3);

        var bare = new GameObject("bare");
        bare.transform.position = new Vector3(1f, 2f, 3f);
        Assert.Equal(0f, bare.AddComponent<MeshRenderer>().bounds.size.magnitude, 3);
    }

    [Fact]
    public void Physics_raycast_takes_the_nearest_of_the_ground_and_the_parts_and_honours_the_layer_mask()
    {
        var near = Box(new Vector3(0f, 0f, 6f), Vector3.one * 2f);
        var far = Box(new Vector3(0f, 0f, 12f), Vector3.one * 2f);
        var other = Box(new Vector3(0f, 0f, 3f), Vector3.one * 2f, layer: 9);
        var all = new[] { far.GetComponent<BoxCollider>(), other.GetComponent<BoxCollider>(), near.GetComponent<BoxCollider>() };
        var was = Physics.PeriapsisColliders;
        try
        {
            Physics.PeriapsisColliders = () => all;
            Assert.True(Physics.Raycast(Vector3.zero, Vector3.forward, out var hit, 100f, 1));
            Assert.Same(near.GetComponent<BoxCollider>(), hit.collider);
            Assert.Equal(5f, hit.distance, 3);
            Assert.True(Physics.Raycast(Vector3.zero, Vector3.forward, out var onNine, 100f, 1 << 9));
            Assert.Same(other.GetComponent<BoxCollider>(), onNine.collider);
            Assert.False(Physics.Raycast(Vector3.zero, Vector3.forward, out _, 100f, 1 << 4));

            var every = Physics.RaycastAll(new Ray(Vector3.zero, Vector3.forward), 100f, -1);
            Assert.Equal(3, every.Length);
            Assert.True(every[0].distance < every[1].distance && every[1].distance < every[2].distance);
            Assert.Same(other.GetComponent<BoxCollider>(), every[0].collider);

            // Out of reach: the far box is past the maximum distance.
            Assert.Equal(2, Physics.RaycastAll(new Ray(Vector3.zero, Vector3.forward), 8f, -1).Length);
        }
        finally
        {
            Physics.PeriapsisColliders = was;
        }
    }

    [Fact]
    public void Without_the_hook_no_part_is_hit()
    {
        var go = Box(new Vector3(0f, 0f, 6f), Vector3.one * 2f);
        var was = Physics.PeriapsisColliders;
        try
        {
            Physics.PeriapsisColliders = null;
            Assert.False(Physics.Raycast(Vector3.zero, Vector3.forward, out _, 100f, -1));
        }
        finally
        {
            Physics.PeriapsisColliders = was;
        }
        Assert.NotNull(go);
    }

    [Fact]
    public void A_camera_makes_the_ray_through_the_screen_centre_along_its_view_and_the_edge_leans_by_the_field_of_view()
    {
        var was = Screen.PeriapsisSize;
        try
        {
            Screen.PeriapsisSize = () => (1000, 1000);
            var go = new GameObject("camera");
            var camera = go.AddComponent<UnityEngine.Camera>();
            camera.fieldOfView = 90f;
            go.transform.position = new Vector3(1f, 2f, 3f);
            go.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            var centre = camera.ScreenPointToRay(new Vector3(500f, 500f, 0f));
            Assert.Equal(1f, centre.direction.x, 3);
            Assert.Equal(2f, centre.origin.y, 3);
            // The top edge of a 90 degree view leans 45 degrees up.
            var top = camera.ScreenPointToRay(new Vector3(500f, 1000f, 0f));
            Assert.Equal(top.direction.x, top.direction.y, 2);
        }
        finally
        {
            Screen.PeriapsisSize = was;
        }
    }
}
