// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>switches</c> scenario (plan 340): the brake, gear and light buttons of the hold-mode column. Aeris 4A on the runway (gear, no lights): B held and a click on the
/// brake button; G, a gear change made outside the key (the deploy states set directly) and a click on the gear button; the lights button is disabled. Then Crater Crawler
/// (lights, no gear): U, a light switched by an action, and a click on the lights button; the gear button is disabled. Each check reads the session state and the button's look.
/// </summary>
public sealed partial class CameraInputCheck
{
    private readonly List<(Action Do, double Wait)> _swScript = new();
    private int _swIndex;
    private double _swWait;
    private double _swLast;
    private bool _swBuilt;

    private void SwitchesTick(Boot flight)
    {
        if (!_swBuilt)
        {
            _swBuilt = true;
            BuildSwitchesScript(flight);
        }
        _swWait -= _stepSeconds - _swLast;
        _swLast = _stepSeconds;
        if (_swWait > 0)
            return;
        if (_swIndex >= _swScript.Count)
        {
            Finish();
            return;
        }
        var (act, wait) = _swScript[_swIndex++];
        try
        {
            act();
        }
        catch (Exception ex)
        {
            Fail($"switches step {_swIndex} threw {ex.GetType().Name}: {ex.Message}");
            return;
        }
        _swWait = wait;
    }

    private void BuildSwitchesScript(Boot flight)
    {
        void Add(Action a, double wait = 0.4) => _swScript.Add((a, wait));
        var report = new Dictionary<string, object?>();
        _report["switches"] = report;
        DemoFreePlaySession S() => flight.Session!;
        FlightReadouts R() => flight.FlightHud!.Readouts!;
        bool Lit(Button b) => !b.Disabled && !b.Modulate.IsEqualApprox(UiTheme.DimModulate);
        void Look(string what, Button b, bool lit, bool disabled = false)
        {
            report[what] = new Dictionary<string, object?> { ["lit"] = Lit(b), ["disabled"] = b.Disabled };
            Check(b.Disabled == disabled, $"{what}: the button must be {(disabled ? "disabled" : "enabled")}");
            if (!disabled)
                Check(Lit(b) == lit, $"{what}: the button must be {(lit ? "lit" : "dim")}");
        }
        void Click(Button b) => b.EmitSignal(BaseButton.SignalName.Pressed);
        var gKey = Bind(flight, "flight.gear");
        var bKey = Bind(flight, "flight.brake");
        var uKey = Bind(flight, "flight.lights");
        report["keys"] = new Dictionary<string, object?> { ["gear"] = gKey.ToString(), ["brake"] = bKey.ToString(), ["lights"] = uKey.ToString() };
        Check(gKey == Key.G && bKey == Key.B && uKey == Key.U, $"the default keys are G, B and U ({gKey}, {bKey}, {uKey})");

        void RetractAllGear()
        {
            var vessel = S().World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
            var states = new Dictionary<string, DeployState>(vessel.DeployStates ?? new Dictionary<string, DeployState>(), StringComparer.Ordinal);
            foreach (var p in vessel.AssemblyParts!.Where(p => p.PartName is not null && p.PartName.Contains("Gear", StringComparison.OrdinalIgnoreCase)))
                states[p.PartInstanceId] = new DeployState(DeployPhase.Retracted);
            S().World.SetDeployStates(DemoFreePlaySession.PrimaryVesselIndex, states);
        }

        // ---- Aeris 4A: gear and brake ----
        Add(() => Launch(flight, "Aeris 4A", CraftFacility.Sph, SpawnSite.Runway), 6.0);
        Add(() =>
        {
            Check(!flight.HubActive && S().GearDown is not null, "Aeris 4A must be in flight with landing gear");
            Look("aeris.lights", R().LightsButton, false, disabled: S().LightsOn is null);
            Look("aeris.gearAtStart", R().GearButton, S().GearDown == true);
            Look("aeris.brakeAtStart", R().BrakeButton, false);
            Check(S().GearDown == true, "the gear starts down");
            Shot("switches-aeris-start.png");
            // Plan 360: in a plane the key bound to "yaw left" (A) rolls left and the key bound to "roll left" (Q) yaws left.
            Press(Bind(flight, "flight.yaw_negative"));
        }, 0.4);
        Add(() =>
        {
            var c = S().CurrentControls;
            Release(Bind(flight, "flight.yaw_negative"));
            Check(c.RollRate < -0.01 && Math.Abs(c.YawRate) < 1e-9, $"A in a plane must roll left, roll {c.RollRate} yaw {c.YawRate}");
            Press(Bind(flight, "flight.roll_negative"));
        }, 0.4);
        Add(() =>
        {
            var c = S().CurrentControls;
            Release(Bind(flight, "flight.roll_negative"));
            Check(c.YawRate < -0.01 && Math.Abs(c.RollRate) < 1e-9, $"Q in a plane must yaw left, yaw {c.YawRate} roll {c.RollRate}");
            Press(gKey);
        }, 0.3);
        Add(() => Release(gKey), 0.4);
        Add(() =>
        {
            Check(S().GearDown == false, "G with the gear down must raise it");
            Look("aeris.afterGUp", R().GearButton, false);
            Shot("switches-aeris-gear-up.png");
            Press(gKey);
        }, 0.3);
        Add(() => Release(gKey), 0.4);
        Add(() =>
        {
            Check(S().GearDown == true, "G with the gear up must lower it");
            Look("aeris.afterGDown", R().GearButton, true);
            RetractAllGear();
        }, 0.4);
        Add(() =>
        {
            Check(S().GearDown == false, "gear set up from outside the key: the state must read up");
            Look("aeris.retractedOutside", R().GearButton, false);
        }, 0.2);
        Add(() => Click(R().GearButton), 0.4);
        Add(() =>
        {
            Check(S().GearDown == true, "a click on the gear button must lower the gear");
            Look("aeris.afterClick", R().GearButton, true);
            Shot("switches-aeris-gear-clicked.png");
            Press(bKey);
        }, 0.4);
        Add(() =>
        {
            Check(S().BrakesApplied && S().CurrentControls.Brake > 0.99, "B held must apply the brake");
            Look("aeris.bHeld", R().BrakeButton, true);
            Shot("switches-aeris-brake-held.png");
            Release(bKey);
        }, 0.4);
        Add(() =>
        {
            Check(!S().BrakesApplied && S().CurrentControls.Brake < 0.01, "B released must free the brake");
            Look("aeris.bReleased", R().BrakeButton, false);
            Click(R().BrakeButton);
        }, 0.4);
        Add(() =>
        {
            Check(S().BrakeLatched && S().CurrentControls.Brake > 0.99, "a click on the brake button must keep the brake on");
            Look("aeris.brakeClicked", R().BrakeButton, true);
            Shot("switches-aeris-brake-latched.png");
            Click(R().BrakeButton);
        }, 0.4);
        Add(() =>
        {
            Check(!S().BrakeLatched && S().CurrentControls.Brake < 0.01, "a second click must release the brake");
            Look("aeris.brakeClickedAgain", R().BrakeButton, false);
            // Plan 375 (owner): a tap on B (under 0.3 s) toggles the latched brakes, a hold brakes while down and returns to the latched state.
            Press(bKey);
        }, 0.1);
        Add(() => Release(bKey), 0.4);
        Add(() =>
        {
            Check(S().BrakeLatched && S().CurrentControls.Brake > 0.99, "a tap on B must latch the brakes on");
            Look("aeris.tapOn", R().BrakeButton, true);
            Press(bKey);
        }, 0.1);
        Add(() => Release(bKey), 0.4);
        Add(() =>
        {
            Check(!S().BrakeLatched && S().CurrentControls.Brake < 0.01, "a second tap must latch the brakes off");
            Look("aeris.tapOff", R().BrakeButton, false);
            Press(bKey);
        }, 0.8);
        Add(() =>
        {
            Check(!S().BrakeLatched && S().CurrentControls.Brake > 0.99, "a hold of B must brake while down without latching");
            Release(bKey);
        }, 0.4);
        Add(() =>
        {
            Check(!S().BrakeLatched && S().CurrentControls.Brake < 0.01, "releasing a held B must return to the latched state (off)");
            Look("aeris.holdReleased", R().BrakeButton, false);
            // Plan 375 (owner): in the plane layout A and D roll, but the nose wheel steers from them (D turns it right).
            Press(Bind(flight, "flight.yaw_positive"));
        }, 0.7);
        Add(() =>
        {
            var c = S().CurrentControls;
            report["aeris.steerRight"] = new Dictionary<string, object?> { ["wheelSteer"] = c.WheelSteer, ["rollRate"] = c.RollRate, ["angleRad"] = S().LargestWheelSteeringAngleRadians };
            Check(c.WheelSteer > 0.5 && c.RollRate > 0.01, $"D in a plane must roll right and carry the wheel steer, steer {c.WheelSteer} roll {c.RollRate}");
            Check(S().LargestWheelSteeringAngleRadians > 0.01, $"holding D must turn the nose wheel right, angle {S().LargestWheelSteeringAngleRadians}");
            Release(Bind(flight, "flight.yaw_positive"));
            flight.FlightHud!.RequestSpaceCentre();
        }, 1.5);

        // ---- Crater Crawler: lights ----
        Add(() =>
        {
            Check(flight.HubActive, "Space Centre must return to the hub");
            Launch(flight, "Crater Crawler", CraftFacility.Sph, SpawnSite.Runway);
        }, 6.0);
        Add(() =>
        {
            Check(S().LightsOn is not null, "Crater Crawler must have lights");
            Look("crawler.gear", R().GearButton, false, disabled: true);
            Look("crawler.lightsAtStart", R().LightsButton, false);
            Shot("switches-crawler-start.png");
            Press(uKey);
        }, 0.3);
        Add(() => Release(uKey), 0.4);
        Add(() =>
        {
            Check(S().LightsOn == true, "U must switch the lights on");
            Look("crawler.afterU", R().LightsButton, true);
            Shot("switches-crawler-lights-on.png");
            Press(uKey);
        }, 0.3);
        Add(() => Release(uKey), 0.4);
        Add(() =>
        {
            Check(S().LightsOn == false, "U again must switch the lights off");
            Look("crawler.afterUAgain", R().LightsButton, false);
            var s = S();
            var light = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!.First(p => p.PartName is { } n && n.StartsWith("spotLight", StringComparison.Ordinal));
            var err = s.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, light.PartInstanceId, DemoFreePlaySession.ActionToggleLight);
            Check(err is null, "the action switching one light on must work: " + err);
        }, 0.4);
        Add(() =>
        {
            Check(S().LightsOn == true, "one light on by an action must read as lights on");
            Look("crawler.afterAction", R().LightsButton, true);
            Click(R().LightsButton);
        }, 0.4);
        Add(() =>
        {
            Check(S().LightsOn == false, "a click with a light on must switch every light off");
            Look("crawler.clickedOff", R().LightsButton, false);
            Click(R().LightsButton);
        }, 0.4);
        Add(() =>
        {
            Check(S().LightsOn == true, "a click with the lights off must switch them on");
            Look("crawler.clickedOn", R().LightsButton, true);
            Shot("switches-crawler-lights-clicked.png");
        }, 0.2);
    }
}
