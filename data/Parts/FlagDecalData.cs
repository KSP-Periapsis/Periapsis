// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>
/// The flag decal of a part (plan 350, docs/31): <c>MODULE { name = FlagDecal  textureQuadName = &lt;object&gt; }</c> names the model object
/// whose material shows the craft's flag. 36 part configs of the reference install carry the module, one quad name each (some twice).
/// </summary>
public sealed class FlagDecalData
{
    /// <summary>The module name a loader byte-matches.</summary>
    public const string ModuleName = "FlagDecal";

    private FlagDecalData(IReadOnlyList<string> quadNames) => QuadNames = quadNames;

    /// <summary>The model object names (<c>textureQuadName</c>), in config order, without repeats.</summary>
    public IReadOnlyList<string> QuadNames { get; }

    /// <summary>The decal data of <paramref name="part"/>, or null when it has no <c>FlagDecal</c> module naming a quad.</summary>
    public static FlagDecalData? ReadPart(PartDefinition part)
    {
        if (part is null)
            throw new ArgumentNullException(nameof(part));
        List<string>? names = null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var module = node.GetValues("name");
            if (module.Count == 0 || !string.Equals(module[0], ModuleName, StringComparison.Ordinal))
                continue;
            foreach (var quad in node.GetValues("textureQuadName"))
            {
                var name = quad.Trim();
                if (name.Length == 0)
                    continue;
                names ??= new List<string>();
                if (!names.Contains(name, StringComparer.Ordinal))
                    names.Add(name);
            }
        }
        return names is null ? null : new FlagDecalData(names);
    }
}
