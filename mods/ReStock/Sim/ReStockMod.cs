// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;
using Periapsis.Data.Parts;

namespace Periapsis.Mod.ReStock;

/// <summary>
/// Plan 1522 (ADR-019): ReStock's registration. The module names are data literals the configs must byte-match.
/// </summary>
public sealed class ReStockMod : IPeriapsisMod
{
    /// <inheritdoc />
    public string Name => "ReStock";

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> Aliases => ReStockAliases.Table;

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ModNote> CompatibilityNotes { get; } = new Dictionary<string, ModNote>(StringComparer.OrdinalIgnoreCase)
    {
        ["ReStock"] = new(ModStatus.WorksWithGaps, "Replacement models and textures of stock parts (patches, no parts of its own): visual bugs of modded part models are open under plan 1472. Its plugin modules are inert (see ReStockPlus).", "660, 1471, 1472"),
        ["ReStockPlus"] = new(ModStatus.WorksWithGaps, "Cosmetic modules inert on 25 parts: depth mask, fairing materials, RCS glow, enhanced light, constraints. Visual bugs of modded part models are open under plan 1472.", "1471, 1472"),
    };

    /// <inheritdoc />
    public IReadOnlyList<string> HiddenObjects(PartDefinition part) => DepthMaskData.MaskTransforms(part);
}
