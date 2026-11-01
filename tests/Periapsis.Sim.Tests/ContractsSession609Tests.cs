// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 609: the session's side of a stranded part: it is put in orbit or on the ground, is a craft the player can recover or lose, and the contract follows it.</summary>
public class ContractsSession609Tests
{
    private const string PartsText = """
        PART
        {
            name = test.pod
            mass = 0.8
            cost = 1000
            title = Test Pod
            category = Pods
        }
        PART
        {
            name = test.claw
            mass = 0.01
            cost = 500
            title = Test Claw
            category = Utility
            MODULE
            {
                name = ModuleGrappleNode
            }
        }
        """;

    private static DemoFreePlaySession Session(int seed)
    {
        var s = TestCraftHelper.CreateSession(bodyId: 20, bodiesConfigText: ContractsSession421Tests.BodiesText);
        s.GameMode = GameModeRules.Career;
        s.Difficulty = DifficultyPresets.ForMode(GameModeRules.Career);
        s.ContractCatalogue = ContractsCatalogue.FromText(ContractFixture.CatalogueText, ContractFixture.AgentsText);
        s.TechParts = PartCatalogue.FromText(PartsText);
        var state = new CareerState { Funds = 50_000 };
        s.Funds = new FundsAccount(state, () => s.Difficulty);
        s.BindContracts(state, seed, null);
        s.Contracts!.Tuning.OfferTarget = 40;
        s.Step(1.0);
        s.Step(1.0); // the orbit milestone
        return s;
    }

    private static (DemoFreePlaySession Session, Contract Offer) Find(Func<Contract, bool> wanted)
    {
        for (var seed = 1; seed <= 200; seed++)
        {
            var s = Session(seed);
            s.RefreshContractOffers();
            if (s.Contracts!.Offered.FirstOrDefault(c => c.TypeName == ContractTypes.Recovery && wanted(c)) is { } offer)
                return (s, offer);
        }
        throw new InvalidOperationException("no seed offered the wanted recovery");
    }

    private static int IndexOf(DemoFreePlaySession s, string name)
    {
        for (var i = 0; i < s.World.Vessels.Count; i++)
        {
            if (s.World.Vessels[i].Vessel.Name == name)
                return i;
        }
        return -1;
    }

    [Fact]
    public void A_stranded_part_is_put_in_orbit_as_a_craft_that_can_be_taken_away_again()
    {
        var (s, _) = (Session(5), 0);
        var before = s.World.Vessels.Count;
        var id = s.SpawnStrandedPart("Test Pod (stranded)", "test.pod", "Home", 150_000, null, null);
        Assert.NotNull(id);
        Assert.Equal(before + 1, s.World.Vessels.Count);
        var seen = s.BuildContractObservations().Single(o => o.Name == "Test Pod (stranded)");
        Assert.Equal(ContractSituation.Orbiting, seen.Situation);
        Assert.InRange(seen.AltitudeMetres, 149_000, 151_000);
        Assert.Contains(seen.Parts, p => p.Id == id);
        Assert.Null(s.SpawnStrandedPart("X", "test.pod", "Nowhere", 1000, null, null));
        Assert.Null(s.SpawnStrandedPart("X", "no.such.part", "Home", 1000, null, null));
        s.RemoveStrandedPart(id!);
        Assert.Equal(before, s.World.Vessels.Count);
    }

    [Fact]
    public void A_stranded_part_on_the_ground_reads_as_landed_and_recovering_it_completes_the_contract()
    {
        var (s, offer) = Find(c => c.Parameters.Count == 1 && c.Parameters[0] is { Kind: ParameterKind.RecoverPart, TestSituation: ContractSituation.Landed });
        var vessels = s.World.Vessels.Count;
        Assert.Null(s.AcceptContract(offer.Id));
        Assert.Equal(vessels + 1, s.World.Vessels.Count);
        var index = IndexOf(s, offer.SpawnedPartVessel!);
        Assert.True(index > 0);
        Assert.Equal(ContractSituation.Landed, s.BuildContractObservations().Single(o => o.Name == offer.SpawnedPartVessel).Situation);
        // Plan 814: it is not the player's until a vessel of the player's comes near, so the station refuses its recovery first.
        Assert.NotNull(s.RemoveVessel(index, VesselRemoval.Recover));
        s.StrandedOwnedWithinMetres = 1e12; // the flown craft is within reach
        Assert.Null(s.RemoveVessel(index, VesselRemoval.Recover));
        Assert.Equal(ContractState.Completed, offer.State);
    }

    [Fact]
    public void A_stranded_part_in_orbit_that_is_thrown_away_fails_the_contract_and_a_cancel_removes_the_craft()
    {
        var (s, offer) = Find(c => c.Parameters.Count == 1 && c.Parameters[0] is { Kind: ParameterKind.RecoverPart, TestSituation: ContractSituation.Orbiting });
        var vessels = s.World.Vessels.Count;
        Assert.Null(s.AcceptContract(offer.Id));
        Assert.Equal(vessels + 1, s.World.Vessels.Count);
        Assert.NotNull(s.RemoveVessel(IndexOf(s, offer.SpawnedPartVessel!), VesselRemoval.Recover)); // an orbiting craft cannot be recovered where it is
        Assert.Null(s.RemoveVessel(IndexOf(s, offer.SpawnedPartVessel!), VesselRemoval.Terminate));
        Assert.Equal(ContractState.Failed, offer.State);

        var (s2, offer2) = Find(c => c.Parameters.Count == 1 && c.Parameters[0] is { Kind: ParameterKind.RecoverPart, TestSituation: ContractSituation.Orbiting });
        var count = s2.World.Vessels.Count;
        Assert.Null(s2.AcceptContract(offer2.Id));
        Assert.Null(s2.CancelContract(offer2.Id));
        Assert.Equal(count, s2.World.Vessels.Count);
    }

    [Fact]
    public void A_compound_recovery_places_a_person_and_a_part_in_orbit()
    {
        var (s, offer) = Find(c => c.Parameters.Count == 2 && c.Parameters.Any(p => p.Kind == ParameterKind.RecoverPart));
        var vessels = s.World.Vessels.Count;
        Assert.Null(s.AcceptContract(offer.Id));
        Assert.Equal(vessels + 2, s.World.Vessels.Count);
        Assert.NotNull(offer.SpawnedPartId);
        Assert.NotNull(offer.SpawnedPerson);
    }
}
