// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 750: the stranded person (or crewed part) of an accepted rescue is a row of the tracking station and of the flight's vessel list, in its own class, and can be switched to.</summary>
public class RescueTracking750Tests
{
    private static (DemoFreePlaySession Session, Contract Rescue) AcceptedRescue()
    {
        var (s, _) = ContractsSession421Tests.CareerSession();
        s.Step(1.0);
        s.Step(1.0);
        s.RefreshContractOffers();
        var rescue = s.Contracts!.Offered.First(o => o.TypeName == ContractTypes.Recovery);
        Assert.Null(s.AcceptContract(rescue.Id));
        return (s, rescue);
    }

    [Fact]
    public void An_outside_person_is_a_crew_row_in_the_station_list_under_All_and_Crew()
    {
        var (s, rescue) = AcceptedRescue();
        var index = s.StrandedVesselIndex(rescue.Id);
        Assert.True(index >= 0);
        var rows = TrackingStationModel.Rows(s.VesselList());
        var row = Assert.Single(rows, r => r.Index == index);
        Assert.Equal(TrackingClass.Crew, TrackingStationModel.ClassOf(row));
        Assert.Contains(row, TrackingStationModel.Filter(rows, TrackingFilter.All));
        Assert.Contains(row, TrackingStationModel.Filter(rows, TrackingFilter.Crew));
        Assert.Equal("crew", TrackingStationModel.TypeText(row));
        Assert.True(TrackingStationModel.Counts(rows)[(int)TrackingFilter.Crew] >= 1);
        Assert.NotNull(s.TrackingInfoFor(index));
        Assert.True(s.TryVesselInertialPosition(index, out _));
    }

    [Fact]
    public void An_outside_person_cannot_be_flown_or_recovered_until_a_vessel_of_the_player_comes_near_plan_814()
    {
        var (s, rescue) = AcceptedRescue();
        var index = s.StrandedVesselIndex(rescue.Id);
        var row = s.VesselList().Single(r => r.Index == index);
        Assert.True(row.Stranded);
        Assert.False(row.CanSwitch);
        Assert.Equal(DemoFreePlaySession.StrandedRefusal, TrackingStationRules.Fly(row));
        Assert.Equal(DemoFreePlaySession.StrandedRefusal, s.SwitchRefusal(index));
        Assert.Equal(DemoFreePlaySession.StrandedRefusal, TrackingStationRules.Recover(row, s.PadBodyId));
        Assert.Null(TrackingStationRules.Terminate(row)); // Terminate stays, as the original

        // One of the player's vessels comes near: the person is the player's now.
        s.StrandedOwnedWithinMetres = 1e12;
        var near = s.VesselList().Single(r => r.Index == index);
        Assert.False(near.Stranded);
        Assert.True(near.CanSwitch, near.SwitchRefusal);
        Assert.Null(TrackingStationRules.Fly(near));
    }

    [Fact]
    public void A_saved_and_resumed_game_still_lists_the_stranded_person_as_a_crew_row()
    {
        var (s, rescue) = AcceptedRescue();
        var person = rescue.Parameters[0].PersonName!;
        var root = Path.Combine(Path.GetTempPath(), "periapsis-750-" + Guid.NewGuid().ToString("N"));
        try
        {
            var folder = new Periapsis.Sim.Save.GameFolder(root);
            var slug = folder.CreateGame("Rescue");
            Assert.Null(FlightSavePoint.Write(folder, slug, "p750", s, "Flight", null));
            var read = FlightSavePoint.Read(folder, slug, "p750");
            var fresh = TestCraftHelper.CreateSession(bodyId: 20, bodiesConfigText: ContractsSession421Tests.BodiesText, spawnOnPad: false);
            FlightResume.Apply(fresh, read!.SfsText);
            var rows = TrackingStationModel.Rows(fresh.VesselList());
            var row = Assert.Single(rows, r => r.Name == person);
            Assert.Equal(TrackingClass.Crew, TrackingStationModel.ClassOf(row));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public void A_stranded_crewed_part_is_a_craft_row_of_its_type_and_is_listed()
    {
        var (s, _) = ContractsSession421Tests.CareerSession();
        s.TechParts = Periapsis.Data.Parts.PartCatalogue.FromText("PART\n{\n\tname = test.cabin\n\tmass = 1\n\tcost = 100\n\ttitle = Test Cabin\n\tcategory = Pods\n}\n");
        s.Step(1.0);
        var id = s.SpawnStrandedCabin("Cabin (stranded)", "test.cabin", "Test Kerman", "Home", 150_000);
        Assert.NotNull(id);
        var rows = TrackingStationModel.Rows(s.VesselList());
        var row = Assert.Single(rows, r => r.Name == "Cabin (stranded)");
        Assert.Equal(VesselKind.Craft, row.Kind);
        Assert.Equal(TrackingClass.Craft, TrackingStationModel.ClassOf(row));
        Assert.Contains(row, TrackingStationModel.Filter(rows, TrackingFilter.Craft));
    }
}
