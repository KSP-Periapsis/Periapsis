// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Orbit;

/// <summary>
/// Classical orbital elements for two-body state (docs/09 §1.3 meanings).
/// <para>
/// <b>Unit convention (internal):</b> all angles are stored in <b>radians</b>.
/// At a save-shaped boundary (keys SMA, ECC, INC, LPE, LAN, MNA, EPH, REF):
/// convert INC/LPE/LAN with °↔rad (π/180); leave MNA in radians; SMA metres; EPH seconds.
/// See <see cref="FromSaveDegrees"/> / <see cref="ToSaveDegrees"/>.
/// </para>
/// </summary>
/// <param name="SemiMajorAxis">Semi-major axis <c>a</c> (metres).</param>
/// <param name="Eccentricity">Eccentricity <c>e</c> (dimensionless ≥ 0).</param>
/// <param name="Inclination">Inclination <c>i</c> (radians, internal).</param>
/// <param name="ArgumentOfPeriapsis">Argument of periapsis <c>ω</c> (radians). Maps save key LPE.</param>
/// <param name="LongitudeOfAscendingNode">LAN <c>Ω</c> (radians). Maps save key LAN.</param>
/// <param name="MeanAnomaly">Mean anomaly at epoch <c>M</c> (radians).</param>
/// <param name="Epoch">Epoch <c>t0</c> (seconds, same base as mission UT).</param>
/// <param name="BodyRefId">Gravitating body reference id (save key REF).</param>
public readonly record struct OrbitalElements(
    double SemiMajorAxis,
    double Eccentricity,
    double Inclination,
    double ArgumentOfPeriapsis,
    double LongitudeOfAscendingNode,
    double MeanAnomaly,
    double Epoch,
    int BodyRefId)
{
    public double InclinationDegrees => Inclination * OrbitalMath.RadToDeg;
    public double ArgumentOfPeriapsisDegrees => ArgumentOfPeriapsis * OrbitalMath.RadToDeg;
    public double LongitudeOfAscendingNodeDegrees => LongitudeOfAscendingNode * OrbitalMath.RadToDeg;

    /// <summary>
    /// Build elements from save-shaped angle units: INC/AoP/LAN in degrees, MNA in radians.
    /// </summary>
    public static OrbitalElements FromSaveDegrees(
        double smaMetres,
        double eccentricity,
        double inclinationDegrees,
        double argumentOfPeriapsisDegrees,
        double lanDegrees,
        double meanAnomalyRadians,
        double epochSeconds,
        int bodyRefId) =>
        new(
            smaMetres,
            eccentricity,
            inclinationDegrees * OrbitalMath.DegToRad,
            argumentOfPeriapsisDegrees * OrbitalMath.DegToRad,
            lanDegrees * OrbitalMath.DegToRad,
            meanAnomalyRadians,
            epochSeconds,
            bodyRefId);

    /// <summary>
    /// Export angles for a save-shaped boundary: INC/AoP/LAN degrees, MNA radians.
    /// </summary>
    public (double Sma, double Ecc, double IncDeg, double AopDeg, double LanDeg, double MnaRad, double Eph, int Ref)
        ToSaveDegrees() =>
        (SemiMajorAxis, Eccentricity, InclinationDegrees, ArgumentOfPeriapsisDegrees,
            LongitudeOfAscendingNodeDegrees, MeanAnomaly, Epoch, BodyRefId);
}
