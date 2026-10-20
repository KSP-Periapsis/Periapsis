// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Interior;

/// <summary>
/// The internal spaces and props of the player's install (plan 403): every <c>INTERNAL</c> node in a <c>Spaces</c> folder and every <c>PROP</c> node in a <c>Props</c> folder under
/// GameData (the stock folder and each expansion's). Read on first use, when a person goes to a first-person view, never at start-up; nothing of it is kept in the repository.
/// A part names its space with an <c>INTERNAL</c> block (<see cref="InternalNameOf"/>).
/// </summary>
public sealed class InternalSpaceCatalogue
{
    private readonly Dictionary<string, InternalSpaceDefinition> _spaces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InternalPropDefinition> _props = new(StringComparer.Ordinal);

    /// <summary>The spaces by name.</summary>
    public IReadOnlyDictionary<string, InternalSpaceDefinition> Spaces => _spaces;

    /// <summary>The props by name.</summary>
    public IReadOnlyDictionary<string, InternalPropDefinition> Props => _props;

    /// <summary>Config files that did not parse (path and message).</summary>
    public List<string> Errors { get; } = new();

    /// <summary>The name of the internal space a part asks for (its <c>INTERNAL</c> block's <c>name</c>), or null for a part with none.</summary>
    public static string? InternalNameOf(PartDefinition? definition)
    {
        if (definition is null)
            return null;
        var node = definition.SourceNode;
        if (node.Name != PartDefinition.NodeName)
            node = FirstPart(node) ?? node;
        foreach (var child in node.Nodes)
        {
            if (child.Name == "INTERNAL" && InternalSpaceDefinition.First(child, "name") is { Length: > 0 } name)
                return name;
        }
        return null;
    }

    /// <summary>Reads the <c>Spaces</c> and <c>Props</c> folders under <paramref name="gameDataDirectory"/>.</summary>
    public static InternalSpaceCatalogue Load(string gameDataDirectory)
    {
        var catalogue = new InternalSpaceCatalogue();
        if (!Directory.Exists(gameDataDirectory))
            return catalogue;
        foreach (var folder in FoldersNamed(gameDataDirectory, "Spaces"))
            catalogue.ReadFolder(folder, spaces: true);
        foreach (var folder in FoldersNamed(gameDataDirectory, "Props"))
            catalogue.ReadFolder(folder, spaces: false);
        return catalogue;
    }

    /// <summary>The folders called <paramref name="name"/> one or two levels under GameData (<c>Squad/Spaces</c>, <c>SquadExpansion/MakingHistory/Spaces</c>).</summary>
    private static IEnumerable<string> FoldersNamed(string gameData, string name)
    {
        foreach (var top in Directory.EnumerateDirectories(gameData))
        {
            var direct = Path.Combine(top, name);
            if (Directory.Exists(direct))
                yield return direct;
            foreach (var second in Directory.EnumerateDirectories(top))
            {
                var nested = Path.Combine(second, name);
                if (Directory.Exists(nested))
                    yield return nested;
            }
        }
    }

    private void ReadFolder(string folder, bool spaces)
    {
        foreach (var path in Directory.EnumerateFiles(folder, "*.cfg", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var result = ConfigParser.ParseFile(path);
                if (!result.Success || result.File is null)
                {
                    Errors.Add(path + ": parse failed");
                    continue;
                }
                var directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? folder;
                foreach (var node in result.File.Nodes)
                {
                    if (spaces && node.Name == "INTERNAL" && InternalSpaceDefinition.FromNode(node, directory) is { } space)
                        _spaces.TryAdd(space.Name, space);
                    else if (!spaces && node.Name == "PROP" && InternalPropDefinition.FromNode(node, directory) is { } prop)
                        _props.TryAdd(prop.Name, prop);
                }
            }
            catch (Exception ex)
            {
                Errors.Add(path + ": " + ex.Message);
            }
        }
    }

    public bool TryGetSpace(string name, out InternalSpaceDefinition space) => _spaces.TryGetValue(name, out space!);

    public bool TryGetProp(string name, out InternalPropDefinition prop) => _props.TryGetValue(name, out prop!);

    /// <summary>The model file of a space's model block under <paramref name="gameDataDirectory"/>, or null when it is missing.</summary>
    public static string? ResolveModelPath(InternalModelRef model, string gameDataDirectory)
    {
        var path = Path.Combine(gameDataDirectory, model.Model.Replace('/', Path.DirectorySeparatorChar)) + ".mu";
        return File.Exists(path) ? path : null;
    }

    /// <summary>
    /// The model files of a space, in file order, overlay models left out: each <c>MODEL</c> block's, or, for a space with no <c>MODEL</c> block at all (the deprecated first pod's), the
    /// <c>model.mu</c> beside the config (docs/32 section 2). A block whose file is missing has a null path.
    /// </summary>
    public static IReadOnlyList<(InternalModelRef? Block, string? Path)> ModelFiles(InternalSpaceDefinition space, string gameDataDirectory)
    {
        var list = new List<(InternalModelRef?, string?)>();
        foreach (var block in space.Models)
        {
            if (!block.IsOverlay)
                list.Add((block, ResolveModelPath(block, gameDataDirectory)));
        }
        if (space.Models.Count == 0)
        {
            var beside = Path.Combine(space.ConfigDirectory, "model.mu");
            list.Add((null, File.Exists(beside) ? beside : null));
        }
        return list;
    }

    private static ConfigNode? FirstPart(ConfigNode node)
    {
        if (node.Name == PartDefinition.NodeName)
            return node;
        foreach (var child in node.Nodes)
        {
            if (FirstPart(child) is { } found)
                return found;
        }
        return null;
    }
}
