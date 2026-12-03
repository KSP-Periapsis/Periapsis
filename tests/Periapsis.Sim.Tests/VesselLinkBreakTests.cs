// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2126: a link a provider makes with a break force (<see cref="IExternalVesselLinks"/>) holds below it and breaks above it. The pair is two craft
/// in one orbit about 40 m apart (as <see cref="VesselLinkTests"/>); a rigid link at that distance carries the load of their different orbits.
/// </summary>
public class VesselLinkBreakTests
{
    private static (DemoFreePlaySession Session, string KeyA, string KeyB) Pair()
    {
        var session = TestCraftHelper.CreateSession(bodyId: 2);
        var dir = Path.Combine(TestTemp.Root, "periapsis-link2126-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "link.craft");
        File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        Assert.True(session.TrySpawnOrbitalDockingPair(craftPath, catalogue, densities));
        session.Step(0.05);
        Assert.True(session.IsNearbyVesselInPhysics(1));
        return (session, session.World.Vessels[0].Pid!, session.World.Vessels[1].Pid!);
    }

    private static int? Link(DemoFreePlaySession session, string a, string b, double breakNewtons, double rest = 30) =>
        ((IExternalVesselLinks)session).Link(a, b, TetherKind.Rigid, rest, null, null, default, default, breakNewtons);

    /// <summary>A rigid link pulling 40 m in to 30 m: the impulse that does it is its force for the tick.</summary>
    private static double PeakOfUnbreakableLink()
    {
        var (session, a, b) = Pair();
        Assert.NotNull(Link(session, a, b, double.PositiveInfinity));
        for (var i = 0; i < 10; i++)
            session.Step(0.05);
        Assert.Single(session.VesselLinks);
        return session.VesselLinks[0].PeakForceNewtons;
    }

    [Fact]
    public void RigidLink_BelowItsBreakForce_HoldsAndKeepsItsHandle()
    {
        var peak = PeakOfUnbreakableLink();
        Assert.True(peak > 0, "the link carries a load");
        var (session, a, b) = Pair();
        var handle = Link(session, a, b, peak * 10)!.Value;
        for (var i = 0; i < 10; i++)
            session.Step(0.05);
        Assert.Single(session.VesselLinks);
        Assert.True(((IExternalVesselLinks)session).IsHeld(handle));
        Assert.True(session.VesselLinks[0].PeakForceNewtons < peak * 10);
    }

    [Fact]
    public void RigidLink_AboveItsBreakForce_BreaksAndTheProviderCanSeeIt()
    {
        var peak = PeakOfUnbreakableLink();
        var (session, a, b) = Pair();
        var handle = Link(session, a, b, peak / 4)!.Value;
        for (var i = 0; i < 10; i++)
            session.Step(0.05);
        Assert.Empty(session.VesselLinks);
        var links = (IExternalVesselLinks)session;
        Assert.False(links.IsHeld(handle));
        Assert.True(links.BrokenForce(handle) > peak / 4, "it broke at a force above its break force");
    }

    [Fact]
    public void LinkWithoutABreakForce_NeverBreaks()
    {
        var (session, a, b) = Pair();
        var handle = ((IExternalVesselLinks)session).Link(a, b, TetherKind.Rigid, 30, null, null, default, default, double.PositiveInfinity)!.Value;
        for (var i = 0; i < 20; i++)
            session.Step(0.05);
        Assert.True(((IExternalVesselLinks)session).IsHeld(handle));
    }
}
