// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.GodotHead;

/// <summary>
/// A session's state at one moment (plan 272): UT, vessel count and primary position. The quicksave harness records one at F5 and carries it across the F9
/// reload so the restored session can be compared with it; a resumed boot records one right after the resume, before any step. Position is the primary vessel's body-relative inertial position (<c>DemoFreePlaySession.TryGetPrimaryRelativeState</c>), the number the
/// Unity head reports for the same check.
/// </summary>
public sealed record QuickSaveExpectation(
    double UniversalTime,
    int VesselCount,
    double X,
    double Y,
    double Z,
    double MovedMetres,
    double MovedSeconds,
    bool RestingOnPad = false)
{
    /// <summary>The session's state now (position NaN when there is no primary vessel).</summary>
    public static QuickSaveExpectation Capture(Periapsis.Sim.Presentation.DemoFreePlaySession session)
    {
        var ok = session.TryGetPrimaryRelativeState(out var state, out _);
        return new QuickSaveExpectation(
            session.UniversalTime, session.World.Vessels.Count,
            ok ? state.Position.X : double.NaN, ok ? state.Position.Y : double.NaN, ok ? state.Position.Z : double.NaN, 0.0, 0.0, session.IsRestingOnPad);
    }
}
