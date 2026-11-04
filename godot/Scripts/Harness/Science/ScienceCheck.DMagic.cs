// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1476: <c>-harness science -science-script dmagic</c> with the modded copy as the install (<c>-install</c>): a pod with DMagic Orbital Science's magnetometer boom on the pad. The part window offers
/// the experiment the mod's module gives (its own button text), the run records a result under the mod's own experiment, the deploy clip is the part's deploy state, and the dialog shows the data.
/// </summary>
public sealed partial class ScienceCheck
{
    /// <summary>Writes the craft of the script into <paramref name="directory"/>: the stock pod with the boom on its top node.</summary>
    public static string WriteDMagicCraft(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "dmagic.craft");
        File.WriteAllText(path, string.Join("\n",
            "ship = DMagic Test", "version = 1.12.5", "type = VAB", "",
            "PART", "{", "\tpart = mk1pod.v2_4294000001", "\tpartName = Part", "\tpos = 0,5,0", "\tattPos = 0,0,0", "\tattPos0 = 0,5,0", "\trot = 0,0,0,1", "\tattRot = 0,0,0,1", "\tattRot0 = 0,0,0,1",
            "\tmir = 1,1,1", "\tsymMethod = Radial", "\tistg = -1", "\tattm = 0", "\tlink = dmmagBoom_4294000002", "\tattN = top,dmmagBoom_4294000002_0|0.64|0", "}", "",
            "PART", "{", "\tpart = dmmagBoom_4294000002", "\tpartName = Part", "\tpos = 0,5.84,0", "\tattPos = 0,0,0", "\tattPos0 = 0,0.84,0", "\trot = 0,0,0,1", "\tattRot = 0,0,0,1", "\tattRot0 = 0,0,0,1",
            "\tmir = 1,1,1", "\tsymMethod = Radial", "\tistg = -1", "\tattm = 0", "\tattN = bottom,mk1pod.v2_4294000001_0|0|0", "}", ""));
        return path;
    }

    private void BuildDMagicScript()
    {
        string boom = "";
        _script.Add(("dmagic: find parts", () =>
        {
            _pod = FirstPart(0, "mk1pod_v2");
            boom = FirstPart(0, "dmmagBoom");
            Check("the pod and DMagic's magnetometer boom are on the craft (the modded copy is the install)", _pod.Length > 0 && boom.Length > 0, $"pod {_pod}, boom {boom}");
            return 0;
        }));
        _script.Add(("dmagic: window", () =>
        {
            OpenWindow(0, boom);
            return 3;
        }));
        _script.Add(("dmagic: run", () =>
        {
            var window = OpenWindow(0, boom);
            var run = window?.ButtonFor(StepName("0"));
            Check("the boom's window offers its experiment, not greyed", run is { Disabled: false }, $"'{run?.Text}', buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Check("the part is known as one that opens for its experiment", _session.ExperimentOpensPart("dmmagBoom"), "no clip");
            Shot("dmagic-window");
            Press(run);
            return 4;
        }));
        _script.Add(("dmagic: recorded", () =>
        {
            var data = _session.ScienceStateOf(0, boom).Module(0).Data;
            Check("the run recorded a magnetometer scan under the mod's experiment", data is not null && data.ExperimentId == "magScan" && data.SubjectId.StartsWith("magScan@KerbinSrfLandedLaunchPad", StringComparison.Ordinal),
                $"{data?.SubjectId} {data?.Amount} Mits");
            Check("a message recorded the result", _session.Messages.NewestFirst().Any(m => m.Title.EndsWith("recorded", StringComparison.Ordinal)), string.Join(" / ", _session.Messages.NewestFirst().Select(m => m.Title)));
            Shot("dmagic-recorded");
            return 2;
        }));
        _script.Add(("dmagic: review", () =>
        {
            Press(OpenWindow(0, boom)?.ButtonFor(DemoFreePlaySession.ActionScienceReviewPrefix + "0"));
            return 4;
        }));
        _script.Add(("dmagic: dialog", () =>
        {
            var d = Dialog;
            Check("the dialog shows the boom's result with Keep, Transmit and Reset", d.IsOpen && d.ResultTexts.Count == 1 && d.ResultTexts[0].Length > 5 && d.ButtonFor("keep") is not null && d.ButtonFor("transmit") is not null,
                $"open {d.IsOpen}; {string.Join(" | ", d.ResultTexts)}");
            Shot("dmagic-dialog");
            return 1;
        }));
    }
}
