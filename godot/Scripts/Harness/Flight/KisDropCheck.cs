// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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
/// The <c>kis-drop</c> scenario (plan 2139): loads a save point of an existing game (a temporary saves root) with a person on EVA beside a KIS container. The item
/// (<c>-kis-item</c>, default the electric screwdriver) is in the container's slot; its window and the person's window are open. The pointer and the left button are
/// fed through the head's input forwarder as a scripted state (the same state the forwarder sends each frame; the pushed viewport events do not move the head's
/// pointer while the window runs in the background), and whether the pointer is over a window comes from the open windows' rectangles, as the head's window layer
/// takes the mouse there. <c>-kis-sequence click</c>: a click to pick the item up in its slot, a click over the target window to place it; <c>drag</c> (default):
/// press in the slot, hold and move to the target, release there. <c>-kis-sequence ground</c> (plan 2146): the press in the slot, the release on the ground beside the
/// person (KIS's placement pointer runs with the item in hand), then a click on the person's first slot. <c>-kis-target container</c> places it on the container's own window.
/// </summary>
public sealed partial class KisDropCheck : Node, IBootFlowCheck
{
    public const string Scenario = "kis-drop";

    private const double Timeout = 300.0;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "", _install = "", _slug = "", _point = GameFolder.QuicksaveName, _item = "KIS_electricScrewdriver";
    private bool _onContainer, _clicks, _ground, _grab, _hold, _fromPerson, _toGround, _keepG, _world;
    private string _worldPartId = "";
    private bool _place, _tab;
    private int _tabBefore;
    private bool _reload;
    private Boot? _reloadedFrom;
    private HashSet<string> _preexisting = new();
    private double? _yaw;
    private double _distance = 3.0;
    private double _pitch = 10.0;
    private Vector2 _groundAt, _windowAt;
    private string[] _keys = Array.Empty<string>();
    private string[] _ilRequests = Array.Empty<string>();
    private StartMenu? _menu;
    private int _stage, _stageFrames;
    private double _seconds, _stageSeconds;
    private bool _done;
    private string _kerbal = "", _container = "";
    private Vector2 _slotAt, _targetAt, _pointer;
    private int _buttons, _slotIndex = -1;

    public static KisDropCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var slug = FlowCheckInput.Arg(args, "-load-game");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(slug))
        {
            GD.PushError("-harness kis-drop needs -install, -saves, -content-settings and -load-game: it never runs against the player's own settings or games.");
            return null;
        }
        var check = new KisDropCheck
        {
            _flow = flow, _install = install, _slug = slug,
            _point = FlowCheckInput.Arg(args, "-load-point") ?? GameFolder.QuicksaveName,
            _item = FlowCheckInput.Arg(args, "-kis-item") ?? "KIS_electricScrewdriver",
            _onContainer = FlowCheckInput.Arg(args, "-kis-target") == "container",
            _clicks = FlowCheckInput.Arg(args, "-kis-sequence") == "click",
            _ground = FlowCheckInput.Arg(args, "-kis-sequence") == "ground",
            _grab = FlowCheckInput.Arg(args, "-kis-sequence") == "grab",
            _hold = FlowCheckInput.Arg(args, "-kis-hold") is not null,
            _keepG = FlowCheckInput.Arg(args, "-kis-keepg") is not null,
            _world = FlowCheckInput.Arg(args, "-kis-world") is not null,
            _place = FlowCheckInput.Arg(args, "-kis-place") is not null,
            _tab = FlowCheckInput.Arg(args, "-kis-tab") is not null,
            _reload = FlowCheckInput.Arg(args, "-kis-reload") is not null,
            _distance = double.TryParse(FlowCheckInput.Arg(args, "-kis-distance"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var distArg) ? distArg : 3.0,
            _yaw = double.TryParse(FlowCheckInput.Arg(args, "-kis-yaw"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var yawArg) ? yawArg : null,
            _fromPerson = FlowCheckInput.Arg(args, "-kis-source") == "person",
            _toGround = FlowCheckInput.Arg(args, "-kis-target") == "ground",
            // The camera's pitch: a steep one puts the ground behind the windows, as the player's view over the pad has it (the default sees sky there).
            _pitch = double.TryParse(FlowCheckInput.Arg(args, "-kis-pitch"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pitch) ? pitch : 10.0,
            _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir(),
        };
        // Plan 2146 (diagnostic): -kis-il "Type::Method;Type::Method" writes KIS's own IL of those methods (il-<n>-<method>.txt) when the run finishes.
        check._ilRequests = (FlowCheckInput.Arg(args, "-kis-il") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
    private NativeModuleProvider? Provider => ExternalModules.Provider as NativeModuleProvider;

    private void Next(int to = -1)
    {
        _stage = to < 0 ? _stage + 1 : to;
        _stageSeconds = 0;
        _stageFrames = 0;
    }

    private void Note(string key, object? value)
    {
        _report[key] = value;
        GD.Print($"[Periapsis.Godot] kis-drop: {key} = {value}");
    }

    private void Check(string key, bool holds)
    {
        _report[key] = holds;
        if (!holds)
            _failures.Add(key);
        GD.Print($"[Periapsis.Godot] kis-drop: {key} {(holds ? "holds" : "DOES NOT HOLD")}");
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name));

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
            GD.PushError($"[Periapsis.Godot] kis-drop stage {_stage} failed: {ex}");
            _failures.Add($"stage {_stage} threw {ex.GetType().Name}: {ex.Message}");
            Finish();
        }
    }

    private ExternalGuiWindow? WindowOf(string partId) =>
        Provider?.GuiWindows().FirstOrDefault(w => w.Owner.EndsWith("ModuleKISInventory", StringComparison.Ordinal) && w.Id == Provider.KisFlightInventoryWindowId(partId));

    private string WindowsNow() => Provider is null ? "" : string.Join(" | ", Provider.GuiWindows().Select(w => $"{w.Owner.Split('.').Last()} '{w.Title}' id {w.Id} at {w.X:0},{w.Y:0} {w.Width:0}x{w.Height:0}"));

    /// <summary>The backpack key down or up: the scripted key state this scenario feeds the head, and the real key event beside it.</summary>
    private void TabKey(bool down)
    {
        _keys = down ? new[] { "Tab" } : Array.Empty<string>();
        FlowCheckInput.PhysicalKey(Key.Tab, Key.Tab, down);
    }

    /// <summary>How many of KIS's inventory windows (the person's or a container's, not the item menu) are open now.</summary>
    private int InventoryWindowCount() => Provider?.GuiWindows().Count(w => w.Owner.EndsWith("ModuleKISInventory", StringComparison.Ordinal) && w.Title != "Action") ?? 0;

    /// <summary>The centres of a window's slots, row by row (the item keys are the slot numbers).</summary>
    private static List<Vector2> SlotPixels(ExternalGuiWindow win) =>
        win.Elements.Where(e => (e.Kind == ExternalGuiKind.Texture && e.Width >= 12 && e.Width <= 96 && e.Height >= 12 && e.Height <= 96)
            || (e.Kind == ExternalGuiKind.Box && e.Width == 50 && e.Height == 50)).OrderBy(e => e.Y).ThenBy(e => e.X)
            .Select(e => new Vector2((float)(win.X + e.X + e.Width / 2), (float)(win.Y + e.Y + e.Height / 2))).ToList();

    private static Vector2 Centre(ExternalGuiWindow win) => new((float)(win.X + win.Width / 2), (float)(win.Y + win.Height / 2));

    /// <summary>Whether the point is inside one of the open windows of the head (the window layer takes the mouse there).</summary>
    private bool OverWindow(Vector2 p) =>
        Provider?.GuiWindows().Any(w => !w.Screen && p.X >= w.X && p.X < w.X + w.Width && p.Y >= w.Y && p.Y < w.Y + w.Height) == true;

    /// <summary>What the head forwarded to the mods last, and the viewport's own mouse position (for the record).</summary>
    private string Forwarded(Viewport? view) =>
        (Flight?.ExternalInput.Last is { } l ? $"forwarded pointer {l.MouseX:0.#},{l.MouseY:0.#} buttons {l.MouseButtons} overUi {l.PointerOverUi}" : "forwarded none")
        + $"; viewport mouse {view?.GetMousePosition()}";

    private static void Push(Viewport view, Vector2 at, bool down) =>
        view.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : (MouseButtonMask)0 });

    /// <summary>The left button: the scripted state (the world's forwarder) and a real viewport press or release at the pointer (the windows' own input).</summary>
    private void Btn(bool down)
    {
        _buttons = down ? 1 : 0;
        if (Flight?.PickerNode?.GetViewport() is { } vp)
            Push(vp, _pointer, down);
    }

    private void Step()
    {
        var f = Flight;
        if (_stage >= 2 && f?.PickerNode?.GetViewport() is { } moving)
            FlowCheckInput.Motion(moving, _pointer); // the pointer's motion, as the viewport sees it
        var view = f?.PickerNode?.GetViewport();
        switch (_stage)
        {
            case 0:
                if (_menu is null || _stageFrames < 6)
                    return;
                _flow.StartFlight(new BootRequest(_install, _flow.SavesRoot, _slug, _point, null, HudText.LoadedMessage, null, RewindCareer: true));
                Next();
                return;
            case 1:
                if (f is not { SceneReady: true } || Session is null || f.HudNode is null || Provider is null || _stageSeconds < 8.0)
                    return;
                _kerbal = Provider.KisFlightKerbalId() ?? "";
                // -kis-source person: the item starts in the person's own inventory (a container that is full or too small for it, e.g. one holding a concrete base).
                _container = _fromPerson ? _kerbal : Provider.KisFlightContainerIds().FirstOrDefault() ?? "";
                Check("personHasKisInventory", _kerbal.Length > 0);
                Check("containerFound", _container.Length > 0);
                if (_kerbal.Length == 0 || _container.Length == 0 || f.PartDefinitionNamed(_item) is not { } def)
                {
                    _failures.Add("no kerbal, container or definition of " + _item);
                    Finish();
                    return;
                }
                // The item is in the container already when the save has one (its key is its slot number); else it is put in the first free slot.
                var present = Provider.KisFlightItems(_container).Select(s => (Key: s.Split('=')[0], Name: s.Split('=').ElementAtOrDefault(1) ?? "")).FirstOrDefault(i => i.Name == _item);
                _slotIndex = present.Name == _item && int.TryParse(present.Key, out var key) ? key : _world ? 0 : Provider.KisFlightGiveItem(_container, def);
                if (_world)
                {
                    // -kis-world: the part is one the save already has in the world (nothing is dropped): the nearest one to the person.
                    var named = Provider.KisFlightPartsNamed(_item).OrderBy(p => p.Metres).ToList();
                    Note("worldParts", string.Join(" ; ", named.Select(p => $"{p.PartId} vesselParts {p.VesselParts} at {p.Metres:0.0} m")));
                    if (named.Count == 0)
                    {
                        _failures.Add("no part named " + _item + " in the world");
                        Finish();
                        return;
                    }
                    _worldPartId = named[0].PartId;
                }
                Note("itemSlot", _slotIndex);
                Note("giveNote", Provider.KisFlightGiveNote);
                Note("giveScreenMessages",string.Join(" / ", Session.ExternalScreenMessages()));
                Note("containerItemsBefore", string.Join(" ; ", Provider.KisFlightItems(_container)));
                Note("personItemsBefore", string.Join(" ; ", Provider.KisFlightItems(_kerbal)));
                if (!_fromPerson)
                    Provider.KisFlightOpenWindow(_container);
                Provider.KisFlightOpenWindow(_kerbal);
                f.CameraNode!.Distance = _distance;
                f.CameraNode.PitchDegrees = _pitch;
                if (_yaw is { } yaw) // -kis-yaw: turns the camera round the person (the grabbed part of the world must be on the screen, off the windows)
                    f.CameraNode.YawDegrees = yaw;
                f.ExternalInput.Script = () => new ExternalKeyState(_keys, _pointer.X, _pointer.Y, _buttons) { PointerOverUi = OverWindow(_pointer) };
                Note("vesselsBefore", Session.World.Vessels.Count);
                Next();
                return;
            case 2:
                if (_stageSeconds < 2.0)
                    return;
                Note("windows", WindowsNow());
                var src = WindowOf(_container);
                var dst = WindowOf(_kerbal);
                Check("containerWindowOpen", src is not null);
                Check("personWindowOpen", dst is not null);
                var slots = src is null ? new List<Vector2>() : SlotPixels(src);
                if (src is null || dst is null || _slotIndex < 0 || _slotIndex >= slots.Count)
                {
                    _failures.Add($"no KIS windows or no slot {_slotIndex} (slots {slots.Count}): " + WindowsNow());
                    Finish();
                    return;
                }
                // The container's slots are a grid of three columns from the top left slot (key 0), 53 px apart across and 52.5 px down (the SEQ-9 window).
                var topLeft = slots.OrderBy(s => s.Y).ThenBy(s => s.X).First();
                _slotAt = new Vector2(topLeft.X + 53f * (_slotIndex % 3), topLeft.Y + 52.5f * (_slotIndex / 3));
                Note("slotGridPixel", _slotAt);
                // Plan 2139: a release on the person's window centre is blank window, not a slot; KIS takes that as a miss and returns the item to its origin.
                // The target is the destination's first slot (the person's inventory is empty), so the release lands on a free slot.
                var dstSlots = SlotPixels(dst);
                if (!_onContainer && dstSlots.Count == 0)
                    _failures.Add("no slots in the person's window: " + WindowsNow());
                _targetAt = _onContainer ? Centre(src) : dstSlots.Count > 0 ? dstSlots[0] : _slotAt;
                Note("targetSlotCount", dstSlots.Count);
                Note("slotPixel", _slotAt);
                Note("targetPixel", _targetAt);
                Note("overWindowAtSlot", OverWindow(_slotAt));
                Note("overWindowAtTarget", OverWindow(_targetAt));
                Shot("1-windows.png");
                if (_grab)
                {
                    if (_world)
                    {
                        Note("worldVesselsBefore", Session!.World.Vessels.Count);
                        Next(50);
                        return;
                    }
                    // Plan 2146: the item leaves the container's slot with KIS's own Drop (the context menu's call) and lies on the ground; then G, a click on it.
                    var dropped = Provider!.KisFlightDrop(_container, _slotIndex, name => Flight!.PartDefinitionNamed(name), out var dropInfo, out var dropName);
                    Note("groundDrop", dropped is null ? "dropped " + dropName : "refused: " + dropped);
                    Note("groundDropInfo", dropInfo);
                    if (dropped is not null)
                    {
                        _failures.Add("the item did not drop to the ground: " + dropped);
                        Finish();
                        return;
                    }
                    // KIS made the part inside the container; its placement click would have put it at the pointer. Put it on the ground beside the person.
                    if (Provider.KisFlightGroundPointNear(_kerbal, 1.2f) is { } put)
                        Note("groundMove", Provider.KisFlightMoveDropped(put.X, put.Y + 0.12f, put.Z));
                    Note("afterDrop.itemCount", Provider.KisFlightItemCount(_container, _item.Replace('.', '_')));
                    Note("afterDrop.vessels", Session!.World.Vessels.Count);
                    Next(50);
                    return;
                }
                if (_ground)
                {
                    // Plan 2146: the owner's end state. The item is dragged out of the container's slot and released on the ground beside the person, where KIS's
                    // placement pointer runs with the item in hand; then the pointer goes to the person's first slot and clicks there.
                    if (Provider!.KisFlightGroundPointNear(_kerbal, 1.6f) is not { } g)
                    {
                        _failures.Add("no ground point near the person");
                        Finish();
                        return;
                    }
                    _targetAt = f!.FlightCamera!.UnprojectPosition(new Vector3(g.X, g.Y, -g.Z) + GodotFrames.SceneOrigin);
                    _groundAt = _targetAt;
                    _windowAt = dstSlots.Count > 0 ? dstSlots[0] : Centre(dst);
                    Note("groundPixel", _groundAt);
                    Note("groundOverWindow", OverWindow(_groundAt));
                    Note("windowTargetPixel", _windowAt);
                }
                _pointer = _slotAt;
                Next();
                return;
            case 50: // grab: the item lies on the ground; its screen point is where the pointer goes.
                if (_stageSeconds < 2.5)
                    return;
                if ((_world ? Provider!.KisFlightScreenPointOf(_worldPartId) : Provider!.KisFlightDroppedScreenPoint()) is not { } ground)
                {
                    _failures.Add("no screen point for the dropped item: " + WindowsNow());
                    Finish();
                    return;
                }
                _slotAt = new Vector2(ground.X, ground.Y);
                _pointer = _slotAt;
                Note("groundPixel", _slotAt);
                Note("groundOverWindow", OverWindow(_slotAt));
                Note("hoverOnGround", Provider.KisFlightHover());
                Shot("1b-ground.png");
                Next(51);
                return;
            case 51: // grab: G held with the pointer on the item (KIS's grab mode).
                _keys = new[] { "G" };
                Next(52);
                return;
            case 52:
                if (_stageSeconds < 0.6)
                    return;
                Note("grabHeldWithG", Provider!.KisFlightModes());
                Note("hoverWhy", Provider.KisFlightHoverWhy());
                Note("hoverAtG", Provider.KisFlightHover());
                Next(53);
                return;
            case 53: // grab: the press on the item (the pick-up, G still held, as KIS's grab mode needs); -kis-hold keeps the button down and drags to the slot
                if (_stageSeconds < 0.4)
                    return;
                Btn(true);
                if (_hold)
                {
                    Note("inHandWhilePressed", Provider!.KisFlightInHand());
                    Next(5);
                    return;
                }
                Next(54);
                return;
            case 54:
                if (_stageSeconds < 0.3)
                    return;
                Btn(false);
                Next(55);
                return;
            case 55:
                if (_stageSeconds < 1.0)
                    return;
                if (!_keepG) // -kis-keepg: G stays down for the click on the slot (the owner clicked with the key held)
                    _keys = Array.Empty<string>();
                Note("inHandAfterGrab", Provider!.KisFlightInHand());
                Note("afterGrab.vessels", Session!.World.Vessels.Count);
                Note("afterGrab.worldParts", string.Join(" ; ", Provider.KisFlightPartsNamed(_item).Select(p => $"{p.PartId} vesselParts {p.VesselParts} at {p.Metres:0.0} m")));
                Note("forwardedAfterGrab", Forwarded(view));
                Note("modesAfterGrab", Provider.KisFlightModes());
                Shot("1c-grabbed.png");
                if (_toGround)
                {
                    // -kis-target ground: the click after the grab is in the world, off every window (the placement click must still place the part there).
                    if (Provider.KisFlightGroundPointNear(_kerbal, 1.6f) is not { } place)
                    {
                        _failures.Add("no ground point near the person");
                        Finish();
                        return;
                    }
                    _targetAt = f!.FlightCamera!.UnprojectPosition(new Vector3(place.X, place.Y, -place.Z) + GodotFrames.SceneOrigin);
                    Note("worldTargetPixel", _targetAt);
                    Note("worldTargetOverWindow", OverWindow(_targetAt));
                    Note("partPixelBefore", Provider.KisFlightDroppedScreenPoint());
                }
                Next(41); // then the pointer glides to the person's first slot (or the ground) and clicks there
                return;
            case 3: // the press in the slot
                if (_stageSeconds < 0.4)
                    return;
                Btn(true);
                Note("pressInSlot", Forwarded(view));
                Next();
                return;
            case 4: // the release in the slot (click) or the drag's move
                if (_stageSeconds < 0.4)
                    return;
                if (_clicks)
                {
                    Btn(false);
                    Next(40);
                    return;
                }
                Next(); // drag: the move starts
                return;
            case 5: // drag: the pointer glides to the target while the button is held
                if (_stageSeconds < 0.8)
                {
                    _pointer = _slotAt + (_targetAt - _slotAt) * (float)(_stageSeconds / 0.8);
                    return;
                }
                _pointer = _targetAt;
                Note("hoverWhileHeld", Provider!.KisFlightModes());
                Note("inHandWhileHeld", Provider.KisFlightInHand());
                Note("forwardedWhileHeld", Forwarded(view));
                Shot("2-dragging.png");
                Btn(false); // the release over the target (the window's slot, or the ground)
                _keys = Array.Empty<string>();
                Next(_ground && !_world ? 60 : 6);
                return;
            case 40: // click: the item is picked up; wait for KIS to take it
                if (_stageSeconds < 1.0)
                    return;
                Note("inHandAfterPickUp", Provider!.KisFlightInHand());
                Note("forwardedAfterPickUp", Forwarded(view));
                Next();
                return;
            case 41: // click: the pointer glides to the target, the button up
                if (_stageSeconds < 0.8)
                {
                    _pointer = _slotAt + (_targetAt - _slotAt) * (float)(_stageSeconds / 0.8);
                    return;
                }
                _pointer = _targetAt;
                Note("hoverBeforePlace", Provider!.KisFlightModes());
                Note("forwardedBeforePlace", Forwarded(view));
                Shot("2-before-place.png");
                Next();
                return;
            case 42: // click: the second click, a press over the target window
                Btn(true);
                Next();
                return;
            case 43:
                if (_stageSeconds < 0.4)
                    return;
                Note("screenMessagesAtClick", string.Join(" / ", Session!.ExternalScreenMessages()));
                Btn(false);
                Next(6);
                return;
            case 60: // ground: the release is on the ground; KIS's placement pointer should run with the item in hand.
                if (_stageSeconds < 1.5)
                    return;
                Note("groundInHand", Provider!.KisFlightInHand());
                Note("groundPlacement", Provider.KisFlightPlacement(_kerbal));
                Note("groundPointer", Provider.KisFlightPointer());
                Note("groundModes", Provider.KisFlightModes());
                Shot("2c-pointer-on-ground.png");
                _slotAt = _groundAt;
                _targetAt = _windowAt;
                if (_place)
                {
                    // -kis-place: the owner's real flow: the item is put on the ground by KIS's own placement click (a part of the sim from then on), then grabbed with G.
                    _preexisting = Provider.KisFlightPartsNamed(_item).Select(p => p.PartId).ToHashSet();
                    Note("placeVesselsBefore", Session!.World.Vessels.Count);
                    Next(70);
                    return;
                }
                Next(61);
                return;
            case 70: // place: the placement click on the ground, the button down
                _pointer = _groundAt;
                Btn(true);
                Next(71);
                return;
            case 71:
                if (_stageSeconds < 0.3)
                    return;
                Btn(false);
                Next(72);
                return;
            case 72: // place: wait for the sim to take the placed part, then grab it
                if (_stageSeconds < 3.0)
                    return;
                Note("placeVesselsAfter", Session!.World.Vessels.Count);
                Note("placeItemCount", Provider!.KisFlightItemCount(_container, _item.Replace('.', '_')));
                Note("placeMessages", string.Join(" / ", Session.ExternalScreenMessages()));
                var placed = Provider.KisFlightPartsNamed(_item).Where(p => !_preexisting.Contains(p.PartId)).ToList();
                Note("placedParts", string.Join(" ; ", placed.Select(p => $"{p.PartId} vesselParts {p.VesselParts} at {p.Metres:0.0} m")));
                Shot("2d-placed.png");
                if (placed.Count == 0)
                {
                    _failures.Add("the placement click did not make a part in the world");
                    Finish();
                    return;
                }
                _world = true;
                _worldPartId = placed[0].PartId;
                Next(50);
                return;
            case 61: // ground: the pointer glides from the ground to the person's first slot, the button up
                if (_stageSeconds < 0.8)
                {
                    _pointer = _slotAt + (_targetAt - _slotAt) * (float)(_stageSeconds / 0.8);
                    return;
                }
                _pointer = _targetAt;
                Note("hoverBeforePlace", Provider!.KisFlightModes());
                Note("forwardedBeforePlace", Forwarded(view));
                Shot("2-before-place.png");
                Next(62);
                return;
            case 62: // ground: the click over the person's window
                Btn(true);
                Next(63);
                return;
            case 63:
                if (_stageSeconds < 0.4)
                    return;
                Btn(false);
                Next(6);
                return;
            case 6:
                if (_stageSeconds < 2.0)
                    return;
                Note("afterRelease.containerItems", string.Join(" ; ", Provider!.KisFlightItems(_container)));
                Note("afterRelease.personItems", string.Join(" ; ", Provider.KisFlightItems(_kerbal)));
                Note("afterRelease.vessels", Session!.World.Vessels.Count);
                Note("afterRelease.worldParts", string.Join(" ; ", Provider.KisFlightPartsNamed(_item).Select(p => $"{p.PartId} vesselParts {p.VesselParts} at {p.Metres:0.0} m")));
                Note("afterRelease.itemCount",Provider.KisFlightItemCount(_container, _item.Replace('.', '_')));
                Note("partPixelAfter", Provider.KisFlightDroppedScreenPoint());
                Note("afterRelease.screenMessages", string.Join(" / ", Session.ExternalScreenMessages()));
                Note("afterRelease.hover", Provider.KisFlightModes());
                Note("afterRelease.inHand", Provider.KisFlightInHand());
                Note("guiPressLog", Provider.KisFlightGuiPressLog());
                Note("afterRelease.windows", WindowsNow());
                Shot("3-after-release.png");
                if (_tab && _reload)
                {
                    // -kis-reload: the quickload (the flight is rebuilt from the save point inside this process, as the player's F9 does), then the backpack key.
                    _reloadedFrom = Flight;
                    Note("reload.before.inventories", string.Join(" ; ", Provider!.KisFlightPersonInventoryCounts()));
                    _flow.StartFlight(new BootRequest(_install, _flow.SavesRoot, _slug, _point, null, HudText.QuickloadedMessage, null, RewindCareer: true));
                    Next(90);
                    return;
                }
                if (_tab)
                {
                    // -kis-tab: the backpack key (a real key event) twice, counting the person's inventory windows and modules before and after each press.
                    Next(80);
                    return;
                }
                Finish();
                return;
            case 90: // the reloaded flight is up
                if (f is not { SceneReady: true } || ReferenceEquals(f, _reloadedFrom) || Session is null || f.HudNode is null || _stageSeconds < 10.0)
                    return;
                Next(80);
                return;
            case 80:
                if (!string.IsNullOrEmpty(_kerbal) && _stageSeconds < 1.0)
                    return;
                Note("tab.before.inventories", string.Join(" ; ", Provider!.KisFlightPersonInventoryCounts()));
                _tabBefore = InventoryWindowCount();
                Note("tab.before.windows", _tabBefore);
                TabKey(true);
                Next(81);
                return;
            case 81:
                if (_stageSeconds < 0.3)
                    return;
                TabKey(false);
                Next(82);
                return;
            case 82:
                if (_stageSeconds < 1.5)
                    return;
                Note("tab.press1.inventories", string.Join(" ; ", Provider!.KisFlightPersonInventoryCounts()));
                Note("tab.press1.windows", InventoryWindowCount());
                Note("tab.press1.windowList", WindowsNow());
                Shot("4-tab-1.png");
                Check("tab.press1.togglesOneWindow", InventoryWindowCount() == (_tabBefore == 0 ? 1 : 0));
                TabKey(true);
                Next(83);
                return;
            case 83:
                if (_stageSeconds < 0.3)
                    return;
                TabKey(false);
                Next(84);
                return;
            case 84:
                if (_stageSeconds < 1.5)
                    return;
                Note("tab.press2.windows", InventoryWindowCount());
                Shot("5-tab-2.png");
                Check("tab.press2.togglesItBack", InventoryWindowCount() == _tabBefore);
                Finish();
                return;
        }
    }

    /// <summary>Plan 2146 (diagnostic): KIS's IL of each requested method, read from the loaded mod's DLL (<c>-kis-il</c>).</summary>
    private void DumpIl()
    {
        if (Provider is not { } provider)
            return;
        var n = 0;
        foreach (var request in _ilRequests)
        {
            var at = request.IndexOf("::", StringComparison.Ordinal);
            if (at < 0)
                continue;
            var method = request[(at + 2)..];
            File.WriteAllText(Path.Combine(_outDir, $"il-{n++}-{method}.txt"), provider.KisFlightIl(request[..at], method));
        }
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        DumpIl();
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "kis-drop.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] kis-drop {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
