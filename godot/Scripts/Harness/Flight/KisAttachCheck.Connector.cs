// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

public sealed partial class KisAttachCheck
{
    private const string WinchId = "KAS_W1_2109637305";

    /// <summary>
    /// <c>-kis-connector</c>: the winch's window is opened by a click on the winch and its "Grab connector" button is clicked (the person carries the connector); the socket the
    /// part was attached to is clicked, its window's "Attach connector" button is clicked (the plug). The sim's links are read back after each step.
    /// </summary>
    private async Task ConnectorPhase()
    {
        var socket = PartIdOf(_partName)!;
        void Links(string tag) => Note(tag + ".links", string.Join(" ; ", Session!.VesselLinks.Select(l => NameOfPid(l.PidA) + " <-> " + (l.PidB is null ? "world" : NameOfPid(l.PidB)))));
        Links("beforeGrab");
        await Look(WinchId, 3.0f, 1.5f, 0.8f);
        await ShotClean("c0-winch.png");
        if (!await PressRow(WinchId, "Grab connector", "winch"))
            return;
        Links("afterGrab");
        await LookPair(socket, PartIdOf(_baseName)!, 2.0f, 1.3f);
        await ShotClean("c1-carried.png");
        if (!await PressRow(socket, "Attach connector", "socket"))
            return;
        await Wait(1.0);
        Links("afterPlug");
        DumpSim("afterPlug");
        await LookPair(socket, PartIdOf(_baseName)!, 2.0f, 1.3f);
        await ShotClean("c3-plugged.png");
        await Wait(5.0);
        Links("afterPlug5s");
        DumpSim("afterPlug5s");
        await ShotClean("c4-plugged-5s.png");
    }

    /// <summary>A click on the part with the part picker (its window opens), then a click on the button of the window's row labelled <paramref name="label"/>.</summary>
    private async Task<bool> PressRow(string partId, string label, string tag)
    {
        var s = Session!;
        var vessel = s.VesselIndexOfPart(partId);
        var picker = Flight!.PickerNode!;
        var cam = Flight.FlightCamera!;
        var viewport = picker.GetViewport();
        Vector2? hit = null;
        if (SceneOfPart(partId) is { } centre)
        {
            var c = cam.UnprojectPosition(centre);
            for (var r = 0; r < 140 && hit is null; r += 4)
                for (var a = 0; a < 12 && hit is null; a++)
                {
                    var p = c + new Vector2(Mathf.Cos(a * 0.5236f), Mathf.Sin(a * 0.5236f)) * r;
                    viewport.PushInput(new InputEventMouseMotion { Position = p, GlobalPosition = p });
                    if (picker.PickOtherAt(p) is { } h && h.PartId == partId && !picker.OverUi())
                        hit = p;
                }
        }
        Note(tag + ".pixel", hit);
        if (hit is not { } at)
        {
            _failures.Add("no clickable pixel on the " + tag);
            return false;
        }
        FlowCheckInput.Click(viewport, at);
        await Wait(1.2);
        var window = Flight.HudNode!.Windows!.Windows.FirstOrDefault(w => w.VesselIndex == vessel);
        if (window is null)
        {
            _failures.Add("the " + tag + "'s window did not open");
            return false;
        }
        var rows = PartWindowModel.Build(s, s.GetPartInfo(vessel, partId)!.Value).Actions;
        Note(tag + ".rows", string.Join(" | ", rows.Select(r => r.Label + (r.Enabled ? "" : " (disabled: " + r.DisabledReason + ")"))));
        if (rows.FirstOrDefault(r => r.Label == label) is not { Enabled: true } row)
        {
            _failures.Add("the " + tag + "'s window offers no enabled '" + label + "'");
            return false;
        }
        for (var scroll = 0; scroll < 40 && !(window.ButtonFor(row.Id) is { } b && viewport.GetVisibleRect().HasPoint(b.GetGlobalRect().GetCenter()) && b.GetGlobalRect().GetCenter().Y < viewport.GetVisibleRect().Size.Y - 40); scroll++)
        {
            FlowCheckInput.Wheel(viewport, new Vector2(740, 290), up: false);
            await Wait(0.1);
        }
        await ShotClean(tag + "-window.png");
        if (window.ButtonFor(row.Id) is not { } button)
        {
            _failures.Add("no '" + label + "' button");
            return false;
        }
        FlowCheckInput.Click(viewport, button.GetGlobalRect().GetCenter());
        await Wait(2.5);
        Flight.HudNode.Windows!.CloseAll();
        await Wait(0.5);
        return true;
    }
}
