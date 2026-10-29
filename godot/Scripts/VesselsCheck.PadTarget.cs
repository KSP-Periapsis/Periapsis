// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 738: the <c>padtarget</c> scenario (Kerbal X on the pad): a vessel is put in a 150 km orbit of 20 degrees about the home body and made the target. The target readout right of the navball gets
/// the launch lines (the countdown to the best launch, the plane offset with the next northbound and southbound windows, the phase now and needed), they equal the shared <c>HudText</c> text, stay
/// inside the screen, and the countdown ticks down with the universal time.
/// </summary>
public sealed partial class VesselsCheck
{
    public const string PadTargetScenario = "padtarget";

    private IEnumerator<int> PadTargetScript()
    {
        yield return 30;
        Session.TryGetPrimaryRelativeState(out _, out var body);
        var primary = Session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        var elements = new OrbitalElements(body.EquatorialRadius!.Value + 150000.0, 0.0, 20.0 * Math.PI / 180.0, 0.0, 40.0 * Math.PI / 180.0, 1.0, Session.UniversalTime, body.Id);
        Session.World.AddVessel(new RailsVessel(body.Id, elements, Session.UniversalTime, name: "Pad Target"), primary.Inventory, primary.PartNames, null, primary.AssemblyParts);
        Session.CycleTarget();
        yield return 20;
        var hud = HudNow()!.Value;
        var info = Hud.TargetInfo!;
        var expected = HudText.TargetReadout(hud)!.Value;
        var rect = info.GetGlobalRect();
        var screen = _boot.GetViewport().GetVisibleRect();
        var inside = rect.Position.X >= 0 && rect.Position.Y >= 0 && rect.End.X <= screen.Size.X && rect.End.Y <= screen.Size.Y;
        Step("launchLines", new Dictionary<string, object?>
        {
            ["landed"] = Session.IsLanded,
            ["visible"] = info.Visible,
            ["title"] = info.TitleText,
            ["launch"] = info.LaunchText,
            ["plane"] = info.LaunchPlaneText,
            ["phase"] = info.LaunchPhaseText,
            ["best"] = hud.PadRendezvous?.Best is { } b ? Math.Round(b.UniversalTime - hud.PadRendezvousUniversalTime, 1) : null,
            ["meetsPhase"] = hud.PadRendezvous?.BestMeetsPhase,
            ["rect"] = new[] { Math.Round(rect.Position.X), Math.Round(rect.Position.Y), Math.Round(rect.End.X), Math.Round(rect.End.Y) },
            ["insideScreen"] = inside,
        }, Session.IsLanded && info.Visible && hud.PadRendezvous is not null && info.LaunchText == expected.Launch && info.LaunchPlaneText == expected.LaunchPlane
            && info.LaunchPhaseText == expected.LaunchPhase && info.LaunchText.Length > 0 && inside);
        Shot("padtarget.png");

        // The countdown follows the universal time: a minute later it reads a minute less (when the best window is more than a minute off).
        var before = hud.PadRendezvous!.Value.Best!.Value.UniversalTime - hud.PadRendezvousUniversalTime;
        yield return 120;
        var later = HudNow()!.Value;
        var after = later.PadRendezvous?.Best is { } best ? best.UniversalTime - later.PadRendezvousUniversalTime : double.NaN;
        var elapsed = later.PadRendezvousUniversalTime - hud.PadRendezvousUniversalTime;
        Step("countdown", new Dictionary<string, object?> { ["before"] = Math.Round(before, 1), ["after"] = Math.Round(after, 1), ["elapsed"] = Math.Round(elapsed, 2), ["text"] = info.LaunchText },
            elapsed > 0.5 && Math.Abs(before - after - elapsed) < 1.0);
    }
}
