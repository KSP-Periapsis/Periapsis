// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Sibling moons: same parent depth. SelectDominant rule:
/// deepest depth → closest centre → smallest R_SOI → lowest id.
/// </summary>
public class SiblingSoiTests
{
    private const int ParentId = 1;
    private const int MoonA = 2;
    private const int MoonB = 3;
    private const double MuParent = 1e14;
    private const double MuMoon = 1e11;

    // Overlapping sibling SOIs: centres 8e6 apart, each SOI radius 6e6 → midpoint inside both
    private const double SoiA = 6e6;
    private const double SoiB = 5e6; // smaller SOI for B

    private static readonly BodyRecord Parent = new(ParentId, MuParent, 1e12, null);
    private static readonly BodyRecord ChildA = new(MoonA, MuMoon, SoiA, ParentId);
    private static readonly BodyRecord ChildB = new(MoonB, MuMoon, SoiB, ParentId);
    private static readonly BodyRecord[] Catalogue = [Parent, ChildA, ChildB];

    private static readonly Vec3 CentreA = new(1e8, 0, 0);
    private static readonly Vec3 CentreB = new(1e8 + 8e6, 0, 0); // 8e6 to the right of A

    private static readonly Dictionary<int, Vec3> Positions = new()
    {
        [ParentId] = Vec3.Zero,
        [MoonA] = CentreA,
        [MoonB] = CentreB,
    };

    [Fact]
    public void Only_in_A_picks_A()
    {
        var vessel = CentreA + new Vec3(1e5, 0, 0);
        Assert.True((vessel - CentreA).Magnitude < SoiA);
        Assert.True((vessel - CentreB).Magnitude > SoiB);
        Assert.Equal(MoonA, SphereOfInfluence.SelectDominant(Catalogue, vessel, Positions));
    }

    [Fact]
    public void Only_in_B_picks_B()
    {
        var vessel = CentreB + new Vec3(1e5, 0, 0);
        Assert.True((vessel - CentreB).Magnitude < SoiB);
        Assert.True((vessel - CentreA).Magnitude > SoiA);
        Assert.Equal(MoonB, SphereOfInfluence.SelectDominant(Catalogue, vessel, Positions));
    }

    [Fact]
    public void Overlap_picks_closest_centre()
    {
        // Closer to A, still inside both (SOI A=6e6, B=5e6; centres 8e6 apart)
        var vessel = CentreA + new Vec3(3.5e6, 0, 0); // 3.5e6 from A, 4.5e6 from B
        Assert.True((vessel - CentreA).Magnitude < SoiA);
        Assert.True((vessel - CentreB).Magnitude < SoiB);
        Assert.True((vessel - CentreA).Magnitude < (vessel - CentreB).Magnitude);
        Assert.Equal(MoonA, SphereOfInfluence.SelectDominant(Catalogue, vessel, Positions));

        // Closer to B, still inside both
        var vesselB = CentreB - new Vec3(3.5e6, 0, 0); // 3.5e6 from B, 4.5e6 from A
        Assert.True((vesselB - CentreB).Magnitude < SoiB);
        Assert.True((vesselB - CentreA).Magnitude < SoiA);
        Assert.True((vesselB - CentreB).Magnitude < (vesselB - CentreA).Magnitude);
        Assert.Equal(MoonB, SphereOfInfluence.SelectDominant(Catalogue, vesselB, Positions));
    }

    [Fact]
    public void Overlap_equal_distance_picks_smaller_soi()
    {
        // Exact midpoint between centres
        var mid = (CentreA + CentreB) * 0.5;
        var dA = (mid - CentreA).Magnitude;
        var dB = (mid - CentreB).Magnitude;
        Assert.Equal(dA, dB, precision: 6);
        Assert.True(dA < SoiA && dB < SoiB);
        // Same distance → smaller SOI wins (B)
        Assert.Equal(MoonB, SphereOfInfluence.SelectDominant(Catalogue, mid, Positions));
    }
}
