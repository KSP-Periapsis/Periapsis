// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.CommNet;

/// <summary>How much of a vessel the player can command (commnet step 05).</summary>
public enum ControlState
{
    /// <summary>Every command works: the network is off, a crew runs the vessel, or the vessel is connected.</summary>
    Full,

    /// <summary>An uncrewed vessel without a connection while "require signal for control" is off: the stability assist and a throttle of zero or full only.</summary>
    Partial,

    /// <summary>An uncrewed vessel without a connection while "require signal for control" is on: no command works (an engine that is burning keeps burning).</summary>
    None,
}

/// <summary>The kinds of pilot command the control state gates.</summary>
public enum ControlAction
{
    /// <summary>The attitude rates (pitch, yaw, roll) and the stability assist's hold.</summary>
    Attitude,

    /// <summary>Setting the throttle to any value (full control).</summary>
    Throttle,

    /// <summary>Setting the throttle to zero or to full only (plan 444: all partial control allows).</summary>
    ThrottleFullOrCut,

    /// <summary>Staging.</summary>
    Stage,

    /// <summary>RCS translation.</summary>
    Translation,

    /// <summary>Turning the stability assist on, off or changing its mode.</summary>
    Assist,

    /// <summary>Any other action group (RCS, gear, lights, brakes, abort, custom groups).</summary>
    ActionGroup,

    /// <summary>Adding, removing, retiming or executing a manoeuvre node.</summary>
    ManoeuvreNode,
}

/// <summary>
/// The control rules of the network (commnet step 05). Pure: the state from three facts, and what each state lets the pilot do. The install holds no list of what partial control allows (its
/// dictionary names the state "Partial Control" and says it is what a probe gets without a signal when signal is not required); plan 444 took the rules from the wiki's CommNet page
/// (<c>[P]</c>, <see cref="CommNetTuning.WikiCommNetUrl"/>): partial control is the stability assist's lock and the throttle at zero or full, no manoeuvre nodes; none keeps nothing; a
/// crewed vessel without a connection and without a pilot cannot create or delete nodes. Time warp, the map and switching vessels are never gated (they are not commands to the vessel).
/// Staging, translation and the other action groups under partial control are <c>[H]</c> (the wiki does not list them): refused.
/// </summary>
public static class ControlRules
{
    /// <summary>
    /// The control state of a vessel. A vessel the player does not fly as a probe (a person outside) passes <paramref name="crewed"/> true. With the network off every vessel is
    /// <see cref="ControlState.Full"/>.
    /// </summary>
    /// <param name="networkOn">The network option is on.</param>
    /// <param name="crewed">A command part has at least its minimum crew aboard (and a minimum above zero), or the vessel is a person.</param>
    /// <param name="connected">The vessel has a home connection.</param>
    /// <param name="requireSignal">The "require signal for control" option.</param>
    public static ControlState Evaluate(bool networkOn, bool crewed, bool connected, bool requireSignal)
    {
        if (!networkOn || crewed || connected)
            return ControlState.Full;
        return requireSignal ? ControlState.None : ControlState.Partial;
    }

    /// <summary>Whether a pilot command of <paramref name="action"/> works in <paramref name="state"/>.</summary>
    public static bool Allows(ControlState state, ControlAction action) => state switch
    {
        ControlState.Full => true,
        ControlState.Partial => action is ControlAction.Assist or ControlAction.ThrottleFullOrCut,
        _ => false,
    };

    /// <summary>The throttle partial control gives for a commanded <paramref name="throttle"/>: full from one half up, else zero (the wiki: "throttle 0 or 100 %").</summary>
    public static double PartialThrottle(double throttle) => throttle >= 0.5 ? 1.0 : 0.0;

    /// <summary>
    /// Why a manoeuvre node cannot be created or deleted, or null. The state's own refusal first (partial and none take every node); then a crewed vessel that has lost its connection and
    /// has no pilot aboard (plan 444, the wiki's rule).
    /// </summary>
    public static string? NodeRefusal(ControlState state, bool networkOn, bool crewed, bool connected, bool hasPilot)
    {
        if (Refusal(state, ControlAction.ManoeuvreNode) is { } why)
            return why;
        return networkOn && crewed && !connected && !hasPilot ? Periapsis.Data.Localization.OwnText.Get("#PERI_ctl_no_pilot") : null;
    }

    /// <summary>
    /// Plan 704: whether a held throttle ramp key (Shift up, Ctrl down) is a deliberate throttle command worth a refusal message. A modifier alone is not: AltGr arrives on Windows as Ctrl+Alt,
    /// so Ctrl with Alt held is the AltGr chord, not a throttle-down press.
    /// </summary>
    public static bool RampKeyIsDeliberate(bool throttleUp, bool throttleDown, bool altHeld) => throttleUp || (throttleDown && !altHeld);

    /// <summary>The message a head shows when a command is refused in <paramref name="state"/> (null when it is allowed).</summary>
    public static string? Refusal(ControlState state, ControlAction action) =>
        Allows(state, action) ? null : state == ControlState.None ? Periapsis.Data.Localization.OwnText.Get("#PERI_ctl_none") : Periapsis.Data.Localization.OwnText.Get("#PERI_ctl_partial");
}
