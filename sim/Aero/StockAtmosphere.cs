// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Curves;

namespace Periapsis.Sim.Aero;

/// <summary>
/// An atmosphere built from a body's <b>decoded</b> atmospheric constants (docs/16-atmosphere-data.md):
/// sea-level pressure, mean molar mass, adiabatic index, the temperature-against-altitude curve, and the
/// top-of-atmosphere altitude.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is decoded, and what is this project's own choice — read this before trusting a number out of
/// here.</b>
/// </para>
/// <para>
/// Decoded from the corpus, and cross-checked against published figures (docs/16 §4): sea-level pressure,
/// mean molar mass, adiabatic index, the whole temperature curve, and <c>atmosphereDepth</c>. Sea-level
/// density is derived from three of those by the ideal gas law, <c>ρ₀ = P₀·M / (R·T₀)</c>, using only the
/// temperature curve's altitude-zero keyframe. That is a single-point unit conversion between confirmed
/// quantities, and Kerbin's result (≈1.225 kg/m³) is the published sea-level figure.
/// </para>
/// <para>
/// <b>Two modes, chosen by what the catalogue carries.</b>
/// </para>
/// <para>
/// <b>With a stored pressure curve</b> (docs/16 §5.5 — the eighth <c>AnimationCurve</c> of the body's block,
/// kilopascals against metres): pressure at altitude is that curve evaluated through <see cref="HermiteCurve"/>,
/// zero at and above <c>atmosphereDepth</c>, and density follows from the ideal gas law with the decoded
/// temperature, <c>ρ(h) = P(h)·M / (R·T(h))</c>. This is what the pressure profile is in the data; neither an
/// isothermal exponential nor the barometric formula reproduces it for four of the five bodies (docs/16 §5.5,
/// <c>atmopressurefit.py</c>), so it is read, never computed. <c>[P]</c> that the original reads it the same way
/// (observation Q-16-pressure-model); <c>ρ = PM/RT</c> is this project's own consistent choice, <c>[H]</c> as a
/// statement about the original. <see cref="SeaLevelPressure"/> and <see cref="SeaLevelDensity"/> then follow the
/// curve's value at altitude 0, which equals the decoded scalar on four bodies; <c>Jool</c>'s curve starts at
/// 10/3 of its scalar (docs/16 §6 Q7) and the curve wins, since it is the profile that is sampled.
/// </para>
/// <para>
/// <b>Without one</b> (a catalogue generated before docs/16 §5.5, or a hand-built fixture) the type falls back on
/// an explicit, temperature-independent convention, <b>a design choice and not decoded behaviour</b>:
/// <c>H = atmosphereDepth / ln(1/<see cref="TopDensityFraction"/>)</c>, the atmosphere treated as isothermal so
/// density at <c>atmosphereDepth</c> has fallen to <see cref="TopDensityFraction"/> of its sea-level value, and
/// pressure following density by the same proportionality, <c>P(h) = P₀ · ρ(h)/ρ₀</c>. In this mode the type
/// never consults the temperature curve's shape for density or pressure.
/// </para>
/// <para>
/// <see cref="Temperature"/> is real decoded data in both modes — the ISA-matching temperature curve evaluated
/// through <see cref="HermiteCurve"/> — and serves the speed-of-sound / Mach-number need
/// (<c>c = √(γRT/M)</c>).
/// </para>
/// </remarks>
public sealed class StockAtmosphere
{
    /// <summary>Universal gas constant, J/(mol·K) (CODATA, exact by the 2019 SI redefinition).</summary>
    public const double UniversalGasConstant = 8.314462618;

    /// <summary>
    /// The fraction of sea-level density that this project's scale-height convention places at
    /// <c>atmosphereDepth</c>. <b>A design choice, not a decoded stock value</b> — see the type's remarks
    /// and <c>Q-16-pressure-model</c>.
    /// </summary>
    public const double TopDensityFraction = 1.0 / 1000.0;

    private readonly ExponentialAtmosphere _exponential;
    private readonly HermiteCurve _temperature;
    private readonly HermiteCurve? _pressure;

    private StockAtmosphere(
        string bodyName,
        double seaLevelPressurePascals,
        double meanMolarMass,
        double adiabaticIndex,
        double seaLevelTemperatureK,
        double seaLevelDensity,
        double scaleHeight,
        double topAltitude,
        double bodyRadius,
        HermiteCurve temperature,
        HermiteCurve? pressure)
    {
        BodyName = bodyName;
        SeaLevelPressure = seaLevelPressurePascals;
        MeanMolarMass = meanMolarMass;
        AdiabaticIndex = adiabaticIndex;
        SeaLevelTemperature = seaLevelTemperatureK;
        SeaLevelDensity = seaLevelDensity;
        ScaleHeight = scaleHeight;
        TopAltitude = topAltitude;
        BodyRadius = bodyRadius;
        _temperature = temperature;
        _pressure = pressure;
        _exponential = ExponentialAtmosphere.Create(seaLevelDensity, scaleHeight, topAltitude, bodyRadius);
    }

    /// <summary>Body name (data literal, e.g. "Kerbin").</summary>
    public string BodyName { get; }

    /// <summary>
    /// Sea-level pressure in <b>pascals</b> (docs/16 stores kilopascals; converted on construction). With a
    /// stored pressure curve this is the curve's value at altitude 0, so it agrees with what
    /// <see cref="SampleAltitude"/> returns there.
    /// </summary>
    public double SeaLevelPressure { get; }

    /// <summary>Mean molar mass, kg/mol (decoded, docs/16 §4.1).</summary>
    public double MeanMolarMass { get; }

    /// <summary>Ratio of specific heats, dimensionless (decoded, docs/16 §4.1).</summary>
    public double AdiabaticIndex { get; }

    /// <summary>Temperature at altitude zero, kelvin — the temperature curve's first keyframe.</summary>
    public double SeaLevelTemperature { get; }

    /// <summary>Sea-level density, kg/m³, from <c>ρ₀ = P₀·M/(R·T₀)</c>.</summary>
    public double SeaLevelDensity { get; }

    /// <summary>
    /// Scale height, metres — <b>this project's convention</b>, see the type's remarks. Reported in both modes
    /// but it drives density and pressure only when there is no stored pressure curve.
    /// </summary>
    public double ScaleHeight { get; }

    /// <summary>Top-of-atmosphere altitude, metres (decoded <c>atmosphereDepth</c>).</summary>
    public double TopAltitude { get; }

    /// <summary>Body radius, metres.</summary>
    public double BodyRadius { get; }

    /// <summary>The decoded temperature curve's keyframes, in altitude order.</summary>
    public IReadOnlyList<Keyframe> TemperatureKeyframes => _temperature.Keyframes;

    /// <summary>True when density and pressure come from the stored pressure curve (docs/16 §5.5).</summary>
    public bool HasStoredPressureCurve => _pressure != null;

    /// <summary>The stored pressure curve's keyframes (kilopascals against metres), or <c>null</c> if none.</summary>
    public IReadOnlyList<Keyframe>? PressureKeyframes => _pressure?.Keyframes;

    /// <summary>
    /// The internal exponential model that answers density and pressure. Exposed so a caller that already
    /// works in terms of <see cref="ExponentialAtmosphere"/> need not special-case this type.
    /// </summary>
    public ExponentialAtmosphere Exponential => _exponential;

    /// <summary>
    /// Builds a model from decoded constants.
    /// </summary>
    /// <param name="bodyName">Body name (data literal).</param>
    /// <param name="seaLevelPressureKPa">Sea-level pressure in kilopascals, as stored (docs/16 §2).</param>
    /// <param name="meanMolarMass">Mean molar mass, kg/mol.</param>
    /// <param name="adiabaticIndex">Ratio of specific heats.</param>
    /// <param name="temperatureCurve">
    /// The decoded temperature curve, keyed by altitude in metres, valued in kelvin. Must be non-empty and
    /// in ascending altitude order; its first keyframe supplies <c>T₀</c>.
    /// </param>
    /// <param name="atmosphereDepthMetres">Top-of-atmosphere altitude, metres.</param>
    /// <param name="bodyRadius">Body radius, metres.</param>
    /// <param name="pressureCurveKPa">
    /// Optional stored pressure-against-altitude curve (docs/16 §5.5), keyed by altitude in metres, valued in
    /// kilopascals. When supplied it must have at least two keyframes in strictly ascending altitude order with
    /// finite non-negative values; it then replaces the scale-height convention as the source of pressure and
    /// density.
    /// </param>
    public static StockAtmosphere Create(
        string bodyName,
        double seaLevelPressureKPa,
        double meanMolarMass,
        double adiabaticIndex,
        IReadOnlyList<Keyframe> temperatureCurve,
        double atmosphereDepthMetres,
        double bodyRadius,
        IReadOnlyList<Keyframe>? pressureCurveKPa = null)
    {
        Guard.ThrowIfNull(bodyName);
        Guard.ThrowIfNull(temperatureCurve);

        if (temperatureCurve.Count == 0)
            throw new ArgumentException("A stock atmosphere needs a non-empty temperature curve.", nameof(temperatureCurve));
        if (seaLevelPressureKPa <= 0)
            throw new ArgumentOutOfRangeException(nameof(seaLevelPressureKPa));
        if (meanMolarMass <= 0)
            throw new ArgumentOutOfRangeException(nameof(meanMolarMass));
        if (adiabaticIndex <= 0)
            throw new ArgumentOutOfRangeException(nameof(adiabaticIndex));
        if (atmosphereDepthMetres <= 0)
            throw new ArgumentOutOfRangeException(nameof(atmosphereDepthMetres));
        if (bodyRadius <= 0)
            throw new ArgumentOutOfRangeException(nameof(bodyRadius));

        var curve = new HermiteCurve(temperatureCurve);

        // T0 is the curve's altitude-zero keyframe, read as a single confirmed data point. The curve's
        // *shape* is deliberately not used below — see the type's remarks.
        var seaLevelTemperature = temperatureCurve[0].Value;
        if (seaLevelTemperature <= 0)
            throw new ArgumentException(
                "The temperature curve's first keyframe must be a positive absolute temperature.",
                nameof(temperatureCurve));

        HermiteCurve? pressure = null;
        if (pressureCurveKPa != null)
        {
            if (pressureCurveKPa.Count < 2)
                throw new ArgumentException("A stored pressure curve needs at least two keyframes.", nameof(pressureCurveKPa));
            for (var i = 0; i < pressureCurveKPa.Count; i++)
            {
                var k = pressureCurveKPa[i];
                if (!double.IsFinite(k.Time) || !double.IsFinite(k.Value) || k.Value < 0)
                    throw new ArgumentException(
                        "Stored pressure keyframes must be finite with non-negative values.", nameof(pressureCurveKPa));
                if (i > 0 && !(k.Time > pressureCurveKPa[i - 1].Time))
                    throw new ArgumentException(
                        "Stored pressure keyframes must be in strictly ascending altitude order.", nameof(pressureCurveKPa));
            }

            pressure = new HermiteCurve(pressureCurveKPa);
            // The curve is the profile that gets sampled, so its altitude-zero value is the sea-level pressure.
            seaLevelPressureKPa = pressure.Evaluate(0.0);
            if (seaLevelPressureKPa <= 0)
                throw new ArgumentException(
                    "A stored pressure curve must be positive at altitude zero.", nameof(pressureCurveKPa));
        }

        var seaLevelPressurePascals = seaLevelPressureKPa * 1000.0;
        var seaLevelDensity =
            seaLevelPressurePascals * meanMolarMass / (UniversalGasConstant * seaLevelTemperature);

        var scaleHeight = atmosphereDepthMetres / System.Math.Log(1.0 / TopDensityFraction);

        return new StockAtmosphere(
            bodyName,
            seaLevelPressurePascals,
            meanMolarMass,
            adiabaticIndex,
            seaLevelTemperature,
            seaLevelDensity,
            scaleHeight,
            atmosphereDepthMetres,
            bodyRadius,
            curve,
            pressure);
    }

    /// <summary>
    /// Temperature in kelvin at <paramref name="altitude"/> metres, from the decoded curve (clamped to the
    /// boundary keyframe outside the curve's range). Real data — but see the type's remarks: this is
    /// <b>not</b> an input to <see cref="SampleAltitude"/>'s density or pressure.
    /// </summary>
    public double Temperature(double altitude) => _temperature.Evaluate(altitude);

    /// <summary>Altitude above the spherical datum: <c>|r| − R</c>.</summary>
    public double Altitude(double radialDistanceFromCentre) => _exponential.Altitude(radialDistanceFromCentre);

    /// <summary>
    /// Density, pressure and temperature at <paramref name="altitude"/> metres. Density and pressure are
    /// zero at and above <see cref="TopAltitude"/>; temperature is always reported, since the curve is
    /// defined regardless.
    /// </summary>
    public AtmosphereSample SampleAltitude(double altitude)
    {
        if (_pressure != null)
            return SampleStoredCurve(altitude);

        var density = _exponential.SampleAltitude(altitude).Density;

        // Isothermal proportionality: P(h)/P0 == ρ(h)/ρ0 by construction of the internal model.
        var pressure = SeaLevelDensity > 0 ? SeaLevelPressure * (density / SeaLevelDensity) : 0.0;

        return new AtmosphereSample(density, pressure, Temperature(altitude));
    }

    private AtmosphereSample SampleStoredCurve(double altitude)
    {
        var temperature = Temperature(altitude);
        if (altitude >= TopAltitude)
            return new AtmosphereSample(0.0, 0.0, temperature);

        // Below the datum the profile is clamped to its altitude-zero value, as the synthetic model does.
        var h = altitude < 0 ? 0.0 : altitude;
        var pressure = System.Math.Max(0.0, _pressure!.Evaluate(h)) * 1000.0;
        var density = pressure * MeanMolarMass / (UniversalGasConstant * Temperature(h));
        return new AtmosphereSample(density, pressure, temperature);
    }

    /// <inheritdoc cref="SampleAltitude"/>
    public AtmosphereSample SampleRadialDistance(double radialDistanceFromCentre) =>
        SampleAltitude(Altitude(radialDistanceFromCentre));

    public override string ToString() =>
        $"{BodyName}: P0={SeaLevelPressure:F1} Pa, ρ0={SeaLevelDensity:F4} kg/m³, " +
        $"H={ScaleHeight:F0} m, top={TopAltitude:F0} m";
}
