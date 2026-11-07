// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Parts.Modules;

/// <summary>
/// Plan 1534: model objects of a part that leave it as a debris vessel of their own (the generic debris spawn: a mod's module says which objects, how heavy, which way and how hard they are pushed).
/// </summary>
/// <param name="ObjectNames">The names of the model objects (transforms) that leave together; the debris piece draws only these.</param>
/// <param name="MassTonnes">The mass, tonnes, that leaves with them (taken from the part's own mass).</param>
/// <param name="DirectionX">X of the push direction in the part's own frame (not normalised).</param>
/// <param name="DirectionY">Y of the push direction in the part's own frame.</param>
/// <param name="DirectionZ">Z of the push direction in the part's own frame.</param>
/// <param name="Force">The module's push strength (its <c>jettisonForce</c>).</param>
public sealed record ObjectJettisonSpec(IReadOnlyList<string> ObjectNames, double MassTonnes, double DirectionX, double DirectionY, double DirectionZ, double Force)
{
    /// <summary>Metres per second of separation speed per unit of <see cref="Force"/> <c>[H]</c>: the force has no stated unit; 0.5 m/s a unit gives a few metres a second for the shipped 5.</summary>
    public const double MetresPerSecondPerForce = 0.5;

    /// <summary>The most of a part's own mass that may leave as its objects <c>[H]</c>: the lightest shipped reactor (14 kg) states 20 kg of panels, more than the part, so the leaving mass is capped at this share of the part.</summary>
    public const double MaxShareOfPart = 0.5;

    /// <summary>The mass, tonnes, that leaves a part of <paramref name="partMassTonnes"/>: <see cref="MassTonnes"/>, at most <see cref="MaxShareOfPart"/> of the part.</summary>
    public double MassTonnesFor(double partMassTonnes) => System.Math.Min(MassTonnes, partMassTonnes * MaxShareOfPart);

    /// <summary>The separation speed, m/s.</summary>
    public double SpeedMetresPerSecond => Force * MetresPerSecondPerForce;

    /// <summary>The object names as one text (the form a part keeps in a save), comma separated.</summary>
    public string JoinedNames => string.Join(",", ObjectNames);
}
