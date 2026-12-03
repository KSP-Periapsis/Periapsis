// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1879: the sun's body load ("Failed to load Body: Squad/Sun"). Kopernicus's template loader clones the template body's object and reads its
/// <c>PSystemBody</c> component, and its PostApply names the terrain's mods and surface materials and the body-transform mod. Each of these was a
/// stand-in gap: a plain-class body node (no component to clone), a missing type and missing members (the whole method failed to compile).
/// </summary>
[Collection("NativeWorld")]
public sealed class KopernicusSunBodyTests
{
    /// <summary>Plan 1893: the Sun's scaled object carries a renderer whose material names the Sun's stock shader, so Kopernicus's material loader finds one.</summary>
    [Fact]
    public void Sun_scaled_version_has_a_renderer_whose_material_names_the_stock_shader()
    {
        var system = StockSystemPrefab.Build(new[] { ("Sun", (string?)null) }, _ => null!);

        var material = system.rootBody.scaledVersion.GetComponent<MeshRenderer>().sharedMaterial;
        Assert.Equal("Emissive Multi Ramp Sunspots", material.shader.name);
    }

    /// <summary>
    /// Plan 1895: <c>GameObject.GetComponents(Type)</c> was a neutral stub (a null array), so Kopernicus's <c>GameObjectWalk</c> threw on the Sun's
    /// scaled object. The Sun's scaled object lists its components and the ones of a given type, never a null array.
    /// </summary>
    [Fact]
    public void Sun_scaled_version_lists_its_components_by_type_and_never_as_null()
    {
        var system = StockSystemPrefab.Build(new[] { ("Sun", (string?)null) }, _ => null!);
        var scaled = system.rootBody.scaledVersion;

        var all = scaled.GetComponents(typeof(Component));
        Assert.NotNull(all);
        Assert.Contains(scaled.GetComponent<MeshFilter>(), all);
        Assert.Single(scaled.GetComponents(typeof(MeshRenderer)));
    }

    /// <summary>
    /// Plan 1899: <c>Templates</c>'s static constructor takes the "Jool" node's scaled mesh as the reference geosphere (<c>ReferenceGeosphere</c>, from the
    /// IL). It was null, so <c>ComputeScaledSpaceMesh</c> failed in <c>CopyMesh</c>. Every scaled object carries a unit-radius sphere mesh with vertices
    /// and texture coordinates, so the reference is a mesh that <c>CopyMesh</c> can read.
    /// </summary>
    [Fact]
    public void Scaled_version_carries_a_unit_geosphere_the_reference_copy_can_read()
    {
        var system = StockSystemPrefab.Build(new[] { ("Jool", (string?)null) }, _ => null!);

        var mesh = system.rootBody.scaledVersion.GetComponent<MeshFilter>().sharedMesh;
        Assert.NotNull(mesh);
        Assert.NotEmpty(mesh.vertices);
        Assert.Equal(mesh.vertices.Length, mesh.uv.Length);
        foreach (var v in mesh.vertices)
            Assert.True(System.Math.Abs(v.magnitude - 1f) < 1e-4f, "vertex radius " + v.magnitude);
    }

    [Fact]
    public void Template_clone_of_a_body_node_reads_back_its_body_node()
    {
        var root = new GameObject("p1879-sun").AddComponent<PSystemBody>();
        root.celestialBody = new GameObject("p1879-sun-body").AddComponent<CelestialBody>();

        var copy = UnityEngine.Object.Instantiate(root.gameObject, null, true);

        Assert.NotNull(copy.GetComponent<PSystemBody>());
        Assert.Same(root.celestialBody, copy.GetComponent<PSystemBody>().celestialBody);
    }

    [Fact]
    public void Terrain_has_the_mod_and_material_members_the_template_loader_names()
    {
        var pqs = new GameObject("p1879-pqs").AddComponent<PQS>();

        Assert.NotNull(pqs.mods);
        Assert.Empty(pqs.mods);
        Assert.Null(pqs.PQSModCBTransform);
        Assert.Null(pqs.surfaceMaterial);
    }

    [Fact]
    public void Body_has_the_progress_tree_and_adjective_name_the_body_loader_writes()
    {
        var body = new GameObject("p1879-body").AddComponent<CelestialBody>();

        Assert.Equal("", body.bodyAdjectiveDisplayName);
        Assert.Null(body.progressTree);
    }

    [Fact]
    public void Body_progress_tree_is_made_for_a_body()
    {
        // Plan 1879: Kopernicus's properties loader makes the subtree of the body it loads (the constructor it binds).
        var body = new GameObject("p1879-tree-body").AddComponent<CelestialBody>();
        Assert.Same(body, new KSPAchievements.CelestialBodySubtree(body).Body);
    }

    [Fact]
    public void Body_transform_mod_has_its_fades_as_defaults()
    {
        var mod = new PQSMod_CelestialBodyTransform();

        Assert.NotNull(mod.planetFade);
        Assert.NotNull(mod.secondaryFades);
        Assert.Empty(mod.secondaryFades);
    }
}
