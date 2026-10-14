// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Headless;

namespace Periapsis.Sim.Tests;

public class SessionStatusTests
{
    const string TestBodies = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    [Fact]
    public void Orbit_status_contains_required_keys()
    {
        var session = HeadlessSession.Create(bodiesConfigText: TestBodies, preferDemoCraft: true, altitudeAboveSurface: 200_000);
        var block = session.FormatStatusBlock();
        Assert.StartsWith("status:", block);
        Assert.Contains("ut=", block);
        Assert.Contains("vessels=1", block);
        Assert.Contains("mode=Rails", block);
        Assert.Contains("body=2", block);
        Assert.Contains("sit=", block);
        Assert.Contains("sma=", block);
        Assert.Contains("mass=", block);
        Assert.DoesNotContain("mission", block, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("objective", block, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("complete", block, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void After_decouple_status_shows_two_vessels()
    {
        var session = HeadlessSession.Create(bodiesConfigText: TestBodies, preferDemoCraft: true, decoupleAt: 0);
        session.Step(1.0);
        Assert.True(session.DecoupleSucceeded);
        var block = session.FormatStatusBlock();
        Assert.Contains("vessels=2", block);
    }

    [Fact]
    public void Surface_status_shows_landed()
    {
        var session = HeadlessSession.Create(bodiesConfigText: TestBodies, preferDemoCraft: true, surfaceSpawn: true);
        var block = session.FormatStatusBlock();
        Assert.Contains("sit=Landed", block);
        Assert.Contains("ut=", block);
        Assert.Contains("vessels=1", block);
    }

    [Fact]
    public void Status_non_empty_after_steps()
    {
        var session = HeadlessSession.Create(bodiesConfigText: TestBodies, preferDemoCraft: true);
        session.Step(1.0);
        session.Step(1.0);
        var block = session.FormatStatusBlock();
        Assert.False(string.IsNullOrWhiteSpace(block));
        Assert.Contains("ut=2", block);
    }
}
