// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>What drives one glow animation of a part (plan 295).</summary>
public enum GlowDriverKind
{
    /// <summary>A throttle animation (<c>FXModuleAnimateThrottle</c> with <c>dependOnThrottle</c>): the clip position follows the thrust fraction while the engine runs.</summary>
    EngineThrottle,

    /// <summary>An engine state animation (<c>FXModuleAnimateThrottle</c> without <c>dependOnThrottle</c>): the clip is at its end while the engine runs and at its start while it does not.</summary>
    EngineState,

    /// <summary>A heat animation (<c>ModuleAnimateHeat</c> <c>ThermalAnim</c>): the clip position follows the part's temperature.</summary>
    Heat,

    /// <summary>A light's own animation (<c>ModuleLight</c> <c>animationName</c>, plan 373): the clip position is the light's brightness 0..1, already faded, so it has no lag of its own.</summary>
    LightSwitch,

    /// <summary>Plan 1403: a module's own state position 0..1, integrated by the sim and carried in the snapshot (<c>RenderPartSnapshot.ModuleState</c>): a deployable engine's shroud animation. Not lagged by the head.</summary>
    ModuleState,

    /// <summary>Plan 1403: the clip is at its start while the part's engine runs in the mode named by <see cref="GlowDriverSpec.EngineName"/> and at its end in the other mode (a multi-state engine's reverser or nozzle animation).</summary>
    EngineMode,

    /// <summary>Plan 1440: the position is a scalar the sim works out per colour animator (<see cref="GlowDriverSpec.ScalarId"/>): a heat loop's temperature over the radiator's range, or a resource's fill. Not lagged by the head.</summary>
    Scalar,
}

/// <summary>
/// Plan 1403: a material colour a driver sets (<c>ModuleColorChanger</c>-style): the shader property and three curves of the driver's position 0..1 (the curves' own time axis).
/// <paramref name="IncludedRenderer"/> restricts it to the renderer of that name (plan 1447, <paramref name="IncludeDescendants"/>: to every mesh below an object of that name), <paramref name="ExcludedRenderer"/> leaves that renderer out (both null: every surface that carries an emissive mask).
/// </summary>
public sealed record ColourDriver(string Property, Periapsis.Sim.Curves.HermiteCurve? Red, Periapsis.Sim.Curves.HermiteCurve? Green, Periapsis.Sim.Curves.HermiteCurve? Blue, string? IncludedRenderer, string? ExcludedRenderer, bool IncludeDescendants = false, int NodeIndex = -1)
{
    /// <summary>Plan 1452: when 0 or more, only the object that is the n-th (depth first, model order) of those named <see cref="IncludedRenderer"/> is coloured (one nozzle of an RCS block); -1 colours every one.</summary>
    /// <summary>True when the property is the surface's base colour (an unlit tint) rather than its emissive colour.</summary>
    public bool DrivesBaseColor => !string.Equals(Property, "_EmissiveColor", StringComparison.Ordinal);
}

/// <summary>One animation of a part that a runtime input drives (plan 295, docs of the plan: census).</summary>
/// <param name="Kind">What drives it.</param>
/// <param name="ClipName">The model animation clip it plays.</param>
/// <param name="ResponseSpeed">The config's <c>responseSpeed</c> (0 for a heat animation, which has none).</param>
/// <param name="EngineName">The config's <c>engineName</c> (plan 501): the engine mode the module follows (a turbojet's <c>Dry</c> and <c>Wet</c> modes each have their own nozzle clip and the heat clip is the <c>Wet</c> one), or null for every mode.</param>
/// <param name="PlaysByPosition">False when the module says <c>affectTime = false</c> (the turbofan's fan spin: the config sets a speed, not a position); such a clip is not played by position (plan 501).</param>
/// <param name="AnimRate">Plan 1447: a colour animator's own <c>animRate</c> (position units per second, the published colour changers move linearly at it); 0 follows the scalar at once. Read by <see cref="GlowDriverKind.Scalar"/> channels only.</param>
public readonly record struct GlowDriverSpec(GlowDriverKind Kind, string ClipName, double ResponseSpeed, string? EngineName = null, bool PlaysByPosition = true, ColourDriver? Colour = null, string? ScalarId = null, double AnimRate = 0.0);

/// <summary>Plan 1447: one look-at constraint of a part (<c>ModuleAdvancedLookAtConstraint</c>'s <c>CONSTRAINLOOKFX</c>): the model transform <paramref name="Rotator"/> is turned every frame to aim at the model transform <paramref name="Target"/>.</summary>
public readonly record struct LookConstraintSpec(string Rotator, string Target);

/// <summary>
/// Plan 1464: one rotor of a propeller or lift-fan module (<c>WBIPropSpinner</c>): the model transform <paramref name="Rotor"/> turns about <paramref name="AxisX"/>, <paramref name="AxisY"/>, <paramref name="AxisZ"/> (its own axes) at
/// <paramref name="RotorRpm"/> (the published source turns it by <c>rpm * 60 * dt</c> degrees, so the value is a scale, not revolutions per minute); the <paramref name="Blades"/> are shown while the rotor runs slowly and hidden
/// above <paramref name="MinThrustBlur"/> (a share 0..1 of thrust), where the <paramref name="Blurred"/> transform is shown and turned at <paramref name="BlurredRpm"/>; the rotor itself then turns <paramref name="BlurFactor"/> times faster.
/// <paramref name="SpoolSeconds"/> is how long the rotor takes to come up to speed or stop.
/// </summary>
/// <param name="FollowsEngineRotor">Plans 1484 and 1531: the rotor follows the engine's own rotor speed (the <c>@engineRpm</c> scalar of an engine with a rotor model, <see cref="Modules.EngineRotor"/>, else a spool toward running), turns <c>RotorRpm * 60 * rpm</c> degrees a second, and above <paramref name="MinThrustBlur"/> (here an RPM share) swaps to the blurred transforms.</param>
/// <param name="DuplicatedBlades">Plan 1484: with <paramref name="FollowsEngineRotor"/>, the blurred transforms are copies that sit beside the blades; the rotor itself then turns at <c>BlurredRpm * 60 * (1 + 5 * rpm)</c> degrees a second instead of a separate disc turning.</param>
public sealed record PropSpinSpec(string Rotor, IReadOnlyList<string> Blades, string? Blurred, double AxisX, double AxisY, double AxisZ, double RotorRpm, double BlurredRpm, double BlurFactor, double SpoolSeconds, double MinThrustBlur, bool FollowsEngineRotor = false, bool DuplicatedBlades = false);

/// <summary>Plan 1447: the scalar ids the session itself writes into <c>DemoFreePlaySession.ModuleScalars</c> (besides the colour animators' own <c>moduleID</c>s).</summary>
public static class ModuleScalarIds
{
    /// <summary>The part's RCS thrust fraction 0..1 (the largest duty of its nozzles); drives <c>ModuleRCSEmissive</c>.</summary>
    public const string RcsThrust = "@rcsThrust";

    /// <summary>Plan 1464: 1 while the part's engine runs (activated, fed and not held), else 0; read by a rotor spinner.</summary>
    public const string EngineRunning = "@engineRunning";

    /// <summary>Plan 1464: the part's engine output 0..1 (of its full thrust, after the limiter and the hover assist); read by a rotor spinner.</summary>
    public const string EngineThrust = "@engineThrust";

    /// <summary>Plans 1484 and 1531: an engine's own rotor speed 0..1 (<see cref="Modules.EngineRotor"/>), which winds up and down by itself; read by a rotor spinner that <see cref="PropSpinSpec.FollowsEngineRotor"/>.</summary>
    public const string EngineRpm = "@engineRpm";

    /// <summary>Plan 1452: the most nozzles of one RCS block a glow is made for (the shipped blocks have 1 to 4).</summary>
    public const int RcsNozzleCap = 8;

    /// <summary>Plan 1452: the thrust fraction 0..1 of one nozzle of a part's RCS block (<paramref name="nozzle"/> is the nozzle's index in the model's nozzle order, the order <c>RcsEntry.Directions</c> has).</summary>
    public static string RcsNozzle(int nozzle) => RcsThrust + "#" + nozzle.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// The glow-driving animation modules of a part, read from its config (plan 295). Stock engines declare their emissive glow as animations on the
/// model that a module plays: <c>FXModuleAnimateThrottle</c> (38 modules on 29 parts of the stock install, 36 of them with <c>dependOnThrottle</c>) and
/// <c>ModuleAnimateHeat</c> (16 modules on 16 parts). The clips animate the material's <c>_EmissiveColor</c>; which materials and what colours is the
/// model's (<c>Periapsis.Sim.Presentation.PartGlow</c> reads the clip). <c>ModuleColorChanger</c> (cabin and docking-port lights, heat-shield char) is not
/// read here: the lights have no sim state to follow.
/// </summary>
public static class PartGlowData
{
    /// <summary>The module that plays an animation from the engine's throttle or state.</summary>
    public const string AnimateThrottleModule = "FXModuleAnimateThrottle";

    /// <summary>The module that plays an animation from the part's temperature.</summary>
    public const string AnimateHeatModule = "ModuleAnimateHeat";

    /// <summary>The <c>responseSpeed</c> taken when a module states none (the stock value on 28 of 38 modules).</summary>
    public const double DefaultResponseSpeed = 0.001;

    /// <summary>The glow drivers of <paramref name="part"/>, in config order; empty when it has none.</summary>
    public static IReadOnlyList<GlowDriverSpec> Parse(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var result = new List<GlowDriverSpec>();
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;
            var module = names[0].Trim();
            if (module == AnimateThrottleModule)
            {
                var clip = First(node, "animationName");
                if (clip is null)
                    continue;
                var onThrottle = IsTrue(First(node, "dependOnThrottle"));
                var onState = IsTrue(First(node, "dependOnEngineState"));
                if (!onThrottle && !onState)
                    continue;
                var speed = double.TryParse(First(node, "responseSpeed"), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 ? s : DefaultResponseSpeed;
                var affectTime = First(node, "affectTime");
                result.Add(new GlowDriverSpec(onThrottle ? GlowDriverKind.EngineThrottle : GlowDriverKind.EngineState, clip, speed,
                    First(node, "engineName"), affectTime is null || !affectTime.Equals("false", StringComparison.OrdinalIgnoreCase)));
            }
            else if (module == AnimateHeatModule && First(node, "ThermalAnim") is { } thermal)
            {
                result.Add(new GlowDriverSpec(GlowDriverKind.Heat, thermal, 0.0));
            }
        }
        // Plan 1403: the drivers registered plugin modules add (state-driven animation and colour), after the stock ones.
        result.AddRange(Modules.ModuleBehaviourRegistry.GlowDriversOf(part));
        return result;
    }

    /// <summary>The light animation of <paramref name="part"/> (plan 373): the <c>ModuleLight</c>'s <c>animationName</c> as a <see cref="GlowDriverKind.LightSwitch"/> driver, or none.</summary>
    public static IReadOnlyList<GlowDriverSpec> ParseLights(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        var result = new List<GlowDriverSpec>();
        if (ModuleLightSpec.TryRead(part) is { AnimationName: { } clip })
            result.Add(new GlowDriverSpec(GlowDriverKind.LightSwitch, clip, 0.0));
        return result;
    }

    private static string? First(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        return values.Count > 0 && values[0].Trim().Length > 0 ? values[0].Trim() : null;
    }

    private static bool IsTrue(string? value) => value is not null && value.Equals("true", StringComparison.OrdinalIgnoreCase);
}
