// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 774: every stock control surface can be surface mounted on every stock part that accepts surface mounts, the wings first.</summary>
public class ControlSurfaceSurfaceAttachTests
{
    private readonly ITestOutputHelper _out;

    public ControlSurfaceSurfaceAttachTests(ITestOutputHelper output) => _out = output;

    private static readonly string[] ControlSurfaces =
    {
        "AdvancedCanard", "airlinerCtrlSrf", "airlinerTailFin", "CanardController", "elevon2", "elevon3", "elevon5",
        "R8winglet", "smallCtrlSrf", "StandardCtrlSrf", "tailfin", "winglet3",
        "wingShuttleElevon1", "wingShuttleElevon2", "wingShuttleRudder",
    };

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Every_control_surface_mounts_on_every_wing()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        Assert.NotNull(root);
        var cat = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var failures = new List<string>();
        var pairs = 0;
        foreach (var surface in ControlSurfaces)
        {
            Assert.True(cat.ByName.TryGetValue(surface, out var held), surface + " missing");
            foreach (var parent in cat.ByName.Values.Where(p => p.AttachRules is { Length: 5 } r && !r[0] && r[1] && r[3] && r[4]))
            {
                pairs++;
                if (!EditorSurfaceAttach.EvaluateMount(held, parent, out _, out _, out var reason))
                    failures.Add($"{surface} on {parent.Name}: {reason}");
            }
        }
        _out.WriteLine($"{pairs} pairs, {failures.Count} refused");
        foreach (var f in failures.Take(40))
            _out.WriteLine(f);
        Assert.Empty(failures);
    }
}
