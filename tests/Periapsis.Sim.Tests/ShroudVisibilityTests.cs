// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Engine shroud visibility comes from the part tree: shown only when a part is stack-mounted
/// directly beneath the engine. Side (surface) children do not count, and neither does merely
/// being higher than some other part of the vessel.
/// </summary>
public class ShroudVisibilityTests
{
    private static IReadOnlyList<RenderPartSnapshot> Render(params CraftAssemblyPart[] parts) =>
        SimPresentationAdapter.BuildVesselSnapshot(0, "t", default, assemblyParts: parts).Parts!;

    [Fact]
    public void Core_engine_with_only_side_boosters_has_nothing_below()
    {
        // Core tank with the core engine at the very bottom, plus a radial decoupler carrying a
        // booster tank and engine. Regression: the old rule ("any part lower on the vessel",
        // and inverted) showed a shroud on the lowest engine, which has nothing beneath it.
        var parts = new[]
        {
            new CraftAssemblyPart("tank", "tank", new Pose(new Vec3(0, 0, 0), Quat.Identity), 4.0),
            new CraftAssemblyPart("eng", "engine", new Pose(new Vec3(0, -1.9, 0), Quat.Identity), 1.5, ParentInstanceId: "tank"),
            new CraftAssemblyPart("rdec", "radialDecoupler", new Pose(new Vec3(0.63, 0.9, 0), Quat.Identity), 0.1, ParentInstanceId: "tank"),
            new CraftAssemblyPart("btank", "tank", new Pose(new Vec3(1.49, 0.7, 0), Quat.Identity), 4.0, ParentInstanceId: "rdec"),
            new CraftAssemblyPart("beng", "engine", new Pose(new Vec3(1.49, -1.2, 0), Quat.Identity), 1.5, ParentInstanceId: "btank"),
        };
        var r = Render(parts);

        Assert.False(r[1].HasStackChildBelow);   // core engine: nothing under it
        Assert.False(r[4].HasStackChildBelow);   // booster engine: nothing under it
        Assert.True(r[0].HasStackChildBelow);    // core tank: engine under it
        Assert.True(r[3].HasStackChildBelow);    // booster tank: engine under it
        Assert.False(r[2].HasStackChildBelow);   // decoupler's child is to its side, not below
    }

    [Fact]
    public void Engine_with_a_decoupler_stacked_under_it_has_something_below()
    {
        var parts = new[]
        {
            new CraftAssemblyPart("eng", "engine", new Pose(new Vec3(0, 0, 0), Quat.Identity), 1.5),
            new CraftAssemblyPart("dec", "Decoupler_1", new Pose(new Vec3(0, -0.9, 0), Quat.Identity), 0.1, ParentInstanceId: "eng"),
        };
        Assert.True(Render(parts)[0].HasStackChildBelow);
    }
}
