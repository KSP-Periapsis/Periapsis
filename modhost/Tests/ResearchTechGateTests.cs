// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2055: the mods' tech queries (<c>ResearchAndDevelopment.GetTechnologyState</c>, which TweakScale asks for each scale step, and <c>PartTechAvailable</c>)
/// answer from the career's researched nodes the head hands over. A sandbox hands over none, so every node is available there.
/// </summary>
[Collection("NativeWorld")]
public sealed class ResearchTechGateTests
{
    [Fact]
    public void With_no_tech_gate_every_technology_is_available()
    {
        ResearchAndDevelopment.PeriapsisSetResearched(null);
        Assert.Equal(RDTech.State.Available, ResearchAndDevelopment.GetTechnologyState("basicScience"));
        Assert.True(ResearchAndDevelopment.PartTechAvailable(new AvailablePart { TechRequired = "electrics" }));
    }

    [Fact]
    public void In_a_career_only_the_researched_technologies_are_available()
    {
        try
        {
            ResearchAndDevelopment.PeriapsisSetResearched(new[] { "start" });
            Assert.Equal(RDTech.State.Available, ResearchAndDevelopment.GetTechnologyState("start"));
            Assert.Equal(RDTech.State.Unavailable, ResearchAndDevelopment.GetTechnologyState("basicScience"));
            Assert.True(ResearchAndDevelopment.PartTechAvailable(new AvailablePart { TechRequired = "start" }));
            Assert.False(ResearchAndDevelopment.PartTechAvailable(new AvailablePart { TechRequired = "electrics" }));
            Assert.True(ResearchAndDevelopment.PartTechAvailable(new AvailablePart { TechRequired = "" }));
        }
        finally
        {
            ResearchAndDevelopment.PeriapsisSetResearched(null);
        }
    }
}
