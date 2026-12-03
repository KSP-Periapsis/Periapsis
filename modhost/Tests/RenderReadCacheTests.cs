// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Sim.World;
using RenderOwner = Periapsis.ModHost.Native.NativeModuleProvider.RenderOwner;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1948: a render read that keeps a mesh renderer's record without reading its pose and mesh again must give the list a full read gives. The
/// scripted scene below changes one thing at a time (a rigid move of the part, a local move, a scale, a colour, a mesh, a reparent) and after each step
/// compares the cached read with a read in full.
/// </summary>
[Collection("NativeWorld")]
public sealed class RenderReadCacheTests
{
    [Fact]
    public void A_cached_read_gives_the_same_list_as_a_full_read_through_a_scripted_scene()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "p1948-render-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "GameData"));
        var provider = new NativeModuleProvider(root, System.Array.Empty<string>());

        var vessel = new GameObject("vessel");
        var partGo = new GameObject("part");
        partGo.transform.parent = vessel.transform;
        var part = partGo.AddComponent<Part>();
        var objectGo = new GameObject("object") { PeriapsisModMade = true };
        objectGo.transform.parent = partGo.transform;
        objectGo.transform.localPosition = new Vector3(0f, 1f, 0f);
        var renderer = objectGo.AddComponent<MeshRenderer>();
        var filter = objectGo.AddComponent<MeshFilter>();
        filter.sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Cube);
        var second = new GameObject("second") { PeriapsisModMade = true };
        second.transform.parent = partGo.transform;
        second.transform.localPosition = new Vector3(2f, 0f, 0f);
        var secondRenderer = second.AddComponent<MeshRenderer>();
        secondRenderer.gameObject.AddComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Cylinder);

        var renderers = new List<Renderer> { renderer, secondRenderer };
        var owners = new Dictionary<Part, RenderOwner>(ReferenceEqualityComparer.Instance) { [part] = new RenderOwner(part, "part-1", "vessel-1") };

        // Each step: the change, then the cached read and the full read, which must agree record for record.
        // The number of renderers whose record is kept: the one changed is read again, the other is not (both under the part).
        void Step(string what, System.Action change, int keptExpected)
        {
            change();
            var hitsBefore = provider.RenderGateHits;
            provider.RenderReadCache = true;
            var cached = provider.ReadRenders(renderers, owners, "vessel-1").ToList();
            var kept = provider.RenderGateHits - hitsBefore;
            provider.RenderReadCache = false;
            var full = provider.ReadRenders(renderers, owners, "vessel-1").ToList();
            Assert.True(cached.Count == full.Count, what + ": record count");
            for (var i = 0; i < cached.Count; i++)
                Assert.True(SameRecord(cached[i], full[i]), what + ": record " + i + " differs");
            Assert.True(kept == keptExpected, what + ": expected " + keptExpected + " kept, kept " + kept);
        }

        Step("first read", () => { }, 0);
        Step("no change", () => { }, 2);
        Step("the part moves and turns rigidly", () =>
        {
            partGo.transform.position += new Vector3(5f, 0f, -3f);
            partGo.transform.rotation = Quaternion.Euler(0f, 30f, 10f);
        }, 2);
        Step("the part's parent moves", () => vessel.transform.position += new Vector3(100f, 2f, 0f), 2);
        Step("an object moves within its part", () => objectGo.transform.localPosition = new Vector3(0.5f, 2f, 0f), 1);
        Step("the part is scaled", () => partGo.transform.localScale = new Vector3(2f, 2f, 2f), 0);
        Step("an object turns within the scaled part", () => objectGo.transform.localRotation = Quaternion.Euler(0f, 45f, 0f), 1);
        Step("the colour changes", () => renderer.sharedMaterial = new Material(Shader.Find("test")) { color = new Color(0.2f, 0.4f, 0.9f, 1f) }, 1);
        Step("the colour is kept", () => { }, 2);
        Step("the mesh changes", () => objectGo.GetComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Sphere), 1);
        Step("a renderer is switched off", () => renderer.enabled = false, 1);
        Step("the renderer is switched on again", () => renderer.enabled = true, 1);
        Step("an object is reparented under the other", () => objectGo.transform.parent = second.transform, 1);
        Step("the reparented object is kept", () => { }, 2);
        Step("the owner's vessel key changes", () => owners[part] = new RenderOwner(part, "part-1", "vessel-2"), 0);
    }

    [Fact]
    public void A_mesh_renderer_whose_part_moves_rigidly_is_not_read_again()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "p1948-render-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "GameData"));
        var provider = new NativeModuleProvider(root, System.Array.Empty<string>());
        var partGo = new GameObject("part");
        var part = partGo.AddComponent<Part>();
        var objectGo = new GameObject("object") { PeriapsisModMade = true };
        objectGo.transform.parent = partGo.transform;
        objectGo.AddComponent<MeshRenderer>();
        objectGo.AddComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Cube);
        var renderers = new List<Renderer> { objectGo.GetComponent<MeshRenderer>() };
        var owners = new Dictionary<Part, RenderOwner>(ReferenceEqualityComparer.Instance) { [part] = new RenderOwner(part, "part-1", "vessel-1") };

        var first = provider.ReadRenders(renderers, owners, "vessel-1").Single();
        var fullReads = provider.RenderFullReads;
        partGo.transform.position += new Vector3(10f, 0f, 0f);
        var moved = provider.ReadRenders(renderers, owners, "vessel-1").Single();
        Assert.Equal(fullReads, provider.RenderFullReads);
        Assert.Same(first, moved);
    }

    /// <summary>
    /// Plan 2085: the part above a renderer is kept between reads while nothing was reparented or added or removed. An object moved to another part
    /// must be reported under the new part on the next read, and a renderer whose part was destroyed must not be reported at all.
    /// </summary>
    [Fact]
    public void A_renderer_moved_to_another_part_is_read_under_the_new_part()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "p2085-render-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "GameData"));
        var provider = new NativeModuleProvider(root, System.Array.Empty<string>());
        var firstGo = new GameObject("first part");
        var first = firstGo.AddComponent<Part>();
        var secondGo = new GameObject("second part");
        var second = secondGo.AddComponent<Part>();
        var objectGo = new GameObject("object") { PeriapsisModMade = true };
        objectGo.transform.parent = firstGo.transform;
        objectGo.AddComponent<MeshRenderer>();
        objectGo.AddComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Cube);
        var renderers = new List<Renderer> { objectGo.GetComponent<MeshRenderer>() };
        var owners = new Dictionary<Part, RenderOwner>(ReferenceEqualityComparer.Instance)
        {
            [first] = new RenderOwner(first, "part-1", "vessel-1"),
            [second] = new RenderOwner(second, "part-2", "vessel-1"),
        };
        provider.RenderReadCache = true;

        Assert.Equal("part-1", provider.ReadRenders(renderers, owners, "vessel-1").Single().PartId);
        Assert.Equal("part-1", provider.ReadRenders(renderers, owners, "vessel-1").Single().PartId);
        objectGo.transform.parent = secondGo.transform;
        Assert.Equal("part-2", provider.ReadRenders(renderers, owners, "vessel-1").Single().PartId);
        UnityEngine.Object.DestroyImmediate(second);
        Assert.Empty(provider.ReadRenders(renderers, owners, "vessel-1"));
    }

    /// <summary>
    /// Plan 2092: the list of renderers a read can report is kept while nothing it is made from changed. Two providers read the same scene, one with the
    /// kept list and one that scans every held renderer each time; after each change (one thing at a time) both must report the same records, and a read
    /// after no change must keep the list.
    /// </summary>
    [Fact]
    public void A_read_from_the_kept_list_gives_the_same_records_as_a_scan_of_every_renderer()
    {
        NativeModuleProvider Provider()
        {
            var root = Path.Combine(CorpusCopy.RunRoot, "p2092-render-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(root, "GameData"));
            return new NativeModuleProvider(root, System.Array.Empty<string>());
        }
        var kept = Provider();
        kept.RenderReadCache = true;
        var scanned = Provider();
        scanned.RenderReadCache = false;

        var partGo = new GameObject("p2092 part");
        var part = partGo.AddComponent<Part>();
        var owners = new Dictionary<Part, RenderOwner>(ReferenceEqualityComparer.Instance) { [part] = new RenderOwner(part, "part-1", "vessel-1") };
        // The part's own model: two objects the head draws already, recorded as built (a mod may give one a mesh of its own later).
        var model = new GameObject("model");
        model.transform.parent = partGo.transform;
        GameObject ModelObject(string name)
        {
            var go = new GameObject(name);
            go.transform.parent = model.transform;
            go.AddComponent<MeshRenderer>();
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Cube);
            return go;
        }
        var side = ModelObject("side");
        var end = ModelObject("end");
        ModelObjectVisibility.RecordBuild(part, partGo);
        GameObject ModObject(string name, Transform parent)
        {
            var go = new GameObject(name) { PeriapsisModMade = true };
            go.transform.parent = parent;
            go.AddComponent<MeshRenderer>();
            go.AddComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Cylinder);
            return go;
        }
        var first = ModObject("first mod object", partGo.transform);
        GameObject? second = null;
        var loose = new GameObject("p2092 no part");

        void Step(string what, System.Action change, int expected, bool listKept = false)
        {
            change();
            var keptBefore = kept.RenderListKept;
            var a = kept.ReadRenders(kept.DrawnRenderers(), owners, "vessel-1").ToList();
            var b = scanned.ReadRenders(scanned.DrawnRenderers(), owners, "vessel-1").ToList();
            Assert.True(a.Count == expected, what + ": " + a.Count + " records from the kept list, expected " + expected);
            Assert.True(b.Count == expected, what + ": " + b.Count + " records from the scan, expected " + expected);
            for (var i = 0; i < a.Count; i++)
                Assert.True(SameRecord(a[i], b[i]), what + ": record " + i + " differs");
            Assert.True((kept.RenderListKept > keptBefore) == listKept, what + ": the list was " + (listKept ? "scanned again" : "kept"));
        }

        Step("first read", () => { }, 1);
        Step("no change", () => { }, 1, listKept: true);
        Step("the part moves", () => partGo.transform.position += new Vector3(3f, 0f, 1f), 1, listKept: true);
        Step("a mod makes a second object", () => second = ModObject("second mod object", partGo.transform), 2);
        Step("a renderer is switched off", () => first.GetComponent<MeshRenderer>().enabled = false, 1);
        Step("and on again", () => first.GetComponent<MeshRenderer>().enabled = true, 2);
        Step("an object is switched off", () => second!.SetActive(false), 1);
        Step("and on again", () => second!.SetActive(true), 2);
        Step("a model object is given another mesh", () => side.GetComponent<MeshFilter>().sharedMesh = PrimitiveMeshes.Build(PrimitiveType.Sphere), 3);
        Step("a model object's mesh is rewritten in place", () =>
        {
            var mesh = end.GetComponent<MeshFilter>().sharedMesh;
            mesh.vertices = mesh.vertices.Select(v => v * 2f).ToArray();
        }, 4);
        Step("no change again", () => { }, 4, listKept: true);
        Step("an object leaves the part", () => second!.transform.parent = loose.transform, 3);
        Step("and comes back", () => second!.transform.parent = partGo.transform, 4);
        Step("an object is no longer a mod's", () => first.PeriapsisModMade = false, 3);
        Step("and is again", () => first.PeriapsisModMade = true, 4);
        Step("a renderer is destroyed", () => UnityEngine.Object.DestroyImmediate(second!.GetComponent<MeshRenderer>()), 3);
        Step("an object is destroyed", () => UnityEngine.Object.DestroyImmediate(first), 2);
        Step("a line is added under the part", () =>
        {
            var lineGo = new GameObject("line");
            lineGo.transform.parent = partGo.transform;
            var line = lineGo.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.SetPosition(0, Vector3.zero);
            line.SetPosition(1, Vector3.up);
        }, 3);
        Step("the part is destroyed", () => UnityEngine.Object.DestroyImmediate(part), 0);
    }

    /// <summary>The records agree: the same owner, id and kind, the same triangles and colour, and the vertices within a millimetre.</summary>
    private static bool SameRecord(ExternalRenderObject a, ExternalRenderObject b)
    {
        if (a.VesselKey != b.VesselKey || a.Active != b.Active || a.PartId != b.PartId || a.Id != b.Id || a.IsLine != b.IsLine
            || a.TexturePath != b.TexturePath)
            return false;
        if (a.Vertices.Length != b.Vertices.Length || a.Colour.Zip(b.Colour, (x, y) => System.Math.Abs(x - y) > 1e-6f).Any(d => d))
            return false;
        if (!(a.Triangles ?? System.Array.Empty<int>()).SequenceEqual(b.Triangles ?? System.Array.Empty<int>()))
            return false;
        return a.Vertices.Zip(b.Vertices, (x, y) => System.Math.Abs(x - y) > 1e-3f).All(d => !d);
    }
}
