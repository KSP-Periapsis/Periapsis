// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.World;

/// <summary>What a staged mod start is about to do (plan 2098, finer in plan 2099: every unit that can take long has a phase of its own, so the screen names it).</summary>
public enum ExternalStartPhase
{
    /// <summary>The mod's loading addons are made and started. With index 0: the world's own set-up (the mod host).</summary>
    Starting,

    /// <summary>A body of the system is made (the mods' code for it runs); <c>Mod</c> is the body's name.</summary>
    Bodies,

    /// <summary>The mod's post-load hooks run.</summary>
    Finishing,

    /// <summary>The mods are all started; the planetary system is made (plan 2099: <c>Index</c> of <c>Count</c> says which piece).</summary>
    PlanetarySystem,

    /// <summary>Plan 2099: a body's colour map is read from the install (the largest part of making a stock body).</summary>
    BodyMap,

    /// <summary>Plan 2099: every part of the loader's list gets a light prefab.</summary>
    PartPrefabs,

    /// <summary>Plan 2099: a mod's loading addons are started and its tasks and coroutines run until it is quiet.</summary>
    Settling,

    /// <summary>Plan 2099: a mod's post-load hooks are done and its tasks and coroutines run until it is quiet.</summary>
    FinishSettling,

    /// <summary>Plan 2099: the planetary system's own mods run their coroutines until they are quiet.</summary>
    SystemSettling,

    /// <summary>Plan 2099: the menu's addons start.</summary>
    MenuAddons,

    /// <summary>Plan 2099: a body's terrain system is made and measured against the head's terrain.</summary>
    Terrain,

    /// <summary>Plan 2099: the bodies' biome maps are given the head's biomes.</summary>
    Biomes,
}

/// <summary>
/// One announcement of a staged mod start (plan 2098): the unit of work that runs when the start is advanced next. <paramref name="Mod"/> is the mod's folder
/// in the game's mod folder, or the body's name (empty for the phases that belong to neither); <paramref name="Index"/> counts from 1 of <paramref name="Count"/>
/// in the phase. Plan 2099: <paramref name="Continues"/> is true for a step whose text is the one just shown (the next turn of a wait loop): it may share
/// a frame with the step before it, where every other step starts a frame of its own so the screen names what runs.
/// </summary>
public readonly record struct ExternalStartStep(ExternalStartPhase Phase, string Mod, int Index, int Count, bool Continues = false)
{
    /// <summary>How far through the whole start the step's unit is, 0 to 1, by what each part cost in a measured run (bodies 40 %, mods 27 %, terrain 20 %).</summary>
    public double Progress => Phase switch
    {
        ExternalStartPhase.Bodies or ExternalStartPhase.BodyMap => Count <= 0 ? 0.02 : 0.02 + 0.40 * (Index - 1) / Count,
        ExternalStartPhase.PartPrefabs => 0.42,
        ExternalStartPhase.Starting or ExternalStartPhase.Settling => Count <= 0 || Index <= 0 ? 0 : 0.43 + 0.22 * (Index - 1) / Count,
        ExternalStartPhase.Finishing or ExternalStartPhase.FinishSettling => Count <= 0 ? 0.65 : 0.65 + 0.05 * (Index - 1) / Count,
        ExternalStartPhase.PlanetarySystem or ExternalStartPhase.SystemSettling => Count <= 0 ? 0.70 : 0.70 + 0.08 * (Index - 1) / Count,
        ExternalStartPhase.MenuAddons => 0.78,
        ExternalStartPhase.Terrain => Count <= 0 ? 0.79 : 0.79 + 0.19 * (Index - 1) / Count,
        _ => 0.98,
    };
}

/// <summary>
/// Plan 2098: a provider that can start its mods across several frames (the loading screen keeps drawing). The enumerator yields the unit that runs next
/// and does that unit's work when it is advanced; it ends when every mod is started. The units run in the order the one-call start would run them, with
/// nothing between them from the caller but its own frames: the caller must not use the provider (step it, spawn a part, enter a scene) until the
/// enumerator has ended. Each advance may only be made on the main thread.
/// </summary>
public interface IExternalStagedStart
{
    /// <summary>True when the mods have started (or a start is under way): the one-call and the staged start then have nothing left to do.</summary>
    bool WorldStarted { get; }

    /// <summary>
    /// The staged form of the first <see cref="IExternalModuleProvider.SupplySceneBodies"/>: the bodies are given as it would, then the mods start unit
    /// by unit. An empty enumerator when the mods are already started.
    /// </summary>
    IEnumerator<ExternalStartStep> StartWorldSteps(IReadOnlyList<ExternalBody> bodies);

    /// <summary>
    /// The staged form of the terrain supply: <paramref name="supply"/> (which gives the provider its terrain and biome hooks) runs on the first advance
    /// with the per-body work held back, then the bodies' terrain is made a body at a time.
    /// </summary>
    IEnumerator<ExternalStartStep> SupplyTerrainSteps(Action supply);
}

/// <summary>Plan 2098: runs a staged enumerator in time slices, so a frame holds several short units and a long unit holds a frame alone.</summary>
public static class StagedWork
{
    /// <summary>
    /// Advances <paramref name="steps"/> until it ends or <paramref name="budgetMs"/> of <paramref name="nowMs"/> has passed since the call (at least once).
    /// Returns true with <paramref name="next"/> set to the unit that runs on the next advance, false when the enumerator has ended. Plan 2099: when
    /// <paramref name="breaksBefore"/> says the announced unit must not share the slice (it has a text of its own to show), the slice ends before it runs,
    /// whatever time is left of the budget, so the frame that is drawn names the unit that then runs.
    /// </summary>
    public static bool RunSlice<T>(IEnumerator<T> steps, double budgetMs, Func<double> nowMs, out T next, Action<T, double>? unitDone = null,
        bool resumed = false, T previous = default!, Func<T, bool>? breaksBefore = null)
    {
        var start = nowMs();
        next = previous; // when <paramref name="resumed"/>, the unit announced at the end of the last slice runs on the first advance of this one
        var announced = resumed;
        var unitStart = start;
        do
        {
            var more = steps.MoveNext();
            var now = nowMs();
            if (announced)
                unitDone?.Invoke(next, now - unitStart); // the advance just made ran the unit announced before it
            if (!more)
                return false;
            next = steps.Current;
            announced = true;
            unitStart = now;
            if (breaksBefore?.Invoke(next) == true)
                return true;
        }
        while (nowMs() - start < budgetMs);
        return true;
    }
}
