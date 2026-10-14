// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Small smoke: load bodies + resource def from config strings, build rails vessel, use time-to-ν.
/// </summary>
public class CatalogueIntegrationTests
{
    [Fact]
    public void Config_catalogue_and_true_anomaly_rails_smoke()
    {
        var bodyText = """
            BODY
            {
            	id = 1
            	mu = 1e14
            	radius = 6000000
            	soi = 5e11
            	parent = 0
            }
            """;
        var resText = """
            RESOURCE_DEFINITION
            {
            	name = SmokeProp
            	density = 0.0005
            }
            """;

        // Fixture meant 0.5 kg/unit; config density is tonnes/unit, so 0.0005 (plan 053).
        var cat = BodyCatalogueConfig.Parse(bodyText);
        var prop = ResourceDefinitionConfig.Parse(resText);
        var body = cat[1];

        var inv = new ResourceInventory(
            dryMassKg: 1000,
            tanks: new[] { new ResourceTank(prop, Amount: 10, MaxAmount: 10) });
        Assert.Equal(1000 + 0.5 * 10, inv.TotalMassKg, precision: 12);

        // Circular rails about catalogue body; burn timing via time-to-true-anomaly
        const double a = 7e6;
        var el = new OrbitalElements(a, 0, 0, 0, 0, MeanAnomaly: 0, Epoch: 0, BodyRefId: body.Id);
        var vessel = new RailsVessel(body.Id, el, 0);
        var positions = new Dictionary<int, Vec3> { [body.Id] = Vec3.Zero };
        var bodies = cat.ToList();

        var dtToApo = TrueAnomalyTiming.TimeToTrueAnomaly(el, body.Mu, System.Math.PI);
        var T = TwoBody.Period(body.Mu, a);
        Assert.Equal(T / 2, dtToApo, precision: 6);

        vessel = RailsPropagator.Propagate(vessel, bodies, positions, timeEnd: dtToApo, maxStep: dtToApo);
        // After half period on circular orbit, radius still a
        var r = vessel.RelativeState(body.Mu).Position.Magnitude;
        Assert.Equal(a, r, precision: 0); // within 1 m on circular rails

        // Prograde nudge using catalogue μ
        vessel = RailsPropagator.ApplyImpulsiveDeltaVLocal(
            vessel, bodies, positions, deltaVPrograde: 10, deltaVNormal: 0, deltaVRadial: 0);
        Assert.True(vessel.Elements.SemiMajorAxis > a * 0.99);
        Assert.Equal(OrbitSituation.BoundEllipse, OrbitSituationClassifier.Classify(vessel.Elements));
    }
}
