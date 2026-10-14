// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Sim.Config;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Tests;

public class OrbitConfigMapTests
{
    private const string Snippet = """
        ORBIT
        {
        	SMA = 7000000
        	ECC = 0.05
        	INC = 28.5
        	LPE = 90
        	LAN = 45
        	MNA = 1.23456789
        	EPH = 1000
        	REF = 1
        }
        """;

    [Fact]
    public void Parse_snippet_maps_units_correctly()
    {
        var el = OrbitConfigMap.Parse(Snippet);

        Assert.Equal(7_000_000.0, el.SemiMajorAxis, precision: 6);
        Assert.Equal(0.05, el.Eccentricity, precision: 12);
        Assert.Equal(28.5, el.InclinationDegrees, precision: 10);
        Assert.Equal(90.0, el.ArgumentOfPeriapsisDegrees, precision: 10);
        Assert.Equal(45.0, el.LongitudeOfAscendingNodeDegrees, precision: 10);
        Assert.Equal(1.23456789, el.MeanAnomaly, precision: 8);
        Assert.Equal(1000.0, el.Epoch, precision: 6);
        Assert.Equal(1, el.BodyRefId);

        // Internal radians for INC
        Assert.Equal(28.5 * System.Math.PI / 180.0, el.Inclination, precision: 12);
    }

    [Fact]
    public void Round_trip_parse_write_parse()
    {
        var el0 = OrbitConfigMap.Parse(Snippet);
        var text = OrbitConfigMap.ToString(el0);
        var el1 = OrbitConfigMap.Parse(text);

        Assert.Equal(el0.SemiMajorAxis, el1.SemiMajorAxis, precision: 6);
        Assert.Equal(el0.Eccentricity, el1.Eccentricity, precision: 12);
        Assert.Equal(el0.InclinationDegrees, el1.InclinationDegrees, precision: 9);
        Assert.Equal(el0.ArgumentOfPeriapsisDegrees, el1.ArgumentOfPeriapsisDegrees, precision: 9);
        Assert.Equal(el0.LongitudeOfAscendingNodeDegrees, el1.LongitudeOfAscendingNodeDegrees, precision: 9);
        Assert.Equal(el0.MeanAnomaly, el1.MeanAnomaly, precision: 9);
        Assert.Equal(el0.Epoch, el1.Epoch, precision: 6);
        Assert.Equal(el0.BodyRefId, el1.BodyRefId);
    }

    [Fact]
    public void ToNode_emits_section_12_5_field_order()
    {
        var el = OrbitalElements.FromSaveDegrees(8e6, 0.1, 10, 20, 30, 0.5, 42, 2);
        var node = OrbitConfigMap.ToNode(el);
        Assert.Equal("ORBIT", node.Name);

        var keys = node.Pairs.Select(p => p.Key).ToArray();
        Assert.Equal(OrbitConfigMap.FieldOrder, keys);
    }

    [Fact]
    public void Nested_orbit_under_vessel_like_parent()
    {
        var text = """
            VESSEL
            {
            	name = probe
            	ORBIT
            	{
            		SMA = 6500000
            		ECC = 0
            		INC = 0
            		LPE = 0
            		LAN = 0
            		MNA = 0
            		EPH = 0
            		REF = 3
            	}
            }
            """;
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success);
        var el = OrbitConfigMap.FromTree(result.File!);
        Assert.Equal(6_500_000.0, el.SemiMajorAxis);
        Assert.Equal(3, el.BodyRefId);
    }

    [Fact]
    public void Hyperbolic_sma_survives_round_trip()
    {
        var el0 = OrbitalElements.FromSaveDegrees(
            smaMetres: -2e7,
            eccentricity: 1.4,
            inclinationDegrees: 5,
            argumentOfPeriapsisDegrees: 15,
            lanDegrees: 25,
            meanAnomalyRadians: 0.1,
            epochSeconds: 50,
            bodyRefId: 1);
        var el1 = OrbitConfigMap.Parse(OrbitConfigMap.ToString(el0));
        Assert.True(el1.SemiMajorAxis < 0);
        Assert.Equal(el0.SemiMajorAxis, el1.SemiMajorAxis, precision: 3);
        Assert.Equal(el0.Eccentricity, el1.Eccentricity, precision: 10);
    }
}
