// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>
/// One crew figure prefab read from the install's player file (plan 348, docs/30): the node tree with its meshes (skinned ones carry their <see cref="SkinData"/>), the materials
/// and textures behind them, and the legacy animation clips of the prefab's <c>Animation</c> component in slot order.
/// </summary>
public sealed class CrewFigureModel
{
    /// <summary>The prefab root's name (<c>maleEVA</c>, <c>femaleEVA</c>, <c>kerbalEVA</c>).</summary>
    public string Name { get; init; } = "";

    /// <summary>The nodes, meshes, materials and textures (the facility extractor's result type; the root node is the prefab root).</summary>
    public FacilityModelResult Model { get; init; } = new();

    /// <summary>The clips by name, every non-null slot of the prefab's animation component.</summary>
    public IReadOnlyDictionary<string, FigureClip> Clips { get; init; } = new Dictionary<string, FigureClip>();

    /// <summary>Non-legacy clips in the file when they were asked for (<see cref="CrewFigureReader.Read"/> with <c>includeNonLegacy</c>); the ones that bind to this figure are in <see cref="Clips"/>.</summary>
    public int NonLegacyClipsSeen { get; init; }

    /// <summary>The clip names in slot order (a slot whose clip could not be read is left out).</summary>
    public IReadOnlyList<string> ClipOrder { get; init; } = Array.Empty<string>();

    /// <summary>Slots of the animation component that point at a null clip, a clip in another file or a clip that does not parse.</summary>
    public int UnreadableSlots { get; init; }

    /// <summary>The component-level wrap mode (<c>2</c> loops on the full-set walking figures; docs/30 section 4).</summary>
    public int ComponentWrapMode { get; init; }

    /// <summary>The path of every node from the root (the root's own path is empty), in tree order.</summary>
    public IReadOnlyList<string> NodePaths()
    {
        var paths = new List<string>();
        void Walk(ObjectNode node, string path)
        {
            paths.Add(path);
            foreach (var child in node.Children)
                Walk(child, path.Length == 0 ? child.Name : path + "/" + child.Name);
        }
        if (Model.RootNode is { } root)
            Walk(root, "");
        return paths;
    }
}

/// <summary>
/// Reads a crew figure prefab from <c>sharedassets0.assets</c> (docs/30 section 1): the walking figures <c>maleEVA</c> and <c>femaleEVA</c> (86 clip slots each) and the reduced
/// <c>kerbalEVA</c>. The product reader of what <c>analysis-tools/assetprobe</c> measured; it reads the install's bytes at run time and keeps nothing on disk.
/// </summary>
public static class CrewFigureReader
{
    /// <summary>The player file the figure prefabs are in.</summary>
    public const string FileName = "sharedassets0.assets";

    public const string MaleName = "maleEVA";
    public const string FemaleName = "femaleEVA";
    public const string ReducedName = "kerbalEVA";

    /// <summary>The prefab to draw for a crew member's sex.</summary>
    public static string PrefabNameFor(bool female) => female ? FemaleName : MaleName;

    /// <summary>The prefab to draw for a crew member's sex and suit: the slim-suit walking figures when <paramref name="slim"/> (plan 1469).</summary>
    public static string PrefabNameFor(bool female, bool slim) => slim ? (female ? SlimFemaleName : SlimMaleName) : PrefabNameFor(female);

    public const string SlimMaleName = "kerbalEVA_SlimSuitMale";
    public const string SlimFemaleName = "kerbalEVA_SlimSuitFemale";

    /// <summary>Reads the prefab named <paramref name="rootName"/> from the data folder (<c>KSP_x64_Data</c>), or null when no root node of that name is in the file.</summary>
    public static CrewFigureModel? Read(string dataDirectory, string rootName, bool includeNonLegacy = false)
    {
        Guard.ThrowIfNullOrEmpty(dataDirectory);
        Guard.ThrowIfNullOrEmpty(rootName);
        var path = Path.Combine(dataDirectory, FileName);
        if (!File.Exists(path))
            return null;
        using var workspace = new AssetWorkspace(dataDirectory);
        using var file = SerializedFile.Open(path);
        var hierarchy = SceneHierarchy.Build(file);

        long? rootGo = null;
        foreach (var (pathId, go) in hierarchy.FindGameObjectsByName(n => string.Equals(n, rootName, StringComparison.Ordinal)))
        {
            var transform = hierarchy.GetTransformOfGameObject(pathId);
            if (transform is not null && transform.Father.PathId == 0)
            {
                rootGo = pathId;
                break;
            }
        }
        if (rootGo is null)
            return null;

        var extractor = new FacilityModelExtractor(dataDirectory, path, file, workspace) { IncludeSkin = true };
        var model = extractor.Extract(rootGo.Value);

        // The clips: the first Animation component on the root (the full-set walking figures carry it there).
        var clips = new Dictionary<string, FigureClip>(StringComparer.Ordinal);
        var order = new List<string>();
        var unreadable = 0;
        var wrap = 0;
        var byPathId = new Dictionary<long, ObjectEntry>();
        foreach (var obj in file.Objects)
            byPathId[obj.PathId] = obj;
        ClassOf classOf = o => o.TypeId >= 0 && o.TypeId < file.Types.Count ? file.Types[o.TypeId].ClassId : -1;
        if (hierarchy.GameObjectsByPathId.TryGetValue(rootGo.Value, out var rootObject))
        {
            foreach (var (fileId, componentPathId) in rootObject.Components)
            {
                if (fileId != 0 || !byPathId.TryGetValue(componentPathId, out var component) || classOf(component) != FigureClipParser.AnimationComponentClassId)
                    continue;
                var bytes = file.ReadObjectBytes(component);
                wrap = BitConverter.ToInt32(bytes, bytes.Length - 12);
                foreach (var (slotFile, slotPath) in FigureClipParser.ParseAnimationClipSlots(bytes))
                {
                    if (slotFile != 0 || slotPath == 0 || !byPathId.TryGetValue(slotPath, out var clipObject) || classOf(clipObject) != FigureClipParser.AnimationClipClassId)
                    {
                        unreadable++;
                        continue;
                    }
                    var clip = FigureClipParser.ParseClip(file.ReadObjectBytes(clipObject));
                    if (clip is null)
                    {
                        unreadable++;
                        continue;
                    }
                    if (clips.TryAdd(clip.Name, clip))
                        order.Add(clip.Name);
                }
                break;
            }
        }

        var nonLegacySeen = 0;
        if (includeNonLegacy)
        {
            // The in-cockpit figures play non-legacy clips through an Animator (docs/30 section 7). Every non-legacy clip of the file whose path hashes all resolve
            // against this prefab's nodes is one of the figure's (docs/30 section 5.4); legacy slots (a null one on these roots) are not involved.
            var paths = new CrewFigureModel { Model = model }.NodePaths();
            var hashes = new HashSet<uint>();
            foreach (var path2 in paths)
                hashes.Add(PathHash.Crc32(path2));
            foreach (var (clipObject, _) in file.EnumerateByClassId(FigureClipParser.AnimationClipClassId))
            {
                var mecanim = FigureClipParser.ParseNonLegacy(file.ReadObjectBytes(clipObject));
                if (mecanim is null)
                    continue;
                nonLegacySeen++;
                var bound = mecanim.Bindings.Any(b => b.IsTransform);
                foreach (var binding in mecanim.Bindings)
                {
                    if (!hashes.Contains(binding.PathHash))
                    {
                        bound = false;
                        break;
                    }
                }
                if (bound && !clips.ContainsKey(mecanim.Name))
                {
                    clips[mecanim.Name] = mecanim.ToFigureClip(paths);
                    order.Add(mecanim.Name);
                }
            }
        }

        return new CrewFigureModel
        {
            Name = rootName,
            Model = model,
            NonLegacyClipsSeen = nonLegacySeen,
            Clips = clips,
            ClipOrder = order,
            UnreadableSlots = unreadable,
            ComponentWrapMode = wrap,
        };
    }

    private delegate int ClassOf(ObjectEntry entry);
}
