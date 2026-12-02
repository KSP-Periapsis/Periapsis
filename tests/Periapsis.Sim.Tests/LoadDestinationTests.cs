// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1511: loading the running game enters the space centre, only a quicksave or a named save resumes its flight, and a contract's stranded vessel is never the one a load makes active.</summary>
public class LoadDestinationTests
{
    [Theory]
    [InlineData(GameFolder.PersistentName)]
    [InlineData(GameFolder.Autosave2Name)]
    [InlineData(GameFolder.Autosave3Name)]
    public void The_running_games_own_save_points_enter_the_space_centre(string point)
    {
        Assert.Equal(LoadScene.SpaceCentre, LoadDestination.Decide(point, savedInSpaceCentre: false, holdsNoFlyableVessel: false));
    }

    [Theory]
    [InlineData(GameFolder.QuicksaveName)]
    [InlineData("Before the burn")]
    public void A_quicksave_and_a_named_save_resume_their_flight(string point)
    {
        Assert.Equal(LoadScene.Flight, LoadDestination.Decide(point, savedInSpaceCentre: false, holdsNoFlyableVessel: false));
    }

    [Fact]
    public void A_quicksave_written_in_the_space_centre_still_enters_the_flight_of_its_active_vessel()
    {
        Assert.Equal(LoadScene.Flight, LoadDestination.Decide(GameFolder.QuicksaveName, savedInSpaceCentre: true, holdsNoFlyableVessel: false));
    }

    [Theory]
    [InlineData(GameFolder.QuicksaveName, false, true)]
    [InlineData(GameFolder.QuicksaveName, true, true)]
    [InlineData("Before the burn", true, false)]
    [InlineData("Before the burn", false, true)]
    public void A_save_from_the_space_centre_or_with_no_flyable_vessel_enters_the_space_centre_whatever_its_name(string point, bool inCentre, bool noVessel)
    {
        Assert.Equal(LoadScene.SpaceCentre, LoadDestination.Decide(point, inCentre, noVessel));
    }

    private static (DemoFreePlaySession Session, Contract Rescue, string Text) SaveWithStrandedFirst()
    {
        var (s, _) = ContractsSession421Tests.CareerSession();
        s.Step(1.0);
        s.Step(1.0);
        s.RefreshContractOffers();
        var rescue = s.Contracts!.Offered.First(o => o.TypeName == ContractTypes.Recovery);
        Assert.Null(s.AcceptContract(rescue.Id));
        var stranded = s.StrandedVesselIndex(rescue.Id);
        Assert.True(stranded > 0);
        s.World.MoveToFront(stranded, out _); // the save lists the stranded person first, as an active-vessel index pointing at it would
        return (s, rescue, s.World.ToFlightSaveText());
    }

    [Fact]
    public void A_load_never_makes_the_stranded_person_of_an_accepted_rescue_the_active_vessel()
    {
        var (s, rescue, text) = SaveWithStrandedFirst();

        var result = FlightResume.Apply(s, text);

        Assert.False(result.HoldsNoVessel);
        var primary = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        Assert.False(s.IsContractStranded(primary));
        Assert.NotEqual(rescue.Parameters[0].PersonName, primary.Vessel.Name);
        Assert.True(s.StrandedVesselIndex(rescue.Id) > DemoFreePlaySession.PrimaryVesselIndex);
    }

    [Fact]
    public void A_save_with_only_the_stranded_person_holds_no_flyable_vessel()
    {
        var (s, rescue, _) = SaveWithStrandedFirst();
        var person = s.StrandedVesselIndex(rescue.Id);
        for (var i = s.World.Vessels.Count - 1; i >= 0; i--)
        {
            if (i != person)
                s.World.RemoveVessel(i);
        }
        var text = s.World.ToFlightSaveText();

        var result = FlightResume.Apply(s, text);

        Assert.True(result.HoldsNoVessel);
        Assert.Equal(LoadScene.SpaceCentre, LoadDestination.Decide(GameFolder.QuicksaveName, savedInSpaceCentre: false, result.HoldsNoVessel));
    }
}
