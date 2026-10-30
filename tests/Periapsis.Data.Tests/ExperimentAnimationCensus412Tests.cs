// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 412: which experiment parts of the install carry an animation in their config, and in which module, printed with the denominator.</summary>
[Trait("Tier", "Install")]
public class ExperimentAnimationCensus412Tests
{
    private readonly ITestOutputHelper _out;

    public ExperimentAnimationCensus412Tests(ITestOutputHelper output) => _out = output;

    [InstallFact]
    public void Census_of_experiment_parts_and_their_animation_keys()
    {
        if (KspCorpus.InstallRoot is not { } root)
            return;
        var catalogue = InstallCache.PartCatalogueFrom(System.IO.Path.Combine(root, "GameData")).Catalogue;
        var experimentParts = 0;
        var animated = 0;
        foreach (var part in catalogue.Parts)
        {
            var modules = part.SourceNode.Nodes.Where(n => n.Name == "MODULE").ToList();
            var names = modules.Select(m => m.GetValues("name").FirstOrDefault() ?? "").ToList();
            if (!names.Contains("ModuleScienceExperiment"))
                continue;
            experimentParts++;
            var keys = new System.Collections.Generic.List<string>();
            foreach (var m in modules)
            {
                var name = m.GetValues("name").FirstOrDefault() ?? "";
                if (name is "ModuleAnimateGeneric" or "ModuleScienceExperiment" or "ModuleDeployableAntenna")
                {
                    foreach (var key in new[] { "animationName", "animName", "startEventGUIName", "endEventGUIName", "actionGUIName", "experimentActionName", "resetActionName", "experimentID", "isOneShot", "disableAfterPlaying", "layer", "animSwitch", "dragCubeName", "stackable" })
                        if (m.GetValues(key).Count > 0)
                            keys.Add(name + "." + key + "=" + m.GetValues(key)[0]);
                }
            }
            var hasAnimate = names.Contains("ModuleAnimateGeneric");
            if (hasAnimate)
                animated++;
            _out.WriteLine($"{part.Name,-34} modules: {string.Join(",", names.Where(n => n.Length > 0).Distinct())}  ::  {string.Join("; ", keys)}");
        }
        foreach (var name in new[] { "GooExperiment", "science_module", "mk2LanderCabin_v2", "Magnetometer", "InfraredTelescope", "RobotArmScanner_S1" })
        {
            var part = catalogue.Parts.First(p => p.Name == name);
            foreach (var m in part.SourceNode.Nodes.Where(n => n.Name == "MODULE"))
            {
                var module = m.GetValues("name").FirstOrDefault() ?? "";
                if (module is "ModuleScienceExperiment" or "ModuleAnimateGeneric" or "ModuleDeployablePart" or "ModuleRobotArmScanner" or "SentinelModule" or "ModuleScienceLab")
                    _out.WriteLine($"DUMP {name}/{module}: " + string.Join("; ", m.Pairs.Select(pair => pair.Key + "=" + pair.Value)) + " | children: " + string.Join(",", m.Nodes.Select(n => n.Name)));
            }
        }
        _out.WriteLine($"[plan 412] {experimentParts} experiment parts of {catalogue.Parts.Count}; {animated} also carry ModuleAnimateGeneric");
        Assert.True(experimentParts > 0);
    }
}
