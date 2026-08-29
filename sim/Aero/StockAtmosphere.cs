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
/// <b>Not decoded, and deliberately not guessed at: how density and pressure vary with altitude.</b> No
/// pressure-against-altitude curve has been identified in the corpus. docs/16 §5 (draft 2) empirically
/// <i>refutes</i> the second <c>AnimationCurve</c> as a pressure source, and that refutation says nothing
/// about the temperature curve — which may well be a science-instrument reading rather than an input to
/// the pressure profile (docs/16 §6 questions 1 and 4, both open). This type therefore <b>never consults
/// the temperature curve's shape when computing density or pressure</b>. It instead falls back on an
/// explicit, temperature-independent convention:
/// </para>
/// <para>
/// <b>Scale-height convention (a design choice, not decoded stock behaviour).</b>
/// <c>H = atmosphereDepth / ln(1/<see cref="TopDensityFraction"/>)</c> — i.e. the atmosphere is treated as
/// isothermal with a scale height chosen so that density at <c>atmosphereDepth</c> has fallen to
/// <see cref="TopDensityFraction"/> of its sea-level value. The fraction is this project's pick, made
/// because it needs <i>some</i> profile and only <c>atmosphereDepth</c> is confirmed. It is pending
/// <c>Q-16-pressure-model</c> in <c>format-docs/observations/QUEUE.md</c>; when that question is settled
/// this convention should be replaced by whatever the evidence supports, and any behaviour that depends on
/// the shape of the profile (not just its endpoints) must be re-validated at that point.
/// </para>
/// <para>
/// Density and pressure at altitude are answered by an internal <see cref="ExponentialAtmosphere"/> built
/// from the real sea-level density and the derived scale height, so the "zero at and above
/// <c>atmosphereDepth</c>" behaviour is inherited rather than reimplemented. Pressure follows density by
/// the same isothermal proportionality: <c>P(h) = P₀ · ρ(h)/ρ₀</c>.
/// </para>
/// <para>
/// <see cref="Temperature"/> is separate and <b>is</b> real decoded data — the ISA-matching temperature
/// curve, evaluated through the shared <see cref="HermiteCurve"/>. It exists for the speed-of-sound /
/// Mach-number need (<c>c = √(γRT/M)</c>), which is a genuinely different physical question from "does
/// temperature shape the pressure profile", and it is not consulted by the density or pressure paths
/// above.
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
        HermiteCurve temperature)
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
        _exponential = ExponentialAtmosphere.Create(seaLevelDensity, scaleHeight, topAltitude, bodyRadius);
    }

    /// <summary>Body name (data literal, e.g. "Kerbin").</summary>
    public string BodyName { get; }

    /// <summary>Sea-level pressure in <b>pascals</b> (docs/16 stores kilopascals; converted on construction).</summary>
    public double SeaLevelPressure { get; }

    /// <summary>Mean molar mass, kg/mol (decoded, docs/16 §4.1).</summary>
    public double MeanMolarMass { get; }

    /// <summary>Ratio of specific heats, dimensionless (decoded, docs/16 §4.1).</summary>
    public double AdiabaticIndex { get; }

    /// <summary>Temperature at altitude zero, kelvin — the temperature curve's first keyframe.</summary>
    public double SeaLevelTemperature { get; }

    /// <summary>Sea-level density, kg/m³, from <c>ρ₀ = P₀·M/(R·T₀)</c>.</summary>
    public double SeaLevelDensity { get; }

    /// <summary>Scale height, metres — <b>this project's convention</b>, see the type's remarks.</summary>
    public double ScaleHeight { get; }

    /// <summary>Top-of-atmosphere altitude, metres (decoded <c>atmosphereDepth</c>).</summary>
    public double TopAltitude { get; }

    /// <summary>Body radius, metres.</summary>
    public double BodyRadius { get; }

    /// <summary>The decoded temperature curve's keyframes, in altitude order.</summary>
    public IReadOnlyList<Keyframe> TemperatureKeyframes => _temperature.Keyframes;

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
    public static StockAtmosphere Create(
        string bodyName,
        double seaLevelPressureKPa,
        double meanMolarMass,
        double adiabaticIndex,
        IReadOnlyList<Keyframe> temperatureCurve,
        double atmosphereDepthMetres,
        double bodyRadius)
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
            curve);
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
        var density = _exponential.SampleAltitude(altitude).Density;

        // Isothermal proportionality: P(h)/P0 == ρ(h)/ρ0 by construction of the internal model.
        var pressure = SeaLevelDensity > 0 ? SeaLevelPressure * (density / SeaLevelDensity) : 0.0;

        return new AtmosphereSample(density, pressure, Temperature(altitude));
    }

    /// <inheritdoc cref="SampleAltitude"/>
    public AtmosphereSample SampleRadialDistance(double radialDistanceFromCentre) =>
        SampleAltitude(Altitude(radialDistanceFromCentre));

    public override string ToString() =>
        $"{BodyName}: P0={SeaLevelPressure:F1} Pa, ρ0={SeaLevelDensity:F4} kg/m³, " +
        $"H={ScaleHeight:F0} m, top={TopAltitude:F0} m";
}
