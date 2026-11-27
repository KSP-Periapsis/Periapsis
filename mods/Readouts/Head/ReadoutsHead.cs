// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.GodotHead.Mods;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Mod.Readouts.Head;

/// <summary>
/// Plan 2029: the flight readouts' head, the entry point the core finds through <see cref="IPeriapsisModHead"/> (the <c>ModHeads</c> registry lists every mod head
/// assembly beside the program, unless its mod is switched off). It contributes two flight panels, the altitude box (<see cref="AltitudeReadoutPanel"/>, plan 2082) and
/// the orbit and thrust box (<see cref="OrbitReadoutPanel"/>), the
/// <c>readouts</c> harness scenario (<see cref="ReadoutsCheck"/>), and no tool and no request: the readouts only show what the session already reports.
/// </summary>
/// <remarks>
/// <b>How the core uses it.</b> The flight's layout asks <see cref="ModFlightPanels"/> for the panels, adds each to its layer, places them (<see cref="IModFlightPanel.Place"/>)
/// and gives them the snapshot every frame (<see cref="IModFlightPanel.Refresh"/>). Nothing in the core names this class or the box.
/// </remarks>
public sealed class ReadoutsHead : IModUiHead
{
    /// <summary>The panels the head draws: built once, so the layout and the refresh see the same boxes.</summary>
    private readonly AltitudeReadoutPanel _altitude = new();

    /// <summary>The orbit and thrust box, built once with the altitude box.</summary>
    private readonly OrbitReadoutPanel _orbit = new();

    /// <summary>The head's name for the mods report.</summary>
    public string Name => "Readouts";

    /// <summary>The mod's id: the requests of this mod (none today) would be handed to this head under it.</summary>
    public string ModId => ReadoutsMod.ModId;

    /// <summary>No tool: the readouts have no rail button, so the mod adds none to the rails.</summary>
    public IReadOnlyList<ModToolContribution> Tools { get; } = Array.Empty<ModToolContribution>();

    /// <summary>The flight panels the head draws: the altitude box (left of the centre) and the orbit and thrust box (right of it).</summary>
    public IReadOnlyList<IModFlightPanel> FlightPanels => new IModFlightPanel[] { _altitude, _orbit };

    /// <summary>The harness scenario the head adds: <c>readouts</c>, a flight check of the boxes' texts and their picture.</summary>
    public IReadOnlyList<ModHarnessScenario> Scenarios { get; } = new[]
    {
        new ModHarnessScenario(ReadoutsCheck.Scenario, ReadoutsCheck.ScenarioSeconds, host => new ReadoutsCheck(host)),
    };
}
