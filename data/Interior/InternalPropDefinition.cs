// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Config;

namespace Periapsis.Data.Interior;

/// <summary>
/// A prop of an internal space (plan 403): the <c>PROP</c> node of a <c>Props</c> folder. Its model is the <c>MODEL</c> block's, or, with none, the <c>model.mu</c> beside the config
/// (<c>docs/32-internal-spaces.md</c> section 3). An instrument's own behaviour (the <c>MODULE</c>s such as <c>InternalNavBall</c>) is not read: a prop is drawn at rest.
/// </summary>
public sealed class InternalPropDefinition
{
    public InternalPropDefinition(string name, InternalModelRef? model, string configDirectory)
    {
        Name = name;
        Model = model;
        ConfigDirectory = configDirectory;
    }

    public string Name { get; }

    /// <summary>The <c>MODEL</c> block, or null when the prop's model is the <c>model.mu</c> beside the config.</summary>
    public InternalModelRef? Model { get; }

    public string ConfigDirectory { get; }

    /// <summary>The model file of the prop under <paramref name="gameDataDirectory"/>, or null when there is none.</summary>
    public string? ResolveModelPath(string gameDataDirectory)
    {
        if (Model is { } block)
        {
            var path = Path.Combine(gameDataDirectory, block.Model.Replace('/', Path.DirectorySeparatorChar)) + ".mu";
            return File.Exists(path) ? path : null;
        }
        var beside = Path.Combine(ConfigDirectory, "model.mu");
        return File.Exists(beside) ? beside : null;
    }

    public static InternalPropDefinition? FromNode(ConfigNode node, string configDirectory)
    {
        var name = InternalSpaceDefinition.First(node, "name");
        if (string.IsNullOrEmpty(name))
            return null;
        InternalModelRef? model = null;
        foreach (var child in node.Nodes)
        {
            if (child.Name == "MODEL" && InternalSpaceDefinition.ReadModel(child) is { } block)
            {
                model = block;
                break;
            }
        }
        return new InternalPropDefinition(name!, model, configDirectory);
    }
}
