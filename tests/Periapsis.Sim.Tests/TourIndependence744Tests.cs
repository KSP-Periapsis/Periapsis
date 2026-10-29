// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;
using Xunit;
using static Periapsis.Sim.Tests.ContractFixture426;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 744: each tourist's visits and trip home complete on their own, on any flight, whoever else is aboard and whichever contract they belong to.</summary>
public class TourIndependence744Tests
{
    private static readonly string[] Reached = { "Launch", "Space", "Orbit:Home" };

    private static Contract Make(ContractFixture426 f, int seed, ContractPrestige prestige)
    {
        var book = f.State.Contracts!;
        for (var salt = 0; salt < 600; salt++)
        {
            var made = f.Engine.Generator.TryMake(book, f.BuildWorld(), ContractTypes.Tour, new ContractRandom(seed, 1, salt), f.Ut, 0.5);
            if (made is null || made.Prestige != prestige || made.Parameters.All(p => p.Goal != SituationGoal.Orbit))
                continue;
            made.Id = book.NextId++;
            book.Contracts.Add(made);
            return made;
        }
        throw new InvalidOperationException("no orbit tour");
    }

    [Fact]
    public void Three_tourists_of_three_contracts_on_one_craft_in_orbit_all_have_their_orbit_goal_ticked()
    {
        var f = new ContractFixture426(7).WithProgress(Reached);
        var contracts = Enumerable.Range(0, 3).Select(i => f.Accept(Make(f, 100 + i * 31, ContractPrestige.Trivial))).ToList();
        var people = contracts.Select(c => c.Parameters[0].People.Single()).ToList();
        Assert.Equal(3, people.Distinct().Count());
        f.Engine.Observe(f.Ut, new[] { Obs("Tour", "Home", ContractSituation.Orbiting, 200_000, crew: people) });
        foreach (var c in contracts)
            Assert.All(c.Parameters.Where(p => p.Kind == ParameterKind.ReachSituation && p.Goal == SituationGoal.Orbit), p => Assert.Equal(ParameterState.Complete, p.State));
    }

    [Fact]
    public void One_contract_with_two_tourists_flown_on_two_separate_flights_completes()
    {
        var f = new ContractFixture426(7).WithProgress(Reached);
        var c = f.Accept(Make(f, 5, ContractPrestige.Significant));
        var people = c.Parameters.SelectMany(p => p.People).Distinct().ToList();
        Assert.Equal(2, people.Count);
        var orbitGoals = c.Parameters.Where(p => p.Kind == ParameterKind.ReachSituation).ToList();
        Assert.Equal(2 * orbitGoals.Count / 2, orbitGoals.Count);
        // First flight: only the first tourist, to the place and home again.
        var place = orbitGoals[0];
        var situation = place.Goal == SituationGoal.Orbit ? ContractSituation.Orbiting : ContractSituation.SubOrbital;
        f.Engine.Observe(f.Ut, new[] { Obs("One", place.Body!, situation, 200_000, crew: new[] { people[0] }) });
        f.Engine.OnRecovered(new[] { people[0] }, "One", f.Ut);
        Assert.Equal(ContractState.Active, c.State);
        // Second flight, later: the other one.
        f.Engine.Observe(f.Ut + 5000, new[] { Obs("Two", place.Body!, situation, 200_000, crew: new[] { people[1] }) });
        f.Engine.OnRecovered(new[] { people[1] }, "Two", f.Ut + 5000);
        Assert.Equal(ContractState.Completed, c.State);
    }
}
