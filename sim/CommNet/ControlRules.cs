// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.CommNet;

/// <summary>How much of a vessel the player can command (commnet step 05).</summary>
public enum ControlState
{
    /// <summary>Every command works: the network is off, a crew runs the vessel, or the vessel is connected.</summary>
    Full,

    /// <summary>An uncrewed vessel without a connection while "require signal for control" is off: attitude and the assist only.</summary>
    Partial,

    /// <summary>An uncrewed vessel without a connection while "require signal for control" is on: no command works (an engine that is burning keeps burning).</summary>
    None,
}

/// <summary>The kinds of pilot command the control state gates.</summary>
public enum ControlAction
{
    /// <summary>The attitude rates (pitch, yaw, roll) and the stability assist's hold.</summary>
    Attitude,

    /// <summary>Changing the throttle.</summary>
    Throttle,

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
/// The control rules of the network (commnet step 05). Pure: the state from three facts, and what each state lets the pilot do. The matrix is the roadmap's candidate <c>[H]</c> (the install
/// holds no list of what partial control allows; its dictionary names the state "Partial Control" and says it is what a probe gets without a signal when signal is not required): partial
/// control keeps attitude, the stability assist and manoeuvre planning, and none keeps nothing. Time warp, the map and switching vessels are never gated (they are not commands to the
/// vessel). <c>[VERIFY]</c> against the original: which inputs remain usable with no signal.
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
        ControlState.Partial => action is ControlAction.Attitude or ControlAction.Assist or ControlAction.ManoeuvreNode,
        _ => false,
    };

    /// <summary>The message a head shows when a command is refused in <paramref name="state"/> (null when it is allowed).</summary>
    public static string? Refusal(ControlState state, ControlAction action) =>
        Allows(state, action) ? null : state == ControlState.None ? "no connection: the vessel cannot be commanded" : "no connection: partial control only";
}
