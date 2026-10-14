// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Aero;

/// <summary>
/// Whichever atmosphere model a body actually has: either the synthetic
/// <see cref="ExponentialAtmosphere"/> (hand-authored <c>atmRho0</c>/<c>atmScaleHeight</c>/<c>atmTop</c>
/// scalars) or a corpus-derived <see cref="StockAtmosphere"/> — never both. Callers sample through this
/// type and never need a type switch.
/// </summary>
/// <remarks>
/// The two models differ in what they can report, and this type does not paper over that. The synthetic
/// model knows density only, so <see cref="AtmosphereSample.Pressure"/> and
/// <see cref="AtmosphereSample.Temperature"/> come back <c>null</c> from it. The stock model carries a
/// decoded sea-level pressure and temperature curve, so it fills both in — pressure by the same
/// isothermal proportionality that gives it density, temperature from the decoded curve. See
/// <see cref="StockAtmosphere"/>'s remarks for which of its outputs are decoded and which follow this
/// project's own scale-height convention.
/// </remarks>
public readonly record struct AtmosphereSource
{
    private AtmosphereSource(ExponentialAtmosphere? exponential, StockAtmosphere? stock)
    {
        _exponential = exponential;
        _stock = stock;
    }

    private readonly ExponentialAtmosphere? _exponential;
    private readonly StockAtmosphere? _stock;

    /// <summary>Wraps the synthetic exponential model.</summary>
    public static AtmosphereSource FromExponential(ExponentialAtmosphere atmosphere) =>
        new(atmosphere, null);

    /// <summary>Wraps a corpus-derived stock model.</summary>
    public static AtmosphereSource FromStock(StockAtmosphere atmosphere)
    {
        Guard.ThrowIfNull(atmosphere);
        return new AtmosphereSource(null, atmosphere);
    }

    /// <summary>True when this source has no model at all (the <c>default</c> value).</summary>
    public bool IsEmpty => _exponential == null && _stock == null;

    /// <summary>True when this source wraps a corpus-derived <see cref="StockAtmosphere"/>.</summary>
    public bool IsStock => _stock != null;

    /// <summary>The wrapped stock model, or <c>null</c> when this source is synthetic or empty.</summary>
    public StockAtmosphere? Stock => _stock;

    /// <summary>The wrapped synthetic model, or <c>null</c> when this source is stock or empty.</summary>
    public ExponentialAtmosphere? Synthetic => _exponential;

    /// <summary>Sea-level density, kg/m³.</summary>
    public double SeaLevelDensity =>
        _stock?.SeaLevelDensity ?? _exponential?.SeaLevelDensity ?? 0.0;

    /// <summary>Scale height, metres.</summary>
    public double ScaleHeight =>
        _stock?.ScaleHeight ?? _exponential?.ScaleHeight ?? 0.0;

    /// <summary>Top-of-atmosphere altitude, metres; density and pressure are zero at and above it.</summary>
    public double TopAltitude =>
        _stock?.TopAltitude ?? _exponential?.TopAltitude ?? 0.0;

    /// <summary>Body radius, metres.</summary>
    public double BodyRadius =>
        _stock?.BodyRadius ?? _exponential?.BodyRadius ?? 0.0;

    /// <summary>Altitude above the spherical datum: <c>|r| − R</c>.</summary>
    public double Altitude(double radialDistanceFromCentre) =>
        radialDistanceFromCentre - BodyRadius;

    /// <summary>
    /// Samples the wrapped model at <paramref name="altitude"/> metres. An empty source samples as
    /// vacuum (zero density, no pressure or temperature).
    /// </summary>
    public AtmosphereSample SampleAltitude(double altitude)
    {
        if (_stock != null)
            return _stock.SampleAltitude(altitude);
        if (_exponential != null)
            return _exponential.Value.SampleAltitude(altitude);
        return new AtmosphereSample(0);
    }

    /// <inheritdoc cref="SampleAltitude"/>
    public AtmosphereSample SampleRadialDistance(double radialDistanceFromCentre)
    {
        if (_stock != null)
            return _stock.SampleRadialDistance(radialDistanceFromCentre);
        if (_exponential != null)
            return _exponential.Value.SampleRadialDistance(radialDistanceFromCentre);
        return new AtmosphereSample(0);
    }
}
