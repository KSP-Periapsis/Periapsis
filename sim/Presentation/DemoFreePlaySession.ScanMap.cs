// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Scanning;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>A vessel on the big map: its name and geodetic latitude and longitude in degrees.</summary>
public readonly record struct ScanMapMarker(string Name, double LatitudeDegrees, double LongitudeDegrees, bool Primary);

/// <summary>Plan 1404 (S4 of plan 1400): what the big map window reads from the session: bodies, ground sources, vessel markers and the predicted ground track.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The bodies the big map can show: every body with a surface (not the star).</summary>
    public IReadOnlyList<string> ScanMapBodies()
    {
        var sunId = FindSunBodyId();
        var names = new List<string>();
        foreach (var body in World.Bodies)
            if (body.Name is { Length: > 0 } name && body.Id != sunId && (body.EquatorialRadius ?? 0.0) > 0.0)
                names.Add(name);
        return names;
    }

    /// <summary>The body the controlled vessel is over (the map's first body), or the first body listed.</summary>
    public string? ScanMapDefaultBody()
    {
        if (PrimaryVesselIndex >= 0 && PrimaryVesselIndex < World.Vessels.Count && TryScanBody(PrimaryVesselIndex, World.Vessels[PrimaryVesselIndex], out var body, out _, out _) && body.Name is { Length: > 0 } name)
            return name;
        var all = ScanMapBodies();
        return all.Count > 0 ? all[0] : null;
    }

    /// <summary>The ground the big map draws for a body (terrain, biome map, resources), safe to read from a worker thread; null for an unknown body.</summary>
    public ScanMapSources? ScanMapSourcesFor(string bodyName)
    {
        BodyRecord? found = null;
        foreach (var b in World.Bodies)
            if (string.Equals(b.Name, bodyName, StringComparison.Ordinal))
                found = b;
        if (found is not { } body)
            return null;
        var id = body.Id;
        var sampler = ElevationSampler;
        var biomes = Biomes;
        var resources = new List<ScanMapResource>();
        if (ResourceAbundance is { } table)
        {
            var seed = ResourceSeed;
            var multiplier = ResourceAbundanceMultiplier;
            foreach (var name in table.ResourceNames)
            {
                if (!table.TryGetDistribution(name, bodyName, out var distribution) || distribution.IsNone || !ResourceAbundanceField.IsPresent(seed, bodyName, name, distribution) || multiplier <= 0.0)
                    continue;
                resources.Add(new ScanMapResource(name, (lat, lon) => ResourceAbundanceField.FractionAtLatLon(seed, bodyName, name, distribution, lat, lon) * multiplier,
                    distribution.MinAbundance / 100.0 * multiplier, distribution.MaxAbundance / 100.0 * multiplier));
            }
        }
        return new ScanMapSources
        {
            Body = bodyName,
            Radius = body.EquatorialRadius ?? 1.0,
            HeightAt = sampler is { } s && s.HasTerrain(id) ? (lat, lon) => s.TryGetElevationMetres(id, lat, lon, out var h) ? h : null : null,
            BiomeAt = biomes is { } b2 && b2.HasMap(id) ? (lat, lon) => b2.Catalogue.Lookup(id, lat, lon) is { } sample ? (sample.Attribute.R, sample.Attribute.G, sample.Attribute.B) : null : null,
            Resources = resources,
        };
    }

    /// <summary>The vessels over a body, as geodetic latitude and longitude in degrees (not ground fixtures).</summary>
    public IReadOnlyList<ScanMapMarker> ScanMapVessels(string bodyName)
    {
        var list = new List<ScanMapMarker>();
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            if (entry.Kind == VesselKind.GroundFixture || !TryScanBody(i, entry, out var body, out var position, out _) || !string.Equals(body.Name, bodyName, StringComparison.Ordinal))
                continue;
            var sample = SampleAt(body, position, World.UniversalTime, false);
            list.Add(new ScanMapMarker(entry.Vessel.Name ?? "", sample.LatitudeDegrees, ScanMapBase.GeodeticLongitudeOf(sample.LongitudeDegrees), i == PrimaryVesselIndex));
        }
        return list;
    }

    /// <summary>The ground track of a vessel from now for <paramref name="seconds"/> of its orbit (0 or less: one period, held to a day), as geodetic degrees; empty when the vessel has no body.</summary>
    public IReadOnlyList<(double Latitude, double Longitude)> ScanGroundTrack(int vesselIndex, int points = 240, double seconds = 0.0)
    {
        var track = new List<(double, double)>();
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return track;
        var entry = World.Vessels[vesselIndex];
        if (!TryScanBody(vesselIndex, entry, out var body, out var position, out var velocity) || body.Mu <= 0.0)
            return track;
        var now = World.UniversalTime;
        var el = TwoBody.ElementsFromState(body.Mu, new StateVector(position, velocity), now, body.Id);
        if (seconds <= 0.0)
            seconds = el.Eccentricity < 1.0 && el.SemiMajorAxis > 0.0 ? System.Math.Min(86_400.0, 2.0 * System.Math.PI * System.Math.Sqrt(el.SemiMajorAxis * el.SemiMajorAxis * el.SemiMajorAxis / body.Mu)) : 3600.0;
        for (var k = 0; k <= points; k++)
        {
            var t = now + seconds * k / points;
            var state = TwoBody.StateFromElements(body.Mu, el, t);
            var sample = SampleAt(body, state.Position, t, false);
            track.Add((sample.LatitudeDegrees, ScanMapBase.GeodeticLongitudeOf(sample.LongitudeDegrees)));
        }
        return track;
    }
}
