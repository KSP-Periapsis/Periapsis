// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Curves;

/// <summary>
/// A single control point in a cubic-Hermite keyframe curve (docs/01-config-container-format.md §6:
/// the 2-field <c>time value</c> vs 4-field <c>time value inTangent outTangent</c> text forms).
/// Source-agnostic — built by callers from either the text-format curve nodes
/// (<c>data/Config/CurveNode.cs</c>) or binary Unity <c>Keyframe</c> structs
/// (<c>data/Scene/AtmosphereReader.cs</c>); this type has no knowledge of either source format.
/// </summary>
/// <param name="Time">Keyframe time (curve domain coordinate; not necessarily seconds).</param>
/// <param name="Value">Keyframe value.</param>
/// <param name="InTangent">
/// Incoming tangent (dValue/dTime approaching this keyframe from the left). Meaningful only when
/// <see cref="TangentsExplicit"/> is <c>true</c>.
/// </param>
/// <param name="OutTangent">
/// Outgoing tangent (dValue/dTime leaving this keyframe to the right). Meaningful only when
/// <see cref="TangentsExplicit"/> is <c>true</c>.
/// </param>
/// <param name="TangentsExplicit">
/// <c>true</c> for the 4-field text form (or any binary source that stores real tangents): use
/// <see cref="InTangent"/>/<see cref="OutTangent"/> as-is. <c>false</c> for the 2-field text form:
/// the tangent fields above are not meaningful (both are ignored, conventionally left at 0) and
/// <see cref="HermiteCurve"/> must infer the tangent from neighbouring keyframes per docs/01 §6.
/// </param>
public readonly record struct Keyframe(
    double Time,
    double Value,
    double InTangent,
    double OutTangent,
    bool TangentsExplicit)
{
    /// <summary>Builds a 2-field keyframe (docs/01 §6): the evaluator infers its tangent from neighbours.</summary>
    public static Keyframe Implicit(double time, double value) =>
        new(time, value, InTangent: 0, OutTangent: 0, TangentsExplicit: false);

    /// <summary>Builds a 4-field keyframe (docs/01 §6) with explicit in/out tangents.</summary>
    public static Keyframe Explicit(double time, double value, double inTangent, double outTangent) =>
        new(time, value, inTangent, outTangent, TangentsExplicit: true);
}
