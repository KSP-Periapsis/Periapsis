// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Aft clearance must measure to the craft's actual aft end, not to the lowest part's <i>origin</i>.
/// <para>
/// A part's origin is frequently its <b>top</b> attach node, so its geometry hangs below it. The
/// stock LV-T45 is the case that exposed this: <c>node_stack_top = 0,0,0</c> and
/// <c>node_stack_bottom = 0,-1.63,0</c>. Measuring to origins reported 0.548 m of clearance for a
/// pod + small tank + LV-T45 stack when the geometry implies 2.159 m, so the craft spawned 1.61 m
/// too low and the entire engine bell was buried under the launch pad.
/// </para>
/// </summary>
public class AftClearanceGeometryTests
{
    // A three-part stack shaped like the real failing craft: the lowest part's origin is its top
    // node and it reaches 1.63 m below that.
    // Plan 093: node positions are metres = config x scale x rescaleFactor (absent = 1.25). These fixtures state
    // metres, so each part says rescaleFactor = 1; without it ClearanceMatchesTheGeometryToTheMillimetre read
    // 2.566 instead of 2.159 (old 2.159 -> new 2.566, the 1.63 m bottom node becoming 2.04 m).
    private const string PartsText = """
        PART
        {
            name = test.pod
            title = Test Pod
            mass = 0.8
            rescaleFactor = 1
            node_stack_top = 0.0, 0.5, 0.0, 0.0, 1.0, 0.0
            node_stack_bottom = 0.0, -0.405, 0.0, 0.0, -1.0, 0.0
        }
        PART
        {
            name = test.tank
            title = Test Tank
            mass = 0.125
            rescaleFactor = 1
            node_stack_top = 0.0, 0.555, 0.0, 0.0, 1.0, 0.0
            node_stack_bottom = 0.0, -0.555, 0.0, 0.0, -1.0, 0.0
        }
        PART
        {
            name = test.engine
            title = Test Engine
            mass = 1.5
            rescaleFactor = 1
            node_stack_top = 0.0, 0.0, 0.0, 0.0, 1.0, 0.0
            node_stack_bottom = 0.0, -1.63, 0.0, 0.0, -1.0, 0.0
        }
        """;

    private const string CraftText = """
        ship = Aft Clearance Fixture
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
        }

        PART
        {
            part = test.tank_2
            pos = 0,-0.96,0
            rot = 0,0,0,1
        }

        PART
        {
            part = test.engine_3
            pos = 0,-1.5155,0
            rot = 0,0,0,1
        }
        """;

    private static CraftAssembly Build() =>
        CraftAssembly.Build(CraftDocument.Parse(CraftText), PartCatalogue.FromText(PartsText).ByName, null);

    [Fact]
    public void ClearanceReachesPastTheLowestPartOrigin()
    {
        var asm = Build();

        // Lowest origin is the engine at -1.5155; measuring to it would give CoM - (-1.5155).
        var toLowestOrigin = asm.CentreOfMass.Y - (-1.5155);

        Assert.True(
            asm.AftClearance > toLowestOrigin + 1.5,
            $"AftClearance {asm.AftClearance:F4} barely exceeds the distance to the lowest part " +
            $"origin ({toLowestOrigin:F4}) — the engine's 1.63 m of geometry below its origin is " +
            "not being counted");
    }

    [Fact]
    public void ClearanceMatchesTheGeometryToTheMillimetre()
    {
        var asm = Build();

        // True aft end = engine origin + its bottom node = -1.5155 + (-1.63) = -3.1455.
        var expected = asm.CentreOfMass.Y - (-1.5155 - 1.63);

        Assert.Equal(expected, asm.AftClearance, 3);
    }

    [Fact]
    public void ANoseConeBelowTheStackDoesNotShrinkTheClearance()
    {
        // Sanity on the min(): the clearance is set by whichever part reaches lowest once each
        // part's own extent is added, not by whichever origin happens to be lowest.
        var asm = Build();
        foreach (var part in asm.Parts)
        {
            var reach = part.LocalPose.Position.Y - (part.AftExtentBelowOrigin ?? 0.0);
            Assert.True(
                asm.CentreOfMass.Y - reach <= asm.AftClearance + 1e-9,
                $"part {part.PartName} reaches to {reach:F4}, past the reported aft clearance");
        }
    }

    [Fact]
    public void PartsWithNoDefinitionFallBackToTheirOriginRatherThanThrowing()
    {
        // No catalogue at all: every extent is null and the behaviour degrades to the old
        // origin-based measurement instead of failing.
        var asm = CraftAssembly.Build(CraftDocument.Parse(CraftText), (System.Collections.Generic.IReadOnlyDictionary<string, PartDefinition>?)null, null);

        Assert.Equal(asm.CentreOfMass.Y - (-1.5155), asm.AftClearance, 3);
        foreach (var part in asm.Parts)
            Assert.Null(part.AftExtentBelowOrigin);
    }

    [Fact]
    public void RebaseToCentreOfMassCarriesTheExtentThrough()
    {
        // Same propagation trap as the staging index: a rebase that drops the extent would silently
        // restore the old, too-low spawn for anything that goes through it.
        var asm = Build();
        var rebased = CraftAssembly.RebaseToCentreOfMass(asm.Parts, asm.CentreOfMass);

        for (var i = 0; i < rebased.Count; i++)
            Assert.Equal(asm.Parts[i].AftExtentBelowOrigin, rebased[i].AftExtentBelowOrigin);
    }
}
