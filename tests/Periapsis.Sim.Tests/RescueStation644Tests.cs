// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 644: an accepted rescue names its stranded vessel for the tracking station and the map; an offer has none.</summary>
public class RescueStation644Tests
{
    private static (DemoFreePlaySession Session, Contract Rescue) AcceptedRescue()
    {
        var (s, _) = ContractsSession421Tests.CareerSession();
        s.Step(1.0);
        s.Step(1.0); // the orbit milestone opens rescues
        s.RefreshContractOffers();
        var rescue = s.Contracts!.Offered.First(o => o.TypeName == ContractTypes.Recovery);
        Assert.Null(s.AcceptContract(rescue.Id));
        return (s, rescue);
    }

    [Fact]
    public void An_accepted_rescue_names_the_vessel_of_its_stranded_person()
    {
        var (s, rescue) = AcceptedRescue();
        var index = s.StrandedVesselIndex(rescue.Id);
        Assert.True(index >= 0);
        Assert.NotEqual(DemoFreePlaySession.PrimaryVesselIndex, index);
        Assert.Equal(rescue.Parameters[0].PersonName, s.World.Vessels[index].Vessel.Name);
        Assert.Equal(Periapsis.Sim.World.VesselKind.Eva, s.World.Vessels[index].Kind);
    }

    [Fact]
    public void An_offered_rescue_and_a_finished_one_have_no_stranded_vessel()
    {
        var (s, _) = ContractsSession421Tests.CareerSession();
        s.Step(1.0);
        s.Step(1.0);
        s.RefreshContractOffers();
        var offered = s.Contracts!.Offered.First(o => o.TypeName == ContractTypes.Recovery);
        Assert.Equal(-1, s.StrandedVesselIndex(offered.Id));
        Assert.False(MissionControlModel.HasWaypoints(offered)); // "View in tracking station" waits for the acceptance
        Assert.Equal(-1, s.StrandedVesselIndex(9999));
        Assert.Null(s.AcceptContract(offered.Id));
        Assert.True(MissionControlModel.HasWaypoints(offered));
        Assert.Null(s.CancelContract(offered.Id));
        Assert.Equal(-1, s.StrandedVesselIndex(offered.Id));
    }

    [Fact]
    public void A_launch_keeps_the_person_of_a_rescue_accepted_before_it_and_every_other_vessel()
    {
        var (s, rescue) = AcceptedRescue();
        var person = rescue.Parameters[0].PersonName!;
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-644-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "launch.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        Assert.True(s.SpawnStrandedPerson("Somebody Else", "Home", 150_000)); // no contract of the game's: it goes with the old flight

        Assert.True(s.TrySpawnCraftOnPad(craftPath, catalogue, densities));

        // Plan 792: a launch adds a craft and removes nobody (before, only the rescue's person was put back and the rest of the world was cleared).
        Assert.Contains(s.World.Vessels, v => v.Vessel.Name == "Somebody Else");
        var index = s.StrandedVesselIndex(rescue.Id);
        Assert.True(index > DemoFreePlaySession.PrimaryVesselIndex);
        Assert.Equal(person, s.World.Vessels[index].Vessel.Name);
        Assert.NotEqual(person, s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name);
    }

    [Fact]
    public void The_stranded_person_is_a_vessel_the_map_can_target()
    {
        var (s, rescue) = AcceptedRescue();
        var index = s.StrandedVesselIndex(rescue.Id);
        Assert.True(s.TryVesselInertialPosition(index, out _));
        Assert.Null(s.SetTarget(index));
        Assert.Equal(index, s.TargetVesselIndex);
    }
}
