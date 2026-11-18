// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 452: the craft (and start site) a flight harness scenario uses when it is run without <c>-craft</c> / <c>-site</c>. Without one the flight had
/// no parts at all and a scenario that needs a craft failed late or, worse, passed on nothing (plan 450 missed a real crash that way). The craft is a stock
/// craft, found by its path under the install's <c>Ships</c> folder at run time, never a copied file. An explicit <c>-craft</c> or <c>-site</c> always wins.
/// </summary>
public static class HarnessDefaults
{
    /// <summary>A scenario's default craft (relative to the install root) and start site (null: the usual default, the pad).</summary>
    public readonly record struct Entry(string Craft, string? Site);

    private const string KerbalX = "Ships/VAB/Kerbal X.craft";
    private const string StationCore = "Ships/VAB/Space Station Core.craft";
    private const string SlimShuttle = "Ships/VAB/Slim Shuttle.craft"; // plan 758: a cockpit and two crew cabins, tanks and radial decouplers
    private const string Aeris = "Ships/SPH/Aeris 4A.craft";

    private static readonly Dictionary<string, Entry> Table = new(StringComparer.OrdinalIgnoreCase)
    {
        // Kerbal X on the pad.
        ["staging"] = new(KerbalX, null),
        ["forces"] = new(KerbalX, null),
        ["gimbal"] = new(KerbalX, null),
        ["gimbal-sense"] = new(KerbalX, null),
        ["fuel-flow"] = new(KerbalX, null),
        ["chute"] = new(KerbalX, null),
        ["linked"] = new(KerbalX, null),
        ["variants"] = new(KerbalX, null),
        ["heat"] = new(KerbalX, null),
        ["glow"] = new(KerbalX, null),
        ["map-plume"] = new(KerbalX, null),
        ["sound"] = new(KerbalX, null),
        ["resources"] = new(KerbalX, null),
        ["transfer"] = new(SlimShuttle, null), // plan 758
        ["partwindow"] = new(KerbalX, null),
        ["hud-layout"] = new(KerbalX, null),
        ["rail-fit"] = new(KerbalX, null), // plan 1797
        ["ascent"] = new(KerbalX, null),
        ["plumes"] = new(KerbalX, null),
        ["smoke"] = new(KerbalX, null),
        ["input"] = new(KerbalX, null),
        ["pad-idle"] = new(KerbalX, null), // plan 715
        ["launch"] = new(KerbalX, null), // plan 715
        // Kerbal X in orbit.
        ["report"] = new(KerbalX, "orbit"),
        ["vessels"] = new(KerbalX, "orbit"),
        ["burnbands"] = new(KerbalX, "orbit"),
        ["navballarc"] = new(KerbalX, "orbit"),
        ["navball"] = new(KerbalX, "orbit"),
        ["warp"] = new(KerbalX, "orbit"),
        ["map"] = new(KerbalX, "orbit"),
        ["manoeuvre"] = new(KerbalX, "orbit"),
        ["deploy"] = new(KerbalX, "orbit"),
        ["eva"] = new(KerbalX, "orbit"),
        ["asteroids"] = new(KerbalX, "orbit"), // plan 688
        ["comets"] = new(KerbalX, "orbit"), // plan 799
        // A docking port, in orbit.
        ["docking"] = new(StationCore, "orbit"),
        ["targeting"] = new(StationCore, "orbit"),
        ["targetmarker"] = new(StationCore, "orbit"), // plan 740
        ["padtarget"] = new(KerbalX, null), // plan 738: on the pad, a vessel in orbit as the target
        ["asteroid-grab"] = new(StationCore, "orbit"), // plan 697: writes its own claw probe, grabs a rock, saves, releases
        ["grapple"] = new(StationCore, "orbit"), // plan 606: the scenario writes its own craft (a probe with a grabbing unit); this is only the start craft
        // The spaceplane.
        ["surfaces"] = new(Aeris, "runway"),
        ["aero-stress"] = new(Aeris, "orbit"), // plan 1618: the scenario holds it in low, fast air itself
        ["wheels"] = new(Aeris, "runway"),
        ["gearlights"] = new(Aeris, "runway"),
        ["mirror-parity"] = new(Aeris, "runway"),
        ["turns"] = new(Aeris, "orbit"),
        ["wreck"] = new(Aeris, "orbit"), // plan 727
        ["crash"] = new(Aeris, "runway"), // plan 729: the stock plane flown into flat ground (-scenario plane|nose|big)
        // Others.
        ["rcs"] = new("Ships/VAB/Kerbal 2.craft", "orbit"),
        ["messages"] = new("Ships/VAB/Ariane 5.craft", null),
        ["landing"] = new("Ships/VAB/Two-Stage Lander.craft", "orbit"),
        ["iva"] = new("Ships/VAB/Kerbal 1.craft", null),
        ["iva-windows"] = new("Ships/VAB/Kerbal 1.craft", null),
    };

    /// <summary>The default for a (lower-case) scenario name, or null when the scenario has none.</summary>
    public static Entry? For(string? scenario)
        => scenario is not null && Table.TryGetValue(scenario, out var entry) ? entry : null;
}
