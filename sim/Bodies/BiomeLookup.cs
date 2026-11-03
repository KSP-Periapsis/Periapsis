// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Bodies;

/// <summary>A biome by name: the stored identifier, the gameplay key and the localized display text (plan 210).</summary>
/// <param name="Name">The attribute name as stored (data literal; may contain spaces).</param>
/// <param name="Key">The name with spaces removed: the key science and contracts use (docs/14 §7.22.5).</param>
/// <param name="DisplayName">The localized text; the display key itself when no dictionary resolves it.</param>
/// <param name="IsFacility">True when the result is a space-centre building the vessel touches (plan 213), not a map biome.</param>
public readonly record struct BiomeResult(string Name, string Key, string DisplayName, bool IsFacility = false);

/// <summary>
/// Latitude/longitude to biome (plan 210, docs/14 §7.22) over the install's per-body biome maps. Built once at load
/// beside the elevation sampler; read-only afterwards, so any thread may call it. Bodies without a map (the star, the
/// gas giant) return no biome.
/// </summary>
public sealed class BiomeLookup
{
    /// <summary>The language the display keys are resolved in.</summary>
    public static string DefaultLanguage => LocalizationDictionary.ActiveLanguage;

    private readonly BiomeCatalogue _catalogue;
    private readonly Dictionary<(int BodyId, int Attribute), BiomeResult> _results = new();
    private readonly object _gate = new();

    public BiomeLookup(BiomeCatalogue catalogue, LocalizationDictionary? localization)
    {
        _catalogue = catalogue ?? throw new ArgumentNullException(nameof(catalogue));
        Localization = localization;
    }

    /// <summary>The catalogue behind the lookup.</summary>
    public BiomeCatalogue Catalogue => _catalogue;

    /// <summary>The dictionary display keys resolve through; null leaves the key as the display text.</summary>
    public LocalizationDictionary? Localization { get; }

    /// <summary>True when the body has a biome map.</summary>
    public bool HasMap(int bodyId) => _catalogue.TryGetMap(bodyId, out _);

    /// <summary>The biomes of body <paramref name="bodyId"/>'s map, in the map's order (plan 783: field research lists the places a subject can be collected at); empty for a body without a map.</summary>
    public IReadOnlyList<BiomeResult> BiomesOf(int bodyId)
    {
        if (!_catalogue.TryGetMap(bodyId, out var map))
            return System.Array.Empty<BiomeResult>();
        var list = new List<BiomeResult>(map.Attributes.Count);
        foreach (var attribute in map.Attributes)
        {
            var display = Localization?.Lookup(DefaultLanguage, attribute.DisplayKey);
            list.Add(new BiomeResult(attribute.Name, attribute.Key, string.IsNullOrWhiteSpace(display) ? attribute.DisplayKey : display!));
        }
        return list;
    }

    /// <summary>
    /// The biome at an elevation-convention latitude/longitude on body <paramref name="bodyId"/> (the convention the
    /// elevation sampler uses; the same texel as its map). Null for a body without a map.
    /// </summary>
    public BiomeResult? At(int bodyId, double latitudeRadians, double longitudeRadians)
    {
        if (_catalogue.Lookup(bodyId, latitudeRadians, longitudeRadians) is not { } sample)
            return null;
        var cacheKey = (bodyId, sample.AttributeIndex);
        lock (_gate)
        {
            if (_results.TryGetValue(cacheKey, out var cached))
                return cached;
            var attribute = sample.Attribute;
            var display = Localization?.Lookup(DefaultLanguage, attribute.DisplayKey);
            var result = new BiomeResult(
                attribute.Name, attribute.Key, string.IsNullOrWhiteSpace(display) ? attribute.DisplayKey : display!);
            _results[cacheKey] = result;
            return result;
        }
    }

    /// <summary>The biome under a body-relative inertial position at <paramref name="rotationAngleRadians"/>.</summary>
    public BiomeResult? AtInertialPosition(int bodyId, Vec3 relativePosition, double rotationAngleRadians)
    {
        if (relativePosition.SqrMagnitude <= 0 || !HasMap(bodyId))
            return null;
        var bodyFixed = BodyFixedFrame.FromInertial(relativePosition, rotationAngleRadians);
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(bodyFixed);
        return At(bodyId, lat, lon);
    }

    /// <summary>
    /// The biome at a geodetic latitude/longitude in degrees (the one the pad constants are written in), converted to
    /// the elevation-map longitude first (<c>lon -> 90 deg - lon</c>, docs/17).
    /// </summary>
    public BiomeResult? AtGeodeticDegrees(int bodyId, double latitudeDegrees, double longitudeDegrees)
    {
        var direction = BodyFixedFrame.ToCartesian(
            latitudeDegrees * System.Math.PI / 180.0, longitudeDegrees * System.Math.PI / 180.0, 1.0);
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(direction);
        return At(bodyId, lat, lon);
    }
}
