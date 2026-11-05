// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Science;
using Periapsis.Data.Tests;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1488: a station or base contract is offered only when the unlocked parts can meet every requirement it states.</summary>
public class ContractCapabilityGatingTests
{
    private readonly ITestOutputHelper _out;

    public ContractCapabilityGatingTests(ITestOutputHelper output) => _out = output;

    private static int StationsOffered(ContractWorldInfo world)
    {
        var catalogue = Periapsis.Data.Contracts.ContractsCatalogue.FromText(ContractFixture426.CatalogueText, "");
        var generator = new ContractGenerator(new ContractTuning(catalogue) { DaySeconds = 100.0 });
        var book = new ContractBook();
        book.Milestones.AddRange(new[] { "Launch", "Space", "Orbit:Home" });
        var made = 0;
        for (var salt = 0; salt < 200; salt++)
        {
            if (generator.TryMake(book, world, ContractTypes.Station, new ContractRandom(7, 1, salt), 0.0, 0.5) is { Parameters: { Count: > 0 } p } && p[0].ExpandKey is null)
                made++;
        }
        return made;
    }

    [Fact]
    public void A_station_is_offered_only_when_an_unlocked_part_has_a_seat_and_every_capability_it_asks_for_exists()
    {
        var world = new ContractFixture426().BuildWorld();
        Assert.True(StationsOffered(world) > 0);
        Assert.Equal(0, StationsOffered(world with { HasUnlockedCrewSeat = () => false }));
        // Every capability locked: nothing that asks for one is offered.
        var none = StationsOffered(world with { HasUnlockedCapability = _ => false });
        var all = StationsOffered(world with { HasUnlockedCapability = _ => true });
        Assert.True(none < all || all == 0);
    }

    [Fact]
    public void A_part_lent_for_a_test_contract_is_not_an_unlocked_part()
    {
        var tree = TechTreeCatalogue.FromText("TechTree\n{\nRDNode { id = start\n title = Start\n cost = 0\n pos = 0,0,0 }\nRDNode { id = a\n title = Alpha\n cost = 5\n anyToUnlock = False\n pos = 1,0,0\n Parent { parentID = start } }\n}\n");
        var state = TechState.NewGame(tree);
        var parts = PartCatalogue.FromText("PART { name = solar\n TechRequired = a\n title = Solar }\n");
        var lent = true;
        var availability = new PartAvailability(() => tree, () => state, () => true) { ContractProvides = name => lent && name == "solar" };
        var part = parts.ByName["solar"];
        Assert.True(availability.IsAvailable(part)); // the part can be built into a test craft
        Assert.False(availability.IsUnlocked(part)); // but no station is offered because of it
        lent = false;
        Assert.False(availability.IsAvailable(part));
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Install_a_new_career_starts_with_no_power_part_unlocked()
    {
        var root = KspCorpus.InstallRootRequired;
        var tree = TechTreeCatalogue.FromInstall(root);
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var state = TechState.NewGame(tree);
        var availability = new PartAvailability(() => tree, () => state, () => true);
        var power = new List<string>();
        foreach (var part in catalogue.Parts)
        {
            if (part.HiddenFromCatalogue || !availability.IsAvailable(part))
                continue;
            var caps = ContractModules.CapabilitiesOf(part).ToList();
            if (caps.Contains(ContractCapabilities.Power))
                power.Add(part.Name + " [" + part.TechRequired + "]");
        }
        _out.WriteLine(string.Join("\n", power));
        Assert.Empty(power);
    }
}
