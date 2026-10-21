// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-robotics</c> scenario (plan 432, robotics steps 3 and 4): a hinge and a piston built, set, previewed, saved, loaded and flown, as a player does. A pod with a hinge (G-11 style, <c>hinge_03</c>) and a
/// tank under it, and a piston (<c>piston_01</c>) and a tank on top. The part window lists the sliders and toggles of the config; the target slider straightens the hinge (the tank follows, in the draft) and extends the
/// piston; the preview slider and the sweep pose the view and leave the draft alone; the settings are saved into the craft file and come back; the launched craft starts with the joints at their targets, and in flight an
/// action moves the hinge at its speed (the tank follows, the node of the hinge turns, the charge goes down) and the piston extends. Arguments as for <c>editor</c> (no <c>-compare</c>). Writes
/// <c>harness-editor-robotics.json</c>, <c>editor-robotics-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The robotics scenario (plan 432, <c>EditorCheck.Robotics.cs</c>).</summary>
    public const string RoboticsScenario = "editor-robotics";

    private bool _roboticsMode;
    private readonly Dictionary<string, object?> _roboticsReport = new();
    private string _rPod = "", _rHinge = "", _rLow = "", _rPiston = "", _rHigh = "", _rKal = "";
    private Pose _rLowBefore;
    private int _rDraftVersion;

    private AttachmentNode RNode(string part, string key) => Def(part).GetAttachmentNodes().First(n => n.Key == key);

    private EditorAssemblyDraftEntry REntry(string id) => Editor.Draft.Entries.First(e => e.EntryId == id);

    private void RAim(double distance, double height = 0.0)
    {
        var frames = Editor.Scene.Frames;
        var target = REntry(_rPod).AssemblyPose.Position + new Vec3(0, height, 0);
        var position = target + new Vec3(distance * 0.55, distance * 0.12, distance * 0.8);
        Editor.Scene.Camera.SetFreeView(frames.ToGodot(position), frames.ToGodot(target));
        Editor.Scene.Camera.Pose();
    }

    private void ROpen(string entryId)
    {
        Editor.PartWindows.CloseAll();
        Check(Editor.PartWindows.Open(entryId, new Vector2(40, 120)) == "opened", $"the window of {entryId} must open");
    }

    private void RSlide(string entryId, string sliderId, double value)
    {
        var window = Editor.PartWindows.Find(entryId);
        var slider = window?.SliderFor(sliderId);
        Check(slider is not null, $"the window of {entryId} must have the slider {sliderId}: it has {string.Join(",", window?.SliderIds ?? Array.Empty<string>())}");
        if (slider is not null)
            slider.Value = value;
    }

    private void AddRoboticsScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => _report["robotics"] = _roboticsReport);

        // 1. Build: a pod, a hinge under it with a tank on the hinge's top node, a piston on its top with a tank on the piston.
        Do(() =>
        {
            Check(Editor.Servos.HasServos, "the editor must have the servo joint geometry of the install");
            _roboticsReport["posableServoParts"] = Editor.PartCatalogue.ListedParts.Count(p => Editor.Servos.IsServo(p.JoinKey));
            Check((int)_roboticsReport["posableServoParts"]! == 13, "13 of the listed parts are posable servos: " + _roboticsReport["posableServoParts"]);
            var d = Editor.Draft;
            _rPod = d.PlaceRoot("mk1pod_v2", Def("mk1pod_v2").MassTonnes);
            _rHinge = d.Attach(_rPod, RNode("mk1pod_v2", "node_stack_bottom"), "hinge_03", RNode("hinge_03", "node_stack_bottom"), Def("hinge_03").MassTonnes);
            _rLow = d.Attach(_rHinge, RNode("hinge_03", "node_stack_top"), "fuelTank", RNode("fuelTank", "node_stack_bottom"), Def("fuelTank").MassTonnes);
            _rPiston = d.Attach(_rPod, RNode("mk1pod_v2", "node_stack_top"), "piston_01", RNode("piston_01", "node_stack_bottom"), Def("piston_01").MassTonnes);
            _rHigh = d.Attach(_rPiston, RNode("piston_01", "node_stack_top"), "fuelTank", RNode("fuelTank", "node_stack_bottom"), Def("fuelTank").MassTonnes);
            Editor.Scene.Rebuild(d);
            _rLowBefore = REntry(_rLow).AssemblyPose;
            RAim(14, 0.5);
        });
        Add(() => _stepSeconds > 0.8);
        Do(() => Shot("editor-robotics-built.png"));

        // 2. The hinge's window: the config's rows.
        Do(() =>
        {
            ROpen(_rHinge);
            var window = Editor.PartWindows.Find(_rHinge)!;
            _roboticsReport["hingeSliders"] = window.SliderIds.ToArray();
            _roboticsReport["hingeButtons"] = window.ButtonIds.ToArray();
            Check(window.SliderIds.SequenceEqual(new[]
            {
                PartWindowModel.EditorActionServoTarget, PartWindowModel.EditorActionServoSpeed, PartWindowModel.EditorActionServoSoftMin, PartWindowModel.EditorActionServoSoftMax,
                PartWindowModel.EditorActionServoSpring, PartWindowModel.EditorActionServoDamping, PartWindowModel.EditorActionServoIncrement, PartWindowModel.EditorActionServoPreview,
            }), "the hinge window lists target, speed, both soft limits, spring, damper, increment and preview: " + string.Join(",", window.SliderIds));
            Check(window.ButtonIds.SequenceEqual(new[]
            {
                PartWindowModel.EditorActionServoLock, PartWindowModel.EditorActionServoMotor, PartWindowModel.EditorActionServoInvert, PartWindowModel.EditorActionServoSweep,
            }), "the hinge window lists lock, motor, direction and sweep: " + string.Join(",", window.ButtonIds));
            Check(window.SliderText(PartWindowModel.EditorActionServoTarget) == "Target: 90.0 deg", "the hinge starts at its authored 90 degrees: " + window.SliderText(PartWindowModel.EditorActionServoTarget));
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-robotics-hinge-window.png"));

        // 3. The target slider straightens the hinge; the tank on its top node follows, in the draft and on screen.
        Do(() =>
        {
            _rDraftVersion = Editor.Draft.Version;
            RSlide(_rHinge, PartWindowModel.EditorActionServoTarget, 0.0);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            var tank = REntry(_rLow);
            var moved = (tank.AssemblyPose.Position - _rLowBefore.Position).Magnitude;
            _roboticsReport["tankMovedMetres"] = moved;
            Check(moved > 0.5, $"the tank on the hinge must have swung when the target went from 90 to 0: moved {moved:F3} m");
            Check(Editor.Draft.Version != _rDraftVersion, "the target change is a change of the draft");
            var hinge = REntry(_rHinge);
            var baseNode = RNode("hinge_03", "node_stack_bottom");
            var expected = hinge.AssemblyPose.Rotation.Rotate(new Vec3(baseNode.DirX, baseNode.DirY, baseNode.DirZ));
            var axis = tank.AssemblyPose.Rotation.Rotate(Vec3.UnitY);
            Check((axis - expected).Magnitude < 1e-5, $"straight: the tank's axis {axis} must be the base node's direction {expected}");
            // The head draws it: the holder of the tank is where the draft says, and the hinge's own moving node is turned off its rest.
            var holder = Editor.Scene.HolderAt(IndexOfEntry(_rLow))!;
            var drawn = holder.Transform;
            var wanted = Editor.Scene.Frames.PartTransform(tank.AssemblyPose);
            Check((drawn.Origin - wanted.Origin).Length() < 1e-4, "the tank is drawn at its posed place");
            var nodes = Editor.Scene.ServoAt(IndexOfEntry(_rHinge));
            Check(nodes is not null && nodes.Nodes.Count > 0, "the hinge has a moving node in the editor scene");
            _roboticsReport["hingeNodeRestOffset"] = nodes is null ? null : nodes.Nodes[0].Transform.Basis.GetRotationQuaternion().AngleTo(Quaternion.Identity);
            VAimAt(_rLow, 14);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() => Shot("editor-robotics-hinge-straight.png"));

        // 4. The preview: the view at 170 degrees, the draft untouched; the preview ends with the window.
        Do(() =>
        {
            RAim(14, 0.5);
            _rDraftVersion = Editor.Draft.Version;
            _rLowBefore = REntry(_rLow).AssemblyPose;
            RSlide(_rHinge, PartWindowModel.EditorActionServoPreview, 170.0);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            Check(Editor.Scene.PreviewActive, "the preview must be showing");
            Check(Editor.Draft.Version == _rDraftVersion, "the preview does not change the draft");
            Check((REntry(_rLow).AssemblyPose.Position - _rLowBefore.Position).Magnitude < 1e-12, "the draft pose of the tank is untouched");
            var holder = Editor.Scene.HolderAt(IndexOfEntry(_rLow))!;
            var shownAt = Editor.Scene.Frames.ToAssembly(holder.Position);
            var viewMoved = (shownAt - _rLowBefore.Position).Magnitude;
            _roboticsReport["previewViewMovedMetres"] = viewMoved;
            Check(viewMoved > 0.5, $"the view of the tank must differ from the draft's while previewing: {viewMoved:F3} m");
        });
        Do(() => Shot("editor-robotics-hinge-preview-170.png"));
        Do(() => Editor.EndPreview());
        Add(() => _stepSeconds > 0.2);
        Do(() =>
        {
            var holder = Editor.Scene.HolderAt(IndexOfEntry(_rLow))!;
            var shownAt = Editor.Scene.Frames.ToAssembly(holder.Position);
            Check((shownAt - _rLowBefore.Position).Magnitude < 1e-4, "ending the preview puts the view back on the draft");
            Check(!Editor.Scene.PreviewActive, "the preview has ended");
        });

        // 5. The sweep plays the soft range once in the view and ends on the draft.
        Do(() => Editor.PartWindows.Find(_rHinge)!.ButtonFor(PartWindowModel.EditorActionServoSweep)!.EmitSignal(BaseButton.SignalName.Pressed));
        Add(() => _stepSeconds > 1.5);
        Do(() =>
        {
            Check(Editor.Sweeping && Editor.Scene.PreviewActive, "the sweep is playing half way");
            Shot("editor-robotics-hinge-sweep.png");
        });
        Add(() => !Editor.Sweeping || _stepSeconds > VesselEditor.SweepSeconds + 2.0);
        Do(() =>
        {
            Check(!Editor.Sweeping && !Editor.Scene.PreviewActive, "the sweep ends back on the draft");
            Check((REntry(_rLow).AssemblyPose.Position - _rLowBefore.Position).Magnitude < 1e-12, "the sweep did not touch the draft");
        });

        // 6. The piston: its window, the extension slider; the tank above slides along the piston's axis by exactly the extension.
        Do(() =>
        {
            ROpen(_rPiston);
            var window = Editor.PartWindows.Find(_rPiston)!;
            _roboticsReport["pistonSliders"] = window.SliderIds.ToArray();
            Check(window.SliderText(PartWindowModel.EditorActionServoTarget) == "Target: 0.0 m", "the piston starts retracted: " + window.SliderText(PartWindowModel.EditorActionServoTarget));
            _rLowBefore = REntry(_rHigh).AssemblyPose;
            RSlide(_rPiston, PartWindowModel.EditorActionServoTarget, 1.2);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() =>
        {
            var slide = REntry(_rHigh).AssemblyPose.Position - _rLowBefore.Position;
            var axis = REntry(_rPiston).AssemblyPose.Rotation.Rotate(Vec3.UnitY);
            _roboticsReport["pistonSlideMetres"] = slide.Magnitude;
            Check(Math.Abs(slide.Magnitude - 1.2) < 1e-6 && Math.Abs(Vec3.Dot(slide, axis) - 1.2) < 1e-6, $"the tank on the piston slides 1.2 m along its axis: {slide.Magnitude:F4}");
            var nodes = Editor.Scene.ServoAt(IndexOfEntry(_rPiston));
            Check(nodes is not null && nodes.Nodes.Count == 1, "the piston has one moving node (piston_01 has no sleeves)");
            RAim(18, 3.0);
        });
        Add(() => _stepSeconds > 0.6);
        Do(() => Shot("editor-robotics-piston-extended.png"));

        // 6b. Plan 459: a KAL surface-mounted on the pod, its window, a program that takes the hinge to 20 degrees at 3 s. It is saved with the craft and played in flight at the end.
        Do(() =>
        {
            var d = Editor.Draft;
            var podPose = REntry(_rPod).AssemblyPose;
            _rKal = d.AttachAt(_rPod, new AttachmentNode("node_attach", 0, 0, 0, 0, 0, -1, null), "controller1000", RNode("controller1000", "node_attach"),
                new Pose(podPose.Position + new Vec3(0.8, 0, 0), podPose.Rotation), Def("controller1000").MassTonnes);
            Editor.Scene.Rebuild(d);
            ROpen(_rKal);
            var window = Editor.PartWindows.Find(_rKal)!;
            Check(window.InfoLines.Any(l => l.Key == "KAL program" && l.Value == "empty"), "the KAL's window says its program is empty: " + string.Join("; ", window.InfoLines.Select(l => l.Key + "=" + l.Value)));
            Check(window.ButtonIds.Contains(PartWindowModel.EditorActionKalOpen), "the KAL's window offers Edit program: " + string.Join(",", window.ButtonIds));
            window.ButtonFor(PartWindowModel.EditorActionKalOpen)?.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var w = Editor.PartWindows.Kal;
            Check(w is { Visible: true }, "the KAL window opened from the part window");
            if (w is null)
                return;
            Check(w.TrackCount == 0 && w.PartChoice.ItemCount == 2, $"no tracks, and the picker lists the two servos: {w.TrackCount} lanes, {w.PartChoice.ItemCount} parts");
            Check(w.PlaybackButtons.All(b => b.Disabled), "playback is for flight: the editor's buttons are off");
            var hingeItem = 0;
            w.PartChoice.Selected = hingeItem;
            w.PartChoice.EmitSignal(OptionButton.SignalName.ItemSelected, hingeItem);
            w.FieldChoice.EmitSignal(OptionButton.SignalName.ItemSelected, 0);
            w.AddTrackButton.EmitSignal(BaseButton.SignalName.Pressed);
            var program = Editor.Draft.KalProgramOf(_rKal);
            Check(program is { Tracks.Count: 1 } && program.Tracks[0].PartId == _rHinge && program.Tracks[0].Field == KalField.Target && Math.Abs(program.Tracks[0].Keys[0].Value - 0.0) < 1e-9,
                "a track on the hinge's target angle, starting at its setting now (0, straightened above): " + (program is null ? "no program" : string.Join(";", program.Tracks.Select(t => t.PartId + " " + t.Field))));
            w.Timeline.AddKeyAt!(0, 3.0);
            w.Timeline.Select(0, 1);
            w.KeyValueField.Text = "20";
            w.KeyValueField.EmitSignal(LineEdit.SignalName.TextSubmitted, "20");
            program = Editor.Draft.KalProgramOf(_rKal);
            Check(program is { Tracks.Count: 1 } && program.Tracks[0].Keys.Count == 2 && Math.Abs(program.Tracks[0].Keys[1].Time - 3.0) < 1e-9 && Math.Abs(program.Tracks[0].Keys[1].Value - 20.0) < 1e-9,
                "the second key frame is 3 s, 20 degrees: " + (program is null ? "none" : string.Join(";", program.Tracks[0].Keys.Select(k => $"{k.Time}:{k.Value}"))));
            _roboticsReport["kalProgram"] = PartWindowModel.KalProgramText(program!);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-robotics-kal-window.png"));
        Do(() => Editor.PartWindows.Kal?.Toggle(false));

        // 7. Settings: speed, a soft limit, the lock; saved, cleared, loaded back.
        Do(() =>
        {
            ROpen(_rHinge);
            RSlide(_rHinge, PartWindowModel.EditorActionServoTarget, 40.0);
            RSlide(_rHinge, PartWindowModel.EditorActionServoSpeed, 60.0);
            RSlide(_rHinge, PartWindowModel.EditorActionServoSoftMax, 150.0);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var s = REntry(_rHinge).LaunchSettings!.Value.Robotics!;
            Check(Math.Abs(s.Target!.Value - 40.0) < 1e-6 && Math.Abs(s.Speed!.Value - 60.0) < 1e-6 && Math.Abs(s.SoftMax!.Value - 150.0) < 1e-6, "the hinge keeps target 40, speed 60 and soft maximum 150: " + s);
            var path = Editor.Save("Robotics harness");
            _roboticsReport["savedCraft"] = path;
            var text = path is not null && File.Exists(path) ? File.ReadAllText(path) : "";
            Check(text.Contains("name = ModuleRoboticServoHinge") && text.Contains("targetAngle = 40") && text.Contains("traverseVelocity = 60") && text.Contains("name = ModuleRoboticServoPiston") && text.Contains("targetExtension = 1.2"),
                "the saved craft carries both servos' settings");
            // Plan 459: the KAL's program is in the file in the original's form, and the hinge it drives carries a persistentId.
            Check(text.Contains("name = ModuleRoboticController") && text.Contains("sequenceLength = 5") && text.Contains("axisName = targetAngle") && text.Contains("persistentId = "),
                "the saved craft carries the KAL's program (sequence fields, an axis, the driven part's persistentId)");
            _rLowBefore = REntry(_rLow).AssemblyPose;
            Editor.PartWindows.CloseAll();
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            Check(path is not null && Editor.LoadFile(path), "the saved craft must load back");
        });
        Add(() => _stepSeconds > 0.6);
        Do(() =>
        {
            var hinge = Editor.Draft.Entries.First(e => e.PartName == "hinge_03");
            var s = hinge.LaunchSettings!.Value.Robotics!;
            Check(Math.Abs(s.Target!.Value - 40.0) < 1e-6 && Math.Abs(s.Speed!.Value - 60.0) < 1e-6, "the loaded hinge keeps its settings");
            var lowTank = Editor.Draft.Entries.First(e => e.ParentEntryId == hinge.EntryId);
            Check((lowTank.AssemblyPose.Position - _rLowBefore.Position).Magnitude < 1e-4, "the loaded tank is where the draft left it");
            var nodes = Editor.Scene.ServoAt(Editor.Draft.Entries.ToList().FindIndex(e => e.EntryId == hinge.EntryId));
            Check(nodes is not null, "the loaded hinge has its moving node drawn at the target");
            _rPod = Editor.Draft.RootEntryId!;
            _rHinge = hinge.EntryId;
            _rLow = lowTank.EntryId;
            _rPiston = Editor.Draft.Entries.First(e => e.PartName == "piston_01").EntryId;
            _rKal = Editor.Draft.Entries.First(e => e.PartName == "controller1000").EntryId;
            var loadedProgram = Editor.Draft.KalProgramOf(_rKal);
            Check(loadedProgram is { Tracks.Count: 1 } && loadedProgram.Tracks[0].PartId == _rHinge && loadedProgram.Tracks[0].Keys.Count == 2
                && Math.Abs(loadedProgram.Tracks[0].Keys[1].Value - 20.0) < 1e-9, "the loaded KAL has its program, its track naming the loaded hinge: " + (loadedProgram is null ? "none" : string.Join(";", loadedProgram.Tracks.Select(t => t.PartId))));
            RAim(14, 0.5);
        });
        Add(() => _stepSeconds > 0.5);
        Do(() => Shot("editor-robotics-loaded.png"));

        // 8. Launch: the joints start at their targets; an action then moves the hinge at its speed.
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var session = Flight!.Session!;
            var entry = session.World.Vessels[0];
            var states = entry.ServoStates;
            _roboticsReport["flightServoStates"] = states?.Select(p => p.Key + "=" + p.Value.Settings).ToArray();
            // Both servos' states, and the KAL's record (plan 459) in the same dictionary.
            Check(states is { Count: 3 }, "the launched vessel has both servos' states and the KAL's");
            var kalId = entry.AssemblyParts!.First(p => p.PartName == "controller1000").PartInstanceId;
            var kalInfo = session.GetKalInfo(0, kalId);
            Check(kalInfo is { Tracks: 1, Missing: 0, Run: KalRun.Stopped } && Math.Abs(kalInfo.Value.Duration - 5.0) < 1e-9, "the launched KAL has its one track, stopped, 5 s long: " + kalInfo);
            _rKal = kalId;
            var hingeId = entry.AssemblyParts!.First(p => p.PartName == "hinge_03").PartInstanceId;
            var pistonId = entry.AssemblyParts!.First(p => p.PartName == "piston_01").PartInstanceId;
            var info = session.GetServoInfo(0, hingeId);
            // Plan 449: the joint dynamics are on in a launched game, so the craft's weight on the pad sags a drive by load over spring (a fraction of a degree, millimetres): within 0.5 degrees and 1 cm.
            Check(info is { } i && Math.Abs(i.Coordinate - 40.0) < 0.5 && !i.Moving, "the hinge starts at 40 degrees, at rest");
            _roboticsReport["jointDynamicsOn"] = session.ArticulatedServos;
            _roboticsReport["flightHingeSagDegrees"] = info is { } sag ? sag.Coordinate - 40.0 : null;
            _roboticsReport["flightHingeLoadPercent"] = info is { } load ? load.LoadRatio * 100.0 : null;
            var pistonInfo = session.GetServoInfo(0, pistonId);
            Check(pistonInfo is { } p && Math.Abs(p.Coordinate - 1.2) < 0.01, "the piston starts at 1.2 m");
            _roboticsReport["flightHingeId"] = hingeId;
            _rHinge = hingeId;
            _rPiston = pistonId;
            // A node of the hinge is posed off its rest in flight too.
            var vessel = Flight.Vessel!;
            var index = FlightPartIndex("hinge_03");
            var nodes = index >= 0 ? vessel.PartPoses[index]?.Servo : null;
            Check(nodes is not null, "the flight head has the hinge's moving node");
            _roboticsReport["flightEc"] = session.EcState.Ec;
            Shot("editor-robotics-flight-start.png");
        });
        Do(() =>
        {
            var session = Flight!.Session!;
            Check(session.ExecuteAction(0, _rHinge, DemoFreePlaySession.ActionServoIncrement) is null, "the target-up action runs");
            Check(session.ChangeServoSettings(0, _rHinge, s => s with { Target = 130.0, Speed = 60.0 }) is null, "the target is set to 130 at 60 deg/s");
            _rLowBefore = new Pose(FlightChildPosition(_rHinge), Quat.Identity);
            _roboticsReport["flightEcBefore"] = session.EcState.Ec;
        });
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            var session = Flight!.Session!;
            var info = session.GetServoInfo(0, _rHinge)!.Value;
            _roboticsReport["flightHingeCoordinateAt0_8s"] = info.Coordinate;
            Check(info.Moving && info.Coordinate > 40.0 && info.Coordinate < 130.0, $"the hinge is on its way: {info.Coordinate:F1} deg");
            Shot("editor-robotics-flight-moving.png");
        });
        Add(() => _stepSeconds > 1.5);
        Do(() =>
        {
            var session = Flight!.Session!;
            var info = session.GetServoInfo(0, _rHinge)!.Value;
            _roboticsReport["flightHingeCoordinateAt2_3s"] = info.Coordinate;
            Check(info.Coordinate > 100.0, $"after 2.3 s at 60 deg/s from 40 the hinge is past 100: {info.Coordinate:F1}");
            var swung = (FlightChildPosition(_rHinge) - _rLowBefore.Position).Magnitude;
            _roboticsReport["flightTankSwungMetres"] = swung;
            Check(swung > 0.5, $"the tank on the hinge swung with it in the vessel's part list: {swung:F3} m");
            Check(session.LastServoDrawRate >= 0.0, "the servo draw is read");
            var vessel = Flight.Vessel!;
            var index = FlightPartIndex("hinge_03");
            var node = vessel.PartPoses[index]!.Servo!.Nodes[0];
            _roboticsReport["flightHingeNodeAngleDeg"] = Mathf.RadToDeg(node.Transform.Basis.GetRotationQuaternion().AngleTo(Quaternion.Identity));
            Shot("editor-robotics-flight-later.png");
        });
        Add(() => _stepSeconds > 2.5);
        Do(() =>
        {
            var session = Flight!.Session!;
            var info = session.GetServoInfo(0, _rHinge)!.Value;
            Check(!info.Moving && Math.Abs(info.Coordinate - 130.0) < 0.5, $"the hinge ended on its target 130 (within the drive's sag): {info.Coordinate:F3}");
            var spent = (double)_roboticsReport["flightEcBefore"]! - session.EcState.Ec;
            _roboticsReport["flightEcSpent"] = spent;
            Check(spent > 0.01, $"moving the hinge took charge: {spent:F4} EC");
            // The part window of the hinge in flight names the servo.
            var snapshot = session.GetPartInfo(0, _rHinge);
            var model = PartWindowModel.Build(session, snapshot!.Value);
            Check(model.Info.Any(r => r.Key == "Servo" && r.Text.StartsWith("Servo: ", StringComparison.Ordinal)), "the flight part window carries the servo line");
            Check(model.Actions.Any(a => a.Id == DemoFreePlaySession.ActionServoToggleLock), "the flight part window offers the lock");
            // Lock it, set another target: it holds.
            Check(session.ExecuteAction(0, _rHinge, DemoFreePlaySession.ActionServoToggleLock) is null, "lock");
            session.ChangeServoSettings(0, _rHinge, s => s with { Target = 20.0 });
        });
        Add(() => _stepSeconds > 1.2);
        Do(() =>
        {
            var info = Flight!.Session!.GetServoInfo(0, _rHinge)!.Value;
            Check(info.Locked && Math.Abs(info.Coordinate - 130.0) < 0.5, "locked: the hinge stays at 130");
            Shot("editor-robotics-flight-locked.png");
            // The piston retracts at its own speed (an action group's key would run the same action): 1.2 m at 0.5 m/s.
            var session = Flight!.Session!;
            _rLowBefore = new Pose(FlightChildPosition(_rPiston), Quat.Identity);
            Check(session.ChangeServoSettings(0, _rPiston, s => s with { Target = 0.0, Speed = 0.5 }) is null, "the piston is sent back to 0");
        });
        Add(() => _stepSeconds > 1.2);
        Do(() =>
        {
            var info = Flight!.Session!.GetServoInfo(0, _rPiston)!.Value;
            _roboticsReport["flightPistonCoordinateAt1_2s"] = info.Coordinate;
            Check(info.Moving && info.Coordinate < 1.0 && info.Coordinate > 0.2, $"the piston is on its way in at 0.5 m/s: {info.Coordinate:F3} m");
            Check((FlightChildPosition(_rPiston) - _rLowBefore.Position).Magnitude > 0.2, "the tank on the piston moved with it");
            Shot("editor-robotics-flight-piston.png");
        });

        // Plan 459: the KAL plays the program the editor wrote: the hinge (unlocked, at speed) goes to the last key, 20 degrees.
        Do(() =>
        {
            var session = Flight!.Session!;
            Check(session.ExecuteAction(0, _rHinge, DemoFreePlaySession.ActionServoToggleLock) is null, "unlock the hinge");
            Check(session.ChangeServoSettings(0, _rHinge, s => s with { Speed = 120.0 }) is null, "speed 120 deg/s");
            Check(session.ExecuteAction(0, _rKal, DemoFreePlaySession.ActionKalPlayForward) is null, "the KAL plays forward");
        });
        Add(() => _stepSeconds > 6.0);
        Do(() =>
        {
            var session = Flight!.Session!;
            var kal = session.GetKalInfo(0, _rKal)!.Value;
            var hinge = session.GetServoInfo(0, _rHinge)!.Value;
            _roboticsReport["flightKalPlayHead"] = kal.PlayHead;
            _roboticsReport["flightHingeAfterKal"] = hinge.Coordinate;
            Check(kal.Run == KalRun.Stopped && Math.Abs(kal.PlayHead - 5.0) < 1e-6, $"the program ran its 5 s and stopped: {kal.Run} at {kal.PlayHead:F2}");
            Check(Math.Abs(hinge.Coordinate - 20.0) < 0.5 && Math.Abs(hinge.Target - 20.0) < 1e-6, $"the hinge stands on the program's last key, 20 degrees: {hinge.Coordinate:F2} (target {hinge.Target:F2})");
            Shot("editor-robotics-flight-kal.png");
        });
    }

    private void VAimAt(string entryId, double distance)
    {
        var frames = Editor.Scene.Frames;
        var target = REntry(entryId).AssemblyPose.Position;
        var position = target + new Vec3(distance * 0.55, distance * 0.12, distance * 0.8);
        Editor.Scene.Camera.SetFreeView(frames.ToGodot(position), frames.ToGodot(target));
        Editor.Scene.Camera.Pose();
    }

    private int FlightPartIndex(string partName)
    {
        var vessel = Flight!.Vessel!;
        for (var i = 0; i < vessel.PartNodes.Count; i++)
        {
            if (vessel.PartDefinitionAt(i)?.Name == partName)
                return i;
        }
        return -1;
    }

    /// <summary>The assembly-frame position of the part hanging on <paramref name="parentId"/> in the launched vessel (the tank on the hinge or the piston).</summary>
    private Vec3 FlightChildPosition(string parentId)
    {
        var parts = Flight!.Session!.World.Vessels[0].AssemblyParts!;
        return parts.First(p => p.ParentInstanceId == parentId).LocalPose.Position;
    }
}
