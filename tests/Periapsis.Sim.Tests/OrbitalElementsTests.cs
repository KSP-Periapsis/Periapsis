// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

public class OrbitalElementsTests
{
    [Fact]
    public void Save_boundary_degrees_for_INC_LPE_LAN_radians_for_MNA()
    {
        var el = OrbitalElements.FromSaveDegrees(
            smaMetres: 7e6,
            eccentricity: 0.1,
            inclinationDegrees: 28.5,
            argumentOfPeriapsisDegrees: 90.0,
            lanDegrees: 45.0,
            meanAnomalyRadians: 1.234,
            epochSeconds: 1000,
            bodyRefId: 1);

        Assert.Equal(7e6, el.SemiMajorAxis);
        Assert.Equal(0.1, el.Eccentricity);
        Assert.Equal(28.5, el.InclinationDegrees, precision: 10);
        Assert.Equal(90.0, el.ArgumentOfPeriapsisDegrees, precision: 10);
        Assert.Equal(45.0, el.LongitudeOfAscendingNodeDegrees, precision: 10);
        Assert.Equal(1.234, el.MeanAnomaly, precision: 12);
        Assert.Equal(1000, el.Epoch);
        Assert.Equal(1, el.BodyRefId);

        var back = el.ToSaveDegrees();
        Assert.Equal(28.5, back.IncDeg, precision: 10);
        Assert.Equal(90.0, back.AopDeg, precision: 10);
        Assert.Equal(45.0, back.LanDeg, precision: 10);
        Assert.Equal(1.234, back.MnaRad, precision: 12);
    }
}
