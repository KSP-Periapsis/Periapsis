// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Save;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class FlightSaveTests
{
    private const double Mu = 1e14;
    private static readonly BodyRecord Body = new(1, Mu, 1e12, null);

    [Fact]
    public void Single_vessel_orbit_and_part_name()
    {
        var text = """
            VESSEL
            {
            	name = Probe
            	sit = ORBITING
            	ORBIT
            	{
            		SMA = 7000000
            		ECC = 0
            		INC = 0
            		LPE = 0
            		LAN = 0
            		MNA = 0
            		EPH = 100
            		REF = 1
            	}
            	PART
            	{
            		name = probeCore
            		uid = 1
            	}
            }
            """;

        var vessels = FlightSave.FindVessels(text);
        Assert.Single(vessels);
        var v = vessels[0];
        Assert.Equal("Probe", v.Name);
        Assert.Equal("ORBITING", v.Sit);
        Assert.Equal(7_000_000, v.Orbit.SemiMajorAxis, precision: 6);
        Assert.Equal(100, v.Orbit.Epoch, precision: 6);
        Assert.Equal(1, v.Orbit.BodyRefId);
        Assert.Equal(new[] { "probeCore" }, v.PartNames);
    }

    [Fact]
    public void Two_vessels_under_flightstate()
    {
        var text = """
            FLIGHTSTATE
            {
            	VESSEL
            	{
            		name = A
            		ORBIT
            		{
            			SMA = 6500000
            			ECC = 0
            			INC = 0
            			LPE = 0
            			LAN = 0
            			MNA = 0
            			EPH = 0
            			REF = 1
            		}
            	}
            	VESSEL
            	{
            		name = B
            		ORBIT
            		{
            			SMA = 8000000
            			ECC = 0.01
            			INC = 5
            			LPE = 0
            			LAN = 0
            			MNA = 1
            			EPH = 0
            			REF = 1
            		}
            	}
            }
            """;

        var vessels = FlightSave.FindVessels(text);
        Assert.Equal(2, vessels.Count);
        Assert.Equal("A", vessels[0].Name);
        Assert.Equal("B", vessels[1].Name);
    }

    [Fact]
    public void Missing_orbit_skips_vessel()
    {
        var text = """
            VESSEL
            {
            	name = NoOrbit
            	PART
            	{
            		name = x
            	}
            }
            VESSEL
            {
            	name = HasOrbit
            	ORBIT
            	{
            		SMA = 7000000
            		ECC = 0
            		INC = 0
            		LPE = 0
            		LAN = 0
            		MNA = 0
            		EPH = 0
            		REF = 1
            	}
            }
            """;

        var vessels = FlightSave.FindVessels(text);
        Assert.Single(vessels);
        Assert.Equal("HasOrbit", vessels[0].Name);
    }

    [Fact]
    public void Orbit_round_trip_via_snapshot()
    {
        var text = """
            VESSEL
            {
            	name = RT
            	ORBIT
            	{
            		SMA = 7200000
            		ECC = 0.05
            		INC = 28.5
            		LPE = 90
            		LAN = 45
            		MNA = 1.2
            		EPH = 50
            		REF = 1
            	}
            }
            """;

        var v = FlightSave.FindVessels(text)[0];
        var node = v.ToOrbitNode();
        var again = OrbitConfigMap.FromNode(node);
        Assert.Equal(v.Orbit.SemiMajorAxis, again.SemiMajorAxis, precision: 6);
        Assert.Equal(v.Orbit.Eccentricity, again.Eccentricity, precision: 12);
        Assert.Equal(v.Orbit.InclinationDegrees, again.InclinationDegrees, precision: 9);
        Assert.Equal(v.Orbit.MeanAnomaly, again.MeanAnomaly, precision: 9);
        Assert.Equal(v.Orbit.Epoch, again.Epoch, precision: 6);
    }

    [Fact]
    public void ToRailsVessel_propagates_one_step()
    {
        var text = """
            VESSEL
            {
            	name = Flyer
            	ORBIT
            	{
            		SMA = 7000000
            		ECC = 0
            		INC = 0
            		LPE = 0
            		LAN = 0
            		MNA = 0
            		EPH = 0
            		REF = 1
            	}
            }
            """;

        var snap = FlightSave.FindVessels(text)[0];
        var vessel = snap.ToRailsVessel(Body);
        Assert.Equal(1, vessel.DominantBodyId);
        Assert.Equal(0, vessel.UniversalTime);
        Assert.Equal("Flyer", vessel.Name);

        var bodies = new[] { Body };
        var positions = new Dictionary<int, Periapsis.Sim.Math.Vec3> { [1] = Periapsis.Sim.Math.Vec3.Zero };
        var next = RailsPropagator.Step(vessel, bodies, positions, deltaTime: 10);
        Assert.Equal(10, next.UniversalTime);
        Assert.True(next.RelativeState(Mu).Position.Magnitude > 0);
    }
}
