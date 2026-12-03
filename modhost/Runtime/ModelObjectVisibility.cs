// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1763: the model objects a stand-in part's modules turn off. A module that sets a model transform inactive (a corridor's end with nothing attached) is
/// reported by object name, so the head hides the same object. Only the objects a module changed count: the objects the model file already has inactive are
/// not reported. A part is looked at only when one of its objects changed state (the stub reports each change), so a step with no change does no work here.
/// </summary>
public static class ModelObjectVisibility
{
    private const string ModelHolder = "model";

    private sealed record Owner(string VesselKey, string PartId);

    private static readonly ConditionalWeakTable<Part, Owner> Owners = new();

    // The objects of a part that were inactive when its model was built (not the modules' doing).
    private static readonly ConditionalWeakTable<Part, HashSet<string>> InactiveAtBuild = new();

    // The names last reported for a part, so a part whose set did not change is not reported again.
    private static readonly ConditionalWeakTable<Part, string[]> Reported = new();

    // Parts with an object that changed state since the last TakeChanges (a set of references; the stub's parts are not compared by value).
    private static readonly HashSet<Part> Dirty = new(ReferenceEqualityComparer.Instance);

    private static bool _hooked;

    /// <summary>
    /// Plan 1788: the shader names of the depth-only family. A mod's depth-mask module sets its placeholder object's material to this shader (the mod's config
    /// names it <c>Depth Mask</c>; a model file names it <c>DepthMask</c>): both are data literals the shader must match, as the loader's own.
    /// </summary>
    public static readonly HashSet<string> DepthMaskShaders = new(StringComparer.Ordinal) { "Depth Mask", "DepthMask" };

    /// <summary>Records a part's model as built: the objects inactive at build, and the watch on the stub's state changes (set once).</summary>
    public static void RecordBuild(Part part, GameObject root)
    {
        if (!_hooked)
        {
            _hooked = true;
            GameObject.ActiveStateChanged = MarkDirty;
            Renderer.PeriapsisMaterialChanged = MarkRendererDirty; // plan 1788
        }
        var off = new HashSet<string>(StringComparer.Ordinal);
        if (ModelOf(root.transform) is { } model)
            CollectInactive(model, off);
        InactiveAtBuild.AddOrUpdate(part, off);
        // Plan 1774: the mesh each model renderer was built with; a mod that gives a model object a mesh of its own (Procedural Parts' sides and ends) is seen
        // by comparing the object's mesh with this one.
        foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            if (renderer.gameObject.GetComponent<MeshFilter>()?.sharedMesh is { } built)
            {
                BuiltMeshes.AddOrUpdate(renderer, new BuiltMesh(built, built.Revision, renderer.transform.parent, renderer.gameObject.name));
                BuiltVersion++;
            }
    }

    /// <summary>Plan 2092: counts every built mesh recorded (<see cref="RecordBuild"/>); a kept answer of <see cref="MeshReplaced"/> is valid while it is unchanged.</summary>
    internal static int BuiltVersion;

    /// <summary>Plan 1774: the mesh a model renderer was built with, and that mesh's revision then.</summary>
    private sealed record BuiltMesh(Mesh Mesh, int Revision, Transform? Parent, string Name);

    /// <summary>Plan 1774: the mesh each model renderer was built with (<see cref="RecordBuild"/>).</summary>
    private static readonly ConditionalWeakTable<Renderer, BuiltMesh> BuiltMeshes = new();

    /// <summary>
    /// Plan 1774: whether a model renderer's mesh was changed after the model was built: another mesh object, or the same one with new data (its revision
    /// moved). A renderer the model build did not make is never replaced here: the render channel reads a mod's own objects by <see cref="GameObject.PeriapsisModMade"/>.
    /// </summary>
    /// <remarks>
    /// Plan 2124: also a model object a mod took out of its place (a new parent, or a new name): it is the mod's now, drawn where the mod put it, and the
    /// head hides the object of the model file (by the name it was built with, <see cref="BuiltName"/>). Kerbal Attachment System's cable renderer takes
    /// its winch's connector head out of the model and puts it on the end of the cable.
    /// </remarks>
    public static bool MeshReplaced(Renderer renderer) =>
        BuiltMeshes.TryGetValue(renderer, out var built) && renderer.gameObject.GetComponent<MeshFilter>()?.sharedMesh is { } now
        && (!ReferenceEquals(now, built.Mesh) || now.Revision != built.Revision || !ReferenceEquals(renderer.transform.parent, built.Parent)
            || !string.Equals(renderer.gameObject.name, built.Name, StringComparison.Ordinal));

    /// <summary>Plan 2124: the name a model renderer's object had when the model was built (the model file's), or its name now when it was not built with the part.</summary>
    private static string BuiltName(Renderer renderer) => BuiltMeshes.TryGetValue(renderer, out var built) ? built.Name : renderer.gameObject.name;

    /// <summary>Plan 1774: a part's model object whose mesh a mod replaced is reported again (the head hides the object; the render channel draws the mod's mesh).</summary>
    internal static void MarkMeshReplaced(Part part) => Dirty.Add(part);

    /// <summary>Tells the tracker which vessel and part id a stand-in part reports as (a flight part).</summary>
    internal static void Register(Part part, string vesselKey, string partId) => Owners.AddOrUpdate(part, new Owner(vesselKey, partId));

    /// <summary>
    /// The part's model objects a module changed since the model was built, sorted: a name alone is an object that is off now and was on at build (hidden);
    /// a name with a leading <c>+</c> is one that is on now and was off at build (shown again). Empty when none changed.
    /// </summary>
    public static IReadOnlyList<string> HiddenNames(Part part)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var built = InactiveAtBuild.TryGetValue(part, out var off) ? off : null;
        if (ModelOf(part.transform) is { } model)
        {
            CollectChanged(model, built, names);
            CollectReplaced(model, names);
            CollectDepthMasks(model, names);
        }
        if (ConfigHidden.TryGetValue(part, out var configNames)) // plan 1788
            foreach (var name in configNames)
                names.Add(name);
        return names.Count == 0 ? Array.Empty<string>() : new List<string>(names);
    }

    // Plan 1788: the objects a part's config says its depth-mask modules hide (set at build, see ConfigDepthMasks).
    private static readonly ConditionalWeakTable<Part, string[]> ConfigHidden = new();

    /// <summary>
    /// Plan 1788: records the model objects a part's config makes depth masks (<see cref="ConfigDepthMasks"/>), so they are hidden from the build on: the module
    /// that would turn them into masks is not run by the editor's stand-ins, and the head would draw the placeholder colour over the opening.
    /// </summary>
    public static void RecordConfigHidden(Part part, IReadOnlyList<string> names) => ConfigHidden.AddOrUpdate(part, names.ToArray());

    /// <summary>
    /// Plan 1788: the model objects a part's config names as the depth masks of its DLL modules: a module the native layer runs (<paramref name="resolve"/> finds
    /// its class) with a <c>maskTransform</c> key names its mask objects by it (the key the mod's depth-mask module reads; the module's shader is its own default,
    /// and some configs give none). The key is the config's data literal, as the shader names are; no mod's name is read. Empty for a part with none.
    /// </summary>
    public static IReadOnlyList<string> ConfigDepthMasks(Periapsis.Data.Parts.PartDefinition definition, Func<string, Type?> resolve)
    {
        List<string>? names = null;
        foreach (var module in definition.SourceNode.Nodes)
        {
            if (module.Name != "MODULE" || module.GetValues("name") is not { Count: > 0 } moduleName || resolve(moduleName[0].Trim()) is null)
                continue;
            foreach (var value in module.GetValues("maskTransform"))
                if (value.Trim() is { Length: > 0 } mask)
                    (names ??= new List<string>()).Add(mask);
        }
        return names ?? (IReadOnlyList<string>)Array.Empty<string>();
    }

    /// <summary>
    /// Plan 1788: whether a model renderer draws with a depth-only material (<see cref="DepthMaskShaders"/>): a mod's module turned its placeholder into a depth
    /// mask, which writes depth and no colour, so the head does not draw the placeholder over the opening.
    /// </summary>
    public static bool IsDepthMask(Renderer renderer) =>
        renderer.PeriapsisMaterialInUse?.shader is { } shader && DepthMaskShaders.Contains(shader.name);

    // Plan 1788: a model object drawn with a depth-only material is hidden by name (the head draws its placeholder colour otherwise).
    private static void CollectDepthMasks(Transform t, ISet<string> into)
    {
        for (var i = 0; i < t.childCount; i++)
        {
            var child = t.GetChild(i);
            if (child.gameObject.GetComponent<MeshRenderer>() is { } renderer && IsDepthMask(renderer))
                into.Add(child.gameObject.name);
            CollectDepthMasks(child, into);
        }
    }

    // Plan 1788: a material's shader change marks the part of its renderer, as an object's active change does (TakeChanges reports it).
    private static void MarkRendererDirty(Renderer renderer)
    {
        if (renderer.gameObject != null)
            MarkDirty(renderer.gameObject);
    }

    // Plan 1774: a model object whose mesh a mod replaced is hidden by name (the head's copy of the model is the built mesh; the mod's is drawn instead).
    private static void CollectReplaced(Transform t, ISet<string> into)
    {
        for (var i = 0; i < t.childCount; i++)
        {
            var child = t.GetChild(i);
            if (child.gameObject.GetComponent<MeshRenderer>() is { } renderer && MeshReplaced(renderer))
                into.Add(BuiltName(renderer));
            CollectReplaced(child, into);
        }
    }

    /// <summary>The parts whose hidden names changed since the last call, by vessel and part id (empty when none changed).</summary>
    internal static IReadOnlyList<(string VesselKey, string PartId, IReadOnlyList<string> Names)> TakeChanges()
    {
        if (Dirty.Count == 0)
            return Array.Empty<(string, string, IReadOnlyList<string>)>();
        var changes = new List<(string VesselKey, string PartId, IReadOnlyList<string> Names)>();
        foreach (var part in Dirty)
        {
            if (!Owners.TryGetValue(part, out var owner))
                continue;
            var names = HiddenNames(part);
            var last = Reported.TryGetValue(part, out var reported) ? reported : Array.Empty<string>();
            if (SameNames(last, names))
                continue;
            Reported.AddOrUpdate(part, ToArray(names));
            changes.Add((owner.VesselKey, owner.PartId, names));
        }
        Dirty.Clear();
        return changes;
    }

    // The stub calls this for every change of an object's own active state; it marks the part the object belongs to, if any (a walk up the parents).
    private static void MarkDirty(GameObject go)
    {
        for (var t = go.transform; t != null; t = t.parent)
            if (t.gameObject.GetComponent<Part>() is { } part)
            {
                Dirty.Add(part);
                return;
            }
    }

    private static Transform? ModelOf(Transform root)
    {
        for (var i = 0; i < root.childCount; i++)
            if (root.GetChild(i) is { } child && child.gameObject.name == ModelHolder)
                return child;
        return null;
    }

    private static void CollectInactive(Transform t, ISet<string> into)
    {
        for (var i = 0; i < t.childCount; i++)
        {
            var child = t.GetChild(i);
            if (!child.gameObject.activeSelf)
                into.Add(child.gameObject.name);
            CollectInactive(child, into);
        }
    }

    private static void CollectChanged(Transform t, ISet<string>? built, ISet<string> into)
    {
        for (var i = 0; i < t.childCount; i++)
        {
            var child = t.GetChild(i);
            var name = child.gameObject.name;
            var offAtBuild = built is not null && built.Contains(name);
            if (!child.gameObject.activeSelf && !offAtBuild)
                into.Add(name);
            else if (child.gameObject.activeSelf && offAtBuild)
                into.Add("+" + name);
            CollectChanged(child, built, into);
        }
    }

    private static bool SameNames(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count != b.Count)
            return false;
        for (var i = 0; i < a.Count; i++)
            if (!string.Equals(a[i], b[i], StringComparison.Ordinal))
                return false;
        return true;
    }

    private static string[] ToArray(IReadOnlyList<string> names)
    {
        var copy = new string[names.Count];
        for (var i = 0; i < copy.Length; i++)
            copy[i] = names[i];
        return copy;
    }
}
