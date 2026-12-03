// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1688: the stand-in bodies carry the original's numbering whatever order the host names them in, <c>FlightGlobals.Bodies[i]</c> is body i, and a
/// body outside the stock system (an added planet pack's) comes after the stock ones; the star keeps the rotation it is given.
/// </summary>
[Collection("NativeWorld")]
public sealed class BodyNumberingTests : IDisposable
{
    public void Dispose() => ExternalModules.Provider = null;

    private static ExternalBody B(string name, string? parent, double rot = 0) =>
        new(name, parent, 100000, 1e12, rot, false, 0, parent is null ? 0 : 1e9, 0, 0, 0, 0, 0, 0, (0, 0, 0));

    [Fact]
    public void Stand_in_bodies_follow_the_original_numbering_and_added_bodies_follow_the_stock_ones()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "periapsis-1688-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "GameData"));
        if (StockInstall.Root is null)
            return;
        var p = new NativeModuleProvider(root, Array.Empty<string>()) { StockDataInstallRoot = StockInstall.Root };
        // The sim's order: the star, then planets with their moons, an added pack's planet in the middle.
        var given = new List<ExternalBody> { B("Sun", null, 432000) };
        foreach (var n in new[] { "Moho", "Eve", "Gilly", "Kerbin", "Mun", "Minmus", "Duna", "Ike", "Dres", "Jool", "Laythe", "Vall", "Tylo", "Bop", "Pol", "Sarnus", "Eeloo", "Hale" })
            given.Add(B(n, "Sun"));
        given[4] = given[4] with { Home = true };
        p.SupplySceneBodies(given);

        var bodies = FlightGlobals.Bodies;
        Assert.Equal(19, bodies.Count);
        for (var i = 0; i < bodies.Count; i++)
            Assert.Equal(i, bodies[i].flightGlobalsIndex);
        Assert.Equal("Sun", bodies[0].bodyName);
        Assert.Equal("Kerbin", bodies[1].bodyName);
        Assert.Equal("Minmus", bodies[3].bodyName);
        Assert.Equal("Gilly", bodies[13].bodyName);
        Assert.Equal("Eeloo", bodies[16].bodyName);
        Assert.Equal("Sarnus", bodies[17].bodyName); // named before Eeloo, numbered after every stock body
        Assert.Equal("Hale", bodies[18].bodyName);
        Assert.True(bodies[0].rotates);
        Assert.InRange(bodies[0].rotationPeriod, 432000 - 1e-6, 432000 + 1e-6);
    }
}
