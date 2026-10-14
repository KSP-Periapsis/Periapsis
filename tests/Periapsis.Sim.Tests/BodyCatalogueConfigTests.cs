// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Config;

namespace Periapsis.Sim.Tests;

public class BodyCatalogueConfigTests
{
    private const string TwoBodySnippet = """
        BODY
        {
        	id = 1
        	mu = 1e14
        	radius = 6000000
        	soi = 1e12
        	parent = 0
        	atmRho0 = 1.225
        	atmScaleHeight = 8500
        	atmTop = 100000
        }
        BODY
        {
        	id = 2
        	mu = 1e12
        	radius = 500000
        	soi = 5e6
        	parent = 1
        }
        """;

    [Fact]
    public void Parse_two_body_hierarchy()
    {
        var cat = BodyCatalogueConfig.Parse(TwoBodySnippet);

        Assert.Equal(2, cat.Bodies.Count);
        Assert.Equal(1e14, cat[1].Mu, precision: 6);
        Assert.Equal(6_000_000, cat[1].EquatorialRadius);
        Assert.Null(cat[1].ParentId);
        Assert.Equal(1e12, cat[1].SphereOfInfluenceRadius, precision: 6);

        Assert.Equal(2, cat[2].Id);
        Assert.Equal(1, cat[2].ParentId);
        Assert.Equal(5e6, cat[2].SphereOfInfluenceRadius, precision: 6);
        Assert.Equal(500_000, cat[2].EquatorialRadius);
    }

    [Fact]
    public void AtmTop_alone_sets_space_altitude_without_a_full_atmosphere()
    {
        var cat = BodyCatalogueConfig.Parse("""
            BODY
            {
            	id = 5
            	name = Kerbin
            	mu = 3.5316e12
            	radius = 600000
            	soi = 84159286
            	parent = 1
            	atmTop = 70000
            }
            """);
        Assert.Equal(70_000, cat[5].AtmosphereTopAltitude);
        Assert.False(cat.Atmospheres.ContainsKey(5));
    }

    [Fact]
    public void Atmosphere_round_trip_sample_at_sea_level()
    {
        var cat = BodyCatalogueConfig.Parse(TwoBodySnippet);
        Assert.True(cat.Atmospheres.ContainsKey(1));
        Assert.False(cat.Atmospheres.ContainsKey(2));

        var atm = cat.Atmospheres[1];
        Assert.Equal(1.225, atm.SampleAltitude(0).Density, precision: 12);
        Assert.Equal(0, atm.SampleAltitude(100_000).Density, precision: 12);
        Assert.Equal(6_000_000, atm.BodyRadius, precision: 6);
        Assert.Equal(8500, atm.ScaleHeight, precision: 6);
    }

    [Fact]
    public void Lookup_by_id()
    {
        var cat = BodyCatalogueConfig.Parse(TwoBodySnippet);
        Assert.True(cat.Bodies.ContainsKey(1));
        Assert.True(cat.Bodies.ContainsKey(2));
        Assert.False(cat.Bodies.ContainsKey(99));
    }

    private const string StockBodyWithCurves = """
        BODY
        {
        	id = 5
        	name = Kerbin
        	mu = 3.5316e12
        	radius = 600000
        	soi = 84159286
        	parent = 1
        	atmTop = 70000
        	atmSeaLevelPressureKPa = 101.325
        	atmMolarMass = 0.0289644
        	atmAdiabaticIndex = 1.4
        	ATM_TEMPERATURE_CURVE
        	{
        		key = 0 288.15 0 -0.008125
        		key = 70000 186.946 0 0
        	}
        	PRESSURE_NODE
        }
        """;

    [Fact]
    public void Stock_atmosphere_without_pressure_node_keeps_scale_height_fallback()
    {
        var cat = BodyCatalogueConfig.Parse(StockBodyWithCurves.Replace("PRESSURE_NODE", ""));

        var stock = cat.Atmospheres[5].Stock!;
        Assert.False(stock.HasStoredPressureCurve);
    }

    [Fact]
    public void Stock_atmosphere_reads_ATM_PRESSURE_CURVE_node()
    {
        var cat = BodyCatalogueConfig.Parse(StockBodyWithCurves.Replace("PRESSURE_NODE", """
            ATM_PRESSURE_CURVE
            	{
            		key = 0 101.325 0 -0.0015
            		key = 35000 0.2 -0.00003 -0.00003
            		key = 70000 0 0 0
            	}
            """));

        var stock = cat.Atmospheres[5].Stock!;
        Assert.True(stock.HasStoredPressureCurve);
        Assert.Equal(3, stock.PressureKeyframes!.Count);
        Assert.Equal(200.0, stock.SampleAltitude(35_000).Pressure!.Value, 6);
        Assert.Equal(0.0, stock.SampleAltitude(70_000).Density);
    }
}
