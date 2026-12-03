// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;

namespace Periapsis.Sim.World;

/// <summary>
/// Plan 2053: the mods' toolbar buttons the flight tool rail does not show, as data. A row names a button's owner (its type, the part of its key after the
/// index: <c>toolbar/7/MuMech.MechJebModuleMenu</c> is owner <c>MuMech.MechJebModuleMenu</c>) and the reason. The button stays in the provider's list (the
/// mod keeps it and a press still reaches it); only the rail skips it. Owner is matched, not the key, because the key carries the button's index in the
/// toolbar, which moves when another mod's button is added first.
/// </summary>
public static class ExternalToolbarRail
{
    /// <summary>The hidden buttons: owner and reason.</summary>
    public static readonly IReadOnlyList<(string Owner, string Reason)> Hidden = new (string, string)[]
    {
        ("MuMech.MechJebModuleMenu",
            "MechJeb's own on-screen MechJeb tab opens the same menu, so its rail button duplicates it (owner decision, 2026-11-25)."),
    };

    /// <summary>The buttons the rail shows: <paramref name="buttons"/> without the rows of <see cref="Hidden"/>, in the same order.</summary>
    public static IReadOnlyList<ExternalToolbarButton> Shown(IReadOnlyList<ExternalToolbarButton> buttons) =>
        buttons.Where(b => !IsHidden(b.Owner)).ToList();

    /// <summary>True when a button of <paramref name="owner"/> is listed in <see cref="Hidden"/>.</summary>
    public static bool IsHidden(string owner) => Hidden.Any(h => string.Equals(h.Owner, owner, StringComparison.Ordinal));
}
