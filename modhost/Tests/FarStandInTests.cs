// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1818: the stand-in members the Ferram Aerospace Research mod calls and the stand-ins lacked: the static transform lookup of <c>Part</c> (the
/// geometry modules' rebuild coroutines) and the weight and mode of an animation key (the curve reader that builds the drag curves).
/// </summary>
[Collection("NativeWorld")]
public sealed class FarStandInTests
{
    [Fact]
    public void Part_find_heirarchy_transform_returns_the_object_itself_or_a_descendant_by_name()
    {
        var root = new GameObject("FarRoot").transform;
        var mid = new GameObject("FarMid").transform;
        mid.SetParent(root);
        var leaf = new GameObject("FarLeaf").transform;
        leaf.SetParent(mid);

        Assert.Same(root, Part.FindHeirarchyTransform(root, "FarRoot"));
        Assert.Same(leaf, Part.FindHeirarchyTransform(root, "FarLeaf"));
        Assert.Null(Part.FindHeirarchyTransform(root, "FarMissing"));
        Assert.Null(Part.FindHeirarchyTransform(null, "FarRoot"));
    }

    [Fact]
    public void The_save_upgrade_pipeline_is_found_by_the_reflection_lookup_the_control_surface_fix_makes_and_lists_no_steps()
    {
        // The lookup as the mod makes it: a static property "Pipeline" of the game's pipeline type, read with no instance, cast to the base type.
        var property = typeof(KSPUpgradePipeline).GetProperty("Pipeline",
            System.Reflection.BindingFlags.IgnoreCase | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.FlattenHierarchy);
        var pipeline = property?.GetValue(null) as SaveUpgradePipeline.SaveUpgradePipeline;

        Assert.NotNull(pipeline);
        Assert.Same(pipeline, property!.GetValue(null));
        Assert.Empty(pipeline!.upgradeScripts);
        Assert.Equal(0, pipeline.upgradeScripts.RemoveAll(script => script.Name == "ModuleControlSurface"));
    }

    [Fact]
    public void A_stand_in_mesh_is_readable_because_it_keeps_its_data()
    {
        var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right } };
        Assert.True(mesh.isReadable);
    }

    [Fact]
    public void Keyframe_carries_its_weights_and_weighted_mode_with_the_default_none()
    {
        const float eps = 1e-6f;
        var plain = new Keyframe(0.5f, 2f, 1f, -1f);
        Assert.True(Math.Abs(plain.inWeight) < eps);
        Assert.True(Math.Abs(plain.outWeight) < eps);
        Assert.Equal(WeightedMode.None, plain.weightedMode);

        var weighted = new Keyframe(0.5f, 2f, 1f, -1f, 0.25f, 0.75f) { weightedMode = WeightedMode.Both };
        Assert.True(Math.Abs(weighted.time - 0.5f) < eps);
        Assert.True(Math.Abs(weighted.value - 2f) < eps);
        Assert.True(Math.Abs(weighted.inTangent - 1f) < eps);
        Assert.True(Math.Abs(weighted.outTangent + 1f) < eps);
        Assert.True(Math.Abs(weighted.inWeight - 0.25f) < eps);
        Assert.True(Math.Abs(weighted.outWeight - 0.75f) < eps);
        Assert.Equal(WeightedMode.Both, weighted.weightedMode);
        Assert.Equal(3, (int)WeightedMode.Both);
    }

    /// <summary>A method whose parameter carries the engine's documentation attribute, as the corpus's overloads do.</summary>
    private static void OverloadWithDocsAttribute([UnityEngine.Internal.ExcludeFromDocs] int value) => _ = value;

    /// <summary>A native-container struct, marked as the collections' own marker names it.</summary>
    [Unity.Collections.LowLevel.Unsafe.NativeContainer]
    private struct MarkedContainer
    {
    }

    [Fact]
    public void Reading_the_attributes_of_members_with_the_engine_markers_does_not_throw()
    {
        // Plan 1831: FARAddonLoader.InitTask reads the attributes of every type in the mods. Each marker type the corpus names must exist in the
        // stand-in, or that read throws a TypeLoadException, no FAR addon loads, and FARAeroStress.StressTemplates stays empty (421 exceptions before).
        var method = typeof(FarStandInTests).GetMethod(nameof(OverloadWithDocsAttribute), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var found = System.Attribute.GetCustomAttributes(method.GetParameters()[0]);
        Assert.Single(found);
        Assert.IsType<UnityEngine.Internal.ExcludeFromDocsAttribute>(found[0]);

        var marked = System.Attribute.GetCustomAttributes(typeof(MarkedContainer));
        Assert.Single(marked);
        Assert.IsType<Unity.Collections.LowLevel.Unsafe.NativeContainerAttribute>(marked[0]);
    }

    [Fact]
    public void A_cubemap_stand_in_loads_and_keeps_its_square_size()
    {
        // Plan 1833: KSPTextureLoader's static constructor names UnityEngine.Cubemap (a typeof per texture kind), so the type must load or the
        // loader's type initializer throws on every use (10 exceptions per run before).
        var cube = new Cubemap(64, TextureFormat.RGBA32, false);
        Assert.Equal(64, cube.width);
        Assert.Equal(64, cube.height);
        Assert.True(typeof(Texture).IsAssignableFrom(typeof(Cubemap)));
    }
}
