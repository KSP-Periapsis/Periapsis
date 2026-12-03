// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>evamenu</c> script of the <c>science</c> scenario (plan 2167): lists every entry of the person's own right-click window (fresh, holding a result, after the result went into
/// their container) and of the cockpit's window with the person beside it, as the action list and as the buttons the window draws, into the steps of the JSON, with a picture of each
/// window. <c>-science-script evamenu</c>, run with the stock install and with a mod set (<c>-mods</c>).
/// </summary>
public sealed partial class ScienceCheck
{
    private string DumpActions(int vessel, string part) =>
        string.Join(" | ", _session.GetAvailableActions(vessel, part).Select(a => a.ActionId + "=" + a.Label + (a.Enabled ? "" : " (off: " + a.DisabledReason + ")")));

    private string DumpButtons(int vessel, string part) =>
        OpenWindow(vessel, part) is { } w ? string.Join(" | ", w.ButtonIds.Select(id => id + "=" + (w.ButtonFor(id)?.Text ?? "?") + (w.ButtonFor(id)?.Disabled == true ? " (off)" : ""))) : "no window";

    private void BuildEvaMenuScript()
    {
        BuildEvaScript();
        _script.RemoveRange(3, _script.Count - 3); // keep: go outside, outside, standing
        _script.Add(("menu: person fresh", () =>
        {
            _person = _session.World.Vessels[0].AssemblyParts![0].PartInstanceId;
            Check("person menu, fresh (actions)", true, DumpActions(0, _person));
            Check("person menu, fresh (buttons)", true, DumpButtons(0, _person));
            return 4;
        }));
        _script.Add(("menu: person shot", () =>
        {
            Shot("evamenu-person");
            return 0;
        }));
        _script.Add(("menu: run report", () =>
        {
            var window = OpenWindow(0, _person);
            var report = window?.ButtonIds.FirstOrDefault(id => id.StartsWith(DemoFreePlaySession.ActionScienceRunPrefix, StringComparison.Ordinal) && (window.ButtonFor(id)?.Text ?? "").Contains("EVA Report"));
            Press(report is null ? null : window!.ButtonFor(report));
            return 6;
        }));
        _script.Add(("menu: person holding a result", () =>
        {
            Check("person menu, holding a result (actions)", true, DumpActions(0, _person));
            Check("person menu, holding a result (buttons)", true, DumpButtons(0, _person));
            Shot("evamenu-person-result");
            return 0;
        }));
        _script.Add(("menu: run surface sample", () =>
        {
            var window = OpenWindow(0, _person);
            var sample = window?.ButtonIds.FirstOrDefault(id => id.StartsWith(DemoFreePlaySession.ActionScienceRunPrefix, StringComparison.Ordinal) && (window.ButtonFor(id)?.Text ?? "").Contains("Surface Sample"));
            Press(sample is null ? null : window!.ButtonFor(sample));
            return 6;
        }));
        _script.Add(("menu: person holding two results", () =>
        {
            Check("person menu, holding two results (actions)", true, DumpActions(0, _person));
            Check("person menu, holding two results (buttons)", true, DumpButtons(0, _person));
            Shot("evamenu-person-two-results");
            var review = _session.GetAvailableActions(0, _person).FirstOrDefault(a => a.ActionId.StartsWith(DemoFreePlaySession.ActionScienceReviewPrefix, StringComparison.Ordinal));
            if (review.ActionId is not null)
                _session.ExecuteAction(0, _person, review.ActionId);
            return 6;
        }));
        _script.Add(("menu: the review window", () =>
        {
            var d = Dialog;
            Check("review window of a held result (buttons)", d.IsOpen, string.Join(" | ", d.Buttons.Select(b => b.Id + "=" + b.Button.Text + (b.Button.Disabled ? " (off)" : ""))));
            Shot("evamenu-review");
            Press(d.ButtonFor(ScienceDialogButton.Keep));
            return 4;
        }));
        _script.Add(("menu: pod beside the person", () =>
        {
            var craft = CraftIndex();
            var why = _session.PlaceEvaNearPart(craft, _pod);
            Check("the person stands beside the cockpit", why is null, why ?? "");
            return 6;
        }));
        _script.Add(("menu: pod", () =>
        {
            var craft = CraftIndex();
            Check("cockpit menu, person in reach (actions)", true, DumpActions(craft, _pod));
            Check("cockpit menu, person in reach (buttons)", true, DumpButtons(craft, _pod));
            Shot("evamenu-pod");
            return 0;
        }));
        _script.Add(("menu: every part of the craft", () =>
        {
            // The person stands beside each part in turn; parts with the same entries are listed once (part names after the entries).
            var craft = CraftIndex();
            var groups = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var part in _session.World.Vessels[craft].AssemblyParts!)
            {
                _session.PlaceEvaNearPart(craft, part.PartInstanceId);
                var entries = DumpActions(craft, part.PartInstanceId);
                if (!groups.TryGetValue(entries, out var names))
                    groups[entries] = names = new List<string>();
                names.Add(part.PartName);
            }
            var n = 0;
            foreach (var (entries, names) in groups)
                Check("part menu " + ++n + " (" + string.Join(",", names.Distinct()) + ")", true, entries);
            return 0;
        }));
    }
}
