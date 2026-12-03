// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1765: the stand-ins a mod's drawn objects are read through (no install): a primitive carries its shape, a mesh or line renderer is held
/// while it is enabled on an active object, and a line keeps the points set on it.
/// </summary>
[Collection("NativeWorld")]
public sealed class RenderObjectStandInTests
{
    [Fact]
    public void A_cylinder_primitive_is_one_unit_wide_and_two_units_tall_about_its_centre()
    {
        var mesh = PrimitiveMeshes.Build(PrimitiveType.Cylinder);
        var ys = mesh.vertices.Select(v => v.y).ToArray();
        var xs = mesh.vertices.Select(v => v.x).ToArray();
        Assert.InRange(ys.Max() - ys.Min(), 1.999, 2.001);
        Assert.InRange(xs.Max() - xs.Min(), 0.999, 1.001);
        Assert.InRange(ys.Max() + ys.Min(), -0.001, 0.001);
        Assert.True(mesh.triangles.Length > 0 && mesh.triangles.Length % 3 == 0);
        Assert.All(mesh.triangles, i => Assert.InRange(i, 0, mesh.vertices.Length - 1));
    }

    [Fact]
    public void A_cube_primitive_is_one_unit_on_each_side()
    {
        var mesh = PrimitiveMeshes.Build(PrimitiveType.Cube);
        Assert.Equal(24, mesh.vertices.Length);
        Assert.Equal(36, mesh.triangles.Length);
        Assert.InRange(mesh.vertices.Max(v => v.x) - mesh.vertices.Min(v => v.x), 0.999, 1.001);
    }

    [Fact]
    public void A_cylinder_primitive_wraps_its_texture_once_around_and_once_along_its_height()
    {
        // Plan 1773: a cable's texture tiles along its length (v) and once around its side (u). The side is a bottom and a top vertex for each of
        // 17 rings (16 segments and the seam), so its first 34 vertices carry the wrap.
        var mesh = PrimitiveMeshes.Build(PrimitiveType.Cylinder);
        Assert.Equal(mesh.vertices.Length, mesh.uv.Length);
        var side = mesh.uv.Take(2 * 17).ToArray();
        Assert.Equal(new Vector2(0f, 0f), side[0]);
        Assert.Equal(new Vector2(0f, 1f), side[1]);
        Assert.Equal(new Vector2(1f, 0f), side[2 * 16]);
        Assert.InRange(side.Max(u => u.x), 0.999f, 1.001f);
        Assert.InRange(side.Max(u => u.y), 0.999f, 1.001f);
    }

    [Fact]
    public void A_mesh_renderer_is_held_while_its_object_is_active_and_not_once_it_is_set_off()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        var renderer = go.GetComponent<MeshRenderer>();
        Assert.True(Held(renderer));
        go.SetActive(false);
        Assert.False(Held(renderer));
        go.SetActive(true);
        renderer.enabled = false;
        Assert.False(Held(renderer));
    }

    [Fact]
    public void A_line_renderer_keeps_the_points_set_on_it_and_grows_with_its_count()
    {
        var go = new GameObject("line");
        var line = go.AddComponent<LineRenderer>();
        line.positionCount = 3;
        line.SetPosition(1, new Vector3(1f, 2f, 3f));
        Assert.Equal(3, line.PeriapsisPoints.Count);
        Assert.Equal(2f, line.PeriapsisPoints[1].y);
        Assert.Equal(0f, line.PeriapsisPoints[2].z);
        Assert.True(Held(line));
    }

    private static bool Held(Renderer renderer)
    {
        var list = new List<Renderer>();
        Renderer.PeriapsisHolding(list);
        return list.Any(r => ReferenceEquals(r, renderer));
    }

    /// <summary>
    /// Plan 1780: a mod's <c>renderer.material</c> writes (Procedural Parts sets its sides' and ends' textures that way) land on the instance, and that
    /// instance is what the renderer draws with. Until the mod makes one, the shared material is in use; reading it makes none.
    /// </summary>
    [Fact]
    public void The_material_in_use_is_the_instance_a_mod_wrote_on_and_the_shared_one_until_then()
    {
        var go = new GameObject("sides");
        var renderer = go.AddComponent<MeshRenderer>();
        var shared = new Material(Shader.Find("test")) { name = "sides" };
        renderer.sharedMaterial = shared;
        Assert.Same(shared, renderer.PeriapsisMaterialInUse);
        Assert.Null(shared.mainTexture);
        renderer.material.mainTexture = new Texture2D(1, 1) { name = "ProceduralParts/Parts/sides" };
        Assert.Null(shared.mainTexture); // the shared material keeps its own
        Assert.Equal("ProceduralParts/Parts/sides", renderer.PeriapsisMaterialInUse.mainTexture?.name);
    }

    /// <summary>
    /// Plan 1780: an unset <c>_Color</c> reads white (the default a shader declares for it), so a model material whose colour was never set is drawn in its
    /// texture's colours, not black. Any other unset colour still reads black.
    /// </summary>
    [Fact]
    public void An_unset_main_colour_reads_white_and_any_other_unset_colour_reads_black()
    {
        var material = new Material(Shader.Find("test"));
        Assert.InRange(material.color.r, 0.999f, 1.001f);
        Assert.InRange(material.color.a, 0.999f, 1.001f);
        Assert.InRange(material.GetColor("_Emission").r, -0.001f, 0.001f);
        material.color = new Color(0.2f, 0.3f, 0.4f, 1f);
        Assert.InRange(material.color.r, 0.1999f, 0.2001f);
    }
}
