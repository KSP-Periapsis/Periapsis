// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts;

/// <summary>
/// What the planted flag's part says about its own deployment (plan 1561, docs/31): the <c>FlagSite</c> module's <c>deployVisibilityDelay</c> (seconds after planting
/// before the flag shows) and the <c>FlagDecal</c> module's <c>textureQuadName</c> (the model object whose material takes the flag picture). Both are read from the
/// install's <c>Prebuilt/flag.cfg</c> through the part catalogue; nothing is chosen here.
/// </summary>
public sealed class FlagSiteData
{
    /// <summary>The planted flag's part name a loader byte-matches.</summary>
    public const string PartName = "flag";

    /// <summary>The module name a loader byte-matches.</summary>
    public const string ModuleName = "FlagSite";

    private FlagSiteData(double deployVisibilityDelaySeconds, IReadOnlyList<string> clothObjectNames)
    {
        DeployVisibilityDelaySeconds = deployVisibilityDelaySeconds;
        ClothObjectNames = clothObjectNames;
    }

    /// <summary>Seconds after planting before the flag is drawn (<c>deployVisibilityDelay</c>); 0 when the module does not say.</summary>
    public double DeployVisibilityDelaySeconds { get; }

    /// <summary>The model objects whose material shows the flag picture (<c>textureQuadName</c> of the part's <c>FlagDecal</c> module); empty when it has none.</summary>
    public IReadOnlyList<string> ClothObjectNames { get; }

    /// <summary>The data of the catalogue's part named <see cref="PartName"/>, or null when the catalogue has no such part.</summary>
    public static FlagSiteData? Read(PartCatalogue catalogue)
    {
        if (catalogue is null)
            throw new ArgumentNullException(nameof(catalogue));
        return catalogue.TryGet(PartName, out var part) && part is not null ? ReadPart(part) : null;
    }

    /// <summary>The data of one part definition (its <c>FlagSite</c> and <c>FlagDecal</c> modules).</summary>
    public static FlagSiteData ReadPart(PartDefinition part)
    {
        if (part is null)
            throw new ArgumentNullException(nameof(part));
        var delay = 0.0;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var module = node.GetValues("name");
            if (module.Count == 0 || !string.Equals(module[0], ModuleName, StringComparison.Ordinal))
                continue;
            foreach (var value in node.GetValues("deployVisibilityDelay"))
            {
                if (double.TryParse(value.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds >= 0.0)
                    delay = seconds;
            }
        }
        var cloth = FlagDecalData.ReadPart(part)?.QuadNames ?? Array.Empty<string>();
        return new FlagSiteData(delay, cloth);
    }
}
