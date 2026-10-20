// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Settings;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>The editor half of the <c>deploy-debug</c> scenario: requests 1 (the deploy preview) and 2 (a press outside a window closes it).</summary>
public sealed partial class DeployDebugCheck
{
    private List<string> _panelIds = new();
    private string _panelId = "";
    private double _foldedVolume;
    private double _midFraction;
    private double _midVolume;
    private double _extendedVolume;
    private Vector2 _emptyPoint;

    private static readonly Vector2 FirstWindowAt = new(520, 260);

    private void AddEditorSteps()
    {
        DoThenWait(() =>
        {
            var editor = Flight.OpenEditor(CraftFacility.Vab);
            Check(editor is not null, "the assembly building editor must open");
            Check(editor?.LoadFile(WriteTestCraft()) == true, "the Kerbal X with folding panels must load into the editor");
        }, 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior");
        Do(() => CheckFpsShown("editor", GodotGraphicsSettings.FpsCornerTopRight));
        DoThenWait(CollectPanels, 3);
        Do(() => _report["editorPanelCount"] = _panelIds.Count);

        // Request 1: the deploy state is drawn, and changing it plays the animation.
        Do(() =>
        {
            var scene = Ed.Scene;
            _foldedVolume = Volume(_panelId);
            var f = scene.Deploy.FractionOf(_panelId);
            _report["panelFoldedFraction"] = f;
            Check(f is 0.0, $"a panel placed with no choice starts folded (fraction {f})");
            FramePanel();
        });
        ShotAfter("editor-folded.png");
        DoThenWait(() =>
        {
            var window = Ed.PartWindows;
            Check(window.Open(_panelId, FirstWindowAt) == "opened", "the panel's window must open");
            var deploy = window.Find(_panelId)?.DeployButton;
            Check(deploy is not null && deploy.Text.StartsWith("Retracted", StringComparison.Ordinal), $"the toggle must say the panel launches retracted, says '{deploy?.Text}'");
        }, 2);
        DoThenWait(() => Press(Ed.PartWindows.Find(_panelId)?.DeployButton), 1);
        Do(() =>
        {
            var deploy = Ed.Scene.Deploy;
            _report["afterToggle"] = new Dictionary<string, object?> { ["target"] = deploy.TargetOf(_panelId), ["animating"] = deploy.Animating, ["fraction"] = deploy.FractionOf(_panelId) };
            Check(deploy.TargetOf(_panelId) is 1.0 && deploy.Animating, "pressing the toggle must send the panel toward extended and start playing");
            Check(Ed.PartWindows.Find(_panelId)?.DeployButton?.Text.StartsWith("Extended", StringComparison.Ordinal) == true, "the toggle must now say the panel launches extended");
        });
        WaitSeconds(0.45);
        Do(() =>
        {
            _midFraction = Ed.Scene.Deploy.FractionOf(_panelId) ?? -1;
            _midVolume = Volume(_panelId);
            _report["midFraction"] = _midFraction;
            Check(_midFraction is > 0.05 and < 0.95, $"half way through the animation the panel must be part way, fraction {_midFraction:F2}");
            Check(Ed.Scene.Deploy.Animating, "the animation must still be playing half way");
            Ed.PartWindows.CloseAll(); // the window would cover the part
        });
        ShotAfter("editor-mid.png");
        Do(() => { });
        WaitSeconds(1.6);
        Do(() =>
        {
            var deploy = Ed.Scene.Deploy;
            _extendedVolume = Volume(_panelId);
            _report["panelVolumes"] = new[] { _foldedVolume, _midVolume, _extendedVolume };
            Check(deploy.FractionOf(_panelId) is 1.0 && !deploy.Animating, "the animation must end at the extended state");
            // The box round a panel mid-swing can be larger than at either end (the arm sweeps through), so it is the ends and the middle against the folded one that are held.
            Check(_midVolume > _foldedVolume * 1.5 && _extendedVolume > _foldedVolume * 1.5, $"the drawn panel must be larger once opened than folded ({_foldedVolume:F3}, {_midVolume:F3}, {_extendedVolume:F3} m3)");
            // The whole symmetry set follows.
            var group = Ed.Draft.GetGroupMembers(_panelId);
            _report["symmetryGroup"] = group.Count;
            foreach (var member in group)
                Check(deploy.TargetOf(member.EntryId) is 1.0, $"symmetry member {member.EntryId} must be sent toward extended too");
        });
        ShotAfter("editor-extended.png");
        Do(() => Ed.PartWindows.Open(_panelId, FirstWindowAt)); // the window again, for the toggle back
        // And back: the animation plays in reverse and the choice reads retracted again.
        DoThenWait(() => Press(Ed.PartWindows.Find(_panelId)?.DeployButton), 1);
        WaitSeconds(0.45);
        Do(() =>
        {
            var f = Ed.Scene.Deploy.FractionOf(_panelId) ?? -1;
            _report["backMidFraction"] = f;
            Check(f is > 0.05 and < 0.95, $"folding must pass through the middle too, fraction {f:F2}");
        });
        WaitSeconds(1.6);
        Do(() => Check(Ed.Scene.Deploy.FractionOf(_panelId) is 0.0, "the panel must end folded"));

        // A rebuild (a load) draws the chosen state at once, without playing: choose extended, then redraw the scene.
        DoThenWait(() => Press(Ed.PartWindows.Find(_panelId)?.DeployButton), 1);
        WaitSeconds(2.0);
        Do(() =>
        {
            Ed.PartWindows.CloseAll();
            Ed.Scene.Rebuild(Ed.Draft);
            var f = Ed.Scene.Deploy.FractionOf(_panelId);
            _report["afterRebuildFraction"] = f;
            Check(f is 1.0 && !Ed.Scene.Deploy.Animating, $"a rebuilt scene must show the chosen extended state at once (fraction {f}, animating {Ed.Scene.Deploy.Animating})");
        });

        AddOutsideClickSteps();
    }

    /// <summary>
    /// The Kerbal X with its two flat radial panels (which have nothing to fold) swapped for the folding 1x6 panels: the same craft, the same attach points, a part with a deploy animation.
    /// Written into the output folder; the install's file is read and not touched.
    /// </summary>
    private string WriteTestCraft()
    {
        var text = File.ReadAllText(InstallCraft("VAB", "Kerbal X")).Replace("solarPanels5", "solarPanels4").Replace("deployState = EXTENDED", "deployState = RETRACTED");
        var path = Path.Combine(_outDir, "deploy-debug-kerbal-x-folding-panels.craft");
        File.WriteAllText(path, text);
        return path;
    }

    private void CollectPanels()
    {
        var ed = Ed;
        _panelIds = ed.Draft.Entries
            .Where(e => ed.Models.Definition(e.PartName) is { } def && PartWindowModel.IsEditorDeployable(def) && ed.Scene.Deploy.NodesOf(e.EntryId) is not null
                        && CraftDeployStates.DeployableModuleName(def) == "ModuleDeployableSolarPanel")
            .Select(e => e.EntryId)
            .ToList();
        Check(_panelIds.Count >= 1, "the Kerbal X must carry a deployable solar panel with an animation");
        _panelId = _panelIds.FirstOrDefault() ?? "";
        _report["editorPanels"] = _panelIds.Select(id => ed.Draft.Entries.First(e => e.EntryId == id).PartName).ToArray();
        // An empty spot of the viewport: the hall beside the craft, clear of the top bar, the tool strip, the catalogue, the staging column and (since the symmetry bar took the lower middle) the bottom bar.
        var window = View.GetVisibleRect().Size;
        _emptyPoint = new Vector2(window.X * 0.6f, window.Y * 0.62f);
    }

    /// <summary>The volume of the box round the drawn part, in cubic metres (a panel that opens grows).</summary>
    private double Volume(string entryId)
    {
        var index = Ed.Draft.Entries.ToList().FindIndex(e => e.EntryId == entryId);
        var holder = Ed.Scene.HolderAt(index);
        if (holder is null || EditorPartModels.MeshBoundsLocal(holder) is not { } bounds)
            return 0.0;
        return bounds.Size.X * bounds.Size.Y * bounds.Size.Z;
    }

    private void FramePanel()
    {
        var entry = Ed.Draft.Entries.First(e => e.EntryId == _panelId);
        // From outside the craft and above the panel, looking down at it, so the plate shows its face as it opens.
        var at = entry.AssemblyPose.Position;
        var outward = new Periapsis.Sim.Math.Vec3(at.X, 0, at.Z);
        outward = outward.Magnitude < 0.1 ? new Periapsis.Sim.Math.Vec3(1, 0, 0) : outward.Normalized;
        var frames = Ed.Scene.Frames;
        Ed.Scene.Camera.SetFreeView(frames.ToGodot(at + outward * 6.0 + new Periapsis.Sim.Math.Vec3(0, 5.0, 0)), frames.ToGodot(at));
        Ed.Scene.Camera.Fov = 50f;
        Ed.Scene.Camera.Pose();
    }

    private void LeftClick(Vector2 at) => FlowCheckInput.Click(View, at);

    private void RightClick(Vector2 at)
    {
        FlowCheckInput.Motion(View, at);
        View.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Right, Pressed = true, ButtonMask = MouseButtonMask.Right });
        View.PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Right, Pressed = false });
    }

    private int OpenWindows => Ed.PartWindows.Windows.Count;

    // ---- request 2 ----------------------------------------------------------------------------------------------------------------

    private void AddOutsideClickSteps()
    {
        var results = new Dictionary<string, object?>();
        _report["outsideClick"] = results;

        // The craft stands away from the camera so the lower middle of the view is empty floor and wall: a right click there hits no part.
        Do(() =>
        {
            Ed.Scene.Camera.ClearFreeView();
            Ed.Scene.Camera.Distance = 60.0;
            Ed.Scene.Camera.Pose();
        });
        WaitSeconds(0.3);

        // An unpinned window: a press on empty world closes it; a press inside it does not.
        DoThenWait(() =>
        {
            Ed.PartWindows.CloseAll();
            Ed.PartWindows.Open(_panelId, FirstWindowAt);
        }, 3);
        DoThenWait(() =>
        {
            var inside = Ed.PartWindows.Find(_panelId)!.TitleBar.GetGlobalRect().GetCenter();
            results["openBeforeInsideClick"] = OpenWindows;
            LeftClick(inside);
        }, 2);
        Do(() =>
        {
            results["openAfterInsideClick"] = OpenWindows;
            Check(OpenWindows == 1, $"a press inside a window must not close it (open: {OpenWindows})");
        });
        ShotAfter("window-open.png");
        Do(() =>
        {
            LeftClick(_emptyPoint);
        });
        DoThenWait(() => { }, 2);
        Do(() =>
        {
            results["openAfterOutsideClick"] = OpenWindows;
            Check(OpenWindows == 0, $"a press on empty space must close an unpinned window (open: {OpenWindows})");
        });

        // A press on an interface panel counts as outside too (the top bar).
        DoThenWait(() => Ed.PartWindows.Open(_panelId, FirstWindowAt), 3);
        DoThenWait(() => LeftClick(new Vector2(View.GetVisibleRect().Size.X * 0.5f, 6)), 2);
        Do(() =>
        {
            results["openAfterTopBarClick"] = OpenWindows;
            Check(OpenWindows == 0, $"a press on the top bar must close an unpinned window (open: {OpenWindows})");
        });

        // A pinned window stays; an unpinned one beside it goes.
        DoThenWait(() =>
        {
            Ed.PartWindows.Open(_panelId, FirstWindowAt);
            var other = Ed.Draft.Entries.First(e => e.EntryId != _panelId && Ed.Models.Definition(e.PartName) is { } d && PartWindowModel.BuildEditor(Ed.Draft, e.EntryId, d, "x").Resources.Count > 0).EntryId;
            _otherWindowEntry = other;
            Ed.PartWindows.Open(other, FirstWindowAt + new Vector2(420, 0));
        }, 3);
        DoThenWait(() => Press(Ed.PartWindows.Find(_panelId)?.PinButton), 2);
        Do(() =>
        {
            results["pinned"] = Ed.PartWindows.Find(_panelId)?.Pinned;
            results["openBeforePinnedClick"] = OpenWindows;
            LeftClick(_emptyPoint);
        });
        DoThenWait(() => { }, 2);
        Do(() =>
        {
            results["openAfterPinnedClick"] = OpenWindows;
            Check(OpenWindows == 1 && Ed.PartWindows.Find(_panelId) is not null, $"a click outside must close the unpinned window and keep the pinned one (open: {OpenWindows})");
        });
        ShotAfter("window-pinned.png");
        // Unpinned again, it goes with the next press.
        DoThenWait(() => Press(Ed.PartWindows.Find(_panelId)?.PinButton), 2);
        DoThenWait(() => LeftClick(_emptyPoint), 2);
        Do(() =>
        {
            results["openAfterUnpin"] = OpenWindows;
            Check(OpenWindows == 0, $"unpinned, the window must close with the next outside press (open: {OpenWindows})");
        });

        // A right click on empty space closes an unpinned window, and the still right click on a part still toggles.
        DoThenWait(() => Ed.PartWindows.Open(_panelId, FirstWindowAt), 3);
        DoThenWait(() => RightClick(_emptyPoint), 2);
        Do(() =>
        {
            results["openAfterRightClickOnEmpty"] = OpenWindows;
            Check(OpenWindows == 0, $"a right click on empty space must close an unpinned window (open: {OpenWindows})");
        });

        // The panel's choice stays extended for the launch.
        Do(() =>
        {
            var entry = Ed.Draft.Entries.First(e => e.EntryId == _panelId);
            Check(entry.LaunchSettings?.Deploy == PartLaunchSettings.DeployChoice.Extended, "the panel's launch choice must still be extended");
            _report["panelLaunchChoice"] = entry.LaunchSettings?.Deploy.ToString();
        });
    }

    private string _otherWindowEntry = "";
}
