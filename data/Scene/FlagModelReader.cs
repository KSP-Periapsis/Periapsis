// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>
/// The planted flag of the install (plan 1561, docs/31 section 6): the prefab of the part named <c>flag</c> (<c>Prebuilt/flag.cfg</c>), read from <c>sharedassets0.assets</c>: its pole
/// and skinned cloth meshes, the materials and textures behind them, the two colliders, and the legacy <c>Animation</c> component that plays its deployment clip.
/// </summary>
public sealed class FlagModel
{
    /// <summary>The nodes, skinned meshes, materials, textures and the node that carries the animation (<see cref="ObjectNode.Animation"/>).</summary>
    public FacilityModelResult Model { get; init; } = new();

    /// <summary>The deployment clip (<see cref="FlagModelReader.PlantClipName"/>), the one the animation component plays on its own.</summary>
    public FigureClip PlantClip { get; init; } = null!;

    /// <summary>The object that carries the animation component (the clip's curve paths are names from it).</summary>
    public ObjectNode AnimationOwner { get; init; } = null!;
}

/// <summary>Reads the planted flag's prefab (docs/31 section 6): the one root object named <c>flag</c> whose animation holds a clip named <c>flag_plant</c>.</summary>
public static class FlagModelReader
{
    /// <summary>The player file the prefab is in.</summary>
    public const string FileName = "sharedassets0.assets";

    /// <summary>The prefab root's name (the part's name).</summary>
    public const string RootName = "flag";

    /// <summary>The deployment clip's name in the data.</summary>
    public const string PlantClipName = "flag_plant";

    /// <summary>Reads the prefab from the data folder (<c>KSP_x64_Data</c>), or null when the file or the prefab is not there.</summary>
    public static FlagModel? Read(string dataDirectory)
    {
        Guard.ThrowIfNullOrEmpty(dataDirectory);
        var path = Path.Combine(dataDirectory, FileName);
        if (!File.Exists(path))
            return null;
        using var workspace = new AssetWorkspace(dataDirectory);
        using var file = SerializedFile.Open(path);
        var hierarchy = SceneHierarchy.Build(file);
        var extractor = new FacilityModelExtractor(dataDirectory, path, file, workspace) { IncludeSkin = true, IncludeAnimation = true };
        foreach (var (pathId, _) in hierarchy.FindGameObjectsByName(n => string.Equals(n, RootName, StringComparison.Ordinal)))
        {
            // Roots only: the install has other objects called "flag" (parts of other prefabs), which hang from a parent.
            if (hierarchy.GetTransformOfGameObject(pathId) is not { } transform || transform.Father.PathId != 0)
                continue;
            var result = extractor.Extract(pathId);
            if (result.RootNode is not { } root || FindOwner(root) is not { } owner)
                continue;
            return new FlagModel { Model = result, AnimationOwner = owner, PlantClip = owner.Animation!.Find(PlantClipName)! };
        }
        return null;
    }

    private static ObjectNode? FindOwner(ObjectNode node)
    {
        if (node.Animation is { } animation && animation.Find(PlantClipName) is not null)
            return node;
        foreach (var child in node.Children)
        {
            if (FindOwner(child) is { } found)
                return found;
        }
        return null;
    }
}
