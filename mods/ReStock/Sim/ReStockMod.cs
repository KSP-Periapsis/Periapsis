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
    public IReadOnlyList<string> HiddenObjects(PartDefinition part) => DepthMaskData.MaskTransforms(part);
}
