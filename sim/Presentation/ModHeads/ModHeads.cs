// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;
using Periapsis.Data.Mods;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation.Mods;

/// <summary>
/// Plan 1532 (ADR-019): what the drawing side of one mod implements, in its own project under <c>mods/&lt;ModName&gt;/Head/</c> (assembly <c>Periapsis.Mod.&lt;ModName&gt;.Head</c>). It references this
/// engine-neutral API and nothing of an engine; each head (Godot) implements <see cref="IModHarnessHost"/> and <see cref="IModVesselView"/> and runs what a mod head registers. The core never names a mod.
/// </summary>
public interface IPeriapsisModHead
{
    /// <summary>The mod's name, for reports.</summary>
    string Name { get; }

    /// <summary>The harness scenarios (<c>-harness &lt;name&gt;</c>) the mod's head adds. Empty by default.</summary>
    IReadOnlyList<ModHarnessScenario> Scenarios => Array.Empty<ModHarnessScenario>();

    /// <summary>The scripts of the <c>science</c> harness scenario (<c>-harness science -science-script &lt;name&gt;</c>) the mod's head adds. Empty by default.</summary>
    IReadOnlyList<ModScienceScript> ScienceScripts => Array.Empty<ModScienceScript>();
}

/// <summary>One step of a science script: its name and what it does, returning how many frames to wait before the next step.</summary>
public sealed record ModScienceStep(string Name, Func<int> Run);

/// <summary>A science script a mod head adds: <paramref name="Name"/> is the <c>-science-script</c> value; <paramref name="WriteCraft"/> (optional) writes the craft the script flies into a folder and returns its path (used when no <c>-craft</c> is given).</summary>
public sealed record ModScienceScript(string Name, Func<string, string>? WriteCraft, Func<IModScienceHost, IReadOnlyList<ModScienceStep>> Build);

/// <summary>A button of the head's science screens, as a script reads it.</summary>
public interface IModButtonView
{
    /// <summary>True when the button is greyed.</summary>
    bool Disabled { get; }

    /// <summary>The button's text.</summary>
    string Text { get; }
}

/// <summary>A part window of the head, as a script reads it.</summary>
public interface IModPartWindowView
{
    /// <summary>The button of action <paramref name="actionId"/>, or null.</summary>
    IModButtonView? ButtonFor(string actionId);

    /// <summary>The ids of its buttons, in order.</summary>
    IReadOnlyList<string> ButtonIds { get; }

    /// <summary>Plan 1614: the text of each info line as drawn, in order.</summary>
    IReadOnlyList<string> InfoTexts => Array.Empty<string>();

    /// <summary>Plan 1614: the ids of its sliders, in order.</summary>
    IReadOnlyList<string> SliderIds => Array.Empty<string>();
}

/// <summary>The science dialog of the head, as a script reads it.</summary>
public interface IModScienceDialogView
{
    /// <summary>True while the dialog is open.</summary>
    bool IsOpen { get; }

    /// <summary>The text of each result it lists.</summary>
    IReadOnlyList<string> ResultTexts { get; }

    /// <summary>True when it has a button with the id <paramref name="id"/> (keep, transmit, reset).</summary>
    bool HasButton(string id);
}

/// <summary>What the <c>science</c> scenario gives a mod's script: the session, the checks and pictures of the run, and the head's part windows and dialog.</summary>
public interface IModScienceHost
{
    /// <summary>The running session.</summary>
    DemoFreePlaySession Session { get; }

    /// <summary>Records a check of the run (a failed one fails the scenario).</summary>
    void Check(string name, bool ok, string detail);

    /// <summary>Saves a picture of the current frame under the run's output folder.</summary>
    void Shot(string name);

    /// <summary>The instance id of the first part of vessel <paramref name="vessel"/> whose name starts with <paramref name="startsWith"/>, or an empty string.</summary>
    string FirstPart(int vessel, string startsWith);

    /// <summary>The part window of <paramref name="part"/>, opened when it is not (null when it cannot be).</summary>
    IModPartWindowView? OpenWindow(int vessel, string part);

    /// <summary>Presses <paramref name="button"/> as the player would; nothing for null.</summary>
    void Press(IModButtonView? button);

    /// <summary>The science dialog.</summary>
    IModScienceDialogView Dialog { get; }

    /// <summary>
    /// Plan 1617: a left click (press and release) at screen point (<paramref name="x"/>, <paramref name="y"/>) on the external modules' immediate-mode windows, as the
    /// player gives it; true when a window took it. Default: none drawn.
    /// </summary>
    bool ClickExternalGui(double x, double y) => false;

    /// <summary>Plan 1619: the provider's toolbar buttons as the head's tool rail shows them (owner, picture name, on), in order. Default: none.</summary>
    IReadOnlyList<(string Owner, string Texture, bool On)> RailToolbarButtons() => Array.Empty<(string, string, bool)>();

    /// <summary>Plan 1619: presses the rail's toolbar button of the first owner ending in <paramref name="ownerSuffix"/>, as the player clicks it; false when there is none.</summary>
    bool PressRailToolbarButton(string ownerSuffix) => false;

    /// <summary>Plan 1619: types <paramref name="text"/> into the focused external text field, one key at a time ('\b' is backspace, '←' left, '→' right); returns its text and cursor after, or null when none is focused.</summary>
    (string Text, int Cursor)? TypeExternalGui(string text) => null;

    /// <summary>Plan 1619: how many scroll views the head drew clipped in its last redraw of the external windows. Default: 0.</summary>
    int ExternalGuiClippedViews => 0;
}

/// <summary>One harness scenario a mod head adds: its name, how long it runs (sim seconds) and the factory of its check.</summary>
public sealed record ModHarnessScenario(string Name, double Seconds, Func<IModHarnessHost, IModHarnessCheck> Create);

/// <summary>The check a mod scenario runs: driven before every harness step, sampled after it, reported at the end (the same life as the head's own flight checks).</summary>
public interface IModHarnessCheck
{
    /// <summary>True when a measurement failed (the harness exit code is then 1).</summary>
    bool Failed { get; }

    /// <summary>Sets the controls for the step that follows, at sim time <paramref name="t"/>.</summary>
    void DriveBeforeStep(double t);

    /// <summary>Reads after the step at sim time <paramref name="t"/>.</summary>
    void Sample(double t, RenderFrameSnapshot frame);

    /// <summary>The scenario's JSON object (written under the harness report).</summary>
    object Report();
}

/// <summary>What a head gives a mod scenario: the session, the drawn vessel, a camera and screenshots.</summary>
public interface IModHarnessHost
{
    /// <summary>The running session.</summary>
    DemoFreePlaySession Session { get; }

    /// <summary>The folder the run writes its pictures and report to.</summary>
    string OutDirectory { get; }

    /// <summary>The seconds one harness frame simulates.</summary>
    double FixedStepSeconds { get; }

    /// <summary>The drawn primary vessel.</summary>
    IModVesselView Vessel { get; }

    /// <summary>True when the head has a camera a scenario may place.</summary>
    bool HasCamera { get; }

    /// <summary>Puts the camera at <paramref name="position"/> looking at <paramref name="target"/> (world frame of the head, <paramref name="up"/> up).</summary>
    void SetFreeView(Vec3 position, Vec3 target, Vec3 up);

    /// <summary>Saves the picture of the current frame to <paramref name="path"/>.</summary>
    void SaveShot(string path);
}

/// <summary>One wheel's turning mesh as drawn.</summary>
/// <param name="Rotation">The mesh node's orientation in the world (orthonormal).</param>
/// <param name="Position">The mesh node's world position.</param>
/// <param name="RadiusMetres">The wheel's radius, when the part is a wheel.</param>
/// <param name="SpinScale">The wheel's roll scale, when the part is a wheel.</param>
public sealed record ModWheelSpinView(Quat Rotation, Vec3 Position, double? RadiusMetres, double? SpinScale);

/// <summary>The drawn vessel, as a mod's scenario reads it (all in the head's world frame).</summary>
public interface IModVesselView
{
    /// <summary>The world position of part <paramref name="index"/>'s node.</summary>
    Vec3 PartPosition(int index);

    /// <summary>The direction up at the vessel (radial up), or world up when none is known.</summary>
    Vec3 Up { get; }

    /// <summary>The world direction of a direction in the sim's vessel frame, turned by the vessel root.</summary>
    Vec3 VesselDirection(Vec3 simDirection);

    /// <summary>Every part-spin rotor's current angle (degrees), in scene order.</summary>
    IReadOnlyList<double> SpinAngles();

    /// <summary>How many blur copies of rotating parts are showing.</summary>
    int BlurredCopies();

    /// <summary>The spinning mesh of part <paramref name="index"/> (a wheel's), or null when the part has none.</summary>
    ModWheelSpinView? WheelSpin(int index);
}

/// <summary>Plan 1532: finds the mod heads that are installed (the <c>Periapsis.Mod.*</c> assemblies <see cref="ModPlugins"/> found), once.</summary>
public static class ModHeads
{
    private static readonly Lazy<IReadOnlyList<IPeriapsisModHead>> Found = new(Discover, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Every installed mod head, in assembly-name order.</summary>
    public static IReadOnlyList<IPeriapsisModHead> Installed => Found.Value;

    /// <summary>The scenario named <paramref name="name"/> (ignoring case) that an installed mod head adds, or null.</summary>
    public static ModHarnessScenario? FindScenario(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        foreach (var head in Installed)
            foreach (var scenario in head.Scenarios)
                if (string.Equals(scenario.Name, name, StringComparison.OrdinalIgnoreCase))
                    return scenario;
        return null;
    }

    /// <summary>The science script named <paramref name="name"/> (ignoring case) that an installed mod head adds, or null.</summary>
    public static ModScienceScript? FindScienceScript(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        foreach (var head in Installed)
            foreach (var script in head.ScienceScripts)
                if (string.Equals(script.Name, name, StringComparison.OrdinalIgnoreCase))
                    return script;
        return null;
    }

    private static IReadOnlyList<IPeriapsisModHead> Discover()
    {
        var heads = new List<IPeriapsisModHead>();
        foreach (Assembly assembly in ModPlugins.Assemblies)
        {
            // Plan 2029: a head of a bundled mod the player switched off is not listed: nothing of a switched-off mod is drawn.
            if (!ModPlugins.IsEnabledHeadAssembly(assembly.GetName().Name ?? string.Empty))
                continue;
            foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
                if (!type.IsAbstract && !type.IsInterface && typeof(IPeriapsisModHead).IsAssignableFrom(type))
                    heads.Add((IPeriapsisModHead)(Activator.CreateInstance(type) ?? throw new InvalidOperationException("Mod head " + type.FullName + " could not be created.")));
        }
        return heads;
    }
}
