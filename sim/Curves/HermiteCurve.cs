// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Curves;

/// <summary>
/// Evaluates a cubic-Hermite keyframe curve (docs/01-config-container-format.md §6) over an ordered,
/// non-empty list of <see cref="Keyframe"/>s. Shared by both curve sources in the codebase: text-format
/// <c>Physics.cfg</c> curves (via <c>data/Config/CurveNode.cs</c>) and the binary atmosphere temperature
/// curve (via <c>data/Scene/AtmosphereReader.cs</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>4-field keyframes</b> (<see cref="Keyframe.TangentsExplicit"/> <c>true</c>) use the stored
/// in/out tangents directly — this is the standard cubic-Hermite basis and is <c>[C]</c>.
/// </para>
/// <para>
/// <b>2-field keyframes</b> carry no stored tangent; docs/01 §6 establishes that a numerically
/// compatible reader must infer one, matching Unity's "auto" tangent mode, but does not itself spell
/// out the formula. This evaluator uses the standard non-uniform central-difference (Catmull-Rom-style)
/// rule for an interior keyframe — <c>tangent = (value[i+1] - value[i-1]) / (time[i+1] - time[i-1])</c>,
/// used as both in- and out-tangent at that keyframe — and a flat (zero) tangent at a curve's first or
/// last keyframe, when that keyframe is itself 2-field. This is <c>[H]</c>: it reproduces the well-known
/// public shape of Unity's auto-tangent rule but has not been falsified against corpus-derived expected
/// values (that validation belongs to whichever later block exercises real <c>atmosphereCurve</c>/
/// <c>DRAG_*</c> data through this evaluator, not to this unit-level fixture testing).
/// </para>
/// <para>
/// Evaluating exactly at a keyframe's time returns that keyframe's <see cref="Keyframe.Value"/> exactly
/// (no spline arithmetic, so no floating-point drift). Evaluating before the first or after the last
/// keyframe clamps to that boundary keyframe's value — the same clamp-to-boundary convention
/// <see cref="Periapsis.Sim.Aero.ExponentialAtmosphere"/> already uses outside its own range.
/// </para>
/// </remarks>
public sealed class HermiteCurve
{
    private readonly IReadOnlyList<Keyframe> _keyframes;
    private readonly double[] _effectiveInTangent;
    private readonly double[] _effectiveOutTangent;

    public HermiteCurve(IReadOnlyList<Keyframe> keyframes)
    {
        Guard.ThrowIfNull(keyframes);
        if (keyframes.Count == 0)
            throw new ArgumentException("A curve needs at least one keyframe.", nameof(keyframes));

        for (var i = 1; i < keyframes.Count; i++)
        {
            if (keyframes[i].Time < keyframes[i - 1].Time)
                throw new ArgumentException(
                    $"Keyframes must be in ascending time order; keyframe {i} (t={keyframes[i].Time}) " +
                    $"precedes keyframe {i - 1} (t={keyframes[i - 1].Time}).",
                    nameof(keyframes));
        }

        _keyframes = keyframes;

        var n = keyframes.Count;
        _effectiveInTangent = new double[n];
        _effectiveOutTangent = new double[n];
        for (var i = 0; i < n; i++)
        {
            var kf = keyframes[i];
            if (kf.TangentsExplicit)
            {
                _effectiveInTangent[i] = kf.InTangent;
                _effectiveOutTangent[i] = kf.OutTangent;
                continue;
            }

            double inferred;
            if (i == 0 || i == n - 1)
            {
                // Flat tangent at a 2-field curve's boundary keyframe.
                inferred = 0;
            }
            else
            {
                var prev = keyframes[i - 1];
                var next = keyframes[i + 1];
                inferred = (next.Value - prev.Value) / (next.Time - prev.Time);
            }

            _effectiveInTangent[i] = inferred;
            _effectiveOutTangent[i] = inferred;
        }
    }

    public IReadOnlyList<Keyframe> Keyframes => _keyframes;

    /// <summary>Evaluates the curve at <paramref name="time"/>, clamping outside the keyframe range.</summary>
    public double Evaluate(double time) => Evaluate(time, extrapolate: false);

    /// <summary>
    /// Evaluates the curve at <paramref name="time"/>. When <paramref name="extrapolate"/> is true,
    /// extends linearly along the last keyframe's out-tangent past the last key instead of clamping.
    /// Below the first key it still clamps: only the high end has evidence (plan 054).
    /// Used by <c>DRAG_CD</c> (plan 054): the last key is (1, 1) with tangent 1, so extrapolation
    /// makes the curve read as identity for coefficients above 1 — matching the physical expectation
    /// that a parachute face with Cd 6.5 should evaluate to ~6.5, not clamp to 1.
    /// </summary>
    public double Evaluate(double time, bool extrapolate)
    {
        var n = _keyframes.Count;
        if (time <= _keyframes[0].Time)
            return _keyframes[0].Value;
        if (time >= _keyframes[n - 1].Time)
        {
            if (!extrapolate || n == 1)
                return _keyframes[n - 1].Value;
            // Linear extrapolation along the last keyframe's out-tangent.
            return _keyframes[n - 1].Value + _effectiveOutTangent[n - 1] * (time - _keyframes[n - 1].Time);
        }

        // Find the segment [i, i+1] such that keyframes[i].Time <= time <= keyframes[i+1].Time.
        var lo = 0;
        var hi = n - 1;
        while (hi - lo > 1)
        {
            var mid = (lo + hi) / 2;
            if (_keyframes[mid].Time <= time)
                lo = mid;
            else
                hi = mid;
        }

        var k0 = _keyframes[lo];
        var k1 = _keyframes[hi];

        if (time == k0.Time)
            return k0.Value;
        if (time == k1.Time)
            return k1.Value;

        var dt = k1.Time - k0.Time;
        var s = (time - k0.Time) / dt;
        var s2 = s * s;
        var s3 = s2 * s;

        var h00 = 2 * s3 - 3 * s2 + 1;
        var h10 = s3 - 2 * s2 + s;
        var h01 = -2 * s3 + 3 * s2;
        var h11 = s3 - s2;

        // Tangents are dValue/dTime; the Hermite basis above is parameterised over s ∈ [0,1], so
        // scale by the segment's dt to convert.
        var m0 = _effectiveOutTangent[lo] * dt;
        var m1 = _effectiveInTangent[hi] * dt;

        return h00 * k0.Value + h10 * m0 + h01 * k1.Value + h11 * m1;
    }
}
