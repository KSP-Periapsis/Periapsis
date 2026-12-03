// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;
using Periapsis.ModHost.Native;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>kas-pickup</c> scenario: loads a save point of an existing game (a temporary saves root, as the pause menu's Load does) where a person on EVA stands beside a craft whose
/// cable winch has its cable out, then goes the player's way: a real left click on the person's pixel (the part picker opens the person's window), a real click on the window's
/// "Pickup connector" button, and the pick-up key (Y) pressed as a key event. A picture after each step; <c>kas-pickup.json</c> holds what the mod's modules say. Arguments:
/// <c>-install</c>, <c>-saves</c>, <c>-content-settings</c>, <c>-load-game &lt;slug&gt;</c> (required), <c>-load-point</c> (default <c>quicksave</c>), <c>-out</c>,
/// <c>-pickup-label</c> (the button's text, default <c>Pickup connector</c>). The run wants <c>-sun-elevation 70</c> and <c>PERIAPSIS_MODHOST_NATIVE=1</c> with the game's mods.
/// </summary>
public sealed partial class KasPickupCheck : Node, IBootFlowCheck
{
    public const string Scenario = "kas-pickup";

    private const double Timeout = 800.0;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "", _install = "", _slug = "", _point = GameFolder.QuicksaveName, _label = "Pickup connector";
    private StartMenu? _menu;
    private int _stage, _stageFrames;
    private double _seconds, _stageSeconds;
    private bool _done;
    private Vector2 _clickAt;

    public static KasPickupCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var slug = FlowCheckInput.Arg(args, "-load-game");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(slug))
        {
            GD.PushError("-harness kas-pickup needs -install, -saves, -content-settings and -load-game: it never runs against the player's own settings or games.");
            return null;
        }
        var check = new KasPickupCheck
        {
            _flow = flow, _install = install, _slug = slug,
            _point = FlowCheckInput.Arg(args, "-load-point") ?? GameFolder.QuicksaveName,
            _label = FlowCheckInput.Arg(args, "-pickup-label") ?? "Pickup connector",
            _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(),
        };
        Directory.CreateDirectory(check._outDir);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    private Boot? Flight => _flow.Flight;
    private DemoFreePlaySession? Session => Flight?.Session;

    private void Next()
    {
        _stage++;
        _stageSeconds = 0;
        _stageFrames = 0;
    }

    private void Note(string key, object? value)
    {
        _report[key] = value;
        GD.Print($"[Periapsis.Godot] kas-pickup: {key} = {value}");
    }

    private void Check(string key, bool holds)
    {
        _report[key] = holds;
        if (!holds)
            _failures.Add(key);
        GD.Print($"[Periapsis.Godot] kas-pickup: {key} {(holds ? "holds" : "DOES NOT HOLD")}");
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _seconds += delta;
        _stageSeconds += delta;
        _stageFrames++;
        try
        {
            if (_seconds > Timeout)
            {
                _failures.Add("timed out at stage " + _stage);
                Finish();
                return;
            }
            Step();
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] kas-pickup stage {_stage} failed: {ex}");
            _failures.Add($"stage {_stage} threw {ex.GetType().Name}: {ex.Message}");
            Finish();
        }
    }

    private bool _stateOnce;

    private void Step()
    {
        var f = Flight;
        switch (_stage)
        {
            case 0:
                if (_menu is null || _stageFrames < 6)
                    return;
                _flow.StartFlight(new BootRequest(_install, _flow.SavesRoot, _slug, _point, null, HudText.LoadedMessage, null, RewindCareer: true));
                Next();
                return;
            case 1: // the scene is up: let the mods settle, set the camera near the person
                if (f is not { SceneReady: true } || Session is null || f.HudNode is null || f.PickerNode is null || _stageSeconds < 8.0)
                    return;
                var cam = f.CameraNode!;
                cam.Distance = 4.0;
                cam.PitchDegrees = 20.0;
                Next();
                return;
            case 2:
                if (_stageSeconds < 2.0)
                    return;
                DumpState(_round == 0 ? "initial" : "inReach");
                _flow.SaveShot(Path.Combine(_outDir, _round == 0 ? "1-scene.png" : "1b-scene-in-reach.png"));
                Next();
                return;
            case 3: // a real left click on the person's pixel
                if (_stageFrames < 3)
                    return;
                if (ClickPoint(f!) is not { } at)
                {
                    Note("clickPoint", "none: the person has no clickable pixel from this camera");
                    _failures.Add("no clickable pixel on the person");
                    Finish();
                    return;
                }
                _clickAt = at;
                Note("clickPoint", at);
                Click(f!.PickerNode!, at);
                Next();
                return;
            case 4:
                if (_stageSeconds < 1.0)
                    return;
                var window = f!.HudNode!.Windows!.Windows.FirstOrDefault(w => w.VesselIndex == 0);
                Note("windowOpen", window is not null);
                Check("personWindowOpened", window is not null);
                var rows = PersonRows();
                Note("personMenu", string.Join(" | ", rows.Select(r => r.Label + (r.Enabled ? "" : " (disabled: " + r.DisabledReason + ")"))));
                if (_round == 0 && rows.Any(r => r.Label == _label && r.Enabled))
                {
                    Check("menuOffersPickupConnector", true); // the loaded scene already has the connector in reach
                    _flow.SaveShot(Path.Combine(_outDir, "2-person-menu.png"));
                    _stage = 20;
                    _stageSeconds = 0;
                }
                else if (_round == 0)
                {
                    Note("outOfReach.menuOffersPickupConnector", rows.Any(r => r.Label == _label && r.Enabled)); // the negative control: out of reach it is not offered
                    _flow.SaveShot(Path.Combine(_outDir, "2a-menu-out-of-reach.png"));
                    Next();
                }
                else
                {
                    Check("menuOffersPickupConnector", rows.Any(r => r.Label == _label && r.Enabled));
                    _flow.SaveShot(Path.Combine(_outDir, "2b-menu-in-reach.png"));
                    _stage = 20;
                    _stageSeconds = 0;
                }
                return;
            case 5: // the window closes (its own close button), then the person walks to the connector with the walking keys
                if (f!.HudNode!.Windows!.Windows.FirstOrDefault(w => w.VesselIndex == 0) is { } open)
                    Click(f.PickerNode!, open.CloseButton.GetGlobalRect().GetCenter());
                Next();
                return;
            case 6:
                if (Walk())
                    return;
                _round = 1;
                _stage = 2; // the same look again, now in reach (Next() makes it 3)
                _stageSeconds = 0;
                return;
            case 20: // a real click on the button
                if (PersonButton() is not { } button)
                {
                    _failures.Add("no pickup button to press");
                    Finish();
                    return;
                }
                var view = f!.PickerNode!.GetViewport().GetVisibleRect();
                var centre = button.GetGlobalRect().GetCenter();
                if (!view.HasPoint(centre) || centre.Y > view.Size.Y - 40)
                {
                    // The window is taller than the screen: the player scrolls it with the wheel over it.
                    if (_stageFrames > 80)
                    {
                        _failures.Add("the pickup button cannot be scrolled into view");
                        Finish();
                        return;
                    }
                    var over = new Vector2(740, 290);
                    f.PickerNode.GetViewport().PushInput(new InputEventMouseMotion { Position = over, GlobalPosition = over });
                    f.PickerNode.GetViewport().PushInput(new InputEventMouseButton { Position = over, GlobalPosition = over, ButtonIndex = MouseButton.WheelDown, Pressed = true });
                    f.PickerNode.GetViewport().PushInput(new InputEventMouseButton { Position = over, GlobalPosition = over, ButtonIndex = MouseButton.WheelDown, Pressed = false });
                    return;
                }
                _flow.SaveShot(Path.Combine(_outDir, "2c-menu-scrolled-to-pickup.png"));
                Click(f.PickerNode, centre);
                Next();
                return;
            case 21:
                if (_stageSeconds < 2.5)
                    return;
                DumpState("afterButton");
                Check("buttonCarriesTheConnector", CarriedNow());
                _flow.SaveShot(Path.Combine(_outDir, "3-after-button.png"));
                Next();
                return;
            case 22: // Y: drops what is carried (as in the original), then Y again picks it up
                PressY(true);
                if (_stageSeconds > 0.3)
                {
                    PressY(false);
                    Next();
                }
                return;
            case 23:
                if (_stageSeconds < 2.0)
                    return;
                DumpState("afterYDrop");
                Note("carriedAfterFirstY", CarriedNow());
                _flow.SaveShot(Path.Combine(_outDir, "4-after-y-1.png"));
                Next();
                return;
            case 24:
                PressY(true);
                if (_stageSeconds > 0.3)
                {
                    PressY(false);
                    Next();
                }
                return;
            case 25:
                if (_stageSeconds < 2.0)
                    return;
                DumpState("afterYSecond");
                Check("yCarriesTheConnector", CarriedNow());
                _flow.SaveShot(Path.Combine(_outDir, "5-after-y-2.png"));
                Flight!.HudNode!.Windows!.CloseAll(); // cosmetic: the window's own close button is above the screen's top edge
                Flight.CameraNode!.ZoomBy(0.35);
                Next();
                return;
            case 26: // the window closed, the camera nearer: the carried connector and its cable
                if (_stageSeconds < 2.0)
                    return;
                _flow.SaveShot(Path.Combine(_outDir, "6-carried-window-closed.png"));
                Finish();
                return;
        }
    }

    private int _round;
    private int _walkKey = -1;
    private Periapsis.Sim.Math.Vec3? _walkPos;
    private double _walkTrialStart, _walkGapBefore;
    private static readonly Key[] WalkKeys = { Key.W, Key.A, Key.S, Key.D };

    /// <summary>
    /// The person walks to the connector with real key events: each half second holds one walking key; the key is kept while the gap to the connector's reach shrinks,
    /// the next key is tried when it does not. True while walking, false once inside the reach (or after 60 s, which fails the run).
    /// </summary>
    private bool Walk()
    {
        var gap = (ExternalModules.Provider as NativeModuleProvider)?.NearestTriggerGapFromPerson();
        if (gap is null)
        {
            _failures.Add("no connector trigger to walk to");
            Finish();
            return true;
        }
        if (gap < -0.02)
        {
            if (_walkKey >= 0)
                FlowCheckInput.PhysicalKey(WalkKeys[_walkKey], WalkKeys[_walkKey], false);
            _walkKey = -1;
            Note("walkedToGapMetres", gap);
            Note("walkSeconds", _stageSeconds);
            return false;
        }
        if (_stageSeconds > 12.0)
        {
            Note("walkFailedGap", gap);
            _failures.Add("could not walk into the connector's reach");
            Finish();
            return true;
        }
        if (_walkKey < 0)
        {
            _walkKey = 0;
            _walkTrialStart = _stageSeconds;
            _walkGapBefore = gap.Value;
            FlowCheckInput.PhysicalKey(WalkKeys[0], WalkKeys[0], true);
        }
        else if (_stageSeconds - _walkTrialStart > 0.5)
        {
            FlowCheckInput.PhysicalKey(WalkKeys[_walkKey], WalkKeys[_walkKey], false);
            var improved = gap.Value < _walkGapBefore - 0.05;
            if (Session!.TryVesselInertialPosition(0, out var here))
            {
                if (_walkPos is { } prev)
                    GD.Print($"[Periapsis.Godot] kas-pickup: person moved {(here - prev).Magnitude:F2} m in the trial");
                _walkPos = here;
            }
            GD.Print($"[Periapsis.Godot] kas-pickup: walk key {WalkKeys[_walkKey]} gap {_walkGapBefore:F2} -> {gap.Value:F2} {(improved ? "kept" : "next key")}");
            if (!improved)
                _walkKey = (_walkKey + 1) % WalkKeys.Length;
            _walkTrialStart = _stageSeconds;
            _walkGapBefore = gap.Value;
            FlowCheckInput.PhysicalKey(WalkKeys[_walkKey], WalkKeys[_walkKey], true);
        }
        return true;
    }

    private void PressY(bool down) => FlowCheckInput.PhysicalKey(Key.Y, Key.Y, down);

    /// <summary>True while the winch's connector is carried by the person (the cable's rope reaches the person), as the session's links say.</summary>
    private bool CarriedNow() => Session is { } s && s.VesselLinks.Count > 0 && s.World.Vessels.Any(v => v.Kind == VesselKind.Eva) && s.VesselLinks.Any(l => s.World.Vessels.Any(v => v.Kind == VesselKind.Eva && (v.Pid == l.PidA || v.Pid == l.PidB)));

    private IReadOnlyList<PartWindowActionRow> PersonRows()
    {
        var s = Session!;
        var id = Flight!.Vessel!.PartIds.First();
        return s.GetPartInfo(0, id) is { } info ? PartWindowModel.Build(s, info).Actions : Array.Empty<PartWindowActionRow>();
    }

    private Button? PersonButton()
    {
        var window = Flight!.HudNode!.Windows!.Windows.FirstOrDefault(w => w.VesselIndex == 0);
        var rows = PersonRows().Where(r => r.Label == _label).Select(r => (PartWindowActionRow?)r).ToList();
        return window is null || rows.Count == 0 ? null : window.ButtonFor(rows[0]!.Value.Id);
    }

    private void DumpState(string tag)
    {
        var s = Session!;
        Note(tag + ".vessels", string.Join(" / ", s.World.Vessels.Select(v => v.Kind + ":" + v.Pid)));
        Note(tag + ".links", s.VesselLinks.Count);
        if (ExternalModules.Provider is not NativeModuleProvider provider)
            return;
        foreach (var (vessel, partId, part) in provider.FlightPartsOfVessels())
            foreach (var module in part.Modules)
            {
                var cls = module.GetType().Name;
                if (!cls.StartsWith("KAS", StringComparison.Ordinal))
                    continue;
                if (tag == "initial")
                    Note(tag + "." + cls + "@" + partId, Describe(module));
                if (module.GetType().GetProperty("Events")?.GetValue(module) is System.Collections.IEnumerable events)
                    foreach (var e in events)
                    {
                        string F(string n) => (e.GetType().GetField(n)?.GetValue(e) ?? e.GetType().GetProperty(n)?.GetValue(e))?.ToString() ?? "";
                        Note(tag + "." + cls + "@" + partId + ".event " + F("name"), $"guiName={F("guiName")} active={F("active")} guiActive={F("guiActive")} guiActiveUnfocused={F("guiActiveUnfocused")} unfocusedRange={F("unfocusedRange")} externalToEVAOnly={F("externalToEVAOnly")}");
                    }
            }
        var diag = provider.TriggerDiagnostics();
        for (var i = 0; i < diag.Count; i++)
            Note(tag + ".trigger[" + i + "]", diag[i]);
        Note(tag + ".screenMessages",string.Join(" / ", s.ExternalScreenMessages()));
    }

    private static string Describe(object module)
    {
        var parts = new List<string>();
        foreach (var p in module.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !(p.PropertyType.IsPrimitive || p.PropertyType.IsEnum || p.PropertyType == typeof(string)))
                continue;
            try { parts.Add(p.Name + "=" + p.GetValue(module)); } catch { }
        }
        foreach (var fld in module.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            if (fld.FieldType.IsPrimitive || fld.FieldType.IsEnum || fld.FieldType == typeof(string))
                try { parts.Add(fld.Name + "=" + fld.GetValue(module)); } catch { }
        return string.Join(", ", parts.Take(60));
    }

    // ---- synthetic mouse, the same events the player's mouse makes -------------------------------------------------------------

    private static void Click(Node any, Vector2 at)
    {
        var view = any.GetViewport();
        view.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        view.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = true, ButtonMask = MouseButtonMask.Left });
        view.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = false });
    }

    private Vector2? ClickPoint(Boot f)
    {
        var picker = f.PickerNode!;
        var camera = f.CameraNode!;
        var vessel = f.Vessel!;
        var viewport = picker.GetViewport();
        var view = viewport.GetVisibleRect().Size;
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        foreach (var mesh in vessel.PickMeshes(0))
        {
            var box = mesh.GlobalTransform * mesh.GetAabb();
            for (var corner = 0; corner < 8; corner++)
            {
                var world = box.GetEndpoint(corner);
                if (camera.IsPositionBehind(world))
                    continue;
                var screen = camera.UnprojectPosition(world);
                min = new Vector2(Mathf.Min(min.X, screen.X), Mathf.Min(min.Y, screen.Y));
                max = new Vector2(Mathf.Max(max.X, screen.X), Mathf.Max(max.Y, screen.Y));
            }
        }
        if (min.X > max.X)
            return null;
        min = new Vector2(Mathf.Max(min.X, 0), Mathf.Max(min.Y, 0));
        max = new Vector2(Mathf.Min(max.X, view.X - 1), Mathf.Min(max.Y, view.Y - 1));
        const int Grid = 11;
        for (var row = 0; row < Grid; row++)
            for (var column = 0; column < Grid; column++)
            {
                var point = new Vector2(Mathf.Lerp(min.X, max.X, (column + 0.5f) / Grid), Mathf.Lerp(min.Y, max.Y, (row + 0.5f) / Grid));
                viewport.PushInput(new InputEventMouseMotion { Position = point, GlobalPosition = point });
                if (picker.PickAt(point) is { } hit && hit.Index == 0 && !picker.OverUi())
                    return point;
            }
        return null;
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "kas-pickup.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] kas-pickup {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
