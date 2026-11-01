// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Career;
using Periapsis.Sim.Science;
using Xunit;

namespace Periapsis.Sim.Tests;

public sealed class RecoveryScienceWhereTests
{
    [Theory]
    [InlineData(ScienceSituation.FlyingLow, "Shores", "Kerbin", "Flying low over Shores")]
    [InlineData(ScienceSituation.Landed, "LaunchPad", "Kerbin", "Landed at Launch Pad")]
    [InlineData(ScienceSituation.Landed, "", "Mun", "Landed on Mun")]
    [InlineData(ScienceSituation.InSpaceLow, "", "Kerbin", "In space low over Kerbin")]
    public void WhereWords_NamesSituationAndPlace(ScienceSituation situation, string biome, string body, string expected)
    {
        Assert.Equal(expected, RecoveredScienceLine.WhereWords(situation, biome, body));
    }

    [Fact]
    public void Caption_AppendsWhere()
    {
        Assert.Equal("Crew Report — Flying low over Shores", new RecoveredScienceLine("Crew Report", 4.2, "Flying low over Shores").Caption);
        Assert.Equal("Lab science", new RecoveredScienceLine("Lab science", 1).Caption);
    }
}
