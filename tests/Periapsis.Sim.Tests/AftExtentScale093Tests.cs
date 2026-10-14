// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 093: the aft extent of a part is in metres, so the scale keys apply to it.</summary>
public class AftExtentScale093Tests
{
    [Fact]
    public void ScaleKeyEngineReachesItsBottomNodeInMetres()
    {
        // Shape of the 1.25 m engine: scale = 0.1, no rescaleFactor, bottom node -5.74 -> 0.7175 m.
        var parts = PartCatalogue.FromText(@"
PART
{
    name = scaledEngine
    mass = 1
    scale = 0.1
    node_stack_top = 0, 7.21461, 0, 0, 1, 0, 2
    node_stack_bottom = 0, -5.74, 0, 0, -1, 0, 2
}");
        var craft = CraftDocument.Parse(@"
ship = Scaled Engine
version = periapsis-test
type = VAB

PART
{
    part = scaledEngine_1
    pos = 0,0,0
    rot = 0,0,0,1
}");
        var asm = CraftAssembly.Build(craft, parts.ByName, null);
        var reach = Assert.Single(asm.Parts).AftExtentBelowOrigin;
        Assert.NotNull(reach);
        Assert.Equal(0.718, reach!.Value, 3);
    }
}
