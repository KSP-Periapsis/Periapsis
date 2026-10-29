// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Verdict of an impact resolution (plan 062 §B).
/// </summary>
public enum ImpactVerdict
{
    /// <summary>No parts destroyed — the vessel survived the impact.</summary>
    None,

    /// <summary>Some parts destroyed, at least one survived — partial destruction.</summary>
    Partial,

    /// <summary>Every part destroyed — total destruction.</summary>
    Total,
}

/// <summary>
/// One part destroyed by an impact, with the closing speed that broke it and its tolerance.
/// </summary>
/// <param name="PartInstanceId">The destroyed part's instance id.</param>
/// <param name="ClosingSpeed">Closing speed at impact (m/s), positive = into the surface.</param>
/// <param name="Tolerance">The part's crash tolerance (m/s).</param>
public readonly record struct ImpactDestroyedEntry(
    string PartInstanceId,
    double ClosingSpeed,
    double Tolerance);

/// <summary>
/// Result of <see cref="ImpactResolution.Resolve"/>: which parts broke and the overall verdict.
/// </summary>
/// <param name="MaxClosingSpeed">
/// Highest closing speed (m/s) among the parts moving into the surface, whether or not anything
/// broke. Zero when nothing was closing.
/// </param>
/// <param name="StoppingPartIds">
/// Plan 729: the parts of the layer that stopped the cascade (the survivors that took the landing), the place the impact enters the surviving structure.
/// Null when no part survived the cascade or nothing broke.
/// </param>
public readonly record struct ImpactResult(
    ImpactVerdict Verdict,
    IReadOnlyList<ImpactDestroyedEntry> Destroyed,
    double MaxClosingSpeed = 0,
    IReadOnlyList<string>? StoppingPartIds = null);

/// <summary>
/// Pure impact resolution: decides which parts an impact destroys (plan 062 §B).
/// No Unity references, no session state — unit-testable in isolation.
///
/// <para>Layers parts bottom-up along the impact normal. Each layer is tested at the same
/// closing speed. If any part in a layer survives, the cascade stops and the survivors
/// take the landing. If the whole layer is destroyed, the next layer is tested, and so on.</para>
/// </summary>
public static class ImpactResolution
{
    /// <summary>
    /// Layer band in metres (plan 062 §B, labelled [H]): parts whose lowest point along the
    /// impact normal lies within this distance of the lowest remaining part are in the same
    /// layer. Tuned by the acceptance cases.
    /// </summary>
    public const double LayerBandMetres = 0.3;

    /// <summary>
    /// Resolve an impact and return which parts are destroyed.
    /// </summary>
    /// <param name="spheres">Collision spheres with part instance ids.</param>
    /// <param name="surfaceRelativeVelocity">Surface-relative velocity (body-fixed, m/s).</param>
    /// <param name="angularVelocity">Angular velocity (rad/s, body-fixed).</param>
    /// <param name="impactNormal">Impact normal (body-fixed, unit vector pointing away from the surface).</param>
    /// <param name="toleranceByPartId">Crash tolerance (m/s) keyed by part instance id.</param>
    /// <returns>Destroyed parts and verdict.</returns>
    /// <remarks>
    /// The cascade always starts at the lowest part along <paramref name="impactNormal"/>. An earlier
    /// version took the part a facility contact reported and started at its layer; in the Editor
    /// (plan 062 roof drop, stack at 11.1 m/s) the probe reported the tank's sphere first, the cascade
    /// skipped the engine below it, and the 7 m/s engine survived while the 6 m/s tank above it broke.
    /// Heights along the contact normal already identify which part touches, wall or roof.
    /// </remarks>
    public static ImpactResult Resolve(
        IReadOnlyList<CollisionSphere> spheres,
        Vec3 surfaceRelativeVelocity,
        Vec3 angularVelocity,
        Vec3 impactNormal,
        IReadOnlyDictionary<string, double> toleranceByPartId)
    {
        if (spheres is null || spheres.Count == 0)
            return new ImpactResult(ImpactVerdict.None, Array.Empty<ImpactDestroyedEntry>());

        var n = impactNormal;
        if (n.Magnitude < 1e-12)
            return new ImpactResult(ImpactVerdict.None, Array.Empty<ImpactDestroyedEntry>());
        n = n.Normalized;

        // Closing speed: positive means into the surface.
        // v_closing = -dot(v_linear, n) - dot(ω × r, n)
        // For each sphere, r is the sphere centre relative to CoM (already in vessel-body frame).
        var vLinear = surfaceRelativeVelocity;

        // Compute per-sphere: height along normal (lowest point), closing speed.
        var entries = new List<(CollisionSphere Sphere, double Height, double ClosingSpeed)>();
        foreach (var sphere in spheres)
        {
            if (sphere.PartInstanceId is null)
                continue;

            var r = sphere.CentreBodyMetres;
            // Lowest point of the sphere along the impact normal:
            // the sphere surface extends radius below its centre along -n.
            var height = Vec3.Dot(r, n) - sphere.RadiusMetres;

            // Velocity at the sphere centre: v + ω × r
            var omegaCrossR = Vec3.Cross(angularVelocity, r);
            var vAtSphere = vLinear + omegaCrossR;
            var closingSpeed = -Vec3.Dot(vAtSphere, n);

            // Only consider spheres moving into the surface.
            if (closingSpeed <= 0)
                continue;

            entries.Add((sphere, height, closingSpeed));
        }

        if (entries.Count == 0)
            return new ImpactResult(ImpactVerdict.None, Array.Empty<ImpactDestroyedEntry>());

        var maxClosingSpeed = 0.0;
        foreach (var e in entries)
            if (e.ClosingSpeed > maxClosingSpeed)
                maxClosingSpeed = e.ClosingSpeed;

        // Sort by height (lowest first).
        entries.Sort((a, b) => a.Height.CompareTo(b.Height));

        // Group into layers and cascade.
        var destroyed = new List<ImpactDestroyedEntry>();
        var totalParts = entries.Count;
        var i = 0;
        List<string>? stopping = null;

        while (i < entries.Count)
        {
            var layerBaseHeight = entries[i].Height;
            var layerEnd = i;

            // Collect all entries in this layer (within LayerBandMetres of the base).
            while (layerEnd < entries.Count
                   && entries[layerEnd].Height <= layerBaseHeight + LayerBandMetres)
            {
                layerEnd++;
            }

            // Test each part in the layer.
            var anySurvived = false;
            List<string>? layerSurvivors = null;
            for (var j = i; j < layerEnd; j++)
            {
                var (sphere, _, closingSpeed) = entries[j];
                var partId = sphere.PartInstanceId!;
                var tolerance = toleranceByPartId.TryGetValue(partId, out var tol)
                    ? tol
                    : Data.Parts.PartCrashTolerance.FallbackMetresPerSecond;

                if (closingSpeed > tolerance)
                {
                    destroyed.Add(new ImpactDestroyedEntry(partId, closingSpeed, tolerance));
                }
                else
                {
                    anySurvived = true;
                    (layerSurvivors ??= new List<string>()).Add(partId);
                }
            }

            if (anySurvived)
            {
                // At least one part survived — cascade stops.
                stopping = layerSurvivors;
                break;
            }

            // Whole layer destroyed — continue to next layer.
            i = layerEnd;
        }

        // Determine verdict.
        var verdict = destroyed.Count == 0
            ? ImpactVerdict.None
            : destroyed.Count >= totalParts
                ? ImpactVerdict.Total
                : ImpactVerdict.Partial;

        return new ImpactResult(verdict, destroyed, maxClosingSpeed, destroyed.Count == 0 ? null : stopping);
    }
}
