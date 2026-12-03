// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1774: a model object whose mesh a mod changed after the model was built (its mesh object, or the data of the same mesh) is seen as replaced: the
/// head hides the built copy by name and the render channel draws the mod's mesh. No install: a stand-in model with one object.
/// </summary>
[Collection("NativeWorld")]
public sealed class ModelMeshReplacedTests
{
    private static (Part Part, GameObject Root, MeshRenderer Ends) BuildPart()
    {
        var root = new GameObject("tank");
        var part = root.AddComponent<Part>();
        var model = new GameObject("model");
        model.transform.SetParent(root.transform);
        var ends = new GameObject("ends");
        ends.transform.SetParent(model.transform);
        var filter = ends.AddComponent<MeshFilter>();
        filter.sharedMesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right }, triangles = new[] { 0, 1, 2 } };
        var renderer = ends.AddComponent<MeshRenderer>();
        ModelObjectVisibility.RecordBuild(part, root);
        return (part, root, renderer);
    }

    [Fact]
    public void A_model_object_with_the_mesh_it_was_built_with_is_not_replaced()
    {
        var (part, _, renderer) = BuildPart();
        Assert.False(ModelObjectVisibility.MeshReplaced(renderer));
        Assert.DoesNotContain("ends", ModelObjectVisibility.HiddenNames(part));
    }

    [Fact]
    public void Rewriting_the_data_of_the_built_mesh_in_place_replaces_it()
    {
        var (part, _, renderer) = BuildPart();
        var mesh = renderer.gameObject.GetComponent<MeshFilter>().sharedMesh;
        mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right, Vector3.forward };
        Assert.True(ModelObjectVisibility.MeshReplaced(renderer));
        Assert.Contains("ends", ModelObjectVisibility.HiddenNames(part));
    }

    [Fact]
    public void Giving_the_object_another_mesh_replaces_it()
    {
        var (part, _, renderer) = BuildPart();
        renderer.gameObject.GetComponent<MeshFilter>().sharedMesh = new Mesh { vertices = new[] { Vector3.up }, triangles = new[] { 0, 0, 0 } };
        Assert.True(ModelObjectVisibility.MeshReplaced(renderer));
        Assert.Contains("ends", ModelObjectVisibility.HiddenNames(part));
    }

    [Fact]
    public void A_renderer_the_model_build_did_not_make_is_never_replaced()
    {
        var (_, root, _) = BuildPart();
        var own = new GameObject("own");
        own.transform.SetParent(root.transform);
        var renderer = own.AddComponent<MeshRenderer>();
        own.AddComponent<MeshFilter>().sharedMesh = new Mesh { vertices = new[] { Vector3.up }, triangles = new[] { 0, 0, 0 } };
        Assert.False(ModelObjectVisibility.MeshReplaced(renderer));
    }
}
