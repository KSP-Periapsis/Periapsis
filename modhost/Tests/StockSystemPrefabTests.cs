// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1845: the stand-in stock system prefab. The tree, the order it is built in and the members Kopernicus's Injector and Templates read
/// (rootBody, children, celestialBody.bodyName through a Utility.FindBody-shaped walk, scaledVersion's MeshFilter) are tested here, not the install.
/// </summary>
[Collection("NativeWorld")]
public class StockSystemPrefabTests
{
    private static CelestialBody BodyNamed(string name)
    {
        var body = new GameObject("p1845-" + name).AddComponent<CelestialBody>();
        body.bodyName = name;
        return body;
    }

    /// <summary>The stock lookup of Kopernicus's Utility.FindBody: depth-first over children, matched on celestialBody.bodyName.</summary>
    private static PSystemBody? FindBody(PSystemBody body, string name)
    {
        if (body.celestialBody.bodyName == name)
            return body;
        foreach (var child in body.children)
        {
            var found = FindBody(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    [Fact]
    public void OrderForTree_PutsRootFirstAndEachBodyAfterItsParent()
    {
        var catalogue = new (string, string?)[]
        {
            ("Moho", "Sun"), ("Kerbin", "Sun"), ("Mun", "Kerbin"), ("Sun", null), ("Minmus", "Kerbin"),
        };

        var order = StockSystemPrefab.OrderForTree(catalogue);

        Assert.Equal("Sun", order[0].Name);
        Assert.Equal(catalogue.Length, order.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, parent) in order)
        {
            if (parent is not null)
                Assert.Contains(parent, seen);
            seen.Add(name);
        }
    }

    [Fact]
    public void OrderForTree_BodyWithUnknownParentHangsUnderTheRoot()
    {
        var order = StockSystemPrefab.OrderForTree(new (string, string?)[] { ("Sun", null), ("Moon", "NotListed") });

        Assert.Equal(new[] { "Sun", "Moon" }, order.Select(b => b.Name).ToArray());
        Assert.Null(order[1].Parent);
    }

    [Fact]
    public void Build_TreeHoldsEveryBodyUnderTheRootAndFindsJoolForTheTemplates()
    {
        var order = StockSystemPrefab.OrderForTree(new (string, string?)[]
        {
            ("Sun", null), ("Kerbin", "Sun"), ("Mun", "Kerbin"), ("Jool", "Sun"), ("Laythe", "Jool"),
        });
        var bodies = new Dictionary<string, CelestialBody>(StringComparer.Ordinal);

        var system = StockSystemPrefab.Build(order, name => bodies.TryGetValue(name, out var b) ? b : bodies[name] = BodyNamed(name));

        var root = system.rootBody;
        Assert.Equal("Sun", root.celestialBody.bodyName);
        Assert.Equal(2, root.children.Count);
        var jool = FindBody(root, "Jool");
        Assert.NotNull(jool);
        Assert.Equal("Laythe", jool!.children.Single().celestialBody.bodyName);
        Assert.Equal("Mun", FindBody(root, "Mun")!.celestialBody.bodyName);
        Assert.Null(FindBody(root, "Eeloo"));
    }

    [Fact]
    public void Build_EachBodyCarriesItsScaledObjectWithAMeshFilterAndAStandInSurface()
    {
        var order = StockSystemPrefab.OrderForTree(new (string, string?)[] { ("Sun", null), ("Jool", "Sun") });
        var bodies = new Dictionary<string, CelestialBody>(StringComparer.Ordinal);

        var system = StockSystemPrefab.Build(order, name => bodies.TryGetValue(name, out var b) ? b : bodies[name] = BodyNamed(name));

        var jool = FindBody(system.rootBody, "Jool")!;
        Assert.NotNull(jool.scaledVersion);
        Assert.NotNull(jool.scaledVersion!.GetComponent<MeshFilter>());
        // Plan 1899: a planet has a stand-in surface (named for the body, with its surface material); the Sun has none (as stock).
        Assert.NotNull(jool.pqsVersion);
        Assert.NotNull(jool.pqsVersion!.surfaceMaterial);
        Assert.Null(FindBody(system.rootBody, "Sun")!.pqsVersion);
        Assert.Null(jool.orbitDriver);
    }

    [Fact]
    public void Build_BodyTreeFollowsTheOrderGivenWithTheStandInIndex()
    {
        var order = StockSystemPrefab.OrderForTree(new (string, string?)[] { ("Sun", null), ("Kerbin", "Sun") });
        var bodies = new Dictionary<string, CelestialBody>(StringComparer.Ordinal);

        var system = StockSystemPrefab.Build(order, name => bodies.TryGetValue(name, out var b) ? b : bodies[name] = BodyNamed(name));

        var kerbin = FindBody(system.rootBody, "Kerbin")!;
        Assert.Same(bodies["Kerbin"], kerbin.celestialBody);
        Assert.Equal(bodies["Kerbin"].flightGlobalsIndex, kerbin.flightGlobalsIndex);
    }

    [Fact]
    public void Body_node_is_a_component_on_an_object_named_after_its_body()
    {
        // Plan 1879: Kopernicus's template loader reads the body's gameObject and GetComponent<PSystemBody>() on it; a plain class had neither.
        var order = StockSystemPrefab.OrderForTree(new (string, string?)[] { ("Sun", null), ("Kerbin", "Sun") });
        var bodies = new Dictionary<string, CelestialBody>(StringComparer.Ordinal);
        var system = StockSystemPrefab.Build(order, name => bodies.TryGetValue(name, out var b) ? b : bodies[name] = BodyNamed(name));

        var kerbin = FindBody(system.rootBody, "Kerbin")!;
        Assert.NotNull(kerbin.gameObject);
        Assert.Equal("Kerbin", kerbin.gameObject.name);
        Assert.Same(kerbin, kerbin.gameObject.GetComponent<PSystemBody>());
    }

    [Fact]
    public void Cloned_body_object_carries_a_body_node_with_a_body_of_its_own()
    {
        // Plan 1879: the template loader's copy (Object.Instantiate of the body's object, then GetComponent<PSystemBody>) is the node the sun's PostApply reads.
        // Plan 1904: the body is a child of the node, so the copy's body is a copy of it and not the template's (Nissee and Thatmo renamed Moho through it).
        var order = StockSystemPrefab.OrderForTree(new (string, string?)[] { ("Sun", null), ("Kerbin", "Sun") });
        var bodies = new Dictionary<string, CelestialBody>(StringComparer.Ordinal);
        var system = StockSystemPrefab.Build(order, name => bodies.TryGetValue(name, out var b) ? b : bodies[name] = BodyNamed(name));
        var kerbin = FindBody(system.rootBody, "Kerbin")!;

        var copy = UnityEngine.Object.Instantiate(kerbin.gameObject);
        var copied = copy.GetComponent<PSystemBody>();

        Assert.NotNull(copied);
        Assert.NotSame(kerbin, copied);
        Assert.NotNull(copied.celestialBody);
        Assert.NotSame(bodies["Kerbin"], copied.celestialBody);
        Assert.NotNull(copied.scaledVersion);
    }

    [Fact]
    public void MakeStockCameras_NamesEachStockCameraOnceEvenWhenCalledTwice()
    {
        StockSystemPrefab.MakeStockCameras();
        StockSystemPrefab.MakeStockCameras();

        foreach (var name in new[] { "Camera 00", "Camera 01", "Camera ScaledSpace", "Landscape Camera" })
            Assert.Single(Array.FindAll(Camera.allCameras, c => c.name == name));
    }

    /// <summary>
    /// Plan 1921: the stock cameras are kept across scene changes (the original keeps them from the loading screen on). Not kept, the host's scene
    /// change destroyed "Camera ScaledSpace" in the ascent run, and Kopernicus's ShadowMan threw on its null the next time it set up.
    /// </summary>
    [Fact]
    public void MakeStockCameras_marks_each_camera_kept_across_scenes()
    {
        StockSystemPrefab.MakeStockCameras();

        foreach (var name in new[] { "Camera ScaledSpace", "Camera 01" })
        {
            var camera = Array.Find(Camera.allCameras, c => c.name == name);
            Assert.NotNull(camera);
            Assert.True(camera!.gameObject.PeriapsisKeptAcrossScenes);
        }
    }

    /// <summary>
    /// Plan 1916: the Jool template's scaled object carries four behaviours (Kopernicus's gas-giant material control reads
    /// <c>GetComponents&lt;MonoBehaviour&gt;()</c> entries 2 and 3), named as the object, and a clone made from it (the bodies Kopernicus builds from
    /// Jool) keeps them, so the shader strip for Neidon, Sarnus and Urlum no longer throws.
    /// </summary>
    [Fact]
    public void Jool_scaled_version_and_its_clone_carry_four_behaviours_named_as_the_object()
    {
        var system = StockSystemPrefab.Build(new[] { ("Jool", (string?)null) }, _ => null!);
        var scaled = system.rootBody.scaledVersion;

        var behaviours = scaled.GetComponents<MonoBehaviour>();
        Assert.True(behaviours.Length >= 4, "behaviours " + behaviours.Length);
        Assert.Equal(scaled.name, behaviours[3].name);

        var copy = UnityEngine.Object.Instantiate(scaled);
        var copied = copy.GetComponents<MonoBehaviour>();
        Assert.True(copied.Length >= 4, "clone behaviours " + copied.Length);
        Assert.Equal(copy.name, copied[3].name);
    }
}
