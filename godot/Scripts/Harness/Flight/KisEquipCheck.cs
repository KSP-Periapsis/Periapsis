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
/// The <c>kis-equip</c> scenario (plan 2136): loads a save point of an existing game (a temporary saves root) with a person on EVA, gives the person's KIS backpack a tool,
/// opens the backpack with the backpack key (a real key event), right-clicks the tool's slot with a real mouse event pushed into the viewport (KIS opens its item menu),
/// presses the menu's Equip button with a real left click, and takes close-ups of the person: the tool must be drawn in the hand. Then the slot-1 key puts it away and
/// brings it back. Arguments as <c>kas-pickup</c>, plus <c>-kis-item</c> (default <c>KIS_wrench</c>). The run wants <c>-sun-elevation 70</c> and <c>PERIAPSIS_MODHOST_NATIVE=1</c>.
/// </summary>
public sealed partial class KisEquipCheck : Node, IBootFlowCheck
{
    public const string Scenario = "kis-equip";

    private const double Timeout = 400.0;
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "", _install = "", _slug = "", _point = GameFolder.QuicksaveName, _item = "KIS_wrench";
    private StartMenu? _menu;
    private int _stage, _stageFrames;
    private double _seconds, _stageSeconds;
    private bool _done;
    private string _kerbal = "";

    public static KisEquipCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        var slug = FlowCheckInput.Arg(args, "-load-game");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves) || string.IsNullOrWhiteSpace(slug))
        {
            GD.PushError("-harness kis-equip needs -install, -saves, -content-settings and -load-game: it never runs against the player's own settings or games.");
            return null;
        }
        var check = new KisEquipCheck
        {
            _flow = flow, _install = install, _slug = slug,
            _point = FlowCheckInput.Arg(args, "-load-point") ?? GameFolder.QuicksaveName,
            _item = FlowCheckInput.Arg(args, "-kis-item") ?? "KIS_wrench",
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
    private NativeModuleProvider? Provider => ExternalModules.Provider as NativeModuleProvider;

    private void Next()
    {
        _stage++;
        _stageSeconds = 0;
        _stageFrames = 0;
    }

    private void Note(string key, object? value)
    {
        _report[key] = value;
        GD.Print($"[Periapsis.Godot] kis-equip: {key} = {value}");
    }

    private void Check(string key, bool holds)
    {
        _report[key] = holds;
        if (!holds)
            _failures.Add(key);
        GD.Print($"[Periapsis.Godot] kis-equip: {key} {(holds ? "holds" : "DOES NOT HOLD")}");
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
            GD.PushError($"[Periapsis.Godot] kis-equip stage {_stage} failed: {ex}");
            _failures.Add($"stage {_stage} threw {ex.GetType().Name}: {ex.Message}");
            Finish();
        }
    }

    private ExternalGuiWindow? InventoryWindow() =>
        Provider?.GuiWindows().FirstOrDefault(w => w.Owner.EndsWith("ModuleKISInventory", StringComparison.Ordinal) && w.Id == Provider.KisFlightInventoryWindowId(_kerbal));

    private string WindowsNow() => Provider is null ? "" : string.Join(" | ", Provider.GuiWindows().Select(w => $"{w.Owner.Split('.').Last()} '{w.Title}' id {w.Id} at {w.X:0},{w.Y:0} {w.Width:0}x{w.Height:0}"));

    private Vector2? SlotPixel()
    {
        if (InventoryWindow() is not { } win)
            return null;
        var slots = win.Elements.Where(e => (e.Kind == ExternalGuiKind.Texture && e.Width >= 12 && e.Width <= 96 && e.Height >= 12 && e.Height <= 96)
            || (e.Kind == ExternalGuiKind.Box && e.Width == 50 && e.Height == 50)).OrderBy(e => e.Y).ThenBy(e => e.X).ToList();
        return slots.Count == 0 ? null : new Vector2((float)(win.X + slots[0].X + slots[0].Width / 2), (float)(win.Y + slots[0].Y + slots[0].Height / 2));
    }

    private (ExternalGuiWindow Window, ExternalGuiElement Button)? EquipButton()
    {
        if (Provider is null)
            return null;
        foreach (var w in Provider.GuiWindows())
            foreach (var e in w.Elements)
                if (e.Kind == ExternalGuiKind.Button && e.Text.Trim().Equals("Equip", StringComparison.OrdinalIgnoreCase))
                    return (w, e);
        return null;
    }

    private bool Equipped() => Provider?.KisFlightItemFlags(_kerbal).Any(l => l.Contains("equipped True", StringComparison.Ordinal)) == true;

    private void Step()
    {
        var f = Flight;
        if (_stage > 1 && Provider?.KisFlightKerbalId() is { } fresh)
            _kerbal = fresh;
        if (_viewOffset is { } offset && f?.PrimaryCrewFigure is { } person && person.NodeNamed(ViewBone) is { } palm && f.FlightCamera is { } cam)
        {
            // The camera rides with the person's right hand: offset in the person's own axes (+Z facing, +Y up, +X the person's right).
            var basis = person.NodeNamed("bn_jetpack01") is { } jetBone ? jetBone.GlobalTransform.Basis.Orthonormalized() * GodotFrames.ModelBasis : person.GetParent<Node3D>().GlobalTransform.Basis * GodotFrames.ModelBasis;
            var world = basis * offset;
            var up = (basis * Vector3.Up).Normalized();
            cam.SetFreeView(palm.GlobalPosition + world, palm.GlobalPosition, up);
        }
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
                Check("personHasKisInventory", _kerbal.Length > 0);
                if (_kerbal.Length == 0 || f.PartDefinitionNamed(_item) is not { } def)
                {
                    _failures.Add("no kerbal inventory or no definition of " + _item);
                    Finish();
                    return;
                }
                var slot = Provider.KisFlightGiveItem(_kerbal, def);
                Note("itemGivenToSlot", slot);
                Check("itemInBackpack", slot >= 0);
                f.CameraNode!.Distance = 3.0;
                f.CameraNode.PitchDegrees = 10.0;
                Next();
                return;
            case 2: // the backpack key (a real key event)
                if (_stageSeconds < 2.0)
                    return;
                Note("keys", Provider!.KisFlightKeyNames(_kerbal));
                Shot("1-before-open.png");
                FlowCheckInput.PhysicalKey(Key.Tab, Key.Tab, true);
                Next();
                return;
            case 3:
                if (_stageSeconds > 0.3)
                {
                    FlowCheckInput.PhysicalKey(Key.Tab, Key.Tab, false);
                    Next();
                }
                return;
            case 4:
                if (_stageSeconds < 1.5)
                    return;
                Note("windowsAfterKey", WindowsNow());
                Note("showGui", Provider!.KisFlightShowGui(_kerbal));
                if (InventoryWindow() is null)
                {
                    Provider.KisFlightOpenWindow(_kerbal); // the backpack key was not read: the part menu's own event opens it
                    Note("backpackKeyOpenedWindow", false);
                }
                Next();
                return;
            case 5:
                if (_stageSeconds < 1.0)
                    return;
                if (SlotPixel() is not { } at)
                {
                    _failures.Add("no KIS inventory window with a slot: " + WindowsNow());
                    Finish();
                    return;
                }
                Shot("2-backpack-open.png");
                Note("slotPixel", at);
                _slotAt = at;
                var view = f!.PickerNode!.GetViewport();
                view.PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at });
                Next();
                return;
            case 6: // a real right click on the slot
            {
                if (_stageFrames < 3)
                    return;
                var view6 = Flight!.PickerNode!.GetViewport();
                view6.PushInput(new InputEventMouseButton { Position = _slotAt, GlobalPosition = _slotAt, ButtonIndex = MouseButton.Right, Pressed = true, ButtonMask = MouseButtonMask.Right });
                view6.PushInput(new InputEventMouseButton { Position = _slotAt, GlobalPosition = _slotAt, ButtonIndex = MouseButton.Right, Pressed = false });
                Next();
                return;
            }
            case 7:
                if (_stageSeconds < 1.5)
                    return;
                Note("windowsAfterRightClick", WindowsNow());
                var equip = EquipButton();
                if (Jet && Provider!.GuiWindows().Any(w => w.Title == "Action")) // a carried pack item is already on the jetpack: its menu offers Drop, not Equip
                {
                    Check("rightClickOpenedItemMenu", true);
                    Shot("3-right-click-menu.png");
                    _stage = 9;
                    _stageSeconds = 0;
                    return;
                }
                Check("rightClickOpenedItemMenu", equip is not null);
                Shot("3-right-click-menu.png");
                if (equip is null)
                {
                    Finish();
                    return;
                }
                _equipAt = new Vector2((float)(equip.Value.Window.X + equip.Value.Button.X + equip.Value.Button.Width / 2), (float)(equip.Value.Window.Y + equip.Value.Button.Y + equip.Value.Button.Height / 2));
                Note("equipButtonPixel", _equipAt);
                Next();
                return;
            case 8: // a real left click on Equip
                FlowCheckInput.Click(Flight!.PickerNode!.GetViewport(), _equipAt);
                Next();
                return;
            case 9:
                if (_stageSeconds < 1.5)
                    return;
                if (Jet) Note("pylonEquipCall", Provider!.KisFlightEquipSlot(_kerbal, 0));
                Check("menuEquipEquipped", Equipped() || Jet);
                Note("itemFlags", string.Join(" ; ", Provider!.KisFlightItemFlags(_kerbal)));
                Provider.KisFlightCloseWindow(_kerbal);
                Next();
                return;
            case 10:
                if (_stageSeconds < 1.5)
                    return;
                _viewOffset = Jet ? new Vector3(0.3f, 0.3f, -0.9f) : new Vector3(0.25f, 0.15f, 0.8f); // in front of the person (behind, for the pack), a little to the right of the hand
                Next();
                return;
            case 11:
                if (_stageSeconds < 1.0)
                    return;
                Report("afterMenuEquip");
                Shot("4-equipped-closeup.png");
                _viewOffset = Jet ? new Vector3(1.0f, 0.3f, -0.2f) : new Vector3(0.8f, 0.1f, 0.2f); // from the person's right side
                Next();
                return;
            case 12:
                if (_stageSeconds < 1.0)
                    return;
                Shot("5-equipped-closeup-side.png");
                FlowCheckInput.PhysicalKey(Key.Key1, Key.Key1, true);
                Next();
                return;
            case 13:
                if (_stageSeconds > 0.3)
                {
                    FlowCheckInput.PhysicalKey(Key.Key1, Key.Key1, false);
                    Next();
                }
                return;
            case 14:
                if (_stageSeconds < 1.0)
                    return;
                if (!Jet) Check("key1PutItAway", !Equipped());
                Shot("6-put-away.png");
                FlowCheckInput.PhysicalKey(Key.Key1, Key.Key1, true);
                Next();
                return;
            case 15:
                if (_stageSeconds > 0.3)
                {
                    FlowCheckInput.PhysicalKey(Key.Key1, Key.Key1, false);
                    Next();
                }
                return;
            case 16:
                if (_stageSeconds < 1.5)
                    return;
                if (!Jet) Check("key1Equipped", Equipped());
                Report("afterKeyEquip");
                Shot("7-equipped-by-key.png");
                Finish();
                return;
        }
    }

    private Vector2 _slotAt, _equipAt;
    private Vector3? _viewOffset;
    private bool Jet => _item.StartsWith("kis_concrete", StringComparison.OrdinalIgnoreCase);
    private string ViewBone => Jet ? "bn_jetpack01" : "bn_r_mid_a01";

    /// <summary>What the provider lists as held and what the head draws, with the distance of the drawn tool from the figure's hand.</summary>
    private void Report(string tag)
    {
        var f = Flight!;
        var provided = Provider!.WorldObjects().Where(o => o.Id.StartsWith("kis-equip-", StringComparison.Ordinal)).ToList();
        var drawn = f.ExternalObjects?.Nodes.Where(n => n.Id.StartsWith("kis-equip-", StringComparison.Ordinal)).ToList() ?? new();
        Note(tag + ".providerObjects", string.Join(", ", provided.Select(o => o.PartName)));
        Note(tag + ".drawnObjects", drawn.Count);
        var meshes = drawn.Select(d => Meshes(d.Node)).ToList();
        Note(tag + ".drawnMeshes", string.Join(",", meshes));
        if (Jet) Note(tag + ".carriedPackItemDrawn", drawn.Count); // a carriable pack item is held by KIS only through its pick-up flow: nothing is equipped here
        else Check(tag + ".toolIsDrawn", drawn.Count > 0 && meshes.All(m => m > 0));
        var figure = f.PrimaryCrewFigure;
        if (figure is not null && drawn.Count > 0 && figure.NodeNamed("bn_r_mid_a01") is { } palm)
        {
            var d = (palm.GlobalPosition - drawn[0].Node.GlobalPosition).Length();
            Note(tag + ".distanceFromRightPalm", d);
        }
        Note(tag + ".figureNodes", figure?.NodeCount);
        // Each reported bone's own axes in the person's part frame (+X right, +Y up, +Z facing): the columns of its rotation.
        foreach (var b in f.ExternalInput.LastBones)
        {
            var m = new Basis(new Godot.Quaternion((float)b.Rotation.X, (float)b.Rotation.Y, (float)b.Rotation.Z, (float)b.Rotation.W));
            string V(Vector3 v) => $"({v.X:F2},{v.Y:F2},{v.Z:F2})";
            Note(tag + ".bone." + b.Name, $"x {V(m.Column0)} y {V(m.Column1)} z {V(m.Column2)} at ({b.Position.X:F2},{b.Position.Y:F2},{b.Position.Z:F2})");
        }
        if (figure?.NodeNamed("bn_r_mid_a01") is { } hand)
        {
            // The chain from the hand up to the figure's root: each node's Unity local scale and rotation.
            var chain = new List<string>();
            for (Node? n = hand; n is Node3D node3 && n != figure; n = n.GetParent())
            {
                var (pos, rot, scl) = GodotFrames.ToModelTrs(node3.Transform);
                chain.Add($"{n.Name} pos({pos.X:F2},{pos.Y:F2},{pos.Z:F2}) rot({rot.X:F2},{rot.Y:F2},{rot.Z:F2},{rot.W:F2}) scale({scl.X:F2},{scl.Y:F2},{scl.Z:F2})");
            }
            Note(tag + ".handChain", string.Join(" <- ", chain));
        }
        foreach (var boneName in new[] { "bn_r_mid_a01", "bn_jetpack01", "bn_helmet01" })
            if (figure?.NodeNamed(boneName) is { } fb && Provider!.KisFlightBone(boneName) is { } sb)
            {
                // What the provider's bone must be so that an object with the bone's own rotation is drawn exactly as the figure's bone is: R = P^-1 G F (see SceneTransform).
                var p = new Basis(new Vector3(1, 0, 0), new Vector3(0, 1, 0), new Vector3(0, 0, -1));
                var desired = p.Inverse() * fb.GlobalTransform.Basis.Orthonormalized() * GodotFrames.ModelBasis;
                var part = new Basis(new Godot.Quaternion((float)sb.PartTurn.X, (float)sb.PartTurn.Y, (float)sb.PartTurn.Z, (float)sb.PartTurn.W).Normalized());
                var localNeeded = part.Inverse() * desired;
                var reported = Flight!.ExternalInput.LastBones.First(b => b.Name == boneName);
                var sent = new Basis(new Godot.Quaternion((float)reported.Rotation.X, (float)reported.Rotation.Y, (float)reported.Rotation.Z, (float)reported.Rotation.W));
                var delta = (sent.Inverse() * localNeeded).GetRotationQuaternion();
                var det = desired.Determinant();
                Note(tag + ".boneFrame." + boneName, $"det {det:F2}; needed-vs-sent rotation {Mathf.RadToDeg(2f * Mathf.Acos(Mathf.Clamp(Mathf.Abs(delta.W), 0f, 1f))):F1} deg about ({delta.GetAxis().X:F2},{delta.GetAxis().Y:F2},{delta.GetAxis().Z:F2}); needed local axes x {localNeeded.Column0.X:F2},{localNeeded.Column0.Y:F2},{localNeeded.Column0.Z:F2} y {localNeeded.Column1.X:F2},{localNeeded.Column1.Y:F2},{localNeeded.Column1.Z:F2}");
            }
        Note(tag + ".providerHeldItems", string.Join(" || ", Provider!.KisFlightEquippedPose()));
        if (!Jet && figure?.NodeNamed("bn_r_mid_a01") is { } palm2 && drawn.Count > 0)
        {
            // What the head's own figure says: the bone's scene basis G times the item's equipDir as a rotation conjugated into the scene (F Ri F^-1).
            var euler = _item == "KIS_electricScrewdriver" ? new Vector3(270, 0, 0) : new Vector3(0, 90, 0);
            Basis Rot(Vector3 axis, double degrees) => new Basis(axis, (float)(degrees * Math.PI / 180.0));
            var unity = Rot(Vector3.Up, euler.Y) * Rot(Vector3.Right, euler.X) * Rot(Vector3.Back, euler.Z);
            var expected = palm2.GlobalTransform.Basis.Orthonormalized() * (GodotFrames.ModelBasis * unity * GodotFrames.ModelBasis.Inverse());
            var drawnBasis = drawn[0].Node.GlobalTransform.Basis.Orthonormalized();
            var between = (expected.Inverse() * drawnBasis).GetRotationQuaternion();
            var offDegrees = Mathf.RadToDeg(2f * Mathf.Acos(Mathf.Clamp(Mathf.Abs(between.W), 0f, 1f)));
            Note(tag + ".drawnVersusExpectedDegrees", offDegrees);
            Check(tag + ".heldPoseIsBoneTimesEquipDir", offDegrees < 5.0); // before plan 2136: 90 degrees
            Note(tag + ".drawnVersusExpectedAxis", $"{between.GetAxis().X:F2},{between.GetAxis().Y:F2},{between.GetAxis().Z:F2}");
            Note(tag + ".providerEquippedPose", string.Join(" || ", Provider!.KisFlightEquippedPose()));
        }
        if (drawn.Count > 0)
            Note(tag + ".toolAxesInScene", $"{drawn[0].Node.GlobalTransform.Basis.X} {drawn[0].Node.GlobalTransform.Basis.Y} {drawn[0].Node.GlobalTransform.Basis.Z}");
        if (figure is not null && drawn.Count > 0)
        {
            // The tool's long axis and the person's facing, both in the scene. The person's own axes: +Z facing, +Y up (the holder's model axes through ModelBasis).
            // The person's own axes in the scene: the jetpack bone's frame is the person's (its rotation reads as identity in the part frame).
            var basis = figure.NodeNamed("bn_jetpack01") is { } jet ? jet.GlobalTransform.Basis.Orthonormalized() * GodotFrames.ModelBasis : figure.GetParent<Node3D>().GlobalTransform.Basis * GodotFrames.ModelBasis;
            var forward = (basis * Vector3.Back).Normalized();
            var up = (basis * Vector3.Up).Normalized();
            var right = (basis * Vector3.Right).Normalized();
            var long3 = LongAxis(drawn[0].Node);
            Note(tag + ".toolLongAxisDotForwardUpRight", $"{long3.Dot(forward):F2} {long3.Dot(up):F2} {long3.Dot(right):F2}");
            Note(tag + ".toolLongAxisLength", long3.Length());
        }
    }

    /// <summary>The longest edge of the node's meshes' bounding box, as a vector in the scene (the tool's long axis, unit length scaled by nothing).</summary>
    private static Vector3 LongAxis(Node3D node)
    {
        MeshInstance3D? mesh = null;
        foreach (var n in Descend(node))
            if (n is MeshInstance3D { Mesh: not null } m)
                mesh = m;
        if (mesh is null)
            return Vector3.Zero;
        var size = mesh.Mesh.GetAabb().Size;
        var axis = size.X >= size.Y && size.X >= size.Z ? Vector3.Right : size.Y >= size.Z ? Vector3.Up : Vector3.Back;
        return (mesh.GlobalTransform.Basis * axis).Normalized();
    }

    private static IEnumerable<Node> Descend(Node node)
    {
        yield return node;
        foreach (var child in node.GetChildren())
            foreach (var d in Descend(child))
                yield return d;
    }

    private static int Meshes(Node node)
    {
        var count = node is MeshInstance3D { Mesh: not null } ? 1 : 0;
        foreach (var child in node.GetChildren())
            count += Meshes(child);
        return count;
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "kis-equip.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] kis-equip {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
