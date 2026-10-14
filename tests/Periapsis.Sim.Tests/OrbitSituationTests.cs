// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

public class OrbitSituationTests
{
    [Fact]
    public void Bound_ellipse_from_elements()
    {
        var el = new OrbitalElements(7e6, 0.1, 0, 0, 0, 0, 0, 1);
        Assert.Equal(OrbitSituation.BoundEllipse, OrbitSituationClassifier.Classify(el));
    }

    [Fact]
    public void Escaping_from_hyperbolic_elements()
    {
        var el = new OrbitalElements(-2e7, 1.5, 0, 0, 0, 0, 0, 1);
        Assert.Equal(OrbitSituation.Escaping, OrbitSituationClassifier.Classify(el));
    }

    [Fact]
    public void Escaping_when_e_at_least_one()
    {
        var el = new OrbitalElements(1e7, 1.0, 0, 0, 0, 0, 0, 1);
        Assert.Equal(OrbitSituation.Escaping, OrbitSituationClassifier.Classify(el));
    }

    [Fact]
    public void Circular_is_bound()
    {
        var el = new OrbitalElements(8e6, 0, 0, 0, 0, 0, 0, 1);
        Assert.Equal(OrbitSituation.BoundEllipse, OrbitSituationClassifier.Classify(el));
    }

    [Fact]
    public void Classify_from_state_energy()
    {
        const double mu = 1e14;
        // Circular-ish bound
        var r = new Vec3(2e7, 0, 0);
        var vCirc = System.Math.Sqrt(mu / r.Magnitude);
        var bound = new StateVector(r, new Vec3(0, vCirc, 0));
        Assert.Equal(OrbitSituation.BoundEllipse, OrbitSituationClassifier.Classify(mu, bound));

        var escape = new StateVector(r, new Vec3(0, vCirc * 2, 0));
        Assert.Equal(OrbitSituation.Escaping, OrbitSituationClassifier.Classify(mu, escape));
    }
}
