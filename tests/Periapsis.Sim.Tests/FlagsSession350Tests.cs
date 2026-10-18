// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 350: a flag planted from the ground carries the agency flag (or the one it is given) and a plaque, and a save keeps both.</summary>
public class FlagsSession350Tests
{
    [Fact]
    public void PlantedFlag_TakesTheAgencyFlag_AndSurvivesASave()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        Assert.Equal("Squad/Flags/default", session.AgencyFlag);
        session.AgencyFlag = "Squad/Flags/rings";
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        for (var i = 0; i < 50; i++)
            session.Step(0.02);
        Assert.Null(session.PlantFlag("First"));
        var flag = session.World.Vessels[session.VesselCount - 1];
        Assert.Equal("Squad/Flags/rings", flag.AssemblyParts![0].Flag);
        Assert.Null(flag.PlaqueText);

        // A second flag names its own flag and plaque.
        Assert.Null(session.PlantFlag("Second", "User/mine", "Hello"));
        var second = session.World.Vessels[session.VesselCount - 1];
        Assert.Equal("User/mine", second.AssemblyParts![0].Flag);
        Assert.Equal("Hello", second.PlaqueText);

        var loaded = World.World.FromFlightSave(session.World.ToFlightSaveText(), session.World.Bodies);
        Assert.Equal("Squad/Flags/rings", loaded.AgencyFlag);
        var flags = loaded.Vessels.Where(v => v.Kind == VesselKind.Flag).ToList();
        Assert.Equal(2, flags.Count);
        Assert.Equal("Squad/Flags/rings", flags[0].AssemblyParts![0].Flag);
        Assert.Equal("Hello", flags[1].PlaqueText);
    }

    [Fact]
    public void ResumeCarriesTheAgencyFlag_AndAnOlderSaveLeavesTheSessionsOwn()
    {
        var first = EvaSessionTests.CreatePodOnTheGround();
        first.AgencyFlag = "Squad/Flags/stripes";
        var text = first.World.ToFlightSaveText();

        var second = EvaSessionTests.CreatePodOnTheGround();
        Assert.Equal("Squad/Flags/default", second.AgencyFlag);
        FlightResume.Apply(second, text);
        Assert.Equal("Squad/Flags/stripes", second.AgencyFlag);

        // A save written before flags existed has no flag pair: the session keeps the flag it was given (the game's own file decides it at boot).
        var older = EvaSessionTests.CreatePodOnTheGround();
        var noFlag = string.Join("\n", text.Split('\n').Where(l => !l.StartsWith("flag = ", StringComparison.Ordinal)));
        older.AgencyFlag = "Squad/Flags/rings";
        FlightResume.Apply(older, noFlag);
        Assert.Equal("Squad/Flags/rings", older.AgencyFlag);
    }
}
