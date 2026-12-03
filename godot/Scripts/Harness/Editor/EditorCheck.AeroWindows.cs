// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1652, <c>editor-part-mods -mods-aero-windows</c> (native mod layer on, <c>PERIAPSIS_MODHOST_NATIVE_MODS</c> naming the replacement-aerodynamics mod and
/// its dependencies): the Kerbal X in the assembly building, the mod's one toolbar button opens its editor analysis window (<c>editor-aero.png</c>); the craft
/// launched, the same button opens its flight data window (<c>flight-aero.png</c>). The mod's settings window in the space centre is in
/// <c>FerramAerospaceFromDllTests</c>. The mod's numbers are its own model's (it does not fly the craft, our aerodynamics does).
/// </summary>
public sealed partial class EditorCheck
{
    private const string AeroSettingsOwner = "FerramAerospaceResearch.FARDebugAndSettings";

    private void AddAeroWindowsScript()
    {
        var report = new Dictionary<string, object?>();
        _report["aeroWindows"] = report;
        Do(() => Check(Editor.LoadFile(System.IO.Path.Combine(_installPath, "Ships", "VAB", "Kerbal X.craft")), "the Kerbal X must load into the editor"));
        Wait(1.5);
        Do(() =>
        {
            var provider = NativeProvider;
            Check(provider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            var buttons = provider?.ToolbarButtons().Select(b => b.Owner).ToArray() ?? System.Array.Empty<string>();
            report["editorButtons"] = buttons;
            var b = provider?.ToolbarButtons().FirstOrDefault(x => x.Owner == AeroSettingsOwner);
            Check(b is not null, "the aerodynamics mod's button is up in the editor: " + string.Join(", ", buttons));
            if (b is not null)
                provider!.ToolbarPress(b.Key);
        });
        Wait(1.0);
        Do(() =>
        {
            NativeProvider?.GuiPass();
            var lines = WindowLines(NativeProvider);
            report["editorWindows"] = lines;
            Check(lines.Any(l => l.StartsWith("FerramAerospaceResearch.FARGUI.FAREditorGUI.EditorGUI", System.StringComparison.Ordinal)),
                "the editor analysis window is drawn: " + string.Join(" | ", lines));
            Shot("editor-aero.png");
            var b = NativeProvider?.ToolbarButtons().FirstOrDefault(x => x.Owner == AeroSettingsOwner);
            if (b is not null)
                NativeProvider!.ToolbarPress(b.Key); // closed again: the flight opens its own window from the same button
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount >= 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var provider = NativeProvider;
            var buttons = provider?.ToolbarButtons().Select(b => $"{b.Owner} on={b.On}").ToArray() ?? System.Array.Empty<string>();
            report["flightButtons"] = buttons;
            var b = provider?.ToolbarButtons().FirstOrDefault(x => x.Owner == AeroSettingsOwner);
            Check(b is not null, "the aerodynamics mod's button is up in flight: " + string.Join(", ", buttons));
            if (b is not null)
                provider!.ToolbarPress(b.Key);
        });
        Wait(1.5);
        Do(() =>
        {
            NativeProvider?.GuiPass();
            var lines = WindowLines(NativeProvider);
            report["flightWindows"] = lines;
            Check(lines.Any(l => l.StartsWith("FerramAerospaceResearch.FARGUI.FARFlightGUI", System.StringComparison.Ordinal)),
                "the flight data window is drawn: " + string.Join(" | ", lines));
            Shot("flight-aero.png");
            // Plan 1659: the flight window's section toggles (their labels are the mod's; matched by a word, recorded in the report).
            var w = NativeProvider?.GuiWindows().FirstOrDefault(x => x.Owner.StartsWith("FerramAerospaceResearch.FARGUI.FARFlightGUI", System.StringComparison.Ordinal));
            report["flightWindowElements"] = w?.Elements.Select(e => e.Text).Where(t => t.Length > 0).ToArray();
            AeroClick(w, "Data");
        });
        Wait(1.0);
        Do(() =>
        {
            NativeProvider?.GuiPass();
            report["flightDataWindows"] = WindowLines(NativeProvider);
            // Plan 1660: the Flight Data window's rows are lines of its labels (the head draws every line, not only the first).
            var data = NativeProvider?.GuiWindows().FirstOrDefault(x => x.Title.Contains("Flight Data", System.StringComparison.Ordinal));
            var rows = data?.Elements.Select(e => e.Text.Split('\n').Length).DefaultIfEmpty(0).Max() ?? 0;
            report["flightDataRows"] = rows;
            report["flightDataText"] = data?.Elements.Select(e => e.Text).ToArray();
            Check(rows >= 10, $"the Flight Data window has its rows (lines in its longest label: {rows})");
            Shot("flight-aero-data.png");
            var w = NativeProvider?.GuiWindows().FirstOrDefault(x => x.Owner.StartsWith("FerramAerospaceResearch.FARGUI.FARFlightGUI", System.StringComparison.Ordinal));
            // The mod's flight window has no separate stability button (its toggles row reads "Flight Assistance Toggles: Roll Yaw Pitch AoA DPCR");
            // the stability-assist settings are in its settings window [P: by its title and contents in the picture].
            AeroClick(w, "Flt Settings");
        });
        Wait(1.0);
        Do(() =>
        {
            NativeProvider?.GuiPass();
            report["flightStabilityWindows"] = WindowLines(NativeProvider);
            Shot("flight-aero-stability.png");
            // Plan 1660: the settings window's group selector, switched to the stability-assist group.
            var w = NativeProvider?.GuiWindows().FirstOrDefault(x => x.Title == "FARFlightSettings");
            report["settingsElements"] = w?.Elements.Select(e => $"{e.Kind} '{e.Text}' [{string.Join("/", e.Choices)}] v={e.Value}").ToArray();
            SelectAeroSettingsGroup(w, "Stab");
        });
        Wait(1.0);
        Do(() =>
        {
            NativeProvider?.GuiPass();
            var w = NativeProvider?.GuiWindows().FirstOrDefault(x => x.Title == "FARFlightSettings");
            report["settingsDropDown"] = NativeProvider?.GuiWindows().SelectMany(x => x.Elements.Select(e => $"{x.Title}: {e.Kind} '{e.Text}'"))
                .Where(l => !l.EndsWith("''", System.StringComparison.Ordinal)).ToArray();
            SelectAeroSettingsGroup(w, "Stab"); // a drop-down opened by the first click is chosen from here
        });
        Wait(1.0);
        Do(() =>
        {
            NativeProvider?.GuiPass();
            var w = NativeProvider?.GuiWindows().FirstOrDefault(x => x.Title == "FARFlightSettings");
            var after = w?.Elements.Select(e => $"{e.Kind} '{e.Text}'").ToArray() ?? System.Array.Empty<string>();
            report["settingsStabilityElements"] = after;
            Check(after.Any(l => l.Contains('▼') && l.Contains("Stab", System.StringComparison.OrdinalIgnoreCase)),
                "the settings window shows the stability-assist group: " + string.Join(" | ", after));
            Shot("flight-aero-stability-group.png");
        });
    }

    /// <summary>Plan 1660: picks the group whose name holds <paramref name="word"/> in the settings window: a selection control by its choice, else a
    /// button with that text (an open drop-down's entry). False when neither is there.</summary>
    private bool SelectAeroSettingsGroup(ExternalGuiWindow? window, string word)
    {
        if (window is null)
            return false;
        foreach (var e in window.Elements)
        {
            var i = e.Choices.ToList().FindIndex(c => c.Contains(word, System.StringComparison.OrdinalIgnoreCase));
            if (i >= 0)
            {
                NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Value, e.Key, i));
                return true;
            }
        }
        // An open drop-down lists its entries in a window of its own (or the screen layer): any window's control with the word.
        var b = NativeProvider!.GuiWindows().SelectMany(w => w.Elements)
            .FirstOrDefault(x => x.Kind is ExternalGuiKind.Button or ExternalGuiKind.Toggle && x.Text.Contains(word, System.StringComparison.OrdinalIgnoreCase));
        b ??= window.Elements.FirstOrDefault(x => x.Text.Contains('▼')); // closed: open the drop-down (its toggle reads "▼ <group> ▼")
        if (b is null)
            return false;
        NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, b.Key));
        return true;
    }

    /// <summary>
    /// Plan 1673, <c>editor-part-mods -mods-aero-fly</c> (as <c>-mods-aero-windows</c>, plus <c>PERIAPSIS_MODHOST_NATIVE_AERO=1</c>): the Aeris 4A launched from
    /// the hangar is held at 1,000 m, 200 m/s and 3 degrees until the mod's model has flown it for 50 ticks, then released (plan 1681) with stability assist
    /// on to a scripted pilot that works the stick and throttle on the mod's forces; plan 1682: it flies a turn (5 s level, bank 30 degrees until the heading
    /// has turned 90, back to level for 15 s; <see cref="AeroTurnPilot"/>). The report's <c>aeroFly</c> lists altitude, airspeed, angle of attack, bank,
    /// heading change and the mod's lift and drag every 2 s; held: every released tick flew on the mod's load and the pilot's turn checks passed.
    /// </summary>
    private void AddAeroFlyScript()
    {
        var report = new Dictionary<string, object?>();
        _report["aeroFly"] = report;
        var rows = new List<string>();
        report["rows"] = rows;
        var held = 0;
        var released = 0;
        var onMod = 0;
        Do(() => Check(Editor.LoadFile(System.IO.Path.Combine(_installPath, "Ships", "SPH", "Aeris 4A.craft")), "the Aeris 4A must load into the hangar"));
        Wait(1.0);
        Do(() =>
        {
            Check(ExternalModules.ReplaceAerodynamics, "the aerodynamics hook must be on (PERIAPSIS_MODHOST_NATIVE_AERO=1)");
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount >= 1 && _stepSeconds > 2.0);
        // Held until the mod's voxel model is built and its load has flown 50 ticks (at most 60 s).
        Add(() =>
        {
            var s = Flight!.Session!;
            AeroFlyPlace(s, 1000, 200, 3);
            if (s.ExternalAeroApplied)
                held++;
            if (held < 50 && _stepSeconds < 60.0)
            {
                report["holdDiagnostic"] = NativeProvider?.AeroDiagnostic;
                return false;
            }
            report["heldTicksOnModLoad"] = held;
            report["holdSeconds"] = _stepSeconds;
            return true;
        });
        // Plan 1682: released with stability assist on, a pilot flies a turn through the session's controls, as the keys would: 5 s level, a 30 degree bank
        // held until the heading has turned 90 degrees, back to wings level and 15 s more (the law of the modhost test's TurnPilot). The stick reaches the
        // mod's control surfaces and the assist flies by their authority.
        var releaseAt = 0.0;
        var staged = false;
        var turnShot = false;
        var pilot = new AeroTurnPilot();
        (double Pitch, double Roll, double Throttle) last = default;
        Do(() =>
        {
            var s = Flight!.Session!;
            s.StabilityAssistEnabled = true;
            releaseAt = _stepSeconds;
            Flight.ScriptedControls = session =>
            {
                var (alt, speed, vs, bank, _) = AeroFlyReadout(session);
                last = pilot.Fly(_stepSeconds - releaseAt, alt, speed, vs, bank, AeroFlyHeading(session));
                var stage = !staged; // the first frame starts the engines (the craft came from the hangar unstaged)
                staged = true;
                return new Periapsis.Sim.Physics.FlightControls(last.Throttle, session.CurrentControls.Attitude, last.Pitch, 0, last.Roll, StageRequested: stage);
            };
        });
        Add(() =>
        {
            var s = Flight!.Session!;
            released++;
            if (s.ExternalAeroApplied)
                onMod++;
            var (alt, speed, vs, bank, aoa) = AeroFlyReadout(s);
            if (released % 60 == 0 && s.TryPrimaryPhys(out var ph, out var body))
            {
                var dir = (ph.Velocity - Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(ph.Position, body.RotationPeriod)).Normalized;
                var up = Periapsis.Sim.Math.Vec3.Cross(dir, Periapsis.Sim.Math.Vec3.Cross(s.ControlAttitude.Rotate(Periapsis.Sim.Math.Vec3.UnitY), dir)).Normalized;
                var load = s.LastExternalAero is { } x ? s.EffectiveAttitude.Rotate(x.ForceBody) : Periapsis.Sim.Math.Vec3.Zero;
                var command = s.ControlSurfaceReadout.Command;
                rows.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "t {0:F1} s ({1}): altitude {2:F0} m, airspeed {3:F1} m/s, vertical {4:F1} m/s, AoA {5:F1} deg, bank {6:F1} deg, turned {7:F1} deg, throttle {8:F2}, surface command {9:F2} {10:F2} {11:F2}, mod lift {12:F1} kN, mod drag {13:F1} kN",
                    _stepSeconds - releaseAt, pilot.Phase, alt, speed, vs, aoa, bank, pilot.TurnedDeg, last.Throttle, command.X, command.Y, command.Z,
                    Periapsis.Sim.Math.Vec3.Dot(load, up) / 1000, -Periapsis.Sim.Math.Vec3.Dot(load, dir) / 1000));
            }
            if (pilot.TurnedDeg > 45 && !turnShot)
            {
                turnShot = true;
                Shot("aero-fly-turn.png");
            }
            return pilot.Done || _stepSeconds - releaseAt > 180.0;
        });
        Do(() =>
        {
            Flight!.ScriptedControls = null;
            report["releasedTicks"] = released;
            report["releasedTicksOnModLoad"] = onMod;
            report["turn"] = pilot.Summary;
            report["maxBankDeg"] = pilot.MaxBank;
            report["headingTurnedDeg"] = pilot.TurnedDeg;
            report["worstHeightErrorAfter5s"] = pilot.WorstHeight;
            report["worstBankLast10s"] = pilot.WorstBankLast10;
            report["finalDiagnostic"] = NativeProvider?.AeroDiagnostic;
            Check(held >= 50, $"the mod's load reached the held plane ({held} ticks)");
            Check(released > 0 && onMod == released, $"every released tick flew on the mod's load ({onMod}/{released})");
            Check(pilot.Done, $"the turn finished within 180 s ({pilot.Summary})");
            foreach (var failure in pilot.Failures)
                Check(false, failure);
            Shot("aero-fly.png");
        });
    }

    /// <summary>Plan 1682: the heading of the controlled vessel's horizontal airflow, degrees clockwise from north.</summary>
    private static double AeroFlyHeading(Periapsis.Sim.Presentation.DemoFreePlaySession s)
    {
        if (!s.TryPrimaryPhys(out var ph, out var body))
            return 0;
        var up = ph.Position.Normalized;
        var surface = ph.Velocity - Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(ph.Position, body.RotationPeriod);
        var north = (Periapsis.Sim.Math.Vec3.UnitZ - up * Periapsis.Sim.Math.Vec3.Dot(Periapsis.Sim.Math.Vec3.UnitZ, up)).Normalized;
        var east = Periapsis.Sim.Math.Vec3.Cross(north, up).Normalized;
        return System.Math.Atan2(Periapsis.Sim.Math.Vec3.Dot(surface, east), Periapsis.Sim.Math.Vec3.Dot(surface, north)) * 180 / System.Math.PI;
    }

    /// <summary>
    /// Plan 1682: the turn pilot of <c>-mods-aero-fly</c> (the same law and checks as the modhost test's <c>TurnPilot</c>): 5 s level, a 30 degree bank
    /// until the heading has turned 87 degrees, wings level and 15 s more. Pitch from the climb rate and the height error, roll from the bank error, throttle
    /// from the airspeed. Fails: the bank more than 6 degrees from 30, the heading more than 15 from 90, the height more than 150 m from 1,000 m after 5 s,
    /// the wings more than 5 degrees from level over the last 10 s.
    /// </summary>
    private sealed class AeroTurnPilot
    {
        private const double Altitude = 1000, Airspeed = 200, Bank = 30, Turn = 90, Lead = 3, LevelSeconds = 5, AfterSeconds = 15;
        private double _throttle = 0.5;
        private double _lastT;
        private double? _startHeading;
        private double? _rolloutAt;

        public bool Done { get; private set; }
        public double MaxBank { get; private set; }
        public double WorstHeight { get; private set; }
        public double WorstBankLast10 { get; private set; }
        public double TurnedDeg { get; private set; }
        public string Phase => _rolloutAt is not null ? "rollout" : _lastT > LevelSeconds ? "turn" : "level";

        public List<string> Failures
        {
            get
            {
                var f = new List<string>();
                if (System.Math.Abs(MaxBank - Bank) > 6)
                    f.Add($"bank reached {MaxBank:F1} deg, not {Bank}");
                if (System.Math.Abs(TurnedDeg - Turn) > 15)
                    f.Add($"heading turned {TurnedDeg:F1} deg, not {Turn}");
                if (WorstHeight > 150)
                    f.Add($"height error {WorstHeight:F1} m");
                if (WorstBankLast10 > 5)
                    f.Add($"bank over the last 10 s {WorstBankLast10:F1} deg");
                return f;
            }
        }

        public string Summary => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "max bank {0:F1} deg, heading turned {1:F1} deg, worst height error {2:F1} m, worst bank over the last 10 s {3:F1} deg, roll-out at {4:F1} s",
            MaxBank, TurnedDeg, WorstHeight, WorstBankLast10, _rolloutAt ?? double.NaN);

        public (double Pitch, double Roll, double Throttle) Fly(double t, double alt, double speed, double vs, double bank, double heading)
        {
            var dt = System.Math.Max(0, t - _lastT);
            _lastT = t;
            _startHeading ??= heading;
            var turned = System.Math.Abs(((heading - _startHeading.Value + 540) % 360) - 180);
            TurnedDeg = System.Math.Max(TurnedDeg, turned);
            double target = 0;
            if (t > LevelSeconds && _rolloutAt is null)
            {
                target = Bank;
                MaxBank = System.Math.Max(MaxBank, System.Math.Abs(bank));
                if (TurnedDeg >= Turn - Lead)
                    _rolloutAt = t;
            }
            if (t > LevelSeconds)
                WorstHeight = System.Math.Max(WorstHeight, System.Math.Abs(alt - Altitude));
            if (_rolloutAt is { } r)
            {
                if (t > r + AfterSeconds - 10)
                    WorstBankLast10 = System.Math.Max(WorstBankLast10, System.Math.Abs(bank));
                if (t > r + AfterSeconds)
                    Done = true;
            }
            var pitch = System.Math.Clamp(0.04 * vs + 0.01 * (alt - Altitude), -0.785, 0.785); // a positive pitch rate is nose down
            var roll = System.Math.Clamp(0.015 * (bank - target), -0.25, 0.25); // a positive roll rate lowers the bank as the readout measures it
            _throttle = System.Math.Clamp(_throttle + dt * 0.005 * (Airspeed - speed), 0, 1);
            return (pitch, roll, System.Math.Clamp(_throttle + 0.05 * (Airspeed - speed), 0, 1));
        }
    }

    /// <summary>Plan 1681: altitude (m), airspeed (m/s), vertical speed (m/s), bank (degrees) and angle of attack (degrees) of the controlled vessel.</summary>
    private static (double Alt, double Speed, double Vs, double BankDeg, double AoaDeg) AeroFlyReadout(Periapsis.Sim.Presentation.DemoFreePlaySession s)
    {
        if (!s.TryPrimaryPhys(out var ph, out var body))
            return (0, 0, 0, 0, 0);
        var up = ph.Position.Normalized;
        var surface = ph.Velocity - Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(ph.Position, body.RotationPeriod);
        var flow = surface.Normalized;
        var nose = s.ControlAttitude.Rotate(Periapsis.Sim.Math.Vec3.UnitZ);
        var top = s.ControlAttitude.Rotate(Periapsis.Sim.Math.Vec3.UnitY);
        var lift = Periapsis.Sim.Math.Vec3.Cross(flow, Periapsis.Sim.Math.Vec3.Cross(top, flow)).Normalized;
        var right = Periapsis.Sim.Math.Vec3.Cross(top, nose).Normalized;
        var bank = System.Math.Atan2(-Periapsis.Sim.Math.Vec3.Dot(right, up), Periapsis.Sim.Math.Vec3.Dot(top, up)) * 180 / System.Math.PI;
        var aoa = System.Math.Atan2(Periapsis.Sim.Math.Vec3.Dot(nose, lift), Periapsis.Sim.Math.Vec3.Dot(nose, flow)) * 180 / System.Math.PI;
        return (ph.Position.Magnitude - body.EquatorialRadius!.Value, surface.Magnitude, Periapsis.Sim.Math.Vec3.Dot(ph.Velocity, up), bank, aoa);
    }

    /// <summary>Plan 1673: the airflow from the east at <paramref name="speed"/>, wings level, the nose up by <paramref name="aoaDeg"/> (as <c>Plane355.Place</c>).</summary>
    private static void AeroFlyPlace(Periapsis.Sim.Presentation.DemoFreePlaySession s, double alt, double speed, double aoaDeg)
    {
        if (!s.TryPrimaryPhys(out var phys, out var body))
            return;
        var radius = body.EquatorialRadius!.Value;
        var theta = body.RotationAngleAt(s.UniversalTime);
        var here = Periapsis.Sim.Frames.BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = here.Normalized;
        var north = (Periapsis.Sim.Math.Vec3.UnitZ - up * Periapsis.Sim.Math.Vec3.Dot(Periapsis.Sim.Math.Vec3.UnitZ, up)).Normalized;
        var east = Periapsis.Sim.Math.Vec3.Cross(north, up).Normalized;
        var vBf = east * speed;
        var position = Periapsis.Sim.Frames.BodyFixedFrame.ToInertial(up * (radius + alt), theta);
        var velocity = Periapsis.Sim.Frames.BodyFixedFrame.ToInertial(vBf, theta) + Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
        s.SetPrimaryPhysics(new Periapsis.Sim.Physics.PhysicsState(phys.DominantBodyId, position, velocity, s.UniversalTime, phys.Mass));
        var nose = vBf.Normalized;
        var axis0 = Periapsis.Sim.Math.Vec3.Cross(Periapsis.Sim.Math.Vec3.UnitZ, nose);
        var aim = axis0.SqrMagnitude < 1e-18 ? Periapsis.Sim.Math.Quat.Identity
            : Periapsis.Sim.Math.Quat.FromAxisAngle(axis0.Normalized, System.Math.Acos(System.Math.Clamp(Periapsis.Sim.Math.Vec3.Dot(Periapsis.Sim.Math.Vec3.UnitZ, nose), -1.0, 1.0)));
        var wantedTop = (up - nose * Periapsis.Sim.Math.Vec3.Dot(up, nose)).Normalized;
        var top = aim.Rotate(Periapsis.Sim.Math.Vec3.UnitY);
        var roll = System.Math.Atan2(Periapsis.Sim.Math.Vec3.Dot(Periapsis.Sim.Math.Vec3.Cross(top, wantedTop), nose), Periapsis.Sim.Math.Vec3.Dot(top, wantedTop));
        aim = (Periapsis.Sim.Math.Quat.FromAxisAngle(nose, roll) * aim).Normalized;
        var att = (aim * s.ControlFrame.Inverse).Normalized;
        s.SetPrimaryAttitude((Periapsis.Sim.Math.Quat.FromAxisAngle(Periapsis.Sim.Math.Vec3.UnitZ, theta) * att).Normalized);
        var c = s.ControlAttitude;
        var axis = Periapsis.Sim.Math.Vec3.Cross(c.Rotate(Periapsis.Sim.Math.Vec3.UnitZ), c.Rotate(Periapsis.Sim.Math.Vec3.UnitY));
        s.SetPrimaryAttitude((Periapsis.Sim.Math.Quat.FromAxisAngle(axis.Normalized, aoaDeg * System.Math.PI / 180) * c * s.ControlFrame.Inverse).Normalized);
    }

    /// <summary>Plan 1659: clicks the first element of <paramref name="window"/> whose text holds <paramref name="word"/>; false when there is none.</summary>
    private bool AeroClick(ExternalGuiWindow? window, string word)
    {
        var e = window?.Elements.FirstOrDefault(x => x.Text.Contains(word, System.StringComparison.OrdinalIgnoreCase));
        Check(e is not null, $"the flight window has a '{word}' toggle: " + string.Join(" | ", window?.Elements.Select(x => x.Text).Where(t => t.Length > 0) ?? System.Array.Empty<string>()));
        if (e is null)
            return false;
        NativeProvider!.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, e.Key));
        return true;
    }
}
