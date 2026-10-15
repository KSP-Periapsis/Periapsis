// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Turns the session's "last event" properties into flight messages, each said once (plan 268): impacts that destroyed parts
/// (plan 062), overheated parts (070), the unmanned-control message (121), going outside, boarding and flags (071c), crew lost
/// (071a) and debris lost (067). One feed per view; the Unity host and the Godot head both drain it every frame and show the texts
/// for <see cref="HudText.MessageSeconds"/>. The texts are the session's own or <see cref="HudText"/>'s.
/// </summary>
public sealed class FlightMessageFeed
{
    private double _lastImpactTime;
    private double _lastOverheatTime = double.NegativeInfinity;
    private int _lastControlSerial;
    private double _lastCrewEventTime = double.NegativeInfinity;
    private double _lastCrewLossTime = double.NegativeInfinity;
    private double _lastDebrisLossTime = double.NegativeInfinity;

    /// <summary>Appends the messages that are new since the last call to <paramref name="into"/>, in the order the Unity host showed them.</summary>
    public void Poll(DemoFreePlaySession session, List<string> into)
    {
        if (session.LastImpact is { } impact && impact.Time > _lastImpactTime && impact.Destroyed.Count > 0)
        {
            _lastImpactTime = impact.Time;
            into.Add(HudText.ImpactMessage(impact.Speed, impact.FormattedMessage));
        }
        if (session.LastOverheat is { } overheat && overheat.Time > _lastOverheatTime)
        {
            _lastOverheatTime = overheat.Time;
            into.Add(overheat.Message);
        }
        if (session.LastControlMessage is { } control && control.Serial > _lastControlSerial)
        {
            _lastControlSerial = control.Serial;
            into.Add(control.Message);
        }
        if (session.LastCrewEvent is { } crewEvent && crewEvent.Time > _lastCrewEventTime)
        {
            _lastCrewEventTime = crewEvent.Time;
            into.Add(crewEvent.Message);
        }
        if (session.LastCrewLoss is { } crewLoss && crewLoss.Time > _lastCrewLossTime)
        {
            _lastCrewLossTime = crewLoss.Time;
            into.Add(HudText.CrewLostMessage(crewLoss.Names));
        }
        if (session.LastDebrisLoss is { } debris && debris.Time > _lastDebrisLossTime)
        {
            _lastDebrisLossTime = debris.Time;
            into.Add(debris.Message);
        }
    }
}
