// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>How <see cref="PartModelPathResolver"/> arrived at the file it returned.</summary>
public enum PartModelSource
{
    /// <summary>The path the config names (<c>model</c>, <c>MODEL { model }</c> or <c>mesh</c>), whether or not the file exists.</summary>
    Named,

    /// <summary>The named file was missing; the same name with <c>_v2</c> on the folder and the file exists.</summary>
    V2Fallback,

    /// <summary>A <c>mesh</c> key did not resolve; the part's folder holds exactly one <c>.mu</c> and that is used (docs/21 §2.3).</summary>
    SingleMuFallback,
}

/// <summary>The resolved model file of a part, the config text it came from, and which rule produced it.</summary>
/// <param name="Path">Absolute path. For <see cref="PartModelSource.Named"/> the file may not exist.</param>
/// <param name="Reference">The raw <c>model</c> / <c>mesh</c> value from the config.</param>
/// <param name="Source">The rule that produced <paramref name="Path"/>.</param>
public readonly record struct PartModelResolution(string Path, string Reference, PartModelSource Source);

/// <summary>
/// Which <c>.mu</c> file a part uses. One rule for every presentation head (plan 259); it used to be written twice.
/// Rule order, first hit wins:
/// <list type="number">
///   <item>a PART-level <c>model</c> key: GameData-rooted, forward slashes, no extension, <c>.mu</c> appended;</item>
///   <item>a <c>model</c> key inside the first <c>MODEL</c> child that has one: the same form;</item>
///   <item>the legacy <c>mesh</c> key: relative to the part's config folder, <c>.mu</c> appended when it has no extension.</item>
/// </list>
/// If the named file is missing, the folder and file are tried with <c>_v2</c> appended; a <c>mesh</c> key then falls
/// back to the part's folder if it holds exactly one <c>.mu</c>. When nothing exists the named path is returned anyway,
/// so the caller can report what it looked for. This type does no logging; <see cref="PartModelResolution.Source"/> and
/// <see cref="PartModelResolution.Reference"/> carry what a caller needs to log.
/// </summary>
public static class PartModelPathResolver
{
    /// <summary>Finds the PART node whose <c>name</c> equals <paramref name="partName"/>, searching nested nodes.</summary>
    public static ConfigNode? FindPartNode(IEnumerable<ConfigNode> nodes, string partName)
    {
        foreach (var node in nodes)
        {
            if (node.Name == PartDefinition.NodeName)
            {
                var names = node.GetValues("name");
                if (names.Count > 0 && names[0] == partName)
                    return node;
            }
            var found = FindPartNode(node.Nodes, partName);
            if (found is not null)
                return found;
        }
        return null;
    }

    /// <summary>
    /// Resolves from a parsed <see cref="PartDefinition"/>. A definition built from a file carries its
    /// <see cref="PartDefinition.ConfigDirectory"/>; one built from text does not, and a <c>mesh</c> key is then taken
    /// relative to the GameData root.
    /// </summary>
    public static PartModelResolution? Resolve(PartDefinition definition, string gameDataPath)
    {
        var node = definition.SourceNode;
        if (node.Name != PartDefinition.NodeName)
            node = FirstPartNode(node) ?? node;
        return Resolve(node, definition.ConfigDirectory ?? gameDataPath, gameDataPath);
    }

    /// <summary>Resolves from a PART node, the folder its config file sits in, and the GameData root. Null when the node names no model.</summary>
    public static PartModelResolution? Resolve(ConfigNode partNode, string configDirectory, string gameDataPath)
    {
        var (reference, isMesh) = ModelReference(partNode);
        if (string.IsNullOrEmpty(reference))
            return null;

        var relative = reference!.Replace('/', Path.DirectorySeparatorChar);
        if (isMesh)
        {
            var full = Path.Combine(configDirectory, relative);
            if (string.IsNullOrEmpty(Path.GetExtension(relative)))
                full += ".mu";
            if (File.Exists(full))
                return new PartModelResolution(full, reference, PartModelSource.Named);

            var v2 = V2Path(full, keepExtension: true);
            if (File.Exists(v2))
                return new PartModelResolution(v2, reference, PartModelSource.V2Fallback);

            var single = Directory.Exists(configDirectory) ? Directory.GetFiles(configDirectory, "*.mu") : Array.Empty<string>();
            return single.Length == 1
                ? new PartModelResolution(single[0], reference, PartModelSource.SingleMuFallback)
                : new PartModelResolution(full, reference, PartModelSource.Named);
        }

        var model = Path.Combine(gameDataPath, relative + ".mu");
        if (File.Exists(model))
            return new PartModelResolution(model, reference, PartModelSource.Named);
        var modelV2 = V2Path(model, keepExtension: false);
        return File.Exists(modelV2)
            ? new PartModelResolution(modelV2, reference, PartModelSource.V2Fallback)
            : new PartModelResolution(model, reference, PartModelSource.Named);
    }

    private static (string? Reference, bool IsMesh) ModelReference(ConfigNode part)
    {
        var direct = part.GetValues("model");
        if (direct.Count > 0 && !string.IsNullOrEmpty(direct[0]))
            return (direct[0], false);

        foreach (var child in part.Nodes)
        {
            if (child.Name != "MODEL")
                continue;
            var inner = child.GetValues("model");
            if (inner.Count > 0 && !string.IsNullOrEmpty(inner[0]))
                return (inner[0], false);
        }

        var mesh = part.GetValues("mesh");
        if (mesh.Count > 0 && !string.IsNullOrEmpty(mesh[0]))
            return (mesh[0], true);
        return (null, false);
    }

    /// <summary>The path with <c>_v2</c> appended to the folder and to the file name (before the extension).</summary>
    private static string V2Path(string path, bool keepExtension)
    {
        var dir = Path.GetDirectoryName(path) ?? string.Empty;
        var parent = Path.GetDirectoryName(dir) ?? string.Empty;
        var folder = Path.GetFileName(dir);
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = keepExtension ? Path.GetExtension(path) : ".mu";
        return Path.Combine(parent, folder + "_v2", name + "_v2" + ext);
    }

    private static ConfigNode? FirstPartNode(ConfigNode node)
    {
        if (node.Name == PartDefinition.NodeName)
            return node;
        foreach (var child in node.Nodes)
        {
            var found = FirstPartNode(child);
            if (found is not null)
                return found;
        }
        return null;
    }
}
