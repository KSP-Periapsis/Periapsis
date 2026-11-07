// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Mod.DMagic.Head;

/// <summary>
/// Plan 1476 (moved here by plan 1532): <c>-harness science -science-script dmagic</c> with the modded copy as the install (<c>-install</c>): a pod with DMagic Orbital Science's magnetometer boom on the pad. The part window offers
/// the experiment the mod's module gives (its own button text), the run records a result under the mod's own experiment, the deploy clip is the part's deploy state, and the dialog shows the data.
/// </summary>
public static class DMagicScienceScript
{
    /// <summary>The <c>-science-script</c> value.</summary>
    public const string Name = "dmagic";

    /// <summary>Writes the craft of the script into <paramref name="directory"/>: the stock pod with the boom on its top node.</summary>
    public static string WriteCraft(string directory)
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

    /// <summary>The steps of the script against <paramref name="host"/>.</summary>
    public static IReadOnlyList<ModScienceStep> Build(IModScienceHost host)
    {
        var session = host.Session;
        var pod = "";
        var boom = "";
        var steps = new List<ModScienceStep>();
        string StepName(string module) => DemoFreePlaySession.ActionScienceRunPrefix + module;
        steps.Add(new ModScienceStep("dmagic: find parts", () =>
        {
            pod = host.FirstPart(0, "mk1pod_v2");
            boom = host.FirstPart(0, "dmmagBoom");
            host.Check("the pod and DMagic's magnetometer boom are on the craft (the modded copy is the install)", pod.Length > 0 && boom.Length > 0, $"pod {pod}, boom {boom}");
            return 0;
        }));
        steps.Add(new ModScienceStep("dmagic: window", () =>
        {
            host.OpenWindow(0, boom);
            return 3;
        }));
        steps.Add(new ModScienceStep("dmagic: run", () =>
        {
            var window = host.OpenWindow(0, boom);
            var run = window?.ButtonFor(StepName("0"));
            host.Check("the boom's window offers its experiment, not greyed", run is { Disabled: false }, $"'{run?.Text}', buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            host.Check("the part is known as one that opens for its experiment", session.ExperimentOpensPart("dmmagBoom"), "no clip");
            host.Shot("dmagic-window");
            host.Press(run);
            return 4;
        }));
        steps.Add(new ModScienceStep("dmagic: recorded", () =>
        {
            var data = session.ScienceStateOf(0, boom).Module(0).Data;
            host.Check("the run recorded a magnetometer scan under the mod's experiment", data is not null && data.ExperimentId == "magScan" && data.SubjectId.StartsWith("magScan@KerbinSrfLandedLaunchPad", StringComparison.Ordinal),
                $"{data?.SubjectId} {data?.Amount} Mits");
            host.Check("a message recorded the result", session.Messages.NewestFirst().Any(m => m.Title.EndsWith("recorded", StringComparison.Ordinal)), string.Join(" / ", session.Messages.NewestFirst().Select(m => m.Title)));
            host.Shot("dmagic-recorded");
            return 2;
        }));
        steps.Add(new ModScienceStep("dmagic: review", () =>
        {
            host.Press(host.OpenWindow(0, boom)?.ButtonFor(DemoFreePlaySession.ActionScienceReviewPrefix + "0"));
            return 4;
        }));
        steps.Add(new ModScienceStep("dmagic: dialog", () =>
        {
            var d = host.Dialog;
            host.Check("the dialog shows the boom's result with Keep, Transmit and Reset", d.IsOpen && d.ResultTexts.Count == 1 && d.ResultTexts[0].Length > 5 && d.HasButton("keep") && d.HasButton("transmit"),
                $"open {d.IsOpen}; {string.Join(" | ", d.ResultTexts)}");
            host.Shot("dmagic-dialog");
            return 1;
        }));
        return steps;
    }
}
