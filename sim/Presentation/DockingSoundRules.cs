// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Presentation;

/// <summary>What a docking sound is for.</summary>
public enum DockingSoundKind
{
    /// <summary>Two ports latched.</summary>
    Latch,
    /// <summary>A docked joint was cut.</summary>
    Undock,
}

/// <summary>A docking sound the session asks the head to play: its kind and the port part (an id in the flown vessel's part list) it comes from, null when unknown.</summary>
public readonly record struct DockingSoundEvent(DockingSoundKind Kind, string? PortPartId);

/// <summary>
/// The clips of a docking port's sounds (docs/observations OBS-2026-11-03 embedded audio clip bindings). Latching plays one of <c>couple1</c> to <c>couple8</c> at random [P] (bare
/// names: the install's embedded clips). Undocking plays <c>sound_release_quick</c>, a stand-in [H]: the data names no clip for it, <c>sound_click_engage</c> is the other candidate.
/// </summary>
public static class DockingSoundRules
{
    /// <summary>How many latch clips there are (<c>couple1</c> ... <c>couple8</c>).</summary>
    public const int CoupleClipCount = 8;

    /// <summary>The undock clip ([H], a stand-in).</summary>
    public const string UndockClip = "sound_release_quick";

    /// <summary>The latch clip number <paramref name="n"/>, 1 to <see cref="CoupleClipCount"/>.</summary>
    public static string CoupleClip(int n) => "couple" + n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>A latch clip chosen at random (the number is 1 to <see cref="CoupleClipCount"/>).</summary>
    public static string PickCouple(System.Random random) => CoupleClip(random.Next(1, CoupleClipCount + 1));

    /// <summary>The clip a sound of this kind plays; a latch picks with <paramref name="random"/>.</summary>
    public static string ClipFor(DockingSoundKind kind, System.Random random) => kind == DockingSoundKind.Latch ? PickCouple(random) : UndockClip;
}
