// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Data.Config;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.SpaceObjects;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1384 (docs/41 section 10): the owner's "undisturbed" rule for space objects: untouched until grabbed, disturbed for good after, saved as a flag, and what a contract counts.</summary>
public class AsteroidDisturbedTests
{
    private const int BodyId = 1;

    private static AsteroidState Fresh() =>
        AsteroidGenerator.GenerateAt(1384, 1, 0.0, OrbitalElements.FromSaveDegrees(7_000_000, 0.01, 0, 0, 0, 0, 0, BodyId), 2);

    private static AsteroidState RoundTrip(AsteroidState s)
    {
        var text = ConfigWriter.WriteToString(new ConfigFile(new[] { s.Node }));
        var parsed = ConfigParser.Parse(text);
        Assert.True(AsteroidState.TryFromNode(System.Linq.Enumerable.First(parsed.File!.Nodes), out var back));
        return back!;
    }

    [Fact]
    public void An_untouched_rock_is_undisturbed_and_stays_so_through_a_save()
    {
        var rock = Fresh();
        Assert.False(rock.IsDisturbed);
        Assert.False(RoundTrip(rock).IsDisturbed);
        Assert.False(rock.WithDiscovery(SpaceObjectRules.StateTracked, 5.0).IsDisturbed); // tracking is not a disturbance
    }

    [Fact]
    public void A_grab_disturbs_the_rock_and_the_release_gives_back_a_disturbed_one_that_a_save_keeps()
    {
        var rock = Fresh();
        var held = HeldAsteroid.Hold(rock, 10.0);
        Assert.True(held.WasUndisturbed);

        var released = HeldAsteroid.ToAsteroid(held, rock.Orbit);
        Assert.True(released.IsDisturbed);
        Assert.True(RoundTrip(released).IsDisturbed);

        // Grabbing it again: it was disturbed when taken.
        Assert.False(HeldAsteroid.Hold(released, 20.0).WasUndisturbed);
    }

    [Fact]
    public void A_drilled_rock_is_a_held_rock_so_it_comes_back_disturbed()
    {
        var held = HeldAsteroid.Hold(Fresh(), 10.0);
        var part = HeldAsteroid.PartFor(held);
        var drilled = HeldAsteroid.WithMassTonnes(part, held.CurrentMassTonnes - 0.5);
        Assert.True(HeldAsteroid.TryRead(drilled, out var back));
        Assert.True(HeldAsteroid.ToAsteroid(back, Fresh().Orbit).IsDisturbed);
    }

    [Fact]
    public void The_grab_state_survives_the_part_save()
    {
        var disturbedBefore = HeldAsteroid.Hold(Fresh().WithDisturbed(), 10.0);
        Assert.True(HeldAsteroid.TryRead(HeldAsteroid.PartFor(disturbedBefore), out var a));
        Assert.False(a.WasUndisturbed);
        Assert.True(HeldAsteroid.TryRead(HeldAsteroid.PartFor(HeldAsteroid.Hold(Fresh(), 10.0)), out var b));
        Assert.True(b.WasUndisturbed);
    }

    [Fact]
    public void A_contract_counts_a_rock_that_was_undisturbed_when_grabbed_and_refuses_a_disturbed_one()
    {
        var wanted = 2;
        var p = new ContractParameter { Kind = ParameterKind.DeliverAsteroid, RockClass = wanted, Goal = SituationGoal.Orbit, Body = "Home" };
        VesselObservation Holding(AsteroidState rock) =>
            ContractFixture426.Obs("Tug", "Home", ContractSituation.Orbiting, 100_000, capabilities: new[] { ContractCapabilities.Asteroid })
                with { HeldRockClasses = HeldAsteroid.UndisturbedRockClasses(new List<CraftAssemblyPart> { HeldAsteroid.PartFor(HeldAsteroid.Hold(rock, 1.0)) }) };

        Assert.True(ContractEngine.DeliverMet(p, Holding(Fresh())));
        Assert.False(ContractEngine.DeliverMet(p, Holding(Fresh().WithDisturbed())));
    }
}
