// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Model;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The crew figures of the install, read once per run and built per person (plan 348). The prefab (<see cref="CrewFigureModel"/>: nodes, meshes, clips, materials, textures) is read from
/// <c>sharedassets0.assets</c> on first use, about a second, and kept; the textures are decoded once (<see cref="FacilityTextures"/>); each person gets a figure of their own
/// (<see cref="CrewFigureActor"/>), because the CPU-skinned meshes and the bone transforms are per figure and the materials are shared.
/// </summary>
public static class CrewFigureLibrary
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, CrewFigureModel?> Models = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<SceneMaterialEntry, Material> Materials = new();
    private static FacilityTextures? _textures;
    private static string? _textureDirectory;
    private static int _prefetching;
    // Plan 362: what the background prefetch has finished (model read and textures decoded), and the figures built ahead of the press that needs them (main thread only).
    // Its own lock: the prefab read holds Gate for a second or more, and the main thread asks Ready every frame.
    private static readonly object PrefetchedGate = new();
    private static readonly HashSet<string> Prefetched = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<bool, CrewFigureActor> WalkPool = new();
    // Plan 367: what has been asked of the background prefetch (so asking twice reads once), the log it writes to, and the sexes whose walking figure is wanted built (the warm-up serves them).
    private static readonly HashSet<string> Requested = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<bool> PrebuildWanted = new();
    private static Action<string> _prefetchLog = _ => { };

    /// <summary>
    /// Plan 367: true when the head has a warm-up that builds the walking figures ahead (<see cref="CrewWarmup"/>). Then <see cref="Create"/> never builds one on the frame that asks: it hands
    /// over the prebuilt figure or returns null, and the caller shows a stand-in until the figure is there.
    /// </summary>
    public static bool NonBlocking { get; set; }

    /// <summary>True while a background prefetch is still reading prefabs and decoding textures (the harness waits for it before measuring frame times).</summary>
    public static bool PrefetchBusy => System.Threading.Volatile.Read(ref _prefetching) > 0;

    /// <summary>Drops everything read (tests and a changed install).</summary>
    public static void Reset()
    {
        lock (Gate)
            Models.Clear();
        lock (PrefetchedGate)
        {
            Prefetched.Clear();
            Requested.Clear();
        }
        PrebuildWanted.Clear();
        Materials.Clear();
        foreach (var a in WalkPool.Values)
            a.QueueFree();
        WalkPool.Clear();
        _textures = null;
        _textureDirectory = null;
    }

    /// <summary>The prefab for a crew member's sex, read on first use; null when the install's player file has none of that name.</summary>
    public static CrewFigureModel? Model(string dataDirectory, bool female, Action<string> log, bool cockpit = false, bool slim = false)
    {
        // Plan 1454: the slim-suit in-cockpit rigs are read by the same reader. Plan 1469: and the slim walking figures (kerbalEVA_SlimSuit*), for a person outside and for the crew tiles.
        var name = cockpit ? (slim ? (female ? "slimSuitIVAFemale" : "slimSuitIVAMale") : (female ? "kerbalFemale" : "kerbalMale")) : CrewFigureReader.PrefabNameFor(female, slim);
        var key = dataDirectory + "|" + name;
        // One reader at a time (the background prefetch may be mid-read): the second caller finds it done.
        var waiting = PerfLog.Begin("prefab-lock-wait");
        lock (Gate)
        {
            waiting.Dispose();
            if (Models.TryGetValue(key, out var cached))
                return cached;
            using var readScope = PerfLog.Begin("prefab-read");
            CrewFigureModel? model = null;
            try
            {
                var started = System.Diagnostics.Stopwatch.StartNew();
                model = CrewFigureReader.Read(dataDirectory, name, includeNonLegacy: cockpit);
                if (model is null)
                    log($"[Periapsis.Godot] crew figure '{name}' not found in {CrewFigureReader.FileName}");
                else
                    log($"[Periapsis.Godot] crew figure '{name}': {model.NodePaths().Count} nodes, {model.Clips.Count} clips, read in {started.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                log($"[Periapsis.Godot] crew figure '{name}' failed to read ({ex.GetType().Name}: {ex.Message})");
            }
            Models[key] = model;
            return model;
        }
    }

    /// <summary>
    /// Reads the figure prefabs and decodes the textures their drawn meshes use on a background thread, so the first person to go outside does not stop a frame for seconds (the male suit
    /// texture alone is a 2048 x 2048 block-compressed image decoded in software). Call it once the flight has a crew; it touches no engine object and returns at once.
    /// </summary>
    public static void Prefetch(string dataDirectory, IEnumerable<bool> females, Action<string> log, bool alsoPortraits = true, bool slim = false)
    {
        // Plan 1469: a slim request reads one variant only (the room's rig when alsoPortraits, else the walking figure): <paramref name="slim"/> figures are asked for when a slim person needs them.
        var wanted = new HashSet<bool>(females);
        if (wanted.Count == 0)
            return;
        _prefetchLog = log;
        // Plan 367: asking again for what was asked reads nothing twice (the menu, the hub and a launch all ask).
        var todo = new List<(bool Female, bool Cockpit)>();
        lock (PrefetchedGate)
        {
            foreach (var female in wanted)
            {
                foreach (var cockpit in slim ? new[] { alsoPortraits } : alsoPortraits ? new[] { false, true } : new[] { false })
                {
                    if (Requested.Add(KeyOf(dataDirectory, female, cockpit, slim)))
                        todo.Add((female, cockpit));
                }
            }
        }
        if (todo.Count == 0)
            return;
        System.Threading.Interlocked.Increment(ref _prefetching);
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                lock (Gate)
                {
                    if (_textures is null || _textureDirectory != dataDirectory)
                    {
                        _textures = new FacilityTextures(dataDirectory, log);
                        _textureDirectory = dataDirectory;
                    }
                }
                PerfLog.Event("crew prefetch started");
                using var prefetchScope = PerfLog.Begin("prefetch-all");
                foreach (var (female, cockpit) in todo)
                {
                    var model = Model(dataDirectory, female, log, cockpit, slim);
                    if (model is not null)
                    {
                        foreach (var entry in DrawnMaterials(model))
                        {
                            foreach (var reference in MainTextureReferences(model, entry))
                                _textures!.Prepare(reference);
                        }
                    }
                    // A prefab the install does not have is also done: waiting for it would be for ever.
                    lock (PrefetchedGate)
                        Prefetched.Add(KeyOf(dataDirectory, female, cockpit, slim));
                }
            }
            catch (Exception ex)
            {
                log($"[Periapsis.Godot] crew figure prefetch failed ({ex.GetType().Name}: {ex.Message})");
                lock (PrefetchedGate)
                {
                    foreach (var (female, cockpit) in todo)
                        Prefetched.Add(KeyOf(dataDirectory, female, cockpit, slim));
                }
            }
            finally
            {
                System.Threading.Interlocked.Decrement(ref _prefetching);
            }
        });
    }

    /// <summary>
    /// Plan 362: true when a figure of this sex and variant can be built without waiting for the disk or the decoder: its prefab is read and its textures are decoded. False while the background
    /// prefetch is still at it (the crew window shows a placeholder meanwhile). True too when no prefetch is running or pending for it (a person who was not in the crew at load: the
    /// caller then builds, and waits, as it always did).
    /// </summary>
    public static bool Ready(string dataDirectory, bool female, bool cockpit, bool slim = false)
    {
        lock (PrefetchedGate)
        {
            if (Prefetched.Contains(KeyOf(dataDirectory, female, cockpit, slim)))
                return true;
            if (Requested.Contains(KeyOf(dataDirectory, female, cockpit, slim)))
                return false;
        }
        // Plan 367: nobody asked yet (a launch path that did not start the prefetch): start it now and say not yet; the caller shows its placeholder instead of reading on the frame.
        Prefetch(dataDirectory, new[] { female }, _prefetchLog, alsoPortraits: cockpit, slim: slim);
        return false;
    }

    private static string KeyOf(string dataDirectory, bool female, bool cockpit, bool slim = false) => dataDirectory + "|" + (cockpit ? "c" : "w") + (female ? "f" : "m") + (slim ? "s" : "");

    /// <summary>Plan 367: the eager start of the prefetch (menu, hub, flight); <c>PERIAPSIS_CREW_PREFETCH=off</c> skips it so the on-demand path (a press that finds nothing read) can be measured.</summary>
    public static void PrefetchEarly(string dataDirectory, IEnumerable<bool> females, Action<string> log)
    {
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_CREW_PREFETCH") == "off")
            return;
        Prefetch(dataDirectory, females, log);
    }

    /// <summary>Plan 367: asks the warm-up to build the walking figure of a sex (the pool was emptied by a person going outside, or never filled). Main thread.</summary>
    public static void RequestPrebuild(bool female)
    {
        if (!WalkPool.ContainsKey(female))
            PrebuildWanted.Add(female);
    }

    /// <summary>True while a walking figure is wanted built (a person took the held one, or none was ever held).</summary>
    public static bool PrebuildPending => PrebuildWanted.Count > 0;

    /// <summary>Plan 367: the next sex whose walking figure is wanted built and not yet held, or false.</summary>
    public static bool TakePrebuildRequest(out bool female)
    {
        foreach (var wanted in PrebuildWanted)
        {
            PrebuildWanted.Remove(wanted);
            if (WalkPool.ContainsKey(wanted))
                continue;
            female = wanted;
            return true;
        }
        female = false;
        return false;
    }

    /// <summary>
    /// Plan 1469: whether a person is drawn in the slim suit: the roster's <c>suit = Slim</c>. <c>PERIAPSIS_CREW_SLIM=1</c> draws every person slim (diagnostic, for pictures: all 1,866 reference
    /// entries say <c>Default</c>).
    /// </summary>
    public static bool IsSlim(Periapsis.Sim.Crew.CrewMember? member) =>
        System.Environment.GetEnvironmentVariable("PERIAPSIS_CREW_SLIM") == "1" || member?.IsSlimSuit == true;

    /// <summary>The seed that varies a person's portrait timings, from their name (the tile and the warm-up must agree).</summary>
    public static int SeedFor(string personName)
    {
        var seed = 17;
        foreach (var c in personName)
            seed = seed * 31 + c;
        return seed;
    }

    /// <summary>
    /// Plan 362: the materials (and so the textures, uploaded to the GPU here) a figure of this sex and variant draws, as one unit of work each: the warm-up does one per step, on the main thread,
    /// so no frame carries them all. Empty when the prefab cannot be read yet.
    /// </summary>
    public static List<Action> MaterialSteps(string dataDirectory, bool female, bool cockpit, Action<string> log)
    {
        var steps = new List<Action>();
        var model = Model(dataDirectory, female, log, cockpit);
        if (model is null)
            return steps;
        EnsureTextures(dataDirectory, log);
        foreach (var entry in DrawnMaterials(model))
        {
            var captured = entry;
            steps.Add(() => MaterialOf(model, captured));
        }
        return steps;
    }

    private static void EnsureTextures(string dataDirectory, Action<string> log)
    {
        using var scope = PerfLog.Begin("textures-lock-wait");
        lock (Gate)
        {
            if (_textures is null || _textureDirectory != dataDirectory)
            {
                _textures = new FacilityTextures(dataDirectory, log);
                _textureDirectory = dataDirectory;
            }
        }
    }

    /// <summary>Plan 362: builds the walking figure of a sex ahead of time (once; <see cref="Create"/> takes it). Returns it, or null when it cannot be read; it is not in the tree.</summary>
    public static CrewFigureActor? Prebuild(string dataDirectory, bool female, Action<string> log)
    {
        if (Held(female) is { } held)
            return held;
        var actor = CreateNew(dataDirectory, female, log);
        if (actor is not null)
            WalkPool[female] = actor;
        return actor;
    }

    /// <summary>Plan 546: decodes the textures a figure model's drawn meshes use (any thread: no engine object is touched), so the build on the main thread only uploads them.</summary>
    public static void PrepareTextures(string dataDirectory, CrewFigureModel model, Action<string> log)
    {
        EnsureTextures(dataDirectory, log);
        FacilityTextures textures;
        lock (Gate)
            textures = _textures!;
        foreach (var entry in DrawnMaterials(model))
        {
            foreach (var reference in MainTextureReferences(model, entry))
                textures.Prepare(reference);
        }
    }

    /// <summary>
    /// Plan 546: a figure from a model that is not one of the player file's prefabs (an editor building's ambient crew, read from its scene): built like any crew figure, its materials and textures
    /// shared per entry. The caller drives it (<see cref="CrewFigureActor.TableOff"/>, <see cref="CrewFigureActor.ForceClip"/>). Main thread.
    /// </summary>
    public static CrewFigureActor BuildFromModel(string dataDirectory, CrewFigureModel model, Action<string> log)
    {
        EnsureTextures(dataDirectory, log);
        using var buildScope = PerfLog.Begin("ambient-figure-build");
        return CrewFigureActor.Build(model, false, entry => MaterialOf(model, entry));
    }

    /// <summary>The prebuilt walking figure of a sex, if one is held (the warm-up draws it once to compile its shaders).</summary>
    public static CrewFigureActor? Held(bool female)
    {
        if (!WalkPool.TryGetValue(female, out var a))
            return null;
        // Plan 534: a figure that was inside a scene that went away is freed with it; forget it so it is built again.
        if (!GodotObject.IsInstanceValid(a))
        {
            WalkPool.Remove(female);
            return null;
        }
        return a;
    }

    /// <summary>The material entries of the nodes <see cref="CrewFigureActor"/> draws (those not hidden by <see cref="CrewFigureVisibility"/>).</summary>
    private static IEnumerable<SceneMaterialEntry> DrawnMaterials(CrewFigureModel model)
    {
        var seen = new HashSet<SceneMaterialEntry>();
        var stack = new Stack<(ObjectNode Node, string Path, bool Parent)>();
        if (model.Model.RootNode is { } root)
            stack.Push((root, "", true));
        while (stack.Count > 0)
        {
            var (node, path, parent) = stack.Pop();
            var shown = path.Length == 0 || (parent && node.IsActive && !CrewFigureVisibility.IsHidden(path));
            if (shown && model.Model.MaterialsByGoName.TryGetValue(node.Name, out var entries))
            {
                foreach (var entry in entries)
                    if (seen.Add(entry))
                        yield return entry;
            }
            foreach (var child in node.Children)
                stack.Push((child, path.Length == 0 ? child.Name : path + "/" + child.Name, shown));
        }
    }

    private static IEnumerable<FacilityModelExtractor.TextureReference> MainTextureReferences(CrewFigureModel model, SceneMaterialEntry entry)
    {
        foreach (var p in entry.Material.Properties)
        {
            if (p.Kind != MaterialPropertyKind.Texture || p.Name != "_MainTex" || p.TextureIndex is not { } index || index < 0 || index >= entry.TexturePPtrs.Count)
                continue;
            var (fileId, pathId) = entry.TexturePPtrs[index];
            if (fileId == 0 && pathId == 0)
                continue;
            if (model.Model.TextureReferences.TryGetValue(FacilityModelExtractor.TextureRefKey.For(fileId, pathId), out var reference))
                yield return reference;
        }
    }

    /// <summary>A new figure for a person, or null when the prefab cannot be read.</summary>
    public static CrewFigureActor? Create(string dataDirectory, bool female, Action<string> log, bool slim = false)
    {
        // Plan 1469: the slim-suit walking figure is not pooled or warmed up (a minority of the roster); it is read in the background, then built on the frame that finds it ready.
        if (slim)
            return Ready(dataDirectory, female, cockpit: false, slim: true) ? CreateNew(dataDirectory, female, log, slim: true) : null;
        // Plan 362: a figure built ahead (the warm-up) is handed over as it is; the pool refills only when the warm-up runs again.
        if (WalkPool.Remove(female, out var ready) && GodotObject.IsInstanceValid(ready) && ready.GetParent() is null)
        {
            // Plan 367: the next person to go outside finds one built again.
            PrebuildWanted.Add(female);
            return ready;
        }
        // Plan 367: never wait for the disk or the decoder on this frame: while the prefab is being read, or with the warm-up running (a build is some 80 ms), the caller draws a stand-in.
        if (!Ready(dataDirectory, female, cockpit: false))
            return null;
        if (NonBlocking)
        {
            PrebuildWanted.Add(female);
            return null;
        }
        return CreateNew(dataDirectory, female, log);
    }

    private static CrewFigureActor? CreateNew(string dataDirectory, bool female, Action<string> log, bool slim = false)
    {
        var model = Model(dataDirectory, female, log, slim: slim);
        if (model is null)
            return null;
        EnsureTextures(dataDirectory, log);
        var started = Time.GetTicksMsec();
        using var buildScope = PerfLog.Begin("figure-build");
        var actor = CrewFigureActor.Build(model, female, entry => MaterialOf(model, entry));
        log($"[Periapsis.Godot] crew figure '{model.Name}' built in {Time.GetTicksMsec() - started} ms ({actor.NodeCount} nodes, {actor.Skin?.Count ?? 0} skinned meshes, feet {actor.FeetBelowOrigin:0.###} m below the origin)");
        return actor;
    }

    /// <summary>Plan 352: a portrait figure (the in-cockpit prefab with its non-legacy clips) for a person, or null when it cannot be read.</summary>
    public static CrewFigureActor? CreatePortrait(string dataDirectory, bool female, int seed, Action<string> log, bool slim = false)
    {
        var model = Model(dataDirectory, female, log, cockpit: true, slim: slim);
        if (model is null)
            return null;
        EnsureTextures(dataDirectory, log);
        var started = Time.GetTicksMsec();
        using var buildScope = PerfLog.Begin("portrait-build");
        var actor = CrewFigureActor.BuildPortrait(model, female, entry => MaterialOf(model, entry), seed);
        log($"[Periapsis.Godot] crew portrait figure '{model.Name}' built in {Time.GetTicksMsec() - started} ms ({actor.NodeCount} nodes, {model.Clips.Count} clips)");
        return actor;
    }

    /// <summary>The data folder (<c>KSP_x64_Data</c>) beside a <c>GameData</c> folder.</summary>
    public static string? DataDirectoryOf(string? gameDataDirectory)
    {
        if (string.IsNullOrEmpty(gameDataDirectory))
            return null;
        var root = Path.GetDirectoryName(gameDataDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return Periapsis.Data.Content.InstallLayout.DataDirectoryOf(root);
    }

    private static Material MaterialOf(CrewFigureModel model, SceneMaterialEntry entry)
    {
        if (!Materials.TryGetValue(entry, out var material))
        {
            using var materialScope = PerfLog.Begin("material");
            material = Build(model, entry);
            Materials[entry] = material;
        }
        return material;
    }

    /// <summary>
    /// The install's figure shaders as Godot materials: the main texture and colour (every family), the visor's Standard shader as a glossy dark glass, the eyes and teeth as
    /// plain diffuse colours. Not mapped: the normal map (<c>_BumpMap</c>) and the specular and rim terms; they are polish, as in the facility builder.
    /// </summary>
    private static Material Build(CrewFigureModel model, SceneMaterialEntry entry)
    {
        var material = new StandardMaterial3D { Roughness = 0.75f, ResourceName = entry.Material.Name };
        var tint = new Color(1f, 1f, 1f, 1f);
        float? cutoff = null;
        var mode = 0f;
        foreach (var p in entry.Material.Properties)
        {
            if (p.Kind == MaterialPropertyKind.Color && p.Floats is { Length: >= 4 } f && p.Name == "_Color")
                tint = new Color(f[0], f[1], f[2], f[3]);
            else if (p.Kind == MaterialPropertyKind.Scalar && p.Floats is { Length: >= 1 } c && p.Name == "_Cutoff")
                cutoff = c[0];
            else if (p.Kind == MaterialPropertyKind.Scalar && p.Floats is { Length: >= 1 } m && p.Name == "_Mode")
                mode = m[0];
        }

        var texture = TextureOf(model, entry, "_MainTex");
        material.AlbedoColor = tint;
        if (texture is not null)
            material.AlbedoTexture = texture;
        var shader = entry.Material.ShaderName ?? "";
        if (shader.StartsWith("Standard", StringComparison.Ordinal))
        {
            // The visor: a glossy dark pane.
            material.Roughness = 0.12f;
            material.Metallic = 0.3f;
        }
        else if (shader.Contains("Bumped Specular", StringComparison.Ordinal))
        {
            material.Roughness = 0.6f;
        }
        // The Standard shader's rendering mode: 1 cutout, 2 fade, 3 transparent (the visor is 3: the face shows through its alpha).
        var standardBlended = shader.StartsWith("Standard", StringComparison.Ordinal) && mode >= 2f;
        if (standardBlended || shader.Contains("Transparent", StringComparison.Ordinal) || entry.Material.Family == MaterialFamily.Transparent)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;
        }
        else if (cutoff is { } threshold && entry.Material.Family == MaterialFamily.Cutout)
        {
            material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
            material.AlphaScissorThreshold = threshold;
        }
        return material;
    }

    private static ImageTexture? TextureOf(CrewFigureModel model, SceneMaterialEntry entry, string propertyName)
    {
        if (_textures is null)
            return null;
        foreach (var p in entry.Material.Properties)
        {
            if (p.Kind != MaterialPropertyKind.Texture || p.Name != propertyName || p.TextureIndex is not { } index)
                continue;
            if (index < 0 || index >= entry.TexturePPtrs.Count)
                return null;
            var (fileId, pathId) = entry.TexturePPtrs[index];
            if (fileId == 0 && pathId == 0)
                return null;
            if (!model.Model.TextureReferences.TryGetValue(FacilityModelExtractor.TextureRefKey.For(fileId, pathId), out var reference))
                return null;
            var started = Time.GetTicksMsec();
            var texture = _textures.Get(reference);
            if (Time.GetTicksMsec() - started > 100)
                GD.Print($"[Periapsis.Godot] crew texture {texture?.ResourceName} took {Time.GetTicksMsec() - started} ms");
            return texture;
        }
        return null;
    }
}
