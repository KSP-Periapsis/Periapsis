// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Commnet step 06 in the session (plan 429): the link science is transmitted over. With the network off it is the old always-available link (the game is exactly as before); on, a vessel
/// must have a home connection to start a transmission, the packets go out at the antenna's rate times the signal strength (<c>[H]</c>, <see cref="CommNetTuning.TransmitRateScalesWithSignal"/>)
/// and a transmission under way pauses when the connection is lost and resumes when it returns, with nothing lost.
/// </summary>
internal sealed class CommNetScienceLink : IScienceLink
{
    private readonly DemoFreePlaySession _session;

    public CommNetScienceLink(DemoFreePlaySession session) => _session = session;

    public string? Refusal(string vesselName)
    {
        if (!_session.CommNetEnabled)
            return null;
        var index = _session.VesselIndexByName(vesselName);
        if (index < 0)
            return null;
        // The stable flag (held over the hysteresis), so a vessel at the edge of its range does not start and stop every second.
        if (_session.PlasmaBlackoutActive && index == DemoFreePlaySession.PrimaryVesselIndex)
            return PlasmaBlackoutRules.Reason;
        return _session.IsConnectedHome(index) ? null : _session.CommNetConnectionOf(index) is null ? "no antenna in the network" : "no connection";
    }

    public double RateScale(string vesselName)
    {
        if (!_session.CommNetEnabled || !CommNetTuning.Current.TransmitRateScalesWithSignal)
            return 1.0;
        var index = _session.VesselIndexByName(vesselName);
        var strength = index < 0 ? 1.0 : _session.CommNetConnectionOf(index)?.SignalStrength ?? 0.0;
        // A stable connection with a momentary zero strength sends a trickle, not nothing, so the transfer cannot stall on a flicker.
        return System.Math.Clamp(strength, 0.01, 1.0);
    }
}

public sealed partial class DemoFreePlaySession
{
    /// <summary>The index of the vessel named <paramref name="name"/> (the first), or -1.</summary>
    internal int VesselIndexByName(string name)
    {
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (string.Equals(VesselNameOf(i), name, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>True when vessel <paramref name="vesselIndex"/> has a stable home connection (the network is on and the held state is connected).</summary>
    public bool IsConnectedHome(int vesselIndex)
    {
        if (!CommNetEnabled)
            return true;
        RefreshCommNet();
        return _commNetWatcher.IsConnected(CommNetNodeId(vesselIndex));
    }

    private IScienceLink? _scienceLink;

    /// <summary>The path home for transmissions (plans 405 and 429): the comm network's link, which is the always-available one while the network is off.</summary>
    public IScienceLink ScienceLink
    {
        get => _scienceLink ??= new CommNetScienceLink(this);
        set => _scienceLink = value ?? AlwaysLinked.Instance;
    }
}
