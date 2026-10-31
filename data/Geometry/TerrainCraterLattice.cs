// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Numerics;

namespace Periapsis.Data.Geometry;

/// <summary>
/// The crater lattices of a non-home body's ground (the terrain shader's <c>crater_layer</c> and the four calls in <c>body_look</c>), mirrored on the CPU so a test can look for brightness
/// steps the picture would show. The shader is the product; this is its measuring twin, kept to the same arithmetic (as <see cref="TerrainGroundBake"/> is for the home ground).
/// A crater sits in a cell of a lattice (centre in the middle 30 %, radius at most a quarter of the cell) and its rings reach up to 2.2 radii, so a large crater near a cell face
/// used to be cut off at the face: a straight line of different brightness on the ground (known-bugs, the moon's seam). <paramref name="edgeFade"/> is the fix: the crater's effect fades to
/// nothing toward every face of its cell, so it meets the next cell's at zero.
/// </summary>
public static class TerrainCraterLattice
{
    /// <summary>The fade width in cell units: the effect is whole farther than this from a face of the cell and zero at the face.</summary>
    public const float EdgeFadeCells = 0.08f;

    private const float LodBias = 1.5f;

    private static readonly uint[] Seeds = { 5003u, 6007u, 7019u, 8039u };

    /// <summary>The summed brightness change of the four lattices at a body-fixed position (<paramref name="bodyPos"/>, metres from the centre), for the sun direction <paramref name="sunBody"/> and a pixel <paramref name="footprintMetres"/> wide.</summary>
    public static float Sum(Vector3 bodyPos, Vector3 sunBody, float footprintMetres, bool edgeFade)
    {
        var up = Vector3.Normalize(bodyPos);
        var cells = TerrainShadingRules.CraterCellMetres;
        var occupancy = TerrainShadingRules.CraterCellOccupancy;
        return Layer(Turn(TerrainGroundBake.Rot1, bodyPos), Turn(TerrainGroundBake.Rot1, up), Turn(TerrainGroundBake.Rot1, sunBody), footprintMetres, (float)cells[0], Seeds[0], (float)occupancy[0], edgeFade)
            + Layer(Turn(TerrainGroundBake.Rot2, bodyPos) + new Vector3(911f, 313f, 577f), Turn(TerrainGroundBake.Rot2, up), Turn(TerrainGroundBake.Rot2, sunBody), footprintMetres, (float)cells[1], Seeds[1], (float)occupancy[1], edgeFade)
            + Layer(Turn(TerrainGroundBake.Rot0, bodyPos) + new Vector3(2711f, 1931f, 877f), Turn(TerrainGroundBake.Rot0, up), Turn(TerrainGroundBake.Rot0, sunBody), footprintMetres, (float)cells[2], Seeds[2], (float)occupancy[2], edgeFade)
            + Layer(Turn(TerrainGroundBake.Rot1, bodyPos) + new Vector3(4241f, 3331f, 5167f), Turn(TerrainGroundBake.Rot1, up), Turn(TerrainGroundBake.Rot1, sunBody), footprintMetres, (float)cells[3], Seeds[3], (float)occupancy[3], edgeFade);
    }

    private static Vector3 Turn(float[] m, Vector3 v) => new(
        m[0] * v.X + m[3] * v.Y + m[6] * v.Z, m[1] * v.X + m[4] * v.Y + m[7] * v.Z, m[2] * v.X + m[5] * v.Y + m[8] * v.Z);

    private static float SmoothStep(float e0, float e1, float x)
    {
        var t = Math.Clamp((x - e0) / (e1 - e0), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>One lattice (the shader's <c>crater_layer</c>); <paramref name="p"/>, <paramref name="up"/> and <paramref name="sun"/> are in the lattice's own turned frame.</summary>
    public static float Layer(Vector3 p, Vector3 up, Vector3 sun, float footprint, float cell, uint seed, float occupancy, bool edgeFade)
    {
        var q = p / cell;
        var ci = new Vector3(MathF.Floor(q.X), MathF.Floor(q.Y), MathF.Floor(q.Z));
        var f = q - ci;
        int bx = (int)ci.X, by = (int)ci.Y, bz = (int)ci.Z;
        if (TerrainGroundBake.HashNp(bx, by, bz, seed) > occupancy)
            return 0f;
        var c = new Vector3(TerrainGroundBake.HashNp(bx, by, bz, seed + 1u), TerrainGroundBake.HashNp(bx, by, bz, seed + 2u), TerrainGroundBake.HashNp(bx, by, bz, seed + 3u)) * 0.3f + new Vector3(0.35f);
        var age = TerrainGroundBake.HashNp(bx, by, bz, seed + 5u);
        var size = TerrainGroundBake.HashNp(bx, by, bz, seed + 4u);
        var r = 0.06f + (0.25f - 0.06f) * (size * size * size);
        var widthPx = 2f * r * cell / MathF.Max(footprint * (LodBias / 1.5f), 0.0001f);
        var seen = SmoothStep((float)TerrainShadingRules.CraterVisibleStartPixels, (float)TerrainShadingRules.CraterVisibleFullPixels, widthPx);
        if (seen <= 0f)
            return 0f;
        var wobble = TerrainGroundBake.VNoiseNp(p.X, p.Y, p.Z, cell * 0.12f, seed + 9u) * 2f - 1f;
        var away = f - c;
        var d = away.Length() / r * (1f + 0.16f * wobble);
        var smallShare = 1f - SmoothStep((float)TerrainShadingRules.CraterSmallRadiusMetres, (float)TerrainShadingRules.CraterLargeRadiusMetres, r * cell);
        var fresh = ((float)TerrainShadingRules.FreshFloorBoost * (1f - SmoothStep(0.2f, 1f, d))
            + (float)TerrainShadingRules.FreshHaloBoost * SmoothStep(0.7f, 1f, d) * (1f - SmoothStep(1f, 2.2f, d))) * (1f - 0.5f * age);
        var flatAway = away - up * Vector3.Dot(away, up);
        var flatSun = sun - up * Vector3.Dot(sun, up);
        var side = Vector3.Dot(flatAway, flatSun) / MathF.Max(flatAway.Length() * flatSun.Length(), 0.0001f);
        var inner = SmoothStep(0.25f, 0.95f, d) * (1f - SmoothStep(0.95f, 1.15f, d));
        var outer = SmoothStep(0.95f, 1.15f, d) * (1f - SmoothStep(1.15f, 1.9f, d));
        var sunStrength = flatSun.Length() / MathF.Max(sun.Length(), 0.0001f);
        var wall = (float)TerrainShadingRules.WallShade * sunStrength * (-side * inner + 0.5f * side * outer);
        var value = (fresh * smallShare + wall * (1f - smallShare)) * seen * (1f - 0.5f * age * (1f - smallShare));
        if (edgeFade)
            value *= SmoothStep(0f, EdgeFadeCells, MathF.Min(MathF.Min(MathF.Min(f.X, 1f - f.X), MathF.Min(f.Y, 1f - f.Y)), MathF.Min(f.Z, 1f - f.Z)));
        return value;
    }
}
