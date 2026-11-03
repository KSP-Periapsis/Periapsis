// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Sim.Crew;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>The suit a person's save entry names (plan 1454): the in-cockpit figure is the slim-suit rig only when it says <c>Slim</c>.</summary>
public class CrewSuitTests
{
    private static CrewMember Read(params string[] extraPairs)
    {
        var kids = new List<ConfigElement>
        {
            new ConfigPair("name", "Test Kerman"), new ConfigPair("gender", "Female"), new ConfigPair("type", "Crew"), new ConfigPair("trait", "Pilot"), new ConfigPair("state", "Available"),
        };
        for (var i = 0; i + 1 < extraPairs.Length; i += 2)
            kids.Add(new ConfigPair(extraPairs[i], extraPairs[i + 1]));
        var roster = CrewRosterConfig.Read(new ConfigNode(CrewRosterConfig.RosterNode, new List<ConfigElement> { new ConfigNode(CrewRosterConfig.EntryNode, kids) }));
        return roster.Find("Test Kerman")!;
    }

    [Fact]
    public void No_suit_pair_and_Default_are_not_slim()
    {
        Assert.Equal("Default", Read().SuitName);
        Assert.False(Read().IsSlimSuit);
        Assert.False(Read("suit", "Default").IsSlimSuit);
    }

    [Fact]
    public void Slim_is_slim_and_survives_a_round_trip()
    {
        var member = Read("suit", "Slim");
        Assert.True(member.IsSlimSuit);
        var back = CrewRosterConfig.Read(CrewRosterConfig.Write(new CrewRoster(new[] { member }))).Find("Test Kerman")!;
        Assert.True(back.IsSlimSuit);
    }
}
