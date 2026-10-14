// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class PreviewManoeuvreTests
{
    private const int ParentId = 1;
    private const double Mu = 1e14;
    private static readonly BodyRecord Parent = new(ParentId, Mu, 5e9, ParentId: null);
    private static readonly BodyRecord[] Catalogue = [Parent];
    private static readonly Dictionary<int, Vec3> BodyPositions = new() { [ParentId] = Vec3.Zero };

    [Fact]
    public void Preview_does_not_mutate_input_vessel_fields()
    {
        var el = new OrbitalElements(2e7, 0.01, 0.1, 0.2, 0.3, 0.4, Epoch: 0, BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, universalTime: 10, name: "probe");
        var node = new ManoeuvreNode(10 + 1000, DeltaVPrograde: 50, 0, 0);

        var snapshotEl = vessel.Elements;
        var snapshotUt = vessel.UniversalTime;
        var snapshotId = vessel.DominantBodyId;
        var snapshotName = vessel.Name;

        _ = RailsPropagator.PreviewManoeuvre(vessel, Catalogue, BodyPositions, node, maxStep: 100);

        Assert.Equal(snapshotUt, vessel.UniversalTime);
        Assert.Equal(snapshotId, vessel.DominantBodyId);
        Assert.Equal(snapshotName, vessel.Name);
        Assert.Equal(snapshotEl.SemiMajorAxis, vessel.Elements.SemiMajorAxis);
        Assert.Equal(snapshotEl.Eccentricity, vessel.Elements.Eccentricity);
        Assert.Equal(snapshotEl.MeanAnomaly, vessel.Elements.MeanAnomaly);
        Assert.Equal(snapshotEl.Epoch, vessel.Elements.Epoch);
    }

    [Fact]
    public void Preview_matches_execute_result()
    {
        var el = new OrbitalElements(2e7, 0, 0, 0, 0, 0, 0, ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);
        var T = TwoBody.Period(Mu, 2e7);
        var node = new ManoeuvreNode(T / 8, DeltaVPrograde: 120, 0, 0);

        var previewed = RailsPropagator.PreviewManoeuvre(vessel, Catalogue, BodyPositions, node, T / 50);
        var executed = RailsPropagator.ExecuteManoeuvre(vessel, Catalogue, BodyPositions, node, T / 50);

        Assert.Equal(executed.UniversalTime, previewed.UniversalTime, precision: 9);
        Assert.Equal(executed.DominantBodyId, previewed.DominantBodyId);
        Assert.Equal(executed.Elements.SemiMajorAxis, previewed.Elements.SemiMajorAxis, precision: 3);
        Assert.Equal(executed.Elements.Eccentricity, previewed.Elements.Eccentricity, precision: 9);
        Assert.Equal(executed.Elements.Inclination, previewed.Elements.Inclination, precision: 9);
        Assert.Equal(executed.Elements.MeanAnomaly, previewed.Elements.MeanAnomaly, precision: 9);
    }
}
