// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Units;

namespace Periapsis.Sim.Tests;

public class MassUnitsTests
{
    [Fact]
    public void TonnesToKg_converts_correctly()
    {
        Assert.Equal(840.0, MassUnits.TonnesToKg(0.84), precision: 9);
        Assert.Equal(1000.0, MassUnits.TonnesToKg(1.0), precision: 9);
        Assert.Equal(0.0, MassUnits.TonnesToKg(0.0), precision: 9);
    }

    [Fact]
    public void TonnesToKgOrNull_returns_kg_for_positive_mass()
    {
        var result = MassUnits.TonnesToKgOrNull(0.84);
        Assert.NotNull(result);
        Assert.Equal(840.0, result.Value, precision: 9);
    }

    [Fact]
    public void TonnesToKgOrNull_returns_null_for_null()
    {
        Assert.Null(MassUnits.TonnesToKgOrNull(null));
    }

    [Fact]
    public void TonnesToKgOrNull_returns_null_for_zero_or_negative()
    {
        Assert.Null(MassUnits.TonnesToKgOrNull(0.0));
        Assert.Null(MassUnits.TonnesToKgOrNull(-1.0));
    }

    [Fact]
    public void PartMassKg_returns_kg_from_part_definition()
    {
        // Multi-line format required — single-line "PART { name = x mass = 0.84 }" does not
        // reliably expose the mass key to PartDefinition.Parse.
        var part = PartDefinition.Parse("""
            PART
            {
                name = testPod
                mass = 0.84
            }
            """);
        var result = MassUnits.PartMassKg(part);
        Assert.NotNull(result);
        // 0.84 t × 1000 = 840 kg
        Assert.Equal(840.0, result.Value, precision: 9);
    }

    [Fact]
    public void PartMassKg_returns_null_for_part_without_mass()
    {
        var part = PartDefinition.Parse("PART { name = testPart }");
        Assert.Null(MassUnits.PartMassKg(part));
    }

    [Fact]
    public void PartMassKg_returns_null_for_null_definition()
    {
        Assert.Null(MassUnits.PartMassKg(null));
    }
}
