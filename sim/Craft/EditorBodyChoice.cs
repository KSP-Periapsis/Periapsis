// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Config;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Plan 592: the body the vessel editor's stage readout is computed for (the original's delta-v panel has the same selector). Thrust-to-weight reads the body's
/// surface gravity; delta-v and thrust read the engines' Isp at the ambient pressure of <see cref="EditorCondition"/> on that body (an airless body is vacuum
/// whatever the condition says).
/// </summary>
public sealed record EditorBodyChoice(string Name, double Mu, double RadiusMetres, AtmosphereSource? Atmosphere)
{
    private const double PaPerAtm = 101325.0;

    /// <summary>Surface gravity, m/s^2.</summary>
    public double SurfaceGravity => Mu / (RadiusMetres * RadiusMetres);

    /// <summary>Static pressure in atm at <paramref name="altitudeMetres"/> above the surface; 0 for an airless body or above the atmosphere.</summary>
    public double PressureAtm(double altitudeMetres)
    {
        if (Atmosphere is not { } atm)
            return 0;
        var sample = atm.SampleAltitude(System.Math.Max(0.0, altitudeMetres));
        return sample.Pressure is double p && p > 0 ? p / PaPerAtm : 0;
    }

    /// <summary>The ambient pressure (atm) a condition gives on this body.</summary>
    public double PressureAtm(EditorCondition condition) =>
        condition.AltitudeMetres is double alt ? PressureAtm(alt) : 0;

    /// <summary>
    /// Every body a craft can stand on (the ones that orbit another), the home body first and the rest by id, from the generated body config text.
    /// Names are the install's own (data literals).
    /// </summary>
    public static IReadOnlyList<EditorBodyChoice> FromConfigText(string configText)
    {
        var catalogue = BodyCatalogueConfig.Parse(configText);
        var list = new List<EditorBodyChoice>();
        foreach (var body in catalogue.ToList().OrderBy(b => b.Id == FlightSessionBootstrap.HomeBodyId ? 0 : 1).ThenBy(b => b.Id))
        {
            if (body.ParentId is null || body.EquatorialRadius is not double radius || radius <= 0)
                continue;
            catalogue.Atmospheres.TryGetValue(body.Id, out var atm);
            list.Add(new EditorBodyChoice(body.Name ?? ("BODY" + body.Id), body.Mu, radius, atm));
        }
        return list;
    }
}

/// <summary>Plan 592: where on the body the readout is for: an altitude above the surface, or vacuum (<see cref="AltitudeMetres"/> null).</summary>
public readonly record struct EditorCondition(string Label, double? AltitudeMetres)
{
    /// <summary>What the player reads: <see cref="Label"/> (English, what code compares) in the active language for sea level and vacuum; the heights are numbers.</summary>
    public string DisplayLabel => AltitudeMetres is null
        ? Periapsis.Data.Localization.OwnText.Get("#PERI_ed_vacuum")
        : AltitudeMetres is <= 0.0 ? Periapsis.Data.Localization.OwnText.Get("#PERI_ed_sea_level") : Label;

    /// <summary>The choices the editor offers.</summary>
    public static IReadOnlyList<EditorCondition> All { get; } = new[]
    {
        new EditorCondition("Sea level", 0.0),
        new EditorCondition("1 km", 1000.0),
        new EditorCondition("5 km", 5000.0),
        new EditorCondition("10 km", 10000.0),
        new EditorCondition("20 km", 20000.0),
        new EditorCondition("Vacuum", null),
    };
}
