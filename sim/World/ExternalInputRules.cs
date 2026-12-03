// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.World;

/// <summary>
/// Plan 2119 (slice 2): the rules for sharing the keyboard and the mouse between the head's own controls and the keys a loaded mod reads
/// (<see cref="IExternalModuleProvider.InputClaim"/>). Pure, so a test decides them without a head.
/// </summary>
public static class ExternalInputRules
{
    /// <summary>
    /// True when the head's own action <paramref name="actionId"/> (bound to <paramref name="keyName"/>, a neutral key name) must not act this frame because the mod
    /// reads the key. Owner 2026-11-30: the mod wins while its mode is active and our key otherwise. Two cases:
    /// the mod's placement pointer is up (<see cref="ExternalInputClaim.PointerRunning"/>): every flight and crew key stands aside (the pointer takes the movement
    /// keys for its rotation, and its own input lock blocks all but the camera), except the time-warp keys; the camera keys (zoom, view) stay;
    /// otherwise a key the mod's modules for the controlled person read (<see cref="ExternalInputClaim.Keys"/>: the backpack, grab, attach, re-dock and hand keys
    /// and the slot hotkeys) belongs to the mod, whatever our action on it is (Tab's focus cycle, G's flag). The key-bindings screen lists those keys so the
    /// conflict shows there.
    /// </summary>
    public static bool Suppresses(ExternalInputClaim? claim, string actionId, string? keyName)
    {
        if (claim is null)
            return false;
        if (claim.PointerRunning && (actionId.StartsWith("crew.", StringComparison.Ordinal) || actionId.StartsWith("flight.", StringComparison.Ordinal))
            && !actionId.Contains("warp", StringComparison.Ordinal))
            return true;
        if (string.IsNullOrEmpty(keyName))
            return false;
        foreach (var use in claim.Keys)
            if (string.Equals(use.KeyName, keyName, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>The mod that reads <paramref name="keyName"/> (the first of the claim's keys on it), or null: for the key-bindings screen's conflict mark.</summary>
    public static ExternalKeyUse? UseOf(IReadOnlyList<ExternalKeyUse> uses, string? keyName)
    {
        if (string.IsNullOrEmpty(keyName))
            return null;
        foreach (var use in uses)
            if (string.Equals(use.KeyName, keyName, StringComparison.OrdinalIgnoreCase))
                return use;
        return null;
    }

    /// <summary>
    /// Which mouse buttons a press of the world holds. A button pressed while the pointer is over one of the head's controls or a mod's window is that control's
    /// (a mod's window takes its press through its own input path), so it is never the world's, even when the pointer leaves the control with the button still
    /// down; a button pressed over the world is the world's until it is released, wherever the pointer is then (so the release reaches the mod that began the drag).
    /// </summary>
    public sealed class WorldButtons
    {
        private int _held;
        private int _controls;

        /// <summary>The buttons the world holds after this frame: <paramref name="pressed"/> is the bit mask of the buttons down (bit 0 left, 1 right, 2 middle).</summary>
        public int Update(int pressed, bool overUi)
        {
            var fresh = pressed & ~_held & ~_controls;
            _held &= pressed;
            _controls &= pressed;
            if (overUi)
                _controls |= fresh;
            else
                _held |= fresh;
            return _held;
        }

        /// <summary>Forgets the held buttons.</summary>
        public void Reset()
        {
            _held = 0;
            _controls = 0;
        }
    }
}
