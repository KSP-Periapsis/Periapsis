// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1683, <c>-mods-autopilot ascent</c> after <c>-mods-flight-computers</c>: the autopilot mod's ascent guidance flies the Kerbal X from the pad. Its
/// ascent window is opened from its menu, the target orbit set to 80 km, its autostage switched on and the autopilot engaged; it then drives the throttle,
/// the staging (through our staging) and the steering (through the fly-by-wire pass) by itself. Sampled every 10 s for up to 9 minutes; the apoapsis and
/// periapsis reached, the stages fired and the mod's exceptions are reported. <c>flight-ascent.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    private static Periapsis.Sim.World.ExternalGuiWindow? AscentWindow() =>
        NativeProvider?.GuiWindows().FirstOrDefault(w => w.Owner == "MuMech.MechJebCore" && w.Title.Contains("Ascent", System.StringComparison.Ordinal));

    /// <summary>
    /// Plan 1867: MechJeb's Engage control of the ascent window. A button (IMGUI or uGUI) or a toggle drawn with the text "Engage" (MechJeb's
    /// <c>#MechJeb_Ascent_button2</c>, "Engage autopilot"); not "Disengage", which is the same word with a prefix and the button shown while guidance flies.
    /// </summary>
    private static bool IsEngageControl(ExternalGuiElement e) =>
        (e.Kind == ExternalGuiKind.Button || e.Kind == ExternalGuiKind.Toggle)
        && e.Text.Contains("Engage", System.StringComparison.OrdinalIgnoreCase)
        && !e.Text.Contains("Disengage", System.StringComparison.OrdinalIgnoreCase);

    private static string ElementLine(ExternalGuiElement e) =>
        $"{e.Kind}:{e.Text.Replace("\n", " ")}{(e.Kind == ExternalGuiKind.Toggle ? "=" + e.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "")}";

    /// <summary>The text field drawn after the first label holding <paramref name="label"/> in <paramref name="window"/>, or null.</summary>
    private static ExternalGuiElement? FieldAfter(ExternalGuiWindow window, string label)
    {
        var at = window.Elements.ToList().FindIndex(e => e.Kind == ExternalGuiKind.Label && e.Text.Contains(label, System.StringComparison.OrdinalIgnoreCase));
        return at < 0 ? null : window.Elements.Skip(at + 1).FirstOrDefault(e => e.Kind == ExternalGuiKind.TextField);
    }

    /// <summary>Plan 1700: the flight-UT window traced frame by frame (the apoapsis and the circularise switch, plan 1689: about 11,861 s) and its line cap.</summary>
    private const double SwitchTraceFromUt = 11940.0;
    private const double SwitchTraceToUt = 11990.0;
    private const int SwitchTraceMaxLines = 2400;
    private int _tracedStage = int.MinValue;

    /// <summary>
    /// Plan 1700: the sim's side of one frame: the attitude the session integrates (its quaternion and body rate), the controls it applies, the torques of
    /// the last step (reaction wheels, RCS), the power and the propellant the torque sources draw on, and the control authority.
    /// </summary>
    private string SwitchTraceLine()
    {
        var s = Flight!.Session!;
        var q = s.EffectiveAttitude;
        var w = s.AngularVelocity;
        var wh = s.LastWheelTorqueBody;
        var rc = s.LastRcsTorqueBody;
        var c = s.CurrentControls;
        var inv = s.World.Vessels[0].Inventory;
        var pools = inv is null ? "none" : string.Join(";", inv.Tanks.GroupBy(t => t.Definition.Name)
            .Select(g => g.Key + ":" + g.Sum(t => t.Amount).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "/" + g.Sum(t => t.MaxAmount).ToString("F0", System.Globalization.CultureInfo.InvariantCulture)));
        return
            $"ut={s.UniversalTime:F2} hz={s.PhysicsRateHz:F0} phys={s.PrimaryInPhysics} q=({q.X:F4},{q.Y:F4},{q.Z:F4},{q.W:F4}) "
            + $"simW=({w.X:F4},{w.Y:F4},{w.Z:F4}) ctrl=(p{c.PitchRate:F2},y{c.YawRate:F2},r{c.RollRate:F2},t{c.Throttle:F2}) "
            + $"wheel=({wh.X:F2},{wh.Y:F2},{wh.Z:F2}) rcsTorque=({rc.X:F2},{rc.Y:F2},{rc.Z:F2}) rcsOn={s.RcsEnabled} assistOn={s.StabilityAssistEnabled} "
            + $"auth={s.HasControlAuthority} outOfPower={s.IsOutOfPower} ec={s.EcState.Ec:F1} attDyn={s.AttitudeDynamicsActive} pools=[{pools}] "
            + $"cmd={(s.ExternalAutopilot is { } a ? $"{a.Pitch:F3},{a.Yaw:F3},{a.Roll:F3}" : "none")}";
    }

    /// <summary>Plan 1693: the wall-clock budget of the ascent scenario, boot included.</summary>
    private const double AscentTimeoutSeconds = 3600.0;

    /// <summary>Plan 1693: flight seconds sampled from the first sample on (the ascent, circularisation and about one orbit after it).</summary>
    private const double AscentSampleSpanSeconds = 1800.0;

    /// <summary>
    /// Plan 1902: the window of the circularisation burn's ignition, traced every <see cref="NodeTracePeriodSeconds"/> of flight time: our throttle, the
    /// thrust, the warp, the remaining burn, and MechJeb's node executor and vessel-state fields (its lead and burn time, its UT, its trigger). The
    /// <c>-ascent-until</c> argument (flight UT) ends the scenario there, so the run does not sample the whole span.
    /// </summary>
    private const double NodeTraceFromUt = 11800.0;
    private const double NodeTraceToUt = 12000.0;
    private const double NodeTracePeriodSeconds = 0.25;
    private const int NodeTraceMaxLines = 1200;
    private double _lastNodeTraceUt = double.NegativeInfinity;
    private bool _nodeTimingLogged;

    /// <summary>Plan 1902 (diagnostics): one line of the node trace: the clock, throttle, thrust, warp, remaining burn and MechJeb's node-side fields.</summary>
    private string NodeTraceLine()
    {
        var s = Flight!.Session!;
        var hud = s.BuildFlightHudSnapshot();
        var provider = NativeProvider;
        var exec = provider is null ? "" : string.Join(" ", provider.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleNodeExecutor"));
        var vstate = provider is null ? "" : string.Join(" ", provider.DumpModuleField("MechJebCore", "VesselState")
            .Where(l => l.Contains("time", System.StringComparison.OrdinalIgnoreCase) || l.Contains("thrust", System.StringComparison.OrdinalIgnoreCase)
                || l.Contains("accel", System.StringComparison.OrdinalIgnoreCase) || l.Contains("burn", System.StringComparison.OrdinalIgnoreCase)));
        var head = System.FormattableString.Invariant($"ut={s.UniversalTime:F2} warp={s.CurrentWarpRate:F1} hz={s.PhysicsRateHz:F0} stage={s.CurrentStage} thrustKn={s.AppliedThrustNewtons / 1000.0:F0} appThr={s.AppliedThrottle:F2} mjThr={s.MechJebThrottle:F2} remainingDv={RemainingBurnMetres():F2} ap={hud?.ApoapsisAltitudeMetres ?? double.NaN:F0} pe={hud?.PeriapsisAltitudeMetres ?? double.NaN:F0}");
        var orbit = provider is null ? "" : provider.DumpLiveOrbit();
        return head + " orbit=[" + orbit + "] exec=[" + exec + "] vstate=[" + vstate + "]";
    }

    /// <summary>
    /// Plan 1693: the primary vessel's electric state and reaction-wheel torque for the question of the lost attitude torque: the pool (charge, capacity),
    /// the session's own readings (draw, generation, depletion, control authority and why control is lost), physics or rails, each EC tank by part, the
    /// vessels with their ids and pools, and the wheels' torque of the last step.
    /// </summary>
    private string ElectricSample()
    {
        var s = Flight!.Session!;
        var world = s.World;
        var entry = world.Vessels[0];
        var inv = entry.Inventory;
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        if (entry.AssemblyParts is { } parts)
            foreach (var p in parts)
                names[p.PartInstanceId] = p.PartName;
        string PartLabel(string id) => names.TryGetValue(id, out var n) ? n : id;
        var ecByPart = inv is null ? "none" : string.Join(";", inv.Tanks
            .Where(t => t.Definition.Name == "ElectricCharge")
            .GroupBy(t => t.OwnerPartInstanceId ?? "-")
            .Select(g => PartLabel(g.Key) + ":" + g.Sum(t => t.Amount).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                + "/" + g.Sum(t => t.MaxAmount).ToString("F0", System.Globalization.CultureInfo.InvariantCulture)
                + " s" + g.Min(t => t.Stage) + " x" + g.Count()));
        var vessels = string.Join(";", world.Vessels.Select((v, i) =>
            $"{i}:{v.Vessel.Name}:{(v.OnRails ? "rails" : "phys")}:pid={(v.Pid is { Length: > 6 } pid ? pid[..6] : v.Pid ?? "-")}:pool={(v.Inventory is { } vi ? vi.PoolElectricCharge.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) : "-")}"));
        var wheel = s.LastWheelTorqueBody;
        var pool = System.FormattableString.Invariant($"ec pool={inv?.PoolElectricCharge ?? double.NaN:F1}/{inv?.PoolElectricChargeCapacity ?? double.NaN:F1} state={s.EcState.Ec:F1}/{s.EcState.MaxEc:F1} draw={s.LastEcDrawRate:F3} gen={s.LastEcGenerationRate:F3} depleted={s.IsEcDepleted} outOfPower={s.IsOutOfPower}");
        var control = System.FormattableString.Invariant($"authority={s.HasControlAuthority} lost={s.ControlLostReason ?? "no"} lostCommand={s.HasLostCommand} physics={s.PrimaryInPhysics} rails={(entry.OnRails ? "yes" : "no")} wheelTorque=({wheel.X:F2},{wheel.Y:F2},{wheel.Z:F2})");
        return pool + " " + control + " ecParts=[" + ecByPart + "] vessels=[" + vessels + "]";
    }

    private string AscentSample()
    {
        var s = Flight!.Session!;
        var hud = s.BuildFlightHudSnapshot();
        s.TryGetPrimaryAltitudes(out _, out var sea);
        return System.FormattableString.Invariant(
            $"t={s.UniversalTime:F0} alt={sea:F0} ap={hud?.ApoapsisAltitudeMetres ?? double.NaN:F0} pe={hud?.PeriapsisAltitudeMetres ?? double.NaN:F0} hdg={hud?.HeadingDegrees ?? double.NaN:F1} stage={s.CurrentStage} vessels={s.VesselCount} thrust={s.AppliedThrustNewtons / 1000.0:F0}kN twr={hud?.ThrustToWeightRatio ?? double.NaN:F2} ")
            + Rates() + " " + AttitudeError() + " cmd=" + s.ExternalAutopilot
            + System.FormattableString.Invariant($" remainingDv={RemainingBurnMetres():F2}") // plan 1888: the first node's remaining burn (GetBurnVector)
            + System.FormattableString.Invariant($" mjThr={s.MechJebThrottle:F2} appThr={s.AppliedThrottle:F2}")
            + System.FormattableString.Invariant($" hz={s.PhysicsRateHz:F0} warp={s.CurrentWarpRate:F1} reasons={s.PhysicsRateReasons} modExc={NativeProvider?.Digest.Total ?? -1}")
            + PartNames();
    }

    /// <summary>
    /// Plan 1872 (diagnostics): the part names the stand-in vessel holds (the names MechJeb's sim is given). A blank name is counted, and the full list is
    /// logged once when one is seen (the KeyNotFoundException ' (Part)' every frame is a part with no name).
    /// </summary>
    private string PartNames()
    {
        if (NativeProvider is null)
            return "";
        var names = new List<string>();
        foreach (var line in NativeProvider.DumpActiveVesselParts().Skip(1))
        {
            var end = line.IndexOf(" stage=", System.StringComparison.Ordinal);
            names.Add(end > 0 ? line.Substring(0, end) : "?");
        }
        var blank = names.Count(n => n.Length == 0);
        if (blank > 0 && !_blankNamesLogged)
        {
            _blankNamesLogged = true;
            GD.Print("[part-names] blank=" + blank + " all=" + string.Join(" | ", names.Select(n => n.Length == 0 ? "<blank>" : n)));
        }
        return " parts=" + names.Count + " blankParts=" + blank;
    }

    private bool _blankNamesLogged;

    /// <summary>Plan 1693: the attitude controller's own fields that decide its torque (its error, targets, limits, inertia), one line.</summary>
    private string ControllerLine()
    {
        if (NativeProvider is null)
            return "";
        string[] keep = { "attitudeError=", "_desired=", "_error=", "OmegaTarget", "_actuation=", "_targetOmega=", "_targetAlpha=", "_maxAlpha=", "_controlTorque=", "_targetTorque=", "inertia=", "torque=", "_attitudeReference=", "activeController=", "_distance=" };
        var lines = NativeProvider.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAttitudeController")
            .Where(l => keep.Any(k => l.Contains(k, System.StringComparison.Ordinal)))
            .Select(l => l.Replace("\\u003CController\\u003Ek__BackingField.", "C.", System.StringComparison.Ordinal));
        // Plan 1888: MechJeb's VesselState torque, inertia and rate fields (every one that names a torque, the inertia, the rate or the centre of mass).
        var vessel = NativeProvider.DumpModuleField("MechJebCore", "VesselState")
            .Where(l => l.StartsWith("mass=", System.StringComparison.Ordinal) || l.StartsWith("MoI=", System.StringComparison.Ordinal)
                || l.Contains("torque", System.StringComparison.OrdinalIgnoreCase) || l.Contains("angular", System.StringComparison.OrdinalIgnoreCase)
                || l.Contains("CoM", System.StringComparison.Ordinal));
        // Plan 1888: the vessel's MoI and rate, each gimbal's lever and torque, each wheel, and the first node's remaining burn.
        var probe = NativeProvider.DumpTorqueProbe();
        return string.Join(" | ", lines.Concat(vessel).Concat(probe));
    }

    /// <summary>Plan 1888: the first manoeuvre node's remaining burn (metres per second), NaN when there is no node.</summary>
    private double RemainingBurnMetres()
    {
        var line = NativeProvider?.DumpTorqueProbe().FirstOrDefault(l => l.StartsWith("node ", System.StringComparison.Ordinal));
        if (line is null)
            return double.NaN;
        var at = line.IndexOf("remaining=", System.StringComparison.Ordinal);
        var rest = at > 0 ? line[(at + "remaining=".Length)..].Split(' ')[0] : "";
        return double.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var m) ? m : double.NaN;
    }

    /// <summary>Plan 1693: the attitude error in degrees from <see cref="AttitudeError"/> (NaN when it reads "?").</summary>
    private static double AttitudeErrorDegrees()
    {
        var text = AttitudeError();
        var value = text.StartsWith("err=", System.StringComparison.Ordinal) ? text[4..].Split(' ')[0].Replace(',', '.') : "";
        return double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var deg) ? deg : double.NaN;
    }

    /// <summary>Plan 1686: the autopilot's per-stage statistics (vacuum, atmosphere) and our stage stack's rows, as report lines.</summary>
    private string[] StageStatsLines()
    {
        var provider = NativeProvider;
        var lines = new List<string>();
        if (provider is not null)
            foreach (var list in new[] { "VacStats", "AtmoStats" })
                lines.AddRange(provider.DumpModuleItemList("MechJebCore", "_unorderedComputerModules", "MechJebModuleStageStats", list).Select(l => list + " " + l));
        if (Flight?.Session?.BuildFlightHudSnapshot()?.StageStack is { } rows)
            lines.AddRange(rows.Select(r => System.FormattableString.Invariant(
                $"ours stage={r.Stage} engines={r.EngineCount} active={r.ActivatedEngineCount} decouplers={r.DecouplerCount} fuel={r.FuelFraction:F3} dv={r.DeltaVMetresPerSecond:F0}")));
        return lines.ToArray();
    }

    private void AddAutopilotAscentScript(Dictionary<string, object?> report)
    {
        // Plan 1693: boot, the ascent and the coast after it take well over the default 10 minutes on a loaded machine (plan 1689's runs).
        _timeoutSeconds = AscentTimeoutSeconds;
        var ascent = new Dictionary<string, object?>();
        ascent["timeoutSeconds"] = AscentTimeoutSeconds;
        report["ascent"] = ascent;
        var samples = new List<string>();
        ascent["samples"] = samples;
        Do(() =>
        {
            var s = Flight!.Session!;
            s.StabilityAssistEnabled = false;
            Flight.FlightKeys?.Reset();
        });
        // The menu's open state is the mod's own and it animates: press its button every 3 s until the menu lists the ascent entry (20 s at most).
        var lastPress = -10.0;
        var presses = 0;
        var lastClick = -10.0;
        var entryClicks = 0;
        Add(() =>
        {
            var provider = NativeProvider!;
            provider.GuiPass();
            var menu = AutopilotMenu();
            // The menu's entries are toggles (a window shown or not), so any keyed control.
            var entry = menu?.Elements.FirstOrDefault(e => e.Key.Length > 0 && e.Text.Contains("Ascent", System.StringComparison.Ordinal));
            if (menu is not null)
                ascent["menuEntries"] = menu.Elements.Select(ElementLine).ToArray();
            if (AscentWindow() is not null)
            {
                ascent["menuPresses"] = presses;
                return true;
            }
            // A click on a menu entry is sometimes lost (plan 1680, cause not found): click the entry again every 2 s until its window shows.
            if (entry is { Value: < 0.5 } && _stepSeconds - lastClick > 2.0)
            {
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, entry.Key));
                lastClick = _stepSeconds;
                ascent["entryClicks"] = ++entryClicks;
            }
            if (_stepSeconds > 20.0)
            {
                Check(false, "the ascent window opened from the menu: " + string.Join(" | ", WindowLines(provider))
                    + " toolbar: " + string.Join(", ", provider.ToolbarButtons().Select(b => b.Owner)));
                return true;
            }
            if (menu is null && _stepSeconds - lastPress > 3.0 && (provider.ToolbarButtons().FirstOrDefault(b => b.Owner == "MuMech.MechJebModuleMenu")
                ?? provider.ToolbarButtons().FirstOrDefault(b => b.Owner.Contains("MechJeb", System.StringComparison.Ordinal))) is { } mj)
            {
                provider.ToolbarPress(mj.Key);
                lastPress = _stepSeconds;
                presses++;
            }
            return false;
        });
        Wait(0.6);
        Do(() =>
        {
            var provider = NativeProvider!;
            provider.GuiPass();
            var window = AscentWindow();
            ascent["windowBefore"] = window?.Elements.Where(e => e.Kind != ExternalGuiKind.Box).Select(ElementLine).ToArray();
            Check(window is not null, "the ascent window opened: " + string.Join(" | ", WindowLines(provider)));
            if (window is null)
                return;
            // The target orbit: the first text field after the altitude label (the mod's default is its own; 80 km here).
            if (FieldAfter(window, "altitude") is { } altitude)
            {
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Text, altitude.Key, 2, Text: "80"));
                ascent["altitudeFieldWas"] = altitude.Text;
            }
            else
                ascent["altitudeField"] = "not found";
        });
        Wait(0.3);
        Do(() =>
        {
            // Autostage lives in the ascent settings window (a toggle in the ascent window opens it).
            var provider = NativeProvider!;
            provider.GuiPass();
            if (AscentWindow()?.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Toggle && e.Text.Contains("Ascent Settings", System.StringComparison.Ordinal)) is { Value: < 0.5 } settings)
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, settings.Key));
        });
        Wait(0.5);
        Do(() =>
        {
            var provider = NativeProvider!;
            provider.GuiPass();
            var auto = provider.GuiWindows().SelectMany(w => w.Elements)
                .FirstOrDefault(e => e.Kind == ExternalGuiKind.Toggle && e.Text.Contains("Autostage", System.StringComparison.OrdinalIgnoreCase));
            ascent["settingsWindow"] = provider.GuiWindows().Where(w => w.Title.Contains("Settings", System.StringComparison.Ordinal))
                .SelectMany(w => w.Elements.Where(e => e.Key.Length > 0).Select(ElementLine)).ToArray();
            ascent["autostageWas"] = auto?.Value;
            if (auto is { Value: < 0.5 })
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, auto.Key));
        });
        Wait(0.3);
        // Plan 1867: the window's Engage control is drawn once its guidance is laid out (the scenario used to look once, 0.3 s after the window opened):
        // poll for up to 15 s, then report what the window holds.
        var engageWaitFrom = double.NaN;
        Add(() =>
        {
            NativeProvider!.GuiPass();
            if (AscentWindow()?.Elements.Any(IsEngageControl) == true)
                return true;
            if (double.IsNaN(engageWaitFrom))
                engageWaitFrom = _stepSeconds;
            return _stepSeconds - engageWaitFrom > 15.0;
        });
        Do(() =>
        {
            var provider = NativeProvider!;
            provider.GuiPass();
            var window = AscentWindow();
            ascent["windowSet"] = window?.Elements.Where(e => e.Kind != ExternalGuiKind.Box).Select(ElementLine).ToArray();
            var engage = window?.Elements.FirstOrDefault(IsEngageControl);
            Check(engage is not null, "the ascent window has its engage button: " + (window is null ? "no ascent window" : string.Join(" | ", window.Elements.Where(e => e.Kind != ExternalGuiKind.Box).Select(ElementLine))));
            if (engage is not null)
                provider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, engage.Key));
            ascent["stageAtEngage"] = Flight!.Session!.CurrentStage;
        });
        Wait(1.0);
        Do(() =>
        {
            NativeProvider!.GuiPass();
            ascent["windowEngaged"] = AscentWindow()?.Elements.Where(e => e.Kind != ExternalGuiKind.Box).Select(ElementLine).ToArray();
            ascent["partsAtEngage"] = NativeProvider!.DumpActiveVesselParts().ToArray(); // plan 1686
            ascent["attitudeControllerAtEngage"] = NativeProvider.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAttitudeController").ToArray();
            ascent["vesselStateAtEngage"] = NativeProvider.DumpModuleField("MechJebCore", "VesselState").ToArray();
            // Plan 1686: its delta-v window asks its stage simulation every frame (the ascent alone does not), so the statistics are there to compare.
            if (AutopilotMenu()?.Elements.FirstOrDefault(e => e.Key.Length > 0 && e.Text.Contains("Delta-V Stats", System.StringComparison.Ordinal)) is { Value: < 0.5 } dv)
                NativeProvider.GuiInput(new ExternalGuiInput(ExternalGuiInputKind.Click, dv.Key));
            ascent["stageStatsAtEngage"] = StageStatsLines();
        });
        // Give its autostage 5 s to launch the craft itself; if it has not, launch it (full throttle, the first stage) as a player does.
        Wait(5.0);
        Do(() =>
        {
            var s = Flight!.Session!;
            ascent["launchedByAutopilot"] = !s.IsLanded || s.ExternalStageRequests > 0;
            if (s.IsLanded && s.ExternalStageRequests == 0)
                s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = true });
        });
        // Plan 1693: every 2 s for the whole run (the lift-off, the ascent and the coast that circularisation needs), until AscentSampleSpanSeconds of
        // flight have passed since the first sample, or until the flight's clock stops (the craft was destroyed: the rest of the run would sample the same
        // frozen state), or the wall-clock budget runs low.
        var nextSample = 2.0;
        var at = 0;
        var lastUt = double.NaN;
        var startUt = double.NaN;
        // Plan 1693: once the attitude error passes 30 degrees, every frame for the next 900 frames: the torque and the rates tick by tick (a limit
        // cycle shows as the sign of the torque flipping frame to frame, a dead controller as a constant zero).
        var traceLeft = 0;
        var traced = false;
        var trace = new List<string>();
        ascent["attitudeTrace"] = trace;
        var switchTrace = new List<string>();
        ascent["switchTrace"] = switchTrace;
        // Plan 1902: the flight UT at which the scenario ends (an argument, so a run stops after the burn and the orbit it leaves).
        var untilArg = FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-ascent-until");
        var ascentUntil = double.TryParse(untilArg, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var untilUt)
            ? untilUt : double.PositiveInfinity;
        var nodeTrace = new List<string>();
        ascent["nodeTrace"] = nodeTrace;
        Add(() =>
        {
            // Plan 1902: the orbit's and the node's timing, once, when the first node is read (the node UT against the orbit's apsis times).
            if (!_nodeTimingLogged && NativeProvider is { } timingProvider && !double.IsNaN(RemainingBurnMetres()))
            {
                _nodeTimingLogged = true;
                foreach (var line in timingProvider.DumpNodeTiming())
                {
                    nodeTrace.Add(line);
                    GD.Print("[node-timing] " + line);
                }
                // Plan 1902: the ascent's desired inclination and the vessel's latitude, longitude and heading (degrees or radians: MechJeb's own fields).
                foreach (var item in timingProvider.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAscentSettings"))
                    GD.Print("[node-timing] ascentSettings " + item);
                // Plan 1902: the desired inclination and LAN as MechJeb's editable values (the value the circularisation's inclination term reads).
                foreach (var field in new[] { "DesiredInclination", "DesiredLan", "DesiredOrbitAltitude", "DesiredApoapsis" })
                    GD.Print("[node-timing] editable " + timingProvider.ReadEditableValue("MechJebModuleAscentSettings", field));
                foreach (var item in timingProvider.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAscentClassicAutopilot"))
                    GD.Print("[node-timing] classicAscent " + item);
                foreach (var item in timingProvider.DumpModuleField("MechJebCore", "VesselState").Where(l => l.Contains("atitude", System.StringComparison.OrdinalIgnoreCase) || l.Contains("ongitude", System.StringComparison.OrdinalIgnoreCase) || l.Contains("eading", System.StringComparison.OrdinalIgnoreCase) || l.Contains("ncl", System.StringComparison.OrdinalIgnoreCase)))
                    GD.Print("[node-timing] vesselState " + item);
            }
            // Plan 1902: the node window, every NodeTracePeriodSeconds of flight time (the ignition and the throttle's rise, with MechJeb's fields).
            if (Flight?.Session is { } nts && nts.UniversalTime >= NodeTraceFromUt && nts.UniversalTime <= NodeTraceToUt && nodeTrace.Count < NodeTraceMaxLines
                && nts.UniversalTime - _lastNodeTraceUt >= NodeTracePeriodSeconds)
            {
                _lastNodeTraceUt = nts.UniversalTime;
                var line = NodeTraceLine();
                nodeTrace.Add(line);
                GD.Print("[node-trace] " + line);
            }
            // Plan 1700: every frame in the switch window (the apoapsis, where the circularise target takes over): the sim's attitude, rates and torques,
            // the stand-in's frames and reference vectors, and MechJeb's controller fields, one line per frame.
            if (Flight?.Session is { } ts && ts.UniversalTime >= SwitchTraceFromUt && ts.UniversalTime <= SwitchTraceToUt && switchTrace.Count < SwitchTraceMaxLines)
            {
                switchTrace.Add(SwitchTraceLine() + " | " + (NativeProvider?.DumpStandIn() ?? "standin=none") + " | ctl=[" + ControllerLine() + "]");
                // Plan 1700: the engines and the fuel lines of the stand-in at each stage change (the flameout's cause: ignited, starved, flamed out).
                if (ts.CurrentStage != _tracedStage)
                {
                    _tracedStage = ts.CurrentStage;
                    switchTrace.Add("STAGE " + _tracedStage + " at ut " + ts.UniversalTime.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " engines: "
                        + string.Join(" / ", NativeProvider?.DumpActiveVesselParts() ?? System.Array.Empty<string>()));
                }
            }
            if (traceLeft > 0)
            {
                traceLeft--;
                var st = Flight!.Session!;
                var w = st.AngularVelocity;
                var wh = st.LastWheelTorqueBody;
                var cmd = st.ExternalAutopilot;
                trace.Add(System.FormattableString.Invariant(
                    $"ut={st.UniversalTime:F2} hz={st.PhysicsRateHz:F0} w=({w.X:F4},{w.Y:F4},{w.Z:F4}) wheel=({wh.X:F0},{wh.Y:F0},{wh.Z:F0}) cmd=({cmd?.Pitch ?? double.NaN:F3},{cmd?.Yaw ?? double.NaN:F3},{cmd?.Roll ?? double.NaN:F3}) {AttitudeError()}"));
            }
            if (_stepSeconds < nextSample)
                return false;
            nextSample += 2.0;
            var ut = Flight!.Session!.UniversalTime;
            var stopped = System.Math.Abs(ut - lastUt) < 1e-6;
            lastUt = ut;
            if (double.IsNaN(startUt))
            {
                startUt = ut;
                ascent["sampleStartUt"] = ut;
            }
            {
                // Plan 1867: each sample goes to the log as it is taken, so a run stopped at its cap keeps them (the report is written at the end only).
                var line = AscentSample() + " " + ElectricSample() + " ctl=[" + ControllerLine() + "]";
                samples.Add(line);
                GD.Print("[ascent-sample] " + line);
                if (!traced && AttitudeErrorDegrees() is var errDeg && !double.IsNaN(errDeg) && errDeg > 30.0)
                {
                    traced = true;
                    traceLeft = 900;
                    ascent["attitudeTraceStartUt"] = Flight!.Session!.UniversalTime;
                }
                // Plan 1686: the mod's stage statistics (vacuum and atmosphere) beside our stage stack, 10 s after launch.
                if (at == 4)
                {
                    ascent["stageStats"] = StageStatsLines();
                    ascent["partsAfterLaunch"] = NativeProvider!.DumpActiveVesselParts().ToArray();
                    ascent["classicAutopilot"] = NativeProvider.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAscentClassicAutopilot").ToArray();
                    ascent["ascentSettings"] = NativeProvider.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAscentSettings").ToArray();
                    ascent["vesselState"] = NativeProvider.DumpModuleField("MechJebCore", "VesselState").ToArray();
                }
            }
            at++;
            if (stopped)
                ascent["flightClockStoppedAt"] = ut;
            if (ut - startUt > AscentSampleSpanSeconds)
                ascent["sampleSpanEnded"] = "flight time";
            if (ut >= ascentUntil)
                ascent["sampleSpanEnded"] = "ascent-until " + ascentUntil.ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
            return stopped || ut - startUt > AscentSampleSpanSeconds || ut >= ascentUntil || _stepSeconds > _timeoutSeconds - 300.0;
        });
        Do(() =>
        {
            var s = Flight!.Session!;
            var hud = s.BuildFlightHudSnapshot();
            var provider = NativeProvider;
            ascent["apoapsisMetres"] = hud?.ApoapsisAltitudeMetres;
            ascent["periapsisMetres"] = hud?.PeriapsisAltitudeMetres;
            ascent["stageAtEnd"] = s.CurrentStage;
            ascent["stageRequests"] = provider?.StageRequests;
            ascent["stageRequestLog"] = provider?.StageRequestLog.ToArray();
            ascent["stagesFired"] = s.ExternalStageRequests;
            ascent["autopilotSteps"] = s.ExternalAutopilotSteps;
            ascent["windowAtEnd"] = AscentWindow()?.Elements.Where(e => e.Kind != ExternalGuiKind.Box).Select(ElementLine).ToArray();
            ascent["attitudeControllerFields"] = provider?.DumpModuleItem("MechJebCore", "_unorderedComputerModules", "MechJebModuleAttitudeController").ToArray();
            ascent["modExceptions"] = provider?.Digest.Total ?? -1;
            ascent["physicsRateTransitions"] = s.PhysicsRateTransitions.Select(t => System.FormattableString.Invariant($"t={t.UniversalTime:F1} hz={t.Hz:F0} reasons={t.Reasons}")).ToArray(); // plan 1693
            ascent["exceptionGroups"] = provider?.Digest.Groups.Select(g => $"x{g.Count} {g.Type} at {g.Site}").ToArray();
            // Plan 1936: the mods' own caught-and-logged exceptions (MechJeb's "Exception in ..." text) count too, so "no mod exception" means the log has none.
            ascent["modLoggedExceptions"] = provider?.ModLoggedExceptions.Total ?? -1;
            ascent["modLoggedGroups"] = provider?.ModLoggedExceptions.Groups.Select(g => $"x{g.Count} [{g.Mod}] {g.Message}").ToArray();
            Check(provider is { Digest.Total: 0, ModLoggedExceptions.Total: 0 }, "the ascent raised no mod exception: " + provider?.Digest.Total + " digested, " + provider?.ModLoggedExceptions.Total + " logged by a mod");
            Check(s.ExternalAutopilotSteps > 0, "the ascent guidance commanded our controls");
            Check(s.ExternalStageRequests > 0, "the autopilot's autostage fired a stage through our staging");
            Check(hud?.ApoapsisAltitudeMetres is > 70_000, $"the ascent raised the apoapsis above the atmosphere: {hud?.ApoapsisAltitudeMetres:F0} m");
            Shot("flight-ascent.png");
        });
    }
}
