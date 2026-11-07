// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The scenarios of plan 286 (Godot step 9, part B): <c>docking</c>, <c>vessels</c>, <c>report</c> and <c>forces</c>. Each is a script, one step per frame, that runs the player's own paths: keys go
/// through <see cref="FlightInput.Apply(in FlightKeyState, double)"/>, tool buttons are pressed on the drawn panels, and what is measured is read from the Godot nodes and the controls as drawn, against the
/// sim as the oracle (a drawn distance against the sim's, a drawn direction against the sim's own vectors mapped to the Godot world, a drawn label against the numbers of the session's record).
/// <list type="bullet">
/// <item><c>docking</c> (<c>-site orbit</c>, a craft with a docking port, for example <c>Ships/VAB/Space Station Core.craft</c>): the docking pair is spawned (two copies 40 m apart, the second targeted); both are
/// drawn at the sim's distance and direction; the Docking tool names the target; the pair closes and the Dock button docks it (vessels 2 to 1, one vessel drawn, "no target"); undocking at the port gives 2 again,
/// both drawn.</item>
/// <item><c>vessels</c> (<c>-site orbit</c>, Kerbal X): a pair of craft; the other is drawn where the sim has it; the Vessels tool lists both; the camera focus keys move the camera onto the other and back; take control
/// switches (the old vessel is then the one drawn as other) and the Switch button switches back; a decoupler makes a piece that is drawn; a person goes outside and the craft they left is drawn (what plan 285 found missing).</item>
/// <item><c>report</c> (<c>-site orbit</c>, Kerbal X): the craft is dropped into the ground; the flight report opens once, with the rows of the session's flight record; the session is not stepped while it is open;
/// Continue closes it; a second crash opens it again and "Revert to pad" launches the craft again.</item>
/// <item><c>forces</c> (<c>-site pad</c>, Kerbal X): F10 shows the overlay; the gravity arrow points at the body's centre; at full throttle every arrow of the sim's force snapshot is drawn along the sim's own
/// vector (a force) or torque axis, with the rules' label; F10 again hides them.</item>
/// </list>
/// </summary>
public sealed partial class VesselsCheck
{
    public const string DockingScenario = "docking";
    public const string VesselsScenario = "vessels";
    public const string ReportScenario = "report";
    public const string ForcesScenario = "forces";

    /// <summary>The longest any of the four runs, in scenario seconds (each ends itself when its script is done).</summary>
    public const double ScenarioSeconds = 240.0;

    /// <summary>A drawn distance against the sim's, metres (the camera-local position is single precision).</summary>
    public const double DistanceToleranceMetres = 0.5;

    /// <summary>A drawn direction against the sim's, degrees.</summary>
    public const double DirectionToleranceDegrees = 1.0;

    public static bool IsScenario(string? scenario) =>
        scenario is TargetMarkerScenario or PadTargetScenario or DockingScenario or VesselsScenario or ReportScenario or ForcesScenario or TargetingScenario or BurnBandsScenario or NavballArcScenario or GrappleScenario or AsteroidsScenario or AsteroidGrabScenario or CometsScenario or TypeFiltersScenario;

    private readonly string _scenario;
    private readonly Boot _boot;
    private readonly string _craftPath;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly List<Dictionary<string, object?>> _steps = new();
    private IEnumerator<int>? _script;
    private int _wait;
    private double _now;
    private FlightKeyState _keys;
    private RenderFrameSnapshot? _frame;
    private bool _done;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public VesselsCheck(string scenario, Boot boot, string craftPath, Action finish, Action<string> saveShot, string outDir, Action<string> log)
    {
        _scenario = scenario;
        _boot = boot;
        _craftPath = craftPath;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _log = log;
    }

    private DemoFreePlaySession Session => _boot.Session!;

    private Hud Hud => _boot.FlightHud!;

    private FlightInput Input => _boot.FlightKeys!;

    // ---- the harness's hooks ---------------------------------------------------------------------------------------------------

    /// <summary>The keys of this frame (those the script set), through the player's input path.</summary>
    public void DriveBeforeStep(double t)
    {
        _now = t;
        Input.Apply(_keys, Harness.FixedStepSeconds);
        _keys = default;
    }

    /// <summary>Runs the script one step, after the nodes were posed.</summary>
    public void Sample(double t, RenderFrameSnapshot frame)
    {
        _now = t;
        _frame = frame;
        if (_done)
            return;
        _script ??= _scenario switch
        {
            DockingScenario => DockingScript(),
            VesselsScenario => VesselsScript(),
            ReportScenario => ReportScript(),
            TargetingScenario => TargetingScript(),
            PadTargetScenario => PadTargetScript(),
            TargetMarkerScenario => TargetMarkerScript(),
            BurnBandsScenario => BurnBandsScript(),
            NavballArcScenario => NavballArcScript(),
            GrappleScenario => GrappleScript(),
            AsteroidsScenario => AsteroidsScript(),
            AsteroidGrabScenario => AsteroidGrabScript(), // plan 697
            CometsScenario => CometsScript(), // plan 799
            TypeFiltersScenario => TypeFiltersScript(), // plan 1426
            _ => ForcesScript(),
        };
        if (_wait > 0)
        {
            _wait--;
            return;
        }
        bool more;
        try
        {
            more = _script.MoveNext();
        }
        catch (Exception ex)
        {
            Step("script", new Dictionary<string, object?> { ["error"] = ex.GetType().Name + ": " + ex.Message }, false);
            more = false;
        }
        if (more)
            _wait = Math.Max(0, _script.Current - 1);
        else
        {
            _done = true;
            _finish();
        }
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report() => new { scenario = _scenario, finished = _done, steps = _steps, pass = _done && !Failed };

    // ---- helpers ---------------------------------------------------------------------------------------------------------------

    private void Step(string name, Dictionary<string, object?> values, bool pass)
    {
        // A number JSON cannot hold (a drawn thing that is not there reads NaN) is written as null.
        foreach (var key in values.Keys.ToList())
        {
            if (values[key] is double d && !double.IsFinite(d))
                values[key] = null;
        }
        values["step"] = name;
        values["pass"] = pass;
        _steps.Add(values);
        Failed |= !pass;
        _log($"[Periapsis.Godot] {_scenario} {name}: {(pass ? "ok" : "FAILED")} {string.Join(", ", values.Where(kv => kv.Key is not ("step" or "pass")).Select(kv => kv.Key + "=" + Fmt(kv.Value)))}");
    }

    private static string Fmt(object? value) => value switch
    {
        double d => d.ToString("0.###", CultureInfo.InvariantCulture),
        float f => f.ToString("0.###", CultureInfo.InvariantCulture),
        IEnumerable<string> strings => "[" + string.Join("; ", strings) + "]",
        _ => value?.ToString() ?? "null",
    };

    private static double Round(double value, int digits = 3) => Math.Round(value, digits);

    private void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private void Shot(string name) => _saveShot(System.IO.Path.Combine(_outDir, name));

    /// <summary>Frames until a condition holds, at most <paramref name="timeoutSeconds"/> of scenario time; the caller checks the condition again.</summary>
    private IEnumerable<int> Until(Func<bool> condition, double timeoutSeconds)
    {
        var start = _now;
        while (!condition() && _now - start < timeoutSeconds)
            yield return 1;
    }

    private int PartCount(int index) => Session.World.Vessels[index].AssemblyParts?.Count ?? 0;

    private Node3D? ControlledRoot => _boot.ControlledRoot;

    private double DrawnDistance(int index)
    {
        var other = _boot.OtherVessels?.NodesFor(index);
        return other is null || ControlledRoot is null ? double.NaN : other.Root.GlobalPosition.DistanceTo(ControlledRoot.GlobalPosition);
    }

    private double SimDistance(int index) =>
        Session.VesselList().FirstOrDefault(r => r.Index == index)?.DistanceMetres ?? double.NaN;

    /// <summary>The angle, degrees, between the drawn direction to a vessel and the sim's (the vessel's inertial offset from the controlled one, mapped to the Godot world).</summary>
    private double DirectionErrorDegrees(int index)
    {
        var other = _boot.OtherVessels?.NodesFor(index);
        if (other is null || ControlledRoot is null || !Session.TryPrimaryPhys(out var phys, out var body))
            return double.NaN;
        var offset = Session.World.Vessels[index].Vessel.RelativeState(body.Mu).Position - phys.Position;
        var simDirection = GodotFrames.Direction(offset).Normalized();
        var drawnDirection = (other.Root.GlobalPosition - ControlledRoot.GlobalPosition).Normalized();
        return Mathf.RadToDeg(simDirection.AngleTo(drawnDirection));
    }

    /// <summary>The sim's offset from the controlled vessel to another, in the sim's inertial axes.</summary>
    private Vec3 SimOffset(int index)
    {
        Session.TryPrimaryPhys(out var phys, out var body);
        return Session.World.Vessels[index].Vessel.RelativeState(body.Mu).Position - phys.Position;
    }

    /// <summary>The angle between two sim offsets, degrees.</summary>
    private static double Between(Vec3 a, Vec3 b) => Mathf.RadToDeg(GodotFrames.Direction(a).Normalized().AngleTo(GodotFrames.Direction(b).Normalized()));

    private string FirstPartId(int index) => Session.World.Vessels[index].AssemblyParts?[0].PartInstanceId ?? "";

    private FlightHudSnapshot? HudNow() => Session.BuildFlightHudSnapshot();

    // ---- docking ---------------------------------------------------------------------------------------------------------------

    private IEnumerator<int> DockingScript()
    {
        yield return 30;
        var spawned = _boot.SpawnDockingPair(_craftPath);
        yield return 10;
        var perCraft = Session.VesselCount > 0 ? PartCount(0) : 0;
        var drawn = _boot.OtherVessels?.NodesFor(1);
        Step("pair", new Dictionary<string, object?>
        {
            ["spawned"] = spawned,
            ["vessels"] = Session.VesselCount,
            ["target"] = Session.TargetVesselIndex,
            ["othersDrawn"] = _boot.OtherVessels?.Count,
            ["partsPerCraft"] = perCraft,
            ["drawnParts"] = drawn?.PartNodes.Count,
            ["simDistanceMetres"] = Round(SimDistance(1)),
            ["drawnDistanceMetres"] = Round(DrawnDistance(1)),
            ["directionErrorDegrees"] = Round(DirectionErrorDegrees(1)),
        }, spawned && Session.VesselCount == 2 && Session.TargetVesselIndex == 1 && _boot.OtherVessels?.Count == 1 && drawn is not null && drawn.PartNodes.Count == perCraft
            && Math.Abs(DrawnDistance(1) - SimDistance(1)) <= DistanceToleranceMetres && DirectionErrorDegrees(1) <= DirectionToleranceDegrees);

        // The camera pulled back to show both.
        _boot.FlightCamera!.Distance = 70.0;
        yield return 3;
        Shot("docking-approach.png");

        var sampleAt = _now;
        var drawnVsSim = new List<double>();
        var approachStart = _now;
        var autoCaptured = false;
        foreach (var wait in Until(() =>
        {
            if (Session.VesselCount < 2)
            {
                autoCaptured = true;
                return true;
            }
            if (_now - sampleAt >= 8.0)
            {
                sampleAt = _now;
                drawnVsSim.Add(Math.Abs(DrawnDistance(1) - SimDistance(1)));
            }
            return HudNow() is { CanDock: true };
        }, 150.0))
            yield return wait;
        var hud = HudNow();
        var gate = new Dictionary<string, object?>
        {
            ["seconds"] = Round(_now - approachStart, 1),
            ["autoCaptured"] = autoCaptured,
            ["canDock"] = hud?.CanDock,
            ["distanceMetres"] = hud?.TargetDistanceMetres is { } d ? Round(d, 2) : null,
            ["closingMetresPerSecond"] = hud?.TargetRelativeSpeedMetresPerSecond is { } v ? Round(v, 2) : null,
            ["drawnVsSimDistanceMaxMetres"] = drawnVsSim.Count > 0 ? Round(drawnVsSim.Max(), 3) : null,
        };
        Step("approach", gate, (autoCaptured || hud is { CanDock: true }) && (drawnVsSim.Count == 0 || drawnVsSim.Max() <= DistanceToleranceMetres * 2));

        var before = Session.VesselCount;
        var partsBefore = Enumerable.Range(0, before).Sum(PartCount);
        if (!autoCaptured)
            Session.TryDockWithTarget();
        yield return 10;
        Step("docked", new Dictionary<string, object?>
        {
            ["vesselsBefore"] = before,
            ["vessels"] = Session.VesselCount,
            ["partsBefore"] = partsBefore,
            ["parts"] = PartCount(0),
            ["othersDrawn"] = _boot.OtherVessels?.Count,
            ["drawnParts"] = _boot.Vessel!.PartNodes.Count,
            ["failure"] = Session.LastDockFailureReason,
            ["viewMode"] = Session.EffectiveViewMode.ToString(),
        }, Session.EffectiveViewMode != FlightViewMode.Docking && Session.VesselCount == 1 && PartCount(0) == partsBefore && _boot.OtherVessels?.Count == 0 && _boot.Vessel!.PartNodes.Count == partsBefore && !Session.HasTarget);
        _boot.FlightCamera.Distance = 40.0;
        yield return 3;
        Shot("docking-docked.png");
        _boot.FlightCamera.Distance = 9.0; // plan 1410: close enough to see the two port faces meet
        yield return 3;
        Shot("docking-docked-close.png");

        // Undock at the first docked port, through the session's part action (the path the part window takes).
        string? undockResult = "no docked port";
        var parts = Session.World.Vessels[0].AssemblyParts!;
        foreach (var part in parts.Where(p => p.PartName.Contains("dockingPort", StringComparison.OrdinalIgnoreCase)))
        {
            undockResult = Session.ExecuteAction(0, part.PartInstanceId, DemoFreePlaySession.ActionUndockHere);
            _log("[1407] undock at " + part.PartInstanceId + " " + part.PartName + " -> " + (undockResult ?? "ok") + ", vessels " + Session.VesselCount);
            if (undockResult is null)
                break;
        }
        for (var f = 0; f < 10; f++)
        {
            yield return 1;
            _log("[1407] frame " + f + " vessels " + Session.VesselCount);
        }
        Press(Hud.Rail!.ButtonFor(Ui.ToolRail.VesselsId));
        yield return 5;
        var other =_boot.OtherVessels?.NodesFor(1);
        Step("undocked", new Dictionary<string, object?>
        {
            ["result"] = undockResult ?? "ok",
            ["vessels"] = Session.VesselCount,
            ["othersDrawn"] = _boot.OtherVessels?.Count,
            ["drawnPartsOfOther"] = other?.PartNodes.Count,
            ["simPartsOfOther"] = Session.VesselCount > 1 ? PartCount(1) : 0,
            ["vesselsPanelRows"] = Hud.Vessels!.RowCount,
            ["vesselsPanelHeader"] = Hud.Vessels.HeaderText,
            ["simDistanceMetres"] = Round(SimDistance(1)),
            ["drawnDistanceMetres"] = Round(DrawnDistance(1)),
        }, undockResult is null && Session.VesselCount == 2 && _boot.OtherVessels?.Count == 1 && other is not null && other.PartNodes.Count == PartCount(1)
            && Hud.Vessels.RowCount == 2 && Hud.Vessels.HeaderText == "2 vessels" && Math.Abs(DrawnDistance(1) - SimDistance(1)) <= DistanceToleranceMetres);
        Shot("docking-undocked.png");
    }

    // ---- vessels ---------------------------------------------------------------------------------------------------------------

    private IEnumerator<int> VesselsScript()
    {
        yield return 30;
        var spawned = _boot.SpawnDockingPair(_craftPath);
        yield return 10;
        var perCraft = PartCount(0);
        var drawn = _boot.OtherVessels?.NodesFor(1);
        Step("otherDrawn", new Dictionary<string, object?>
        {
            ["spawned"] = spawned,
            ["vessels"] = Session.VesselCount,
            ["othersDrawn"] = _boot.OtherVessels?.Count,
            ["drawnParts"] = drawn?.PartNodes.Count,
            ["simParts"] = PartCount(1),
            ["simDistanceMetres"] = Round(SimDistance(1)),
            ["drawnDistanceMetres"] = Round(DrawnDistance(1)),
            ["directionErrorDegrees"] = Round(DirectionErrorDegrees(1)),
        }, spawned && Session.VesselCount == 2 && _boot.OtherVessels?.Count == 1 && drawn is not null && drawn.PartNodes.Count == PartCount(1)
            && Math.Abs(DrawnDistance(1) - SimDistance(1)) <= DistanceToleranceMetres && DirectionErrorDegrees(1) <= DirectionToleranceDegrees);

        Press(Hud.Rail!.ButtonFor(Ui.ToolRail.VesselsId));
        yield return 5;
        var panel = Hud.Vessels!;
        var rows = Session.VesselList();
        Step("vesselsTool", new Dictionary<string, object?>
        {
            ["open"] = panel.Visible,
            ["header"] = panel.HeaderText,
            ["rows"] = panel.RowNames,
            ["row1Info"] = panel.InfoOf(1),
            ["row0Info"] = panel.InfoOf(0),
            ["keyHint"] = panel.KeyHintText,
            ["switchEnabledRow0"] = panel.SwitchButtonFor(0)?.Disabled == false,
            ["switchEnabledRow1"] = panel.SwitchButtonFor(1)?.Disabled == false,
        }, panel.Visible && panel.KeyHintText == $"[ and ] focus a vessel, {Hud.TakeControlKeyName()} takes control of the focused one" && panel.HeaderText == "2 vessels" && panel.RowCount == 2 && panel.InfoOf(1) == VesselsToolModel.InfoLine(rows.First(r => r.Index == 1))
            && panel.InfoOf(0)!.EndsWith("controlled", StringComparison.Ordinal) && panel.SwitchButtonFor(0)!.Disabled && !panel.SwitchButtonFor(1)!.Disabled);

        // Camera focus: ] moves it onto the other vessel, 0 back.
        _keys.FocusNext = true;
        yield return 3;
        var focusOnOther = (_boot.CameraFocusTarget - _boot.OtherVessels!.NodesFor(1)!.Root.GlobalPosition).Length();
        Step("focusOther", new Dictionary<string, object?>
        {
            ["focusIndex"] = Input.FocusIndex,
            ["cameraTargetOffFromOtherMetres"] = Round(focusOnOther, 3),
        }, Input.FocusIndex == 1 && focusOnOther <= 0.5);
        _boot.FlightCamera!.Distance = 40.0;
        yield return 3;
        Shot("vessels-focus-other.png");
        // The craft is not flown while the camera is on another vessel: a throttle key does nothing.
        _keys.ThrottleMax = true;
        yield return 3;
        Step("focusBlocksFlight", new Dictionary<string, object?> { ["throttle"] = Session.CurrentControls.Throttle }, Session.CurrentControls.Throttle <= 1e-9);
        _keys.FocusPrimary = true;
        yield return 3;
        Step("focusPrimary", new Dictionary<string, object?>
        {
            ["focusIndex"] = Input.FocusIndex,
            ["cameraTarget"] = _boot.CameraFocusTarget.Length(),
        }, Input.FocusIndex == 0 && _boot.CameraFocusTarget.Length() < 1e-6);

        // Take control with the key (focus on the other, then T): the vessels trade places.
        _keys.FocusNext = true;
        yield return 3;
        // The two copies of the craft share their part ids and their name, so the trade is read from where they stand: the other vessel, seen from the new controlled one, lies the way the
        // old controlled one was seen from the other (opposite offsets), in the sim and as drawn.
        var switchesBefore = Session.ControlSwitchCount;
        var offsetBefore = SimOffset(1);
        var drawnBefore = _boot.OtherVessels!.NodesFor(1)!.Root.GlobalPosition - ControlledRoot!.GlobalPosition;
        _keys.TakeControl = true;
        yield return 8;
        var drawnOther = _boot.OtherVessels.NodesFor(1);
        var reversedSim = Between(offsetBefore, SimOffset(1));
        var reversedDrawn = drawnOther is null ? double.NaN : Mathf.RadToDeg(drawnBefore.Normalized().AngleTo(drawnOther.Root.GlobalPosition - ControlledRoot.GlobalPosition));
        Step("takeControl", new Dictionary<string, object?>
        {
            ["switches"] = Session.ControlSwitchCount - switchesBefore,
            ["othersDrawn"] = _boot.OtherVessels.Count,
            ["focusIndex"] = Input.FocusIndex,
            ["simOffsetTurnedDegrees"] = Round(reversedSim, 2),
            ["drawnOffsetTurnedDegrees"] = Round(reversedDrawn, 2),
            ["simDistanceMetres"] = Round(SimDistance(1)),
            ["drawnDistanceMetres"] = Round(DrawnDistance(1)),
            ["cameraTarget"] = _boot.CameraFocusTarget.Length(),
        }, Session.ControlSwitchCount == switchesBefore + 1 && _boot.OtherVessels.Count == 1 && Input.FocusIndex == 0 && Math.Abs(reversedSim - 180.0) <= 3.0
            && Math.Abs(reversedDrawn - 180.0) <= 3.0 && Math.Abs(DrawnDistance(1) - SimDistance(1)) <= DistanceToleranceMetres && _boot.CameraFocusTarget.Length() < 1e-6);

        // And back with the tool's Switch button: the offset turns round again.
        switchesBefore = Session.ControlSwitchCount;
        offsetBefore = SimOffset(1);
        Hud.Vessels!.Refresh();
        Press(Hud.Vessels.SwitchButtonFor(1));
        yield return 8;
        var turnedBack = Between(offsetBefore, SimOffset(1));
        Step("switchButton", new Dictionary<string, object?>
        {
            ["switches"] = Session.ControlSwitchCount - switchesBefore,
            ["simOffsetTurnedDegrees"] = Round(turnedBack, 2),
            ["othersDrawn"] = _boot.OtherVessels.Count,
        }, Session.ControlSwitchCount == switchesBefore + 1 && Math.Abs(turnedBack - 180.0) <= 3.0 && _boot.OtherVessels.Count == 1);

        // Debris: a decoupler lets a piece go; the piece is a vessel of its own and is drawn.
        var vesselsBeforeSplit = Session.VesselCount;
        string? split = "no decoupler";
        foreach (var part in Session.World.Vessels[0].AssemblyParts!.Where(p => p.PartName.Contains("ecoupler", StringComparison.Ordinal)))
        {
            split = Session.ExecuteAction(0, part.PartInstanceId, DemoFreePlaySession.ActionDecoupleHere);
            if (split is null)
                break;
        }
        yield return 10;
        var debrisDrawn = Enumerable.Range(1, Math.Max(0, Session.VesselCount - 1))
            .Select(i => (Index: i, Nodes: _boot.OtherVessels!.NodesFor(i))).ToList();
        Step("debris", new Dictionary<string, object?>
        {
            ["split"] = split ?? "ok",
            ["vesselsBefore"] = vesselsBeforeSplit,
            ["vessels"] = Session.VesselCount,
            ["othersDrawn"] = _boot.OtherVessels!.Count,
            ["partsDrawnPerOther"] = debrisDrawn.Select(d => (d.Nodes?.PartNodes.Count ?? -1).ToString(CultureInfo.InvariantCulture)),
            ["partsInSimPerOther"] = debrisDrawn.Select(d => PartCount(d.Index).ToString(CultureInfo.InvariantCulture)),
        }, split is null && Session.VesselCount == vesselsBeforeSplit + 1 && _boot.OtherVessels.Count == Session.VesselCount - 1
            && debrisDrawn.All(d => d.Nodes is not null && d.Nodes.PartNodes.Count == PartCount(d.Index)));
        _boot.FlightCamera.Distance = 90.0;
        yield return 3;
        Shot("vessels-debris.png");

        // A person goes outside; the craft they left is a vessel of its own and is drawn (plan 285 found it was not).
        Session.CrewPrimaryFromRoster();
        yield return 2;
        var craftParts = PartCount(0);
        var vesselsBeforeEva = Session.VesselCount;
        _keys.GoOutside = true;
        yield return 10;
        // The craft the person left: a craft vessel with the controlled craft's own part count, right beside them (the pair's other copy and the debris are tens of metres away or bigger).
        var left = Enumerable.Range(1, Math.Max(0, Session.VesselCount - 1))
            .Where(i => Session.World.Vessels[i].Kind == VesselKind.Craft && PartCount(i) == craftParts && SimDistance(i) < 20.0)
            .Select(i => (Index: i, Nodes: _boot.OtherVessels!.NodesFor(i))).FirstOrDefault();
        var personToCraft = left.Nodes is null ? double.NaN : DrawnDistance(left.Index);
        Step("evaLeftCraft", new Dictionary<string, object?>
        {
            ["controlled"] = Session.PrimaryKind.ToString(),
            ["vesselsBefore"] = vesselsBeforeEva,
            ["vessels"] = Session.VesselCount,
            ["leftCraftIndex"] = left.Index,
            ["leftCraftDrawnParts"] = left.Nodes?.PartNodes.Count,
            ["leftCraftSimParts"] = craftParts,
            ["othersDrawn"] = _boot.OtherVessels!.Count,
            ["drawnDistanceToLeftCraftMetres"] = Round(personToCraft),
            ["simDistanceToLeftCraftMetres"] = Round(SimDistance(left.Index)),
        }, Session.PrimaryKind == VesselKind.Eva && Session.VesselCount == vesselsBeforeEva + 1 && left.Nodes is not null && left.Nodes.PartNodes.Count == craftParts
            && Math.Abs(personToCraft - SimDistance(left.Index)) <= DistanceToleranceMetres && _boot.OtherVessels.Count == Session.VesselCount - 1);
        Shot("vessels-eva-left-craft.png");
    }

    // ---- report ----------------------------------------------------------------------------------------------------------------

    private static int CountNamed(Node node, string name)
    {
        var n = node.Name == name ? 1 : 0;
        foreach (var child in node.GetChildren())
            n += CountNamed(child, name);
        return n;
    }

    private bool Crash()
    {
        if (!Session.TryPrimaryPhys(out var phys, out var body))
            return false;
        // 400 m over the sphere, falling at 150 m/s: into the ground (or the sea floor) within a few seconds.
        var up = phys.Position.Normalized;
        var radius = body.EquatorialRadius ?? phys.Position.Magnitude;
        var dropped = phys with { Position = up * (radius + 400.0), Velocity = phys.Velocity.Magnitude > 0 ? up * -150.0 : up * -150.0 };
        Session.SetPrimaryPhysics(dropped);
        return true;
    }

    private IEnumerator<int> ReportScript()
    {
        yield return 60;
        var startUt = Session.UniversalTime;
        var crashed = Crash();
        foreach (var wait in Until(() => _boot.OpenFlightReportWindow is not null, 30.0))
            yield return wait;
        yield return 3;
        var report = _boot.OpenFlightReportWindow;
        var ended = Session.LastFlightEnd;
        var record = Session.FlightRecord;
        var rows = report?.RowTexts ?? Array.Empty<KeyValuePair<string, string>>();
        string RowValue(string label) => rows.FirstOrDefault(r => r.Key == label).Value ?? "";
        double Number(string label) => double.TryParse(RowValue(label).Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
        var expected = ended is null ? null : FlightReportModel.Build(ended, false);
        var matchesModel = expected is not null && rows.Count == expected.Rows.Count && rows.Zip(expected.Rows).All(p => p.First.Key == p.Second.Key && p.First.Value == p.Second.Value);
        // The numbers against the session's own record (not through the model): the drawn text rounds, so each is held to its printed precision.
        var maxSpeedOk = Math.Abs(Number("Max speed") - record.MaxSurfaceSpeed) <= 0.051;
        var gOk = Math.Abs(Number("Max acceleration") - record.MaxFeltG) <= 0.051;
        var altitudeText = RowValue("Max altitude");
        var altitudeMetres = double.TryParse(altitudeText.Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var altNumber) ? (altitudeText.EndsWith("km", StringComparison.Ordinal) ? altNumber * 1000.0 : altNumber) : double.NaN;
        var altitudeOk = Math.Abs(altitudeMetres - record.MaxAltitudeMetres) <= (altitudeText.EndsWith("km", StringComparison.Ordinal) ? 51.0 : 0.51);
        var partsOk = RowValue("Parts") == $"{record.PartsNow} of {record.PartsAtLaunch}";
        var utAtOpen = Session.UniversalTime;
        Step("opened", new Dictionary<string, object?>
        {
            ["crashed"] = crashed,
            ["open"] = report is not null,
            ["title"] = report?.TitleText,
            ["cause"] = report?.CauseText,
            ["simCause"] = ended?.Message,
            ["serial"] = Session.FlightEndSerial,
            ["rows"] = rows.Select(r => r.Key + "=" + r.Value),
            ["recordMaxSpeed"] = Round(record.MaxSurfaceSpeed, 2),
            ["recordMaxAltitude"] = Round(record.MaxAltitudeMetres, 1),
            ["recordMaxG"] = Round(record.MaxFeltG, 2),
            ["recordParts"] = $"{record.PartsNow} of {record.PartsAtLaunch}",
            ["matchesModel"] = matchesModel,
            ["maxSpeedOk"] = maxSpeedOk,
            ["maxAccelerationOk"] = gOk,
            ["maxAltitudeOk"] = altitudeOk,
            ["partsOk"] = partsOk,
        }, crashed && report is not null && ended is not null && report.TitleText == FlightReportModel.Title(ended.Cause) && report.CauseText == ended.Message
            && Session.FlightEndSerial == 1 && matchesModel && maxSpeedOk && gOk && altitudeOk && partsOk && record.MaxSurfaceSpeed > 10.0);
        Shot("report-open.png");

        // The session does not step while the report is open (the harness honours it as the player's loop does).
        yield return 30;
        var heldSeconds = Session.UniversalTime - utAtOpen;
        Step("paused", new Dictionary<string, object?> { ["utAdvancedWhileOpenSeconds"] = Round(heldSeconds, 4) }, Math.Abs(heldSeconds) < 1e-6);

        Press(report!.ContinueButton);
        yield return 5;
        var utClosed = Session.UniversalTime;
        yield return 30;
        Step("continue", new Dictionary<string, object?>
        {
            ["closed"] = _boot.OpenFlightReportWindow is null,
            ["utAdvancedAfterSeconds"] = Round(Session.UniversalTime - utClosed, 3),
            ["serialStill"] = Session.FlightEndSerial,
            // Plan 1551: nothing of the destroyed craft is left drawn as a stand-in (the probe column of a craft without parts).
            ["probeStandIns"] = CountNamed(_boot.GetTree().Root, "probe"),
            ["primaryParts"] = Session.World.Vessels[0].AssemblyParts?.Count ?? 0,
            ["primaryDrawnRootChildren"] = _boot.ControlledRoot?.GetChildCount() ?? -1,
        }, _boot.OpenFlightReportWindow is null && Session.UniversalTime - utClosed > 0.1 && Session.FlightEndSerial == 1 && CountNamed(_boot.GetTree().Root, "probe") == 0);

        // A second flight end opens the report again; Revert to pad launches the craft again at the pad.
        var revertsBefore = _boot.RevertCount;
        _boot.OpenFlightReport(new FlightEndedEvent(FlightEndCause.CommandLost, "Command lost (the harness)", Session.FlightRecord));
        yield return 5;
        Step("reopened", new Dictionary<string, object?>
        {
            ["open"] = _boot.OpenFlightReportWindow is not null,
            ["title"] = _boot.OpenFlightReportWindow?.TitleText,
            ["revertLabel"] = _boot.OpenFlightReportWindow?.RevertLaunchButton.Text,
            ["buildingLabel"] = _boot.OpenFlightReportWindow?.RevertBuildingButton.Text,
        }, _boot.OpenFlightReportWindow is { TitleText: "Command lost" } w && w.RevertLaunchButton.Text == "Revert to pad" && w.RevertBuildingButton.Text == "Revert to VAB");
        Press(_boot.OpenFlightReportWindow?.RevertLaunchButton);
        yield return 3;
        // Plan 519: the revert asks first; nothing has happened until it is confirmed.
        Step("revertAsks", new Dictionary<string, object?>
        {
            ["asking"] = _boot.RevertConfirm is not null,
            ["reverts"] = _boot.RevertCount - revertsBefore,
            ["text"] = _boot.RevertConfirm?.Message,
        }, _boot.RevertConfirm is not null && _boot.RevertCount == revertsBefore && _boot.OpenFlightReportWindow is not null);
        Press(_boot.RevertConfirm?.ConfirmButton);
        yield return 10;
        Step("revert", new Dictionary<string, object?>
        {
            ["closed"] = _boot.OpenFlightReportWindow is null,
            ["reverts"] = _boot.RevertCount - revertsBefore,
            ["vessels"] = Session.VesselCount,
            ["crashed"] = Session.IsCrashed,
            ["spawnedOnPad"] = Session.SpawnedOnPad,
            ["launchSite"] = Session.PrimaryLaunchSite,
        }, _boot.OpenFlightReportWindow is null && _boot.RevertCount == revertsBefore + 1 && Session.VesselCount == 1 && !Session.IsCrashed && Session.SpawnedOnPad);
    }

    // ---- forces ----------------------------------------------------------------------------------------------------------------

    private static double AngleDegrees(Vector3 a, Vector3 b) => Mathf.RadToDeg(a.Normalized().AngleTo(b.Normalized()));

    private IEnumerator<int> ForcesScript()
    {
        yield return 90;
        _keys.ToggleForceOverlay = true;
        yield return 5;
        var overlay = _boot.ForceOverlay!;
        // The sim gives a force snapshot only while the craft is in physics: on the pad from the start, in orbit once an engine burns. So here only the switch is read; the arrows come below.
        Step("shown", new Dictionary<string, object?>
        {
            ["visible"] = overlay.Visible,
            ["noteVisible"] = Hud.ForceNote?.Visible,
            ["drawn"] = overlay.DrawnKeys,
        }, overlay.Visible && Hud.ForceNote?.Visible == true);
        Shot("forces-before-burn.png");

        // Full throttle and the engines lit; then the nose pushed over so the gimbals and the wheels work.
        _keys.ThrottleMax = true;
        _keys.Stage = true;
        yield return 90;
        _keys.PitchNoseDown = true;
        yield return 1;
        var sawGimbal = false;
        var gravityVsDown = double.NaN;
        var thrustVsNose = 0.0;
        var compared = new Dictionary<string, double>();
        for (var i = 0; i < 90; i++)
        {
            _keys.PitchNoseDown = true;
            yield return 1;
            var vessel = _frame!.Vessels[0];
            if (vessel.ForceSnapshot is not { } snap)
                continue;
            if (overlay.WorldLineOf("gravity") is { } g)
                gravityVsDown = Math.Max(double.IsNaN(gravityVsDown) ? 0.0 : gravityVsDown, AngleDegrees(g.End - g.Start, -_boot.RadialUp));
            // The thrust, drawn, against the nose of the craft as drawn (the engines push along it; the gimbal turns it a few degrees at most).
            if (overlay.WorldLineOf("thrust") is { } t0 && ControlledRoot is { } rootNode)
                thrustVsNose = Math.Max(thrustVsNose, AngleDegrees(t0.End - t0.Start, rootNode.GlobalBasis * CrewFigureNodes.FacingLocal));
            var arrows = ForceArrowRules.Build(snap);
            foreach (var arrow in arrows)
            {
                var line = overlay.WorldLineOf(arrow.Key);
                if (line is null)
                    continue;
                var drawn = line.Value.End - line.Value.Start;
                Vector3 expectedDirection;
                if (arrow.IsTorque)
                {
                    // A torque is body-frame: the sim's attitude carries it to the world, then the sim-to-Godot map. The drawn axis is a line, so the sign is free.
                    expectedDirection = GodotFrames.Direction(Session.EffectiveAttitude.Rotate(arrow.Vector));
                    var error = Math.Min(AngleDegrees(drawn, expectedDirection), AngleDegrees(-drawn, expectedDirection));
                    compared[arrow.Key] = Math.Max(compared.GetValueOrDefault(arrow.Key), error);
                    sawGimbal |= arrow.Key == "gimbal";
                }
                else
                {
                    expectedDirection = GodotFrames.Direction(arrow.Vector);
                    compared[arrow.Key] = Math.Max(compared.GetValueOrDefault(arrow.Key), AngleDegrees(drawn, expectedDirection));
                }
            }
        }
        Shot("forces-thrust.png");
        var thrustSeen = compared.ContainsKey("thrust");
        var label = overlay.LabelOf("thrust");
        var simSnapshot = _frame!.Vessels[0].ForceSnapshot;
        Step("directions", new Dictionary<string, object?>
        {
            ["arrowsCompared"] = compared.Select(kv => kv.Key + "=" + kv.Value.ToString("0.###", CultureInfo.InvariantCulture) + "deg"),
            ["thrustSeen"] = thrustSeen,
            ["gimbalSeen"] = sawGimbal,
            ["thrustLabel"] = label,
            ["simThrustNewtons"] = simSnapshot is { } s ? Round(s.ThrustMagnitudeNewtons, 1) : null,
            ["worstDegrees"] = compared.Count > 0 ? Round(compared.Values.Max()) : null,
            ["gravityVsDownDegrees"] = Round(gravityVsDown),
            ["thrustVsDrawnNoseDegrees"] = Round(thrustVsNose),
        }, thrustSeen && thrustVsNose <= 8.0 && gravityVsDown <= 2.0 && compared.Count >= 2 && compared.Values.Max() <= DirectionToleranceDegrees + 1.0
            && (simSnapshot is not { } t || label == ForceArrowRules.Label(t.ThrustMagnitudeNewtons, false)));

        _keys.ToggleForceOverlay = true;
        yield return 5;
        Step("hidden", new Dictionary<string, object?>
        {
            ["visible"] = overlay.Visible,
            ["drawn"] = overlay.DrawnKeys,
            ["noteVisible"] = Hud.ForceNote?.Visible,
        }, !overlay.Visible && overlay.DrawnKeys.Count == 0 && Hud.ForceNote?.Visible == false);
    }
}
