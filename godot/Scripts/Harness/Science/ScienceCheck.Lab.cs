// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Science;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>lab</c> script of the <c>science</c> scenario (plan 788), run with <c>-craft</c> naming a craft that carries a pod and the science lab (<c>Large_Crewed_Lab</c>) and an antenna:
/// a scientist is seated in the lab and a sliver of data is filed in it beside 12.4 stored science, the lab's window offers Start research, Clean experiments, Transmit lab science and Level Up Crew, research runs until the data is
/// used up (the lab's stored science grows; plan 791: 5 EC/s), and Transmit lab science sends the 12 whole points (the ledger banks them). Shots: the window before and after.
/// </summary>
public sealed partial class ScienceCheck
{
    /// <summary>Presses the lab's research button and answers why the lab is not running afterwards (null when it runs).</summary>
    private string? PressAndSay(Godot.Button toggle, string lab)
    {
        Press(toggle);
        return _session.ScienceStateOf(0, lab).Lab?.Running == true ? null : "not running; " + (_session.GetAvailableActions(0, lab).FirstOrDefault(a => a.ActionId == DemoFreePlaySession.ActionScienceLabToggle).DisabledReason ?? "no reason");
    }

    private void BuildLabScript()
    {
        string lab = "";
        string pod = "";
        _script.Add(("seat a scientist and file data", () =>
        {
            lab = FirstPart(0, "Large_Crewed_Lab");
            Check("the craft carries a lab", lab.Length > 0, "parts: " + string.Join(",", _session.World.Vessels[0].AssemblyParts!.Select(p => p.PartName)));
            if (lab.Length == 0)
                return 1;
            _session.World.Roster.Add(new CrewMember("Labby", CrewRole.Scientist, CrewStatus.Available));
            _session.World.SetCrew(0, new Dictionary<string, IReadOnlyList<string>> { [lab] = new[] { "Labby" } });
            // Plan 791: research uses a share of the data per day, so the harness files 0.005 data (used up at once) beside 12.4 science the lab already holds; whole points go out.
            var datum = new ScienceData("lab-harness@KerbinInSpaceLow", "crewReport", "Crew report", 0.005, 0.0, 1.0, "", "Kerbin", ScienceSituation.InSpaceLow);
            // Plan 1425: the pod's crew report holds a result, so Clean experiments has data to warn about.
            pod = FirstPart(0, "mk1pod");
            var held = new ScienceData("lab-clean@KerbinInSpaceLow", "crewReport", "Crew report from space high over Kerbin", 1.5, 0.0, 1.0, "", "Kerbin", ScienceSituation.InSpaceLow);
            var states = new Dictionary<string, string>
            {
                [lab] = ScienceStateCodec.Format(PartScienceState.Empty.WithStored(new[] { datum }).WithLab(new LabState(false, 12.4, 0.0, new[] { datum.SubjectId }))),
            };
            if (pod.Length > 0)
                states[pod] = ScienceStateCodec.Format(PartScienceState.Empty.WithModule(new ExperimentModuleState(0, true, false, held)));
            _session.World.SetScienceStates(0, states);
            return 3;
        }));
        _script.Add(("window", () =>
        {
            var window = OpenWindow(0, lab);
            var ids = string.Join(",", window?.ButtonIds ?? Array.Empty<string>());
            Check("the lab's window offers Start research", window?.ButtonFor(DemoFreePlaySession.ActionScienceLabToggle) is { Disabled: false }, $"buttons [{ids}]");
            Check("it offers Clean experiments, Transmit lab science and Level Up Crew", window?.ButtonFor(DemoFreePlaySession.ActionScienceLabClean) is not null
                && window.ButtonFor(DemoFreePlaySession.ActionScienceLabTransmit) is not null
                && window.ButtonFor(DemoFreePlaySession.ActionScienceLabCollectAll) is not null
                && window.ButtonFor(DemoFreePlaySession.ActionScienceLabLevelUp) is not null, $"buttons [{ids}] (plan 1290: also Collect all)");
            Shot("lab-window");
            var refusal = window?.ButtonFor(DemoFreePlaySession.ActionScienceLabToggle) is { } toggle ? PressAndSay(toggle, lab) : "no button";
            Check("Start research starts the lab", refusal is null, refusal ?? "");
            return 3;
        }));
        // Plan 1425: Clean experiments asks first while an experiment holds data; Cancel keeps it, Clean throws it away.
        _script.Add(("clean asks", () =>
        {
            Press(OpenWindow(0, lab)?.ButtonFor(DemoFreePlaySession.ActionScienceLabClean));
            return 4;
        }));
        _script.Add(("clean question", () =>
        {
            var q = _hud.CleanConfirm;
            Check("Clean experiments opens a question naming the part and the experiment", q is not null && q.Message.Contains("Crew report") && q.Message.Contains("1.5 Mits"), q?.Message ?? "no dialog");
            Check("the held data is still there while it asks", _session.ScienceStateOf(0, pod).Module(0).Data is not null, "");
            Shot("clean-confirm");
            Press(q?.CancelButton);
            return 4;
        }));
        _script.Add(("clean cancelled", () =>
        {
            Check("Cancel closes the question and keeps the data", _hud.CleanConfirm is null && _session.ScienceStateOf(0, pod).Module(0).Data is not null, "");
            Press(OpenWindow(0, lab)?.ButtonFor(DemoFreePlaySession.ActionScienceLabClean));
            return 4;
        }));
        _script.Add(("clean confirmed", () =>
        {
            Press(_hud.CleanConfirm?.ConfirmButton);
            return 4;
        }));
        _script.Add(("clean done", () =>
        {
            Check("Clean throws the data away", _hud.CleanConfirm is null && _session.ScienceStateOf(0, pod).Module(0).Data is null, "");
            return 1;
        }));
        _script.Add(("researched",() => PollUntil("the lab worked through its data", () => (_session.ScienceStateOf(0, lab).Lab?.StoredScience ?? 0.0) > 12.42, 40.0,
            () => $"stored {_session.ScienceStateOf(0, lab).Lab?.StoredScience:0.##}, running {_session.ScienceStateOf(0, lab).Lab?.Running}, boost {_session.ScienceStateOf(0, lab).Stored.FirstOrDefault()?.LabBoost:0.###}, "
                + $"crew [{string.Join(",", _session.World.Vessels[0].Crew?.Select(kv => kv.Key + "=" + string.Join("+", kv.Value)) ?? Array.Empty<string>())}], EC {_session.World.Vessels[0].Inventory?.PoolElectricCharge:0.#}, ut {_session.World.UniversalTime:0.#}")));
        _script.Add(("settle", () => 10)); // plan 791: research ends in the first moments now, so the window needs a few frames to follow
        _script.Add(("transmit", () =>
        {
            var window = OpenWindow(0, lab);
            var send = window?.ButtonFor(DemoFreePlaySession.ActionScienceLabTransmit);
            Check("Transmit lab science is offered once the research is done", send is { Disabled: false }, $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Shot("lab-researched");
            Press(send);
            return 3;
        }));
        _script.Add(("sent", () => PollUntil("the lab science was sent", () => (_session.ScienceStateOf(0, lab).Lab?.StoredScience ?? 1.0) < 1.0, 40.0, () => $"{_session.ScienceTransmissionsInProgress} jobs")));
        _script.Add(("done", () =>
        {
            var banked = _session.StubLedger!.Events.Where(e => e.Kind == ScienceEventKind.LabRecovered).Sum(e => e.ValueEstimate);
            Check("the ledger banked the lab's 12 whole science points", Math.Abs(banked - 12.0) < 1e-6, $"{banked}");
            Shot("lab-sent");
            return 1;
        }));
    }
}
