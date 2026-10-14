// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Resources;

/// <summary>
/// Minimal local tank supply policy (design subset — not full stock <c>flowMode</c> graph).
/// See <see cref="ResourceInventory.Drain"/> for priority rules.
/// </summary>
public enum ResourceFlowMode
{
    /// <summary>Tank cannot supply thrusters / drain requests.</summary>
    NoFlow = 0,

    /// <summary>Any matching tank in list order (default; matches prior drain behaviour).</summary>
    AllVessel = 1,

    /// <summary>
    /// Prefer tanks whose <see cref="ResourceTank.Stage"/> equals vessel
    /// <see cref="ResourceInventory.CurrentStage"/>; then lower stages; then list order.
    /// </summary>
    StagePriority = 2,

    /// <summary>
    /// Own feed section only (plan 046 Phase B). Tanks on the engine's side of any decoupler
    /// edge. Maps to stock <c>STACK_PRIORITY_SEARCH</c>.
    /// </summary>
    StackPrioritySearch = 3,
}

/// <summary>Map stock-like <c>flowMode</c> tokens to the local enum subset.</summary>
public static class ResourceFlowModeParser
{
    /// <summary>
    /// Parse a token. Known: <c>NO_FLOW</c>, <c>ALL_VESSEL</c>, <c>STAGE_PRIORITY_FLOW</c>
    /// (case-insensitive). Unknown → <see cref="ResourceFlowMode.AllVessel"/> and optional warning.
    /// </summary>
    public static ResourceFlowMode Parse(string? token, out string? warning)
    {
        warning = null;
        if (string.IsNullOrWhiteSpace(token))
        {
            warning = "Empty flowMode token; defaulting to AllVessel.";
            return ResourceFlowMode.AllVessel;
        }

        var t = token.Trim();
        if (t.Equals("NO_FLOW", StringComparison.OrdinalIgnoreCase)
            || t.Equals(nameof(ResourceFlowMode.NoFlow), StringComparison.OrdinalIgnoreCase))
            return ResourceFlowMode.NoFlow;

        if (t.Equals("ALL_VESSEL", StringComparison.OrdinalIgnoreCase)
            || t.Equals(nameof(ResourceFlowMode.AllVessel), StringComparison.OrdinalIgnoreCase))
            return ResourceFlowMode.AllVessel;

        if (t.Equals("STAGE_PRIORITY_FLOW", StringComparison.OrdinalIgnoreCase)
            || t.Equals("STAGE_PRIORITY", StringComparison.OrdinalIgnoreCase)
            || t.Equals(nameof(ResourceFlowMode.StagePriority), StringComparison.OrdinalIgnoreCase))
            return ResourceFlowMode.StagePriority;

        if (t.Equals("STACK_PRIORITY_SEARCH", StringComparison.OrdinalIgnoreCase)
            || t.Equals(nameof(ResourceFlowMode.StackPrioritySearch), StringComparison.OrdinalIgnoreCase))
            return ResourceFlowMode.StackPrioritySearch;

        warning = $"Unknown flowMode '{token}'; defaulting to AllVessel.";
        return ResourceFlowMode.AllVessel;
    }

    /// <summary>Parse without warning out-parameter.</summary>
    public static ResourceFlowMode Parse(string? token) => Parse(token, out _);
}
