// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.SpaceObjects;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 706: asteroids orbit the star; only the player's own vessels reach orbit and explore records, so a launch from home does not complete the star's.</summary>
public class StarRecords706Tests
{
    [Fact]
    public void An_asteroid_orbiting_the_star_is_not_a_vessel_the_milestones_see()
    {
        var (s, state) = ContractsSession421Tests.CareerSession();
        s.RepinPrimaryToPad();
        var rock = AsteroidGenerator.Generate(7, 0, s.World.UniversalTime, 10, 1.35e10);
        s.AddSpaceObject(rock);
        Assert.DoesNotContain(s.BuildContractObservations(), o => o.Body == "Star");
        s.Contracts!.Observe(s.World.UniversalTime, s.BuildContractObservations());
        Assert.DoesNotContain("Orbit:Star", state.Contracts!.Milestones);
        Assert.DoesNotContain("Flyby:Star", state.Contracts!.Milestones);
    }
}
