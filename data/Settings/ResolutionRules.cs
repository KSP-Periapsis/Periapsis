// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Settings;

/// <summary>
/// The display-resolution rules every head shares (plan 313; they lived in the Unity applier and settings pane): how a list of reported sizes becomes the picker's list,
/// how a size reads, and the revert countdown that gives the player a way back from a mode they cannot read.
/// </summary>
public static class ResolutionRules
{
    /// <summary>Seconds the player has to back out of a resolution change before it is kept (and saved).</summary>
    public const double RevertCountdownSeconds = 5.0;

    /// <summary>
    /// The picker's list from the sizes a display reports: non-positive sizes dropped, duplicates (one per refresh rate) collapsed, sorted width descending then
    /// height descending, so the list reads top-down from the display's native size.
    /// </summary>
    public static IReadOnlyList<(int Width, int Height)> Available(IEnumerable<(int Width, int Height)> reported)
    {
        var seen = new HashSet<(int, int)>();
        var list = new List<(int Width, int Height)>();
        foreach (var size in reported)
        {
            if (size.Width > 0 && size.Height > 0 && seen.Add(size))
                list.Add(size);
        }
        list.Sort((a, b) => a.Width != b.Width ? b.Width.CompareTo(a.Width) : b.Height.CompareTo(a.Height));
        return list;
    }

    /// <summary>The picker label of a size, e.g. <c>1920x1080</c>.</summary>
    public static string Format(int width, int height) => $"{width}x{height}";

    /// <summary>The whole seconds the prompt shows for <paramref name="remainingSeconds"/>: rounded up, so it opens on 5 and closes on 1, never below 0.</summary>
    public static int CountdownLabelSeconds(double remainingSeconds) => (int)Math.Max(0, Math.Ceiling(remainingSeconds));
}

/// <summary>
/// One resolution-confirmation countdown (plan 313). Started when a new size is applied; <see cref="Tick"/> is fed the real (unscaled) frame time. It ends either
/// expired or by <see cref="Confirm"/> / <see cref="Revert"/> (the player's answer); once ended it never fires again. What expiry means is the head's policy: the Unity pane
/// offers only Revert and keeps the change on expiry; the Godot page offers Keep and reverts on expiry.
/// </summary>
public sealed class RevertCountdown
{
    /// <summary>Where the countdown stands.</summary>
    public enum State
    {
        /// <summary>Counting down.</summary>
        Running,

        /// <summary>The time ran out unanswered.</summary>
        Expired,

        /// <summary>The player confirmed.</summary>
        Confirmed,

        /// <summary>The player reverted.</summary>
        Reverted,
    }

    /// <summary>Starts a countdown of <paramref name="seconds"/> (the shared <see cref="ResolutionRules.RevertCountdownSeconds"/> by default).</summary>
    public RevertCountdown(double seconds = ResolutionRules.RevertCountdownSeconds) => Remaining = seconds;

    /// <summary>Seconds left (0 once it is no longer running).</summary>
    public double Remaining { get; private set; }

    /// <summary>The current state.</summary>
    public State Current { get; private set; } = State.Running;

    /// <summary>True while it is counting.</summary>
    public bool Running => Current == State.Running;

    /// <summary>The whole seconds to show (<see cref="ResolutionRules.CountdownLabelSeconds"/> of <see cref="Remaining"/>).</summary>
    public int LabelSeconds => ResolutionRules.CountdownLabelSeconds(Remaining);

    /// <summary>Advances by <paramref name="deltaSeconds"/>; returns true on the tick that expires it.</summary>
    public bool Tick(double deltaSeconds)
    {
        if (!Running)
            return false;
        Remaining -= Math.Max(0.0, deltaSeconds);
        if (Remaining > 0.0)
            return false;
        Remaining = 0.0;
        Current = State.Expired;
        return true;
    }

    /// <summary>The player kept the change (no effect once ended).</summary>
    public void Confirm()
    {
        if (Running)
            Current = State.Confirmed;
    }

    /// <summary>The player rejected the change (no effect once ended).</summary>
    public void Revert()
    {
        if (Running)
            Current = State.Reverted;
    }
}
