// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1403: the shroud animation position of a deployable engine (<c>ModuleDeployableEngine</c>, <c>EngineHoldPosition</c> in the module registry). The position goes to 1 while the engine
/// is activated and back to 0 when it is not (published rule, [P]); the engines may fire once it has reached the module's <c>WaitForAnimation</c>. The clip's length is not known to the sim,
/// so the position moves linearly at <see cref="Seconds"/> for a full run (project choice, <b>[H]</b>: the published clips are a few seconds).
/// </summary>
public static class ModuleEngineDeploy
{
    /// <summary>Seconds a full run of the shroud animation takes.</summary>
    public const double Seconds = 4.0;

    /// <summary>The position after <paramref name="deltaSeconds"/>, moving toward 1 when <paramref name="activated"/> and toward 0 otherwise.</summary>
    public static double Step(double position, bool activated, double deltaSeconds)
    {
        var move = deltaSeconds / Seconds;
        return System.Math.Clamp(activated ? position + move : position - move, 0.0, 1.0);
    }

    /// <summary>True when an activated engine must be kept off: the position has not reached <paramref name="hold"/> (epsilon below it counts as reached).</summary>
    public static bool Holds(double position, double hold) => position < hold - 1e-9;
}
