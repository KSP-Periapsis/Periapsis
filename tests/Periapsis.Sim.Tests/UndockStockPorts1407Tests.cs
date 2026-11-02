// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1407: every stock docking port gives an undock push, or the magnet pulls the halves straight back together.</summary>
[Trait("Tier", "Install")]
public sealed class UndockStockPorts1407Tests
{
    [InstallFact]
    public void EveryStockDockingPort_HasAnUndockImpulse()
    {
        var root = KspCorpus.InstallRootRequired;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var ports = catalogue.ByName.Where(kv => DockingMagnet.IsDockingPort(kv.Key)).ToList();
        Assert.NotEmpty(ports);
        foreach (var (name, def) in ports)
            Assert.True(DecouplerEjection.UndockImpulseNewtonSeconds(def) > 0, name + " has no undock impulse");
    }
}
