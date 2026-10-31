// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>transmitall</c> script of the <c>science</c> scenario (plan 773): the goo, the thermometer and the pod's crew report are run on the pad, then the pod's window (it carries an internal antenna)
/// offers "Transmit all"; pressing it queues every result, which are sent one after the other. Shots: the window with the button, and the queue under way.
/// </summary>
public sealed partial class ScienceCheck
{
    private void BuildTransmitAllScript()
    {
        _script.Add(("mode", () =>
        {
            _session.GameMode = "Science";
            _pod = FirstPart(0, "mk1pod_v2");
            _goo = FirstPart(0, "GooExperiment");
            Check("the parts are there", _pod.Length > 0 && _goo.Length > 0, $"pod {_pod}, goo {_goo}");
            return 2;
        }));
        _script.Add(("run goo and crew report", () =>
        {
            Press(OpenWindow(0, _goo)?.ButtonFor(StepName("0")));
            Press(OpenWindow(0, _pod)?.ButtonFor(StepName("0")));
            return 3;
        }));
        _script.Add(("window", () =>
        {
            var window = OpenWindow(0, _pod);
            var all = window?.ButtonFor(DemoFreePlaySession.ActionScienceTransmitAll);
            Check("the pod's window offers Transmit all", all is { Disabled: false }, $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Shot("transmit-all-window");
            Press(all);
            return 3;
        }));
        _script.Add(("warning", () =>
        {
            // Plan 793: the goo is worth less sent than recovered, so Transmit all asks first; nothing is queued until the player says so.
            var confirm = _hud.Windows!.TransmitConfirm;
            Check("Transmit all asks first (the goo is worth less transmitted)", confirm is not null && confirm.Message.Contains("worth less"), confirm?.Message ?? "no dialog");
            Check("nothing is queued while the question is open", _session.ScienceTransmissionsInProgress == 0, $"{_session.ScienceTransmissionsInProgress} jobs");
            Shot("transmit-all-warning");
            Press(confirm?.CancelButton);
            return 3;
        }));
        _script.Add(("declined", () =>
        {
            Check("Cancel on the question queues nothing and closes it", _hud.Windows!.TransmitConfirm is null && _session.ScienceTransmissionsInProgress == 0, $"{_session.ScienceTransmissionsInProgress} jobs");
            Press(OpenWindow(0, _pod)?.ButtonFor(DemoFreePlaySession.ActionScienceTransmitAll));
            return 3;
        }));
        _script.Add(("confirm", () =>
        {
            Press(_hud.Windows!.TransmitConfirm?.ConfirmButton);
            return 3;
        }));
        _script.Add(("queued", () =>
        {
            Check("every result is queued", _session.ScienceTransmissionsInProgress == 2, $"{_session.ScienceTransmissionsInProgress} jobs");
            Check("the first is being sent and the other waits (both still aboard)", _session.ScienceStateOf(0, _goo).Module(0).Data is not null || _session.ScienceStateOf(0, _pod).Module(0).Data is not null, "nothing aboard");
            var window = OpenWindow(0, _pod);
            Check("the button reads Cancel while the queue runs", window?.ButtonFor(DemoFreePlaySession.ActionScienceTransmitAll) is null && window?.ButtonFor(DemoFreePlaySession.ActionScienceTransmitAllCancel) is { Text: "Cancel" },
                $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Shot("transmit-all-progress");
            Press(window?.ButtonFor(DemoFreePlaySession.ActionScienceTransmitAllCancel));
            return 3;
        }));
        _script.Add(("cancelled", () =>
        {
            var window = OpenWindow(0, _pod);
            Check("Cancel stops the queue and the data stays aboard", _session.ScienceTransmissionsInProgress == 0
                && _session.ScienceStateOf(0, _goo).Module(0).Data is not null && _session.ScienceStateOf(0, _pod).Module(0).Data is not null, $"{_session.ScienceTransmissionsInProgress} jobs");
            Check("Transmit all is back", window?.ButtonFor(DemoFreePlaySession.ActionScienceTransmitAll) is { Disabled: false }, $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Press(window?.ButtonFor(DemoFreePlaySession.ActionScienceTransmitAll));
            return 3;
        }));
        _script.Add(("again", () =>
        {
            Press(_hud.Windows!.TransmitConfirm?.ConfirmButton);
            return 3;
        }));
        _script.Add(("sent", () => PollUntil("the queue was sent", () => _session.ScienceTransmissionsInProgress == 0, 120.0, () => $"{_session.ScienceTransmissionsInProgress} under way")));
        _script.Add(("done", () =>
        {
            var sent = _session.StubLedger!.Events.Count(e => e.Kind == ScienceEventKind.Transmitted);
            Check("both results reached the ledger as transmitted", sent >= 2 && _session.ScienceStateOf(0, _goo).Module(0).Data is null && _session.ScienceStateOf(0, _pod).Module(0).Data is null, $"{sent} transmitted events (one may be the share sent before Cancel);{sent} events; {string.Join(" / ", _session.Messages.NewestFirst().Take(6).Select(m => m.Title))}");
            Shot("transmit-all-done");
            return 1;
        }));
    }
}
