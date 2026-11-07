// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>rescue</c> script of the <c>eva</c> scenario (plan 1547; <c>-site pad -eva-script rescue</c>): a person goes outside from a stranded rescue cabin (<c>PERIAPSIS_EVA_RESCUE=stranded</c>, the
/// default: the contract's spawn, switched to) or from a launched pod put in the same orbit (<c>=pod</c>), with the plan 420 ladder start on as in the game. The camera is turned first, so a
/// person who is not aligned with it shows. The person's drawn forward and up are measured against the camera's at the exit, on the ladder (if they hold one) and after letting go.
/// </summary>
public sealed partial class EvaCheck
{
    private bool Rescue => _site == "rescue";

    private const double RescueLimitDegrees = 2.0;

    private double _rescueExitForward, _rescueExitUp;

    private (double Forward, double Up) RescueAngles() =>
        (Math.Round(Mathf.RadToDeg(DrawnFacing().AngleTo(-_camera.GlobalBasis.Z)), 3), Math.Round(Mathf.RadToDeg(DrawnUp().AngleTo(_camera.GlobalBasis.Y)), 3));

    private void BeginRescue()
    {
        _session.EvaStartsOnLadder = true; // as in the game; plan 1549: a person starts on the ladder (EvaCameraBeforeLadder off) and is aligned on letting go
        var stranded = !string.Equals(System.Environment.GetEnvironmentVariable("PERIAPSIS_EVA_RESCUE"), "pod", StringComparison.OrdinalIgnoreCase);
        var bodyId = _session.PadBodyId;
        var bodyName = _session.World.Bodies.First(b => b.Id == bodyId).Name ?? "";
        if (stranded)
        {
            const string person = "Rescued Kerman";
            var id = _session.SpawnStrandedCabin("Cabin (stranded)", System.Environment.GetEnvironmentVariable("PERIAPSIS_EVA_RESCUE_PART") ?? "mk1pod_v2", person, bodyName, 150_000);
            var index = _session.World.Vessels.ToList().FindIndex(v => v.Vessel.Name == "Cabin (stranded)");
            var refusal = index >= 0 ? _session.SwitchControlTo(index) : "no cabin spawned";
            Step("rescueSwitch", new Dictionary<string, object?> { ["partId"] = id, ["refusal"] = refusal, ["kind"] = _session.PrimaryKind.ToString() }, id is not null && refusal is null);
        }
        else
        {
            var ok = _session.DebugSetCircularOrbit(bodyId, 150_000, out var message);
            Step("rescueOrbit", new Dictionary<string, object?> { ["ok"] = ok, ["message"] = message }, ok);
        }
        _aboardBefore = CrewAboard(_session);
        Go("rs_wait");
    }

    private void RescueKeys(ref FlightKeyState keys)
    {
        switch (_stage)
        {
            case "rs_go" when InStage < 0.01:
                keys.GoOutside = true;
                break;
            case "rs_letgo" when InStage < 0.01:
                keys.GrabLadder = true;
                break;
        }
    }

    private void RescueSample()
    {
        switch (_stage)
        {
            case "rs_wait" when InStage > 2.0:
                _camera.YawDegrees += 50.0;
                _camera.PitchDegrees = Math.Clamp(_camera.PitchDegrees + 20.0, -80.0, 80.0);
                Go("rs_turned");
                break;
            case "rs_turned" when InStage > 1.0:
                Step("rescueCameraTurned", new Dictionary<string, object?> { ["kind"] = _session.PrimaryKind.ToString(), ["yaw"] = Math.Round(_camera.YawDegrees, 1), ["pitch"] = Math.Round(_camera.PitchDegrees, 1) }, true);
                Go("rs_go");
                break;
            case "rs_go" when InStage > 0.05:
                if (_session.PrimaryKind != VesselKind.Eva)
                {
                    Step("rescueExit", new Dictionary<string, object?> { ["error"] = "no person outside", ["kind"] = _session.PrimaryKind.ToString() }, false);
                    Go("end");
                    break;
                }
                (_rescueExitForward, _rescueExitUp) = RescueAngles();
                Step("rescueExit", new Dictionary<string, object?> { ["forwardVsCameraDegrees"] = _rescueExitForward, ["upVsCameraDegrees"] = _rescueExitUp, ["held"] = _session.EvaHeld },
                    _session.EvaHeld || (_rescueExitForward < RescueLimitDegrees && _rescueExitUp < RescueLimitDegrees));
                Go("rs_ladder");
                break;
            case "rs_ladder" when InStage > 1.5:
            {
                var (f, u) = RescueAngles();
                Step("rescueAfter1s5", new Dictionary<string, object?> { ["forwardVsCameraDegrees"] = f, ["upVsCameraDegrees"] = u, ["held"] = _session.EvaHeld }, _session.EvaHeld || (f < RescueLimitDegrees && u < RescueLimitDegrees));
                if (_session.EvaHeld)
                    Go("rs_letgo");
                else
                    Go("end");
                break;
            }
            case "rs_letgo" when InStage > 1.5:
            {
                var (f, u) = RescueAngles();
                Step("rescueAfterLetGo", new Dictionary<string, object?> { ["forwardVsCameraDegrees"] = f, ["upVsCameraDegrees"] = u, ["held"] = _session.EvaHeld }, f < RescueLimitDegrees && u < RescueLimitDegrees);
                Go("end");
                break;
            }
        }
    }
}
