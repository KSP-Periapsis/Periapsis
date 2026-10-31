// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>transmit</c> script of the <c>science</c> scenario (plan 770): in a science game the pod's crew report is run and transmitted, then run again. The part window shows "Transmits: 100 %";
/// the first dialog has no warning; after the share is used up the second shows the orange "Transmitting gives 0 science" and Transmit still works (the data counts as received).
/// </summary>
public sealed partial class ScienceCheck
{
    private double _afterFirst;

    private void BuildTransmitScript()
    {
        _script.Add(("mode", () =>
        {
            _session.GameMode = "Science";
            Check("the game is a science game", _session.ScienceEnabled, $"enabled {_session.ScienceEnabled}");
            _pod = FirstPart(0, "mk1pod_v2");
            return 2;
        }));
        for (var round = 0; round < 2; round++)
        {
            var first = round == 0;
            var tag = first ? "first" : "second";
            _script.Add(($"{tag}: run", () =>
            {
                var window = OpenWindow(0, _pod);
                if (first)
                {
                    Press(window?.SectionHeader("Science"));
                    Check("the part window shows the transmit efficiency", window!.InfoLines.Any(l => l.Value == "Transmits: 100 %"), string.Join(" | ", window.InfoLines.Select(l => l.Value)));                }
                Press(window?.ButtonFor(StepName("0")));
                return 3;
            }));
            _script.Add(($"{tag}: review", () =>
            {
                Press(OpenWindow(0, _pod)?.ButtonFor(DemoFreePlaySession.ActionScienceReviewPrefix + "0"));
                return 4;
            }));
            _script.Add(($"{tag}: dialog", () =>
            {
                var d = Dialog;
                Check($"the {tag} dialog shows the efficiency", d.IsOpen && d.EfficiencyText == "Transmits: 100 %", $"open {d.IsOpen}, '{d.EfficiencyText}'");
                if (first)
                    Check("no warning while the transmission pays in full", d.WarningText.Length == 0, d.WarningText);
                else
                    Check("the warning says it gives 0 science", d.WarningText == "Transmitting gives 0 science", d.WarningText);
                Check("Transmit stays enabled", d.ButtonFor("transmit") is { Disabled: false }, "disabled");
                Shot(first ? "xmit-first" : "xmit-warning");
                Press(d.ButtonFor("transmit"));
                return 3;
            }));
            _script.Add(($"{tag}: sent", () => PollUntil("the packets went out", () => _session.ScienceTransmissionsInProgress == 0 && _session.ScienceStateOf(0, _pod).Module(0).Data is null, 40.0,
                () => $"{_session.ScienceTransmissionsInProgress} under way")));
            _script.Add(($"{tag}: closed", () =>
            {
                var r = PollUntil("the dialog closed", () => !Dialog.IsOpen, 5.0, () => $"open {Dialog.IsOpen}");
                if (first)
                    _afterFirst = _session.ScienceBalance;
                return r;
            }));
        }
        _script.Add(("ledger", () =>
        {
            var sent = _session.StubLedger!.Events.Where(e => e.Kind == ScienceEventKind.Transmitted).ToList();
            Check("both transmissions reached the ledger as data received", sent.Count == 2, $"{sent.Count} events");
            Check("the second paid nothing", _session.ScienceBalance > 0.0 && Math.Abs(_session.ScienceBalance - _afterFirst) < 1e-9, $"balance {_session.ScienceBalance}");
            return 1;
        }));
    }
}
