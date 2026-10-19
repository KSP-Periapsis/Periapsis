// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 379: the haze's strength is one constant (2/3). (Plan 389 replaced the altitude fade it also tested with the air path; see <see cref="AerialPerspectiveRules389Tests"/>.)</summary>
public class AerialPerspectiveRules379Tests
{
    private static BodyAtmosphereVisual Home() => BodyAtmosphereVisual.Create(0, 0, 0, 70_000.0);

    [Fact]
    public void Strength_is_two_thirds_and_scales_the_ceiling()
    {
        Assert.Equal(2.0 / 3.0, AerialPerspectiveRules.Strength, 12);
        var tau = AerialPerspectiveRules.OpticalDepth(AerialPerspectiveRules.SeaLevelExtinction(Home()), AerialPerspectiveRules.ScaleHeight(Home()), 0.0, 0.0, 40_000.0);
        // A far level view at the ground: the old 0.65 at 40 km is now two thirds of it, and the ceiling is 0.7 * 2/3.
        Assert.InRange(AerialPerspectiveRules.Drawn(tau), 0.4300, 0.4320);
        Assert.Equal(AerialPerspectiveRules.MaxOpacity * AerialPerspectiveRules.Strength, AerialPerspectiveRules.Drawn(50.0), 9);
    }
}
