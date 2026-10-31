// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Config;

namespace Periapsis.Data.Interior;

/// <summary>
/// A prop of an internal space (plan 403): the <c>PROP</c> node of a <c>Props</c> folder. Its model is the <c>MODEL</c> block's, or, with none, the <c>model.mu</c> beside the config
/// (<c>docs/32-internal-spaces.md</c> section 3). An instrument's <c>MODULE</c>s (such as <c>InternalNavBall</c>) are kept as config nodes in <see cref="Modules"/>; the Godot head moves the gauges it knows (plan 787).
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
        var modules = new List<ConfigNode>();
        foreach (var child in node.Nodes)
        {
            if (child.Name == "MODULE")
                modules.Add(child);
        }
        return new InternalPropDefinition(name!, model, configDirectory) { Modules = modules };
    }

    /// <summary>The prop's <c>MODULE</c> nodes in file order (plan 787); the head reads the gauges it knows (<c>name</c> says which) and ignores the rest.</summary>
    public IReadOnlyList<ConfigNode> Modules { get; private init; } = Array.Empty<ConfigNode>();

    /// <summary>The first value of <paramref name="key"/> in a module node, trimmed, or null.</summary>
    public static string? Value(ConfigNode node, string key) => InternalSpaceDefinition.First(node, key);

    /// <summary>A module's <paramref name="key"/> as <paramref name="count"/> comma-separated numbers; <paramref name="fallback"/> where missing.</summary>
    public static float[] Numbers(ConfigNode node, string key, int count, float fallback) => InternalSpaceDefinition.Vector(InternalSpaceDefinition.First(node, key), count, fallback);

    /// <summary>Parses "a, b, c" into <paramref name="count"/> numbers; <paramref name="fallback"/> where missing.</summary>
    public static float[] Numbers(string? text, int count, float fallback) => InternalSpaceDefinition.Vector(text, count, fallback);

    /// <summary>The <c>inc = angle, value</c> pairs of a module's <c>increments</c> node: a dial's needle angle (degrees) against the reading it points at. Empty when there is none.</summary>
    public static IReadOnlyList<(double Angle, double Value)> Increments(ConfigNode module)
    {
        var list = new List<(double, double)>();
        foreach (var node in module.Nodes)
        {
            if (node.Name != "increments")
                continue;
            foreach (var line in node.GetValues("inc"))
            {
                var parts = line.Split(',');
                if (parts.Length == 2
                    && double.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var angle)
                    && double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var value))
                    list.Add((angle, value));
            }
        }
        return list;
    }
}
